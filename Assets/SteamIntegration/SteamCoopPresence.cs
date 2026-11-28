#if TCG_STEAMWORKS_NET && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX)
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;

// Guests send only their own pose. The host relays accepted poses to the other room members.
internal sealed class SteamCoopPresence : IDisposable
{
    const int Channel = 31;
    const float SendInterval = 0.1f;
    const string RunKey = "tcg_running";

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct Pose
    {
        public ulong Room, Actor;
        public uint Sequence;
        public byte Appearance;
        public CoopWardrobe Wardrobe;
        public float X, Y, Z, Yaw;

        public bool Valid => Mathf.Abs(X) < 10000 && Mathf.Abs(Y) < 10000 && Mathf.Abs(Z) < 10000 &&
            Yaw >= 0 && Yaw <= 360 && CoopAppearance.Valid(Appearance) && Wardrobe.Valid;
    }

    sealed class Remote
    {
        public GameObject Body;
        public Pose Target;
        public CoopAvatarView View;
        Vector3 fromPosition;
        Quaternion fromRotation;
        float started;

        public void Receive(Pose pose, float now, bool first)
        {
            Transform body = Body.transform;
            Vector3 next = Position(pose);
            if (first || (next - body.position).sqrMagnitude > 16f)
                body.SetPositionAndRotation(next, Quaternion.Euler(0, pose.Yaw, 0));
            else
                Render(now);
            fromPosition = body.position;
            fromRotation = body.rotation;
            started = now;
            Target = pose;
        }

        public void Render(float now)
        {
            // Traverse each network sample at a steady pace; allow a short margin
            // for packet jitter. Lerp/Slerp hold the last pose if packets stop.
            float progress = (now - started) / (SendInterval * 1.2f);
            Body.transform.SetPositionAndRotation(Vector3.Lerp(fromPosition, Position(Target), progress),
                Quaternion.Slerp(fromRotation, Quaternion.Euler(0, Target.Yaw, 0), progress));
        }
    }

    static readonly int PoseSize = Marshal.SizeOf<Pose>();
    readonly IntPtr buffer = Marshal.AllocHGlobal(PoseSize);
    readonly IntPtr[] received = new IntPtr[32];
    readonly HashSet<ulong> allowed = new HashSet<ulong>();
    readonly Dictionary<ulong, Remote> avatars = new Dictionary<ulong, Remote>();
    readonly List<ulong> removed = new List<ulong>();
    readonly Callback<SteamNetworkingMessagesSessionRequest_t> requested;
    ulong local, host;
    uint sequence;
    float nextSend;
    FirstPersonController player;
    ulong runRoom;
    bool localRun;
    readonly List<ulong> roster = new List<ulong>();

    public SteamCoopPresence(SteamRoomAdmission admission, Func<bool> acceptsCode)
    {
        requested = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(e =>
        {
            var peer = e.m_identityRemote;
            if (CanTalk(peer.GetSteamID64()) || admission.CanReceiveRequests || acceptsCode())
                SteamNetworkingMessages.AcceptSessionWithUser(ref peer);
        });
    }

    bool CanTalk(ulong sender) => sender != local && allowed.Contains(sender) && (local == host || sender == host);

    public Transform PlayerBody(ulong id)
    {
        if (id == local) return player ? player.transform : null;
        return avatars.TryGetValue(id, out Remote remote) && remote.Body ? remote.Body.transform : null;
    }

    public void SetMembers(ulong user, ulong owner, List<ulong> peers)
    {
        local = user;
        host = owner;
        removed.Clear();
        foreach (ulong id in allowed)
            if (!peers.Contains(id)) removed.Add(id);
        foreach (ulong id in removed) RemovePeer(id);
        allowed.Clear();
        foreach (ulong id in peers) allowed.Add(id);
        roster.Clear(); roster.AddRange(peers);
        foreach (var pair in avatars)
        {
            Tint(pair.Key, pair.Value);
            if (runRoom != 0) RefreshRun(runRoom, pair.Key, pair.Value);
        }
    }

    public void Tick(ulong room)
    {
        if (!GameScenes.IsActiveGameScene() || !CardInstancedRenderManager.IsGameplayReady) return;
        if (!player) player = UnityEngine.Object.FindAnyObjectByType<FirstPersonController>();
        if (!player) return;
        if (room != runRoom || player.IsRunning != localRun)
        {
            runRoom = room;
            localRun = player.IsRunning;
            // Optional member metadata lets older clients keep reading the original pose packet.
            SteamMatchmaking.SetLobbyMemberData(new CSteamID(room), RunKey, localRun ? "1" : "0");
        }
        float now = Time.unscaledTime;
        if (now >= nextSend)
        {
            nextSend = now + SendInterval;
            Vector3 p = player.transform.position;
            var pose = new Pose { Room = room, Actor = local, Sequence = ++sequence, Appearance = CoopAppearance.Selected, Wardrobe = CoopAppearance.Wardrobe, X = p.x, Y = p.y, Z = p.z, Yaw = player.transform.eulerAngles.y };
            if (local == host) Broadcast(pose);
            else Send(host, pose);
        }

        int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, received, received.Length);
        for (int i = 0; i < count; i++)
        {
            IntPtr ptr = received[i];
            try
            {
                var msg = SteamNetworkingMessage_t.FromIntPtr(ptr);
                ulong sender = msg.m_identityPeer.GetSteamID64();
                if (!CanTalk(sender) || msg.m_cbSize != PoseSize) continue;
                var pose = Marshal.PtrToStructure<Pose>(msg.m_pData);
                if (pose.Room != room || pose.Actor == local || !allowed.Contains(pose.Actor) || !pose.Valid) continue;
                if (local == host && pose.Actor != sender) continue;
                bool first = !avatars.TryGetValue(pose.Actor, out Remote avatar);
                if (first)
                {
                    avatar = new Remote { Body = new GameObject("Co-op player " + pose.Actor) };
                    avatar.View = avatar.Body.AddComponent<CoopAvatarView>();
                    avatar.View.WalkingSpeed = player.WalkingSpeed;
                    avatars.Add(pose.Actor, avatar);
                    RefreshRun(room, pose.Actor, avatar);
                }
                else if (unchecked((int)(pose.Sequence - avatar.Target.Sequence)) <= 0) continue;
                avatar.Receive(pose, now, first);
                if (avatar.View.Appearance != pose.Appearance || !avatar.View.Wardrobe.Equals(pose.Wardrobe))
                {
                    var controller = player.GetComponent<CharacterController>();
                    avatar.View.Configure(pose.Appearance, controller.center.y - controller.height * .5f, wardrobe: pose.Wardrobe);
                    Tint(pose.Actor, avatar);
                }
                if (local == host) Broadcast(pose);
            }
            finally { SteamNetworkingMessage_t.Release(ptr); }
        }
        foreach (Remote remote in avatars.Values) remote.Render(now);
    }

    static Vector3 Position(Pose pose) => new Vector3(pose.X, pose.Y, pose.Z);

    static void RefreshRun(ulong room, ulong id, Remote remote)
    {
        remote.View.RunEnabled = SteamMatchmaking.GetLobbyMemberData(new CSteamID(room), new CSteamID(id), RunKey) == "1";
    }

    void Tint(ulong id, Remote remote)
    {
        Color color = CoopPlayerColors.For(id, roster);
        remote.View.SetPlayerName(SteamFriends.GetFriendPersonaName(new CSteamID(id)), color, id);
    }

    void Broadcast(Pose pose)
    {
        foreach (ulong peer in allowed)
            if (peer != local && peer != pose.Actor) Send(peer, pose);
    }

    void Send(ulong target, Pose pose)
    {
        SteamNetworkingIdentity peer = default;
        peer.SetSteamID64(target);
        Marshal.StructureToPtr(pose, buffer, false);
        SteamNetworkingMessages.SendMessageToUser(ref peer, buffer, (uint)PoseSize,
            Constants.k_nSteamNetworkingSend_Unreliable | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession, Channel);
    }

    void RemovePeer(ulong id)
    {
        if (CanTalk(id))
        {
            SteamNetworkingIdentity peer = default;
            peer.SetSteamID64(id);
            SteamNetworkingMessages.CloseChannelWithUser(ref peer, Channel);
        }
        if (!avatars.TryGetValue(id, out Remote avatar)) return;
        if (avatar.Body) UnityEngine.Object.Destroy(avatar.Body);
        avatars.Remove(id);
    }

    public void Clear()
    {
        foreach (ulong peer in allowed) RemovePeer(peer);
        allowed.Clear();
        player = null;
        runRoom = 0;
        sequence = 0;
        nextSend = 0;
    }

    public void Dispose()
    {
        Clear();
        requested.Dispose();
        Marshal.FreeHGlobal(buffer);
    }
}
#endif
