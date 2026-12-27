using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using BurnSmith.App;
using BurnSmith.Core;
using BurnSmith.Core.Menu;

static partial class Checks
{
    static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject
    {
        if(root is T item) yield return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var child in Find<T>(VisualTreeHelper.GetChild(root,i))) yield return child;
    }
    static Button ButtonBy(Window w,string text) => Find<Button>(w).First(b=>b.Content?.ToString()==text);
    static void Handle(Window owner,Action<Window> act)
    {
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(350)};
        timer.Tick+=(_,_)=>{
            if(owner.OwnedWindows.OfType<Window>().FirstOrDefault(w=>w.IsVisible) is not {} dialog)return;
            timer.Stop();
            Console.WriteLine(dialog.Title);
            act(dialog);
        };
        timer.Start();
    }
    static async Task ProjectChecks(string temp,string dir,string mode)
    {
        var w=new MainWindow();
        w.Show();
        await w.DefaultDesignLoaded;
        var list=(ItemsControl)w.FindName("TitleList");
        DiscTitle Title(int i)
        {
            var row=list.Items[i];
            return (DiscTitle)row.GetType().GetMethod("ToDisc")!.Invoke(row,null)!;
        }
        async Task Row(int index,string tooltip,string action)
        {
            w.UpdateLayout();
            var b=Find<Button>(list).First(x=>x.ToolTip?.ToString()?.StartsWith(tooltip)==true && ReferenceEquals(x.DataContext,list.Items[index]));
            Click(b);
            await Task.Delay(350);
            var menu=PresentationSource.CurrentSources.OfType<PresentationSource>()
                .Where(x=>x.RootVisual!=null).SelectMany(x=>Find<ContextMenu>(x.RootVisual)).First(x=>x.IsOpen && x.PlacementTarget==b);
            Menu(menu,action);
        }
        if(mode=="intro")
        {
            foreach(var t in BluRay.ListDiscTitles(Path.Combine(dir,"pophdmv"))) Console.WriteLine(t.Summary);
            Handle(w,dialog=>{Click(ButtonBy(dialog,"Tout cocher"));Click(ButtonBy(dialog,"Importer"));});
            await w.LoadSource(Path.Combine(dir,"pophdmv"));
            for(int i=0;i<list.Items.Count;i++)Console.WriteLine($"{Title(i).Name} intro={Title(i).Intro}");
            Check(list.Items.Count==2 && (Title(0).Intro||Title(1).Intro),"Intro");
        }
        else if(mode=="photos")
        {
            Answer(w,"2","fondu","in,1,16,out");
            string[] pics=Enumerable.Range(1,4).Select(n=>Path.Combine(temp,$"{n}.jpg")).ToArray();
            foreach(var pic in pics) File.Copy(Path.Combine(dir,"hd/BDMV/META/DL/thumbnail_640x360.jpg"),pic);
            await (Task)typeof(MainWindow).GetMethod("AddFiles",Instance)!.Invoke(w,[pics])!;
            Check(list.Items.Count==1 && BluRay.Probe(Title(0).Video).Duration>4,"motion slideshow");
        }
        else if(mode=="main")
        {
            foreach(var name in new[]{"One","Two"})
            {
                var clip=Path.Combine(temp,name+".mkv");
                File.Copy(Path.Combine(dir,"test.mkv"),clip);
                var pick=Dialog(clip);
                Click((Button)w.FindName("AddVideosButton"));
                await pick;
                await Until(()=>list.Items.Count==(name=="One"?1:2));
            }
            Check(list.Items.Count==2,"import two videos");
            var first=list.Items[0];
            first.GetType().GetProperty("Volume")!.SetValue(first,85);
            Handle(w,dialog=>{
                var box=Find<ListBox>(dialog).First();
                box.SelectedIndex=box.Items.Count-1;
                foreach(var c in Find<CheckBox>(dialog))c.IsChecked=true;
                Click(ButtonBy(dialog,"Appliquer aux vidéos sélectionnées"));
            });
            await Row(0,"Plus","Appliquer des réglages");
            await Until(()=>Title(1).Volume==85);
            Check(Title(1).Volume==85,"batch");
            await Task.Delay(600);
            var confirm=Dialog(null);
            await Row(0,"Plus","Fusionner");
            await confirm;
            await Until(()=>!w.Working);
            Check(list.Items.Count==1 && BluRay.Probe(Title(0).Video).Duration>11,"join");
            var sub=Path.Combine(temp,"edited.sup");
            var srt=Path.Combine(temp,"sample.fr.srt");
            File.WriteAllText(srt,"1\n00:00:00,500 --> 00:00:02,000\nTest\n\n2\n00:00:02,010 --> 00:00:03,000\nSuite\n");
            Handle(w,dialog=>{
                var panel=(StackPanel)dialog.Content;
                var text=panel.Children.OfType<TextBox>().Single();
                text.Text="Corrigé";
                var canvas=panel.Children.OfType<Canvas>().Single();
                canvas.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left)
                    {RoutedEvent=UIElement.MouseLeftButtonDownEvent});
                Click(ButtonBy(dialog,"Espacer de cinq images"));
                var end=panel.Children.OfType<StackPanel>().First().Children.OfType<TextBox>().Last();
                Check(double.Parse(end.Text,System.Globalization.CultureInfo.CurrentCulture)<1.9,"five frame gap");
                var index=panel.Children.OfType<ComboBox>().Single();
                index.SelectedIndex=1;index.SelectedIndex=0;
                Check(text.Text=="Corrigé","SRT text");
                _=Dialog(sub);
                Click(ButtonBy(dialog,"Créer et ajouter une piste PGS"));
            });
            var read=Dialog(srt);
            await Row(0,"Sous-titres","Positionner");
            await read;
            Check(File.Exists(sub) && PgsSubtitles.Starts(File.ReadAllBytes(sub)).Count==2,"PGS");
        }
        else
        {
            await w.LoadSource(Path.Combine(dir,mode switch {"hdr"=>"hdr.mkv","mixed"=>"mixed.ts",_=>"test.mkv"}));
            if(mode=="navigation")
            {
                var clip=Path.Combine(temp,"two.mkv");
                File.Copy(Path.Combine(dir,"test.mkv"),clip);
                await w.LoadSource(clip);
                list.Items[0].GetType().GetProperty("ChapterAt")!.SetValue(list.Items[0],new double[]{0,2,4});
                var d=new MenuDesign {FreePages=["root"],ChapterActions="1:1=menu",
                    Elements=[
                        new MenuElement {Kind="button",Page="root",Text="Film",Target="title:1",X=150,Y=150},
                        new MenuElement {Kind="button",Page="root",Text="Liste",Target="title:2",X=150,Y=400,Sequence="1:2,2",PlayAudio=1,PlaySubtitle=0}]};
                var editor=w.CreateEditor(d);
                editor.Show();
                await Select(editor,"root");
                object? Get(string name)=>editor.GetType().GetField(name,Instance)!.GetValue(editor);
                var first=Get("focusId");
                await editor.TryRemote("Down");
                var selected=Get("focusId");
                Check(selected!=null && !Equals(first,selected),"episode selection");
                await editor.TryRemote("Enter");
                Check(Get("previewPlaying") is 1 && Get("previewChapter") is 2 && Get("audioSel") is 1 && Get("subSel") is 0,"title 1 chapter 2 and tracks");
                await editor.TryRemote("End");
                Check(Get("previewPlaying") is 2,"next episode");
                await editor.TryRemote("End");
                Check(Get("previewPlaying")==null && Equals(selected,Get("focusId")),"focus restored");
                await editor.TryRemote("Up,Enter");
                Check(Get("previewEndAction") is "menu","chapter end");
                await Until(()=>Get("previewPlaying")==null);
                Check(Equals(first,Get("focusId")),"chapter returns to menu");
                editor.Close();
                w.Close();
                return;
            }
            if(mode=="music")
            {
                var editor=w.CreateEditor(new MenuDesign());
                editor.Show();
                await Select(editor,"root");
                editor.ShowTabs(2,null);
                ((CheckBox)editor.FindName("PageMediaScopeBox")).IsChecked=false;
                var pick=Dialog(Path.Combine(dir,"long.flac"));
                Click((Button)editor.FindName("SelectMusicFile"));
                await pick;
                ((TextBox)editor.FindName("MenuLoopSeconds")).Text="0";
                Check(BluRay.LoopLength(editor.Result,BluRay.MaxLoopSeconds)==307,"whole music duration");
                w.UseDesign(editor.Result.Clone());
                editor.Close();
            }
            var output=Path.Combine(temp,mode);
            if(mode=="dvd")
            {
                var button=(Button)w.FindName("ModeButton");
                Click(button);
                Menu(button.ContextMenu,"DVD");
                list.Items[0].GetType().GetProperty("ChapterAt")!.SetValue(list.Items[0],new double[]{0,2,4});
                await Row(0,"Sous-titres","Tout garder");
                Check(Title(0).Subtitles?.Count==1,"external subtitle selected");
            }
            Handle(w,dialog=>{
                ((CheckBox)dialog.FindName("AllowConversionBox")).IsChecked=true;
                if(mode=="gpu")
                {
                    ((ComboBox)dialog.FindName("TreatBox")).SelectedIndex=1;
                    var quality=(ComboBox)dialog.FindName("QualityBox");
                    quality.SelectedIndex=quality.Items.Count-1;
                    ((TextBox)dialog.FindName("RateBox")).Text="2500";
                    ((CheckBox)dialog.FindName("GpuBox")).IsChecked=true;
                }
                if(mode=="hdmv") ((RadioButton)dialog.FindName("MenuHdmv")).IsChecked=true;
                Click(ButtonBy(dialog,"OK"));
            });
            Click(ButtonBy(w,"Paramètres avancés"));
            ((ToggleButton)w.FindName("ShutdownCheck")).IsChecked=false;
            ((ToggleButton)w.FindName("BurnCheck")).IsChecked=false;
            ((ToggleButton)w.FindName("IsoCheck")).IsChecked=false;
            ((TextBox)w.FindName("OutBox")).Text=output;
            await Task.Delay(1000);
            bool refused=false;
            Handle(w,dialog=>{
                var report=Find<TextBox>(dialog).First().Text;
                Console.WriteLine(report);
                if(mode=="mixed")
                {
                    refused=report.Contains("refus") && report.Contains("Image ");
                    dialog.Close();
                    return;
                }
                Click(ButtonBy(dialog,"Démarrer"));
            });
            var start=(Button)w.FindName("StartButton");
            Check(start.IsEnabled && start.Content.ToString()!.Contains("dossier"),"folder only");
            Click(start);
            if (mode=="mixed")
            {
                await Until(()=>refused);
                Check(!Directory.Exists(output),"TS change refused before export");
                w.Close();
                return;
            }
            for(int i=0;i<1200 && (w.Working || !Directory.Exists(output));i++) await Task.Delay(250);
            var log=((TextBox)w.FindName("Log")).Text;
            Console.WriteLine(log);
            if(mode=="dvd")
            {
                var pts=Tools.Run(Tools.Find("ffprobe.exe"),["-v","error","-select_streams","s:0","-show_entries","packet=pts_time","-of","csv=p=0",Path.Combine(output,"VIDEO_TS","VTS_01_1.VOB")])
                    .Split('\n',StringSplitOptions.RemoveEmptyEntries).Where(x=>char.IsDigit(x[0]))
                    .Select(x=>double.Parse(x.Split(',')[0],System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                Check(pts.Length==3 && Math.Abs(pts[1]-pts[0]-1)<.04 && Math.Abs(pts[2]-pts[0]-3)<.04,"DVD chapter subtitles");
            }
            if(mode=="music") Check(BluRay.Probe(Path.Combine(output,"BDMV/STREAM/00099.m2ts")).Duration>=307,"long soundtrack");
            if(mode=="hdr") Check(BluRay.Probe(Title(0).Video).MaxCll==4000 && BluRay.Probe(Path.Combine(output,"BDMV/STREAM/00001.m2ts")).Hdr=="SDR","MaxCLL to SDR");
            if(mode=="gpu") Check(log.Contains("GPU: "),"NVENC retry");
            Check(!w.Working && File.Exists(Path.Combine(output,mode=="dvd"?"VIDEO_TS/VIDEO_TS.IFO":"BDMV/index.bdmv")),mode);
        }
        w.Close();
    }
}
