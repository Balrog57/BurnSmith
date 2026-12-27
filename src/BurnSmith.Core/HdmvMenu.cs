using System.Globalization;
using BurnSmith.Core.Disc;
using BurnSmith.Core.Menu;

namespace BurnSmith.Core;

/// <summary>
/// The menu as native Blu-ray navigation (HDMV) instead of the BD-J program: what every player runs without Java, with less than the BD-J menu can do.
/// Each page is a playlist of its own: the page's picture as a short video (with the menu music when there is some), and over it an Interactive
/// Graphics stream (<see cref="IgStream"/>) that only draws the selected button's highlight and the dot of the audio / subtitle in use. Buttons set
/// registers and jump; three kinds of movie objects do the rest: First Playback, the Top Menu (plays the page the register names) and one per title.
/// Not here, by design of this first version: a moving background (the pages are still pictures), the pop-up menu over the film, and a choice of
/// audio or subtitle that changes a film already playing (it applies when a title starts).
/// </summary>
public static class HdmvMenu
{
    /// <summary>Playlist of the first page, the others follow; each page takes two clips from <see cref="FirstClip"/> (its video, its graphics).</summary>
    public const int FirstPlaylist = 100, FirstClip = 1000;

    /// <summary>Seconds of video behind a page without music: the player then holds the last picture for as long as the page stays.</summary>
    const int StillSeconds = 5;

    // registers: the playlist of the page to show, the button to select on it (0 = its first), the audio and subtitle streams chosen (subtitle 0 = off),
    // the chapter mark to start the title at, whether the next title follows this one, and a scratch one
    public const int Page = 10, Selected = 11; // GPRs: the page shown, the button selected there (index + 1)
    const int Audio = 12, Subtitle = 13, Chapter = 14, Chain = 15, Scratch = 16, CurrentAudio = 17, CurrentSubtitle = 18;

    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>What the BD-J menu would do with this design and a native menu does not: HDMV now supports animated backgrounds and pop-up menus.</summary>
    public static List<string> LeftOut(MenuDesign menu) => [];

    /// <summary>Scales straight ARGB graphics luminance for SDR-in-HDR display (ITU-R BT.2408: 203 nits reference white out of 400 nits max).</summary>
    public static uint[] ScaleArgbForHdr(uint[] argb, int nits)
    {
        if (nits is <= 0 or >= 400) return argb;
        var factor = Math.Clamp(nits, 80, 400) / 400.0;
        var scaled = new uint[argb.Length];
        for (var i = 0; i < argb.Length; i++)
        {
            var c = argb[i];
            var a = c & 0xFF000000u;
            var r = (uint)Math.Clamp((int)Math.Round(((c >> 16) & 255) * factor), 0, 255);
            var g = (uint)Math.Clamp((int)Math.Round(((c >> 8) & 255) * factor), 0, 255);
            var b = (uint)Math.Clamp((int)Math.Round((c & 255) * factor), 0, 255);
            scaled[i] = a | (r << 16) | (g << 8) | b;
        }
        return scaled;
    }

    /// <summary>Builds a native HDMV in-mux Interactive Graphics pop-up bar for a movie playlist (Resume, Main Menu, quick audio/subtitle toggles).</summary>
    internal static string BuildPopupIgs(BluRayJob job, int playlist, int audioCount, int subCount, int chapters, string tsMuxerFps, string work)
    {
        var menu = job.Menu!;
        var (_, videoH) = BluRay.VideoSize(job);
        var scale = Math.Min(1, videoH / 1080.0);
        int Px(int v) => MenuRenderer.Px(v, scale);
        var (planeW, planeH) = (Px(MenuBuilder.W), Px(MenuBuilder.H));

        var pop = menu.PopupLayout ?? new();
        var labels = new List<(string Text, List<byte[]> Commands)>();
        if (pop.ShowResume)
            labels.Add((string.IsNullOrWhiteSpace(menu.ResumeLabel) ? "Reprendre" : menu.ResumeLabel, [Nav.PopupOff()]));
        if (pop.ShowMainMenu)
            labels.Add((string.IsNullOrWhiteSpace(menu.MainMenuLabel) ? "Menu principal" : menu.MainMenuLabel, [Nav.PopupOff(), Nav.JumpTitle(0)]));
        if (pop.ShowSettings)
        {
            for (var a = 1; a <= Math.Min(audioCount, 3); a++)
                labels.Add(($"Audio {a}", [Nav.Set(Audio, a), Nav.SelectStreams(audio: a), Nav.PopupOff()]));
            if (subCount > 0)
            {
                labels.Add(("Sous-titres : Non", [Nav.Set(Subtitle, 0), Nav.SelectStreams(subtitle: 0), Nav.PopupOff()]));
                for (var s = 1; s <= Math.Min(subCount, 2); s++)
                    labels.Add(($"Sous-titre {s}", [Nav.Set(Subtitle, s), Nav.SelectStreams(subtitle: s), Nav.PopupOff()]));
            }
        }
        var custom=pop.Actions(playlist,chapters,audioCount,subCount);
        if(custom.Count>0)
        {
            labels.Clear();
            foreach(var (label,a) in custom)
            {
                List<byte[]> commands=a.Kind switch
                {
                    "chapter"=>[Nav.PopupOff(),Nav.LinkMark(a.Mark)],
                    "menu"=>[Nav.PopupOff(),Nav.JumpTitle(0)],
                    "audio"=>[Nav.Set(Audio,a.Mark),Nav.SelectStreams(audio:a.Mark),Nav.PopupOff()],
                    "sub"=>[Nav.Set(Subtitle,a.Mark),Nav.SelectStreams(subtitle:a.Mark),Nav.PopupOff()],
                    _=>[Nav.PopupOff()]
                };
                labels.Add((label,commands));
            }
        }
        if (labels.Count == 0)
            labels.Add((string.IsNullOrWhiteSpace(menu.ResumeLabel) ? "Reprendre" : menu.ResumeLabel, [Nav.PopupOff()]));

        var dock = (pop.Dock ?? "bottom").Trim().ToLowerInvariant();
        var vertical = dock is "left" or "right";
        var btnH = Px(Math.Clamp(pop.ButtonHeight, 52, 160));
        var btnW = vertical ? Px(Math.Clamp(pop.ButtonWidth, 160, 420))
            : Math.Clamp((planeW - Px(160)) / Math.Max(1, labels.Count) - Px(16), Px(140), Px(Math.Clamp(pop.ButtonWidth, 160, 460)));
        var gap = Px(14);
        if(vertical) btnH=Math.Min(btnH,(planeH-Px(80)-(labels.Count-1)*gap)/labels.Count);
        var shade = (byte)Math.Clamp((int)Math.Round(menu.PopupShade * 2.55), 80, 235);
        var nits = job.Uhd ? menu.HdrGraphicsNits : 0;

        var buttons = MenuRenderer.Sta(() =>
        {
            var list = new List<IgButton>(labels.Count);
            if (vertical)
            {
                var x = dock == "left" ? Px(40) : Math.Max(Px(40), planeW - btnW - Px(40));
                var totalH = labels.Count * btnH + (labels.Count - 1) * gap;
                var startY = Math.Max(Px(40), (planeH - totalH) / 2);
                for (var i = 0; i < labels.Count; i++)
                {
                    var id = i + 1;
                    var y = startY + i * (btnH + gap);
                    var normal = MakePopupButton(labels[i].Text, btnW, btnH, shade, false, menu.Font, pop.FocusColor is { Length: > 0 } ? pop.FocusColor : menu.Accent, nits, pop.Fill);
                    var selected = MakePopupButton(labels[i].Text, btnW, btnH, Math.Min((byte)245, (byte)(shade + 35)), true, menu.Font, pop.FocusColor is { Length: > 0 } ? pop.FocusColor : menu.Accent, nits, pop.Fill);
                    var up = i > 0 ? id - 1 : labels.Count;
                    var down = i < labels.Count - 1 ? id + 1 : 1;
                    list.Add(new IgButton(id, x, y, btnW, btnH, selected, normal, up, down, id, id, labels[i].Commands));
                }
            }
            else
            {
                var totalW = labels.Count * btnW + (labels.Count - 1) * gap;
                var startX = Math.Max(Px(40), (planeW - totalW) / 2);
                var y = dock == "top" ? Px(48) : planeH - btnH - Px(56);
                for (var i = 0; i < labels.Count; i++)
                {
                    var id = i + 1;
                    var x = startX + i * (btnW + gap);
                    var normal = MakePopupButton(labels[i].Text, btnW, btnH, shade, false, menu.Font, pop.FocusColor is { Length: > 0 } ? pop.FocusColor : menu.Accent, nits, pop.Fill);
                    var selected = MakePopupButton(labels[i].Text, btnW, btnH, Math.Min((byte)245, (byte)(shade + 35)), true, menu.Font, pop.FocusColor is { Length: > 0 } ? pop.FocusColor : menu.Accent, nits, pop.Fill);
                    var left = i > 0 ? id - 1 : labels.Count;
                    var right = i < labels.Count - 1 ? id + 1 : 1;
                    list.Add(new IgButton(id, x, y, btnW, btnH, selected, normal, id, id, left, right, labels[i].Commands));
                }
            }
            return list;
        });

        var igsPath = Path.Combine(work, $"hdmv_popup_{playlist}.igs");
        File.WriteAllBytes(igsPath, IgStream.Write(planeW, planeH, IgStream.RateCode(tsMuxerFps), buttons, 1, inMuxPopup: true));
        return igsPath;
    }

    static uint[] MakePopupButton(string text, int w, int h, byte alpha, bool focused, string font, string accent, int hdrNits, string fill)
    {
        var argb = MenuRenderer.PopupButtonPixels(text, w, h, alpha, focused, font, accent, fill);
        return hdrNits > 0 ? ScaleArgbForHdr(argb, hdrNits) : argb;
    }

    internal static void Add(BluRayJob job, IReadOnlyList<MenuPage> pages, int mainCount, int defaultSubtitle,
                             IReadOnlyList<(int AudioCount, IReadOnlyList<int> Visible, IReadOnlyList<(int Audio, int Sub)> Forced)> tracks,
                             bool intro, string work, Action<string> log,
                             IReadOnlyList<(string File, IReadOnlyList<double> Chapters, double Duration)>? titleSources = null)
    {
        var menu = job.Menu!;
        log("menu: HDMV");
        foreach (var missing in LeftOut(menu)) log($"menu HDMV : pas de {missing}");
        var (videoW, videoH) = BluRay.VideoSize(job);
        var scale = Math.Min(1, videoH / 1080.0); // the graphics plane is 1920x1080 on a 4K disc too
        int Px(int v) => MenuRenderer.Px(v, scale);
        var (planeW, planeH) = (Px(MenuBuilder.W), Px(MenuBuilder.H));
        var hasSounds = menu.Sounds != null && !string.IsNullOrWhiteSpace(menu.Sounds.Pack) && !menu.Sounds.Pack.Equals("none", StringComparison.OrdinalIgnoreCase);
        if (hasSounds) BluRay.WriteSoundFiles(job, "HDMV", log);

        var mediaCache = new Dictionary<BluRay.MediaSpec, (bool Animated, int Seconds, string? MusicWav, string? MusicFile, string Fps, string Declared)>();
        (bool Animated, int Seconds, string? MusicWav, string? MusicFile, string Fps, string Declared) PrepareSpec(BluRay.MediaSpec spec, int tag)
        {
            if (mediaCache.TryGetValue(spec, out var cached)) return cached;
            var dSpec = spec.ToDesign(menu);
            var musicFile = dSpec.ExistingMusic();
            var anim = dSpec.Loop && job.Titles.Count > 0;
            var (baseFps, baseDecl) = BluRay.DiscRate(0, videoH);
            var secs = musicFile == null && !anim ? StillSeconds : BluRay.LoopLength(dSpec, BluRay.MaxLoopSeconds);
            string? musicWav = null;
            if (musicFile != null)
            {
                musicWav = BluRay.PrepareMusic(dSpec, musicFile, secs, Path.Combine(work, $"hdmv_snd_{tag}"), log);
                log($"menu: music from {Path.GetFileName(musicFile)}, {secs}s");
            }
            else if (anim) log($"menu: animated HDMV background ({secs}s)");
            return mediaCache[spec] = (anim, secs, musicWav, musicFile, baseFps, baseDecl);
        }

        var pageSpecs = pages.Select(p => BluRay.MediaSpec.From(menu, menu.MediaFor(p.Id))).ToList();
        var art = MenuRenderer.Sta(() => (
            Backgrounds: pages.Select((p, k) => pageSpecs[k].Loop && job.Titles.Count > 0 ? MenuRenderer.Overlay(menu, p, scale) : MenuRenderer.Background(menu, p, scale)).ToList(),
            Focus: pages.Select(p => p.Buttons.Select(b =>
            {
                var px = MenuRenderer.Pixels(MenuRenderer.Focus(menu, p, b, scale));
                return job.Uhd && menu.HdrGraphicsNits is > 0 and < 400 ? (ScaleArgbForHdr(px.Argb, menu.HdrGraphicsNits), px.W, px.H) : px;
            }).ToList()).ToList(),
            Activated: pages.Select(p => p.Buttons.Select(b =>
            {
                if (b.DvdSelectImage == null) return ((uint[] Argb, int W, int H)?)null;
                var px = MenuRenderer.Pixels(MenuRenderer.Activated(menu, p, b, scale));
                return job.Uhd && menu.HdrGraphicsNits is > 0 and < 400 ? (ScaleArgbForHdr(px.Argb, menu.HdrGraphicsNits), px.W, px.H) : px;
            }).ToList()).ToList(),
            Marker: MenuRenderer.Pixels(MenuRenderer.Marker(menu, MenuBuilder.MarkerSize, scale))));
        var playlists = pages.Select((p, k) => (p.Id, Playlist: FirstPlaylist + k)).ToDictionary(x => x.Id, x => x.Playlist);
        var play = job.Playback ?? new PlaybackOptions();

        for (var k = 0; k < pages.Count; k++)
        {
            var page = pages[k];
            var spec = pageSpecs[k];
            var prep = PrepareSpec(spec, k);
            var animated = prep.Animated;
            var seconds = prep.Seconds;
            var music = prep.MusicWav;
            var (fps, declared) = (prep.Fps, prep.Declared);
            var picture = Path.Combine(work, $"hdmv_{page.Id}.{(animated ? "png" : "jpg")}");
            File.WriteAllBytes(picture, art.Backgrounds[k]);
            var ts = Path.Combine(work, $"hdmv_{page.Id}.ts");
            var args = new List<string> { "-y", "-v", "warning" };
            var hasAudio = music != null;
            var thumbClips = !animated && menu.AnimatedThumbs && titleSources != null ? BluRay.BluRayThumbnailClips(page, titleSources) : [];
            if (thumbClips.Count > 0)
            {
                (_, declared) = BluRay.BuildAnimatedThumbsTs(job, $"hdmv_{page.Id}", picture, thumbClips, music, seconds, work, log);
                File.Move(Path.Combine(work, $"thumbs_hdmv_{page.Id}.ts"), ts, true);
                hasAudio = true;
            }
            else if (animated)
            {
                var dSpec = spec.ToDesign(menu);
                var (_, loopSrc, _, loopInput) = BluRay.LoopSource(dSpec, job.Titles[0], seconds);
                (fps, declared) = BluRay.DiscRate(BluRay.Fps(job, loopSrc), videoH);
                var tone = !job.Uhd && BluRay.ToSdr(loopSrc.Hdr, loopSrc.Width, loopSrc.Height, videoW, loopSrc.MaxCll) is { Length: > 0 } sdr ? sdr + "," : "";
                args.AddRange(loopInput);
                args.AddRange(["-loop", "1", "-framerate", fps, "-i", picture]);
                if (music != null) args.AddRange(["-i", music]);
                else hasAudio = loopSrc.Audio.Count > 0;
                args.AddRange(["-filter_complex", $"[0:v]{tone}scale={videoW}:{videoH}:force_original_aspect_ratio=increase,crop={videoW}:{videoH},setsar=1[bg];[1:v]scale={videoW}:{videoH}[ov];[bg][ov]overlay=0:0:shortest=1[v]",
                    "-map", "[v]"]);
                if (music != null) args.AddRange(["-map", "2:a:0"]);
                else if (hasAudio) args.AddRange(["-map", "0:a:0"]);
                args.AddRange(["-t", seconds.ToString(Inv), "-r", fps]);
                args.AddRange(BluRay.MenuCodec(job.Uhd, loopSrc.Hdr, fps, videoH));
                if (hasAudio) args.AddRange(["-c:a", "ac3", "-b:a", "448k", "-ac", "2", "-ar", "48000", "-af", "apad"]);
                args.AddRange(["-sn", "-dn", ts]);
                Tools.Run(Tools.Find("ffmpeg.exe"), args, log);
            }
            else
            {
                args.AddRange(["-loop", "1", "-framerate", fps, "-i", picture]);
                if (music != null) args.AddRange(["-i", music, "-map", "0:v:0", "-map", "1:a:0"]);
                // a JPEG is full-range RGB: BT.709 like every HD picture, or the page's colours shift
                args.AddRange(["-t", seconds.ToString(Inv), "-vf", $"scale={videoW}:{videoH}:out_color_matrix=bt709", "-r", fps, "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709"]);
                args.AddRange(BluRay.MenuCodec(job.Uhd, "SDR", fps, videoH));
                if (music != null) args.AddRange(["-c:a", "ac3", "-b:a", "448k", "-ac", "2", "-ar", "48000"]);
                args.AddRange(["-sn", "-dn", ts]);
                Tools.Run(Tools.Find("ffmpeg.exe"), args, log);
            }

            var graphics = Path.Combine(work, $"hdmv_{page.Id}.igs");
            File.WriteAllBytes(graphics, Graphics(page, art.Focus[k], art.Activated[k], art.Marker, MenuBuilder.MarkerOffset(menu), scale, planeW, planeH, IgStream.RateCode(declared),
                                                  playlists, play.PlayAll, mainCount, log, hasSounds ? (byte)0 : (byte)0xFF, hasSounds ? (byte)1 : (byte)0xFF));
            var meta = Path.Combine(work, $"hdmv_{page.Id}.meta");
            var still = !animated && music == null && thumbClips.Count == 0;
            File.WriteAllLines(meta,
            [
                // the options a native menu is known to play with in libbluray: a floor on the bit rate, or a still page of a few hundred KB is read whole at
                // once and a pressed button waits for the clip's end; without music/loop the last picture is held (--final-still) and nothing restarts
                $"MUXOPT {(job.Uhd ? "--blu-ray-v3" : "--blu-ray")} --label={job.Label} --new-audio-pes --no-pcr-on-video-pid --start-time=27000000 --maxbitrate={(job.Uhd ? 86000 : 48000)} --vbv-len=950"
                    + $"{(still ? " --minbitrate=4000" : "")} --mplsOffset={FirstPlaylist + k} --m2tsOffset={FirstClip + 2 * k}{(still ? " --final-still" : "")}",
                job.Uhd ? $"V_MPEGH/ISO/HEVC, \"{ts}\", fps={declared}, track=256" : $"V_MPEG4/ISO/AVC, \"{ts}\", fps={declared}, track=256",
                .. hasAudio ? new[] { $"A_AC3, \"{ts}\", track=257" } : [],
                // subClip: the graphics in a clip of their own, loaded before the page shows, so they stay while the page's video starts again
                $"S_HDMV/IGS, \"{graphics}\", lang=eng, fps={declared}, video-width={planeW}, video-height={planeH}, subClip",
            ]);
            var dest = Path.Combine(work, "mux" + (FirstPlaylist + k));
            if (Directory.Exists(dest)) Directory.Delete(dest, true);
            void Mux() => Tools.Run(Tools.Find("tsMuxeR.exe"), [meta, dest], log);
            if (job.Uhd)
            {
                UhdCutTiming.MuxTransport(ts, Mux);
                UhdCutTiming.Finish(Path.Combine(dest, "BDMV", "STREAM", $"{FirstClip + 2 * k:00000}.m2ts"), [], true, singleLayer: true);
            }
            else Mux();
            BluRay.Merge(dest, job.OutDir);
        }
        log($"menu: {pages.Count} pages");

        // First Playback: the choices a disc starts with, the start video, then the menu or the first title
        List<byte[]> firstPlay =
        [
            Nav.Set(Audio, 1), Nav.Set(Subtitle, defaultSubtitle), Nav.Set(Page, FirstPlaylist), Nav.Set(Selected, 0), Nav.Set(Chapter, 0), Nav.Set(Chain, play.StartAtFirstTitle ? 1 : 0),
            .. intro ? new[] { Nav.PlayPlaylist(BluRay.IntroPlaylist) } : [],
            Nav.JumpTitle(play.StartAtFirstTitle ? 1 : 0),
        ];
        // Top Menu: the page of the register, again when its music ends, on the button that was selected
        var topMenu = PageLoop();
        var objects = new List<IReadOnlyList<byte[]>> { firstPlay, topMenu };
        for (var t = 1; t <= job.Titles.Count; t++)
        {
            var streams = tracks[t - 1];
            objects.Add(TitleObject(t, mainCount, streams.Forced, play, streams.AudioCount, streams.Visible));
        }
        // the remote's Top Menu key, and the end of a title that goes back to the menu: always the main page, as the BD-J menu and the DVD do (the page
        // register still named the chapters page a chapter was started from); the button remembered there only if it was one of the main page's
        objects.Add(TopMenuKey());

        var bdmv = Path.Combine(job.OutDir, "BDMV");
        var movieObject = MovieObjectFile.Write(objects, job.Uhd ? "0300" : "0200");
        var index = Bdmv.HdmvIndex(File.ReadAllBytes(Path.Combine(bdmv, "index.bdmv")), job.Titles.Count, topMenu: objects.Count - 1);
        foreach (var dir in new[] { bdmv, Path.Combine(bdmv, "BACKUP") })
        {
            File.WriteAllBytes(Path.Combine(dir, "MovieObject.bdmv"), movieObject);
            File.WriteAllBytes(Path.Combine(dir, "index.bdmv"), index);
        }
    }

    public static List<byte[]> PageLoop() => [Nav.PlayPlaylistIn(Page), Nav.CopyPlayer(Selected, 10), Nav.GoTo(0)];

    /// <summary>The Top Menu object: the main page (then the page object, 1), on the button selected there, else on its first one.</summary>
    public static List<byte[]> TopMenuKey() =>
        [Nav.IfEqual(Page, FirstPlaylist), Nav.GoTo(3), Nav.Set(Selected, 0), Nav.Set(Page, FirstPlaylist), Nav.JumpObject(1)];

    /// <summary>
    /// What title <paramref name="title"/> (1 = the first) runs: the audio and subtitle chosen in the menu (the forced track of the audio's language while
    /// subtitles are off), the film from the chapter asked for, then what the play mode says, as the BD-J menu does: the next main title when they follow
    /// each other, and after the last one the first again, the menu, or nothing (the disc stops).
    /// </summary>
    public static List<byte[]> TitleObject(int title, int mainCount, IReadOnlyList<(int Audio, int Sub)> forced, PlaybackOptions play,
                                           int audioCount = -1, IReadOnlyList<int>? subtitles = null)
    {
        var playlist = BluRay.MoviePlaylist + title - 1;
        // subtitles off: the audio alone, never "subtitle number 0"
        var c = new List<byte[]>();
        var audio = Audio;
        var subtitle = Subtitle;
        if (audioCount >= 0 && subtitles != null)
        {
            audio = CurrentAudio;
            subtitle = CurrentSubtitle;
            c.Add(Nav.Set(audio, audioCount > 0 ? 1 : 0));
            for (var i = 2; i <= audioCount; i++)
                c.AddRange([Nav.IfEqual(Audio, i), Nav.Set(audio, i)]);
            c.Add(Nav.Set(subtitle, 0));
            foreach (var index in subtitles)
                c.AddRange([Nav.IfEqual(Subtitle, index), Nav.Set(subtitle, index)]);
        }
        if (audioCount == 0)
        {
            c.Add(Nav.SelectStreams());
            foreach (var index in subtitles ?? [])
                c.AddRange([Nav.IfEqual(subtitle, index), Nav.SelectStreams(subtitle: index)]);
        }
        else
        {
            var after = c.Count + 4;
            c.AddRange([Nav.SelectStreamsIn(audio), Nav.IfEqual(subtitle, 0), Nav.GoTo(after), Nav.SelectStreamsIn(audio, subtitle)]);
        }
        if (forced.Count > 0)
        {
            c.AddRange([Nav.Set(Scratch, 0), Nav.IfEqual(subtitle, 0), Nav.Copy(Scratch, audio)]); // the audio stream when subtitles are off, else 0
            foreach (var (track, sub) in forced) c.AddRange([Nav.IfEqual(Scratch, track), Nav.SelectStreams(track, sub)]);
        }
        var at = c.Count;
        c.AddRange([Nav.IfEqual(Chapter, 0), Nav.GoTo(at + 4), Nav.PlayPlaylistAtMarkIn(playlist, Chapter), Nav.GoTo(at + 5), Nav.PlayPlaylist(playlist), Nav.Set(Chapter, 0)]);
        if (title < mainCount) c.AddRange([Nav.IfEqual(Chain, 1), Nav.JumpTitle(title + 1)]);
        if (play.PlayAll && play.StartAtFirstTitle && play.Rewind) c.AddRange([Nav.Set(Chain, 1), Nav.JumpTitle(1)]);
        else if (!play.PlayAll || play.Rewind) c.Add(Nav.JumpTitle(0));
        return c;
    }

    /// <summary>
    /// The graphics of one page. Buttons 1..n are the page's; after them one hidden button per audio / subtitle line, the dot beside it, shown when that
    /// stream is the one in use; last, an invisible button the page opens on, which runs by itself: it shows the right dots and selects the button of the
    /// <see cref="Selected"/> register (the one a title was started from, or the one selected when the music started again), else the first.
    /// </summary>
    static byte[] Graphics(MenuPage page, List<(uint[] Argb, int W, int H)> focus, List<(uint[] Argb, int W, int H)?> activated, (uint[] Argb, int W, int H) marker, int markerOffset, double scale, int planeW, int planeH,
                           int rateCode, Dictionary<string, int> playlists, bool playAll, int mainCount, Action<string> log, byte moveSound = 0xFF, byte selectSound = 0xFF)
    {
        int Px(int v) => MenuRenderer.Px(v, scale);
        int Number(string? id, int own) => id != null && page.Buttons.FindIndex(b => b.Id == id) is >= 0 and var i ? i + 1 : own;
        var count = page.Buttons.Count;
        var first = count + 1; // numbers of the dots
        var dots = page.Buttons.Select((b, i) => (Button: b, Index: i)).Where(x => x.Button.Action.Kind is "audio" or "sub").Select((x, n) => (x.Button, x.Index, Id: first + n)).ToList();
        var opener = first + dots.Count;
        // choosing a stream moves the dot of its kind at once
        IEnumerable<byte[]> Dot(MenuButton b) => dots.Where(d => d.Button.Action.Kind == b.Action.Kind).Select(d => Nav.EnableButton(d.Id, d.Button == b));

        // Where each picture goes: the highlights, then the dots. No two may share a pixel: a living-room player erases or hides buttons that overlap
        // (a software player draws them anyway). So a dot stands just left of its button's highlight, not on it as in the BD-J menu, and what still
        // overlaps is trimmed: two highlights at the middle of what they share, a highlight alone where it meets a dot.
        var boxes = new List<(uint[] Argb, int X, int Y, int W, int H)>();
        for (var i = 0; i < count; i++)
        {
            var box = MenuRenderer.FocusBox(page.Buttons[i]);
            boxes.Add(Crop(focus[i].Argb, focus[i].W, focus[i].H, Px(box.X), Px(box.Y), planeW, planeH));
        }
        foreach (var (b, _, _) in dots)
        {
            var box = MenuRenderer.FocusBox(b);
            var left = Px(box.X) - marker.W - Px(4);
            boxes.Add(Crop(marker.Argb, marker.W, marker.H, left >= 0 ? left : Px(box.X) + Px(markerOffset), Px(box.Y) + (Px(box.H) - marker.H) / 2, planeW, planeH));
        }
        Separate(boxes, count);

        var buttons = new List<IgButton>();
        for (var i = 0; i < count; i++)
        {
            var b = page.Buttons[i];
            var a = b.Action;
            var title = a.Playlist - BluRay.MoviePlaylist + 1;
            var chain = playAll && title <= mainCount ? 1 : 0;
            List<byte[]> commands = a.Kind switch
            {
                "play" => [Nav.Set(Selected, i + 1), Nav.Set(Chapter, 0), Nav.Set(Chain, chain), Nav.JumpTitle(title)],
                "chapter" => [Nav.Set(Selected, i + 1), Nav.Set(Chapter, a.Mark), Nav.Set(Chain, chain), Nav.JumpTitle(title)],
                "playall" => [Nav.Set(Selected, i + 1), Nav.Set(Chapter, 0), Nav.Set(Chain, 1), Nav.JumpTitle(title)],
                "audio" => [Nav.Set(Audio, a.Mark), .. Dot(b)],
                "sub" => [Nav.Set(Subtitle, a.Mark), .. Dot(b)],
                // a page this disc does not have: the first one
                _ => [Nav.Set(Selected, 0), Nav.Set(Page, playlists.GetValueOrDefault(a.Page ?? "", FirstPlaylist)), Nav.JumpObject(1)],
            };
            if (b.PlaySubtitle is int sub) commands.Insert(0,Nav.Set(Subtitle,sub));
            if (b.PlayAudio is int audio) commands.Insert(0,Nav.Set(Audio,audio));
            var (argb, x, y, w, h) = boxes[i];
            uint[]? actArgb = null;
            if (activated[i] is { } ab)
            {
                var r = MenuRenderer.FocusBox(page.Buttons[i]);
                var cropped = Crop(ab.Argb, ab.W, ab.H, Px(r.X), Px(r.Y), planeW, planeH);
                if (cropped.W == w && cropped.H == h) actArgb = cropped.Argb;
            }
            buttons.Add(new IgButton(i + 1, x, y, w, h, argb, null, Number(b.Up, i + 1), Number(b.Down, i + 1), Number(b.Left, i + 1), Number(b.Right, i + 1), commands, Activated: actArgb, MoveSound: moveSound, SelectSound: selectSound));
        }
        foreach (var (_, _, id) in dots)
        {
            var (argb, x, y, w, h) = boxes[id - 1];
            buttons.Add(new IgButton(id, x, y, w, h, null, argb, id, id, id, id, [], Enabled: false));
        }
        var start = Math.Min(1, count); // a page without button keeps the opener selected
        var blank = new uint[16 * 12];
        buttons.Add(new IgButton(opener, 0, 0, 16, 12, blank, blank, start == 0 ? opener : 1, start == 0 ? opener : 1, start == 0 ? opener : 1, start == 0 ? opener : 1,
        [
            .. dots.Select(d => Nav.EnableButton(d.Id, false)),
            .. dots.SelectMany(d => new[] { Nav.IfEqual(d.Button.Action.Kind == "audio" ? Audio : Subtitle, d.Button.Action.Mark), Nav.EnableButton(d.Id) }),
            .. start == 0 ? Array.Empty<byte[]>() : [Nav.IfEqual(Selected, 0), Nav.Set(Selected, 1), Nav.SelectButtonIn(Selected)],
        ], Auto: true));

        // a player decodes a page's pictures into 16 MB: said, not refused (a page of large highlights still plays in software players)
        var pixels = buttons.Where(b => b.Selected != null).Sum(b => (long)b.W * b.H);
        if (pixels > 16 << 20) log($"warning: page {page.Id}: its highlights are {pixels >> 20} MB of pictures, more than the 16 MB a player decodes at once");
        return IgStream.Write(planeW, planeH, rateCode, buttons, opener);
    }

    /// <summary>
    /// Trims the pictures until no two overlap. The first <paramref name="highlights"/> give way to each other half and half, on the side where they share
    /// the least; the others (dots) are kept whole and the highlight under one loses the smallest side that frees it.
    /// </summary>
    public static void Separate(List<(uint[] Argb, int X, int Y, int W, int H)> boxes, int highlights)
    {
        void Keep(int i, int x0, int y0, int x1, int y1)
        {
            var (argb, x, y, w, h) = boxes[i];
            (x0, y0, x1, y1) = (Math.Max(x0, x), Math.Max(y0, y), Math.Min(x1, x + w), Math.Min(y1, y + h));
            if (x1 - x0 < 8 || y1 - y0 < 8) return; // shortcut: a highlight that would vanish stays whole and overlaps, never seen on a real template
            var cut = new uint[(x1 - x0) * (y1 - y0)];
            for (var row = y0; row < y1; row++) Array.Copy(argb, (row - y) * w + x0 - x, cut, (row - y0) * (x1 - x0), x1 - x0);
            boxes[i] = (cut, x0, y0, x1 - x0, y1 - y0);
        }
        const int All = int.MaxValue;
        for (var i = 0; i < highlights; i++)
            for (var j = i + 1; j < boxes.Count; j++)
            {
                var (a, b) = (boxes[i], boxes[j]);
                int x0 = Math.Max(a.X, b.X), x1 = Math.Min(a.X + a.W, b.X + b.W), y0 = Math.Max(a.Y, b.Y), y1 = Math.Min(a.Y + a.H, b.Y + b.H);
                if (x0 >= x1 || y0 >= y1) continue;
                if (j >= highlights) // a dot: the side of the highlight that costs it the least
                {
                    int left = (b.X + b.W - a.X) * a.H, right = (a.X + a.W - b.X) * a.H, top = (b.Y + b.H - a.Y) * a.W, bottom = (a.Y + a.H - b.Y) * a.W;
                    var least = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
                    if (least == left) Keep(i, b.X + b.W, 0, All, All);
                    else if (least == right) Keep(i, 0, 0, b.X, All);
                    else if (least == top) Keep(i, 0, b.Y + b.H, All, All);
                    else Keep(i, 0, 0, All, b.Y);
                }
                else if (x1 - x0 < y1 - y0) // side by side
                {
                    var middle = (x0 + x1) / 2;
                    if (a.X <= b.X) { Keep(i, 0, 0, middle, All); Keep(j, middle, 0, All, All); } else { Keep(j, 0, 0, middle, All); Keep(i, middle, 0, All, All); }
                }
                else // one above the other
                {
                    var middle = (y0 + y1) / 2;
                    if (a.Y <= b.Y) { Keep(i, 0, 0, All, middle); Keep(j, 0, middle, All, All); } else { Keep(j, 0, 0, All, middle); Keep(i, 0, middle, All, All); }
                }
            }
    }

    /// <summary>The part of a picture placed at <paramref name="x"/>, <paramref name="y"/> that lies on the screen (a highlight's margin can pass the edge), at least 8 pixels a side.</summary>
    internal static (uint[] Argb, int X, int Y, int W, int H) Crop(uint[] argb, int w, int h, int x, int y, int planeW, int planeH)
    {
        int x0 = Math.Clamp(x, 0, planeW - 8), y0 = Math.Clamp(y, 0, planeH - 8);
        int x1 = Math.Clamp(Math.Max(x + w, x0 + 8), 8, planeW), y1 = Math.Clamp(Math.Max(y + h, y0 + 8), 8, planeH);
        if (x0 == x && y0 == y && x1 == x + w && y1 == y + h) return (argb, x, y, w, h);
        var cut = new uint[(x1 - x0) * (y1 - y0)];
        for (var row = Math.Max(y0, y); row < Math.Min(y1, y + h); row++)
            for (var col = Math.Max(x0, x); col < Math.Min(x1, x + w); col++)
                cut[(row - y0) * (x1 - x0) + col - x0] = argb[(row - y) * w + col - x];
        return (cut, x0, y0, x1 - x0, y1 - y0);
    }
}
