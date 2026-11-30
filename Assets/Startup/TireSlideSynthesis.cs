using System;
using System.Threading;

// Produces a new sample stream for every slide. Only the steady middle is resampled in grains.
internal sealed class TireSlideSynthesis
{
    private enum Section { Silent, Onset, Sustain, Release }

    private const float OverlapSeconds = .038f;
    private const float ReleaseStartSeconds = 1.49f;
    private const float GrainRangeSeconds = 1.52f;
    private readonly float[] samples;
    private readonly float[] crossfade;
    private readonly Random random;
    private readonly int frequency;
    private readonly int onsetStart;
    private readonly int onsetEnd;
    private readonly int sustainStart;
    private readonly int sustainEnd;
    private readonly int releaseStart;
    private readonly int onsetFade;
    private readonly int releaseFade;
    private readonly int correlationStep;
    private volatile bool sliding;
    private int resetVersion;
    private int appliedReset;
    private Section section, nextSection;
    private int position, end, nextPosition, nextEnd, fadeSize, fadePosition;
    private int lastGrainStart = -1;

    internal TireSlideSynthesis(float[] samples, int frequency, int seed)
    {
        this.samples = samples;
        this.frequency = frequency;
        random = new Random(seed);
        // Skip the recording's quiet lead-in and declick the first audible samples.
        onsetStart = Frames(.13f);
        onsetEnd = Frames(.36f);
        sustainStart = Frames(.35f);
        sustainEnd = Frames(GrainRangeSeconds);
        releaseStart = Frames(ReleaseStartSeconds);
        onsetFade = Frames(.008f);
        releaseFade = Frames(.04f);
        correlationStep = Math.Max(1, Frames(.0002f));
        crossfade = new float[Frames(OverlapSeconds)];
        for (int i = 0; i < crossfade.Length; i++)
            crossfade[i] = .5f - .5f * (float)Math.Cos(Math.PI * i / (crossfade.Length - 1));
    }

    internal static bool CanUse(int sampleCount, int frequency) =>
        frequency >= 8000 && sampleCount >= frequency * 1.95f;

    internal static float[] Resample(float[] input, int inputRate, int outputRate)
    {
        if (inputRate == outputRate)
            return input;
        var output = new float[(int)Math.Round((double)input.Length * outputRate / inputRate)];
        for (int i = 0; i < output.Length; i++)
        {
            double position = (double)i * inputRate / outputRate;
            int left = Math.Min((int)position, input.Length - 1);
            int right = Math.Min(left + 1, input.Length - 1);
            output[i] = input[left] + (input[right] - input[left]) * (float)(position - left);
        }
        return output;
    }

    internal void SetSliding(bool value) => sliding = value;

    internal void Reset()
    {
        sliding = false;
        Interlocked.Increment(ref resetVersion);
    }

    // Unity invokes this callback on its audio thread. Keep the mutable playback state here.
    internal void Read(float[] output, int channels)
    {
        int version = Volatile.Read(ref resetVersion);
        if (appliedReset != version)
        {
            appliedReset = version;
            section = Section.Silent;
            fadeSize = 0;
            lastGrainStart = -1;
        }

        bool sustained = sliding;
        for (int i = 0; i < output.Length; i += channels)
        {
            if (section == Section.Silent)
            {
                if (!sustained)
                {
                    Array.Clear(output, i, output.Length - i);
                    return;
                }
                section = Section.Onset;
                position = onsetStart;
                end = onsetEnd;
            }

            if (fadeSize == 0)
            {
                if (sustained && section == Section.Release)
                    StartTransition(Section.Onset);
                else if (!sustained && section != Section.Release)
                    StartTransition(Section.Release);
                else if (sustained && end - position <= crossfade.Length)
                    StartTransition(Section.Sustain);
            }

            float value = ReadSample(section, position++);
            if (fadeSize > 0)
            {
                float weight = fadeSize == 1 ? 1f : crossfade[fadePosition * (crossfade.Length - 1) / (fadeSize - 1)];
                value += (ReadSample(nextSection, nextPosition++) - value) * weight;
                if (++fadePosition == fadeSize)
                {
                    section = nextSection;
                    position = nextPosition;
                    end = nextEnd;
                    fadeSize = 0;
                }
            }
            if (fadeSize == 0 && position >= end)
                section = Section.Silent;

            for (int channel = 0; channel < channels; channel++)
                output[i + channel] = value;
        }
    }

    private float ReadSample(Section source, int index)
    {
        if (source == Section.Onset && index < onsetStart + onsetFade)
            return samples[index] * (index - onsetStart) / onsetFade;
        if (source == Section.Release && index >= samples.Length - releaseFade)
            return samples[index] * (samples.Length - 1 - index) / releaseFade;
        return samples[index];
    }

    private void StartTransition(Section target)
    {
        fadeSize = Math.Min(crossfade.Length, end - position);
        fadePosition = 0;
        nextSection = target;
        switch (target)
        {
            case Section.Onset:
                nextPosition = onsetStart;
                nextEnd = onsetEnd;
                break;
            case Section.Release:
                nextPosition = releaseStart;
                nextEnd = samples.Length;
                break;
            case Section.Sustain:
                int length = random.Next(Frames(.14f), Frames(.22f) + 1);
                nextPosition = ChooseGrain(length);
                nextEnd = nextPosition + length;
                break;
        }
    }

    private int ChooseGrain(int length)
    {
        int lastStart = sustainEnd - length;
        int bestStart = sustainStart;
        double bestScore = double.NegativeInfinity;
        // Pick fresh candidates per grain and favor smooth waveform joins over abrupt cuts.
        for (int candidate = 0; candidate < 24; candidate++)
        {
            int start = random.Next(sustainStart, lastStart + 1);
            if (Math.Abs(start - lastGrainStart) < Frames(.08f))
                continue;

            double dot = 0;
            double power = 0;
            for (int i = 0; i < fadeSize; i += correlationStep)
            {
                float sample = samples[start + i];
                dot += samples[position + i] * sample;
                power += sample * sample;
            }

            double score = dot / Math.Sqrt(Math.Max(power, .000001));
            if (score > bestScore)
            {
                bestScore = score;
                bestStart = start;
            }
        }
        lastGrainStart = bestStart;
        return bestStart;
    }

    private int Frames(float seconds) => (int)Math.Round(frequency * seconds);
}
