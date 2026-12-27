using System.Buffers.Binary;

namespace BurnSmith.Core.Menu;

/// <summary>Separate HDMV graphics clips. Decode only known navigation instructions, never execute a disc program.</summary>
public static class HdmvImport
{
    static int Word(byte[] b,int at) => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    static int Number(byte[] b,int at) => BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(at));

    static byte[] Graphics(string file,int pid)
    {
        using var stream = File.OpenRead(file);
        using var data = new MemoryStream();
        var p = new byte[192];
        while (stream.Position + 192 <= stream.Length && stream.Position < 32*1024*1024)
        {
            stream.ReadExactly(p);
            if (p[4]!=0x47 || (Word(p,5)&0x1fff)!=pid || (p[7]&16)==0) continue;
            var at = (p[7]&32)==0 ? 8 : 9+p[8];
            if ((p[5]&64)!=0)
            {
                if (at+9>192 || Number(p,at)!=0x1bd) continue;
                at += 9+p[at+8];
            }
            if (at<192) data.Write(p,at,192-at);
        }
        return data.ToArray();
    }

    static string Page(int n,int root) => n==root ? "root" : $"custom-hdmv-{n}";

    public static List<MenuElement> Buttons(string graphics, string page,int pid=0x1400,string? directory=null,int root=HdmvMenu.FirstPlaylist)
    {
        var stream=Graphics(graphics,pid);
        var encoded=new Dictionary<int,MemoryStream>();
        var palette=new byte[256*4];
        var sizes=new Dictionary<int,(int W,int H)>();
        byte[]? body=null;
        using var fragments=new MemoryStream();
        for(int i=0;i+3<=stream.Length;)
        {
            int length=Word(stream,i+1);
            if (length>stream.Length-i-3) break;
            if (stream[i]==0x18 && length>=9)
            {
                // Each continuation repeats the nine bytes of video, composition and sequence descriptors.
                int flags=stream[i+11];
                bool first=(flags&128)!=0;
                if(first) fragments.SetLength(0);
                if(first || fragments.Length>0)
                {
                    int skip=first ? 0 : 9;
                    fragments.Write(stream,i+3+skip,length-skip);
                    if((flags&64)!=0) body=fragments.ToArray();
                }
            }
            if (stream[i]==0x14 && length>=7)
            {
                static byte Clip(double channel)=>(byte)Math.Clamp(Math.Round(channel),0,255);
                for(int k=i+5;k+4<i+3+length;k+=5)
                {
                    int slot=stream[k]*4;
                    double y=1.164*(stream[k+1]-16),cr=stream[k+2]-128,cb=stream[k+3]-128;
                    palette[slot]=Clip(y+2.112*cb);
                    palette[slot+1]=Clip(y-.213*cb-.533*cr);
                    palette[slot+2]=Clip(y+1.793*cr);
                    palette[slot+3]=stream[k+4];
                }
            }
            if (stream[i]==0x15 && length>=4)
            {
                var id=Word(stream,i+3);
                bool first=(stream[i+6]&128)!=0;
                if(first && length>=11)
                {
                    sizes[id]=(Word(stream,i+10),Word(stream,i+12));
                    encoded[id]=new MemoryStream();
                }
                int skip=first ? 11 : 4;
                if(length>skip && encoded.TryGetValue(id,out var data)) data.Write(stream,i+3+skip,length-skip);
            }
            if (stream[i]==0x80) break;
            i+=3+length;
        }
        if (body is not {Length:>=38} || (body[12]&128)==0 || body[16]!=1)
            throw new InvalidDataException("Composition HDMV non prise en charge.");
        string? Image(int id)
        {
            if(directory==null || !sizes.TryGetValue(id,out var size)) return null;
            if(size.W is <1 or >1920 || size.H is <1 or >1080) throw new InvalidDataException("Objet HDMV hors cadre.");
            var path=Path.Combine(directory,$"{page}-{id}.png");
            if(File.Exists(path)) return path;
            var pixels=Disc.PgsStream.Unpack(encoded[id].ToArray(),size.W,size.H);
            var bgra=new byte[size.W*size.H*4];
            for(int j=0;j<pixels.Length;j++) Array.Copy(palette,4*pixels[j],bgra,4*j,4);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(path,PsdReader.EncodePng(bgra,size.W,size.H));
            return path;
        }
        var result=new List<MenuElement>();
        // Preserve the buttons after transition descriptors. The animation itself belongs to the source.
        int at=27;
        int ReadByte()
        {
            if (at>=body.Length) throw new InvalidDataException("Effet HDMV incomplet.");
            return body[at++];
        }
        for(int seq=0;seq<2;seq++)
        {
            int windows=ReadByte();
            at+=9*windows;
            int effects=ReadByte();
            for(int e=0;e<effects;e++)
            {
                at+=4;
                int objects=ReadByte();
                for(int o=0;o<objects;o++)
                {
                    at+=3;
                    bool cropped=(ReadByte()&128)!=0;
                    at+=cropped ? 12 : 4;
                }
            }
        }
        at+=6;
        int groups=ReadByte();
        var width=Word(body,0); var height=Word(body,2);
        if (width==0 || height==0) throw new InvalidDataException("Dimensions HDMV invalides.");
        for(int k=0;k<groups;k++)
        {
            if (at+3>body.Length) throw new InvalidDataException("Groupe HDMV incomplet.");
            var defaultButton=Word(body,at);
            var enabled=defaultButton!=65535;
            at+=2;
            int alternatives=ReadByte();
            for(int j=0;j<alternatives;j++)
            {
                if (at+35>body.Length) throw new InvalidDataException("Bouton HDMV incomplet.");
                var count=Word(body,at+33);
                int next=at+35+12*count;
                if (next>body.Length) throw new InvalidDataException("Commandes HDMV incomplètes.");
                if (enabled && (body[at+4]&128)==0 && sizes.TryGetValue(Word(body,at+23),out var size))
                {
                    string? target=null;
                    int chapter=0;
                    int? audio=null,sub=null;
                    for(int c=at+35;c<next;c+=12)
                    {
                        int op=Word(body,c),a=Number(body,c+4),b=Number(body,c+8);
                        if (op==0x5040 && body[c+3]==1)
                        {
                            if (a==10) target=Page(b,root);
                            if (a==12) { audio=b; target="audio:"+b; }
                            if (a==13) { sub=b; target="sub:"+b; }
                            if (a==14) chapter=b;
                        }
                        if (op==0x2280 && a>0) target=$"title:{a}";
                        if (op==0x2181) target=a==0 ? "root" : chapter==0 ? $"title:{a}" : $"chapter:{a}:{chapter+1}";
                    }
                    if (target==null) throw new InvalidDataException("Action HDMV inconnue.");
                    bool plays=target.StartsWith("title:") || target.StartsWith("chapter:");
                    var normal=Image(Word(body,at+17));
                    result.Add(new MenuElement { Kind="button", Page=page, TransparentButton=normal==null,
                        PlayAudio=plays ? audio : null,PlaySubtitle=plays ? sub : null,
                        Hidden=alternatives>1 && Word(body,at)!=defaultButton,Group=alternatives>1 ? $"HDMV {k+1}" : null,
                        Image=normal,Focus=Image(Word(body,at+23)),ActiveImage=Image(Word(body,at+29)),
                        NavigationId=$"ig-{page}-{Word(body,at)}", LayerName=target, Target=target,
                        X=Word(body,at+5)*1920/width,Y=Word(body,at+7)*1080/height,W=size.W*1920/width,H=size.H*1080/height });
                }
                at=next;
            }
        }
        return result;
    }

    public static List<MenuElement> Import(string streamDir,string folder,List<PageMedia>? animated = null)
    {
        var result=new List<MenuElement>();
        var dir=Path.Combine(folder,Guid.NewGuid().ToString("N"));
        var playlists=Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(streamDir))!,"PLAYLIST");
        var sources=new List<(int Number,string Video,string Graphics,int Pid)>();
        foreach(var file in Directory.EnumerateFiles(playlists,"*.mpls").Order())
        {
            if(!int.TryParse(Path.GetFileNameWithoutExtension(file),out var n)) continue;
            var bytes=File.ReadAllBytes(file);
            if(Mpls.StructuralProblem(bytes)!=null) continue;
            Mpls pl;
            try { pl=Mpls.Read(bytes); } catch(NotSupportedException) { continue; }
            if(pl.Items.Count!=1 || !pl.SubPathTypes.Contains(3)) continue;
            var item=pl.Items[0];
            var stream=item.Ig.FirstOrDefault(x=>x.Coding==0x91 && x.EntryType!=1);
            if(stream==null || !item.Clip.All(char.IsAsciiDigit)) continue;
            var offset=Number(bytes,8)+10;
            offset+=2+Word(bytes,offset);
            foreach(var kind in pl.SubPathTypes)
            {
                if(kind==3 && offset<=bytes.Length-17)
                {
                    var id=System.Text.Encoding.ASCII.GetString(bytes,offset+12,5);
                    if(id.All(char.IsAsciiDigit))
                        sources.Add((n,Path.Combine(streamDir,item.Clip+".m2ts"),Path.Combine(streamDir,id+".m2ts"),stream.Pid));
                    break;
                }
                offset=checked(offset+4+Number(bytes,offset));
            }
        }
        foreach(var source in sources)
        {
            var video=source.Video;
            var page=Page(source.Number,sources[0].Number);
            var buttons=Buttons(source.Graphics,page,source.Pid,dir,sources[0].Number);
            if (buttons.Count==0) throw new InvalidDataException("Aucun bouton HDMV reconnu.");
            Directory.CreateDirectory(dir);
            if (animated!=null)
            {
                var clip=Path.Combine(dir,page+".m2ts");
                File.Copy(video,clip);
                animated.Add(new PageMedia { Page=page,Loop=true,LoopFile=clip,LoopSeconds=0,LoopStart=0,Music="" });
                result.AddRange(buttons);
                continue;
            }
            var picture=Path.Combine(dir,page+".png");
            Tools.Run(Tools.Find("ffmpeg.exe"),["-v","error","-i",video,"-frames:v","1",picture]);
            if (!File.Exists(picture)) throw new InvalidDataException("Fond HDMV absent.");
            result.Add(new MenuElement { Kind="image",Page=page,Image=picture,X=0,Y=0,W=1920,H=1080,ZIndex=-1 });
            result.AddRange(buttons);
        }
        if (result.Count==0) throw new InvalidDataException("Aucun menu HDMV avec flux graphique séparé reconnu.");
        return result;
    }
}
