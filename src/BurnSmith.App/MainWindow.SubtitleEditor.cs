using BurnSmith.Core;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Globalization;
using System.IO;

namespace BurnSmith.App;

public partial class MainWindow
{
    void EditSrt(Entry entry)
    {
        var file=new OpenFileDialog { Filter="SubRip|*.srt",InitialDirectory=Path.GetDirectoryName(entry.Path) };
        if (file.ShowDialog(this)!=true) return;
        try
        {
            var cues=DvdSubtitles.ParseSrt(file.FileName).Select(c=>new DvdSubtitles.Positioned(c.Start,c.End,c.Text)).ToList();
            if (cues.Count==0) throw new InvalidDataException("Aucun sous-titre lisible.");
            var dialog=new Window {Owner=this,Title="Sous-titres · "+Path.GetFileName(file.FileName),SizeToContent=SizeToContent.WidthAndHeight,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
            var panel=new StackPanel {Margin=new Thickness(14),Width=640};
            dialog.Content=panel;
            var index=new ComboBox {ItemsSource=Enumerable.Range(1,cues.Count)};
            panel.Children.Add(index);
            var screen=new Canvas {Background=Brushes.Black,Width=640,Height=360,ClipToBounds=true};
            var label=new TextBlock {Foreground=Brushes.White,FontSize=17,TextAlignment=TextAlignment.Center,MaxWidth=600,TextWrapping=TextWrapping.Wrap,IsHitTestVisible=false};
            screen.Children.Add(label);
            panel.Children.Add(screen);
            panel.Children.Add(new TextBlock { Text="Cliquez pour placer le texte. Début et fin en secondes." });
            var row=new StackPanel {Orientation=Orientation.Horizontal};
            var start=new TextBox {Width=110};
            var end=new TextBox {Width=110};
            row.Children.Add(start); row.Children.Add(end);
            panel.Children.Add(row);
            var text=new TextBox {AcceptsReturn=true,Height=65,TextWrapping=TextWrapping.Wrap};
            panel.Children.Add(text);
            var fix=new Button {Content="Espacer de cinq images"};
            var save=new Button {Content="Créer et ajouter une piste PGS"};
            panel.Children.Add(fix); panel.Children.Add(save);
            int active=-1;
            void UpdateCue()
            {
                if (active<0) return;
                var c=cues[active];
                label.Text=text.Text;
                label.Measure(new Size(600,360));
                Canvas.SetLeft(label,Math.Clamp(c.X*640-label.DesiredSize.Width/2,2,Math.Max(2,638-label.DesiredSize.Width)));
                Canvas.SetTop(label,Math.Clamp(c.Y*360-label.DesiredSize.Height/2,2,Math.Max(2,358-label.DesiredSize.Height)));
            }
            bool Store()
            {
                if (active<0) return true;
                if (!double.TryParse(start.Text.Replace(',','.'),CultureInfo.InvariantCulture,out var a)
                    || !double.TryParse(end.Text.Replace(',','.'),CultureInfo.InvariantCulture,out var b)
                    || !double.IsFinite(a+b) || a<0 || b<=a || string.IsNullOrWhiteSpace(text.Text))
                { MessageBox.Show(dialog,"Vérifiez le texte et les temps."); return false; }
                cues[active]=cues[active] with {Text=text.Text,Start=a,End=b};
                return true;
            }
            void LoadCue()
            {
                var c=cues[active];
                start.Text=c.Start.ToString("0.###"); end.Text=c.End.ToString("0.###"); text.Text=c.Text;
                UpdateCue();
            }
            text.TextChanged+=(_,_)=>UpdateCue();
            screen.MouseLeftButtonDown+=(_,e)=>{
                var point=e.GetPosition(screen);
                cues[active]=cues[active] with {X=Math.Clamp(point.X/640,0,1),Y=Math.Clamp(point.Y/360,0,1)};
                UpdateCue();
            };
            index.SelectionChanged+=(_,_)=>{
                if (active==index.SelectedIndex) return;
                if (!Store()) { index.SelectedIndex=active; return; }
                active=index.SelectedIndex;
                LoadCue();
            };
            index.SelectedIndex=0;
            fix.Click+=(_,_)=>{
                if (!Store()) return;
                cues=DvdSubtitles.FixGaps(cues,entry.Info.Fps>0 ? entry.Info.Fps : 25);
                LoadCue();
            };
            save.Click+=async (_,_)=>{
                if (!Store()) return;
                var output=new SaveFileDialog {Filter="PGS|*.sup",FileName=Path.GetFileNameWithoutExtension(file.FileName)+"-position.sup"};
                if (output.ShowDialog(dialog)!=true) return;
                dialog.IsEnabled=false;
                try
                {
                    var bytes=await Task.Run(()=>DvdSubtitles.PositionedPgs(cues));
                    if (PgsSubtitles.Starts(bytes).Count!=cues.Count) throw new InvalidDataException("Piste incomplète.");
                    using(var stream=new FileStream(output.FileName,FileMode.CreateNew,FileAccess.Write)) stream.Write(bytes);
                    entry.Extra=[..entry.Extra,new ExternalSubtitle(output.FileName,ExternalSubtitle.ForAll(entry.Path,file.FileName)[0].Lang)];
                    if (entry.Subs.Count<BurnSmith.Core.Menu.MenuBuilder.MaxSubtitles) entry.Subs.Add(entry.Info.Subtitles.Count+entry.Extra.Count-1);
                    entry.Refresh(); Update(); dialog.DialogResult=true;
                }
                catch(Exception ex) { MessageBox.Show(dialog,ex.Message); }
                finally { dialog.IsEnabled=true; }
            };
            dialog.ShowDialog();
        }
        catch(Exception ex) { Warn(ex.Message); }
    }
}
