using BurnSmith.Core.Menu;

namespace BurnSmith.Core;

public sealed record TrackDecision(int Title, string File, string Type, int Index, string Source,
    string Action, string Reason, string Language = "")
{
    public override string ToString() => $"Titre {Title} · {Type} {Index} ({(Source + " " + Language).Trim()}) : {Action} — {Reason}";
}

public sealed record Preflight(string Format, bool AllowConversion, List<TrackDecision> Tracks)
{
    public string Decision => !CanBuild ? "refus" : Tracks.Any(t => t.Action == "conversion") ? "conversion" : "copie";
    public bool CanBuild => Tracks.Count > 0 && Tracks.All(t => t.Action == "copie" || AllowConversion && t.Action == "conversion");

    public void RequireReady()
    {
        if (!CanBuild) throw new InvalidDataException("Précontrôle bloqué. " +
            string.Join(Environment.NewLine, Tracks.Where(t => t.Action != "copie")));
    }

    public static Preflight Check(string format, IReadOnlyList<DiscTitle> titles, EncodeOptions enc,
        double capacity, MenuDesign? menu, Func<string, SourceInfo>? probe = null)
    {
        var sources = titles.Select(t => t.Cut((probe ?? BluRay.Probe)(t.Video))).ToList();
        return FromSources(format, titles, enc, capacity, menu, sources);
    }

    internal static Preflight FromSources(string format, IReadOnlyList<DiscTitle> titles, EncodeOptions enc,
        double capacity, MenuDesign? menu, IReadOnlyList<SourceInfo> sources)
    {
        var dvd = format == "dvd";
        var uhd = format == "uhd";
        var job = new BluRayJob(titles, "", menu, uhd, Encode: enc, CapacityGB: capacity);
        var rate = dvd ? 0 : BluRay.TargetKbps(job, sources, _ => { });
        var tracks = new List<TrackDecision>();
        var order = Enumerable.Range(0, titles.Count).Where(i => !titles[i].Intro).OrderBy(i => titles[i].Bonus).ToList();
        var lined = order.Count > 1 ? DiscTitle.LineUpSubtitles([.. order.Select(i => titles[i])], [.. order.Select(i => sources[i])]) : null;
        for (int i = 0; i < titles.Count; i++)
        {
            var t = titles[i];
            var s = sources[i];
            void Add(string type, int index, string source, string action, string reason, string language = "") =>
                tracks.Add(new(i + 1, t.Video, type, index, source, action, reason, language));

            var video = $"{s.VideoCodec} {s.Width}×{s.Height} {s.FrameRate} {s.Hdr} {s.DolbyVisionProfile}".Trim();
            var (w, h) = BluRay.SourceSize(job, s);
            var fps = BluRay.DiscRate(BluRay.Fps(job, s), h).Ffmpeg;
            if (Path.GetExtension(t.Video).ToLowerInvariant() is ".ts" or ".m2ts" && File.Exists(t.Video)
                && DiscTiming.FormatChange(t.Video) is { } change)
                Add("vidéo", 0, video, "refus", change);
            else if (s.Hdr == "Dolby Vision" && !s.DolbyVisionHdr10Base)
                Add("vidéo", 0, video, "refus", "Base HDR10 Dolby Vision non établie.");
            else if (dvd)
                Add("vidéo", 0, video, "conversion", "Le moteur DVD encode en MPEG-2 SD.");
            else if (BluRay.ConversionReason(job, t, s, rate) is not { } reason)
            {
                if (uhd && s is { Hdr: "Dolby Vision", DualLayer: false, DolbyVisionProfile: "8.1" } && t.Start == 0 && t.End == null)
                    Add("vidéo", 0, video, "copie", "Base HDR10 originale, RPU converties en profil 7 MEL et vérifiées après multiplexage.");
                else if (s.Hdr == "Dolby Vision" && !s.DualLayer)
                    Add("vidéo", 0, video, "conversion", "Base HDR10 seule, métadonnées Dolby Vision retirées.");
                else if (s.Stereo == "mvc" && (uhd || t.End != null))
                    Add("vidéo", 0, video, "refus", "La coupe ou la sortie UHD ferait perdre la vue droite MVC.");
                else Add("vidéo", 0, video, "copie", $"Flux compatible à {fps} i/s, {s.Hdr} conservé.");
            }
            else
            {
                var detail = s.Hdr is "HDR10+" or "Dolby Vision"
                    ? !uhd ? " Conversion en SDR."
                    : Math.Abs(s.Fps - BluRay.Value(fps)) >= 1e-9 ? $" Cadence modifiée, {s.Hdr} retiré."
                    : s.Hdr == "Dolby Vision" ? " Dolby Vision profil 7 MEL, RPU vérifiées après multiplexage."
                    : " HDR10+ vérifié après multiplexage." : "";
                Add("vidéo", 0, video, "conversion", $"{reason} → {w}×{h} à {fps} i/s.{detail}");
            }
            var audio = t.KeptAudio(s);
            foreach (var index in (t.Audio ?? []).Except(audio.Select(a => a.Index)))
                Add("audio", index, "", "refus", "Piste absente.");
            for (int j = 0; j < audio.Count; j++)
            {
                var a = audio[j];
                var mode = dvd ? "ac3" : BluRay.AudioMode(a, t, uhd, enc);
                var source = $"{a.Codec} {a.Profile} {a.SampleRate} Hz {Languages.ChannelLayout(a.Channels)}".Replace("  ", " ").Trim();
                if (j >= (dvd ? t.Intro ? 1 : 8 : 32))
                    Add("audio", a.Index, source, "refus", "Limite de pistes dépassée.", a.Lang);
                else if (mode is "copy" or "thd")
                    Add("audio", a.Index, source, "copie", mode == "thd" ? "TrueHD conservé, ajout du noyau AC-3." : "Flux compatible.", a.Lang);
                else Add("audio", a.Index, source, "conversion", (dvd ? "Encodage DVD" :
                    enc.NormalizeAudio || t.Volume != 100 || t.AudioVolumeFilter(a.Index) != "" ? "Traitement du volume" :
                    "Copie incompatible avec le format ou les réglages") + $" → {mode.ToUpperInvariant()} {Languages.ChannelLayout(mode == "ac3" ? Math.Min(6, a.Channels) : a.Channels)}.", a.Lang);
            }
            var kept = t.KeptSubtitles(s);
            foreach (var index in (t.Subtitles ?? []).Except(kept.Select(x => x.Index)))
                Add("sous-titre", index, "", "refus", "Piste absente.");
            var subs = lined != null && !t.Intro ? lined[order.IndexOf(i)].Concat(kept.Where(x => !x.Supported)).ToList() : kept;
            for (int j = 0; j < subs.Count; j++)
            {
                var sub = subs[j];
                if (!sub.Supported || dvd && t.Intro || j >= 32)
                    Add("sous-titre", sub.Index, sub.Codec, "refus", "Piste non prise en charge ou limite dépassée.", sub.Lang);
                else if (!dvd && sub.IsPgs && sub.Index >= 0)
                    Add("sous-titre", sub.Index, sub.Codec, "copie", "PGS compatible.", sub.Lang);
                else Add("sous-titre", sub.Index, sub.Codec, "conversion", sub.Index < 0 ? "Piste vide pour aligner les langues." :
                    dvd ? "Rendu en sous-image DVD." : "Rendu en PGS.", sub.Lang);
            }
        }
        return new(format, enc.AllowConversion, tracks);
    }
}
