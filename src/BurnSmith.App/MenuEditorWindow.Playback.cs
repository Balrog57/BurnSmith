using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using BurnSmith.Core;
using BurnSmith.Core.Menu;

namespace BurnSmith.App;

public partial class MenuEditorWindow
{
    internal sealed record PreviewTitle(DiscTitle Disc, SourceInfo Info, IReadOnlyList<AudioTrack> Audio,
        IReadOnlyList<double> Chapters);

    internal IReadOnlyList<PreviewTitle> PreviewTitles { get; set; } = [];
    internal PreviewTitle? PreviewIntro { get; set; }
    bool HasPreviewSources => PreviewTitles.Count > 0 || PreviewIntro != null;
    bool previewStarted, previewPaused;
    bool syncingPreviewAudio;
    int previewChainEnd;
    Queue<PlaybackRoute.Step>? previewQueue;
    int previewChapter;
    (string Page,string Button)? previewReturn;
    string? previewEndAction;
    int previewRepeatChapter;

    void PlayNextStep()
    {
        if (previewQueue!=null && previewQueue.TryDequeue(out var next))
        {
            previewChapter = next.Chapter;
            PlayTitle(next.Title,Math.Max(0,next.Chapter-1));
        }
        else ShowDiscMenu();
    }

    double previewPosition;
    internal bool PreviewAudioAdvancing { get; private set; }
    internal double PreviewPosition => previewPosition;
    internal string PreviewMediaStatus => DiscPreviewStatus.Text;
    internal int PreviewAudioTrack => PreviewAudioBox.SelectedIndex + 1;
    string? previewMenuPage;
    CancellationTokenSource? previewSession;
    DispatcherTimer? previewAutoStart;
    readonly System.Windows.Controls.Image previewMonitor = new() { Width = MenuBuilder.W, Height = MenuBuilder.H, IsHitTestVisible = false };

    PreviewTitle? TitleSource(int number) => number == 0 ? PreviewIntro : PreviewTitles.ElementAtOrDefault(number - 1);
    int MainPreviewTitles => content.Titles?.Count ?? 1;

    void CancelPreviewMedia(bool clearPicture)
    {
        var old = previewSession;
        previewSession = null;
        old?.Cancel();
        PreviewAudioAdvancing = false;
        if (clearPicture) previewMonitor.Source = null;
    }

    void StopDiscPreview()
    {
        previewAutoStart?.Stop();
        previewQueue = null;
        previewReturn = null;
        previewStarted = previewPaused = false;
        previewPlaying = null;
        previewMenuPage = null;
        CancelPreviewMedia(true);
    }

    void UpdatePreviewControls()
    {
        var source = previewPlaying is int number ? TitleSource(number) : null;
        PreviewEndButton.IsEnabled = previewPlaying != null;
        PreviewPauseButton.IsEnabled = source != null;
        PreviewPauseButton.Content = Loc.T(previewPaused ? "Reprendre" : "Pause");
        syncingPreviewAudio = true;
        try
        {
            PreviewAudioBox.ItemsSource = source?.Audio;
            PreviewAudioBox.SelectedIndex = source?.Audio.Count > 0 ? (audioSel <= source.Audio.Count ? audioSel - 1 : 0) : -1;
            PreviewAudioBox.Visibility = source?.Audio.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        }
        finally { syncingPreviewAudio = false; }
    }

    void StartDiscPreview()
    {
        StopDiscPreview();
        previewStarted = true;
        audioSel = 1;
        subSel = 0;
        if (PreviewIntro != null) PlayTitle(0);
        else if (Playback.StartAtFirstTitle) PlayTitle(1, through: Playback.PlayAll ? MainPreviewTitles : 0);
        else ShowDiscMenu(firstPlay: true);
    }

    void ShowDiscMenu(bool stopped = false, bool firstPlay = false)
    {
        previewAutoStart?.Stop();
        previewPlaying = null;
        previewPaused = false;
        previewMenuPage = null;
        CancelPreviewMedia(true);
        UpdatePreviewControls();
        if (stopped)
        {
            previewStarted = false;
            DiscPreviewStatus.Text = Loc.T("Lecture terminée.");
        }
        else DiscPreviewStatus.Text = Loc.T("Menu principal");
        previewQueue = null;
        if (!firstPlay && previewReturn is { } origin && shot?.Pages.Any(p=>p.Id==origin.Page) == true)
        {
            focusId = origin.Button;
            GoTo(origin.Page,false);
        }
        else if (shot?.Pages.FirstOrDefault() is { } root) GoTo(root.Id);
        previewReturn = null;
        DrawStage();
        if (firstPlay && !Hdmv && !DvdPreview && PreviewTitles.Count > 0 && Playback.AutoStartSeconds > 0)
        {
            if (previewAutoStart == null)
            {
                previewAutoStart = new DispatcherTimer();
                previewAutoStart.Tick += (_, _) => PlayTitle(1, through: Playback.PlayAll ? MainPreviewTitles : 0);
            }
            previewAutoStart.Interval = TimeSpan.FromSeconds(Math.Min(Playback.AutoStartSeconds, 300));
            previewAutoStart.Start();
        }
    }

    void PlayTitle(int number, int chapter = 0, int through = 0)
    {
        previewAutoStart?.Stop();
        var source = TitleSource(number);
        if (source == null && HasPreviewSources)
        {
            DiscPreviewStatus.Text = Loc.T("Ce titre ne fait pas partie du disque.");
            return;
        }
        previewStarted = true;
        previewMenuPage = null;
        previewPlaying = number;
        previewChainEnd = through;
        previewEndAction = null;
        previewPaused = false;
        previewPosition = source?.Chapters.ElementAtOrDefault(chapter) ?? 0;
        if (IsPreviewingPopup && shot?.Pages.FirstOrDefault() is { } root) GoTo(root.Id);
        BeginTitleMedia(clearPicture: true);
    }

    void BeginTitleMedia(bool clearPicture)
    {
        CancelPreviewMedia(clearPicture);
        UpdatePreviewControls();
        DrawStage();
        if (previewPlaying is not int number) return;
        if (TitleSource(number) is not { } source)
        {
            DiscPreviewStatus.Text = Loc.T("Ajoutez une vidéo au projet pour lire le titre.");
            return;
        }
        var session = previewSession = new CancellationTokenSource();
        _ = RunTitle(source, previewPosition, session);
    }

    async Task RunTitle(PreviewTitle source, double position, CancellationTokenSource session)
    {
        var token = session.Token;
        var disc = source.Disc;
        string? warning = null;
        var track = source.Audio.ElementAtOrDefault(audioSel - 1) ?? source.Audio.FirstOrDefault();
        var trackDelay = track == null ? 0 : disc.AudioDelay?.GetValueOrDefault(track.Index) ?? 0;
        var volume = track == null ? "" : disc.AudioVolumeFilter(track.Index);
        var total = disc.Length(source.Info);
        DiscPreviewStatus.Text = Loc.T("Chargement de la vidéo…");
        try
        {
            var limit = total;
            if (previewQueue != null && previewChapter > 0 && previewChapter < source.Chapters.Count)
                limit = source.Chapters[previewChapter];
            else if (previewQueue == null && !DvdPreview && !Hdmv && previewPlaying > 0)
            {
                foreach (var (step, action) in PlaybackRoute.Actions(working.ChapterActions).OrderBy(r=>r.Step.Chapter))
                {
                    if (step.Title != previewPlaying || step.Chapter > source.Chapters.Count) continue;
                    var boundary = step.Chapter < source.Chapters.Count ? source.Chapters[step.Chapter] : total;
                    if (boundary <= position || (action == "next" && boundary < total)) continue;
                    previewEndAction = action;
                    previewRepeatChapter = step.Chapter-1;
                    limit = boundary;
                    break;
                }
            }
            var clips = disc.Clips is { Count: > 0 } kept ? kept : [new Clip(disc.Start, Math.Min(source.Info.Duration, disc.End ?? source.Info.Duration))];
            double offset = 0;
            foreach (var clip in clips)
            {
                if (offset >= limit) break;
                var length = Math.Min(limit-offset, Math.Min(clip.To, source.Info.Duration) - clip.From);
                if (length <= 0) continue;
                var from = Math.Max(0, position - offset);
                var clipOffset = offset + from;
                offset += length;
                if (from >= length) continue;
                var start = clip.From + from;
                var video = new DiscPreviewMedia.Video(disc.Video, start, source.Info.Hdr);
                DiscPreviewMedia.Audio? audio = null;
                if (track != null)
                {
                    // Audio delay is relative to the kept title, so a positive delay cannot bring back trimmed audio.
                    var audioStart = start - trackDelay;
                    var silence = Math.Max(0, disc.Start - audioStart);
                    var delay = silence > 0 ? $"adelay={Math.Round(silence * 1000).ToString(CultureInfo.InvariantCulture)}:all=1" : "";
                    var level = $"volume={(disc.Volume / 100.0).ToString(CultureInfo.InvariantCulture)}";
                    audio = new(track.File ?? disc.Video, Math.Max(disc.Start, audioStart), track.File == null ? track.Index : 0,
                        string.Join(",", new[] { delay, level, volume }.Where(f => f.Length > 0)));
                }
                await DiscPreviewMedia.Play(video, audio, length - from, (image, elapsed, playingAudio) =>
                {
                    PreviewAudioAdvancing |= playingAudio;
                    previewPosition = clipOffset + elapsed;
                    DisplayPreviewFrame(image);
                    DiscPreviewStatus.Text = $"{disc.DisplayName} · {Timecode.Format(previewPosition)} / {Timecode.Format(total)}"
                        + (warning == null ? "" : $"\n{warning}");
                }, message => warning = Loc.T("Son indisponible") + " · " + message, token);
            }
            if (ReferenceEquals(previewSession, session)) FinishPreviewTitle();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException && !token.IsCancellationRequested)
        {
            ShowDiscMenu(stopped: true);
            DiscPreviewStatus.Text = Loc.T("Lecture impossible") + " · " + ex.Message;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && token.IsCancellationRequested) { }
        finally
        {
            if (ReferenceEquals(previewSession, session)) previewSession = null;
            session.Dispose();
        }
    }

    void DisplayPreviewFrame(System.Windows.Media.Imaging.BitmapSource image)
    {
        var first = previewMonitor.Source == null;
        previewMonitor.Source = image;
        if (first) DrawStage();
    }

    void FinishPreviewTitle()
    {
        if (previewPlaying is not int number) return;
        if (number == 0)
        {
            if (Playback.StartAtFirstTitle) PlayTitle(1, through: Playback.PlayAll ? MainPreviewTitles : 0);
            else ShowDiscMenu(firstPlay: true);
            return;
        }
        if (previewQueue != null) { PlayNextStep(); return; }
        if (previewEndAction == "repeat") { PlayTitle(number,previewRepeatChapter,previewChainEnd); return; }
        var action = previewEndAction ?? (!DvdPreview && !Hdmv ? TitleSource(number)?.Disc.EndAction : null);
        var main = MainPreviewTitles;
        if (action == "repeat") PlayTitle(number, through: previewChainEnd);
        else if (action == "next" && number < main) PlayTitle(number + 1, through: previewChainEnd);
        else if (action == "stop") ShowDiscMenu(stopped: true);
        else if (action == "menu") ShowDiscMenu();
        else if (number < previewChainEnd) PlayTitle(number + 1, through: previewChainEnd);
        else if (Playback.StartAtFirstTitle && Playback.Rewind && (Hdmv || number == previewChainEnd && number == main))
            PlayTitle(1, through: main);
        else ShowDiscMenu(stopped: Playback.PlayAll && !Playback.Rewind && (Hdmv || number == previewChainEnd && number == main));
    }

    void OnPreviewPause(object s, RoutedEventArgs e)
    {
        if (previewPlaying == null) return;
        previewPaused = !previewPaused;
        if (previewPaused)
        {
            CancelPreviewMedia(false);
            UpdatePreviewControls();
            DiscPreviewStatus.Text = Loc.T("Pause") + " · " + Timecode.Format(previewPosition);
        }
        else BeginTitleMedia(clearPicture: false);
    }

    void OnPreviewAudioChoice(object s, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (syncingPreviewAudio || PreviewAudioBox.SelectedIndex < 0) return;
        var track = PreviewAudioBox.SelectedIndex + 1;
        if (IsPreviewingPopup && current?.Buttons.FirstOrDefault(b => b.Action.Kind == "audio" && b.Action.Mark == track) is { } choice)
            Activate(choice);
        else SelectPreviewAudio(track);
    }

    void SelectPreviewAudio(int track)
    {
        if (audioSel == track) return;
        audioSel = track;
        if (previewPlaying != null && !previewPaused) BeginTitleMedia(clearPicture: false);
        else UpdatePreviewControls();
    }

    void ShowPreviewPopup()
    {
        if (IsPreviewingPopup) ClosePreviewPopup();
        else if (previewPlaying is > 0 and var number && shot?.Pages.Any(page => page.Id == $"pop{number}") == true)
            GoTo($"pop{number}");
        else DiscPreviewStatus.Text = Loc.T("Activez le pop-up dans Pages, puis lancez la lecture d’un titre.");
    }

    void ClosePreviewPopup()
    {
        if (shot?.Pages.FirstOrDefault() is { } root) GoTo(root.Id);
    }

    void RefreshMenuPreview(MenuPage page)
    {
        if (!Previewing || !previewStarted || previewPlaying != null || previewMenuPage == page.Id) return;
        previewMenuPage = page.Id;
        CancelPreviewMedia(true);
        var design = BluRay.MenuMediaDesign(working, page.Id);
        var first = PreviewTitles.FirstOrDefault()?.Disc;
        if (design.ExistingMusic() == null && (!design.Loop || first == null)) return;
        var session = previewSession = new CancellationTokenSource();
        _ = RunMenu(design, first, session);
    }

    async Task RunMenu(MenuDesign design, DiscTitle? first, CancellationTokenSource session)
    {
        var token = session.Token;
        var music = design.ExistingMusic();
        string? rendered = null;
        try
        {
            var (duration, video, audio) = await Task.Run(() =>
            {
                var seconds = BluRay.LoopLength(design, DvdPreview ? 120 : BluRay.MaxLoopSeconds);
                DiscPreviewMedia.Video? picture = null;
                DiscPreviewMedia.Audio? sound = null;
                if (design.Loop && first != null)
                {
                    var (file, info, start, input) = BluRay.LoopSource(design, first, seconds);
                    var repeat = input[0] == "-stream_loop";
                    picture = new(file, start, info.Hdr, repeat);
                    if (info.Audio.Count > 0) sound = new(file, start, 0, "", repeat);
                }
                if (music != null)
                {
                    rendered = Directory.CreateTempSubdirectory("bs-menu-preview-").FullName;
                    Tools.WithCancel(token, () => sound = new(BluRay.PrepareMusic(design, music, seconds, rendered, _ => { }), 0, 0, "anull"));
                }
                return (seconds, picture, sound);
            }, token);
            while (!token.IsCancellationRequested)
                await DiscPreviewMedia.Play(video, audio, duration, (image, _, playingAudio) =>
                {
                    PreviewAudioAdvancing |= playingAudio;
                    DisplayPreviewFrame(image);
                },
                    message => DiscPreviewStatus.Text = Loc.T("Son indisponible") + " · " + message, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException && !token.IsCancellationRequested)
        {
            DiscPreviewStatus.Text = Loc.T("Lecture impossible") + " · " + ex.Message;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && token.IsCancellationRequested) { }
        finally
        {
            if (rendered != null) Tools.TryDelete(rendered);
            if (ReferenceEquals(previewSession, session)) previewSession = null;
            session.Dispose();
        }
    }
}
