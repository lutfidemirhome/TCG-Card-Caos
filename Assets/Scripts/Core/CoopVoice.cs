using System;
using System.Collections.Generic;

public interface ICoopVoiceSettings
{
    bool VoiceEnabled { get; }
    void SetVoiceEnabled(bool value);
    bool IsMuted(ulong player);
    bool IsSpeaking(ulong player);
    void ToggleMute(ulong player);
}

public static class CoopVoiceRoute
{
    public static bool Accept(ulong session, ulong packetRoom, ulong local, ulong host, ulong sender, ulong speaker, List<ulong> members)
    {
        return session == packetRoom && speaker != local && sender != local && members.Contains(speaker)
            && (local == host ? sender == speaker : sender == host);
    }
}

// Unity pulls PCM on its audio thread. Buffer brief network jitter and cap queued latency.
public sealed class CoopVoiceBuffer
{
    public const int Rate = 24000;
    readonly float[] samples = new float[Rate / 4];
    const int PrebufferSamples = Rate / 10;
    int read, count;
    double phase, waited;
    bool started;
    public void Write(byte[] pcm, int bytes)
    {
        lock (samples)
        {
            for (int i = 0; i + 1 < bytes; i += 2)
            {
                if (count == samples.Length) { read = (read + 1) % samples.Length; count--; }
                samples[(read + count++) % samples.Length] = (short)(pcm[i] | (pcm[i+1] << 8)) / 32768f;
            }
        }
    }

    public void Read(float[] output, int channels = 1, int outputRate = Rate)
    {
        double step = (double)Rate / outputRate;
        lock (samples)
        {
            if (!started && count > 0)
            {
                // A short last syllable may never be followed by another packet.
                started = count >= PrebufferSamples || waited >= PrebufferSamples;
                if (!started) waited += output.Length / channels * step;
            }
            int i = 0;
            while (started && count > 0 && i < output.Length)
            {
                float sample = samples[read];
                if (count > 1 && phase > 0)
                    sample += (samples[(read + 1) % samples.Length] - sample) * (float)phase;
                for (int c = 0; c < channels; c++)
                    output[i++] = c < 2 ? sample : 0f;
                phase += step;
                int consumed = Math.Min(count, (int)phase);
                read = (read + consumed) % samples.Length;
                count -= consumed;
                phase -= (int)phase;
            }
            if (i < output.Length)
            {
                Array.Clear(output, i, output.Length - i);
                if (started) { started = false; waited = phase = 0; }
            }
        }
    }
}
