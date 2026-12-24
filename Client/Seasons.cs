using System.Text.Json.Nodes;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

internal sealed record Season(string Id, int? Number, string Name, string Tag, bool GameLogo, string? Logo, string? Description, int Common, int Personal);

/// <summary>The seasons the server half found in its files. With an older server half there are none, and everything is shown.</summary>
internal static class SeasonList
{
    public static List<Season> All => _all ??= [.. (ServerInfo.Get()["seasons"]?.AsArray() ?? []).Select(s =>
        new Season((string)s!["id"]!, (int?)s["number"], (string)s["name"]!, (string)s["tag"]!, (bool)s["gameLogo"]!, (string?)s["logo"], (string?)s["description"], (int)s["common"]!, (int)s["personal"]!))];
    private static List<Season>? _all;

    public static List<(string Name, int Count)> AddOns => [.. (ServerInfo.Get()["addOns"]?.AsArray() ?? []).Select(a => ((string)a!["name"]!, (int)a["count"]!))];

    public static string? None => (string?)ServerInfo.Get()["noSeason"];

    public static List<string> Common => _common ??= [.. (ServerInfo.Get()["commonIds"]?.AsArray() ?? []).Select(x => (string)x!)];
    private static List<string>? _common;

    /// <summary>Common modifiers that can't be switched off.</summary>
    public static HashSet<string> Required => _required ??= [.. (ServerInfo.Get()["required"]?.AsArray() ?? []).Select(x => (string)x!)];
    private static HashSet<string>? _required;

    public static string? Of(string id) => (_of ??= (ServerInfo.Get()["seasonOf"]?.AsObject() ?? []).ToDictionary(x => x.Key, x => (string)x.Value!)).GetValueOrDefault(id);
    private static Dictionary<string, string>? _of;

    /// <summary>A modifier in every season that has it, oldest first. The value is the same if they do the same for the same points.</summary>
    public static List<(string Id, string Value)>? Versions(string id)
    {
        if (_versions is null)
        {
            _versions = [];
            foreach (var group in ServerInfo.Get()["versions"]?.AsArray() ?? [])
            {
                var versions = group!.AsArray().Select(v => ((string)v!["id"]!, (string?)v["value"] ?? "")).ToList();
                foreach (var (version, _) in versions) _versions[version] = versions;
            }
        }
        return _versions.GetValueOrDefault(id);
    }
    private static Dictionary<string, List<(string, string)>>? _versions;
}

/// <summary>Seasons, and for each modifier that differs between them the version to use.</summary>
internal sealed class Choice(IEnumerable<string> seasons)
{
    /// <summary>For the screen that's open.</summary>
    public static Choice Now = new([]);

    /// <summary>Whether that's character creation. Otherwise what's chosen isn't for a new character.</summary>
    public static bool Creating;

    public readonly HashSet<string> Seasons = [.. seasons];
    private readonly Dictionary<string, string> _picked = [];

    public List<Season> Chosen => [.. SeasonList.All.Where(s => Seasons.Contains(s.Id))];

    public bool Has(string id) => SeasonList.Of(id) is not { } season || Seasons.Contains(season);

    /// <summary>What there is to choose from. Seasons with the same values count as one.</summary>
    public List<(string Id, string Tag)> Options(string id) => SeasonList.Versions(id) is not { } versions ? []
        : [.. versions.Where(v => Has(v.Id)).GroupBy(v => v.Value).Select(g => (g.First().Id, string.Join(" + ", g.Select(v => TagOf(v.Id)))))];

    private static string TagOf(string id) => SeasonList.All.FirstOrDefault(s => s.Id == SeasonList.Of(id))?.Tag ?? "";

    /// <summary>The newest season's version counts until the player picks one.</summary>
    public string Current(string id)
    {
        if (SeasonList.Versions(id) is not { } versions || Options(id) is not { Count: > 0 } options) return id;
        if (_picked.TryGetValue(versions[0].Id, out var picked) && options.Any(o => o.Id == picked)) return picked;
        var newest = versions.Last(v => Has(v.Id)).Value;
        return versions.First(v => Has(v.Id) && v.Value == newest).Id;
    }

    public void Pick(string id)
    {
        if (SeasonList.Versions(id) is { } versions) _picked[versions[0].Id] = id;
    }

    public bool Shows(string id) => Has(id) && Current(id) == id;

    /// <summary>Whether it has to stay on. If one of the chosen seasons says so, that counts for the other seasons' versions of it too.</summary>
    public bool Requires(string id) => SeasonList.Required.Contains(id) || SeasonList.Versions(id)?.Any(v => Has(v.Id) && SeasonList.Required.Contains(v.Id)) == true;

    public string? Tag(string id) => SeasonList.All.Count == 0 ? null
        : SeasonList.Of(id) is null ? "Add-on"
        : Seasons.Count < 2 ? null
        : Options(id).FirstOrDefault(o => o.Id == id).Tag ?? TagOf(id);

    /// <summary>Keeps a modifier in its place when another version of it is picked.</summary>
    public static string Place(string id) => SeasonList.Versions(id)?[0].Id ?? id;

    /// <summary>Moves cards into the order of the list, with a modifier's versions in the same spot.</summary>
    public static void Sort(List<string> order, Dictionary<string, Transform> cards)
    {
        foreach (var id in order.Where(cards.ContainsKey).OrderBy(x => order.IndexOf(Place(x)) is >= 0 and var at ? at : order.IndexOf(x))) cards[id].SetAsLastSibling();
    }
}

/// <summary>What this mod adds to a card: where the modifier is from, whether it's always on, and buttons for its versions.</summary>
internal static class CardExtras
{
    private const string TagStart = "  <size=13><color=#95a5a8>";
    private const string BarName = "SeasonalCharacterVersions";
    private static readonly Dictionary<int, string> Shown = [];

    public static void Tag(TextMeshProUGUI name, string id)
    {
        var text = name.text ?? "";
        if (text.IndexOf(TagStart, StringComparison.Ordinal) is >= 0 and var at) text = text[..at];
        var tags = string.Join(" · ", new[] { Choice.Now.Tag(id), Choice.Now.Requires(id) ? "<color=#b8a878>Always on</color>" : null }.OfType<string>());
        name.text = tags != "" ? $"{text}{TagStart}{tags}</color></size>" : text;
    }

    /// <param name="points">What to show for a version besides its season.</param>
    /// <param name="pick">Null if it can't be changed.</param>
    public static void Versions(Transform card, string id, TextMeshProUGUI font, Func<string, string?> points, Action<string>? pick)
    {
        var bar = card.Find(BarName);
        var options = pick is null ? [] : Choice.Now.Options(id);
        if (options.Count < 2)
        {
            if (bar is not null) bar.gameObject.SetActive(false);
            return;
        }
        var labels = options.Select(o => points(o.Id) is { } p ? $"{o.Tag}: {p}" : o.Tag).ToList();
        var key = card.GetInstanceID();
        var what = string.Join('|', options.Select((o, i) => o.Id + labels[i]));
        if (bar is null || Shown.GetValueOrDefault(key) != what)
        {
            if (bar is not null) UnityEngine.Object.DestroyImmediate(bar.gameObject);
            bar = Build(card, font, options, labels, pick!);
            Shown[key] = what;
        }
        bar.gameObject.SetActive(true);
        bar.SetAsLastSibling(); // above the part that takes the clicks on the card
        for (var i = 0; i < options.Count; i++)
        {
            var on = options[i].Id == id;
            bar.GetChild(i).GetComponent<Image>().color = on ? new Color(0.85f, 0.85f, 0.85f) : new Color(0.08f, 0.09f, 0.09f, 0.9f);
            bar.GetChild(i).GetComponentInChildren<TextMeshProUGUI>().color = on ? new Color(0.08f, 0.09f, 0.09f) : new Color(0.75f, 0.78f, 0.78f);
        }
    }

    private static Transform Build(Transform card, TextMeshProUGUI font, List<(string Id, string Tag)> options, List<string> labels, Action<string> pick)
    {
        var bar = new GameObject(BarName).AddComponent<RectTransform>();
        bar.SetParent(card, false);
        bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(1, 0);
        (bar.anchoredPosition, bar.sizeDelta) = (new Vector2(-10, 10), new Vector2(10, 28));
        var x = 0f;
        for (var i = 0; i < options.Count; i++)
        {
            var id = options[i].Id;
            var back = new GameObject("Version").AddComponent<Image>();
            back.transform.SetParent(bar, false);
            var text = UnityEngine.Object.Instantiate(font.gameObject, back.transform, false).GetComponent<TextMeshProUGUI>();
            (text.enableAutoSizing, text.enableWordWrapping, text.fontSize, text.alignment, text.raycastTarget, text.text) = (false, false, 15, TextAlignmentOptions.Center, false, labels[i]);
            var width = Mathf.Max(64, text.GetPreferredValues(labels[i]).x + 24);
            var all = text.rectTransform;
            (all.anchorMin, all.anchorMax, all.offsetMin, all.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var rect = back.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            (rect.anchoredPosition, rect.sizeDelta) = (new Vector2(x, 0), new Vector2(width, 28));
            x += width + 6;
            var button = back.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener((Action)(() => pick(id)));
        }
        bar.sizeDelta = new Vector2(x - 6, 28);
        return bar;
    }
}
