using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using GuitarChords.Core;

namespace GuitarChords.Audio;

public sealed class FFmpegNotFoundException(string message, Exception inner) : Exception(message, inner);

/// <summary>Decodes any file FFmpeg understands to mono 32-bit float PCM.</summary>
public sealed class FFmpegAudioSource(string path, int sampleRate = FFmpegAudioSource.DefaultSampleRate, string ffmpegPath = "ffmpeg")
    : IAudioSource
{
    public const int DefaultSampleRate = 22050;

    public async Task<AudioBuffer> LoadAsync(CancellationToken ct)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Audio file not found.", path);

        var psi = new ProcessStartInfo(ffmpegPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var arg in new[]
                 {
                     "-hide_banner", "-nostdin", "-loglevel", "error",
                     "-i", path, "-vn", "-ac", "1", "-ar", sampleRate.ToString(),
                     "-f", "f32le", "-acodec", "pcm_f32le", "pipe:1",
                 })
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            throw new FFmpegNotFoundException(
                $"Could not start '{ffmpegPath}'. Install FFmpeg and make sure it is on PATH.", ex);
        }

        using var output = new MemoryStream();
        var copyTask = process.StandardOutput.BaseStream.CopyToAsync(output, ct);
        var errorTask = process.StandardError.ReadToEndAsync(ct);
        try
        {
            await Task.WhenAll(copyTask, errorTask);
            await process.WaitForExitAsync(ct);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            throw;
        }

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"FFmpeg failed ({process.ExitCode}): {errorTask.Result.Trim()}");

        var bytes = output.GetBuffer().AsSpan(0, (int)output.Length);
        var samples = MemoryMarshal.Cast<byte, float>(bytes[..(bytes.Length - bytes.Length % 4)]).ToArray();
        return new AudioBuffer(samples, sampleRate);
    }

    public static bool IsAvailable(string ffmpegPath = "ffmpeg")
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(ffmpegPath, "-version")
            {
                RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true,
            });
            if (p is null) return false;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return p.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}
