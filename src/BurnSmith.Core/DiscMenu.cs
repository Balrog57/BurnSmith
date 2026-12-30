using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using BurnSmith.Core.Menu;

namespace BurnSmith.Core;

public sealed partial class DiscMenu
{
    const string Jar = @"BDMV\JAR\00000.jar";
    readonly string source;
    readonly Dictionary<string,byte[]> files = new();
    public Dictionary<string,string> Pages { get; } = new();
    public Dictionary<(string,string),string> Highlights { get; } = new();
    public (string Name,int W,int H,int Offset)? Marker { get; }
    public Dictionary<string,int> MarkerOffsets { get; } = new();
    public DiscSimulator Remote { get; }
    public List<MenuPage> Layout { get; } = [];
    public int Width { get; }
    public int Height { get; }
    public string Title { get; private set; } = "";
    public byte[] this[string name] => files[name];

    public DiscMenu(string iso)
    {
        source = Path.GetFullPath(iso);
        var entries = DamageScan.UdfFiles(source);
        var jar = entries.Single(e => e.Name.Equals(Jar,StringComparison.OrdinalIgnoreCase));
        if (jar.Size > 128 << 20) throw new InvalidDataException("Menu trop volumineux.");
        using var zip = new ZipArchive(new MemoryStream(DamageScan.ReadAll(jar)));
        if (zip.Entries.Sum(e => e.Length) > 256 << 20) throw new InvalidDataException("Ressources trop volumineuses.");
        foreach (var e in zip.Entries.Where(e => e.Name == e.FullName && (e.Name == "menu.txt" || e.Name.EndsWith(".jpg") || e.Name.EndsWith(".png") || e.Name.EndsWith(".wav"))))
        {
            using var stream = e.Open();
            var data = new byte[e.Length];
            stream.ReadExactly(data);
            files.Add(e.Name,data);
        }
        var xml = entries.FirstOrDefault(e => e.Name.Equals(@"BDMV\META\DL\bdmt_eng.xml",StringComparison.OrdinalIgnoreCase));
        if (xml != null && xml.Size < 2 << 20)
        {
            using var stream = DamageScan.Open(xml);
            Title = XDocument.Load(stream).Descendants(XName.Get("name","urn:BDA:bdmv;discinfo")).FirstOrDefault()?.Value ?? "";
        }
        var forced = new Dictionary<(int,int),int>();
        int audio=1,sub=0;
        int count = 1;
        PlaybackOptions playback = new();
        foreach (var line in Encoding.UTF8.GetString(files["menu.txt"]).Split('\n'))
        {
            var a = line.Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 0) continue;
            int N(int i) => i < a.Length && int.TryParse(a[i],out var n) ? n : 0;
            string? Link(int i) => a[i] == "-" ? null : a[i];
            switch (a[0])
            {
                case "marker" when files.ContainsKey(a[1]): Marker=(a[1],N(2),N(3),N(4)); break;
                case "defaults": audio=N(1); sub=N(2); break;
                case "forced-track": forced[(N(1),N(2))]=N(3); break;
                case "size": Width = N(1); Height = N(2); break;
                case "playback": count = N(5); playback = new(a[1]=="first",N(2)==1,N(3)==1); break;
                case "play-tracks":
                    var buttons = Layout.Last().Buttons;
                    buttons[^1] = buttons[^1] with { PlayAudio = N(1)<0 ? null : N(1), PlaySubtitle = N(2)<0 ? null : N(2) };
                    break;
                case "page":
                    Pages.Add(a[1],a[2]);
                    if (a.Length>3) MarkerOffsets[a[1]]=N(3);
                    Layout.Add(new(a[1],[],[]));
                    break;
                case "button":
                    Highlights.Add((a[1],a[2]),a[7]);
                    var action = new MenuAction(a[12],a[12]=="page" ? a[13] : null,N(13),a[12] is "audio" or "sub" ? N(13) : N(14));
                    Layout.Single(p => p.Id == a[1]).Buttons.Add(new(a[2],new(N(3),N(4),N(5),N(6)),action)
                        { Left=Link(8),Right=Link(9),Up=Link(10),Down=Link(11) });
                    break;
            }
        }
        if (!Pages.ContainsKey("root") || Width is <= 0 or > 4096 || Height is <= 0 or > 2160)
            throw new InvalidDataException("Menu BurnSmith non reconnu.");
        Remote = new(Layout,playback,mainCount:count);
        Remote.Defaults(audio,sub);
        foreach (var pair in forced) Remote.ForcedTracks.Add(pair.Key,pair.Value);
    }

    public void Underline(string page,string button,string ink)
    {
        var name = Highlights[(page,button)];
        var (w,h) = MenuRenderer.Sta(() =>
        {
            using var stream = new MemoryStream(files[name]);
            var frame = System.Windows.Media.Imaging.BitmapFrame.Create(stream);
            return (frame.PixelWidth,frame.PixelHeight);
        });
        int m = MenuBuilder.FocusMargin;
        if (w<=2*m || h<=2*m) throw new InvalidDataException("Bouton trop petit.");
        var design = new MenuDesign { HighlightStyle="underline",SelectionColor=ink,SelectionOpacity=100 };
        var b = new MenuButton(button,new Box(m,m,w-2*m,h-2*m),new MenuAction("menu"));
        Replace(name,MenuRenderer.Sta(()=>MenuRenderer.Focus(design,b)));
    }

    public void Replace(string name, byte[] image)
    {
        if (!Pages.ContainsValue(name) && !Highlights.ContainsValue(name)) throw new ArgumentException(name);
        static (int,int) Size(byte[] data)
        {
            using var stream = new MemoryStream(data);
            var frame = System.Windows.Media.Imaging.BitmapFrame.Create(stream);
            return (frame.PixelWidth,frame.PixelHeight);
        }
        if (Size(image) != Size(files[name]) || !image.AsSpan(0,2).SequenceEqual(files[name].AsSpan(0,2)))
            throw new InvalidDataException("Conservez le format et les dimensions de la ressource.");
        var previous=files[name];
        undo.Push(()=>files[name]=previous);
        files[name] = image;
    }

    public void Save(string output, string title, Action<string> log)
    {
        DiscQuality.Title(title);
        if (File.Exists(output)) throw new IOException("Choisissez une nouvelle ISO.");
        var temp = Directory.CreateTempSubdirectory("BurnSmith-menu-").FullName;
        var pending = output + "." + Guid.NewGuid().ToString("N") + ".iso";
        try
        {
            var entries = DamageScan.UdfFiles(source);
            if (entries.Any(e => e.Name.EndsWith(".ssif",StringComparison.OrdinalIgnoreCase)))
                throw new NotSupportedException("Reprise des disques 3D non disponible.");
            if (new DriveInfo(Path.GetPathRoot(temp)!).AvailableFreeSpace < entries.Sum(e => e.Size))
                throw new IOException("Espace temporaire insuffisant.");
            foreach (var e in entries)
            {
                if (e.Name.Equals(Jar,StringComparison.OrdinalIgnoreCase)) continue;
                var file = Path.GetFullPath(e.Name,temp);
                if (!file.StartsWith(temp + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || e.Name.Contains(':'))
                    throw new InvalidDataException("Chemin UDF incorrect.");
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                using (var input = DamageScan.Open(e))
                using (var target = new FileStream(file,FileMode.CreateNew))
                {
                    input.CopyTo(target);
                    if (target.Length != e.Size) throw new EndOfStreamException(e.Name);
                }
                if (e.Name.Equals(@"BDMV\META\DL\bdmt_eng.xml",StringComparison.OrdinalIgnoreCase))
                {
                    var doc = XDocument.Load(file);
                    doc.Descendants(XName.Get("name","urn:BDA:bdmv;discinfo")).First().Value = title;
                    doc.Save(file);
                }
            }
            var jar = Path.Combine(temp,Jar);
            Directory.CreateDirectory(Path.GetDirectoryName(jar)!);
            var uhd = File.ReadAllBytes(Path.Combine(temp,@"BDMV\index.bdmv")).AsSpan().StartsWith("INDX0300"u8);
            BdjSign.Write(jar,[.. BluRay.JarFiles(Assets.Find(@"bdj\menu.jar")), .. files.Select(x => (x.Key,x.Value))],temp,uhd);
            Iso.Build(temp,pending,"BURNSMITH",false,log);
            var errors = DiscCheck.Image(pending,temp);
            if (errors.Count != 0) throw new InvalidDataException(string.Join("\n",errors));
            if (new DiscMenu(pending).Title != title || !DiscQuality.Run(pending,0,log)) throw new InvalidDataException("Contrôle de la reprise échoué.");
            log("Comparaison des empreintes des flux originaux et de la nouvelle ISO…");
            var before = DiscQuality.StreamHashes(source);
            var after = DiscQuality.StreamHashes(pending);
            if (before.Count == 0 || before.Count != after.Count || before.Any(x=>after.GetValueOrDefault(x.Key)!=x.Value))
                throw new InvalidDataException("Les flux de la nouvelle ISO diffèrent de l’original.");
            File.Move(pending,output);
        }
        finally { File.Delete(pending); Directory.Delete(temp,true); }
    }
}
