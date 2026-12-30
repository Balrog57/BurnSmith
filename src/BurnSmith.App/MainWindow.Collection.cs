using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using BurnSmith.Core;

namespace BurnSmith.App;

public partial class MainWindow
{
    async void AddCollection()
    {
        var pick = new OpenFolderDialog { Title="Dossier contenant les films et épisodes S01E01" };
        if (pick.ShowDialog(this)!=true) return;
        try
        {
            var items=CollectionBatch.Scan(pick.FolderName).ToList();
            if (items.Count==0) { Warn("Aucune vidéo à la racine de ce dossier."); return; }
            var body=new DockPanel { Margin=new Thickness(18) };
            var dialog=DiscTool("Collection · BD25",body,620,480);
            var actions=new WrapPanel();
            var info=new TextBlock { TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,14),
                Text="Un disque par film ou saison. Les originaux restent en place. Les dossiers de travail sont créés à côté. Une nouvelle ISO validée remplacera la précédente produite par cette file." };
            DockPanel.SetDock(info,Dock.Top); body.Children.Add(info);
            DockPanel.SetDock(actions,Dock.Bottom); body.Children.Add(actions);
            var allow=new CheckBox { Content="Autoriser la conversion si nécessaire",IsChecked=false,VerticalAlignment=VerticalAlignment.Center };
            var french=new CheckBox { Content="VFF + VO anglaise uniquement",Margin=new Thickness(4) };
            actions.Children.Add(french);
            actions.Children.Add(allow);
            var list=new ListBox { SelectionMode=SelectionMode.Multiple };
            foreach (var item in items) list.Items.Add(new ListBoxItem { Content=item.Name+" · "+item.Videos.Length+" vidéo(s)",Tag=item,IsSelected=true });
            body.Children.Add(list);
            ToolButton(actions,"Ajouter à la file",()=>dialog.DialogResult=true);
            if (dialog.ShowDialog()!=true) return;
            var convert=allow.IsChecked==true;
            var vf=french.IsChecked==true;
            var chosen=list.SelectedItems.Cast<ListBoxItem>().Select(row=>(CollectionBatch.Item)row.Tag).ToList();
            foreach (var item in chosen)
            {
                if (queue.Any(q=>q.Disc.CollectionFolder==Path.Combine(pick.FolderName,item.Name))) continue;
                var project=await Task.Run(()=>CollectionBatch.Prepare(pick.FolderName,item,convert,vf));
                queue.Add((item.Name,project));
                ShowQueue();
            }
        }
        catch(Exception ex) { Warn(ex.Message); }
    }

    async void CollectionGallery()
    {
        var pick=new OpenFolderDialog { Title="Racine de la collection" };
        if (pick.ShowDialog(this)!=true) return;
        var body=new DockPanel { Margin=new Thickness(16) };
        var dialog=DiscTool("Collection · Sélectionnez un menu pour le simuler",body,1060,670);
        var cards=new WrapPanel();
        body.Children.Add(new ScrollViewer { Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(pick.FolderName))
            {
                var dir=Path.Combine(folder,"1.iso");
                if (!Directory.Exists(dir)) continue;
                foreach(var iso in Directory.EnumerateFiles(dir,"*.iso"))
                {
                    var panel=new StackPanel();
                    try
                    {
                        var data=await Task.Run(()=> { var menu=new DiscMenu(iso); return menu[menu.Pages["root"]]; });
                        var image=new BitmapImage();
                        image.BeginInit(); image.DecodePixelWidth=292; image.CacheOption=BitmapCacheOption.OnLoad;
                        image.StreamSource=new MemoryStream(data); image.EndInit();
                        panel.Children.Add(new Image { Source=image,Width=292,Height=165 });
                    }
                    catch(Exception) { panel.Children.Add(new TextBlock { Text="Aperçu BD-J indisponible" }); }
                    panel.Children.Add(new TextBlock { Text=Path.GetFileName(folder),Width=292,TextTrimming=TextTrimming.CharacterEllipsis });
                    ToolButton(cards,"",async ()=>
                    {
                        try { MenuWindow(await Task.Run(()=>new DiscMenu(iso))); }
                        catch(Exception ex) { Warn(ex.Message); }
                    }).Content=panel;
                }
            }
            if(cards.Children.Count==0) Warn("Aucune image ISO dans les sous-dossiers 1.iso.");
            else dialog.ShowDialog();
        }
        catch(Exception ex) { Warn(ex.Message); }
    }
}
