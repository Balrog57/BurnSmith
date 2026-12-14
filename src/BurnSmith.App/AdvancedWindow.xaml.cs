using System.Windows;
using System.Windows.Controls;
using BurnSmith.Core;

namespace BurnSmith.App;

/// <summary>
/// The advanced settings: the disc (<see cref="Output"/>, shared with the main window's list), the picture quality, how the menu plays the titles,
/// chapter spacing and the encoder settings. What only a Blu-ray has is hidden for a DVD; a 4K disc has its own processing mode (Passthrough copies the HEVC, Conversion makes it again).
/// </summary>
public partial class AdvancedWindow : Window
{
    public string Volume { get; private set; }
    public int ChapterMinutes { get; private set; }
    public EncodeOptions Encode { get; private set; }
    public PlaybackOptions Playback { get; private set; }
    public Output Output { get; private set; }
    /// <summary>How the disc draws its text subtitles; null = the usual look.</summary>
    public SubtitleStyle? Subtitles { get; private set; }
    /// <summary>Blu-ray: the menu as native HDMV navigation (fewer functions, see <see cref="HdmvMenu"/> in Core) instead of the BD-J program.</summary>
    public bool HdmvMenu { get; private set; }

    static readonly (string Name, string Rgb)[] SubColors = [("Blanc", "FFFFFF"), ("Jaune", "FFE600"), ("Gris clair", "D0D0D0"), ("Bleu clair", "8FE3FF"), ("Vert clair", "A6FFA6")];
    static readonly int[] SubSizes = [60, 75, 90, 100, 110, 125, 150, 175, 200];

    static readonly double[] Rates = [0, 23.976, 24, 25, 29.97, 50, 59.94]; // 0 = as the source
    static readonly (string Name, int Crf, string Preset)[] Speeds = [("Rapide (fichier plus gros)", 20, "veryfast"), ("Standard", 17, "medium"), ("Lente (meilleure qualité)", 14, "slow")];
    // index 0 = fit the disc, the last = typed in; Blu-ray: 1 = the source's own quality. A DVD is always made again in MPEG-2: it has no "source" choice
    static readonly (string Name, int Kbps)[] BdRates = [("Adapter au disque", 0), ("Identique à la source", 0), ("15 Mbps", 15000), ("20 Mbps", 20000), ("30 Mbps", 30000), ("Personnaliser", -1)];
    static readonly (string Name, int Kbps)[] UhdRates = [("Adapter au disque", 0), ("Identique à la source", 0), ("30 Mbps", 30000), ("50 Mbps", 50000), ("60 Mbps", 60000), ("Personnaliser", -1)];
    static readonly (string Name, int Kbps)[] DvdRates = [("Adapter au disque", 0), ("5 Mbps", 5000), ("7 Mbps", 7000), ("9 Mbps", 9000), ("Personnaliser", -1)];
    readonly (string Name, int Kbps)[] rates = BdRates;
    readonly bool dvd, uhd;
    int Custom => rates.Length - 1;
    (int Min, int Max) Range => dvd ? (2000, 9000) : uhd ? (2000, 60000) : (2000, 35000);
    bool Passthrough => uhd && TreatBox.SelectedIndex == 0;

    readonly Func<Output, EncodeOptions, double?>? estimate;
    bool ready;

    /// <param name="estimate">Size in GB of the disc for a given output and encoding (null = no video yet).</param>
    public AdvancedWindow(string volume, int chapterMinutes, EncodeOptions encode, PlaybackOptions playback, string kind, IReadOnlyList<Output> outputs, Output output,
                          Func<Output, EncodeOptions, double?>? estimate = null, SubtitleStyle? subtitles = null, bool hdmvMenu = false)
    {
        InitializeComponent();
        MaxHeight = Math.Min(MaxHeight, SystemParameters.WorkArea.Height - 16);
        HdmvMenu = hdmvMenu;
        (hdmvMenu ? MenuHdmv : MenuBdj).IsChecked = true;
        MenuKindPanel.Visibility = kind == "dvd" ? Visibility.Collapsed : Visibility.Visible; // a DVD's menu is always native
        LanguageBox.ItemsSource = new[] { "Français", "English" };
        LanguageBox.SelectedIndex = Loc.Saved() == "en" ? 1 : 0;
        this.estimate = estimate;
        Volume = volume;
        ChapterMinutes = chapterMinutes;
        Encode = encode;
        Playback = playback;
        Output = output;
        VolumeBox.Text = volume;
        OutputBox.ItemsSource = outputs;
        OutputBox.SelectedItem = output;
        ChapterBox.ItemsSource = new[] { 1, 2, 3, 5, 10, 15 };
        ChapterBox.SelectedItem = chapterMinutes;
        var look = subtitles ?? new();
        SubFontBox.ItemsSource = new[] { "Par défaut (Calibri sur un Blu-ray, Arial sur un DVD)" }.Concat(System.Windows.Media.Fonts.SystemFontFamilies.Select(f => f.Source).Order()).ToList();
        SubFontBox.SelectedIndex = look.Font == null ? 0 : Math.Max(0, SubFontBox.Items.IndexOf(look.Font));
        SubSizeBox.ItemsSource = SubSizes.Append(look.Scale).Distinct().Order().ToList(); // a size a project or the command line set stays in the list
        SubSizeBox.SelectedItem = look.Scale;
        SubColorBox.ItemsSource = SubColors.Select(c => c.Name).Concat(SubColors.Any(c => c.Rgb == look.Rgb) ? [] : ["#" + look.Rgb]).ToList();
        SubColorBox.SelectedIndex = Array.FindIndex(SubColors, c => c.Rgb == look.Rgb) is var known and >= 0 ? known : SubColors.Length;
        SubPosSlider.Value = look.Lift;
        SubHdrNitsSlider.Value = look.CalibratedNits > 0 ? look.CalibratedNits : 203;

        dvd = kind == "dvd";
        uhd = kind == "uhd";
        if (dvd) rates = DvdRates; else if (uhd) rates = UhdRates;
        TreatLabel.Visibility = TreatBox.Visibility = TreatNote.Visibility = uhd ? Visibility.Visible : Visibility.Collapsed;
        ModeLabel.Visibility = ModeBox.Visibility = uhd ? Visibility.Collapsed : Visibility.Visible; // the 4K disc says it in "Mode de traitement"
        TreatBox.ItemsSource = new[] { "Passthrough", "Conversion" };
        TreatBox.SelectedIndex = encode.ForceReencode || encode.BdKbps > 0 ? 1 : 0;
        DvdPanel.Visibility = dvd ? Visibility.Visible : Visibility.Collapsed;
        EncodePanel.Visibility = dvd ? Visibility.Collapsed : Visibility.Visible;
        RateBox.ToolTip = $"Débit vidéo, de {Range.Min} à {Range.Max} kb/s";
        (encode.DvdPal switch { true => TvPal, false => TvNtsc, null => TvAuto }).IsChecked = true;
        (encode.DvdWide ? Wide : Narrow).IsChecked = true;

        var kbps = dvd ? encode.DvdKbps : encode.BdKbps;
        QualityBox.ItemsSource = rates.Select(r => r.Name).ToList();
        QualityBox.SelectedIndex = kbps > 0 ? (Array.FindIndex(rates, r => r.Kbps == kbps) is var rate and >= 0 ? rate : Custom) : dvd || encode.FitDisc ? 0 : 1;
        RateBox.Text = kbps > 0 ? kbps.ToString() : dvd ? "6000" : "15000";
        ModeBox.ItemsSource = new[] { "Automatique (copie si la vidéo convient)", "Toujours convertir" };
        ModeBox.SelectedIndex = encode.ForceReencode ? 1 : 0;
        GpuBox.IsChecked = encode.Gpu;
        LosslessBox.IsChecked = encode.Lossless;
        CopyEac3Box.IsChecked = encode.CopyEac3;
        AllowConversionBox.IsChecked = encode.AllowConversion;
        NormalizeAudioBox.IsChecked = encode.NormalizeAudio;
        FpsBox.ItemsSource = Rates.Select(r => r == 0 ? "Comme la source" : r.ToString("0.###")).ToList();
        FpsBox.SelectedIndex = Math.Max(0, Array.IndexOf(Rates, encode.Fps ?? 0));
        SpeedBox.ItemsSource = Speeds.Select(q => q.Name).ToList();
        SpeedBox.SelectedIndex = Array.FindIndex(Speeds, q => q.Crf == encode.Crf && q.Preset == encode.Preset) is var speed and >= 0 ? speed : 1;

        (Playback.Mode == 0 ? Mode0 : Playback.Mode == 1 ? Mode1 : Mode2).IsChecked = true;
        Rewind0.IsChecked = Rewind1.IsChecked = playback.Rewind;
        AutoStartPanel.Visibility = kind == "dvd" ? Visibility.Collapsed : Visibility.Visible;
        AutoStartBox.Text = playback.AutoStartSeconds.ToString();
        RememberPositionBox.Visibility = kind == "dvd" ? Visibility.Collapsed : Visibility.Visible;
        RememberPositionBox.IsChecked = playback.RememberPosition;
        ready = true;
        RefreshCacheInfo();
        _ = LoadGpuLabelAsync();
        OnMode(null!, null!);
        OnQuality(null!, null!);
    }

    async Task LoadGpuLabelAsync()
    {
        try
        {
            var (vendor, label) = await Task.Run(() => BluRay.HardwareGpu.Value);
            GpuBox.Content = vendor == BluRay.GpuVendor.None
                ? Loc.T("Convertir avec la carte graphique (aucun GPU détecté)")
                : Loc.T("Convertir avec la carte graphique") + $" ({label})";
        }
        catch { }
    }

    void RefreshCacheInfo()
    {
        var (count, bytes) = EncodeCache.Stats();
        CacheInfoText.Text = count == 0
            ? "Cache des encodages : vide"
            : $"Cache des encodages : {bytes / 1e9:0.00} Go ({count} titre{(count > 1 ? "s" : "")}, limite 100 Go)";
        ClearCacheButton.IsEnabled = count > 0;
    }

    void OnClearCache(object s, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Supprimer tous les titres en cache ? Les prochaines fabrications devront réencoder si nécessaire.",
            "Vider le cache", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        EncodeCache.Clear();
        RefreshCacheInfo();
    }

    int ChosenRate => QualityBox.SelectedIndex is var i && i > 0 && rates[i].Kbps > 0 ? rates[i].Kbps
        : QualityBox.SelectedIndex == Custom && int.TryParse(RateBox.Text, out var typed) ? Math.Clamp(typed, Range.Min, Range.Max) : 0;

    EncodeOptions Current()
    {
        var speed = Speeds[Math.Max(0, SpeedBox.SelectedIndex)];
        var output = OutputBox.SelectedItem as Output ?? Output;
        // each kind keeps the other's rate as it was
        // a 4K passthrough never re-encodes: no rate, no fitting
        return new EncodeOptions(uhd ? !Passthrough : ModeBox.SelectedIndex == 1, speed.Crf, speed.Preset, dvd ? ChosenRate : Encode.DvdKbps,
            dvd ? Encode.BdKbps : Passthrough ? 0 : ChosenRate, dvd ? Encode.FitDisc : !Passthrough && QualityBox.SelectedIndex == 0, output.Hd720,
            TvPal.IsChecked == true ? true : TvNtsc.IsChecked == true ? false : null, Narrow.IsChecked != true,
            GpuBox.IsChecked == true, dvd ? Encode.Fps : FpsBox.SelectedIndex > 0 ? Rates[FpsBox.SelectedIndex] : null,
            LosslessBox.IsChecked == true, CopyEac3Box.IsChecked == true, NormalizeAudioBox.IsChecked == true, Encode.CopyTrueHd, AllowConversionBox.IsChecked == true);
    }

    void OnQuality(object s, RoutedEventArgs e)
    {
        if (!ready) return;
        QualityBox.IsEnabled = !Passthrough;
        RateBox.IsEnabled = !Passthrough && QualityBox.SelectedIndex == Custom;
        OnRefresh(s, e);
    }

    void OnRefresh(object s, RoutedEventArgs e)
    {
        if (!ready || OutputBox.SelectedItem is not Output output) return;
        var gb = estimate?.Invoke(output, Current());
        SizeText.Text = gb == null ? "—" : $"{gb:0.00} Go";
        SizeText.ToolTip = gb == null ? "Ajoutez une vidéo pour voir la taille du disque."
            : output.Unlimited ? $"≈ {gb:0.0} Go, sans limite de taille"
            : $"≈ {gb:0.0} Go sur {output.Usable:0.#} Go utilisables{(gb > output.Usable ? " : trop grand pour ce support" : "")}";
        if (!output.Unlimited && gb > output.Usable) SizeText.Foreground = System.Windows.Media.Brushes.IndianRed; else SizeText.ClearValue(ForegroundProperty);
    }

    /// <summary>"Rembobiner" belongs to its own radio button only.</summary>
    void OnMode(object s, RoutedEventArgs e)
    {
        if (!ready) return;
        Rewind0.IsEnabled = Mode0.IsChecked == true;
        Rewind1.IsEnabled = Mode1.IsChecked == true;
    }

    void OnOk(object s, RoutedEventArgs e)
    {
        var name = VolumeBox.Text.Trim();
        if (name.Length > 0) Volume = name;
        if (ChapterBox.SelectedItem is int minutes) ChapterMinutes = minutes;
        if (OutputBox.SelectedItem is Output output) Output = output;
        Encode = Current();
        var look = new SubtitleStyle(SubFontBox.SelectedIndex > 0 ? (string)SubFontBox.SelectedItem : null, SubSizeBox.SelectedItem is int size ? size : 100,
                                     SubColorBox.SelectedIndex is var c and >= 0 && c < SubColors.Length ? SubColors[c].Rgb : ((string)SubColorBox.SelectedItem).TrimStart('#'), (int)SubPosSlider.Value, (int)SubHdrNitsSlider.Value);
        Subtitles = look == new SubtitleStyle() ? null : look;
        var mode = Mode0.IsChecked == true ? 0 : Mode1.IsChecked == true ? 1 : 2;
        Playback = PlaybackOptions.FromMode(mode, mode == 0 ? Rewind0.IsChecked == true : mode == 1 ? Rewind1.IsChecked == true : true)
            with { AutoStartSeconds = int.TryParse(AutoStartBox.Text, out var seconds) ? Math.Clamp(seconds, 0, 300) : 0, RememberPosition = RememberPositionBox.IsChecked == true };
        HdmvMenu = MenuHdmv.IsChecked == true;
        if ((LanguageBox.SelectedIndex == 1 ? "en" : "fr") is var language && language != Loc.Saved())
        {
            Loc.Save(language);
            // said in both: the reader may know only the language just chosen
            MessageBox.Show(this, "La langue changera au prochain démarrage de BurnSmith.\n\nThe language will change the next time BurnSmith starts.", "BurnSmith");
        }
        DialogResult = true;
    }
}
