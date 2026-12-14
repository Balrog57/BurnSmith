namespace BurnSmith.Core;

/// <summary>Check the actual UHD transport stream, including cached encodes, in presentation order.</summary>
internal sealed class DynamicHdrCheck(string hdr, int expected, double fps, int baseIndex, int enhancementIndex, bool requirePts = false)
{
    int pictures, records;
    long? first;
    bool missingBasePts, missingLayerPts;
    string? failure;

    public static void Verify(string clip, string hdr, int expected, double fps, int baseIndex, int enhancementIndex, bool requirePts = false)
    {
        var check = new DynamicHdrCheck(hdr, expected, fps, baseIndex, enhancementIndex, requirePts);
        // Keep only counters, not a feature-length dump of FFprobe's side data.
        Tools.Run(Tools.Find("ffprobe.exe"), ["-v", "error", "-err_detect", "explode", "-select_streams", "v",
            "-show_entries", "frame=stream_index,pts,pkt_pos:frame_side_data=side_data_type", "-of", "compact", clip],
            consumeStdout: check.ReadFrame);
        check.Complete();
    }

    // Called on the process output reader. Report errors on its caller's thread, after draining stdout.
    internal void ReadFrame(string line)
    {
        if (failure != null || !line.StartsWith("frame|", StringComparison.Ordinal)) return;
        var fields = line.Split('|', 5);
        if (fields.Length < 3 || !fields[1].StartsWith("stream_index=") || !int.TryParse(fields[1].AsSpan(13), out var stream)
            || !fields[2].StartsWith("pts="))
        {
            failure = "horodatage ou piste introuvable";
            return;
        }
        var isBase = stream == baseIndex;
        var dolby = hdr == "Dolby Vision";
        if (!isBase && (!dolby || stream != enhancementIndex))
        {
            failure = $"piste vidéo inattendue {stream}";
            return;
        }

        // M2TS uses a 90 kHz clock. Both layers must land on the same timeline; allow tick rounding.
        var index = isBase ? pictures++ : records;
        if (long.TryParse(fields[2].AsSpan(4), out var pts))
        {
            first ??= pts;
            if (Math.Abs(pts - first.Value - index * 90000.0 / fps) > 1.01)
                failure = $"horodatage incorrect à l’image {index + 1} de la piste {stream}";
        }
        else
        {
            // FFprobe can flush one last access unit per layer without a packet position
            // or PTS. It is still a decoded picture and must have its metadata.
            ref bool missing = ref (isBase ? ref missingBasePts : ref missingLayerPts);
            if (requirePts || index == 0 || index < expected - 16 || missing || fields[2] != "pts=N/A"
                || fields.Length < 4 || fields[3] != "pkt_pos=N/A")
                failure = $"horodatage absent à l’image {index + 1} de la piste {stream}";
            missing = true;
        }
        if (dolby && isBase) return;
        var marker = dolby ? "side_data_type=Dolby Vision RPU Data" : "SMPTE2094-40";
        var at = line.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0 || line.IndexOf(marker, at + marker.Length, StringComparison.Ordinal) >= 0)
            failure = $"métadonnées absentes ou dupliquées à l’image {index + 1}";
        else records++;
    }

    internal void Complete()
    {
        if (failure != null || expected <= 0 || pictures != expected || records != expected)
            throw new InvalidDataException($"{hdr} : {failure ?? "nombre d’images ou de métadonnées incorrect"} " +
                $"({pictures} images, {records} métadonnées, {expected} attendues).");
    }
}
