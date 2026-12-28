using GuitarChords.Core;

namespace GuitarChords.Core.Tests;

public class ChordNamingTests
{
    [Theory]
    [InlineData(7, ChordQuality.Major, false, "G")]
    [InlineData(4, ChordQuality.Minor, false, "Em")]
    [InlineData(10, ChordQuality.Major, false, "A#")]
    [InlineData(10, ChordQuality.Major, true, "Bb")]
    [InlineData(6, ChordQuality.Minor, true, "Gbm")]
    public void Formats_names_with_sharps_or_flats(int root, ChordQuality quality, bool flats, string expected) =>
        Assert.Equal(expected, new Chord(root, quality).ToName(flats));

    [Fact]
    public void No_chord_is_N() => Assert.Equal("N", Chord.NoChord.ToName());

    [Fact]
    public void Pitch_classes_of_triads()
    {
        Assert.Equal([7, 11, 2], Chord.Major(7).PitchClasses());
        Assert.Equal([4, 7, 11], Chord.Minor(4).PitchClasses());
    }

    [Fact]
    public void Vocabulary_has_24_chords_plus_no_chord_and_indices_round_trip()
    {
        Assert.Equal(25, ChordVocabulary.MajMin.Count);
        for (int i = 0; i < ChordVocabulary.Count; i++)
            Assert.Equal(i, ChordVocabulary.IndexOf(ChordVocabulary.MajMin[i]));
    }
}

public class ChordLabelTests
{
    [Theory]
    [InlineData("G", 7, ChordQuality.Major)]
    [InlineData("Em", 4, ChordQuality.Minor)]
    [InlineData("F#m", 6, ChordQuality.Minor)]
    [InlineData("Bb", 10, ChordQuality.Major)]
    [InlineData("Ebm7", 3, ChordQuality.Minor)]
    [InlineData("G7", 7, ChordQuality.Major)]
    [InlineData("Cmaj7", 0, ChordQuality.Major)]
    [InlineData("D/F#", 2, ChordQuality.Major)]
    [InlineData("A:min7", 9, ChordQuality.Minor)]
    [InlineData("C:maj", 0, ChordQuality.Major)]
    [InlineData("Cadd9", 0, ChordQuality.Major)]
    public void Reduces_to_major_or_minor(string label, int root, ChordQuality quality)
    {
        Assert.True(ChordLabel.TryParseMajMin(label, out var chord));
        Assert.Equal(new Chord(root, quality), chord);
    }

    [Fact]
    public void N_is_no_chord()
    {
        Assert.True(ChordLabel.TryParseMajMin("N", out var chord));
        Assert.True(chord.IsNoChord);
    }

    [Theory]
    [InlineData("Bdim")]
    [InlineData("Caug")]
    [InlineData("Dsus4")]
    [InlineData("E5")]
    [InlineData("Bm7b5")]
    [InlineData("X")]
    [InlineData("")]
    [InlineData("H")]
    public void Rejects_labels_without_a_major_or_minor_triad(string label) =>
        Assert.False(ChordLabel.TryParseMajMin(label, out _));
}

public class MusicalKeyTests
{
    [Theory]
    [InlineData(7, KeyMode.Major, "G major", false)]
    [InlineData(5, KeyMode.Major, "F major", true)]
    [InlineData(10, KeyMode.Major, "Bb major", true)]
    [InlineData(4, KeyMode.Minor, "E minor", false)]
    [InlineData(2, KeyMode.Minor, "D minor", true)]
    [InlineData(6, KeyMode.Minor, "F# minor", false)]
    public void Names_and_spelling(int tonic, KeyMode mode, string expected, bool flats)
    {
        var key = new MusicalKey(tonic, mode);
        Assert.Equal(expected, key.ToString());
        Assert.Equal(flats, key.PrefersFlats);
        Assert.True(MusicalKey.TryParse(expected, out var parsed));
        Assert.Equal(key, parsed);
    }
}

public class SegmentMergerTests
{
    private static ChordSegment Seg(double s, double e, Chord c, double conf = 1) =>
        new(TimeSpan.FromSeconds(s), TimeSpan.FromSeconds(e), c, conf);

    [Fact]
    public void Joins_adjacent_equal_chords_with_weighted_confidence()
    {
        var merged = SegmentMerger.Merge([
            Seg(0, 1, Chord.Major(7), 1.0),
            Seg(1, 3, Chord.Major(7), 0.4),
            Seg(3, 4, Chord.Minor(4)),
        ]);

        Assert.Equal(2, merged.Count);
        Assert.Equal(TimeSpan.FromSeconds(3), merged[0].End);
        Assert.Equal(0.6, merged[0].Confidence, 6);
        Assert.Equal(Chord.Minor(4), merged[1].Chord);
    }

    [Fact]
    public void Drops_empty_segments() =>
        Assert.Single(SegmentMerger.Merge([Seg(0, 0, Chord.Major(0)), Seg(0, 1, Chord.Major(2))]));
}

public class EvaluationTests
{
    [Fact]
    public void Parses_reference_files()
    {
        var reference = ReferenceFile.Parse("# comment\n0.00 2.35 G\n\n2.35\t4.0 Em7\r\n");
        Assert.Equal(2, reference.Count);
        Assert.Equal(TimeSpan.FromSeconds(2.35), reference[0].End);
        Assert.Equal("Em7", reference[1].Label);
    }

    [Fact]
    public void Rejects_malformed_lines() =>
        Assert.Throws<FormatException>(() => ReferenceFile.Parse("0 1"));

    [Fact]
    public void Accuracy_is_the_fraction_of_time_with_the_right_chord()
    {
        var reference = ReferenceFile.Parse("0 2 G\n2 4 Em7");
        List<ChordSegment> predicted =
        [
            new(TimeSpan.Zero, TimeSpan.FromSeconds(3), Chord.Major(7), 1),
            new(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(4), Chord.Minor(4), 1),
        ];

        var result = ChordEvaluator.Evaluate(predicted, reference);

        Assert.Equal(0.75, result.Accuracy, 6);
        Assert.Equal(4, result.ScoredDuration.TotalSeconds, 6);
    }

    [Fact]
    public void Unreducible_chords_are_excluded_and_uncovered_time_counts_as_no_chord()
    {
        var reference = ReferenceFile.Parse("0 1 N\n1 2 Bdim\n2 3 C");
        List<ChordSegment> predicted = [new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), Chord.Major(0), 1)];

        var result = ChordEvaluator.Evaluate(predicted, reference);

        Assert.Equal(1.0, result.Accuracy, 6);
        Assert.Equal(1, result.ExcludedDuration.TotalSeconds, 6);
    }
}
