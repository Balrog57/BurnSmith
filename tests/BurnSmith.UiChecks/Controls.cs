using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using BurnSmith.App;
using BurnSmith.Core.Menu;

static partial class Checks
{
    delegate bool Visit(nint hwnd,nint param);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("user32")] static extern bool EnumThreadWindows(uint id,Visit visit,nint param);
    [DllImport("user32")] static extern bool EnumChildWindows(nint hwnd,Visit visit,nint param);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(nint hwnd,StringBuilder text,int max);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(nint hwnd,StringBuilder text,int max);
    [DllImport("user32")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint SendMessage(nint hwnd,int message,nint param,string value);
    [DllImport("user32")] static extern bool PostMessage(nint hwnd,int message,nint param,nint value);
    [DllImport("user32")] static extern nint GetDlgItem(nint hwnd,int item);
    static string Name(nint h,bool title=false)
    {
        var b=new StringBuilder(512);
        if(title) GetWindowText(h,b,512); else GetClassName(h,b,512);
        return b.ToString();
    }
    // Only dialogs belonging to this test's WPF thread. Never send input to the foreground desktop.
    static Task Dialog(string? file)
    {
        var id=GetCurrentThreadId();
        return Task.Run(async () => {
            for(int i=0;i<120;i++)
            {
                await Task.Delay(100);
                nint dialog=0,edit=0;
                EnumThreadWindows(id,(h,_)=>{ if(IsWindowVisible(h)&&Name(h)=="#32770") dialog=h;return dialog==0;},0);
                if(dialog==0) continue;
                await Task.Delay(400);
                var info=new List<string>();
                EnumChildWindows(dialog,(h,_)=>{
                    if(IsWindowVisible(h))
                    {
                        if(Name(h)=="Edit") edit=h;
                        if(Name(h)=="Static") info.Add(Name(h,true));
                    }
                    return true;
                },0);
                Console.WriteLine($"Dialog {Name(dialog,true)} {string.Join(" ",info)}");
                if(file!=null)
                {
                    if(edit==0) throw new Exception("Edit control missing");
                    SendMessage(edit,12,0,Path.GetFullPath(file));
                    await Task.Delay(180);
                }
                if(file==null && GetDlgItem(dialog,1)==0) PostMessage(dialog,273,2,0);
                else PostMessage(dialog,273,1,0);
                if(file!=null && Directory.Exists(file))
                {
                    await Task.Delay(750);
                    if(IsWindowVisible(dialog)) PostMessage(dialog,273,1,0);
                }
                return;
            }
            throw new TimeoutException("Missing dialog");
        });
    }
    static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent,b));
    static void Menu(ContextMenu menu,string label)
    {
        var item=menu.Items.OfType<MenuItem>().Single(x=>x.Header.ToString()!.StartsWith(label,StringComparison.Ordinal));
        Check(item.IsEnabled,label);
        menu.IsOpen=false;
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent,item));
    }
    static void Answer(Window owner,params string[] answers)
    {
        int n=0;
        var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(150)};
        timer.Tick+=(_,_)=>{
            if(owner.OwnedWindows.OfType<Window>().FirstOrDefault(w=>w.IsVisible)?.Content is not StackPanel panel) return;
            if(panel.Children.OfType<TextBox>().FirstOrDefault() is not {} box)return;
            box.Text=answers[n++];
            if(n==answers.Length) timer.Stop();
            Click(panel.Children.OfType<StackPanel>().Last().Children.OfType<Button>().First());
        };
        timer.Start();
    }
    static async Task Until(Func<bool> ready)
    {
        for(int i=0;i<300;i++){if(ready())return;await Task.Delay(100);}
        throw new TimeoutException();
    }
    static async Task Controls(string temp,string dir)
    {
        var picture=Path.Combine(dir,"hd/BDMV/META/DL/thumbnail_640x360.jpg");
        var psd=PsdSample.Create(temp,3);
        var content=new MenuContent(1,picture,[picture,picture,picture],[new("A",1,picture),new("B",2,picture)],["VF"],["FR"])
            {PopupTitles=[(1,3,["VF"],[("FR",1)])]};
        var w=new MenuEditorWindow(new MenuDesign(),picture,content) {CanPreviewPopup=true};
        w.Show();
        await Select(w,"root");
        void Add(string label)
        {
            var button=(Button)w.FindName("AddMenuButton");
            Click(button);
            Menu(button.ContextMenu,label);
        }
        async Task Import(string label,string file)
        {
            var pick=Dialog(file);
            Add(label);
            await pick;
            await Until(()=>w.IsEnabled);
            await Task.Delay(350);
        }
        await Import("Importer les calques",psd);
        var layer=w.Result.Elements.Single();
        Check(layer.Group=="G" && layer.X==200 && layer.Y==100,"PSD placement");
        var box=layer.Box();
        await Import("Remplacer",picture);
        Check(layer.Box()==box && layer.Image!.EndsWith(".jpg"),"frame retained");
        Add("Transformer");
        Check(layer.IsButton,"button");
        Answer(w,"Essai","#ABC123");
        Add("Groupe et couleur");
        Check(layer.GroupInk=="#ABC123","group focus");
        Answer(w,"1:2,2;1;0");
        Add("Lecture du bouton");
        Check(layer.Sequence=="1:2,2" && layer.PlayAudio==1 && layer.PlaySubtitle==0,"playlist and tracks");
        Answer(w,"1:2=menu,2:1=repeat");
        Add("Actions de fin");
        Check(w.Result.ChapterActions=="1:2=menu,2:1=repeat","chapter actions");
        await Import("Importer le rendu",psd);
        Check(w.Result.Elements.Count==2 && w.Result.Elements.Last().W==1920,"merged PSD");
        w.ShowTabs(1,null);
        var popup=(CheckBox)w.FindName("PopupBox");
        popup.IsChecked=true;
        var custom=(TextBox)w.FindName("CustomPopupButtons");
        custom.Text="Film=resume;VF=audio:1;Sans ST=sub:0;Accueil=menu";
        custom.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Check(w.Result.Popup && w.Result.PopupLayout.Buttons==custom.Text,"custom popup");
        var length=(TextBox)w.FindName("MenuLoopSeconds");
        length.Text="307";
        length.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
        Check(w.Result.LoopSeconds==307,"307 seconds");
        await Until(()=>((ListBox)w.FindName("PageStrip")).Items.Cast<MenuEditorWindow.Slide>().Any(x=>x.Id=="pop1"));
        await Select(w,"pop1");
        await w.TryRemote("Right,Left");
        Console.WriteLine("OK popup preview");
        w.Close();
        foreach(bool animated in new[]{false,true})
        {
            w=new MenuEditorWindow(new MenuDesign(),picture,content);
            w.Show();
            await Select(w,"root");
            var pick=Dialog(Path.Combine(dir,"hd","BDMV","STREAM"));
            Add(animated?"Importer un menu HDMV animé":"Importer un menu HDMV…");
            await pick;
            var ok=Dialog(null);
            await ok;
            await Until(()=>w.IsEnabled);
            Check(w.Result.Elements.Any(e=>e.IsButton) && (!animated || w.Result.PageMedias.Any(p=>File.Exists(p.LoopFile))),"HDMV "+animated);
            w.Close();
        }
    }
}
