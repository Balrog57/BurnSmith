using System.Globalization;
using BurnSmith.Core.DvdVideo;

namespace BurnSmith.Core;

public static class DiscTiming
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static List<Spu.Picture> RepeatAtChapters(IEnumerable<Spu.Picture> pictures, IReadOnlyList<double> marks)
    {
        var result = new List<Spu.Picture>();
        foreach (var original in pictures)
        {
            var cue = original;
            foreach (var at in marks)
            {
                if (at <= cue.Start || cue.End is not double end || end - at <= .5) continue;
                result.Add(cue with { End = at });
                cue = cue with { Start = at };
            }
            result.Add(cue);
        }
        return [.. result.OrderBy(p => p.Start)];
    }

    public static void ForceChapters(List<string> args, IEnumerable<double> chapters)
    {
        var times = string.Join(",", chapters.Where(t => t > 0).Select(t => t.ToString("0.######", Inv)));
        if (times.Length > 0) args.AddRange(["-force_key_frames", times]);
    }

    public static int RetryRate(int current, int target, double seconds, long bytes)
    {
        var budget = target * 125d * seconds;
        if (bytes <= 0 || budget <= 0) throw new InvalidOperationException("Invalid video budget");
        return bytes <= budget * 1.01 ? current : Math.Max(1, (int)(current * .99 * budget / bytes));
    }

    public static long VideoBytes(string file)
    {
        long bytes = 0;
        Tools.Run(Tools.Find("ffprobe.exe"), ["-v","error","-select_streams","v:0","-show_entries","packet=size","-of","csv=p=0",file],
            consumeStdout: line => { if (int.TryParse(line.Split(',')[0], out int size)) bytes += size; });
        return bytes;
    }

    // Decode every frame. Sampling keyframes misses short inserts. Keep only the first mismatch.
    public static string? FormatChange(string file)
    {
        string? first = null, change = null;
        int frame = 0;
        double period = 0;
        Tools.Run(Tools.Find("ffprobe.exe"), ["-v","error","-select_streams","v:0","-show_frames",
            "-show_entries","frame=width,height,duration_time,interlaced_frame:frame_side_data=","-of","compact=p=0",file],
            consumeStdout: line =>
            {
                if (change != null || !line.Contains("width=")) return;
                frame++;
                var values=line.Split('|');
                if(values.FirstOrDefault(v=>v.StartsWith("duration_time=")) is string duration
                    && double.TryParse(duration.AsSpan(14),Inv,out var seconds) && seconds>0)
                {
                    if(period==0) period=seconds;
                    // At 23.976 fps timestamps may alternate by one 90 kHz tick.
                    if(Math.Abs(period-seconds)>.000015)
                        change=$"Image {frame} : durée {period:0.######} → {seconds:0.######} s";
                }
                var signature = string.Join("|", values.Where(v => v.StartsWith("width=") || v.StartsWith("height=")
                    || v.StartsWith("interlaced_frame=")));
                first ??= signature;
                if (first != signature) change =  $"Image {frame} : {first} -> {signature}";
            });
        if (first == null) throw new InvalidDataException("No decoded frames: " + file);
        return change;
    }
}
