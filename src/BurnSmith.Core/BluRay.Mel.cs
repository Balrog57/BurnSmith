namespace BurnSmith.Core;

public static partial class BluRay
{
    static void SetLetterbox(string rpu, int padding, Action<string> log)
    {
        var tool = Tools.Find("dovi_tool.exe");
        var summary = Tools.Run(tool,["info","-i",rpu,"--summary"]);
        if (!summary.Contains("L5 offsets: top=0, bottom=0, left=0, right=0") && summary.Contains("L5 offsets:"))
            throw new InvalidDataException("Dolby Vision : zone active préexistante à contrôler avant ajout de bandes.");
        var top = padding/2 & ~1;
        var bottom = padding-top;
        var config = new { active_area = new { presets = new[] { new { id=0,left=0,right=0,top,bottom } }, edits = new { all=0 } } };
        File.WriteAllText(rpu+".json",System.Text.Json.JsonSerializer.Serialize(config));
        Tools.Run(tool,["editor",rpu,"-j",rpu+".json","-o",rpu+".padded"]);
        File.Move(rpu+".padded",rpu,true);
        log($"Dolby Vision : zone active ajustée, bandes {top}/{bottom} px.");
    }

    // A CRA can precede pictures displayed before it. Packet numbers count decoding order.
    static (int[] Lengths, long[] Keys) PictureGroups(string path, int stream, double fps)
    {
        var packets = Tools.Run(Tools.Find("ffprobe.exe"), ["-v","error","-select_streams",$"v:{stream}",
            "-show_entries","packet=pts,flags","-of","csv=p=0",path]).Split('\n',StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s=>s.Split(',')).Where(a=>a.Length>1 && (a[1].StartsWith('K') || a[1].StartsWith('_'))).ToArray();
        if (packets.Length == 0 || !packets[0][1].StartsWith('K'))
            throw new InvalidDataException("Dolby Vision : début de GOP absent.");
        var keys = packets.Where(a=>a[1].StartsWith('K')).Select(a=>long.Parse(a[0],Inv)).ToArray();
        var starts = keys.Select(k=>(int)Math.Round((k-keys[0])*fps/90000)).Append(packets.Length).ToArray();
        var sizes = starts.Zip(starts.Skip(1),(a,b)=>b-a).ToArray();
        if (sizes.Any(n=>n<=0)) throw new InvalidDataException("Horodatage GOP Dolby Vision incohérent.");
        return (sizes,keys);
    }

    static void NeutralLayer(string video, string output, string rate, int frames)
    {
        var groups = PictureGroups(video,0,Value(rate)).Lengths;
        if (groups.Sum() != frames) throw new InvalidDataException("Nombre d’images Dolby Vision incohérent.");
        var bank = new Dictionary<int,byte[]>();
        using var target = File.Create(output);
        foreach (var size in groups)
        {
            if (!bank.TryGetValue(size,out var bytes))
            {
                var file = output + ".gop";
                try
                {
                    Tools.Run(Tools.Find("ffmpeg.exe"), ["-y","-v","error","-f","lavfi","-i",$"color=c=black:s=1920x1080:r={rate}",
                        "-frames:v",size.ToString(Inv),"-c:v","libx265","-preset","ultrafast","-pix_fmt","yuv420p10le",
                        "-x265-params",$"log-level=error:keyint={Math.Max(2,size)}:min-keyint=1:scenecut=0:bframes=3:b-adapt=0:open-gop=0:repeat-headers=1:aud=1:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc","-f","hevc",file]);
                    bank[size] = bytes = File.ReadAllBytes(file);
                }
                finally { File.Delete(file); }
            }
            target.Write(bytes);
        }
    }

    static void VerifyLayer(string clip, string expected, double fps)
    {
        var raw = expected + ".check.hevc";
        var actual = expected + ".check.bin";
        try
        {
            var bl = PictureGroups(clip,0,fps);
            var el = PictureGroups(clip,1,fps);
            if (!bl.Lengths.SequenceEqual(el.Lengths) || bl.Keys.Zip(el.Keys).Any(pair=>Math.Abs(pair.First-pair.Second)>2))
                throw new InvalidDataException("Dolby Vision : GOP désalignés après multiplexage.");
            Tools.Run(Tools.Find("ffmpeg.exe"), ["-y","-v","error","-i",clip,"-map","0:v:1","-c","copy","-f","hevc",raw]);
            Tools.Run(Tools.Find("dovi_tool.exe"), ["extract-rpu",raw,"-o",actual]);
            if (!File.ReadAllBytes(expected).AsSpan().SequenceEqual(File.ReadAllBytes(actual)))
                throw new InvalidDataException("Dolby Vision : RPU différentes après multiplexage.");
        }
        finally { File.Delete(raw); File.Delete(actual); }
    }
}
