using System.Text.RegularExpressions;
using BurnSmith.Core.Menu;

namespace BurnSmith.Core;

public static class CollectionBatch
{
    public sealed record Item(string Name,string[] Videos,bool Series);
    static readonly Regex Episode = new(@"^(?<show>.+?)[ ._-]+S(?<season>\d{1,2})E(?<episode>\d{1,3})(?!\d)",RegexOptions.IgnoreCase);

    public static IEnumerable<Item> Scan(string folder)
    {
        var paths = Directory.EnumerateFiles(folder).Where(p => Path.GetExtension(p).ToLowerInvariant() is
            ".mkv" or ".mp4" or ".avi" or ".mov" or ".m2ts" or ".ts" or ".webm");
        var names = paths.Select(p =>
        {
            var name = Path.GetFileNameWithoutExtension(p);
            var match = Episode.Match(name);
            return match.Success
                ? (path:p,name:match.Groups["show"].Value + $" S{int.Parse(match.Groups["season"].Value):00}",ep:int.Parse(match.Groups["episode"].Value))
                : (path:p,name,ep:-1);
        });
        foreach (var group in names.GroupBy(x => x.name,StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key))
        {
            if (group.GroupBy(x => x.ep).Any(g => g.Count()>1))
                throw new InvalidDataException($"Plusieurs versions de {group.Key}. Sélectionnez une seule version par film ou épisode.");
            yield return new(group.Key,group.OrderBy(x => x.ep).Select(x => x.path).ToArray(),group.First().ep >= 0);
        }
    }

    public static DiscTitle Select(string path, SourceInfo info, bool french)
    {
        if (!french) return new(path,Audio:info.Audio.Select(a=>a.Index).ToList(),
            Subtitles:info.Subtitles.Where(s=>s.Supported).OrderBy(s=>s.Forced).Select(s=>s.Index).ToList());
        bool Excluded(string text) => Regex.IsMatch(text,@"\b(VFQ|VQC|VFC|fr.ca|qu[eé]b[eé]c\w*|canadi\w*|canada|audio[ -]?description|descriptive|AD|comment\w*)\b",RegexOptions.IgnoreCase);
        var audio=info.Audio.Where(a=>!Excluded(a.Title+" "+a.Lang)).ToList();
        var vf=audio.Where(a=>Languages.Same(a.Lang,"fra")).OrderByDescending(a=>Regex.IsMatch(a.Title,@"\b(VFF|France)\b",RegexOptions.IgnoreCase)).ThenByDescending(a=>a.Channels).ThenByDescending(a=>a.Kbps).FirstOrDefault();
        var vo=audio.Where(a=>Languages.Same(a.Lang,"eng")).OrderByDescending(a=>a.Channels).ThenByDescending(a=>a.Kbps).FirstOrDefault();
        if (vf==null || vo==null) throw new InvalidDataException($"VFF et VO anglaise à vérifier dans {path}.");
        return new(path,Audio:[vf.Index,vo.Index],Subtitles:info.Subtitles.Where(s=>s.Supported && !Excluded(s.Title)
            && (Languages.Same(s.Lang,"fra") || s.Forced && Languages.Same(s.Lang,"eng"))).OrderBy(s=>s.Forced).Select(s=>s.Index).ToList());
    }

    public static Project Prepare(string root, Item item, bool allowConversion=false, bool french=false)
    {
        if (item.Name != Path.GetFileName(item.Name) || string.IsNullOrWhiteSpace(item.Name.Trim(' ','.')))
            throw new InvalidDataException("Nom de dossier invalide.");
        var info = BluRay.Probe(item.Videos[0]);
        var folder = Path.Combine(root,item.Name);
        foreach (var p in new[] {folder,Path.Combine(folder,"1.iso"),Path.Combine(folder,"2.a imprimer"),Path.Combine(folder,"3.travail")})
            if (Directory.CreateDirectory(p).Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Dossier redirigé : " + p);
        var work = Path.Combine(folder,"3.travail");
        var design = BuiltInTemplates.All().Single(d => d.Name == (item.Series ? "Minuit électrique" : "Horizon cuivre")).French();
        design.Title = item.Name;
        var project = new Project(info.Height>1080 || info.Width>1920 || info.Hdr!="SDR" ? "uhd":"bd",
            item.Videos.Select(p=>Select(p,p==item.Videos[0] ? info : BluRay.Probe(p),french)).ToList(),design,Encode:new(FitDisc:true,AllowConversion:allowConversion),
            CapacityGB:23.3,Out:Path.Combine(work,"BS-"+Guid.NewGuid().ToString("N")),Iso:true,CollectionFolder:folder);
        project.Save(project.Out+Project.Extension);
        return project;
    }

    public static void Publish(Project project, Action<string> log)
    {
        var folder = Path.GetFullPath(project.CollectionFolder!);
        var work = Path.Combine(folder,"3.travail");
        if (Path.GetDirectoryName(Path.GetFullPath(project.Out!)) != work) throw new InvalidDataException("Projet hors collection.");
        var input = Project.IsoFile(project.Out!);
        var target = Path.Combine(folder,"1.iso","BurnSmith.iso");
        if (!DiscQuality.Run(input,0,log)) throw new InvalidDataException("ISO non validée.");
        var receipt = Path.Combine(work,"BurnSmith.history");
        var old = File.Exists(receipt) ? File.ReadLines(receipt).LastOrDefault() : null;
        static string Hash(string path)
        {
            using var stream=File.OpenRead(path);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream));
        }
        var hash = Hash(input);
        if (File.Exists(target))
        {
            if (old == null || !old.EndsWith(" "+Hash(target),StringComparison.Ordinal))
                throw new IOException("ISO existante non reconnue. Nouvelle image conservée dans 3.travail.");
            File.Replace(input,target,null);
        }
        else File.Move(input,target);
        File.AppendAllText(receipt,$"{DateTimeOffset.Now:O} {Path.GetFileName(project.Out)} {hash}\n");
        log("ISO validée · "+target);
    }
}
