using GuitarChords.Core;

namespace GuitarChords.Audio.Tests;

/// <summary>Additive-synthesis chords with guitar-like voicings, used as test input.</summary>
public static class SyntheticAudio
{
    public const int SampleRate = 22050;

    /// <summary>Guitar-like voicing (MIDI notes): bass between E2 and D#3, then fifth, octave, third, fifth.</summary>
    public static int[] Voicing(Chord chord)
    {
        int root = chord.Root!.Value;
        int bass = 40 + Chord.Mod12(root - 4);
        int third = chord.Quality == ChordQuality.Minor ? 3 : 4;
        return [bass, bass + 7, bass + 12, bass + 12 + third, bass + 19];
    }

    /// <param name="parts">Chords and their durations; <see cref="Chord.NoChord"/> renders silence.</param>
    /// <param name="centsOffset">Detuning of every note relative to A = 440 Hz.</param>
    /// <param name="bpm">If set, chords are re-strummed on every beat with a decaying envelope.</param>
    /// <param name="noiseLevel">Amplitude of added white noise.</param>
    public static AudioBuffer Render(
        IEnumerable<(Chord Chord, double Seconds)> parts, double centsOffset = 0, double? bpm = null,
        double noiseLevel = 0, int seed = 1)
    {
        var list = parts.ToList();
        int total = (int)Math.Round(list.Sum(p => p.Seconds) * SampleRate);
        var samples = new float[total];
        var random = new Random(seed);

        int offset = 0;
        foreach (var (chord, seconds) in list)
        {
            int length = (int)Math.Round(seconds * SampleRate);
            length = Math.Min(length, total - offset);
            if (!chord.IsNoChord)
            {
                foreach (int midi in Voicing(chord))
                {
                    double f0 = 440 * Math.Pow(2, (midi - 69) / 12.0 + centsOffset / 1200.0);
                    for (int h = 1; h <= 6; h++)
                    {
                        double f = f0 * h;
                        if (f >= SampleRate / 2.0) break;
                        double amp = 0.08 / h;
                        double phase = random.NextDouble() * 2 * Math.PI;
                        double w = 2 * Math.PI * f / SampleRate;
                        for (int i = 0; i < length; i++)
                            samples[offset + i] += (float)(amp * Math.Sin(w * (offset + i) + phase));
                    }
                }

                for (int i = 0; i < length; i++)
                    samples[offset + i] *= (float)Envelope(i, length, offset + i, bpm);
            }
            offset += length;
        }

        if (noiseLevel > 0)
            for (int i = 0; i < total; i++)
                samples[i] += (float)(noiseLevel * (2 * random.NextDouble() - 1));

        return new AudioBuffer(samples, SampleRate);
    }

    private static double Envelope(int indexInPart, int partLength, int absoluteIndex, double? bpm)
    {
        double fade = 0.01 * SampleRate;
        double edge = Math.Min(1, Math.Min(indexInPart / fade, (partLength - indexInPart) / fade));
        if (bpm is null) return edge;

        double beatSamples = 60.0 / bpm.Value * SampleRate;
        double sinceBeat = (absoluteIndex % beatSamples) / SampleRate;
        double attack = Math.Min(1, sinceBeat / 0.005);
        return edge * attack * Math.Exp(-2.5 * sinceBeat);
    }

    public static void WriteWav(string path, AudioBuffer audio)
    {
        using var writer = new BinaryWriter(File.Create(path));
        int dataBytes = audio.Samples.Length * 2;
        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(audio.SampleRate);
        writer.Write(audio.SampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);
        foreach (float s in audio.Samples)
            writer.Write((short)Math.Clamp(Math.Round(s * 32767), short.MinValue, short.MaxValue));
    }
}
