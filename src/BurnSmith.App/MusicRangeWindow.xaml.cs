using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BurnSmith.Core;
using BurnSmith.Core.Menu;

namespace BurnSmith.App;

public partial class MusicRangeWindow : Window
{
    readonly MenuDesign design;
    readonly string file;
    readonly CancellationTokenSource lifetime = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(40) };
    readonly Stopwatch clock = new();
    CancellationTokenSource? listening;
    int start, end, duration, playFrom;
    bool updating, moveStart;
    int[] peaks = [];
    public double StartSeconds => start / 1000d;
    public double EndSeconds => end == duration ? 0 : end / 1000d;

    public MusicRangeWindow(MenuDesign source)
    {
        design = source;
        file = source.ExistingMusic() ?? throw new FileNotFoundException(source.Music);
        InitializeComponent();
        Filename.Text = Path.GetFileName(file);
        Filename.ToolTip = file;
        From.IsEnabled = Until.IsEnabled = false;
        timer.Tick += (_, _) => SetPosition(Math.Min(end, playFrom + (int)clock.ElapsedMilliseconds));
        Closed += (_, _) => { Stop(); lifetime.Cancel(); };
        Loaded += async (_, _) =>
        {
            try
            {
                var token = lifetime.Token;
                await Task.Run(() => Tools.WithCancel(token, () => ReadPeaks(token)), token);
                if (token.IsCancellationRequested) return;
                LengthLabel.Text = Stamp(duration);
                From.IsEnabled = Until.IsEnabled = All.IsEnabled = true;
                SetRange((int)Math.Round(design.MusicStart * 1000),
                    design.MusicEnd == 0 ? duration : (int)Math.Round(design.MusicEnd * 1000));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Status.Text = ex.Message; }
        };
    }

    void ReadPeaks(CancellationToken token)
    {
        var temp = Directory.CreateTempSubdirectory("bs-wave-").FullName;
        try
        {
            var raw = Path.Combine(temp, "wave.pcm");
            Tools.Run(Tools.Find("ffmpeg.exe"), ["-v", "error", "-i", file, "-map", "0:a:0", "-vn",
                "-ar", "8000", "-ac", "1", "-f", "s16le", raw]);
            using var stream = File.OpenRead(raw);
            var count = stream.Length / 2;
            if (count < 8) throw new InvalidDataException(Loc.T("La piste audio est indisponible."));
            var result = new int[1600];
            var bytes = new byte[65536];
            while (stream.Position < stream.Length)
            {
                token.ThrowIfCancellationRequested();
                var offset = stream.Position;
                var size = (int)Math.Min(bytes.Length, stream.Length - offset);
                stream.ReadExactly(bytes, 0, size);
                for (int i = 0; i < size; i += 2)
                {
                    var k = (int)((offset + i) * result.Length / stream.Length);
                    result[k] = Math.Max(result[k], Math.Abs((int)BitConverter.ToInt16(bytes, i)));
                }
            }
            peaks = result;
            duration = checked((int)Math.Round(count / 8d));
        }
        finally { Tools.TryDelete(temp); }
    }

    static string Stamp(int ms) => $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
    static int Parse(string text)
    {
        var parts = text.Trim().Replace(',', '.').Split(':');
        if (parts.Length == 3 && parts[2].Length == 3) text = $"{parts[0]}:{parts[1]}.{parts[2]}";
        else if (parts.Length > 2) return -1;
        if (parts.Length >= 2 && (!int.TryParse(parts[1].Split('.')[0], out int seconds) || seconds is < 0 or >= 60)) return -1;
        if (Timecode.Parse(text) is not double s || !double.IsFinite(s) || s < 0 || s > int.MaxValue / 1000d || Math.Abs(s - Math.Round(s, 3)) > 1e-8) return -1;
        return (int)Math.Round(s * 1000);
    }

    void SetRange(int a, int b, bool format = true)
    {
        Stop();
        updating = true;
        if (format) { From.Text = Stamp(a); Until.Text = Stamp(b); }
        var valid = a >= 0 && b > a && b <= duration;
        Apply.IsEnabled = Seek.IsEnabled = Play.IsEnabled = valid;
        if (valid)
        {
            (start, end) = (a, b);
            Seek.Minimum = start;
            Seek.Maximum = end;
            Seek.Value = start;
            Position.Text = Stamp(start);
            Status.Text = Loc.T("Durée de la sélection") + "   " + Stamp(end - start);
            Draw();
        }
        else Status.Text = Loc.T("Choisissez un début et une fin dans la piste, dans cet ordre.");
        updating = false;
    }

    void Draw()
    {
        if (peaks.Length == 0 || duration == 0 || Wave.ActualWidth <= 0) return;
        Wave.Children.Clear();
        var w = Wave.ActualWidth;
        var mid = Wave.ActualHeight / 2;
        var max = Math.Max(1, peaks.Max());
        var selected = new System.Windows.Shapes.Rectangle { Width = w * (end - start) / duration, Height = mid * 2, Fill = new SolidColorBrush(Color.FromRgb(105, 35, 57)) };
        Canvas.SetLeft(selected, w * start / duration);
        Wave.Children.Add(selected);
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            for (int k = 0; k < peaks.Length; k++)
            {
                var x = w * k / peaks.Length;
                var h = Math.Max(0.5, mid * 0.9 * peaks[k] / max);
                ctx.BeginFigure(new Point(x, mid - h), false, false);
                ctx.LineTo(new Point(x, mid + h), true, false);
            }
        }
        Wave.Children.Add(new System.Windows.Shapes.Path { Data = path, Stroke = Brushes.LightPink, StrokeThickness = 1 });
        foreach (var t in new[] { start, end })
        {
            var x = Math.Clamp(w * t / duration, 1, Math.Max(1, w - 1));
            Wave.Children.Add(new System.Windows.Shapes.Line { X1 = x, X2 = x, Y2 = mid * 2, Stroke = Brushes.White, StrokeThickness = 2 });
        }
    }

    void ResizeWave(object sender, SizeChangedEventArgs e) => Draw();
    void Typed(object sender, TextChangedEventArgs e)
    {
        if (!updating && duration > 0) SetRange(Parse(From.Text), Parse(Until.Text), false);
    }
    void Nudge(object sender, KeyEventArgs e)
    {
        if (!Apply.IsEnabled || e.Key is not (Key.Up or Key.Down)) return;
        int step = e.Key == Key.Up ? 1 : -1;
        if (sender == From) SetRange(Math.Clamp(start + step, 0, end - 1), end);
        else SetRange(start, Math.Clamp(end + step, start + 1, duration));
        e.Handled = true;
    }
    int At(MouseEventArgs e) => (int)Math.Round(duration * Math.Clamp(e.GetPosition(Wave).X / Wave.ActualWidth, 0, 1));
    void Grab(object sender, MouseButtonEventArgs e)
    {
        if (duration <= 0 || end <= start) return;
        moveStart = Math.Abs(At(e) - start) <= Math.Abs(At(e) - end);
        Wave.CaptureMouse();
        Drag(sender, e);
    }
    void Drag(object sender, MouseEventArgs e)
    {
        if (!Wave.IsMouseCaptured) return;
        if (moveStart) SetRange(Math.Min(At(e), end - 1), end);
        else SetRange(start, Math.Max(At(e), start + 1));
    }
    void Release(object sender, MouseButtonEventArgs e) => Wave.ReleaseMouseCapture();
    void Reset(object sender, RoutedEventArgs e) => SetRange(0, duration);
    void Accept(object sender, RoutedEventArgs e) => DialogResult = true;

    void SetPosition(int ms)
    {
        updating = true;
        Seek.Value = ms;
        Position.Text = Stamp(ms);
        updating = false;
    }
    void SeekChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updating) return;
        Stop();
        Position.Text = Stamp((int)e.NewValue);
    }
    void Stop()
    {
        listening?.Cancel();
        listening = null;
        timer.Stop();
        Play.Content = Loc.T("Écouter");
    }
    async void Listen(object sender, RoutedEventArgs e)
    {
        if (listening != null) { Stop(); return; }
        using var session = listening = new CancellationTokenSource();
        playFrom = Seek.Value >= end ? start : (int)Seek.Value;
        Play.Content = Loc.T("Pause");
        var length = (end - playFrom) / 1000d;
        try
        {
            var gain = FormattableString.Invariant($"volume={design.MusicVolume / 100d}");
            clock.Restart();
            timer.Start();
            await DiscPreviewMedia.Play(null, new(file, playFrom / 1000d, 0, gain + design.MusicEnvelope(length)),
                length, (_, _, _) => { }, msg => Status.Text = msg, session.Token);
            if (!session.IsCancellationRequested) SetPosition(start);
        }
        catch (OperationCanceledException) when (session.IsCancellationRequested) { }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Status.Text = ex.Message; }
        finally { if (listening == session) Stop(); }
    }
}
