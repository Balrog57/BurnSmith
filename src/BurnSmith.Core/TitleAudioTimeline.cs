namespace BurnSmith.Core;

/// <summary>Maps a window of title playback to the retained sound, including silence outside the title.</summary>
public static class TitleAudioTimeline
{
    public readonly record struct Span(double? SourceStart, double Duration);

    public static IEnumerable<Span> Slice(IReadOnlyList<Clip> clips, double position, double duration, double delay)
    {
        if (duration <= 0) yield break;

        // A positive delay means the sound at title time P is the kept sound at P - delay.
        double start = position - delay, end = start + duration;
        double cursor = start, offset = 0;
        foreach (var clip in clips)
        {
            double length = clip.To - clip.From;
            if (length <= 0) continue;
            double from = Math.Max(cursor, offset), to = Math.Min(end, offset + length);
            if (to > from)
            {
                if (from > cursor) yield return new(null, from - cursor);
                yield return new(clip.From + (from - offset), to - from);
                cursor = to;
            }
            if (cursor >= end) yield break;
            offset += length;
        }
        if (cursor < end) yield return new(null, end - cursor);
    }
}
