using BurnSmith.Core;
using Span = BurnSmith.Core.TitleAudioTimeline.Span;

namespace BurnSmith.Tests;

public sealed class TitleAudioTimelineTests
{
    static readonly Clip[] Cut = [new(0, 2), new(4, 6)];

    [Fact]
    public void PositiveDelayPlaysPreviousKeptPartAfterVideoCut()
    {
        Span[] expected = [new(1.5, .5), new(4, 1.5)];
        Assert.Equal(expected, TitleAudioTimeline.Slice(Cut, 2, 2, .5));
    }

    [Fact]
    public void NegativeDelayPlaysNextKeptPartBeforeVideoCut()
    {
        Span[] expected = [new(.5, 1.5), new(4, .5)];
        Assert.Equal(expected, TitleAudioTimeline.Slice(Cut, 0, 2, -.5));
    }

    [Fact]
    public void ResumingInsideTheNextVideoClipStillUsesKeptTitleTime()
    {
        Span[] expected = [new(1.75, .25), new(4, 1.5)];
        Assert.Equal(expected, TitleAudioTimeline.Slice(Cut, 2.25, 1.75, .5));
    }

    [Fact]
    public void PadsBeforeTheFirstAndAfterTheLastKeptSamples()
    {
        Span[] before = [new(null, .5), new(0, 1.5)];
        Span[] after = [new(4.5, 1.5), new(null, .5)];
        Assert.Equal(before, TitleAudioTimeline.Slice(Cut, 0, 2, .5));
        Assert.Equal(after, TitleAudioTimeline.Slice(Cut, 2, 2, -.5));
        Assert.Equal(new[] { new Span(null, 2) }, TitleAudioTimeline.Slice(Cut, 2, 2, -8));
        Assert.Equal(new[] { new Span(null, 2) }, TitleAudioTimeline.Slice(Cut, 0, 2, 8));
    }

    [Fact]
    public void ZeroDelayAndGappedTimelineSkipRemovedSource()
    {
        Span[] expected = [new(4, 2)];
        Assert.Equal(expected, TitleAudioTimeline.Slice(Cut, 2, 2, 0));
        Assert.Equal(new[] { new Span(12, 1) }, TitleAudioTimeline.Slice([new(10, 15)], 3, 1, 1));
    }

    [Fact]
    public void AudioMayCrossMoreThanOneCutWithinAVideoClip()
    {
        Clip[] clips = [new(0, .5), new(2, 2.5), new(4, 7)];
        Span[] expected = [new(0, .5), new(2, .5), new(4, 2)];
        Assert.Equal(expected, TitleAudioTimeline.Slice(clips, 1, 3, 1));
    }
}
