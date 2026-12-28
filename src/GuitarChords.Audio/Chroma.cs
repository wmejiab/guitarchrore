using GuitarChords.Core;

namespace GuitarChords.Audio;

public static class TuningEstimator
{
    /// <summary>
    /// Estimates the deviation, in cents within [-50, 50), of the recording from A = 440 Hz:
    /// magnitude-weighted circular mean of each peak's distance to the nearest equal-tempered pitch.
    /// </summary>
    public static double Estimate(IEnumerable<IReadOnlyList<SpectralPeak>> framePeaks)
    {
        double sumSin = 0, sumCos = 0;
        foreach (var peaks in framePeaks)
        {
            foreach (var peak in peaks)
            {
                double cents = 1200 * Math.Log2(peak.Frequency / 440.0);
                double angle = 2 * Math.PI * cents / 100.0;
                sumSin += peak.Magnitude * Math.Sin(angle);
                sumCos += peak.Magnitude * Math.Cos(angle);
            }
        }
        if (sumSin == 0 && sumCos == 0) return 0;

        double offset = 100 * Math.Atan2(sumSin, sumCos) / (2 * Math.PI);
        return offset >= 50 ? offset - 100 : offset;
    }
}

public static class ChromaExtractor
{
    /// <summary>
    /// Folds spectral peaks into 12 pitch classes (0 = C) after removing the tuning offset.
    /// Each peak is weighted by cos²(π·d), where d is its distance in semitones to the nearest pitch.
    /// </summary>
    public static double[] Compute(
        IReadOnlyList<SpectralPeak> peaks, double tuningOffsetCents, double magnitudeExponent = 1.0,
        double maxFrequency = double.PositiveInfinity)
    {
        var chroma = new double[12];
        foreach (var peak in peaks)
        {
            if (peak.Frequency > maxFrequency) continue;
            double magnitude = magnitudeExponent == 1.0 ? peak.Magnitude : Math.Pow(peak.Magnitude, magnitudeExponent);
            double pitch = 69 + 12 * Math.Log2(peak.Frequency / 440.0) - tuningOffsetCents / 100.0;
            double nearest = Math.Round(pitch);
            double d = pitch - nearest;
            double weight = Math.Cos(Math.PI * d);
            chroma[Chord.Mod12((int)nearest)] += magnitude * weight * weight;
        }
        return chroma;
    }

    public static double[] NormalizeL2(double[] vector)
    {
        double norm = Math.Sqrt(vector.Sum(v => v * v));
        return norm > 0 ? vector.Select(v => v / norm).ToArray() : new double[vector.Length];
    }
}

public static class ChordTemplates
{
    /// <summary>
    /// Builds L2-normalized templates for the 25-state vocabulary. Each chord note contributes its
    /// first <paramref name="harmonics"/> harmonics with amplitude decay^(h-1), because the spectrum of
    /// a real note also contains energy at its octave, fifth and major third.
    /// The "no chord" template is flat.
    /// </summary>
    public static double[][] Build(int harmonics = 4, double decay = 0.6)
    {
        int[] harmonicOffsets = [0, 12, 19, 24, 28, 31]; // semitones above the fundamental of h = 1..6
        var templates = new double[ChordVocabulary.Count][];
        for (int i = 0; i < ChordVocabulary.Count; i++)
        {
            var chord = ChordVocabulary.MajMin[i];
            var t = new double[12];
            if (chord.IsNoChord)
            {
                Array.Fill(t, 1.0);
            }
            else
            {
                foreach (int pc in chord.PitchClasses())
                    for (int h = 0; h < Math.Min(harmonics, harmonicOffsets.Length); h++)
                        t[Chord.Mod12(pc + harmonicOffsets[h])] += Math.Pow(decay, h);
            }
            templates[i] = ChromaExtractor.NormalizeL2(t);
        }
        return templates;
    }
}
