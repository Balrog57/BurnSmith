namespace BurnSmith.Core.Menu;

/// <summary>Live normative check on a menu page for DVD, HDMV, or BD-J authoring.</summary>
public static class MenuValidator
{
    public sealed record Issue(string Severity, string Kind, string PageId, string Message, Box? Rect = null, string? ButtonId = null, string? TargetId = null);

    public static List<Issue> Validate(MenuDesign d, MenuPage page, string format = "bdj")
    {
        var issues = new List<Issue>();
        var isDvd = format.Equals("dvd", StringComparison.OrdinalIgnoreCase);

        // 1. Overlapping buttons
        for (var i = 0; i < page.Buttons.Count; i++)
        {
            var a = page.Buttons[i];
            for (var j = i + 1; j < page.Buttons.Count; j++)
            {
                var b = page.Buttons[j];
                if (Intersects(a.Rect, b.Rect))
                {
                    issues.Add(new Issue("error", "overlap", page.Id,
                        $"Boutons superposés sur « {page.Id} » : {a.Id} et {b.Id}.", a.Rect, a.Id, b.Id));
                    issues.Add(new Issue("error", "overlap", page.Id,
                        $"Boutons superposés sur « {page.Id} » : {b.Id} et {a.Id}.", b.Rect, b.Id, a.Id));
                }
            }
        }

        // 2. DVD subpicture button limit: 18 in 16:9 widescreen, 36 in 4:3
        if (isDvd)
        {
            var limit = TemplateShape.IsNarrow(d.Name) ? 36 : 18;
            if (page.Buttons.Count > limit)
            {
                for (var k = limit; k < page.Buttons.Count; k++)
                {
                    var extra = page.Buttons[k];
                    issues.Add(new Issue("error", "limit", page.Id,
                        $"Norme DVD : maximum {limit} boutons par page dépassé ({page.Buttons.Count}).", extra.Rect, extra.Id, limit.ToString()));
                }
            }
        }

        // 3. Unreachable (orphan) buttons from default button [0] via remote D-pad links
        var reachable = ReachableButtons(page);
        foreach (var b in page.Buttons)
            if (!reachable.Contains(b.Id))
                issues.Add(new Issue("warning", "orphan", page.Id,
                    $"Bouton inatteignable à la télécommande sur « {page.Id} » : {b.Id}.", b.Rect, b.Id));

        foreach (var raw in page.Ops.Concat(page.Buttons.SelectMany(b => b.FocusTexts ?? [])))
        {
            var op = raw is StyledOp styled ? styled.Inner : raw;
            if (op is not (Label or Text) || MenuRenderer.FitsText(d, op)) continue;
            var (rect, value) = op is Label l ? (l.Rect, l.Value) : (((Text)op).Rect, ((Text)op).Value);
            issues.Add(new Issue("warning", "text", page.Id, $"Texte trop long sur « {page.Id} » : {value}.", rect, value));
        }

        // 4. TV title-safe area (90 %)
        foreach (var (what, rect) in SafeArea.Outside(page, d))
            issues.Add(new Issue("warning", "safe", page.Id,
                $"Hors zone sûre TV (90 %) sur « {page.Id} » : {what}.", rect, what));

        return issues;
    }

    internal static HashSet<string> ReachableButtons(MenuPage page)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        if (page.Buttons.Count == 0) return visited;

        var byId = page.Buttons.ToDictionary(b => b.Id, StringComparer.Ordinal);
        var pending = new Queue<MenuButton>();
        visited.Add(page.Buttons[0].Id);
        pending.Enqueue(page.Buttons[0]);
        while (pending.TryDequeue(out var button))
        {
            foreach (var id in new[] { button.Left, button.Right, button.Up, button.Down })
                if (!string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var next) && visited.Add(id))
                    pending.Enqueue(next);
        }
        return visited;
    }

    static bool Intersects(Box a, Box b) =>
        a.X < b.X + b.W && a.X + a.W > b.X && a.Y < b.Y + b.H && a.Y + a.H > b.Y;
}
