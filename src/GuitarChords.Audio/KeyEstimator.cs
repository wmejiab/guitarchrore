using GuitarChords.Core;

namespace GuitarChords.Audio;

/// <summary>
/// Krumhansl–Kessler key finding over a pitch-class histogram built from the detected chords
/// (each triad note weighted by the chord's duration).
/// </summary>
public static class KeyEstimator
{
    private static readonly double[] MajorProfile = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];
    private static readonly double[] MinorProfile = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    public static MusicalKey? Estimate(IEnumerable<ChordSegment> segments)
    {
        var histogram = new double[12];
        foreach (var segment in segments)
            foreach (int pc in segment.Chord.PitchClasses())
                histogram[pc] += segment.Duration.TotalSeconds;

        return Estimate(histogram);
    }

    public static MusicalKey? Estimate(double[] pitchClassHistogram)
    {
        if (pitchClassHistogram.All(v => v <= 0)) return null;

        MusicalKey? best = null;
        double bestScore = double.NegativeInfinity;
        for (int tonic = 0; tonic < 12; tonic++)
        {
            foreach (var mode in new[] { KeyMode.Major, KeyMode.Minor })
            {
                var profile = mode == KeyMode.Major ? MajorProfile : MinorProfile;
                var rotated = new double[12];
                for (int pc = 0; pc < 12; pc++) rotated[pc] = profile[Chord.Mod12(pc - tonic)];
                double r = Pearson(pitchClassHistogram, rotated);
                if (r > bestScore) { bestScore = r; best = new MusicalKey(tonic, mode); }
            }
        }
        return best;
    }

    private static double Pearson(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average();
        double sxy = 0, sxx = 0, syy = 0;
        for (int i = 0; i < x.Length; i++)
        {
            sxy += (x[i] - mx) * (y[i] - my);
            sxx += (x[i] - mx) * (x[i] - mx);
            syy += (y[i] - my) * (y[i] - my);
        }
        return sxx > 0 && syy > 0 ? sxy / Math.Sqrt(sxx * syy) : 0;
    }
}
