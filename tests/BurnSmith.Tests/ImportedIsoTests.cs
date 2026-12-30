using BurnSmith.Core;
using System.IO;
using Xunit;

namespace BurnSmith.Tests;

public class ImportedIsoTests
{
    [AuthoringMediaFact("BS_READ_ONLY_LIBRARY")]
    public void ReadTitlesAndEditInMemory()
    {
        var root=Environment.GetEnvironmentVariable("BS_READ_ONLY_LIBRARY")!;
        var report=Path.Combine(Path.GetTempPath(),"bs-iso-results.txt");
        File.WriteAllText(report,"");
        var errors=new List<string>();
        foreach(var folder in Directory.GetDirectories(root).Where(f=>Directory.Exists(Path.Combine(f,"1.iso"))))
        foreach(var iso in Directory.GetFiles(Path.Combine(folder,"1.iso"),"*.iso"))
        try
        {
            var menu=new DiscMenu(iso);
            var b=menu.Layout.Single(p=>p.Id=="root").Buttons[0];
            menu.Edit("root",b.Id,b.Rect with { X=b.Rect.X+2 },b.Action,"Test");
            menu.Remote.Press("Enter");
            if(Path.GetFileName(iso).StartsWith("Spy Kids"))
            {
                var copy=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".iso");
                try
                {
                    menu.Save(copy,menu.Title,line=>File.AppendAllText(report,line+"\n"));
                    var read=new DiscMenu(copy);
                    Assert.Equal(b.Rect.X+2,read.Layout[0].Buttons[0].Rect.X);
                    Assert.Equal(menu[menu.Pages["root"]],read[read.Pages["root"]]);
                    File.AppendAllText(report,"Rebuild OK\n");
                }
                finally { File.Delete(copy); }
            }
            var title=Path.GetFileName(iso).StartsWith("Wu Assassins") ? 7 : menu.Remote.PlayingTitle??1;
            var m=menu.Resolve(title,1,1,0,480);
            File.AppendAllText(report,$"{Path.GetFileName(iso)} {m.Duration} {m.Input.Length} {m.Input[..Math.Min(120,m.Input.Length)]}\n");
            var probe=Tools.Run(Tools.Find("ffprobe.exe"),["-v","quiet","-select_streams","v:0","-read_intervals","%+#12","-show_entries","packet=pts_time","-of","csv=p=0",m.Input]);
            var pts=double.Parse(probe.Split('\n').First(s=>char.IsDigit(s.FirstOrDefault())).Split(',')[0],System.Globalization.CultureInfo.InvariantCulture);
            File.AppendAllText(report,$"PTS {pts} -> {m.Timestamp}\n");
            Assert.InRange(m.Timestamp-pts,-0.5,20);
            var result=Tools.Run(Tools.Find("ffmpeg.exe"),["-v","error","-copyts","-i",m.Input,"-ss",m.Timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture),"-map","0:v:0","-map",$"0:i:{m.AudioPid}","-t","0.3","-vf","scale=160:90","-f","streamhash","-"]);
            Assert.Contains(",v,",result); Assert.DoesNotContain("e3b0c44298fc1c149afbf4c8996fb924",result);
            Assert.Contains(",a,",result);
            File.AppendAllText(report,result+"\n");
        }
        catch(Exception ex){errors.Add(iso+" "+ex.Message);File.AppendAllText(report,ex.Message+"\n");}
        Assert.True(errors.Count==0,string.Join("\n",errors));
    }
}
