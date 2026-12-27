namespace BurnSmith.Core.Menu;

public static class PlaybackRoute
{
    public record Step(int Title,int Chapter);
    public static Step Parse(string value)
    {
        var parts=value.Trim().Split(':');
        if (parts.Length<=2 && int.TryParse(parts[0],out var t) && t is >=1 and <=999
            && (parts.Length==1 || int.TryParse(parts[1],out var c) && c is >=1 and <=999))
            return new(t,parts.Length==1 ? 0 : int.Parse(parts[1]));
        throw new InvalidDataException("Titre ou chapitre invalide : "+value);
    }

    public static List<Step> Steps(string sequence) => sequence.Split(',').Select(Parse).ToList();

    public static IEnumerable<(Step Step,string Action)> Actions(string rules)
    {
        foreach(var rule in rules.Split(',',StringSplitOptions.RemoveEmptyEntries))
        {
            var fields=rule.Split('=',StringSplitOptions.TrimEntries);
            var step=Parse(fields[0]);
            if (step.Chapter==0 || fields.Length!=2 || fields[1] is not ("menu" or "stop" or "repeat" or "next"))
                throw new InvalidDataException("Action de chapitre invalide : "+rule);
            yield return (step,fields[1]);
        }
    }

    public static void Validate(MenuDesign? design, bool bdj, IReadOnlyList<List<double>> marks, IReadOnlyList<int> audio, IReadOnlyList<int> subs, bool dvd=false)
    {
        if (design==null) return;
        void Check(Step item)
        {
            if (!bdj) throw new InvalidDataException("Les séquences et fins de chapitre nécessitent un menu BD-J.");
            if (item.Title>marks.Count || item.Chapter>marks[item.Title-1].Count)
                throw new InvalidDataException($"Chapitre absent : {item.Title}:{item.Chapter}");
        }
        foreach(var rule in Actions(design.ChapterActions)) Check(rule.Step);
        foreach(var e in design.Elements.Where(e=>e.IsButton && !e.Hidden))
        {
            if (e.Sequence is not {Length:>0} && e.PlayAudio==null && e.PlaySubtitle==null) continue;
            if (dvd) throw new InvalidDataException("Lecture du bouton disponible sur Blu-ray.");
            var items=e.Sequence is {Length:>0} seq ? Steps(seq) : null;
            if (items!=null) foreach(var item in items) Check(item);
            if (e.PlayAudio==null && e.PlaySubtitle==null) continue;
            var targets = items?.Select(s=>s.Title).Distinct().ToList();
            if (targets==null && e.Target.StartsWith("title:",StringComparison.OrdinalIgnoreCase))
                targets=[Parse(e.Target[6..]).Title];
            if (targets==null && e.Target.StartsWith("chapter:",StringComparison.OrdinalIgnoreCase))
                targets=[e.Target.Count(ch=>ch==':')==2 ? Parse(e.Target[8..]).Title : 1];
            targets ??= Enumerable.Range(1,marks.Count).ToList();
            if (e.PlayAudio is <1 || e.PlaySubtitle is <0 || targets.Any(n=>n<1 || n>marks.Count
                || e.PlayAudio>audio[n-1] || e.PlaySubtitle>subs[n-1]))
                throw new InvalidDataException("Piste de bouton absente sur au moins un titre visé.");
        }
    }

    public static string Describe(Step step, IReadOnlyList<List<double>> marks)
    {
        var list=marks[step.Title-1];
        long end=step.Chapter>0 && step.Chapter<list.Count ? (long)Math.Round(list[step.Chapter]*1000) : -1;
        return $"{step.Title} {step.Chapter-1} {end}";
    }
}
