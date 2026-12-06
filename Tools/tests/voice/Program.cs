using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

static class Program
{
    const int FrameSamples = 960;
    static readonly List<ulong> Members = new() { 1, 2, 3, 4 };
    static readonly SteamCoopVoice[] Voices = new SteamCoopVoice[5];
    static readonly HashSet<ulong>[] Muted = new HashSet<ulong>[5];
    static readonly bool[] Enabled = { false, true, true, true, true };
    static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    static void Tick(int who, bool pressed = false, byte[] frame = null)
    {
        Devices.Local = (ulong)who;
        Devices.Held = pressed;
        Devices.Frame = frame;
        Voices[who].Tick(Enabled[who]);
    }
    static void SetEnabled(int who, bool value)
    {
        Devices.Local = (ulong)who;
        Enabled[who] = value;
        if (!value) Voices[who].SilenceAll();
    }
    static bool Audible(int listener, int speaker) =>
        Devices.Sinks.TryGetValue(((ulong)listener, (ulong)speaker), out var source) && source.owner.active;

    static short[] Sentence(string path, int voice)
    {
        if (path == null)
            return Enumerable.Range(0, 24000).Select(i => (short)(9000 * Math.Sin(i * (.047 + .03 * voice)) *
                (.55 + .45 * Math.Sin(i * .0011)))).ToArray();
        using var wav = new BinaryReader(File.OpenRead(path));
        Check(new string(wav.ReadChars(4)) == "RIFF", "expected RIFF");
        wav.ReadUInt32();
        Check(new string(wav.ReadChars(4)) == "WAVE", "expected WAVE");
        bool format = false;
        while (wav.BaseStream.Position < wav.BaseStream.Length)
        {
            string chunk = new string(wav.ReadChars(4));
            int length = wav.ReadInt32();
            long end = wav.BaseStream.Position + length + (length & 1);
            if (chunk == "fmt ")
            {
                format = wav.ReadUInt16() == 1 && wav.ReadUInt16() == 1 && wav.ReadInt32() == 24000;
                wav.BaseStream.Position += 6;
                format &= wav.ReadUInt16() == 16;
            }
            else if (chunk == "data")
            {
                Check(format && length >= FrameSamples * 2, "expected 24 kHz mono 16-bit PCM");
                return Enumerable.Range(0, length / 2).Select(_ => wav.ReadInt16()).ToArray();
            }
            wav.BaseStream.Position = end;
        }
        throw new InvalidDataException("missing speech samples");
    }
    static byte[] Frame(short[] pcm, int offset)
    {
        var result = new byte[FrameSamples * 2];
        if (offset < pcm.Length) Buffer.BlockCopy(pcm, offset * 2, result, 0, Math.Min(FrameSamples, pcm.Length - offset) * 2);
        return result;
    }
    static void Read(int listener, int speaker, byte[] expected)
    {
        Check(Audible(listener, speaker), $"missing player {speaker} at {listener}");
        var output = new float[expected.Length / 2];
        var mixer = Devices.Sinks[((ulong)listener, (ulong)speaker)].owner.Mix;
        mixer(output, 1);
        // Some assertions deliver a single short syllable without advancing the mixer clock.
        // Wait through the bounded startup prebuffer in those fixtures.
        if (expected.Any(value => value != 0))
            for (int wait = 0; wait < 3 && output.All(value => value == 0); wait++) mixer(output, 1);
        for (int i = 0; i < output.Length; i++)
            if (output[i] != BitConverter.ToInt16(expected, 2 * i) / 32768f)
                throw new Exception($"PCM mismatch at {listener} from {speaker}, sample {i}");
    }

    static void Main(string[] args)
    {
        CoopVoiceVolume.SetPercent(100);
        foreach (int id in Members.Select(id => (int)id))
        {
            Muted[id] = new();
            Voices[id] = new SteamCoopVoice(100, (ulong)id, 1, Members, Muted[id].Contains);
        }
        try
        {
            short[] a = Sentence(args.ElementAtOrDefault(0), 0), b = Sentence(args.ElementAtOrDefault(1), 1);
            int frames = 0;
            for (int offset = 0; offset < Math.Max(a.Length, b.Length); offset += FrameSamples)
            {
                byte[] first = Frame(a, offset), second = Frame(b, offset);
                Tick(2, true, first); Tick(3, true, second); Tick(1); Tick(4); Tick(2, true); Tick(3, true);
                foreach (int listener in new[] { 1, 4 }) { Read(listener, 2, first); Read(listener, 3, second); }
                Read(2, 3, second); Read(3, 2, first);
                Check(!Audible(2, 2) && !Audible(3, 3), "speaker heard their own echo");
                Check(Voices[4].IsSpeaking(2) && Voices[4].IsSpeaking(3), "speaking indicators");
                UnityEngine.Time.unscaledTime += .04f;
                frames++;
            }
            Console.WriteLine($"PASS two simultaneous speakers: {a.Length}+{b.Length} samples, {frames} frames each, six exact PCM paths, zero echo");
            var sample = Frame(a, a.Length / 2);
            var other = Frame(b, b.Length / 2);
            Muted[1].Add(2); Voices[1].Silence(2);
            Tick(2, true, sample); Tick(3, true, other); Tick(1); Tick(4); Tick(2); Tick(3);
            Check(!Audible(1, 2) && !Voices[1].IsSpeaking(2), "individual mute must remove sound and indicator");
            Read(1, 3, other); Read(4, 2, sample); Read(4, 3, other);
            Muted[1].Remove(2);
            Tick(2, true, sample); Tick(1); Tick(4); Read(1, 2, sample); Read(4, 2, sample);
            SetEnabled(1, false);
            int starts = Devices.Starts;
            Tick(2, true, sample); Tick(1, true, other); Tick(4);
            Check(!Audible(1, 2) && !Audible(1, 3) && Devices.Starts == starts, "global off keeps mic off and clears playback");
            Read(4, 2, sample);
            SetEnabled(1, true); Tick(1, true, other); Tick(4); Read(4, 1, other);
            Console.WriteLine("PASS per-listener mute/unmute, disabled host still relays, host can speak after re-enable");

            // A native recorder can return trailing frames on later ticks after StopVoiceRecording.
            SetEnabled(1, false); Tick(1, false, sample); SetEnabled(1, true);
            int before = Devices.Inbox(4).Count;
            Tick(1, false, sample);
            Check(Devices.Inbox(4).Count == before, "private microphone tail was sent after voice was turned back on");
            Tick(1); Tick(1, true, other); Tick(4); Read(4, 1, other);
            Devices.Focus = false; Tick(1, false, sample); Devices.Focus = true; Tick(1, true, sample);
            Check(Devices.Inbox(4).Count == 0, "focus loss must discard pending capture, including on immediate V repress");
            Tick(1); Tick(1, true, other); Tick(4); Read(4, 1, other);
            Tick(1, false, sample); Tick(4); Read(4, 1, sample);
            Tick(1); UnityEngine.Time.unscaledTime += .5f;
            Check(!Voices[4].IsSpeaking(1), "indicator must expire");
            Console.WriteLine("PASS microphone tail discarded after disabling or focus loss, normal PTT release preserves the end of the word");
            Members.Remove(2); Voices[4].UpdateMembers();
            Check(!Audible(4, 2), "departed speaker must be silent");
            Members.Add(2);
            Devices.Local = 2; Voices[2].Dispose(); Voices[2] = new SteamCoopVoice(100, 2, 1, Members, Muted[2].Contains);
            Members.Remove(2); Voices[1].UpdateMembers(); Members.Add(2);
            Tick(2, true, sample); Tick(1); Tick(4); Read(4, 2, sample);
            Check(Devices.AllocatedMessages == 0, "unreleased microphone packet");
            Console.WriteLine("PASS speaker leaves and returns with a fresh sequence");

            // Deliver the newest frame first, repeat it and then deliver the older one.
            Tick(2, true, sample); Tick(1);
            var delayed = Devices.Inbox(4).Dequeue();
            Tick(2, true, other); Tick(1);
            var newest = Devices.Inbox(4).Peek();
            Devices.Inbox(4).Enqueue(newest);
            Devices.Inbox(4).Enqueue(delayed);
            Tick(4);
            Read(4, 2, sample);
            Read(4, 2, other);
            Read(4, 2, new byte[FrameSamples * 2]);
            Tick(2, true, sample); Tick(1); Devices.Inbox(4).Dequeue(); Tick(4);
            Tick(2, true, other); Tick(1); Tick(4);
            UnityEngine.Time.unscaledTime += .07f;
            Tick(4); Read(4, 2, other);
            Console.WriteLine("PASS duplicated, out-of-order and dropped voice frames recover without replay");

            Devices.Local = 2;
            bool pendingMic = Voices[2].CapturePending;
            Voices[2].Dispose();
            Voices[2] = new SteamCoopVoice(101, 2, 1, Members, Muted[2].Contains, pendingMic);
            int pendingPackets = Devices.Inbox(1).Count;
            Tick(2, true, sample);
            Check(Devices.Inbox(1).Count == pendingPackets, "previous lobby audio crossed into the new lobby");
            Tick(2); Tick(2, true, other);
            Check(Devices.Inbox(1).Count == pendingPackets + 1, "new room can send fresh speech");
            Tick(1); Tick(4);
            Read(4, 2, new byte[FrameSamples * 2]);
            Console.WriteLine("PASS switching lobbies discards pending capture, previous room rejects new room audio");

            starts = Devices.Starts;
            GamePause.IsPaused = true;
            Tick(4, true, sample);
            GamePause.IsPaused = false;
            GameAudioSettings.SilentQa = true;
            Tick(4, true, sample);
            Check(Devices.Starts == starts, "pause and silent QA must never start a microphone");
            Console.WriteLine("PASS pause and silent QA keep microphone capture off");
        }
        finally
        {
            for (int id = 1; id <= 4; id++) { Devices.Local = (ulong)id; Voices[id]?.Dispose(); }
        }
    }
}
