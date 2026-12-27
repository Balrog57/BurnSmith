using System.IO;
using BurnSmith.Core;
using BurnSmith.Core.Disc;
using BurnSmith.Core.Menu;
using BurnSmith.Core.DvdVideo;

namespace BurnSmith.Tests;
public sealed class AuthoringMediaFactAttribute : FactAttribute
{
    public AuthoringMediaFactAttribute(string key)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
            Skip = "Run tests/Authoring.ps1 to prepare media fixtures.";
    }
}

public class AuthoringTests
{
    [Fact]
    public void DvdChapterReplay()
    {
        var p = new Spu.Picture(1, 5, new byte[4],2,2);
        var parts = DiscTiming.RepeatAtChapters([p], [0,1,2,4,4.5,5]);
        Assert.Equal(new double[] {1,2,4}, parts.Select(x=>x.Start));
        Assert.Equal(new double?[] {2,4,5}, parts.Select(x=>x.End));
        Assert.All(parts,x=>Assert.Same(p.Pixels,x.Pixels));
    }

    [Fact]
    public void MenuLoopRecallsSelection()
    {
        var program = HdmvMenu.PageLoop();
        Assert.Equal(3,program.Count);
        Assert.Equal(Nav.PlayPlaylistIn(HdmvMenu.Page),program[0]);
        Assert.Equal(Nav.CopyPlayer(HdmvMenu.Selected,10),program[1]);
        Assert.Equal(Nav.GoTo(0),program[2]);
    }

    [Fact]
    public void GpuBudget()
    {
        Assert.Equal(8000,DiscTiming.RetryRate(8000,8000,1,1010000));
        Assert.Equal(6600,DiscTiming.RetryRate(8000,8000,1,1200000));
    }

    [AuthoringMediaFact("BS_HD_TEST")]
    public void ImportMenu()
    {
        var source = Environment.GetEnvironmentVariable("BS_HD_TEST")!;
        var dir=Directory.CreateTempSubdirectory("bs-ig-");
        try
        {
            var root=Directory.GetParent(source)!.Parent!.Parent!.FullName;
            foreach(var kind in new[]{"popbdj","pophdmv"})
            {
                var path=Path.Combine(root,kind);
                var titles=BluRay.ListDiscTitles(path);
                Assert.Single(titles,t=>t.Intro);
                if (kind=="pophdmv")
                {
                    var film=Assert.Single(titles,t=>!t.Intro);
                    var info=BluRay.Probe(BluRay.ExtractDiscTitle(film));
                    Assert.Single(info.Audio);
                    Assert.Single(info.Subtitles);
                }
            }
            var elements=HdmvImport.Import(source,dir.FullName);
            var menu=new MenuDesign { Elements=elements,FreePages=elements.Select(e=>e.Page).Distinct().ToList() };
            menu.CustomPages=menu.FreePages.Where(p=>p!="root").Select(p=>new MenuDesign.CustomMenuPage(p,p)).ToList();
            var pages=MenuBuilder.Reachable(MenuBuilder.Build(menu,new MenuContent(1,null,[null,null,null],Audio:["fr"],Subtitles:["fr"])));
            Assert.Equal(3,pages.Count);
            var export=Path.Combine(dir.FullName,"render");
            MenuFiles.WriteBdj(menu,pages,export);
            Assert.True(File.Exists(Path.Combine(export,"bg_root.jpg")));
            Assert.Contains("chapter 1 1",File.ReadAllText(Path.Combine(export,"menu.txt")));
            Assert.Equal(3,elements.Count(e=>e.Kind=="image"));
            Assert.Contains(elements,e=>e.Target=="title:1" && e.Page=="root");
            Assert.Contains(elements,e=>e.Target=="chapter:1:2");
            Assert.All(elements.Where(e=>e.IsButton),e=>Assert.True(e.W>0 && e.H>0 && File.Exists(e.Focus)));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void LayerAndPopup()
    {
        var layer=new MenuElement { Kind="image", X=200,Y=160,Group="icons",GroupInk="#FF0000", Image="a.png" };
        var before=layer.Box();
        layer.ConvertToButton();
        layer.Image="b.png";
        Assert.Equal(before,layer.Box());
        Assert.NotNull(layer.NavigationId);
        Assert.True(layer.IsButton);
        Assert.Equal("icons",layer.Copy().Group);
        var other=layer.Copy();
        var locked=layer.Copy();
        locked.Locked=true;
        layer.SetGroup([layer,other,locked],"icons","#00FF00");
        Assert.Equal("#00FF00",other.GroupInk);
        Assert.Equal("#FF0000",locked.GroupInk);
        var a=MenuRenderer.Sta(()=>MenuRenderer.PopupButtonPixels("Play",220,60,220,false,"Arial","#FFFFFF","#FF0000"));
        var b=MenuRenderer.Sta(()=>MenuRenderer.PopupButtonPixels("Play",220,60,220,false,"Arial","#FFFFFF","#0000FF"));
        Assert.NotEqual(a,b);
    }

    [Fact]
    public void SubtitleCoordinatesAndSpacing()
    {
        var cues=DvdSubtitles.FixGaps([new(1,2,"A",.2,.25),new(2.04,3,"B",.8,.75)],25);
        Assert.Equal(1.84,cues[0].End,5);
        var bytes=DvdSubtitles.PositionedPgs(cues,1280,720);
        var pictures=PgsSubtitles.Cues(bytes,out var skipped);
        Assert.Equal(0,skipped);
        Assert.Equal(2,pictures.Count);
        Assert.InRange(pictures[0].X,220,265);
        Assert.InRange(pictures[1].Y,510,550);
    }

    [Fact]
    public void PlaybackInstructions()
    {
        var design=new MenuDesign { ChapterActions="1:2=menu,2:1=repeat" };
        var e=new MenuElement {Kind="button",Sequence="1:2,2,1:1",PlayAudio=1,PlaySubtitle=0};
        design.Elements.Add(e);
        List<List<double>> marks=[[0,3,7],[0,2]];
        PlaybackRoute.Validate(design,true,marks,[1,1],[0,0]);
        Assert.Throws<InvalidDataException>(()=>PlaybackRoute.Validate(design,false,marks,[1,1],[0,0]));
        Assert.Equal(new[]{"1 1 7000","2 -1 -1","1 0 3000"},PlaybackRoute.Steps(e.Sequence).Select(s=>PlaybackRoute.Describe(s,marks)));
        var button=new MenuButton("run",new Box(50,60,200,80),new MenuAction("chapter",Playlist:1,Mark:1))
            {Sequence=e.Sequence,PlayAudio=2,PlaySubtitle=1};
        var sim=new DiscSimulator([new MenuPage("root",[],[button])],mainCount:2);
        sim.Press("Enter");
        Assert.Equal((1,2,2,1),(sim.PlayingTitle!.Value,sim.PlayingChapter,sim.AudioTrack,sim.SubtitleTrack));
        sim.Press("End");
        Assert.Equal(2,sim.PlayingTitle);
        sim.Press("End");
        Assert.Equal(1,sim.PlayingTitle);
        sim.Press("End");
        Assert.Equal("run",sim.FocusedButtonId);
        e.Sequence="3:1";
        Assert.Throws<InvalidDataException>(()=>PlaybackRoute.Validate(design,true,marks,[1,1],[0,0]));
    }

    [Fact]
    public void ToneAndMotion()
    {
        Assert.Contains("peak=40",BluRay.ToSdr("HDR10",maxCll:4000));
        Assert.DoesNotContain("peak=",BluRay.ToSdr("HLG",maxCll:4000));
        Assert.Equal(16,Enumerable.Range(1,16).Select(n=>MediaMaker.Motion(n.ToString(),4)).Distinct().Count());
        Assert.Equal(700,BluRay.LoopLength(new MenuDesign {LoopSeconds=700},46800));
    }

    [Fact]
    public void BatchEditIsAtomic()
    {
        var edit=new DiscTitle("source",Start:1,End:6,Volume:45,Clips:[new(1,2),new(4,6)],Effects:new(Brightness:10));
        var target=new DiscTitle("second",Audio:[1]);
        var copy=edit.ApplyTo([(target,8),(new("third"),12)],true,true,true);
        Assert.All(copy,t=>{ Assert.Equal(45,t.Volume); Assert.Equal(10,t.Effects!.Brightness); Assert.Equal(2,t.Clips!.Count); });
        Assert.Equal(1,copy[0].Audio![0]);
        Assert.Throws<InvalidDataException>(()=>edit.ApplyTo([(target,8),(new("short"),5)],true,true,true));
        Assert.Equal(100,target.Volume);
    }

    [Fact]
    public void CustomPopupAndIntroduction()
    {
        var popup=new PopupStyle { Buttons="Film=resume;Scène=chapter:2;VF=audio:1;Sans ST=sub:0;Accueil=menu" };
        var actions=popup.Actions(3,2,1,1);
        Assert.Equal(5,actions.Count);
        Assert.Equal(new MenuAction("chapter",Playlist:3,Mark:1),actions[1].Action);
        Assert.Throws<InvalidDataException>(()=>popup.Actions(3,1,1,1));
        Assert.True(BluRay.PlaysIntro(MovieObjectFile.Write([[Nav.Set(1,1),Nav.PlayPlaylist(98),Nav.JumpTitle(0)]])));
        Assert.False(BluRay.PlaysIntro(MovieObjectFile.Write([[Nav.JumpTitle(0)],[Nav.PlayPlaylist(98)]])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    public void LayeredPsd(int compression)
    {
        var dir=Directory.CreateTempSubdirectory("bs-psd-");
        try
        {
            var file=PsdSample.Create(dir.FullName,compression);
            var flat=Assert.Single(PsdReader.Import(file,dir.FullName,"root",true));
            Assert.Equal(new Box(0,0,1920,1080),flat.Box());
            var item=Assert.Single(PsdReader.Import(file,dir.FullName,"root"));
            Assert.Equal(new Box(200,100,40,40),item.Box());
            Assert.Equal("G",item.Group);
            Assert.Equal("A",item.LayerName);
            Assert.True(File.Exists(item.Image));
        }
        finally {dir.Delete(true);}
    }

    [AuthoringMediaFact("BS_MEDIA_TESTS")]
    public void MediaIntegration()
    {
        var dir = Directory.CreateTempSubdirectory("bs-time-");
        try
        {
            string FileAt(string name) => Path.Combine(dir.FullName,name);
            var a=FileAt("a.ts"); var b=FileAt("b.ts"); var c=FileAt("c.ts");
            foreach(var file in new[]{a,b})
            {
                var size = file == a ? "320x240" : "640x360";
                List<string> args = ["-v","error","-f","lavfi","-i",$"testsrc2=s={size}:r=25:d=1.28","-f","lavfi","-i","sine=sample_rate=48000:d=1.28","-c:a","ac3","-c:v","libx264","-g","100"];
                DiscTiming.ForceChapters(args,[0,.64]);
                Tools.Run(Tools.Find("ffmpeg.exe"),[..args,file]);
            }
            var thumbnail=FileAt("chapter.jpg");
            Tools.FrameJpeg(a,1.1,thumbnail,160,120);
            Assert.True(new FileInfo(thumbnail).Length>100);
            var slower=FileAt("slow.ts");
            Tools.Run(Tools.Find("ffmpeg.exe"),["-v","error","-f","lavfi","-i","testsrc2=s=320x240:r=24:d=0.5","-c:v","libx264",slower]);
            var variable=FileAt("variable.ts");
            File.WriteAllBytes(variable,[..File.ReadAllBytes(a),..File.ReadAllBytes(slower)]);
            Assert.NotNull(DiscTiming.FormatChange(variable));
            Assert.Null(DiscTiming.FormatChange(a));
            Assert.True(DiscTiming.VideoBytes(a)>0);
            File.WriteAllBytes(c,[..File.ReadAllBytes(a),..File.ReadAllBytes(b)]);
            Assert.Contains("640",DiscTiming.FormatChange(c));
            var joined=MediaMaker.Join([a,a],FileAt("joined.mkv"));
            Assert.InRange(BluRay.Probe(joined).Duration,2.54,2.59);
            var samples=Tools.Run(Tools.Find("ffprobe.exe"),["-v","error","-select_streams","a:0","-show_entries","packet=pts_time","-of","csv=p=0",joined])
                .Split('\n',StringSplitOptions.RemoveEmptyEntries).Select(s=>double.Parse(s,System.Globalization.CultureInfo.InvariantCulture)).ToList();
            Assert.Equal(80,samples.Count);
            for(int i=1;i<samples.Count;i++) Assert.Equal(.032,samples[i]-samples[i-1],4);
            var frames=Tools.Run(Tools.Find("ffprobe.exe"),["-v","error","-select_streams","v:0","-show_entries","frame=key_frame","-of","csv=p=0",joined])
                .Split('\n').Where(x=>x.StartsWith('1')||x.StartsWith('0')).ToList();
            Assert.Equal(64,frames.Count);
            foreach(var i in new[]{0,16,32,48}) Assert.StartsWith("1",frames[i]);
            Assert.Throws<InvalidDataException>(()=>MediaMaker.Join([a,b],joined));
        }
        finally { dir.Delete(true); }
    }
}
