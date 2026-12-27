using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BurnSmith.Core;
using BurnSmith.Core.Menu;
using Microsoft.Win32;

namespace BurnSmith.App;

/// <summary>
/// Edits a <see cref="MenuDesign"/> with a live preview. The preview is drawn by the same <see cref="MenuRenderer"/> the disc
/// builders use, so it shows the real page, with the pictures of the disc's own videos as they arrive (see <see cref="UseContent"/>).
/// </summary>
public partial class MenuEditorWindow
{
    // ---------------------------------------------------------------- the library onto the page

    /// <summary>The page on show as an element's page: its kind ("scenes2" is "scenes"), so what is dropped belongs to that kind of page.</summary>
    string PageOfCurrent()
    {
        var id = current?.Id ?? "root";
        if (id.StartsWith("custom-", StringComparison.Ordinal)) return id;
        var kind = MenuDesign.PageKind(id);
        return kind is "root" or "scenes" or "bonus" or "settings" or "credits" ? kind : MenuElement.AllPages;
    }

    /// <summary>Sets a library picture as the page background. An installed template draws its own: the picture then replaces it, after a question.</summary>
    void ApplyBackground(Element picked)
    {
        if (working.TemplateDir != null)
        {
            if (MessageBox.Show(this, "Ce fond remplace celui du modèle : ses boutons et sa mise en page deviennent les vôtres (police, boutons, grille, couleurs).\n\nContinuer ?",
                                "Fond", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            working.TemplateDir = null;
        }
        working.BackgroundImage = ElementLibrary.Reference(picked.Path);
        Rebind();
    }

    /// <summary>Places a library button at the drop point or in an available spot when added from the library.</summary>
    void AddLibraryButton(ElementLibrary.ButtonItem item, Point? at = null)
    {
        int w = 400, h = 110;
        var el = new MenuElement { Kind = "button", Page = PageOfCurrent(), Target = "movie", Size = 44 };
        if (item.Normal != null)
        {
            el.Image = ElementLibrary.Reference(item.Normal);
            el.Focus = item.Focus == null ? null : ElementLibrary.Reference(item.Focus);
            el.ActiveImage = item.Active == null ? null : ElementLibrary.Reference(item.Active);
            if (MenuRenderer.Size(item.Normal) is { } size)
            {
                var k = Math.Min(1.0, Math.Min(600.0 / size.W, (double)MenuBuilder.H / size.H));
                w = Math.Max(60, (int)(size.W * k));
                h = Math.Max(30, (int)(size.H * k));
            }
        }
        else
        {
            el.Look = item.Style ?? "";
            el.Text = "Bouton";
        }
        el.W = w;
        el.H = h;
        var spot = at is { } drop
            ? new Point(Math.Clamp(drop.X - w / 2.0, 0, MenuBuilder.W - w), Math.Clamp(drop.Y - h / 2.0, 0, MenuBuilder.H - h))
            : FindButtonPosition(w, h);
        el.X = (int)spot.X;
        el.Y = (int)spot.Y;
        AddElem(el, settings: false);
    }

    Point FindButtonPosition(int width, int height)
    {
        var id = current?.Id ?? "root";
        var occupied = (current?.Buttons.Select(button => button.Rect) ?? [])
            .Concat(working.Elements.Where(element => element.IsButton && !element.Hidden && element.AppliesTo(id))
                .Select(element => element.Box()))
            .Select(box => new Rect(box.X, box.Y, box.W, box.H))
            .ToList();
        double[] columns = [0.5, 0.25, 0.75];
        double[] rows = [0.75, 0.9, 0.6, 0.45, 0.3, 0.15];
        foreach (var row in rows)
        {
            foreach (var column in columns)
            {
                var candidate = new Rect(
                    Math.Clamp(MenuBuilder.W * column - width / 2.0, 0, MenuBuilder.W - width),
                    Math.Clamp(MenuBuilder.H * row - height / 2.0, 0, MenuBuilder.H - height),
                    width, height);
                if (!occupied.Any(candidate.IntersectsWith)) return candidate.Location;
            }
        }
        return new Point((MenuBuilder.W - width) / 2.0, Math.Clamp(MenuBuilder.H * 0.75 - height / 2.0, 0, MenuBuilder.H - height));
    }

    void OnLibraryDown(object s, System.Windows.Input.MouseButtonEventArgs e)
    {
        pressedAt = e.GetPosition(null);
        pressed = e.OriginalSource is DependencyObject d && System.Windows.Controls.ItemsControl.ContainerFromElement((ListBox)s, d) is ListBoxItem item ? item.DataContext : null;
    }

    /// <summary>Pulling a library item away from the list starts a drag; letting it go on the page applies it.</summary>
    void OnLibraryMove(object s, System.Windows.Input.MouseEventArgs e)
    {
        if (pressed == null || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) { pressed = null; return; }
        var d = pressedAt - e.GetPosition(null);
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        dragging = pressed;
        pressed = null;
        try { DragDrop.DoDragDrop((DependencyObject)s, new DataObject("burnsmith-library", "item"), DragDropEffects.Copy); }
        finally { dragging = null; }
    }

    bool CanDropLibraryItem => (editorStep == EditorStep.Media && dragging is Element)
        || (Customizing && dragging is ButtonCard);

    void OnStageDragOver(object s, DragEventArgs e)
    {
        e.Effects = CanDropLibraryItem ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnStageDrop(object s, DragEventArgs e)
    {
        if (!CanDropLibraryItem) return;
        var at = e.GetPosition(StageCanvas);
        switch (dragging)
        {
            case Element picture: ApplyBackground(picture); break;
            case ButtonCard card: AddLibraryButton(card.Item, at); break;
        }
        e.Handled = true;
    }

    void OnBgDouble(object s, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && ItemsControl.ContainerFromElement(BgList, d) is ListBoxItem { DataContext: Element picked })
            ApplyBackground(picked);
    }

    void OnBgApplyPage(object s, RoutedEventArgs e)
    {
        if (BgList.SelectedItem is Element picked) ApplyPageBackground(picked);
    }

    void OnBgApplyCommon(object s, RoutedEventArgs e)
    {
        if (BgList.SelectedItem is Element picked) ApplyBackground(picked);
    }

    void OnBtnDouble(object s, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d && System.Windows.Controls.ItemsControl.ContainerFromElement(BtnList, d) is ListBoxItem { DataContext: ButtonCard card })
            AddLibraryButton(card.Item);
    }

    void OnBtnApply(object s, RoutedEventArgs e)
    {
        if (BtnList.SelectedItem is ButtonCard card) AddLibraryButton(card.Item);
    }

    void OnBtnPick(object s, SelectionChangedEventArgs e)
    {
        var card = BtnList.SelectedItem as ButtonCard;
        BtnApply.IsEnabled = card != null;
        BtnRemove.IsEnabled = card?.Item.Removable == true;
    }

    /// <summary>Adds a button picture to your library: the picture, then (it may be left out) the one it shows when selected.</summary>
    void OnBtnImport(object s, RoutedEventArgs e)
    {
        var filter = "Images et PSD|*.jpg;*.jpeg;*.png;*.bmp;*.svg;*.psd|Tous les fichiers|*.*";
        var normal = new OpenFileDialog { Filter = filter, Title = Loc.T("Image du bouton (ou PSD multi-calques)") };
        if (normal.ShowDialog(this) != true) return;
        try
        {
            if (Path.GetExtension(normal.FileName).Equals(".psd", StringComparison.OrdinalIgnoreCase))
            {
                var (comp, layers) = PsdReader.Read(normal.FileName);
                var tmp = Path.Combine(Path.GetTempPath(), "bs_psd_" + Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(tmp);
                try
                {
                    var stem = Path.GetFileNameWithoutExtension(normal.FileName);
                    var actLayer = layers.FirstOrDefault(l => l.Name.Contains("active", StringComparison.OrdinalIgnoreCase)
                        || l.Name.Contains("press", StringComparison.OrdinalIgnoreCase));
                    var selLayer = layers.FirstOrDefault(l => l != actLayer && (l.Name.Contains("select", StringComparison.OrdinalIgnoreCase)
                        || l.Name.Contains("focus", StringComparison.OrdinalIgnoreCase)
                        || l.Name.Contains("hover", StringComparison.OrdinalIgnoreCase)));
                    var normLayer = layers.FirstOrDefault(l => l != selLayer && l != actLayer && (l.Name.Contains("normal", StringComparison.OrdinalIgnoreCase)
                        || l.Name.Contains("base", StringComparison.OrdinalIgnoreCase))) ?? layers.FirstOrDefault(l => l != selLayer && l != actLayer);
                    var normBytes = normLayer?.Png ?? comp ?? throw new InvalidDataException("Le fichier PSD ne contient aucun calque visible.");
                    var normPath = Path.Combine(tmp, stem + ".png");
                    File.WriteAllBytes(normPath, normBytes);
                    string? selPath = null;
                    if (selLayer != null)
                    {
                        selPath = Path.Combine(tmp, stem + "_sel.png");
                        File.WriteAllBytes(selPath, selLayer.Png);
                    }
                    string? actPath = null;
                    if (actLayer != null)
                    {
                        actPath = Path.Combine(tmp, stem + "_act.png");
                        File.WriteAllBytes(actPath, actLayer.Png);
                    }
                    ElementLibrary.ImportButton(normPath, selPath, actPath);
                }
                finally { Tools.TryDelete(tmp); }
            }
            else
            {
                var focus = new OpenFileDialog { Filter = filter, Title = Loc.T("Image du bouton sélectionné (Annuler = aucune : le cadre du thème)") };
                ElementLibrary.ImportButton(normal.FileName, focus.ShowDialog(this) == true ? focus.FileName : null);
            }
            LoadButtons();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "BurnSmith");
        }
    }

    void OnBtnRemove(object s, RoutedEventArgs e)
    {
        if (BtnList.SelectedItem is not ButtonCard { Item.Removable: true } card) return;
        try
        {
            ElementLibrary.RemoveButton(card.Item);
            LoadButtons();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "BurnSmith");
        }
    }

    void OnStripPick(object s, SelectionChangedEventArgs e)
    {
        if (!stripSync && PageStrip.SelectedItem is Slide slide) GoTo(slide.Id);
    }

    void Step(int by)
    {
        if (shot == null || IsPreviewingPopup) return;
        var pages = shot.Pages.Where(page => !page.Id.StartsWith("pop", StringComparison.Ordinal)).ToList();
        var i = pages.FindIndex(p => p.Id == current?.Id) + by;
        if (i >= 0 && i < pages.Count) GoTo(pages[i].Id);
    }

    void OnPrev(object s, RoutedEventArgs e) => Step(-1);
    void OnNext(object s, RoutedEventArgs e) => Step(1);

    // ---------------------------------------------------------------- menu creation steps

    enum EditorStep { Template, Pages, Media, Elements, Test }

    EditorStep editorStep;

    static readonly string[] Hints =
    [
        "Choisissez une vignette pour afficher le modèle avec vos vidéos.",
        "Choisissez une page sous l’aperçu pour vérifier sa présentation.",
        "Choisissez le fond et la musique du menu, ou personnalisez la page affichée.",
        "Cliquez un élément pour le régler, déplacez-le avec les flèches ou retirez-le avec Suppr.",
        "Démarrez le test du disque, puis utilisez la télécommande ou les flèches et Entrée.",
    ];

    bool Previewing => editorStep == EditorStep.Test;
    bool Customizing => editorStep == EditorStep.Elements;

    string? drawerKind; // "bg" | "btn" | "layers" | null

    void ShowRightPanel()
    {
        if (LibraryDrawer == null) return;
        var hasDrawer = drawerKind != null;
        LibraryDrawer.Visibility = hasDrawer ? Visibility.Visible : Visibility.Collapsed;
        BgDrawerPanel.Visibility = drawerKind == "bg" ? Visibility.Visible : Visibility.Collapsed;
        BtnDrawerPanel.Visibility = drawerKind == "btn" ? Visibility.Visible : Visibility.Collapsed;
        LayersDrawerPanel.Visibility = drawerKind == "layers" ? Visibility.Visible : Visibility.Collapsed;
        DrawerTitle.Text = drawerKind switch
        {
            "btn" => "Bibliothèque de boutons",
            "layers" => "Calques de la page",
            _ => "Bibliothèque de fonds",
        };
        if (drawerKind == "layers") RefreshLayersDrawer();
        var hasInspector = !hasDrawer && Customizing && HasSelection;
        ElementInspectorPanel.Visibility = hasInspector ? Visibility.Visible : Visibility.Collapsed;
        MenuSettingsPanel.Visibility = hasDrawer || hasInspector ? Visibility.Collapsed : Visibility.Visible;
        PageSettings.Visibility = editorStep == EditorStep.Pages ? Visibility.Visible : Visibility.Collapsed;
        MediaSettings.Visibility = editorStep == EditorStep.Media ? Visibility.Visible : Visibility.Collapsed;
        ElementSettings.Visibility = Customizing ? Visibility.Visible : Visibility.Collapsed;
    }

    void OnBackToMenu(object s, RoutedEventArgs e) => SelectElem(null);
    FrameworkElement? drawerOpener;

    void OnOpenBgDrawer(object s, RoutedEventArgs e) => OpenLibrary(EditorStep.Media, "bg", BgList, s as FrameworkElement);
    void OnOpenBtnDrawer(object s, RoutedEventArgs e) => OpenLibrary(EditorStep.Elements, "btn", BtnList, s as FrameworkElement);

    void OpenLibrary(EditorStep step, string kind, ListBox list, FrameworkElement? opener)
    {
        ShowStep(step);
        drawerKind = kind;
        drawerOpener = opener;
        ShowRightPanel();
        if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
        list.Focus();
    }

    void OnCloseDrawer(object s, RoutedEventArgs e)
    {
        drawerKind = null;
        ShowRightPanel();
        if (drawerOpener is { IsVisible: true } opener) opener.Focus(); else Stage.Focus();
        drawerOpener = null;
    }

    void OnAddMenuClick(object s, RoutedEventArgs e)
    {
        if (AddMenuButton.ContextMenu is not { } menu) return;
        menu.PlacementTarget = AddMenuButton;
        menu.IsOpen = true;
    }

    void OnNavigationMap(object s, RoutedEventArgs e)
    {
        var mode = DvdPreview ? "DVD" : Hdmv ? "Blu-ray HDMV" : "Blu-ray BD-J";
        var report = MenuNavigationMap.Analyze(shot?.Pages ?? [], Playback, mode, shot?.Content);
        var text = (report.Warnings.Count > 0
            ? "Alertes :\n" + string.Join("\n", report.Warnings.Select(w => "⚠ " + w)) + "\n\n"
            : "✓ Aucune alerte de navigation.\n\n")
            + string.Join("\n", report.Lines);
        var box = new TextBox { Text = text, IsReadOnly = true, FontFamily = new("Consolas"), FontSize = 12, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new(16) };
        new Window { Title = "Carte de navigation", Owner = this, Width = 640, Height = 520, Content = box, Background = (System.Windows.Media.Brush)FindResource("BgBrush"), WindowStartupLocation = WindowStartupLocation.CenterOwner }.ShowDialog();
    }

    void OnStep(object s, RoutedEventArgs e)
    {
        if (Props != null) ShowStep((EditorStep)int.Parse((string)((FrameworkElement)s).Tag));
    }

    void ShowStep(EditorStep step)
    {
        if (StepBar.Children[(int)step] is RadioButton bar && bar.IsChecked != true) { bar.IsChecked = true; return; }
        if (editorStep != step)
        {
            drawerKind = null;
            drawerOpener = null;
            MenuSettingsPanel.ScrollToTop();
        }
        editorStep = step;
        Props.SelectedIndex = step == EditorStep.Template ? 0 : Previewing ? 2 : 1;
        if (!Previewing && previewStarted)
        {
            StopDiscPreview();
            if (IsPreviewingPopup) ClosePreviewPopup();
            UpdatePreviewControls();
        }
        Hint.Text = Loc.T(Hints[(int)step]);
        BackStep.Visibility = step == EditorStep.Template ? Visibility.Collapsed : Visibility.Visible;
        BackStep.Content = Loc.T("Précédent");
        NextStep.Visibility = Previewing ? Visibility.Collapsed : Visibility.Visible;
        NextStep.Content = Loc.T(step switch
        {
            EditorStep.Template => "Régler les pages ▸",
            EditorStep.Pages => "Choisir le fond et la musique ▸",
            EditorStep.Media => "Modifier les textes et boutons ▸",
            _ => "Tester le menu ▸",
        });
        ApplyMenu.Style = (Style)FindResource(Previewing ? "Primary" : typeof(Button));
        EditToolbar.Visibility = Customizing ? Visibility.Visible : Visibility.Collapsed;
        SafeToggle.Visibility = step == EditorStep.Template ? Visibility.Collapsed : Visibility.Visible;
        ShowRightPanel();
        if (!Customizing && HasSelection) SelectElem(null); else DrawStage();
        if (Previewing) PreviewStartButton.Focus();
    }

    void OnBackStep(object s, RoutedEventArgs e) { if (editorStep != EditorStep.Template) ShowStep(editorStep - 1); }
    void OnNextStep(object s, RoutedEventArgs e) { if (!Previewing) ShowStep(editorStep + 1); }

    /// <summary>The disc's behaviour (« Lecture du disque », also in Paramètres avancés): given by the main window, read back by it after OK.</summary>
    public PlaybackOptions Playback { get; set; } = new();

    /// <summary>The remote's keys: the arrows go to the neighbour button, Enter does what the disc would.</summary>
    bool Remote(System.Windows.Input.Key key)
    {
        previewAutoStart?.Stop();
        if (previewPlaying != null && HasPreviewSources && !IsPreviewingPopup) return false;
        if (current?.Buttons.FirstOrDefault(b => b.Id == focusId) is not { } b) return false;
        switch (key)
        {
            case System.Windows.Input.Key.Left: Select(b.Left); break;
            case System.Windows.Input.Key.Right: Select(b.Right); break;
            case System.Windows.Input.Key.Up: Select(b.Up); break;
            case System.Windows.Input.Key.Down: Select(b.Down); break;
            case System.Windows.Input.Key.Enter: Activate(b); break;
            default: return false;
        }
        return true;
    }

    /// <summary>Select a page through the editor strip and wait for its layout before capturing.</summary>
    internal async Task ShowSnapshotPage(string page)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (PageStrip.ItemsSource is not List<Slide>)
        {
            if (error != null || DateTime.UtcNow >= deadline) throw new InvalidOperationException("Vignettes indisponibles.");
            await Task.Delay(100);
        }
        var slides = (List<Slide>)PageStrip.ItemsSource;
        PageStrip.SelectedItem = slides.First(s => s.Id == page);
        while (current?.Id != page)
        {
            if (DateTime.UtcNow >= deadline) throw new InvalidOperationException($"Page indisponible : {page}");
            await Task.Delay(100);
        }
        UpdateLayout();
        await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    public async Task TryRemote(string keys)
    {
        ShowStep(EditorStep.Test);
        foreach (var key in keys.Split(',', StringSplitOptions.TrimEntries))
        {
            if (key.StartsWith("Audio", StringComparison.Ordinal) && int.TryParse(key.AsSpan(5), out var track))
                PreviewAudioBox.SelectedIndex = track - 1;
            else OnRemote(new FrameworkElement { Tag = key }, new RoutedEventArgs());
            await Task.Delay(800);
        }
    }

    void OnRemote(object s, RoutedEventArgs e)
    {
        var key = (string)((FrameworkElement)s).Tag;
        switch (key)
        {
            case "Start":
                StartDiscPreview();
                Stage.Focus();
                break;
            case "End": FinishPreviewTitle(); break;
            case "Menu": ShowDiscMenu(); break;
            case "Popup": ShowPreviewPopup(); break;
            case "Pause": OnPreviewPause(s, e); break;
            default: Remote(Enum.Parse<System.Windows.Input.Key>(key)); break;
        }
        if (SimLogBox != null)
        {
            var mode = DvdPreview ? "DVD" : Hdmv ? "HDMV" : "BD-J";
            var detail = key is "Start" or "End" or "Menu" or "Popup" ? DiscPreviewStatus.Text
                : $"page {current?.Id ?? "?"} · bouton {focusId ?? "—"}";
            SimLogBox.AppendText($"[{mode}] {key} → {detail}\n");
            SimLogBox.ScrollToEnd();
        }
    }

    /// <summary>Which of the three highlight styles marks the chosen button (a template with its own artwork keeps it).</summary>
    void OnPickHighlight(object s, SelectionChangedEventArgs e)
    {
        if (HlBox.SelectedValue is not string style) return;
        working.HighlightStyle = style;
        Dirty();
    }

    void OnPickCursorPreset(object s, SelectionChangedEventArgs e)
    {
        if (CursorPresetBox.SelectedValue is not string preset) return;
        working.CursorPreset = preset;
        CursorCustomBtn.Visibility = preset == "custom" ? Visibility.Visible : Visibility.Collapsed;
        if (preset == "none") working.FocusFrames = null;
        else if (preset is "pulse" or "ring" or "arrow") working.FocusFrames = MenuRenderer.BuiltInCursorFrames(preset, working.Accent);
        Dirty();
    }

    void OnPickCursorFrames(object s, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = Loc.Filter("Images PNG|*.png|Images|*.png;*.jpg;*.bmp|Tous les fichiers|*.*"), Multiselect = true, Title = Loc.T("Images du curseur animé BD-J (2 ou plus)") };
        if (dlg.ShowDialog(this) != true || dlg.FileNames.Length < 2)
        {
            if (dlg.FileNames.Length == 1) Status.Text = Loc.T("Sélectionnez au moins 2 images PNG pour animer le curseur.");
            return;
        }
        working.CursorPreset = "custom";
        working.FocusFrames = dlg.FileNames.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
        Dirty();
    }

    bool pageMediaSync;

    PageMedia? LocalMedia() => working.PageMedias.FirstOrDefault(m =>
        m.Page.Equals(current?.Id ?? "root", StringComparison.OrdinalIgnoreCase));

    void ShowMusicRange()
    {
        var media = working.MediaFor(current?.Id ?? "root");
        MusicRangeButton.IsEnabled = System.IO.File.Exists(media.Music);
        MusicRangeLabel.Text = !MusicRangeButton.IsEnabled ? "" :
            $"{media.MusicStart:0.000} s  –  " + (media.MusicEnd > 0 ? $"{media.MusicEnd:0.000} s" : Loc.T("Fin"));
    }

    void OnDetailsChanged(object sender, RoutedEventArgs e)
    {
        if (pageMediaSync || MediaDetails.DataContext is not PageMedia pm || LocalMedia() is not { } local || local.Page != pm.Page) return;
        var previous = working.MediaFor(pm.Page);
        if (pm.LoopStart != previous.LoopStart) local.LoopStart = pm.LoopStart;
        if (pm.LoopSeconds != previous.LoopSeconds) local.LoopSeconds = pm.LoopSeconds;
        if (pm.MusicFade != previous.MusicFade) local.MusicFade = pm.MusicFade;
        if (pm.MusicFadeIn != previous.MusicFadeIn) local.MusicFadeIn = pm.MusicFadeIn;
        if (pm.MusicFadeOut != previous.MusicFadeOut) local.MusicFadeOut = pm.MusicFadeOut;
        if (pm.RepeatMusic != previous.RepeatMusic) local.RepeatMusic = pm.RepeatMusic;
    }

    void OnEnableMusic(object sender, RoutedEventArgs e)
    {
        if (pageMediaSync) return;
        if (LocalMedia() is { } local) local.MusicEnabled = EnableMusic.IsChecked == true;
        else working.MusicEnabled = EnableMusic.IsChecked == true;
        Dirty();
    }

    void OnCommonMusic(object sender, RoutedEventArgs e)
    {
        working.ApplyMusicToAll(current?.Id ?? "root");
        if (LocalMedia() is { } local && (local.Loop ?? working.Loop) == working.Loop &&
            (local.LoopFile ?? working.LoopFile) == working.LoopFile && (local.LoopStart ?? working.LoopStart) == working.LoopStart &&
            (local.LoopSeconds ?? working.LoopSeconds) == working.LoopSeconds &&
            !working.PageMedias.Any(q => q != local && q.Page == MenuDesign.PageKind(local.Page)))
            working.PageMedias.Remove(local);
        Rebind();
    }

    void OnMusicRange(object sender, RoutedEventArgs e)
    {
        var design = BluRay.MenuMediaDesign(working, current?.Id ?? "root");
        design.MusicEnabled = true; // Allow editing a muted track.
        if (design.ExistingMusic() == null) { ShowMusicRange(); return; }
        var editor = new MusicRangeWindow(design) { Owner = this };
        if (editor.ShowDialog() != true) return;
        if (LocalMedia() is { } local)
            (local.MusicStart, local.MusicEnd) = (editor.StartSeconds, editor.EndSeconds);
        else (working.MusicStart, working.MusicEnd) = (editor.StartSeconds, editor.EndSeconds);
        ShowMusicRange();
        Dirty();
    }

    void SyncPageMediaToUi()
    {
        if (LoopBox == null || PageMediaScopeBox == null) return;
        pageMediaSync = true;
        var pid = current?.Id ?? "root";
        var hasOverride = working.PageMedias.Any(m => m.Page.Equals(pid, StringComparison.OrdinalIgnoreCase));
        PageMediaScopeBox.IsChecked = hasOverride;
        var pm = working.MediaFor(pid);
        LoopBox.IsChecked = pm.Loop ?? working.Loop;
        LoopFileBox.Text = pm.LoopFile ?? "";
        MusicFileBox.Text = pm.Music ?? "";
        MusicVolumeSlider.Value = pm.MusicVolume ?? working.MusicVolume;
        EnableMusic.IsChecked = pm.MusicEnabled;
        if (LocalMedia() != null)
        {
            // Older projects inherit unset fields. Bind the effective values
            // without turning inherited defaults into stored overrides.
            if (MediaDetails.DataContext is not PageMedia prior || prior.Page != pid ||
                prior.LoopStart != pm.LoopStart || prior.LoopSeconds != pm.LoopSeconds ||
                prior.MusicFade != pm.MusicFade || prior.RepeatMusic != pm.RepeatMusic ||
                prior.MusicFadeIn != pm.MusicFadeIn || prior.MusicFadeOut != pm.MusicFadeOut)
                MediaDetails.DataContext = pm;
        }
        else MediaDetails.DataContext = working;
        ShowMusicRange();
        pageMediaSync = false;
    }

    void OnPageMediaScopeChanged(object s, RoutedEventArgs e)
    {
        if (pageMediaSync || current == null) return;
        var pid = current.Id;
        if (PageMediaScopeBox.IsChecked == true)
        {
            if (!working.PageMedias.Any(m => m.Page.Equals(pid, StringComparison.OrdinalIgnoreCase)))
                working.PageMedias.Add(working.MediaFor(pid));
        }
        else
        {
            working.PageMedias.RemoveAll(m => m.Page.Equals(pid, StringComparison.OrdinalIgnoreCase));
        }
        SyncPageMediaToUi();
        Dirty();
    }

    void OnPageMediaChanged(object s, RoutedEventArgs e)
    {
        if (pageMediaSync) return;
        if (PageMediaScopeBox.IsChecked == true && current != null)
        {
            var pid = current.Id;
            var pm = working.PageMedias.FirstOrDefault(m => m.Page.Equals(pid, StringComparison.OrdinalIgnoreCase));
            if (pm == null) { pm = new PageMedia { Page = pid }; working.PageMedias.Add(pm); }
            pm.Loop = LoopBox.IsChecked == true;
            pm.LoopFile = string.IsNullOrWhiteSpace(LoopFileBox.Text) ? null : LoopFileBox.Text.Trim();
            if ((pm.Music ?? working.Music ?? "") != MusicFileBox.Text.Trim())
            {
                pm.MusicStart = pm.MusicEnd = 0;
                pm.Music = MusicFileBox.Text.Trim();
            }
            pm.MusicVolume = (int)MusicVolumeSlider.Value;
        }
        else
        {
            working.Loop = LoopBox.IsChecked == true;
            working.LoopFile = string.IsNullOrWhiteSpace(LoopFileBox.Text) ? null : LoopFileBox.Text.Trim();
            if ((working.Music ?? "") != MusicFileBox.Text.Trim()) working.MusicStart = working.MusicEnd = 0;
            working.Music = string.IsNullOrWhiteSpace(MusicFileBox.Text) ? null : MusicFileBox.Text.Trim();
            working.MusicVolume = (int)MusicVolumeSlider.Value;
        }
        ShowMusicRange();
        Dirty();
    }

    void OnPickSoundPack(object s, SelectionChangedEventArgs e)
    {
        if (SoundPackBox.SelectedValue is not string pack) return;
        working.Sounds.Pack = pack;
        SoundCustomPanel.Visibility = pack == "custom" ? Visibility.Visible : Visibility.Collapsed;
        Dirty();
    }

    void OnPickMoveWav(object s, RoutedEventArgs e) =>
        Pick("Fichiers audio|*.wav;*.mp3;*.flac;*.ogg;*.aac", Loc.T("Son de déplacement (télécommande)"), f => working.Sounds.MoveWav = f);

    void OnPickSelectWav(object s, RoutedEventArgs e) =>
        Pick("Fichiers audio|*.wav;*.mp3;*.flac;*.ogg;*.aac", Loc.T("Son de validation OK (télécommande)"), f => working.Sounds.SelectWav = f);

    void OnPreviewSound(object s, RoutedEventArgs e)
    {
        try
        {
            var pack = working.Sounds.Pack;
            var snd = string.IsNullOrWhiteSpace(pack) || pack == "none"
                ? new MenuSoundSettings { Pack = "discret", Volume = working.Sounds.Volume }
                : working.Sounds;
            var wav = SoundBank.BuildWav(snd, true);
            using var ms = new MemoryStream(wav);
            new System.Media.SoundPlayer(ms).Play();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            Status.Text = ex.Message;
        }
    }

    /// <summary>The whole menu in French or in English: the words of the Menu tab and those drawn in a template's buttons.</summary>
    void OnPickLanguage(object s, SelectionChangedEventArgs e)
    {
        if (LanguageBox.SelectedValue is not string language || language == working.ButtonLanguage) return; // shown by Rebind, not chosen
        working.Language(language);
        Rebind(); // the words are in the boxes
        Dirty();
    }

    /// <summary>A click on a background only selects it (so it can be removed); a double click or a drop on the page applies it.</summary>
    void OnBgPick(object s, SelectionChangedEventArgs e)
    {
        var selected = BgList.SelectedItem as Element;
        BgApplyPage.IsEnabled = selected != null;
        BgApplyCommon.IsEnabled = selected != null;
        BgRemove.IsEnabled = selected?.Removable == true;
    }

    /// <summary>Adds pictures to your library (a copy is kept in %APPDATA%\BurnSmith\library) and uses the last one.</summary>
    void OnBg(object s, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = Loc.Filter("Images et PSD|*.jpg;*.jpeg;*.png;*.bmp;*.svg;*.psd|Tous les fichiers|*.*"), Multiselect = true, Title = Loc.T("Images à ajouter à la bibliothèque") };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var added = new List<Element>();
            foreach (var file in dlg.FileNames)
            {
                if (Path.GetExtension(file).Equals(".psd", StringComparison.OrdinalIgnoreCase))
                {
                    var (comp, layers) = PsdReader.Read(file);
                    var png = comp ?? layers.FirstOrDefault()?.Png ?? throw new InvalidDataException("Le fichier PSD ne contient aucune image composite ni calque visible.");
                    var directory = Directory.CreateTempSubdirectory("BurnSmith-bg-");
                    var tmp = Path.Combine(directory.FullName, Path.GetFileNameWithoutExtension(file) + ".png");
                    try { File.WriteAllBytes(tmp, png); added.Add(ElementLibrary.Import(tmp)); }
                    finally
                    {
                        try { File.Delete(tmp); directory.Delete(); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                    }
                }
                else added.Add(ElementLibrary.Import(file));
            }
            LoadBackgrounds();
            if (added.Count > 0) ApplyBackground(added[^1]);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "BurnSmith");
        }
    }

    /// <summary>Picks the video or the sound of the moving menu; the files stay where they are (the path is stored).</summary>
    void Pick(string filter, string title, Action<string> set)
    {
        var dlg = new OpenFileDialog { Filter = filter + "|Tous les fichiers|*.*", Title = title };
        if (dlg.ShowDialog(this) != true) return;
        set(dlg.FileName);
        Rebind();
    }

    void OnLoopFile(object s, RoutedEventArgs e) =>
        Pick("Vidéos|*.mkv;*.mp4;*.avi;*.mov;*.m2ts;*.ts;*.wmv", "Vidéo du menu animé", f =>
        {
            if (PageMediaScopeBox.IsChecked == true && current != null)
            {
                var pm = working.PageMedias.FirstOrDefault(m => m.Page.Equals(current.Id, StringComparison.OrdinalIgnoreCase));
                if (pm == null) { pm = new PageMedia { Page = current.Id }; working.PageMedias.Add(pm); }
                pm.LoopFile = f;
            }
            else working.LoopFile = f;
        });

    void OnMusic(object s, RoutedEventArgs e) =>
        Pick("Sons|*.mp3;*.flac;*.wav;*.m4a;*.ogg;*.ac3;*.aac", "Musique du menu", f =>
        {
            if (PageMediaScopeBox.IsChecked == true && current != null)
            {
                var pm = working.PageMedias.FirstOrDefault(m => m.Page.Equals(current.Id, StringComparison.OrdinalIgnoreCase));
                if (pm == null) { pm = new PageMedia { Page = current.Id }; working.PageMedias.Add(pm); }
                if (pm.Music != f) pm.MusicStart = pm.MusicEnd = 0;
                pm.Music = f;
            }
            else
            {
                if (working.Music != f) working.MusicStart = working.MusicEnd = 0;
                working.Music = f;
            }
        });

    void OnBgRemove(object s, RoutedEventArgs e)
    {
        if (BgList.SelectedItem is not Element { Removable: true } mine) return;
        try
        {
            ElementLibrary.Remove(mine);
            if (string.Equals(ElementLibrary.Resolve(working.BackgroundImage), mine.Path, StringComparison.OrdinalIgnoreCase))
                working.BackgroundImage = null;
            foreach (var section in working.PageBackgrounds.Keys.ToArray())
                if (string.Equals(ElementLibrary.Resolve(working.PageBackgrounds[section]), mine.Path, StringComparison.OrdinalIgnoreCase))
                    working.PageBackgrounds.Remove(section);
            LoadBackgrounds();
            Dirty();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "BurnSmith");
        }
    }

    /// <summary>A picture for the kind of page on show ("scenes" for every scenes page); a template's own background gives way to it.</summary>
    void OnPageBg(object s, RoutedEventArgs e)
    {
        if (current == null) return;
        var dlg = new OpenFileDialog { Filter = Loc.Filter("Images|*.jpg;*.jpeg;*.png;*.bmp;*.svg|Tous les fichiers|*.*"), Title = Loc.T($"Fond de la page « {PageName(current.Id)} »") };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            ApplyPageBackground(ElementLibrary.Import(dlg.FileName));
            LoadBackgrounds();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "BurnSmith");
        }
    }

    void ApplyPageBackground(Element picture)
    {
        if (current == null) return;
        working.PageBackgrounds[MenuDesign.PageKind(current.Id)] = ElementLibrary.Reference(picture.Path);
        Dirty();
    }

    void OnPageBgClear(object s, RoutedEventArgs e)
    {
        if (current == null || !working.PageBackgrounds.Remove(MenuDesign.PageKind(current.Id))) return;
        Dirty();
    }

    void OnBgClear(object s, RoutedEventArgs e)
    {
        working.BackgroundImage = null;
        Rebind();
    }

    /// <summary>Leaves an installed template but keeps its background (by path, not copied): font, buttons, grid and colours become yours.</summary>
    void OnDetach(object s, RoutedEventArgs e)
    {
        var file = working.TemplateDir == null ? null : InstalledTemplate.Load(working.TemplateDir)?.BackgroundFile;
        working.TemplateDir = null;
        working.BackgroundImage = file == null ? null : ElementLibrary.Reference(file);
        Rebind();
    }

    void OnOk(object s, RoutedEventArgs e)
    {
        if (error != null) { MessageBox.Show(this, "Corrigez d'abord l'erreur de l'aperçu :\n" + error, "BurnSmith"); return; }
        Playback = PlaybackOptions.FromMode(Math.Max(0, PlayModeBox.SelectedIndex), Playback.Rewind) with
            { AutoStartSeconds = Playback.AutoStartSeconds, RememberPosition = Playback.RememberPosition };
        if (gallery.Any(t => t.Design.Name == working.Name)) TemplatePicks.Used(working.Name);
        DialogResult = true;
    }
}

/// <summary>Minimal "type a name" dialog.</summary>
static class Prompt
{
    public static string? Ask(Window owner, string title, string initial)
    {
        var box = new TextBox { Text = initial, MinWidth = 320, Margin = new Thickness(0, 0, 0, 16) };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 90, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Annuler", IsCancel = true, MinWidth = 90 };
        var win = new Window
        {
            Title = "BurnSmith", Owner = owner, Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x14, 0x14, 0x16)), SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new Thickness(20),
                Children = { new TextBlock { Text=title, TextWrapping=TextWrapping.Wrap, MaxWidth=440, Margin=new Thickness(0,0,0,12) }, box, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } } },
            },
        };
        ok.Click += (_, _) => win.DialogResult = true;
        win.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return win.ShowDialog() == true ? box.Text : null;
    }
}

/// <summary>A small decoded copy of a picture file for the gallery (the big one would be decoded for every row otherwise).</summary>
sealed class ThumbConverter : System.Windows.Data.IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
    {
        if (value is not string file || !File.Exists(file)) return null;
        try
        {
            if (MenuRenderer.IsSvg(file)) return MenuRenderer.SvgPicture(file); // vectors: no decoding, sharp at any tile size
            var img = new BitmapImage();
            img.BeginInit();
            img.UriSource = new Uri(file);
            img.DecodePixelWidth = 320; // the tile grows with the library column
            img.CacheOption = BitmapCacheOption.OnLoad; // does not keep the file open: "Retirer" can delete it
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or InvalidOperationException) { return null; } // InvalidDataException is an IOException
    }

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}
