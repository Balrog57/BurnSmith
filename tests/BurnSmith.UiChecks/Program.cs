using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using BurnSmith.App;
using BurnSmith.Core;
using BurnSmith.Core.Menu;

static partial class Checks
{
    const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static readonly Process Me = Process.GetCurrentProcess();
    static void Sample(string point)
    {
        Me.Refresh();
        Console.WriteLine($"{point} WS={Me.WorkingSet64>>20} private={Me.PrivateMemorySize64>>20} peakWS={Me.PeakWorkingSet64>>20} managed={GC.GetTotalMemory(false)>>20} MiB");
    }
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("OK "+name);
    }
    static async Task Select(MenuEditorWindow editor,string page)
    {
        await (Task)typeof(MenuEditorWindow).GetMethod("ShowSnapshotPage",Instance)!.Invoke(editor,[page])!;
    }
    [STAThread]
    static int Main(string[] args)
    {
        Console.OutputEncoding=System.Text.Encoding.UTF8;
        var app = new App {ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.InitializeComponent();
        typeof(App).Assembly.GetType("BurnSmith.App.Loc")!.GetMethod("Start")!.Invoke(null,["fr"]);
        int status=1;
        Dispatcher.CurrentDispatcher.InvokeAsync(async () =>
        {
            try
            {
                await Run(args);
                status=0;
            }
            catch(Exception e) { Console.Error.WriteLine(e); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        Dispatcher.Run();
        return status;
    }
    static async Task Run(string[] args)
    {
        var temp=Directory.CreateTempSubdirectory("bs-ui-").FullName;
        Console.WriteLine(temp);
        Directory.CreateDirectory(Path.Combine(temp,"images"));
        typeof(AppFiles).GetField("library",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,temp);
        if (args[0]=="controls") { await Controls(temp,Path.GetFullPath(args[1])); return; }
        if (args[0] is "photos" or "intro" or "main" or "dvd" or "hdmv" or "bdj" or "gpu" or "hdr" or "mixed" or "music" or "navigation")
        {
            await ProjectChecks(temp,Path.GetFullPath(args[1]),args[0]);
            return;
        }
        var picture=Path.GetFullPath(args[0]);
        int count=int.Parse(args[1]);
        var design=new MenuDesign {Title="Série",Popup=true};
        string Artwork(int i)
        {
            if(!args.Contains("distinct"))return picture;
            string file=Path.Combine(temp,$"cover{i}.jpg");
            File.Copy(picture,file);
            return file;
        }
        var titles=Enumerable.Range(1,count).Select(i=>new TitleEntry($"Épisode {i}",i,Artwork(i))).ToList();
        var content=new MenuContent(1,picture,Enumerable.Repeat<string?>(picture,96).ToList(),titles,["Français","English"],["Français"]);
        Sample("initial");
        var editor=new MenuEditorWindow(design,picture,content);
        editor.Show();
        await Select(editor,"root");
        var strip=(ListBox)editor.FindName("PageStrip");
        var slides=strip.Items.Cast<MenuEditorWindow.Slide>().ToList();
        Console.WriteLine($"Titles={count} Pages={slides.Count}");
        Sample("open");
        var preview=new System.Windows.Media.Imaging.RenderTargetBitmap((int)editor.ActualWidth,(int)editor.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        preview.Render(editor);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(preview));
        using(var file=File.Create(Path.Combine(temp,"editor.png"))) encoder.Save(file);
        for (int pass=1;pass<=2;pass++)
        {
            foreach(var slide in slides) await Select(editor,slide.Id);
            Sample($"pass{pass}");
        }
        Check(slides.Count>10,"navigation");
        var shot=typeof(MenuEditorWindow).GetField("shot",Instance)!.GetValue(editor)!;
        var cache=(System.Collections.IDictionary)shot.GetType().GetProperty("Cache")!.GetValue(shot)!;
        Check(cache.Count<=4,"preview cache bounded");
        Check(Me.PeakWorkingSet64<1536L*1024*1024,"peak below 1536 MiB");
        editor.Close();
        await Task.Delay(500);
        Sample("closed");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        await Task.Delay(500);
        Sample("after forced collection");
    }
}
