using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using BurnSmith.Core;
using Box=BurnSmith.Core.Menu.Box;

namespace BurnSmith.App;

public partial class MainWindow
{
    async void OpenImage(bool edit)
    {
        var open = new OpenFileDialog { Filter = "Image Blu-ray|*.iso" };
        if (open.ShowDialog(this) != true) return;
        try
        {
            if (edit) MenuWindow(await Task.Run(() => new DiscMenu(open.FileName)));
            else await QualityWindow(open.FileName);
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    Window DiscTool(string title, DockPanel body, double width, double height) => new()
    {
        Owner=this, WindowStartupLocation=WindowStartupLocation.CenterOwner, Title=title, Content=body,
        Width=Math.Min(width,SystemParameters.WorkArea.Width), Height=Math.Min(height,SystemParameters.WorkArea.Height),
        Background=Background, Foreground=Foreground
    };

    static Button ToolButton(Panel panel,string title,Action click)
    {
        var b = new Button { Content=title, Margin=new Thickness(3), Padding=new Thickness(10,6,10,6) };
        b.Click += (_,_) => click();
        panel.Children.Add(b);
        return b;
    }

    Task QualityWindow(string path)
    {
        var body = new DockPanel { Margin=new Thickness(18) };
        var dialog = DiscTool("Contrôle qualité · " + Path.GetFileName(path),body,760,500);
        var bar = new WrapPanel();
        DockPanel.SetDock(bar,Dock.Top);
        body.Children.Add(bar);
        var report = new TextBox { IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalContentAlignment=VerticalAlignment.Top,Text="Rapide vérifie la structure et la navigation. Approfondi analyse les flux. Intégral décode toute la vidéo." };
        body.Children.Add(report);
        foreach (var (name,level) in new[]{("Rapide",0),("Approfondi",1),("Intégral",2)})
            ToolButton(bar,name,async () =>
            {
                bar.IsEnabled=false;
                report.Text="Analyse en cours…\n";
                var progress = new Progress<string>(line => { report.AppendText(line+"\n"); report.ScrollToEnd(); });
                try
                {
                    bool ok = await Task.Run(() => DiscQuality.Run(path,level,((IProgress<string>)progress).Report));
                    report.AppendText(ok ? "Contrôle terminé sans erreur.\n" : "Anomalies détectées.\n");
                }
                catch (Exception ex) { report.AppendText(ex.Message); }
                finally { bar.IsEnabled=true; }
            });
        dialog.ShowDialog();
        return Task.CompletedTask;
    }

    void MenuWindow(DiscMenu menu) => CreateDiscWindow(menu).Dialog.ShowDialog();

    internal (Window Dialog, Action<string> Key, Func<bool> Ready) CreateDiscWindow(DiscMenu menu,bool silent=false)
    {
        var body = new DockPanel { Margin=new Thickness(16) };
        var dialog = DiscTool("Menu BD-J · Simulation et reprise",body,1080,780);
        var top = new WrapPanel();
        DockPanel.SetDock(top,Dock.Top);
        body.Children.Add(top);
        var title = new TextBox { Text=menu.Title, Width=180, ToolTip="Titre du disque" };
        top.Children.Add(title);
        var status = new TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(4,8,4,8) };
        DockPanel.SetDock(status,Dock.Bottom);
        body.Children.Add(status);
        var bar = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Center };
        DockPanel.SetDock(bar,Dock.Bottom);
        body.Children.Add(bar);
        var canvas = new Canvas { Width=menu.Width,Height=menu.Height,Background=Brushes.Black,ClipToBounds=true };
        var seek=new Slider { Minimum=0, Maximum=1, IsEnabled=false, Margin=new Thickness(10,4,10,6) };
        DockPanel.SetDock(seek,Dock.Bottom); body.Children.Add(seek);
        var screen=new Grid { Background=Brushes.Black };
        var film=new Image { Stretch=Stretch.Uniform };
        screen.Children.Add(film);
        canvas.Background=Brushes.Transparent;
        screen.Children.Add(new Viewbox { Child=canvas });
        body.Children.Add(screen);
        var remote = menu.Remote;
        string? bg=null,hl=null;
        CancellationTokenSource? playing=null;
        double position=0;
        bool paused=false;
        var hdrs=new Dictionary<int,string>();
        void Stop()
        {
            playing?.Cancel();
            playing=null;
        }
        dialog.Closed+=(_,_)=>Stop();
        async void PlayAt(double? at)
        {
            Stop();
            if(remote.PlayingTitle is not int number) return;
            using var session=new CancellationTokenSource();
            playing=session;
            var token=session.Token;
            var (chapter,audio,sub)=(remote.PlayingChapter,remote.AudioTrack,remote.EffectiveSubtitle);
            try
            {
                status.Text=$"Ouverture du titre {number}…";
                var m=await Task.Run(()=>menu.Resolve(number,chapter,audio,sub,at),token);
                token.ThrowIfCancellationRequested();
                if(!hdrs.TryGetValue(number,out var hdr))
                {
                    var transfer=await Task.Run(()=>Tools.Run(Tools.Find("ffprobe.exe"),["-v","error","-select_streams","v:0","-show_entries","stream=color_transfer","-of","csv=p=0",m.Input]),token);
                    token.ThrowIfCancellationRequested();
                    hdr=transfer.Contains("smpte2084") ? "HDR10" : transfer.Contains("arib-std-b67") ? "HLG" : "SDR";
                    hdrs[number]=hdr;
                }
                var start=Math.Clamp(at??m.Start,0,Math.Max(0,m.Duration-.1));
                position=start;
                seek.Maximum=m.Duration;
                seek.IsEnabled=true;
                string warning="";
                async Task Watch(int? pid)
                {
                    await DiscPreviewMedia.Play(new(m.Input,m.Timestamp,hdr,SubtitlePid:pid),
                        m.AudioPid is int sound ? new(m.Input,m.Timestamp,0,silent?"volume=0":"",Pid:sound) : null,
                        m.Duration-start,(frame,time,_)=>{
                            if(token.IsCancellationRequested) return;
                            film.Source=frame;
                            position=start+time;
                            if(!seek.IsMouseCaptureWithin) seek.Value=position;
                            if(remote.CurrentPageId==null)
                                status.Text=$"Titre {number} · {TimeSpan.FromSeconds(position):hh\\:mm\\:ss} / {TimeSpan.FromSeconds(m.Duration):hh\\:mm\\:ss} · Audio {audio} · ST {sub} {warning}";
                        },error=>warning="Audio indisponible · "+error,token);
                }
                try { await Watch(m.SubtitlePid); }
                catch(InvalidOperationException) when(m.SubtitlePid!=null && !token.IsCancellationRequested)
                {
                    warning="· Sous-titres indisponibles";
                    await Watch(null);
                }
                token.ThrowIfCancellationRequested();
                if(position<m.Duration-2) throw new InvalidDataException("Fin prématurée du flux vidéo.");
                Draw("End");
            }
            catch(OperationCanceledException) { }
            catch(Exception ex) { if(!token.IsCancellationRequested) status.Text=ex.Message; }
            finally { if(playing==session) playing=null; }
        }
        seek.AddHandler(System.Windows.Input.Mouse.PreviewMouseUpEvent,new System.Windows.Input.MouseButtonEventHandler((_,_)=>{
            if(seek.IsEnabled) { paused=false; PlayAt(seek.Value); }
        }),true);
        void Draw(string key)
        {
            bool jump=key=="Enter" && remote.CurrentPageId is string current &&
                menu.Layout.Single(p=>p.Id==current).Buttons.Any(b=>b.Id==remote.FocusedButtonId && b.Action.Kind is "play" or "chapter" or "playall");
            var was=(remote.PlayingTitle,remote.PlayingChapter,remote.AudioTrack,remote.EffectiveSubtitle);
            if(key!="Refresh") status.Text=remote.Press(key);
            if(remote.PlayingTitle==null)
            {
                Stop(); film.Source=null; seek.IsEnabled=false; paused=false;
            }
            else if(key is "Play" or "End" || was.PlayingTitle!=remote.PlayingTitle || was.PlayingChapter!=remote.PlayingChapter ||
                jump)
            {
                paused=false;
                PlayAt(key=="Play" && was.PlayingTitle!=null ? position : null);
            }
            else if(!paused && (was.AudioTrack!=remote.AudioTrack || was.EffectiveSubtitle!=remote.EffectiveSubtitle)) PlayAt(position);
            if (remote.PlayingTitle != null && remote.SubtitleTrack==0 && remote.EffectiveSubtitle>0)
                status.Text+=$" · Forcés automatiques {remote.EffectiveSubtitle}";
            canvas.Children.Clear();
            bg=hl=null;
            if (remote.CurrentPageId is not string page) return;
            void ImageAt(string file,double x,double y,double w,double h)
            {
                using var stream = new MemoryStream(menu[file]);
                var img = new Image { Width=w,Height=h,Stretch=Stretch.Fill,
                    Source=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad) };
                Canvas.SetLeft(img,x); Canvas.SetTop(img,y); canvas.Children.Add(img);
            }
            ImageAt(bg=menu.Pages[page],0,0,menu.Width,menu.Height);
            if (remote.FocusedButtonId is string id)
            {
                var r=menu.Layout.Single(p=>p.Id==page).Buttons.Single(b=>b.Id==id).Rect;
                ImageAt(hl=menu.Highlights[(page,id)],r.X,r.Y,r.W,r.H);
            }
            if (menu.Marker is {} marker)
            {
                foreach (var b in menu.Layout.Single(p=>p.Id==page).Buttons)
                {
                    if (b.Action.Kind=="audio" && b.Action.Mark==remote.AudioTrack ||
                        b.Action.Kind=="sub" && b.Action.Mark==remote.SubtitleTrack)
                        ImageAt(marker.Name,b.Rect.X+menu.MarkerOffsets.GetValueOrDefault(page,marker.Offset),
                            b.Rect.Y+(b.Rect.H-marker.H)/2,marker.W,marker.H);
                }
            }
        }
        foreach (var (name,key) in new[]{("←","Left"),("↑","Up"),("↓","Down"),("→","Right"),("OK","Enter"),("Retour","Back"),("Lecture","Play"),("Top Menu","Menu"),("Pop-up","Popup"),("Fin du titre","End")})
            ToolButton(bar,name,()=>Draw(key));
        ToolButton(bar,"Pause / reprise",()=>{
            if(remote.PlayingTitle==null) return;
            if(playing!=null) { Stop(); paused=true; status.Text="Pause"; }
            else { paused=false; PlayAt(position); }
        });
        void Change(string? file)
        {
            if (file == null) return;
            var open = new OpenFileDialog { Filter="Ressource "+file+"|*"+Path.GetExtension(file) };
            if (open.ShowDialog(dialog)!=true) return;
            try
            {
                menu.Replace(file,File.ReadAllBytes(open.FileName));
                ((Image)canvas.Children[file==bg ? 0 : 1]).Source=BitmapFrame.Create(new MemoryStream(menu[file]),BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                status.Text=file+" remplacé.";
            }
            catch(Exception ex) { status.Text=ex.Message; }
        }
        void EditFocused()
        {
            if(remote.CurrentPageId is not string page || remote.FocusedButtonId is not string id) return;
            var button=menu.Layout.Single(p=>p.Id==page).Buttons.Single(b=>b.Id==id);
            var form=new StackPanel { Margin=new Thickness(20) };
            var editor=new Window { Owner=dialog,Title="Modifier · "+page+" / "+id,Content=form,Width=510,
                SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Background=dialog.Background,Foreground=dialog.Foreground };
            void Note(string label)=>form.Children.Add(new TextBlock { Text=label,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,8,4,4) });
            TextBox Field(Panel panel,string value,int width)
            {
                var field=new TextBox { Text=value,Width=width,Margin=new Thickness(3),HorizontalAlignment=HorizontalAlignment.Left };
                panel.Children.Add(field); return field;
            }
            Note("Position X, Y puis largeur et hauteur en pixels");
            var coords=new WrapPanel(); form.Children.Add(coords);
            var values=new[]{button.Rect.X,button.Rect.Y,button.Rect.W,button.Rect.H}.Select(n=>Field(coords,n.ToString(),100)).ToArray();
            Note("Libellé de remplacement · laisser vide pour garder le visuel");
            var caption=Field(form,"",440);
            Note("Couleur du nouveau texte et du soulignement");
            var ink=Field(form,"#FFCA48",150);
            Note("Action à la validation");
            var actions=menu.Layout.SelectMany(p=>p.Buttons).Select(b=>b.Action).Distinct().Select(a=>new { Action=a,
                Name=a.Kind switch {
                    "play"=>"Lire le titre "+a.Playlist, "chapter"=>$"Titre {a.Playlist} · Chapitre {a.Mark+1}",
                    "page"=>"Page "+a.Page,"audio"=>"Audio "+a.Mark,"sub"=>a.Mark==0?"Désactiver les sous-titres":"Sous-titres "+a.Mark,
                    "playall"=>"Tout lire","resume"=>"Reprendre","menu"=>"Accueil",_=>a.Kind } }).ToList();
            var choice=new ComboBox { ItemsSource=actions,DisplayMemberPath="Name",SelectedIndex=actions.FindIndex(x=>x.Action==button.Action),Margin=new Thickness(3) };
            form.Children.Add(choice);
            Note("Navigation avec les flèches · gauche, droite, haut, bas");
            var directions=new WrapPanel();
            form.Children.Add(directions);
            string[] targets=["—", ..menu.Layout.Single(p=>p.Id==page).Buttons.Select(b=>b.Id)];
            var links=new[]{button.Left,button.Right,button.Up,button.Down}.Select(link=>{
                var box=new ComboBox { Width=104,Margin=new Thickness(3),ItemsSource=targets,SelectedItem=link??"—" };
                directions.Children.Add(box);
                return box;
            }).ToArray();
            Note("Le fond sous le bouton est aplati. Après un déplacement ou un changement de texte, vérifiez la reconstruction et annulez si nécessaire.");
            ToolButton(form,"Appliquer à l’aperçu",()=>{
                try
                {
                    var n=values.Select(x=>int.Parse(x.Text)).ToArray();
                    menu.Edit(page,id,new Box(n[0],n[1],n[2],n[3]),actions[choice.SelectedIndex].Action,caption.Text,ink.Text,links.Select(x=>x.SelectedIndex<=0 ? null : (string)x.SelectedItem).ToArray());
                    editor.DialogResult=true;
                    Draw("Refresh");
                }
                catch(Exception ex) { MessageBox.Show(editor,ex.Message); }
            });
            editor.ShowDialog();
        }
        canvas.MouseLeftButtonDown+=(_,e)=>{
            if(remote.CurrentPageId is not string page) return;
            var point=e.GetPosition(canvas);
            var b=menu.Layout.Single(p=>p.Id==page).Buttons.FirstOrDefault(b=>new Rect(b.Rect.X,b.Rect.Y,b.Rect.W,b.Rect.H).Contains(point));
            if(b==null) return;
            remote.FocusButton(b.Id); Draw("Refresh");
            if(e.ClickCount==2) EditFocused();
        };
        ToolButton(top,"Modifier le bouton…",EditFocused).ToolTip="Sélectionnez un bouton avec les flèches ou double-cliquez sur le bouton dans le menu.";
        ToolButton(top,"Annuler",()=>{ if(menu.Undo()) Draw("Refresh"); });
        ToolButton(top,"Page…",()=>Change(bg));
        ToolButton(top,"Surbrillance…",()=>Change(hl));
        ToolButton(top,"Souligner",()=>
        {
            if (remote.CurrentPageId is not string page || remote.FocusedButtonId is not string id || hl==null) return;
            try
            {
                menu.Underline(page,id,"#FFCF58");
                ((Image)canvas.Children[1]).Source=BitmapFrame.Create(new MemoryStream(menu[hl]),BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                status.Text="Surbrillance remplacée par un soulignement doré.";
            }
            catch(Exception ex) { status.Text=ex.Message; }
        });
        ToolButton(top,"Exporter…",()=>
        {
            var pick = new OpenFolderDialog();
            if (pick.ShowDialog(dialog)!=true) return;
            try
            {
                var folder=Directory.CreateDirectory(Path.Combine(pick.FolderName,"Menu-"+Guid.NewGuid().ToString("N")));
                foreach(var name in menu.Pages.Values.Concat(menu.Highlights.Values).Distinct())
                    if(Path.GetFileName(name)==name && !name.Contains(':')) File.WriteAllBytes(Path.Combine(folder.FullName,name),menu[name]);
                status.Text=folder.FullName;
            }
            catch(Exception ex) { status.Text=ex.Message; }
        });
        ToolButton(top,"Créer une nouvelle ISO…",async ()=>
        {
            var save=new SaveFileDialog { Filter="Image Blu-ray|*.iso" };
            if(save.ShowDialog(dialog)!=true) return;
            var name=title.Text;
            if(playing!=null) { Stop(); paused=true; }
            body.IsEnabled=false;
            status.Text="Copie des flux et signature du menu…";
            var output = save.FileName;
            try
            {
                await Task.Run(()=>menu.Save(output,name,line=>Dispatcher.Invoke(()=>status.Text=line)));
                status.Text="ISO vérifiée · "+output;
            }
            catch(Exception ex) { status.Text=ex.Message; }
            finally { body.IsEnabled=true; }
        });
        dialog.PreviewKeyDown+=(_,e)=>{
            if(title.IsKeyboardFocusWithin || !body.IsEnabled) return;
            var key=e.Key.ToString();
            if(key=="Return") key="Enter";
            if(key=="Escape") key="Back";
            if(key is "Left" or "Right" or "Up" or "Down" or "Enter" or "Back")
            {
                e.Handled=true;
                Draw(key);
            }
        };
        Draw("Menu");
        return (dialog,Draw,()=>film.Source!=null || remote.PlayingTitle==null);
    }
}
