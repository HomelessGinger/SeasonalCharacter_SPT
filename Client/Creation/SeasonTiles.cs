using EFT;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>What's on the season page: a tile for each season, a strip with the add-ons, and a line that says what's chosen.</summary>
internal static class SeasonTiles
{
    private const float Width = 780, Height = 230, Gap = 30, Top = 40, Middle = 5;
    private static readonly Color Grey = new(0.584f, 0.62f, 0.639f);

    private static readonly Dictionary<string, RectTransform> Tiles = [];
    private static readonly List<(NetworkImageView View, string Url)> Logos = [];
    private static TextMeshProUGUI? _status;

    /// <summary>Copies the Common Modifiers page and puts the tiles on the copy.</summary>
    public static SeasonalCommonPerksState Build(SeasonalCommonPerksState common, string pageName)
    {
        var page = UnityEngine.Object.Instantiate(common.gameObject, common.transform.parent, false).GetComponent<SeasonalCommonPerksState>();
        page.name = pageName;
        page.transform.SetSiblingIndex(common.transform.GetSiblingIndex());
        var box = page._perksContainer.Cast<RectTransform>();
        ClearBox(box, page._perkTemplate.transform);

        page._title.text = Words.Say("CHOOSE A SEASON");
        page._description.text = Words.Say("Pick one to play it as it was, or several to mix them.");
        Tiles.Clear();
        Logos.Clear();
        var seasons = SeasonList.All;
        for (var i = 0; i < seasons.Count; i++)
        {
            var row = i / 2;
            AddTile(page, box, seasons[i], TileX(i, seasons.Count), -Top - row * (Height + Gap));
        }
        // The copied page brings the first season's logo along. If that season is hidden, it isn't on a tile now.
        if (!seasons.Any(s => s.GameLogo) && page._videoPlayer is { } unused) UiHelpers.SetAlpha(unused.gameObject, 0);

        var rows = (seasons.Count + 1) / 2;
        var y = -Top - rows * (Height + Gap);
        if (SeasonList.AddOns is { Count: > 0 } addOns)
        {
            AddAddOns(page, box, addOns, y);
            y -= 100;
        }
        // Above the tiles and not below, where it would scroll out of sight with many seasons.
        _status = SeasonPageParts.Text(page._perkTemplate, page.transform.Cast<RectTransform>(), "", 16, page._title.color, TextAlignmentOptions.Top, 0, 0);
        _status.fontSize = 20;
        SeasonPageParts.Put(_status.rectTransform, 0, -165, Width * 2, 40);
        box.sizeDelta = new Vector2(box.sizeDelta.x, -y);
        return page;
    }

    /// <summary>Removes the copied cards, and the layout that would move the tiles.</summary>
    private static void ClearBox(RectTransform box, Transform template)
    {
        for (var i = box.childCount - 1; i >= 0; i--)
        {
            if (box.GetChild(i) != template) UnityEngine.Object.Destroy(box.GetChild(i).gameObject);
        }
        if (box.GetComponent<LayoutGroup>() is { } layout) layout.enabled = false;
        if (box.GetComponent<ContentSizeFitter>() is { } fitter) fitter.enabled = false;
    }

    /// <summary>Two tiles in a row. One that's alone in the last row goes in the middle.</summary>
    private static float TileX(int index, int count)
    {
        const float fromMiddle = (Width + Gap) / 2;
        var isRight = index % 2 == 1;
        if (isRight) return Middle + fromMiddle;
        var isAlone = index == count - 1;
        return isAlone ? Middle : Middle - fromMiddle;
    }

    private static void AddTile(SeasonalCommonPerksState page, RectTransform box, Season season, float x, float y)
    {
        var tile = SeasonPageParts.Card(page._perkTemplate, box, x, y, Width, Height);
        var content = new GameObject("Content").AddComponent<RectTransform>();
        SeasonPageParts.Fill(content, tile);
        content.gameObject.AddComponent<CanvasGroup>();
        if (season.GameLogo && page._videoPlayer is { } gameLogo)
        {
            var rect = gameLogo.transform.Cast<RectTransform>();
            rect.SetParent(content, false);
            SeasonPageParts.Put(rect, 0, -20, 560, 150);
        }
        else
        {
            AddHeading(page, content, season);
        }

        var edge = new GameObject("Edge").AddComponent<Image>();
        edge.color = page._title.color;
        edge.raycastTarget = false;
        SeasonPageParts.Fill(edge.rectTransform, tile);
        edge.rectTransform.anchorMax = new Vector2(1, 0);
        edge.rectTransform.offsetMax = new Vector2(0, 4);
        var counts = Words.Say("{0} common and {1} personal modifiers", season.Common, season.Personal);
        SeasonPageParts.Text(page._perkTemplate, content, counts, 16, Grey, TextAlignmentOptions.Bottom, 0, 18);

        var button = CommonToggles.Box(tile, CheckboxTemplate(page));
        button.onClick.AddListener((Action)(() =>
        {
            if (!Choice.Now.Seasons.Remove(season.Id)) Choice.Now.Seasons.Add(season.Id);
            Refresh();
        }));
        Tiles[season.Id] = tile;
    }

    /// <summary>For seasons without a logo in the game: the number, a logo or the name, and the description.</summary>
    private static void AddHeading(SeasonalCommonPerksState page, RectTransform content, Season season)
    {
        var kind = season.Number is { } number ? Words.Say("SEASON {0}", number) : Words.Say("CUSTOM SEASON");
        var above = SeasonPageParts.Text(page._perkTemplate, content, kind, 20, Color.white, TextAlignmentOptions.Center, 0, 62);
        above.characterSpacing = 20;

        if (season.Logo is not null)
        {
            Logos.Add((SeasonPageParts.Logo(page, content, 560, 100, -56), season.Logo));
        }
        else
        {
            var name = SeasonPageParts.Text(page._perkTemplate, content, season.Name.ToUpperInvariant(), 52, Color.white, TextAlignmentOptions.Center, 40, 10);
            name.characterSpacing = 6;
            name.enableAutoSizing = true;
            name.fontSizeMin = 20;
            name.fontSizeMax = 52;
            name.enableWordWrapping = false;
        }

        if (season.Description is { } description)
            SeasonPageParts.Text(page._perkTemplate, content, Words.Find($"{season.Id} description") ?? description, 16, page._title.color, TextAlignmentOptions.Bottom, 24, 44);
    }

    private static void AddAddOns(SeasonalCommonPerksState page, RectTransform box, List<(string Name, int Count)> addOns, float y)
    {
        var strip = SeasonPageParts.Card(page._perkTemplate, box, Middle, y, Width * 2 + Gap, 70);
        var names = string.Join(", ", addOns.Select(a => $"{a.Name} ({a.Count})"));
        SeasonPageParts.Text(page._perkTemplate, strip, Words.Say("ADD-ONS"), 18, page._title.color, TextAlignmentOptions.MidlineLeft, 24, 0);
        SeasonPageParts.Text(page._perkTemplate, strip, names, 16, Grey, TextAlignmentOptions.MidlineLeft, 150, 0);
        SeasonPageParts.Text(page._perkTemplate, strip, Words.Say("Always available"), 16, Grey, TextAlignmentOptions.MidlineRight, 24, 0);
    }

    private static SeasonalPersonalPerkView? CheckboxTemplate(SeasonalCommonPerksState page) =>
        page.GetComponentInParent<EftAccountSideSelectionScreen>(true)?._seasonalPersonalPerksState?._perkTemplate;

    public static void ShowLogos(IImageLoader loader)
    {
        foreach (var (view, url) in Logos) view.Show(url, loader);
    }

    /// <summary>Shows what's chosen. The other tiles are only a little faded until there's a choice.</summary>
    public static void Refresh()
    {
        var chosen = Choice.Now.Chosen;
        var fadedContent = chosen.Count == 0 ? 0.8f : 0.35f;
        var fadedBackground = chosen.Count == 0 ? 0.8f : 0.4f;
        foreach (var (id, tile) in Tiles)
        {
            var on = Choice.Now.Seasons.Contains(id);
            CommonToggles.Check(tile, on);
            tile.Find("Content").GetComponent<CanvasGroup>().alpha = on ? 1 : fadedContent;
            tile.Find("Edge").gameObject.SetActive(on);
            UiHelpers.SetAlpha(tile.Find("Background").gameObject, on ? 1 : fadedBackground);
        }
        if (_status is null) return;
        _status.text = chosen.Count switch
        {
            0 => Words.Say("No season selected."),
            1 => Words.Say("{0}, with its own values.", chosen[0].Name),
            _ => Words.Say("Mixed. Where a modifier differs between seasons, you choose which one you want."),
        };
    }
}
