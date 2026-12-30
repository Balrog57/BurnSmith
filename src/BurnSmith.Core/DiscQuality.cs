using System.Xml.Linq;
using System.Text.RegularExpressions;

namespace BurnSmith.Core;

public static class DiscQuality
{
    public static void Title(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.TrimStart().StartsWith("--") || Path.IsPathRooted(text)
            || text.Contains('\\') || Regex.IsMatch(text, @"(^\.{1,2}/|\.(mkv|mp4|iso|m2ts|burnsmith|avi|mov)$)",RegexOptions.IgnoreCase))
            throw new InvalidDataException($"Titre de disque incorrect « {text} ».");
    }

    public static void Metadata(Stream xml, string? expected = null)
    {
        var name = XDocument.Load(xml).Descendants(XName.Get("name","urn:BDA:bdmv;discinfo")).FirstOrDefault()?.Value;
        Title(name);
        if (expected != null && name != expected) throw new InvalidDataException("Le titre enregistré diffère du projet.");
    }

    public static int Visible(string file, bool picture, double duration)
    {
        if (new FileInfo(file).Length == 0) return 0;
        bool InRange(double start, double end) => start >= 0 && start < duration && end > start;
        if (!picture) return DvdSubtitles.ParseSrt(file).Count(c => InRange(c.Start,c.End) &&
            !string.IsNullOrWhiteSpace(Regex.Replace(c.Text, @"<[^>]*>|\{[^}]*\}", "")));
        var cues = PgsSubtitles.Cues(File.ReadAllBytes(file),out var skipped);
        if (skipped > 0) throw new InvalidDataException($"{skipped} événements PGS illisibles dans {file}.");
        return cues.Count(c => InRange(c.Start,c.End) && c.Alpha.Any(a => a > 0));
    }

    public static Dictionary<string,string> StreamHashes(string iso)
    {
        var result = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in DamageScan.UdfFiles(iso).Where(e => e.Name.StartsWith(@"BDMV\STREAM\",StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = DamageScan.Open(e);
            result.Add(e.Name,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream)));
        }
        return result;
    }

    public static bool Run(string path, int level, Action<string> log)
    {
        var iso = File.Exists(path);
        var errors = iso ? DiscCheck.Image(path) : DiscCheck.Folder(path);
        foreach (var e in errors) log("✗ " + e);
        if (errors.Count != 0) return false;
        log("✓ Structure et métadonnées présentes contrôlées");
        if (iso ? DamageScan.UdfFiles(path).Any(e => e.Name.Equals(@"BDMV\JAR\00000.jar",StringComparison.OrdinalIgnoreCase))
                : File.Exists(Path.Combine(path,"BDMV","JAR","00000.jar")))
        {
            var (trace, problems) = DiscCheck.Navigation(path);
            foreach (var line in trace) log(line);
            foreach (var problem in problems) log("✗ " + problem);
            errors.AddRange(problems);
        }
        if (level == 2) log("Empreintes SHA-256 des pistes · v vidéo, a audio, s sous-titres");
        if (level > 0)
        {
            var (lines, damaged) = DamageScan.Run(path,level == 2,log,true);
            foreach (var line in lines) log(line);
            if (damaged) return false;
        }
        return errors.Count == 0;
    }
}
