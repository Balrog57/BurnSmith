using BurnSmith.Core.Menu;
using System.Text;

namespace BurnSmith.Core;

public sealed partial class DiscMenu
{
    public sealed record Movie(string Input, double Start, double Duration, int? AudioPid, int? SubtitlePid, double[] Chapters,double Timestamp);
    public Movie Resolve(int title,int chapter,int audio,int subtitle,double? position=null)
    {
        var entries=DamageScan.UdfFiles(source).ToDictionary(e=>e.Name,StringComparer.OrdinalIgnoreCase);
        var list=entries[$@"BDMV\PLAYLIST\{title:00000}.mpls"];
        if(list.Size>16777216) throw new InvalidDataException("Playlist trop grande.");
        var playlist=Mpls.Read(DamageScan.ReadAll(list));
        if(playlist.Items.Count!=1) throw new NotSupportedException("Lecture des listes multi-clips indisponible.");
        var item=playlist.Items[0];
        var clip=entries[$@"BDMV\STREAM\{item.Clip}.m2ts"];
        var parts=new List<string>();
        long left=clip.Size;
        var ranges=new List<(long At,long Length)>();
        foreach(var part in clip.Parts)
        {
            if(ranges.Count>0 && ranges[^1].At+ranges[^1].Length==part.At)
                ranges[^1]=(ranges[^1].At,ranges[^1].Length+part.Length);
            else ranges.Add(part);
        }
        var marks=playlist.Chapters.Select(m=>Math.Max(0,((long)m.Time-item.In)/45000d)).ToArray();
        if(chapter<1 || chapter>Math.Max(1,marks.Length)) throw new InvalidDataException("Chapitre absent.");
        var start=Math.Clamp(position??marks.ElementAtOrDefault(chapter-1),0,Math.Max(0,item.Seconds-.1));
        var timestamp=item.In/45000d+start;
        var skip=start>7 ? Locate(source,ranges,clip.Size,item.Video[0].Pid,timestamp-6) : 0;
        left-=skip;
        foreach(var (origin,count) in ranges)
        {
            if(skip>=count) { skip-=count; continue; }
            var at=origin+skip;
            var length=count-skip;
            skip=0;
            if(origin<0) throw new InvalidDataException("Segment UDF discontinu.");
            long size=Math.Min(left,length);
            if(size<=0) break;
            if(at<0) throw new InvalidDataException("Segment UDF discontinu.");
            parts.Add($"subfile,,start,{at},end,{checked(at+size)},,:file:{source}");
            left-=size;
        }
        if(left!=0 || parts.Count==0) throw new InvalidDataException("Clip incomplet.");
        string input=parts.Count==1 ? parts[0] : "concat:"+string.Join('|',parts);
        return new(input,start,item.Seconds,item.Audio.ElementAtOrDefault(audio-1)?.Pid,
            item.Pg.ElementAtOrDefault(subtitle-1)?.Pid,marks,timestamp);
    }

    // Seek on the 90 kHz PES clock. Some UHD transport streams cannot be sought by FFmpeg.
    static long Locate(string file,List<(long At,long Length)> ranges,long size,int video,double target)
    {
        using var f=File.OpenRead(file);
        var buffer=new byte[192*4096];
        long low=0,high=size/192;
        while(high-low>4096)
        {
            long middle=(low+high)/2,offset=middle*192;
            int n=0;
            foreach(var r in ranges)
            {
                if(offset>=r.Length) {offset-=r.Length;continue;}
                var length=(int)Math.Min(r.Length-offset,buffer.Length-n);
                f.Position=r.At+offset;
                f.ReadExactly(buffer.AsSpan(n,length));
                n+=length;
                if(n==buffer.Length) break;
                offset=0;
            }
            double? seconds=null;
            for(int i=4;i+188<=n;i+=192)
            {
                if(buffer[i]!=0x47 || (buffer[i+1]&64)==0 || ((buffer[i+1]&31)*256+buffer[i+2])!=video) continue;
                int p=i+4+((buffer[i+3]&32)!=0 ? 1+buffer[i+4] : 0);
                if(p+14>i+188 || buffer[p]!=0 || buffer[p+1]!=0 || buffer[p+2]!=1 || (buffer[p+7]&128)==0) continue;
                p+=9;
                long pts=((long)(buffer[p]&14)<<29) | ((long)buffer[p+1]<<22) | ((long)(buffer[p+2]&254)<<14)
                    | ((long)buffer[p+3]<<7) | (uint)(buffer[p+4]>>1);
                seconds=pts/90000d;
                break;
            }
            if(seconds==null) throw new InvalidDataException("Horodatage vidéo introuvable.");
            if(seconds<target) low=middle; else high=middle;
        }
        return low*192;
    }

    readonly Stack<Action> undo = new();
    public bool Undo()
    {
        if(!undo.TryPop(out var restore)) return false;
        restore();
        return true;
    }

    public void Edit(string page,string id,Box rect,MenuAction action,string? caption=null,string ink="#FFCA48",string?[]? links=null)
    {
        var buttons=Layout.Single(p=>p.Id==page).Buttons;
        int index=buttons.FindIndex(b=>b.Id==id);
        var button=buttons[index];
        var old=button.Rect;
        if(rect.X<0 || rect.Y<0 || rect.W<32 || rect.H<32 || rect.W>Width || rect.H>Height || rect.X>Width-rect.W || rect.Y>Height-rect.H)
            throw new InvalidDataException("Zone hors de la page.");
        if(!Layout.SelectMany(p=>p.Buttons).Any(b=>b.Action==action)) throw new InvalidDataException("Action inconnue.");
        var rows=Encoding.UTF8.GetString(files["menu.txt"]).Split('\n');
        int row=Array.FindIndex(rows,s=>s.StartsWith($"button {page} {id} ",StringComparison.Ordinal));
        var a=rows[row].Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        links ??= [button.Left,button.Right,button.Up,button.Down];
        if(links.Length!=4 || links.Any(x=>x!=null && !buttons.Any(b=>b.Id==x)))
            throw new InvalidDataException("Cible de navigation inconnue.");
        for(int i=0;i<4;i++) a[8+i]=links[i]??"-";
        string target=action.Kind switch {
            "page"=>"page "+action.Page, "play"=>"play "+action.Playlist,
            "chapter" or "playall"=>$"{action.Kind} {action.Playlist} {action.Mark}",
            "audio" or "sub"=>$"{action.Kind} {action.Mark}", _=>action.Kind };
        rows[row]=$"button {page} {id} {rect.X} {rect.Y} {rect.W} {rect.H} {string.Join(' ',a[7..12])} {target}";
        var prevPage=files[Pages[page]];
        var prevHighlight=files[Highlights[(page,id)]];
        var previous=files["menu.txt"];
        if(old!=rect || !string.IsNullOrWhiteSpace(caption))
        {
            var bg=Pages[page];
            var hl=Highlights[(page,id)];
            var result=MenuRenderer.Sta(()=>DiscButtonArt.Render(files[bg],files[hl],old,rect,caption,ink));
            files[bg]=result.Page;
            files[hl]=result.Highlight;
        }
        undo.Push(()=>{
            files[Pages[page]]=prevPage;
            files[Highlights[(page,id)]]=prevHighlight;
            files["menu.txt"]=previous;
            buttons[index]=button;
        });
        buttons[index]=button with { Rect=rect, Action=action, Left=links[0],Right=links[1],Up=links[2],Down=links[3] };
        files["menu.txt"]=Encoding.UTF8.GetBytes(string.Join('\n',rows));
    }
}
