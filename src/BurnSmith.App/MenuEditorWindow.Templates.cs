using System.Windows;
using System.Windows.Controls;
using BurnSmith.Core.Menu;

namespace BurnSmith.App;

public partial class MenuEditorWindow
{
    sealed record GalleryTemplate(TemplateCatalog.Found Entry, bool Personal = false)
    {
        public MenuDesign Design => Entry.Design;
        public string Label => Personal ? Design.Name : Entry.Label;
        public string? Thumbnail => Entry.Thumbnail;
        public bool Favorite => Entry.Favorite;
        public TemplateGroup Group { get; } = TemplateUsage.GalleryGroup(Entry.Design.Name);
        public override string ToString() => Label;
    }

    List<TemplateCatalog.Found> catalog = [];
    List<GalleryTemplate> gallery = [];
    TemplateGroup group;
    bool narrow, syncingTemplates;

    static string GroupLabel(TemplateGroup value) => value switch
    {
        TemplateGroup.Film => "Film",
        TemplateGroup.Series => "Série",
        TemplateGroup.Event => "Événement",
        _ => "Tous",
    };

    void LoadGallery()
    {
        gallery = [.. catalog.Select(t => new GalleryTemplate(t)),
            .. Templates.Entries().Select(t => new GalleryTemplate(new(t.Design, t.Thumbnail), Personal: true))];
        RefreshGallery();
    }

    void RefreshGallery()
    {
        if (TemplateList == null) return; // filter events can fire while XAML is loading
        var search = SearchBox.Text.Trim();
        var matches = gallery.Where(t => t.Personal || TemplateShape.IsNarrow(t.Design.Name) == narrow)
            .Where(t => TemplatePicks.Matches(t.Entry, search) || TemplatePicks.Contains(Loc.T(t.Label), search)
                || TemplatePicks.Contains(GroupLabel(t.Group), search) || TemplatePicks.Contains(Loc.T(GroupLabel(t.Group)), search))
            .ToList();
        foreach (var filter in GalleryFilters.Children.OfType<RadioButton>())
        {
            var filterGroup = (TemplateGroup)filter.Tag;
            var count = filterGroup == TemplateGroup.All ? matches.Count : matches.Count(t => t.Group == filterGroup);
            filter.Content = $"{Loc.T(GroupLabel(filterGroup))} ({count})";
        }

        var recent = TemplatePicks.Recent();
        var items = matches.Where(t => group == TemplateGroup.All || t.Group == group)
            .OrderBy(t => !t.Favorite)
            .ThenBy(t => recent.FindIndex(name => name.Equals(t.Entry.Label, StringComparison.OrdinalIgnoreCase)) is var index && index >= 0 ? index : int.MaxValue)
            .ThenBy(t => t.Design.Name is not ("Film minimal" or "Série minimal" or "Horizon cuivre" or "Minuit électrique" or "Première" or "Festival"))
            .ToList();
        var selected = TemplateList.SelectedItem as GalleryTemplate;
        syncingTemplates = true;
        try
        {
            TemplateList.ItemsSource = items;
            SyncTemplateSelection(selected);
        }
        finally { syncingTemplates = false; }
        NoTemplates.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearTemplateSearch.IsEnabled = SearchBox.Text.Length > 0;
    }

    void SyncTemplateSelection(GalleryTemplate? preferred = null)
    {
        CurrentTemplate.Text = $"{Loc.T("Modèle actif")} · {Loc.T(TemplateShape.Base(working.Name))}";
        if (TemplateList.ItemsSource is not List<GalleryTemplate> items) return;

        bool IsCurrent(GalleryTemplate t) => t.Design.Name == working.Name && t.Design.Category == working.Category
            && t.Design.Kind == working.Kind && t.Design.TemplateDir == working.TemplateDir;
        preferred ??= TemplateList.SelectedItem as GalleryTemplate;
        var selected = preferred != null && IsCurrent(preferred)
            ? items.FirstOrDefault(t => t.Personal == preferred.Personal && IsCurrent(t))
            : null;

        var wasSyncing = syncingTemplates;
        syncingTemplates = true;
        try { TemplateList.SelectedItem = selected ?? items.FirstOrDefault(IsCurrent); }
        finally { syncingTemplates = wasSyncing; }
    }

    void OnTemplateFilter(object s, RoutedEventArgs e)
    {
        if (s is not RadioButton { Tag: TemplateGroup selected }) return;
        group = selected;
        RefreshGallery();
        if (TemplateList?.Items.Count > 0) TemplateList.ScrollIntoView(TemplateList.Items[0]);
    }

    void OnSearch(object s, TextChangedEventArgs e) => RefreshGallery();

    void OnClearTemplateSearch(object s, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    void OnPick(object s, SelectionChangedEventArgs e)
    {
        if (syncingTemplates || TemplateList.SelectedItem is not GalleryTemplate template) return;
        working.TakeLook(template.Design);
        Rebind();
    }

    void OnStar(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not GalleryTemplate t) return;
        TemplatePicks.Star(t.Design.Name, !t.Favorite);
        RefreshGallery();
    }

    /// <summary>Changing shape offers the matching variant of the current model when available.</summary>
    void OnShape(object s, RoutedEventArgs e)
    {
        if (Shape43.IsChecked == narrow) return;
        narrow = Shape43.IsChecked == true;
        var twin = TemplateShape.Pick(working, narrow, catalog.Select(t => t.Design));
        if (twin != working)
        {
            working.TakeLook(twin);
            Rebind();
        }
        RefreshGallery();
    }

    void OnQuickBlank(object s, RoutedEventArgs e)
    {
        working.TakeLook(BuiltInTemplates.Blank(working.Title));
        Rebind();
        ShowStep(EditorStep.Pages);
    }

    void OnTemplateActions(object s, RoutedEventArgs e)
    {
        if (s is not Button { ContextMenu: { } menu } button) return;
        menu.PlacementTarget = button;
        menu.DataContext = button.DataContext;
        menu.IsOpen = true;
    }

    void OnMineRename(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not GalleryTemplate { Personal: true } t) return;
        var next = Prompt.Ask(this, "Renommer le modèle", t.Design.Name)?.Trim();
        if (string.IsNullOrEmpty(next) || next == t.Design.Name) return;
        try { Templates.Rename(t.Design.Name, next); LoadGallery(); }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, "BurnSmith"); }
    }

    void OnMineDuplicate(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not GalleryTemplate { Personal: true } t) return;
        var copy = Prompt.Ask(this, "Nom de la copie", t.Design.Name + " (copie)")?.Trim();
        if (string.IsNullOrEmpty(copy)) return;
        try { Templates.Duplicate(t.Design.Name, copy); LoadGallery(); }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, "BurnSmith"); }
    }

    void OnMineDelete(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not GalleryTemplate { Personal: true } t) return;
        if (MessageBox.Show(this, $"Supprimer définitivement le modèle « {t.Design.Name} » ?", "BurnSmith", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try { Templates.Delete(t.Design.Name); LoadGallery(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, "BurnSmith"); }
    }

    void OnSave(object s, RoutedEventArgs e)
    {
        var name = Prompt.Ask(this, "Enregistrer le modèle", working.Name)?.Trim();
        if (string.IsNullOrEmpty(name)) return;
        var template = working.Clone();
        template.Name = name;
        try
        {
            Templates.Save(template);
            working.Name = name;
            LoadGallery();
            Rebind();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "BurnSmith");
        }
    }
}
