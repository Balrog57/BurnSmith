namespace BurnSmith.Core.Menu;

/// <summary>
/// Unified navigation graph analyzer for BD-J, HDMV and DVD menus: inspects the exact pages and buttons built by
/// <see cref="MenuBuilder"/> to report transitions, unreachable pages and dead-end pages before building the disc.
/// </summary>
public static class MenuNavigationMap
{
    public sealed record Report(List<string> Lines, List<string> Warnings);

    public static Report Analyze(IReadOnlyList<MenuPage> pages, PlaybackOptions? playback = null, string mode = "BD-J",
        MenuContent? content = null)
    {
        var lines = new List<string>();
        var warnings = new List<string>();
        if (pages.Count == 0)
        {
            warnings.Add("Le menu ne contient aucune page.");
            return new(lines, warnings);
        }

        var byId = pages.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var start = pages[0].Id;
        lines.Add($"Mode : {mode} · {pages.Count} page{(pages.Count > 1 ? "s" : "")}");
        if (playback != null)
        {
            var entry = playback.StartAtFirstTitle ? "Démarrage direct au 1er titre" : $"Démarrage sur « {start} »";
            var auto = !playback.StartAtFirstTitle && playback.AutoStartSeconds > 0 ? $" (auto-démarrage après {playback.AutoStartSeconds} s)" : "";
            var resume = playback.RememberPosition ? " · reprise entre sessions activée" : "";
            lines.Add($"{entry}{auto}{resume}");
        }

        var titles = content?.PopupTitles.ToDictionary(t => t.Playlist, t => t.Chapters);
        var popupEntries = byId.Keys.Where(PopupEntry).ToArray();
        var routes = pages.ToDictionary(p => p.Id, _ => new List<string>(), StringComparer.Ordinal);
        var returning = pages.ToDictionary(p => p.Id, _ => new List<string>(), StringComparer.Ordinal);
        var exits = new HashSet<string>(StringComparer.Ordinal);
        var sharedPopupReturns = new List<string>();

        void Link(string from, string to)
        {
            routes[from].Add(to);
            returning[to].Add(from);
        }

        foreach (var page in pages)
        {
            var buttons = MenuValidator.ReachableButtons(page);
            lines.Add("");
            lines.Add(PopupEntry(page.Id) ? $"[{page.Id}] · touche Pop-up en lecture" : $"[{page.Id}]");
            foreach (var btn in page.Buttons)
            {
                var action = btn.Action;
                var target = action.Kind switch
                {
                    "page" => $"→ page {action.Page}",
                    "play" => $"→ titre {action.Playlist}",
                    "chapter" => $"→ titre {action.Playlist}, chapitre {action.Mark + 1}",
                    "playall" => $"→ tout lire ({action.Mark} titres à partir du titre {action.Playlist})",
                    "audio" => $"→ audio {action.Mark}",
                    "sub" => action.Mark == 0 ? "→ sous-titres désactivés" : $"→ sous-titre {action.Mark}",
                    "resume" => "→ reprendre la lecture",
                    "menu" => "→ menu principal",
                    "popup" => "→ revenir à la barre du pop-up",
                    _ => $"→ {action.Kind}"
                };
                lines.Add($"  • {btn.Id} {target}");
                var selectable = buttons.Contains(btn.Id);
                if (!selectable)
                    warnings.Add($"Bouton inatteignable à la télécommande sur « {page.Id} » : {btn.Id}.");

                if (action.Kind == "page")
                {
                    if (string.IsNullOrEmpty(action.Page) || !byId.ContainsKey(action.Page))
                        warnings.Add($"Page « {page.Id} », bouton « {btn.Id} » : cible « {action.Page} » introuvable.");
                    else if (selectable) Link(page.Id, action.Page);
                }
                else if (action.Kind is "play" or "chapter" or "playall")
                {
                    if (titles is { Count: > 0 } && !ValidPlayback(action, titles))
                        warnings.Add($"Page « {page.Id} », bouton « {btn.Id} » : cible de lecture invalide ({target[2..]}).");
                    else if (selectable) exits.Add(page.Id);
                }
                else if (selectable && action.Kind == "menu") Link(page.Id, start);
                else if (selectable && page.Id.StartsWith("pop", StringComparison.Ordinal))
                {
                    if (action.Kind == "resume") exits.Add(page.Id);
                    if (action.Kind == "popup")
                    {
                        var split = page.Id.IndexOf('_');
                        if (page.Id.StartsWith("popc", StringComparison.Ordinal) && split > 4)
                        {
                            var bar = "pop" + page.Id[4..split];
                            if (byId.ContainsKey(bar)) Link(page.Id, bar);
                        }
                        else if (page.Id.StartsWith("popset", StringComparison.Ordinal))
                            sharedPopupReturns.Add(page.Id);
                    }
                }
            }
        }

        // A settings page can be shared. Each title returns to its own bar.
        foreach (var settings in sharedPopupReturns.Distinct())
            foreach (var bar in popupEntries.Where(id => routes[id].Contains(settings)))
                Link(settings, bar);

        var reachable = Walk([start, .. popupEntries], routes);
        if (!Walk(exits, returning).Contains(start))
            warnings.Add($"Aucun parcours de lecture depuis le menu principal « {start} ».");
        var canLeave = Walk([start, .. exits], returning);
        foreach (var page in pages)
        {
            if (!reachable.Contains(page.Id))
                warnings.Add($"Page « {page.Id} » inaccessible depuis les points d’entrée de la carte.");
            if (!canLeave.Contains(page.Id))
                warnings.Add($"Page « {page.Id} » sans issue par ses boutons.");
        }
        return new(lines, warnings);
    }

    static bool PopupEntry(string id) =>
        id.StartsWith("pop", StringComparison.Ordinal) && int.TryParse(id.AsSpan(3), out _);

    static bool ValidPlayback(MenuAction action, Dictionary<int, int> titles)
    {
        if (!titles.TryGetValue(action.Playlist, out var chapters)) return false;
        if (action.Kind == "chapter") return action.Mark >= 0 && action.Mark < chapters;
        if (action.Kind != "playall") return true;
        if (action.Mark < 1 || action.Mark > titles.Count) return false;
        for (var offset = 1; offset < action.Mark; offset++)
            if (!titles.ContainsKey(action.Playlist + offset)) return false;
        return true;
    }

    static HashSet<string> Walk(IEnumerable<string> roots, Dictionary<string, List<string>> edges)
    {
        var visited = new HashSet<string>(roots, StringComparer.Ordinal);
        var pending = new Queue<string>(visited);
        while (pending.TryDequeue(out var page))
            foreach (var next in edges[page])
                if (visited.Add(next)) pending.Enqueue(next);
        return visited;
    }
}
