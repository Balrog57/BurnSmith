using BurnSmith.Core;
using BurnSmith.Core.Menu;
using System.IO;
using System.Security.Cryptography;

namespace BurnSmith.Tests;

public class ProductionTests
{
    [Theory]
    [InlineData("--label")]
    [InlineData("  ")]
    [InlineData(@"D:\Films\film.mkv")]
    [InlineData("film.iso")]
    public void MetadataRejectsOptionsAndFiles(string name) =>
        Assert.Throws<InvalidDataException>(() => DiscQuality.Title(name));

    [Fact]
    public void WuAssassins()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path,PgsSubtitles.Blank(1920,1080));
            Assert.Equal(0,DiscQuality.Visible(path,true,10));
            File.WriteAllText(path,"1\n00:00:01,000 --> 00:00:02,000\nTexte\n\n2\n00:00:11,000 --> 00:00:12,000\nTard\n");
            Assert.Equal(1,DiscQuality.Visible(path,false,10));
            var map = BluRay.ForcedTracks(["fra","eng"],[("fra",false),("fra",true),("eng",true)]);
            Assert.Equal(1,map.Listed);
            Assert.Contains((2,3),map.Forced);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData("Horizon cuivre")]
    [InlineData("Minuit électrique")]
    [InlineData("Première")]
    [InlineData("Festival")]
    public void ElectricState(string name)
    {
        MenuRenderer.Sta(() =>
        {
            var d = BuiltInTemplates.All().Single(x => x.Name == name).French();
            var pages = MenuBuilder.Build(d,new MenuContent(1,null,[null,null,null],Audio:["VFF","VO"],Subtitles:["Français"]));
            Assert.True(pages.Count >= 3);
            foreach (var page in pages)
            foreach (var b in page.Buttons)
            {
                var png = MenuRenderer.Focus(d,page,b);
                var (pixels,w,h) = MenuRenderer.Pixels(png);
                Assert.Contains(pixels,p => p>>24 != 0);
                Assert.True(pixels.Count(p => p>>24 != 0) < w*h/2);
            }
            return true;
        });
    }

    [AuthoringMediaFact("BS_PRODUCTION_ISO")]
    public void RebuildAndAudit()
    {
        var input=Environment.GetEnvironmentVariable("BS_PRODUCTION_ISO")!;
        var output=input+Guid.NewGuid().ToString("N")+".iso";
        try
        {
            var menu=new DiscMenu(input);
            var file=menu.Pages["root"];
            menu.Replace(file,menu[file]);
            var id=menu.Remote.FocusedButtonId!;
            var orig=menu.Layout[0].Buttons[0];
            var moved=orig.Rect with { Y=orig.Rect.Y-16, W=orig.Rect.W-4 };
            var action=menu.Layout[0].Buttons.Last().Action;
            menu.Edit("root",id,moved,action,"Essai",links:[null,null,null,null]);
            Assert.Equal(action,menu.Layout[0].Buttons[0].Action);
            Assert.Null(menu.Layout[0].Buttons[0].Right);
            Assert.True(menu.Undo());
            Assert.Equal(orig,menu.Layout[0].Buttons[0]);
            menu.Edit("root",id,moved,orig.Action,"Lire");
            menu.Underline("root",id,"#FFCA4A");
            menu.Remote.Press("Enter");
            Assert.Equal(1,menu.Remote.PlayingTitle);
            if (menu.Pages.ContainsKey("pop1"))
            {
                var sim=menu.Remote;
                sim.Press("Popup");
                Assert.Equal("pop1",sim.CurrentPageId);
                sim.Press("Right");
                sim.Press("Enter");
                sim.Press("Right");
                sim.Press("Enter");
                Assert.Equal(2,sim.PlayingChapter);
                sim.Press("Menu");
                sim.Press("Left");
                sim.Press("Enter");
                Assert.Equal("settings",sim.CurrentPageId);
                sim.Press("Down");
                sim.Press("Enter");
                Assert.Equal(1,sim.SubtitleTrack);
                sim.Press("Back");
                Assert.Equal("root",sim.CurrentPageId);
            }
            menu.Save(output,"Test reprise",_=>{});
            var result=new DiscMenu(output);
            Assert.Equal("Test reprise",result.Title);
            Assert.Equal(moved,result.Layout[0].Buttons[0].Rect);
            Assert.Equal(menu[file],result[file]);
            var highlight=menu.Highlights[("root",id)];
            Assert.Equal(menu[highlight],result[highlight]);
            for(int i=0;i<3;i++) Assert.True(DiscQuality.Run(output,i,_=>{}));
            Assert.Equal(DiscQuality.StreamHashes(input),DiscQuality.StreamHashes(output));
        }
        finally { File.Delete(output); }
    }

    [Fact]
    public void WarMachineAndSpyKids()
    {
        var info = new SourceInfo("hevc",3840,2160,24,"ac3",6,500,
            [new(0,"eac3",8,"fra","VFQ"),new(1,"eac3",8,"eng","Audio Description"),
             new(2,"eac3",6,"fra","VFF Atmos"),new(3,"ac3",2,"eng","Stereo")],
            [new(0,"subrip","eng","Forced",true),new(1,"subrip","fra","Full",false)]);
        var selected=CollectionBatch.Select("film.mkv",info,true);
        Assert.Equal([2,3],selected.Audio);
        Assert.Equal([1,0],selected.Subtitles);
        Assert.Throws<InvalidDataException>(()=>CollectionBatch.Select("film.mkv",info with { Audio=info.Audio.Take(2).ToList() },true));
    }

    [AuthoringMediaFact("BS_PRODUCTION_ISO")]
    public void SeasonAndCollection()
    {
        var folder=Directory.CreateTempSubdirectory("bs-collection-").FullName;
        try
        {
            var original=Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("BS_PRODUCTION_ISO")!)!,"test.mkv");
            foreach (var name in new[]{"Wu S01E07","Wu S01E02","Film (2025)"})
                File.Copy(original,Path.Combine(folder,name+".mkv"));
            var items=CollectionBatch.Scan(folder).ToList();
            Assert.Equal(2,items.Count);
            var season=items.Single(i=>i.Series);
            Assert.EndsWith("02.mkv",season.Videos[0]);
            var p=CollectionBatch.Prepare(folder,season);
            Assert.True(Directory.Exists(Path.Combine(folder,season.Name,"2.a imprimer")));
            Assert.Empty(p.Build(null,0,_=>{}));
            CollectionBatch.Publish(p,_=>{});
            var iso=Path.Combine(p.CollectionFolder!,"1.iso","BurnSmith.iso");
            Assert.True(File.Exists(iso));
            var menu=new DiscMenu(iso);
            Assert.True(menu.Pages.Count>=2);
            File.Copy(iso,Project.IsoFile(p.Out!));
            CollectionBatch.Publish(p,_=>{});
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(iso)!,"*.iso"));
            File.Copy(iso,Project.IsoFile(p.Out!));
            File.AppendAllText(iso,"edited");
            Assert.Throws<IOException>(()=>CollectionBatch.Publish(p,_=>{}));
            File.Copy(original,Path.Combine(folder,"Wu S01E07 second.mkv"));
            Assert.Throws<InvalidDataException>(()=>CollectionBatch.Scan(folder).ToArray());
        }
        finally { Directory.Delete(folder,true); }
    }

    [Fact]
    public void EpisodeSevenUsesOnlyExistingForcedEvents()
    {
        var sim = new DiscSimulator([new MenuPage("root",[],[])], mainCount:8);
        sim.ForcedTracks[(6,2)]=3;
        sim.ForcedTracks[(7,1)]=2;
        sim.Defaults(2,0);
        sim.Press("Play");
        for (int i=1;i<6;i++) sim.Press("End");
        Assert.Equal(3,sim.EffectiveSubtitle);
        sim.Press("End");
        Assert.Equal(7,sim.PlayingTitle);
        Assert.Equal(0,sim.EffectiveSubtitle);
        sim.Defaults(1,0);
        Assert.Equal(2,sim.EffectiveSubtitle);
        sim.Defaults(1,1);
        Assert.Equal(1,sim.EffectiveSubtitle);
    }

    [Fact]
    public void RejectsWrongProjectTitle()
    {
        using var s = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<name xmlns='urn:BDA:bdmv;discinfo'>Autre</name>"));
        Assert.Throws<InvalidDataException>(()=>DiscQuality.Metadata(s,"Horizon"));
    }

    [Fact]
    public void HighlightAndBrightness()
    {
        MenuRenderer.Sta(() =>
        {
            var b=new MenuButton("play",new Box(50,50,360,90),new MenuAction("play"));
            var p=new MenuPage("root",[new Label("Lecture",b.Rect,40,true)],[b]);
            foreach(var style in new[]{"background","glow","underline","box","textcolor"})
            {
                var d=new MenuDesign { HighlightStyle=style,SelectionOpacity=90 };
                var png=MenuRenderer.Focus(d,p,b);
                var dim=MenuRenderer.ScaleImageForHdr(png,203,false);
                var before=MenuRenderer.Pixels(png).Argb;
                var after=MenuRenderer.Pixels(dim).Argb;
                Assert.Equal(before.Select(x=>x>>24),after.Select(x=>x>>24));
                Assert.True(before.Sum(x=>(long)(x & 255))>after.Sum(x=>(long)(x & 255)));
                Assert.Same(png,MenuRenderer.ScaleImageForHdr(png,400,false));
            }
            return true;
        });
    }

    [Fact]
    public void SettingsStayInsideTvFrame()
    {
        MenuRenderer.Sta(() =>
        {
            var d=BuiltInTemplates.All().Single(x=>x.Name=="Horizon cuivre");
            var p=MenuBuilder.Settings(d,new MenuContent(1,null,[],Audio:["VF","VO"],
                Subtitles:Enumerable.Range(1,9).Select(i=>$"Sous-titre {i}").ToList()),1,0);
            Assert.All(p.Buttons,b=>Assert.InRange(b.Rect.Y+b.Rect.H,54,1026));
            Assert.True(p.Buttons.Where(b=>b.Id!="back").Max(b=>b.Rect.Y+b.Rect.H)<p.Buttons.Last().Rect.Y);
            return true;
        });
    }
}
