namespace BurnSmith.Core.Menu;

/// <summary>
/// Unified interactive disc simulator for BD-J, HDMV and DVD: executes the exact pages, buttons and playback rules
/// built by <see cref="MenuBuilder"/> and records a step-by-step action trace (start, remote keys, audio/subtitle
/// selection, pop-up overlay, end-of-title chaining, Top Menu and session resume).
/// </summary>
public sealed class DiscSimulator
{
    readonly Dictionary<string, MenuPage> pages;
    readonly string startPage;
    readonly Queue<PlaybackRoute.Step> sequence = new();
    (string Page,string Button)? origin;
    bool runningSequence;
    readonly PlaybackOptions playback;
    readonly string mode;
    readonly int mainCount;
    readonly bool hasIntro;
    readonly IReadOnlyDictionary<int, string> endActions;

    public string? CurrentPageId { get; private set; }
    public string? FocusedButtonId { get; private set; }
    public int? PlayingTitle { get; private set; }
    public int PlayingChapter { get; private set; }
    public Dictionary<(int Title,int Audio),int> ForcedTracks { get; } = new();
    public int EffectiveSubtitle => SubtitleTrack != 0 ? SubtitleTrack :
        ForcedTracks.GetValueOrDefault((PlayingTitle ?? 1,AudioTrack));
    public int AudioTrack { get; private set; } = 1;
    public int SubtitleTrack { get; private set; }
    public bool PopupOpen { get; private set; }
    public bool ChainPlaying { get; private set; }
    public (int Title, int Chapter)? ResumePoint { get; private set; }
    public List<string> Log { get; } = [];

    public DiscSimulator(IReadOnlyList<MenuPage> pages, PlaybackOptions? playback = null, string mode = "BD-J",
        int mainCount = 1, bool hasIntro = false, IReadOnlyDictionary<int, string>? endActions = null)
    {
        this.pages = pages.ToDictionary(p => p.Id, StringComparer.Ordinal);
        startPage = pages.Count > 0 ? pages[0].Id : "root";
        this.playback = playback ?? new PlaybackOptions();
        this.mode = mode;
        this.mainCount = Math.Max(1, mainCount);
        this.hasIntro = hasIntro;
        this.endActions = endActions ?? new Dictionary<int, string>();
        OpenPage(startPage, log: false);
    }

    public void Defaults(int audio,int sub)
    {
        AudioTrack = Math.Max(1,audio);
        SubtitleTrack = Math.Max(0,sub);
    }

    public string StartDisc()
    {
        Log.Clear();
        sequence.Clear();
        runningSequence = false;
        origin = null;
        PopupOpen = false;
        PlayingTitle = null;
        if (hasIntro) Add("Lecture de la vidéo d'introduction.");
        if (playback.RememberPosition && ResumePoint is { } saved)
        {
            PlayingTitle = saved.Title;
            PlayingChapter = saved.Chapter;
            CurrentPageId = null;
            return Add($"[{mode}] Reprise de session → Titre {saved.Title}, chapitre {saved.Chapter} (audio {AudioTrack}, sous-titre {SubLabel()}).");
        }
        if (playback.StartAtFirstTitle)
        {
            ChainPlaying = playback.PlayAll;
            return StartTitle(1, 1);
        }
        OpenPage(startPage, log: false);
        var auto = playback.AutoStartSeconds > 0 ? $" (démarrage auto après {playback.AutoStartSeconds} s)" : "";
        return Add($"[{mode}] Démarrage sur « {startPage} »{auto}.");
    }

    public void FocusButton(string id)
    {
        if(CurrentPageId is string page && pages[page].Buttons.Any(b=>b.Id==id)) FocusedButtonId=id;
    }

    public string Press(string key)
    {
        switch (key)
        {
            case "Start": return StartDisc();
            case "Menu":
                runningSequence = false;
                sequence.Clear();
                if (PlayingTitle is { } t && playback.RememberPosition) ResumePoint = (t, Math.Max(1, PlayingChapter));
                PopupOpen = false;
                PlayingTitle = null;
                ChainPlaying = false;
                OpenPage(startPage, log: false);
                return Add($"[{mode}] Touche Menu principal → page « {startPage} ».");
            case "Popup":
                if (PlayingTitle == null) return Add($"[{mode}] Pop-up : disponible uniquement pendant la lecture d'un titre.");
                if (mode == "DVD") return Add("[DVD] Pas de menu pop-up en DVD-Video.");
                PopupOpen = !PopupOpen;
                if (PopupOpen && pages.ContainsKey($"pop{PlayingTitle}")) OpenPage($"pop{PlayingTitle}",false);
                if (!PopupOpen) CurrentPageId = null;
                return Add(PopupOpen
                    ? $"[{mode}] Pop-up ouvert sur le titre {PlayingTitle} (audio {AudioTrack}, sous-titre {SubLabel()})."
                    : $"[{mode}] Pop-up fermé, reprise du titre {PlayingTitle}.");
            case "Back":
                if (PopupOpen) return Press("Popup");
                return Press("Menu");
            case "Play":
                return PlayingTitle != null ? ResumePlayback() : StartTitle(1,1,playback.PlayAll);
            case "End":
                return OnTitleEnd();
            case "Up" or "Down" or "Left" or "Right":
                return MoveFocus(key);
            case "Enter":
                return ActivateFocused();
            default:
                return Add($"[{mode}] Touche « {key} » ignorée.");
        }
    }

    string MoveFocus(string dir)
    {
        if (CurrentPageId == null || !pages.TryGetValue(CurrentPageId, out var page) || page.Buttons.Count == 0)
            return Add($"[{mode}] Aucune page active pour {dir}.");
        var current = page.Buttons.FirstOrDefault(b => b.Id == FocusedButtonId) ?? page.Buttons[0];
        var nextId = dir switch { "Up" => current.Up, "Down" => current.Down, "Left" => current.Left, _ => current.Right };
        if (!string.IsNullOrEmpty(nextId) && page.Buttons.Any(b => b.Id == nextId)) FocusedButtonId = nextId;
        return Add($"[{mode}] {CurrentPageId} · {dir} → bouton « {FocusedButtonId} ».");
    }

    string ActivateFocused()
    {
        if (CurrentPageId == null || !pages.TryGetValue(CurrentPageId, out var page))
            return Add($"[{mode}] OK pendant la lecture du titre {PlayingTitle}.");
        var btn = page.Buttons.FirstOrDefault(b => b.Id == FocusedButtonId) ?? page.Buttons.FirstOrDefault();
        if (btn == null) return Add($"[{mode}] Page « {CurrentPageId} » sans bouton.");
        var a = btn.Action;
        if (btn.PlayAudio is int audio) SetAudio(audio);
        if (btn.PlaySubtitle is int sub) SetSub(sub);
        if (a.Kind is "play" or "chapter" or "playall") origin=(page.Id,btn.Id);
        if (btn.Sequence is {Length:>0} route)
        {
            sequence.Clear();
            foreach (var step in PlaybackRoute.Steps(route)) sequence.Enqueue(step);
            runningSequence=true;
            return AdvanceSequence();
        }
        return a.Kind switch
        {
            "page" => OpenPage(a.Page ?? startPage, log: true),
            "play" => StartTitle(Math.Max(1, a.Playlist - BluRay.MoviePlaylist + 1), 1, chain: playback.PlayAll),
            "chapter" => StartTitle(Math.Max(1, a.Playlist - BluRay.MoviePlaylist + 1), Math.Max(1, a.Mark + 1), chain: playback.PlayAll),
            "playall" => StartTitle(1, 1, chain: true),
            "audio" => SetAudio(Math.Max(1, a.Mark)),
            "sub" => SetSub(Math.Max(0, a.Mark)),
            "resume" => ResumePlayback(),
            "menu" => Press("Menu"),
            "popup" => Press("Popup"),
            _ => Add($"[{mode}] Action « {a.Kind} ».")
        };
    }

    string OpenPage(string id, bool log)
    {
        if (!pages.TryGetValue(id, out var page))
        {
            if (pages.Count == 0) return Add($"[{mode}] Page « {id} » introuvable.");
            page = pages[startPage];
        }
        CurrentPageId = page.Id;
        FocusedButtonId = page.Buttons.FirstOrDefault()?.Id;
        return log ? Add($"[{mode}] Page → « {page.Id} » (bouton « {FocusedButtonId ?? "aucun"} »).") : "";
    }

    string StartTitle(int title, int chapter, bool chain = false)
    {
        PlayingTitle = title;
        PlayingChapter = chapter;
        ChainPlaying = chain && title <= mainCount;
        CurrentPageId = null;
        PopupOpen = false;
        return Add($"[{mode}] Lecture titre {title}, chapitre {chapter} (audio {AudioTrack}, sous-titre {SubLabel()}{(ChainPlaying ? ", Tout lire" : "")}).");
    }

    string SetAudio(int track)
    {
        AudioTrack = track;
        return Add($"[{mode}] Piste audio → {track}.");
    }

    string SetSub(int track)
    {
        SubtitleTrack = track;
        return Add($"[{mode}] Sous-titres → {SubLabel()}.");
    }

    string ResumePlayback()
    {
        PopupOpen = false;
        if (PlayingTitle != null) CurrentPageId = null;
        return Add(PlayingTitle != null ? $"[{mode}] Reprise du titre {PlayingTitle}." : $"[{mode}] Aucune lecture en cours.");
    }

    string AdvanceSequence()
    {
        if (sequence.TryDequeue(out var step)) return StartTitle(step.Title,Math.Max(1,step.Chapter));
        runningSequence=false;
        PlayingTitle=null;
        if (origin is {} from)
        {
            OpenPage(from.Page,false);
            FocusedButtonId=from.Button;
        }
        return Add($"[{mode}] Fin de séquence → {CurrentPageId}/{FocusedButtonId}.");
    }

    string OnTitleEnd()
    {
        if (PlayingTitle is not { } title) return Add($"[{mode}] Fin de titre : aucune lecture en cours.");
        PopupOpen = false;
        ResumePoint = null;
        if (runningSequence) return AdvanceSequence();
        if (endActions.TryGetValue(title, out var action))
        {
            if (action == "repeat") return StartTitle(title, 1, ChainPlaying);
            if (action == "stop") { PlayingTitle = null; return Add($"[{mode}] Fin du titre {title} → arrêt."); }
            if (action == "next" && title < mainCount) return StartTitle(title + 1, 1, ChainPlaying);
            if (action == "menu") { PlayingTitle = null; OpenPage(startPage, log: false); return Add($"[{mode}] Fin du titre {title} → retour au menu « {startPage} »."); }
        }
        if (ChainPlaying && title < mainCount) return StartTitle(title + 1, 1, chain: true);
        if (playback.PlayAll && playback.StartAtFirstTitle && playback.Rewind) return StartTitle(1, 1, chain: true);
        if (!playback.PlayAll || playback.Rewind)
        {
            PlayingTitle = null;
            OpenPage(startPage, log: false);
            return Add($"[{mode}] Fin du titre {title} → retour au menu « {startPage} ».");
        }
        PlayingTitle = null;
        return Add($"[{mode}] Fin du titre {title} → arrêt.");
    }

    string SubLabel() => SubtitleTrack <= 0 ? "désactivés" : SubtitleTrack.ToString();

    string Add(string line)
    {
        if (line.Length > 0) Log.Add(line);
        return line;
    }
}
