using BurnSmith.Core;
using System.IO;

namespace BurnSmith.Tests;

public class UhdCutTimingTests
{
    [Theory]
    [InlineData(54000540, 60, 54000600)]
    [InlineData(8589934591, 1, 0)]
    [InlineData(0, -1, 8589934591)]
    [InlineData(32760, 12, 32772)]
    public void ShiftPreservesPesPrefixAndMarkers(long initial, int delta, long expected)
    {
        static byte[] Encode(long t) => [
            (byte)(0x31 | (t >> 30) << 1),
            (byte)(t >> 22), (byte)((t >> 14) | 1),
            (byte)(t >> 7), (byte)((t << 1) | 1)];
        var encoded = Encode(initial);
        UhdCutTiming.ShiftTimestamp(encoded, delta);
        Assert.Equal(Encode(expected), encoded);
    }

    [Fact]
    public void IndexedDolbyCutCannotLoseTheLastReorderedPts()
    {
        var check = new DynamicHdrCheck("Dolby Vision", 2, 24, 0, 1, requirePts: true);
        for (int i = 0; i < 2; i++)
        {
            check.ReadFrame($"frame|stream_index=0|pts={3750 * i}|pkt_pos=1234");
            var clock = i == 0 ? "pts=0|pkt_pos=192" : "pts=N/A|pkt_pos=N/A";
            check.ReadFrame($"frame|stream_index=1|{clock}|side_data_type=Dolby Vision RPU Data");
        }
        Assert.Throws<InvalidDataException>(check.Complete);
    }
}
