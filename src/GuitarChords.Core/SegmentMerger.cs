namespace GuitarChords.Core;

public static class SegmentMerger
{
    /// <summary>
    /// Joins consecutive segments that carry the same chord. Confidence is the duration-weighted mean.
    /// Segments with no duration are dropped.
    /// </summary>
    public static List<ChordSegment> Merge(IEnumerable<ChordSegment> segments)
    {
        var result = new List<ChordSegment>();
        foreach (var segment in segments.Where(s => s.End > s.Start).OrderBy(s => s.Start))
        {
            if (result.Count > 0 && result[^1].Chord == segment.Chord && result[^1].End >= segment.Start)
            {
                var last = result[^1];
                double w1 = last.Duration.TotalSeconds, w2 = segment.Duration.TotalSeconds;
                double confidence = (last.Confidence * w1 + segment.Confidence * w2) / (w1 + w2);
                result[^1] = last with { End = segment.End, Confidence = confidence };
            }
            else
            {
                result.Add(segment);
            }
        }
        return result;
    }
}
