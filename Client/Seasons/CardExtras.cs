using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>What this mod adds to a card: where the modifier is from, whether it's always on, and buttons for its versions.</summary>
internal static class CardExtras
{
    private const string TagStart = "  <size=13><color=#95a5a8>";
    private const string BarName = "SeasonalCharacterVersions";
    private const float ButtonHeight = 28, ButtonGap = 6;

    private static readonly Color SelectedBack = new(0.85f, 0.85f, 0.85f);
    private static readonly Color SelectedText = new(0.08f, 0.09f, 0.09f);
    private static readonly Color OtherBack = new(0.08f, 0.09f, 0.09f, 0.9f);
    private static readonly Color OtherText = new(0.75f, 0.78f, 0.78f);

    /// <summary>Which buttons each card has, by the card's instance ID. The game reuses cards for other modifiers.</summary>
    private static readonly Dictionary<int, string> Shown = [];

    /// <summary>Writes the tags behind a text on the card, in place of those from before.</summary>
    public static void Tag(TextMeshProUGUI label, string id)
    {
        var text = label.text ?? "";
        var tagsAt = text.IndexOf(TagStart, StringComparison.Ordinal);
        if (tagsAt >= 0) text = text[..tagsAt];

        var parts = new List<string>();
        if (Choice.Now.Tag(id) is { } source) parts.Add(source);
        if (Choice.Now.Requires(id)) parts.Add($"<color=#b8a878>{Words.Say("Always on")}</color>");
        var tags = string.Join(" · ", parts);
        label.text = tags != "" ? $"{text}{TagStart}{tags}</color></size>" : text;
    }

    /// <summary>Shows a button for each version of the modifier, if there's more than one to choose from.</summary>
    /// <param name="points">What to show for a version besides its season, if anything.</param>
    /// <param name="pick">Null if it can't be changed.</param>
    public static void Versions(Transform card, string id, TextMeshProUGUI font, Func<string, string?>? points, Action<string>? pick)
    {
        var options = pick is null ? [] : Choice.Now.Options(id);
        if (options.Count < 2)
        {
            HideVersions(card);
            return;
        }

        var labels = options.Select(o => points?.Invoke(o.Id) is { } p ? $"{o.Tag}: {p}" : o.Tag).ToList();
        var content = id + "|" + string.Join('|', options.Select((o, i) => o.Id + labels[i]));
        var key = card.GetInstanceID();
        var bar = card.Find(BarName);
        if (bar is null || Shown.GetValueOrDefault(key) != content)
        {
            if (bar is not null) UnityEngine.Object.DestroyImmediate(bar.gameObject);
            bar = Build(card, font, options, labels, pick!);
            Shown[key] = content;
        }
        bar.gameObject.SetActive(true);
        bar.SetAsLastSibling(); // above the part that takes the clicks on the card

        for (var i = 0; i < options.Count; i++)
        {
            var selected = options[i].Id == id;
            var button = bar.GetChild(i);
            button.GetComponent<Image>().color = selected ? SelectedBack : OtherBack;
            button.GetComponentInChildren<TextMeshProUGUI>().color = selected ? SelectedText : OtherText;
        }
    }

    public static void HideVersions(Transform card)
    {
        if (card.Find(BarName) is { } bar) bar.gameObject.SetActive(false);
    }

    private static Transform Build(
        Transform card, TextMeshProUGUI font, List<(string Id, string Tag)> options, List<string> labels, Action<string> pick)
    {
        var bar = new GameObject(BarName).AddComponent<RectTransform>();
        bar.SetParent(card, false);
        bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(1, 0);
        bar.anchoredPosition = new Vector2(-10, 10);
        bar.sizeDelta = new Vector2(10, ButtonHeight);

        var x = 0f;
        for (var i = 0; i < options.Count; i++)
        {
            var id = options[i].Id;
            x += AddButton(bar, x, labels[i], font, () => pick(id)) + ButtonGap;
        }
        bar.sizeDelta = new Vector2(x - ButtonGap, ButtonHeight);
        return bar;
    }

    /// <returns>The button's width, which depends on its text.</returns>
    private static float AddButton(RectTransform bar, float x, string label, TextMeshProUGUI font, Action click)
    {
        var back = new GameObject("Version").AddComponent<Image>();
        back.transform.SetParent(bar, false);

        var text = UnityEngine.Object.Instantiate(font.gameObject, back.transform, false).GetComponent<TextMeshProUGUI>();
        text.enableAutoSizing = false;
        text.enableWordWrapping = false;
        text.fontSize = 15;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        text.text = label;
        var width = Mathf.Max(64, text.GetPreferredValues(label).x + 24);
        UiHelpers.Stretch(text.rectTransform);

        var rect = back.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
        rect.anchoredPosition = new Vector2(x, 0);
        rect.sizeDelta = new Vector2(width, ButtonHeight);

        var button = back.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(click);
        return width;
    }
}
