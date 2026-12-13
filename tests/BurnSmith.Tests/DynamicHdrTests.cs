using System.IO;
using BurnSmith.Core;

namespace BurnSmith.Tests;

public class DynamicHdrTests
{
    const string Rpu = "|side_data_type=Dolby Vision RPU Data";
    const string Plus = "|side_data_type=HDR Dynamic Metadata SMPTE2094-40 (HDR10+)";

    static string Frame(int track, long pts) => $"frame|stream_index={track}|pts={pts}|pkt_pos=1234";

    [Theory]
    [InlineData(36, true)]
    [InlineData(35, false)]
    [InlineData(37, false)]
    public void Hdr10PlusRequiresSourceCountEvenWhenEveryFrameHasMetadata(int frames, bool valid)
    {
        var check = new DynamicHdrCheck("HDR10+", 36, 24000.0 / 1001, 0, -1);
        for (int i = 0; i < frames; i++)
            check.ReadFrame(Frame(0, 54000000 + i * 90000L * 1001 / 24000) + Plus);
        if (valid) check.Complete();
        else Assert.Throws<InvalidDataException>(check.Complete);
    }

    [Theory]
    [InlineData(24, 24, 0, true)]
    [InlineData(25, 0, 0, false)]
    [InlineData(25, 25, 0, false)]
    [InlineData(24, 23, 0, false)]
    [InlineData(24, 24, 3750, false)]
    public void DolbyVisionRequiresBothLayersOnOneClock(int pictures, int records, int offset, bool valid)
    {
        var check = new DynamicHdrCheck("Dolby Vision", 24, 24, 0, 1);
        for (int i = 0; i < pictures; i++)
        {
            check.ReadFrame(Frame(0, i * 3750));
            if (i < records) check.ReadFrame(Frame(1, i * 3750 + offset) + Rpu);
        }
        if (valid) check.Complete();
        else Assert.Throws<InvalidDataException>(check.Complete);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Plus + Plus)]
    public void MetadataMustAppearExactlyOncePerPicture(string data)
    {
        var check = new DynamicHdrCheck("HDR10+", 1, 24, 0, -1);
        check.ReadFrame(Frame(0, 0) + data);
        Assert.Throws<InvalidDataException>(check.Complete);
    }

    [Fact]
    public void OnlyOneFlushedPictureCanLackBothTimestampsAndPosition()
    {
        var check = new DynamicHdrCheck("HDR10+", 3, 24, 0, -1);
        check.ReadFrame(Frame(0, 0) + Plus);
        check.ReadFrame("frame|stream_index=0|pts=N/A|pkt_pos=N/A" + Plus);
        check.ReadFrame("frame|stream_index=0|pts=N/A|pkt_pos=N/A" + Plus);
        Assert.Throws<InvalidDataException>(check.Complete);
    }
}
