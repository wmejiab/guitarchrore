using NWaves.Transforms;
using NWaves.Windows;

namespace GuitarChords.Audio;

/// <summary>
/// Short-time Fourier transform with a Hann window. Frames are centered: frame i is centered on
/// sample i * hop (the signal is zero-padded by half a window at both ends).
/// Magnitudes are scaled so a sinusoid of amplitude A produces a peak of about A.
/// </summary>
public sealed class Stft
{
    private readonly RealFft _fft;
    private readonly float[] _window;
    private readonly float _scale;

    public Stft(int windowSize, int hopSize)
    {
        if (windowSize <= 0 || (windowSize & (windowSize - 1)) != 0)
            throw new ArgumentException("Window size must be a power of two.", nameof(windowSize));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));

        WindowSize = windowSize;
        HopSize = hopSize;
        _fft = new RealFft(windowSize);
        _window = Window.OfType(WindowType.Hann, windowSize);
        _scale = 2f / _window.Sum();
    }

    public int WindowSize { get; }
    public int HopSize { get; }
    public int BinCount => WindowSize / 2 + 1;

    public int FrameCount(int sampleCount) => sampleCount == 0 ? 0 : 1 + sampleCount / HopSize;

    public double FrameTimeSeconds(int frame, int sampleRate) => (double)frame * HopSize / sampleRate;

    public double BinFrequency(double bin, int sampleRate) => bin * sampleRate / WindowSize;

    public float[][] Magnitudes(float[] samples, CancellationToken ct = default)
    {
        int frames = FrameCount(samples.Length);
        var result = new float[frames][];
        var block = new float[WindowSize];
        int half = WindowSize / 2;

        for (int f = 0; f < frames; f++)
        {
            ct.ThrowIfCancellationRequested();
            int start = f * HopSize - half;
            for (int i = 0; i < WindowSize; i++)
            {
                int s = start + i;
                block[i] = s >= 0 && s < samples.Length ? samples[s] * _window[i] : 0f;
            }

            var spectrum = new float[BinCount];
            _fft.MagnitudeSpectrum(block, spectrum);
            for (int k = 0; k < spectrum.Length; k++) spectrum[k] *= _scale;
            result[f] = spectrum;
        }
        return result;
    }

    /// <summary>Root-mean-square of the raw samples covered by each frame.</summary>
    public double[] FrameRms(float[] samples)
    {
        int frames = FrameCount(samples.Length);
        var result = new double[frames];
        int half = WindowSize / 2;
        for (int f = 0; f < frames; f++)
        {
            int start = Math.Max(0, f * HopSize - half);
            int end = Math.Min(samples.Length, f * HopSize + half);
            double sum = 0;
            for (int i = start; i < end; i++) sum += samples[i] * samples[i];
            result[f] = end > start ? Math.Sqrt(sum / (end - start)) : 0;
        }
        return result;
    }
}
