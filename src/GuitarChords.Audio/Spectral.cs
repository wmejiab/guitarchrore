namespace GuitarChords.Audio;

public static class Spectral
{
    /// <summary>
    /// Median of each frequency bin (up to <paramref name="maxBin"/>) over a window of
    /// <paramref name="width"/> frames centered on each frame: the harmonic part of a
    /// harmonic/percussive separation (Fitzgerald, 2010). Bins above maxBin are copied.
    /// </summary>
    public static float[][] MedianAlongTime(float[][] frames, int width, int maxBin)
    {
        int n = frames.Length;
        if (n == 0 || width <= 1) return frames;
        int half = width / 2;
        var result = new float[n][];
        for (int t = 0; t < n; t++) result[t] = (float[])frames[t].Clone();

        var window = new float[width];
        for (int k = 0; k <= maxBin && k < frames[0].Length; k++)
        {
            for (int t = 0; t < n; t++)
            {
                int a = Math.Max(0, t - half), b = Math.Min(n - 1, t + half);
                int count = b - a + 1;
                for (int i = 0; i < count; i++) window[i] = frames[a + i][k];
                Array.Sort(window, 0, count);
                result[t][k] = window[count / 2];
            }
        }
        return result;
    }

    /// <summary>
    /// Mean of each vector over ±<paramref name="radius"/> frames, skipping silent frames
    /// (a silent frame stays as it is).
    /// </summary>
    public static double[][] SmoothAlongTime(double[][] vectors, int radius, bool[] silent)
    {
        if (radius <= 0) return vectors;
        int n = vectors.Length;
        var result = new double[n][];
        for (int t = 0; t < n; t++)
        {
            if (silent[t]) { result[t] = vectors[t]; continue; }
            var sum = new double[vectors[t].Length];
            for (int u = Math.Max(0, t - radius); u <= Math.Min(n - 1, t + radius); u++)
            {
                if (silent[u]) continue;
                for (int i = 0; i < sum.Length; i++) sum[i] += vectors[u][i];
            }
            result[t] = sum;
        }
        return result;
    }
}
