#if TCG_STEAMWORKS_NET && (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX)
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;

internal sealed class SteamCoopVoice : IDisposable
{
    const int Channel = 35, Header = 20, MaxFrame = 16384;
    readonly ulong room, local, host;
    readonly List<ulong> peers;
    readonly byte[] encoded = new byte[MaxFrame], pcm = new byte[49152];
    readonly IntPtr outgoing = Marshal.AllocHGlobal(Header + MaxFrame);
    readonly IntPtr[] received = new IntPtr[32];
    readonly Dictionary<ulong, Speaker> playback = new Dictionary<ulong, Speaker>();
    readonly Dictionary<ulong, ReceiveStream> streams = new Dictionary<ulong, ReceiveStream>();
    readonly Dictionary<ulong, float> speakingUntil = new Dictionary<ulong, float>();
    readonly Func<ulong, bool> muted;
    readonly List<ulong> departed = new List<ulong>();
    uint sequence;
    bool recording, draining, discardTail;
    public bool CapturePending => recording || draining;
    public bool IsSpeaking(ulong id) => id == local ? recording :
        speakingUntil.TryGetValue(id, out float until) && Time.unscaledTime < until;

    sealed class Speaker : IDisposable
    {
        public readonly CoopVoiceBuffer Queue;
        readonly GameObject root;
        readonly AudioClip clip;
        public Speaker(ulong id)
        {
            root = new GameObject("Co-op voice " + id);
            var source = root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0;
            source.ignoreListenerPause = true;
            source.priority = 32;
            Queue = root.AddComponent<CoopVoiceMixer>().Buffer;
            clip = AudioClip.Create("Voice mixer clock", 512, 1, CoopVoiceBuffer.Rate, false);
            source.clip = clip; source.Play();
        }
        public void Dispose()
        {
            if (root) { root.SetActive(false); UnityEngine.Object.Destroy(root); }
            if (clip) UnityEngine.Object.Destroy(clip);
        }
    }

    sealed class ReceiveStream
    {
        // Steam voice uses unreliable messages. Give a late syllable a short chance to
        // catch its successor, then advance even if that packet was permanently lost.
        const float ReorderSeconds = .06f;
        struct Frame
        {
            public byte[] Data;
            public int Length;
            public uint Sequence;
            public float Received;
            public bool Play;
        }
        readonly Frame[] frames = new Frame[8];
        readonly SteamCoopVoice owner;
        readonly ulong speaker;
        uint next;
        int count;

        public ReceiveStream(SteamCoopVoice owner, ulong speaker, uint first)
        {
            this.owner = owner;
            this.speaker = speaker;
            next = first >= 1 && first <= frames.Length ? 1u : first;
        }

        public void Receive(uint number, IntPtr data, int length, float now, bool play)
        {
            if (unchecked((int)(number - next)) < 0) return;
            for (int i = 0; i < frames.Length; i++)
                if (frames[i].Length > 0 && frames[i].Sequence == number) return;
            if (count == frames.Length) Flush(now, true);
            if (unchecked((int)(number - next)) < 0) return;
            for (int i = 0; i < frames.Length; i++)
            {
                ref Frame frame = ref frames[i];
                if (frame.Length != 0) continue;
                if (frame.Data == null || frame.Data.Length < length) frame.Data = new byte[Math.Max(512, length)];
                Marshal.Copy(data, frame.Data, 0, length);
                frame.Length = length;
                frame.Sequence = number;
                frame.Received = now;
                frame.Play = play;
                count++;
                // The host relays immediately. Each listener handles jitter once, even
                // when a missing packet is on the upstream leg between two guests.
                if (owner.local == owner.host) owner.Dispatch(speaker, number, frame.Data, length);
                break;
            }
            Flush(now);
        }

        public void Flush(float now, bool full = false)
        {
            while (count > 0)
            {
                int first = -1;
                float oldest = now;
                for (int i = 0; i < frames.Length; i++)
                {
                    if (frames[i].Length == 0) continue;
                    if (first < 0 || unchecked(frames[i].Sequence - next) < unchecked(frames[first].Sequence - next)) first = i;
                    oldest = Math.Min(oldest, frames[i].Received);
                }
                ref Frame frame = ref frames[first];
                if (frame.Sequence != next && !full && now - oldest < ReorderSeconds) return;
                next = unchecked(frame.Sequence + 1);
                try { if (frame.Play) owner.Play(speaker, frame.Data, frame.Length); }
                finally { frame.Length = 0; count--; }
                full = false;
            }
        }

        public void Silence()
        {
            for (int i = 0; i < frames.Length; i++) frames[i].Play = false;
        }
    }

    public SteamCoopVoice(ulong room, ulong local, ulong host, List<ulong> peers, Func<ulong,bool> muted,
        bool drainPreviousCapture = false)
    {
        this.room = room; this.local = local; this.host = host; this.peers = peers; this.muted = muted;
        // The native microphone outlives a lobby. Never deliver its old tail to the next room.
        draining = discardTail = drainPreviousCapture;
    }

    public void Tick(bool enabled)
    {
        enabled &= !GameAudioSettings.SilentQa;
        bool canTransmit = enabled && Application.isFocused && !GamePause.IsPaused;
        bool talk = canTransmit && Input.GetKey(KeyCode.V);
        if (!canTransmit && (recording || draining)) discardTail = true;
        if (talk && !recording && !discardTail) { SteamUser.StartVoiceRecording(); recording = true; draining = false; }
        if (!talk && recording) StopMic();
        if (recording || draining)
        {
            var result = SteamUser.GetVoice(true, encoded, MaxFrame, out uint bytes);
            if (result == EVoiceResult.k_EVoiceResultNotRecording) { draining = false; discardTail = false; }
            if (canTransmit && !discardTail && result == EVoiceResult.k_EVoiceResultOK && bytes > 0 && bytes <= MaxFrame)
            {
                Dispatch(local, ++sequence, encoded, (int)bytes);
            }
        }
        int count = SteamNetworkingMessages.ReceiveMessagesOnChannel(Channel, received, received.Length);
        for (int i = 0; i < count; i++)
        {
            try
            {
                var packet = SteamNetworkingMessage_t.FromIntPtr(received[i]);
                if (packet.m_cbSize <= Header || packet.m_cbSize > Header + MaxFrame) continue;
                IntPtr data = packet.m_pData;
                ulong sender = packet.m_identityPeer.GetSteamID64();
                ulong speaker = unchecked((ulong)Marshal.ReadInt64(data, 8));
                if (!CoopVoiceRoute.Accept(room, unchecked((ulong)Marshal.ReadInt64(data)), local, host, sender, speaker, peers)) continue;
                uint n = unchecked((uint)Marshal.ReadInt32(data, 16));
                if (!streams.TryGetValue(speaker, out var stream))
                    streams.Add(speaker, stream = new ReceiveStream(this, speaker, n));
                stream.Receive(n, IntPtr.Add(data, Header), packet.m_cbSize - Header, Time.unscaledTime, enabled && !muted(speaker));
            }
            finally { SteamNetworkingMessage_t.Release(received[i]); }
        }
        foreach (var stream in streams.Values) stream.Flush(Time.unscaledTime);
    }

    void Play(ulong speaker, byte[] data, int bytes)
    {
        if (SteamUser.DecompressVoice(data, (uint)bytes, pcm, (uint)pcm.Length, out uint written, CoopVoiceBuffer.Rate)
            != EVoiceResult.k_EVoiceResultOK || written == 0) return;
        if (!playback.TryGetValue(speaker, out var player)) playback.Add(speaker, player = new Speaker(speaker));
        player.Queue.Write(pcm, (int)written);
        speakingUntil[speaker] = Time.unscaledTime + .35f;
    }

    void Dispatch(ulong speaker, uint number, byte[] data, int bytes)
    {
        Marshal.WriteInt64(outgoing, 0, unchecked((long)room));
        Marshal.WriteInt64(outgoing, 8, unchecked((long)speaker));
        Marshal.WriteInt32(outgoing, 16, unchecked((int)number));
        Marshal.Copy(data, 0, IntPtr.Add(outgoing, Header), bytes);
        foreach (ulong id in peers)
        {
            if (id == local || id == speaker || (local != host && id != host)) continue;
            SteamNetworkingIdentity peer = default; peer.SetSteamID64(id);
            SteamNetworkingMessages.SendMessageToUser(ref peer, outgoing, (uint)(Header + bytes),
                Constants.k_nSteamNetworkingSend_UnreliableNoDelay | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession, Channel);
        }
    }
    void StopMic() { SteamUser.StopVoiceRecording(); recording = false; draining = true; }
    public void Silence(ulong id)
    {
        speakingUntil.Remove(id);
        if (streams.TryGetValue(id, out var stream)) stream.Silence();
        if (playback.TryGetValue(id, out var s)) { s.Dispose(); playback.Remove(id); }
    }
    public void SilenceAll()
    {
        if (recording || draining) discardTail = true;
        if (recording) StopMic();
        foreach (var stream in streams.Values) stream.Silence();
        foreach (var s in playback.Values) s.Dispose();
        playback.Clear();
        speakingUntil.Clear();
    }
    public void UpdateMembers()
    {
        departed.Clear();
        foreach (var id in streams.Keys) if (!peers.Contains(id)) departed.Add(id);
        foreach (var id in departed) { streams.Remove(id); Silence(id); }
    }
    public void Dispose()
    {
        SilenceAll();
        foreach (ulong id in peers)
        {
            if (local == id || (local != host && id != host)) continue;
            SteamNetworkingIdentity peer = default; peer.SetSteamID64(id);
            SteamNetworkingMessages.CloseChannelWithUser(ref peer, Channel);
        }
        Marshal.FreeHGlobal(outgoing);
    }
}
#endif
