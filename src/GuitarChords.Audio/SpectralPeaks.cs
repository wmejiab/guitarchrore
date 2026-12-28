namespace GuitarChords.Audio;

public readonly record struct SpectralPeak(double Frequency, double Magnitude);

public static class SpectralPeaks
{
    /// <summary>
    /// Finds local maxima (over ±<paramref name="neighborhood"/> bins) within a frequency band,
    /// refined with parabolic interpolation on log magnitude. Requiring a maximum over ±2 bins
    /// rejects the Hann window side lobes.
    /// </summary>
    public static List<SpectralPeak> Find(
        float[] magnitudes, Stft stft, int sampleRate, double minHz, double maxHz,
        double relativeThresholdDb, double absoluteFloor, int neighborhood = 2)
    {
        var peaks = new List<SpectralPeak>();
        int lo = Math.Max(neighborhood, (int)Math.Floor(minHz * stft.WindowSize / sampleRate));
        int hi = Math.Min(magnitudes.Length - 1 - neighborhood, (int)Math.Ceiling(maxHz * stft.WindowSize / sampleRate));
        if (hi <= lo) return peaks;

        float max = 0;
        for (int k = lo; k <= hi; k++) max = Math.Max(max, magnitudes[k]);
        double threshold = Math.Max(absoluteFloor, max * Math.Pow(10, relativeThresholdDb / 20));
        if (max <= threshold) return peaks;

        for (int k = lo; k <= hi; k++)
        {
            float m = magnitudes[k];
            if (m < threshold) continue;

            bool isMax = true;
            for (int j = 1; j <= neighborhood && isMax; j++)
                isMax = m > magnitudes[k - j] && m >= magnitudes[k + j];
            if (!isMax) continue;

            double a = Math.Log(magnitudes[k - 1] + 1e-12);
            double b = Math.Log(m + 1e-12);
            double c = Math.Log(magnitudes[k + 1] + 1e-12);
            double denom = a - 2 * b + c;
            double p = denom < 0 ? 0.5 * (a - c) / denom : 0;
            p = Math.Clamp(p, -0.5, 0.5);
            double logMag = b - 0.25 * (a - c) * p;

            peaks.Add(new SpectralPeak(stft.BinFrequency(k + p, sampleRate), Math.Exp(logMag)));
        }
        return peaks;
    }
}
