using GuitarChords.Audio;

namespace GuitarChords.Bench;

/// <summary>Recognizer configurations to compare. "baseline" is the current default; "v1" the original one.</summary>
public static class Variants
{
    private static readonly TemplateRecognizerOptions B = new();

    /// <summary>Phase 1 defaults before tuning on GuitarSet (2026-12-28).</summary>
    private static readonly TemplateRecognizerOptions V1 = B with
    {
        ChromaSmoothingFrames = 0, EmissionSharpness = 20, PeakMagnitudeExponent = 1.0, KeyPriorWeight = 0,
    };

    /// <summary>Best round-2 combination on train comp.</summary>
    private static readonly TemplateRecognizerOptions W =
        B with { ChromaSmoothingFrames = 4, EmissionSharpness = 10, PeakMagnitudeExponent = 0.5 };

    public static readonly Dictionary<string, TemplateRecognizerOptions> All = new()
    {
        // Round 3: structural options on top of W.
        ["W"] = W,
        ["W-key0.05"] = W with { KeyPriorWeight = 0.05 },
        ["W-key0.1"] = W with { KeyPriorWeight = 0.1 },
        ["W-key0.2"] = W with { KeyPriorWeight = 0.2 },
        // Beat-synchronous decoding was tried in round 3 (-1 to -9 points on train comp) and removed.

        // Round 4: retune around W + key prior 0.1.
        ["K"] = W with { KeyPriorWeight = 0.1 },
        ["K-smooth6"] = W with { KeyPriorWeight = 0.1, ChromaSmoothingFrames = 6 },
        ["K-smooth2"] = W with { KeyPriorWeight = 0.1, ChromaSmoothingFrames = 2 },
        ["K-sharp7"] = W with { KeyPriorWeight = 0.1, EmissionSharpness = 7 },
        ["K-sharp14"] = W with { KeyPriorWeight = 0.1, EmissionSharpness = 14 },
        ["K-hpss9"] = W with { KeyPriorWeight = 0.1, HarmonicMedianFrames = 9 },
        ["K-decay0.4"] = W with { KeyPriorWeight = 0.1, TemplateHarmonicDecay = 0.4 },
        ["K-stay0.98"] = W with { KeyPriorWeight = 0.1, StayProbability = 0.98 },
        ["K-nochord0.6"] = W with { KeyPriorWeight = 0.1, NoChordWeight = 0.6 },

        ["baseline"] = B,
        ["v1"] = V1,

        // Chroma features.
        ["exp0.5"] = B with { PeakMagnitudeExponent = 0.5 },
        ["exp0.3"] = B with { PeakMagnitudeExponent = 0.3 },
        ["smooth2"] = B with { ChromaSmoothingFrames = 2 },
        ["smooth4"] = B with { ChromaSmoothingFrames = 4 },
        ["hpss9"] = B with { HarmonicMedianFrames = 9 },
        ["hpss17"] = B with { HarmonicMedianFrames = 17 },
        ["bass0.3"] = B with { BassWeight = 0.3 },
        ["bass0.6"] = B with { BassWeight = 0.6 },
        ["max1000"] = B with { MaxFrequency = 1000 },
        ["max4000"] = B with { MaxFrequency = 4000 },
        ["thr-30"] = B with { PeakThresholdDb = -30 },
        ["thr-55"] = B with { PeakThresholdDb = -55 },
        ["win4096"] = B with { WindowSize = 4096, HopSize = 1024 },

        // Templates.
        ["tmpl1"] = B with { TemplateHarmonics = 1 },
        ["tmpl6-0.8"] = B with { TemplateHarmonics = 6, TemplateHarmonicDecay = 0.8 },
        ["tmpl4-0.4"] = B with { TemplateHarmonicDecay = 0.4 },

        // Decoding.
        ["stay0.9"] = B with { StayProbability = 0.9 },
        ["stay0.98"] = B with { StayProbability = 0.98 },
        ["sharp10"] = B with { EmissionSharpness = 10 },
        ["sharp40"] = B with { EmissionSharpness = 40 },
        ["nochord0.6"] = B with { NoChordWeight = 0.6 },
        ["nochord0.9"] = B with { NoChordWeight = 0.9 },
        ["noalign"] = B with { AlignToBeats = false },

        // Round 2: combinations of the round-1 winners (chosen on train comp only).
        ["smooth6"] = B with { ChromaSmoothingFrames = 6 },
        ["smooth8"] = B with { ChromaSmoothingFrames = 8 },
        ["c-smooth4-sharp10"] = B with { ChromaSmoothingFrames = 4, EmissionSharpness = 10 },
        ["c-s4-sh10-exp"] = B with { ChromaSmoothingFrames = 4, EmissionSharpness = 10, PeakMagnitudeExponent = 0.5 },
        ["c-s4-sh10-exp-hpss"] = B with
        {
            ChromaSmoothingFrames = 4, EmissionSharpness = 10, PeakMagnitudeExponent = 0.5, HarmonicMedianFrames = 9,
        },
        ["c-all"] = B with
        {
            ChromaSmoothingFrames = 4, EmissionSharpness = 10, PeakMagnitudeExponent = 0.5, HarmonicMedianFrames = 9,
            TemplateHarmonicDecay = 0.4, StayProbability = 0.98,
        },
        ["c-all-s6"] = B with
        {
            ChromaSmoothingFrames = 6, EmissionSharpness = 10, PeakMagnitudeExponent = 0.5, HarmonicMedianFrames = 9,
            TemplateHarmonicDecay = 0.4, StayProbability = 0.98,
        },
        ["c-all-sh6"] = B with
        {
            ChromaSmoothingFrames = 4, EmissionSharpness = 6, PeakMagnitudeExponent = 0.5, HarmonicMedianFrames = 9,
            TemplateHarmonicDecay = 0.4, StayProbability = 0.98,
        },
        ["c-all-sh15"] = B with
        {
            ChromaSmoothingFrames = 4, EmissionSharpness = 15, PeakMagnitudeExponent = 0.5, HarmonicMedianFrames = 9,
            TemplateHarmonicDecay = 0.4, StayProbability = 0.98,
        },
    };
}
