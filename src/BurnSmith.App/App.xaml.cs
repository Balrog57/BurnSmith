using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BurnSmith.Core.Menu;

namespace BurnSmith.App;

public partial class App : Application
{
    /// <summary>
    /// burnsmith.exe [video | project.burnsmith]  opens the window, optionally with a video already loaded or a saved project open
    /// burnsmith.exe [video] --snapshot out.png [design=template name] [editor[=template name]] [scroll[=pixels]] [step=N] [page=root|settings|pop1] [tab=N] [remote=Right,Enter] [button] [english] [zones] [safe] | [advanced] | [edit] | [queue] [focus]   renders the window (or the menu editor, on a template; scroll = bottom of its properties; lib / tab = the library / properties tab on show; button = the first library button dropped on the page; or the advanced settings; or the video edit)
    ///                                            off screen to a PNG and exits; lets the UI be checked without touching the desktop
    /// burnsmith.exe --language fr|en             the windows in that language for this run (the choice kept is in Paramètres avancés)
    /// burnsmith.exe --try-install file.exe       runs that file as the update's installer: how a stand-in proves the window's side of an update
    /// </summary>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        snapshotRun = e.Args.Contains("--snapshot");
        DispatcherUnhandledException += OnWindowError;
        // only these two see what runs off the window's thread; the app is dying in the first, so what it started must die with it
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { BurnSmith.Core.AppFiles.LogError("Erreur fatale", x.ExceptionObject as Exception ?? new InvalidOperationException($"{x.ExceptionObject}")); BurnSmith.Core.Tools.KillAll(); };
        TaskScheduler.UnobservedTaskException += (_, x) => BurnSmith.Core.AppFiles.LogError("Tâche en arrière-plan", x.Exception);
        if (BurnSmith.Core.Updater.IsInstalled()) try { running = new System.Threading.Mutex(false, "BurnSmithRunning"); } catch (UnauthorizedAccessException) { } // installer\running.iss waits for it; another account's copy already holds that name
        BurnSmith.Core.AppFiles.Root(); // now, before the unpack below takes its lock: the log needs this answer without waiting
        BurnSmith.Core.Tools.Payload = () => BurnSmith.Payload.Payload.Open(); // a lambda: the large assembly loads only when this runs
        BurnSmith.Core.Tools.TemplatePayload = () => BurnSmith.Payload.Payload.OpenTemplates();
        // first run of a build: unpack tsMuxeR, the open menu library and the template pictures (see AppFiles) while the window comes up
        _ = Task.Run(() => { BurnSmith.Core.Tools.BundledDir(); BurnSmith.Core.Tools.TemplatesDir(); BurnSmith.Core.Menu.OpenLibrary.Dir(); });
        var snap = Array.IndexOf(e.Args, "--snapshot");
        var snapshot = snap >= 0 && snap + 1 < e.Args.Length;
        var videos = e.Args.Where((a, i) => !a.StartsWith("--") && (snap < 0 || i != snap + 1) && File.Exists(a)).ToList(); // not the snapshot's own output
        // --language fr|en: the windows' language for this run (else the one kept: Paramètres avancés, the installer's, Windows')
        Loc.Start(Array.IndexOf(e.Args, "--language") is var spoken and >= 0 && spoken + 1 < e.Args.Length ? e.Args[spoken + 1] : null);
        var main = new MainWindow();
        static void OffScreen(Window w) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -20000; w.ShowInTaskbar = false; }
        if (snapshot) OffScreen(main); // never flashes on the desktop
        main.Show();
        if (!snapshot && BurnSmith.Core.Updater.IsInstalled()) _ = CheckForUpdate(main); // while the videos load; never in a development build
        if (Array.IndexOf(e.Args, "--try-install") is var tryAt and >= 0 && tryAt + 1 < e.Args.Length) _ = InstallUpdate(main, () => Task.FromResult(e.Args[tryAt + 1]));
        if (!snapshot || e.Args.Contains("restore")) await main.RestoreAutosave(); // the project as the app left it, before a file given to the exe; a snapshot starts empty unless it says restore
        foreach (var video in videos) await main.LoadSource(video);
        if (!snapshot) return;
        main.OutBox.Text = @"C:\Disques\EXEMPLE"; // keep the Windows profile path out of documentation captures
        await main.DefaultDesignLoaded;
        if (e.Args.FirstOrDefault(a => a.StartsWith("design=")) is { } design && TemplateCatalog.Find(design[7..]) is { } start) main.UseDesign(start);

        Window window = main;
        if (e.Args.FirstOrDefault(a=>a.StartsWith("simiso=")) is string source)
        {
            var sim=main.CreateDiscWindow(new BurnSmith.Core.DiscMenu(source[7..]),true);
            window=sim.Dialog;
            OffScreen(window);
            window.Show();
            if(e.Args.FirstOrDefault(a=>a.StartsWith("remote=")) is string commands)
                foreach(var key in commands[7..].Split(',')) sim.Key(key);
            for(int i=0;i<300 && !sim.Ready();i++) await Task.Delay(100);
            if(!sim.Ready()) { Shutdown(1); return; }
        }
        else if (e.Args.FirstOrDefault(a => a == "editor" || a.StartsWith("editor=")) is { } editor)
        {
            var win = main.CreateEditor(editor.Length > 7 ? TemplateCatalog.Find(editor[7..])?.Clone().French() : null); // in the application's words, as a project starts
            window = win;
            OffScreen(window);
            window.Show();
            if (e.Args.Contains("popup")) win.PopupBox.IsChecked = true;
            int? Number(string name) => e.Args.FirstOrDefault(a => a.StartsWith(name + "=")) is { } a && int.TryParse(a[(name.Length + 1)..], out var n) ? n : null;
            if (e.Args.Contains("english")) win.PickLanguage("en");
            if (Number("scenes") is int count) win.SceneCountBox.SelectedIndex = count;
            if (Number("bonus") is int bonus) win.BonusCountBox.SelectedIndex = bonus;
            win.ShowTabs(Number("step"), Number("tab"), e.Args.Contains("button"));
            if (e.Args.Contains("safe")) win.SafeToggle.IsChecked = true; // « Zone sûre » on: the frames a TV may crop over the page
            if (e.Args.FirstOrDefault(a => a == "scroll" || a.StartsWith("scroll=")) is { } scroll) win.ScrollProps(scroll.Length > 7 ? double.Parse(scroll[7..], System.Globalization.CultureInfo.InvariantCulture) : null);
        }
        else if (e.Args.FirstOrDefault(a => a == "edit" || a.StartsWith("edit=")) is { } edit) // edit=crop|effect|watermark|subtitle|chapters: that tab; with a video, its real frames
        {
            var info = videos.Count > 0 ? BurnSmith.Core.BluRay.Probe(videos[0]) : new BurnSmith.Core.SourceInfo("h264", 1920, 1080, 25, "ac3", 2, 5400, [], []);
            window = new VideoEditWindow(videos.FirstOrDefault() ?? "Épisode 1.mkv", info, "Épisode 1", 90, 3600, 120, [600, 1800, 3000], null, 5,
                                         new BurnSmith.Core.VideoEffects(Brightness: 10, WatermarkText: "BurnSmith", WatermarkSize: 64, BurnSubtitle: videos.Select(v => Path.ChangeExtension(v, ".srt")).FirstOrDefault(File.Exists)), edit.Length > 5 ? edit[5..] : null,
                                         [new(90, 600), new(900, 1500)], chapterTitles: ["Le départ", null, "La tempête"]);
            OffScreen(window);
            window.Show();
        }
        else if (e.Args.FirstOrDefault(a => a.StartsWith("cut=")) is { } cut) { window = new CutWindow(cut[4..], BurnSmith.Core.BluRay.Probe(cut[4..]).Duration, 60, null); OffScreen(window); window.Show(); }
        else if (e.Args.Contains("advanced")) { window = new AdvancedWindow("MY_DISC", 5, new BurnSmith.Core.EncodeOptions(), new BurnSmith.Core.PlaybackOptions(), "bd", Output.Bds, Output.DefaultBd); OffScreen(window); window.Show(); }
        if (e.Args.Contains("focus")) // selection and keyboard focus states: the second template of the list, the first text box (the output folder on the main window)
        {
            (window.FindName("TemplateList") as System.Windows.Controls.ListBox)?.SetCurrentValue(System.Windows.Controls.Primitives.Selector.SelectedIndexProperty, 1);
            (window.FindName("OutBox") as System.Windows.Controls.TextBox)?.Focus();
            if (window.FindName("CapacityBox") is System.Windows.Controls.ComboBox box) box.IsDropDownOpen = true; // builds the drop-down items with the theme's item style
        }
        if (e.Args.FirstOrDefault(a => a.StartsWith("wave=")) is { } wave)
        {
            var dialog = new MusicRangeWindow(new MenuDesign { Music = wave[5..] });
            window = dialog;
            OffScreen(window);
            window.Show();
            for (int attempt = 0; !dialog.Apply.IsEnabled && attempt < 150; attempt++) await Task.Delay(100);
            if (!dialog.Apply.IsEnabled) throw new System.IO.InvalidDataException(dialog.Status.Text);
            dialog.From.Text = "00:00.137";
            dialog.Until.Text = "00:01.461";
            if (!dialog.Apply.IsEnabled || dialog.StartSeconds != 0.137 || dialog.EndSeconds != 1.461)
                throw new InvalidOperationException("Music trim failed");
            if (e.Args.Contains("listen")) dialog.Play.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        }
        await Task.Delay(2500); // lets async previews finish
        if (e.Args.FirstOrDefault(a => a.StartsWith("page=")) is { } page && window is MenuEditorWindow editorPage)
            await editorPage.ShowSnapshotPage(page[5..]);
        if (window is MenuEditorWindow musicEditor && e.Args.FirstOrDefault(a => a.StartsWith("trim=")) is { } trim)
        {
            await musicEditor.ShowSnapshotPage("root");
            musicEditor.PageMediaScopeBox.IsChecked = true;
            musicEditor.MusicFileBox.Text = trim[5..];
            musicEditor.RepeatBox.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
            var apply = ApplySelection();
            musicEditor.MusicRangeButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await apply;
            async Task ApplySelection()
            {
                await Task.Yield();
                var modal = Windows.OfType<MusicRangeWindow>().Single();
                for (int attempt = 0; !modal.Apply.IsEnabled && attempt < 150; attempt++) await Task.Delay(100);
                if (!modal.Apply.IsEnabled) { modal.Close(); throw new InvalidOperationException(modal.Status.Text); }
                modal.From.Text = "00:01.500";
                modal.Until.Text = "00:01.461";
                if (modal.Apply.IsEnabled) { modal.Close(); throw new InvalidOperationException("Reversed range accepted"); }
                modal.From.Text = "00:00.137";
                modal.Apply.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            }
            if (musicEditor.Result.MediaFor("root") is not { MusicStart: 0.137, MusicEnd: 1.461, RepeatMusic: false } ||
                musicEditor.Result.MusicEnd != 0) throw new InvalidOperationException("Page music override failed");
            musicEditor.CommonMusicButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (musicEditor.Result.MediaFor("scenes1") is not { MusicStart: 0.137, MusicEnd: 1.461, RepeatMusic: false })
                throw new InvalidOperationException("Common music failed");
            await Task.Delay(1000);
        }
        if (e.Args.FirstOrDefault(a => a.StartsWith("remote=")) is { } remote && window is MenuEditorWindow piloted)
        {
            await piloted.TryRemote(remote[7..]);
            if (e.Args.Contains("popup") && !piloted.IsPreviewingPopup) throw new InvalidOperationException("Le pop-up attendu n’est pas affiché.");
            if (e.Args.FirstOrDefault(arg => arg.StartsWith("expect-status=")) is { } expected
                && !piloted.PreviewStatus.Contains(expected[14..], StringComparison.Ordinal))
                throw new InvalidOperationException($"État de l’aperçu inattendu : {piloted.PreviewStatus}");
            if (e.Args.FirstOrDefault(arg => arg.StartsWith("expect-media=")) is { } media
                && !piloted.PreviewMediaStatus.Contains(media[13..], StringComparison.Ordinal))
                throw new InvalidOperationException($"Lecture inattendue : {piloted.PreviewMediaStatus}");
            if (e.Args.Contains("expect-audio") && !piloted.PreviewAudioAdvancing)
                throw new InvalidOperationException("La sortie audio de l’aperçu n’a pas avancé.");
            if (e.Args.FirstOrDefault(arg => arg.StartsWith("expect-track=")) is { } track
                && piloted.PreviewAudioTrack != int.Parse(track[13..], System.Globalization.CultureInfo.InvariantCulture))
                throw new InvalidOperationException($"La piste audio de l’aperçu est {piloted.PreviewAudioTrack}.");
            if (e.Args.FirstOrDefault(arg => arg.StartsWith("expect-time=")) is { } time
                && piloted.PreviewPosition < double.Parse(time[12..], System.Globalization.CultureInfo.InvariantCulture))
                throw new InvalidOperationException($"La position de lecture est {piloted.PreviewPosition} s.");
        }
        if (e.Args.Contains("zones") && window is MenuEditorWindow zoned) { zoned.TryZones(); await Task.Delay(2500); }
        if (e.Args.Contains("undo") && window is MenuEditorWindow undone) { await undone.TryUndo(); await Task.Delay(1000); }
        if (e.Args.Contains("journal") && window == main) { main.LogExpander.IsExpanded = true; await Task.Delay(500); } // the log open, with « Copier le rapport »
        if (e.Args.Contains("queue") && window == main) { main.TryQueue(); await Task.Delay(500); } // the disc put in the queue: its count by the button
        if (e.Args.Contains("undo") && window == main) { main.TryUndo(); await Task.Delay(1500); } // the last video removed, then back: the list is whole and Rétablir is lit
        if (e.Args.Contains("playdisc") && window == main) { main.TryPlayDisc(); await Task.Delay(500); } // « Lire sur l'ordinateur » as it shows once a disc is made
        if (e.Args.Contains("guides") && window is MenuEditorWindow guided) await guided.TryGuides();
        var bmp = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(window);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(e.Args[snap + 1])) png.Save(f);
        Shutdown();
    }

    bool snapshotRun, showingError;
    static System.Threading.Mutex? running; // static: held until the process ends

    /// <summary>
    /// An error nobody caught on the window's thread: written to the log and shown, and the app goes on, since a build running on another thread is not hurt.
    /// Out of memory, or a snapshot run with nobody to answer, still ends the app with a failing exit code; with no window left (it failed while opening) the app closes instead of staying hidden.
    /// </summary>
    void OnWindowError(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
    {
        BurnSmith.Core.AppFiles.LogError("Erreur dans la fenêtre", e.Exception);
        if (snapshotRun || e.Exception is OutOfMemoryException) return;
        e.Handled = true;
        if (showingError) return; // an error at every redraw must not stack a dialog per redraw; each is logged
        showingError = true;
        var windowLeft = Windows.OfType<Window>().Any(w => w.IsVisible);
        MessageBox.Show($"Une erreur inattendue s'est produite :\n\n{e.Exception.Message}\n\nLe détail est enregistré dans :\n{BurnSmith.Core.AppFiles.ErrorLog()}\n\n" + (windowLeft ? "BurnSmith reste ouvert ; si quelque chose semble anormal, fermez-le et relancez-le." : "BurnSmith va se fermer."),
            "BurnSmith", MessageBoxButton.OK, MessageBoxImage.Error);
        showingError = false;
        if (!windowLeft) Shutdown(1);
    }

    /// <summary>Once per start of an installed copy: offers the newest GitHub release. Offline or up to date, it says nothing.</summary>
    static async Task CheckForUpdate(MainWindow owner)
    {
        var current = typeof(App).Assembly.GetName().Version ?? new Version(0, 0);
        BurnSmith.Core.Updater.Release? release;
        try { release = await BurnSmith.Core.Updater.LatestAsync(current); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { return; } // the last two: an answer that is JSON but not a release (a proxy's page)
        if (release == null || MessageBox.Show(owner,
                $"BurnSmith {release.Version.ToString(3)} est disponible (vous avez la {current.ToString(3)}).\n\nLa télécharger et l'installer maintenant ? BurnSmith se ferme pendant l'installation puis redémarre.",
                "Mise à jour", MessageBoxButton.YesNo, MessageBoxImage.Information) != MessageBoxResult.Yes) return;
        await InstallUpdate(owner, () => BurnSmith.Core.Updater.DownloadAsync(release, new Progress<double>(p => owner.Title = $"Téléchargement de la mise à jour… {p:P0}")));
    }

    /// <summary>Gets the installer, waits for the work in progress, runs it. The installer closes the app when it can install; if it cannot, the app says so and stays.</summary>
    static async Task InstallUpdate(MainWindow owner, Func<Task<string>> getSetup)
    {
        var title = owner.Title;
        try
        {
            var setup = await getSetup();
            while (owner.Working) // the install closes the app: it waits for the disc; closed meanwhile, the next start offers it again
            {
                owner.Title = Loc.T("Mise à jour téléchargée : elle s'installera à la fin du travail en cours");
                await Task.Delay(1000);
            }
            if (!owner.IsVisible) return;
            owner.IsEnabled = false; // Restart Manager closes the app whatever OnClosing says: no disc may start while the installer runs
            owner.Title = Loc.T("Mise à jour : répondez à la demande d'administrateur de Windows…");
            await BurnSmith.Core.Updater.Install(setup);
            Current.Shutdown();
        }
        catch (Exception e)
        {
            owner.IsEnabled = true;
            owner.Title = title;
            MessageBox.Show(owner, $"La mise à jour n'a pas pu être installée : {e.Message}.\n\nBurnSmith reste ouvert. Elle sera proposée de nouveau au prochain démarrage ; vous pouvez aussi la télécharger sur https://github.com/Balrog57/BurnSmith/releases/latest", "Mise à jour", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
