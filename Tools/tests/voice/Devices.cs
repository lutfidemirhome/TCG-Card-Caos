using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Only the native devices and transport are simulated. SteamCoopVoice owns the wire format,
// push-to-talk, routing, speaker lifetimes, decoding calls and Unity PCM read callbacks.
static class Devices
{
    public static ulong Local;
    public static int Starts, Stops, AllocatedMessages;
    public static bool Held, Focus = true;
    public static byte[] Frame;
    public static readonly Dictionary<ulong, Queue<(ulong from, byte[] payload)>> Inboxes = new();
    public static readonly Dictionary<(ulong listener, ulong speaker), UnityEngine.AudioSource> Sinks = new();
    public static Queue<(ulong from, byte[] payload)> Inbox(ulong id)
    {
        if (!Inboxes.TryGetValue(id, out var queue)) Inboxes[id] = queue = new();
        return queue;
    }
}

static class GameAudioSettings { public static bool SilentQa { get; set; } }
static class GamePause { public static bool IsPaused { get; set; } }
namespace UnityEngine
{
    enum RuntimeInitializeLoadType { SubsystemRegistration }
    sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { }
    }
    static class Mathf { public static int Clamp(int value, int min, int max) => Math.Clamp(value, min, max); }
    static class PlayerPrefs
    {
        static readonly Dictionary<string, int> Ints = new();
        public static int GetInt(string key, int fallback)
        {
            return Ints.GetValueOrDefault(key, fallback);
        }
        public static void SetInt(string key, int value) => Ints[key] = value;
        public static void Save() { }
    }
    public class Object
    {
        public static implicit operator bool(Object value) => value != null;
        public static void Destroy(Object value) { }
    }
    public class MonoBehaviour : Object { }
    static class AudioSettings
    {
        public static int outputSampleRate => 24000;
        public static event Action<bool> OnAudioConfigurationChanged { add { } remove { } }
    }
    sealed class GameObject : Object
    {
        public bool active = true;
        public readonly ulong speaker;
        public Action<float[], int> Mix;
        Action disable;
        public GameObject(string name) { speaker = ulong.Parse(name.Split(' ')[^1]); }
        public T AddComponent<T>() where T : new()
        {
            T component = new T();
            if (component is AudioSource source) source.owner = this;
            if (component is CoopVoiceMixer mixer)
            {
                Mix = (Action<float[], int>)Delegate.CreateDelegate(typeof(Action<float[], int>), mixer, "OnAudioFilterRead");
                ((Action)Delegate.CreateDelegate(typeof(Action), mixer, "OnEnable"))();
                disable = (Action)Delegate.CreateDelegate(typeof(Action), mixer, "OnDisable");
            }
            return component;
        }
        public void SetActive(bool enabled) { active = enabled; if (!enabled) disable?.Invoke(); }
    }
    sealed class AudioClip : Object
    {
        public static AudioClip Create(string name, int length, int channels, int hz, bool stream)
        {
            if (stream || channels != 1) throw new Exception("expected silent mixer clock");
            return new AudioClip();
        }
    }
    sealed class AudioSource
    {
        public GameObject owner;
        public AudioClip clip;
        public bool playOnAwake, loop, ignoreListenerPause;
        public int priority;
        public float spatialBlend;
        public void Play() => Devices.Sinks[(Devices.Local, owner.speaker)] = this;
    }
    static class Time { public static float unscaledTime { get; set; } }
    static class Application { public static bool isFocused => Devices.Focus; }
    enum KeyCode { V }
    static class Input { public static bool GetKey(KeyCode key) => key == KeyCode.V && Devices.Held; }
}
namespace Steamworks
{
    enum EVoiceResult { k_EVoiceResultOK, k_EVoiceResultNotRecording, k_EVoiceResultNoData }
    static class SteamUser
    {
        static readonly HashSet<ulong> Recording = new();
        public static void StartVoiceRecording() { Recording.Add(Devices.Local); Devices.Starts++; }
        public static void StopVoiceRecording() { Recording.Remove(Devices.Local); Devices.Stops++; }
        public static EVoiceResult GetVoice(bool compressed, byte[] destination, uint capacity, out uint bytes)
        {
            var frame = Devices.Frame;
            Devices.Frame = null;
            bytes = (uint)(frame?.Length ?? 0);
            if (bytes == 0) return Recording.Contains(Devices.Local) ? EVoiceResult.k_EVoiceResultNoData : EVoiceResult.k_EVoiceResultNotRecording;
            frame.CopyTo(destination, 0);
            return EVoiceResult.k_EVoiceResultOK;
        }
        // Lossless stand-in for the Steam codec so the entire waveform can be compared.
        public static EVoiceResult DecompressVoice(byte[] source, uint length, byte[] dest, uint capacity, out uint written, uint rate)
        {
            if (rate != 24000 || length > capacity) throw new Exception("unexpected decode format");
            Array.Copy(source, dest, length);
            written = length;
            return EVoiceResult.k_EVoiceResultOK;
        }
    }
    struct SteamNetworkingIdentity
    {
        ulong id;
        public void SetSteamID64(ulong value) => id = value;
        public ulong GetSteamID64() => id;
    }
    struct SteamNetworkingMessage_t
    {
        public IntPtr m_pData;
        public int m_cbSize;
        public SteamNetworkingIdentity m_identityPeer;
        public static SteamNetworkingMessage_t FromIntPtr(IntPtr handle)
        {
            var packet = (SteamNetworkingMessage_t)GCHandle.FromIntPtr(handle).Target;
            return packet;
        }
        public static void Release(IntPtr handle)
        {
            var reference = GCHandle.FromIntPtr(handle);
            Marshal.FreeHGlobal(((SteamNetworkingMessage_t)reference.Target).m_pData);
            reference.Free();
            Devices.AllocatedMessages--;
        }
    }
    static class Constants
    {
        public const int k_nSteamNetworkingSend_UnreliableNoDelay = 4, k_nSteamNetworkingSend_AutoRestartBrokenSession = 32;
    }
    static class SteamNetworkingMessages
    {
        public static void SendMessageToUser(ref SteamNetworkingIdentity target, IntPtr data, uint size, int flags, int channel)
        {
            if (channel != 35) throw new Exception("voice channel changed");
            var payload = new byte[size];
            Marshal.Copy(data, payload, 0, payload.Length);
            Devices.Inbox(target.GetSteamID64()).Enqueue((Devices.Local, payload));
        }
        public static int ReceiveMessagesOnChannel(int channel, IntPtr[] output, int capacity)
        {
            var queue = Devices.Inbox(Devices.Local);
            int n = 0;
            while (n < capacity && queue.TryDequeue(out var message))
            {
                var packet = new SteamNetworkingMessage_t { m_cbSize = message.payload.Length, m_pData = Marshal.AllocHGlobal(message.payload.Length) };
                packet.m_identityPeer.SetSteamID64(message.from);
                Marshal.Copy(message.payload, 0, packet.m_pData, message.payload.Length);
                output[n++] = GCHandle.ToIntPtr(GCHandle.Alloc(packet));
                Devices.AllocatedMessages++;
            }
            return n;
        }
        public static void CloseChannelWithUser(ref SteamNetworkingIdentity id, int channel) { }
    }
}
