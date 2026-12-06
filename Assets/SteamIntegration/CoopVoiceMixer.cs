using System;
using UnityEngine;

// Pull only the current DSP block. A streaming AudioClip can prefetch much more than
// one block and would fill those future milliseconds with silence before packets arrive.
public sealed class CoopVoiceMixer : MonoBehaviour
{
    public readonly CoopVoiceBuffer Buffer = new CoopVoiceBuffer();
    volatile int outputRate = CoopVoiceBuffer.Rate;
    volatile int targetPercent;
    int previousPercent;
    float recentPeak;

    void OnEnable()
    {
        UpdateOutputRate(false);
        AudioSettings.OnAudioConfigurationChanged += UpdateOutputRate;
        UpdateVolume();
        previousPercent = targetPercent;
        CoopVoiceVolume.Changed += UpdateVolume;
    }

    void OnDisable()
    {
        AudioSettings.OnAudioConfigurationChanged -= UpdateOutputRate;
        CoopVoiceVolume.Changed -= UpdateVolume;
    }

    void UpdateVolume() => targetPercent = CoopVoiceVolume.Percent;

    void UpdateOutputRate(bool deviceChanged)
    {
        int rate = AudioSettings.outputSampleRate;
        if (rate > 0) outputRate = rate;
    }

    void OnAudioFilterRead(float[] data, int channels)
    {
        int rate = outputRate;
        Buffer.Read(data, channels, rate);
        int percent = targetPercent;
        if (percent == 100 && previousPercent == 100)
        {
            recentPeak = 0f;
            return;
        }
        if (percent == 0 && previousPercent == 0)
        {
            recentPeak = 0f;
            Array.Clear(data, 0, data.Length);
            return;
        }

        var current = new VoiceGain(percent);
        var previous = new VoiceGain(previousPercent);
        int rampFrames = percent == previousPercent ? 0 : Math.Min(rate / 100, data.Length / channels);
        previousPercent = percent;
        // Follow peaks immediately, recover over 100 ms. Attenuate a loud syllable
        // as a whole rather than flattening individual peaks in its waveform.
        float release = (float)Math.Exp(-10.0 / rate);
        for (int i = 0, frame = 0; i < data.Length; i += channels, frame++)
        {
            float input = data[i];
            recentPeak = Math.Max(Math.Abs(input), recentPeak * release);
            float gain = current.AtPeak(recentPeak);
            if (frame < rampFrames)
            {
                float from = previous.AtPeak(recentPeak);
                gain = from + (gain - from) * ((frame + 1f) / rampFrames);
            }
            data[i] = input * gain;
            if (channels > 1) data[i + 1] = data[i];
        }
    }

    readonly struct VoiceGain
    {
        const float Knee = .7f;
        readonly float gain, compression;

        public VoiceGain(int percent)
        {
            gain = percent / 100f;
            compression = gain > 1f ? 1f / (1f - Knee) - 1f / (gain - Knee) : 0f;
        }

        public float AtPeak(float peak)
        {
            float excess = peak * gain - Knee;
            if (compression == 0f || excess <= 0f) return gain;
            // Unit slope at the knee, unity output at a full-scale input.
            float limited = Math.Min(1f, Knee + excess / (1f + excess * compression));
            return limited / peak;
        }
    }
}
