using EFT.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>
/// The page that asks which seasons to use, before the Common Modifiers page. It's a copy of that page with other things on it,
/// so the game opens, fades and closes it like its own.
/// </summary>
internal static class SeasonPage
{
    private const string PageName = "SeasonalCharacterSeasons";
    private const float Width = 780, Height = 230, Gap = 30, Top = 40, Middle = 5;
    private static readonly Color Grey = new(0.584f, 0.62f, 0.639f);

    /// <summary>The patch the page needs is in place.</summary>
    public static bool Ready;

    private static EftAccountSideSelectionScreen? _screen;
    private static TextMeshProUGUI? _status;
    private static readonly Dictionary<string, RectTransform> Tiles = [];
    private static readonly List<(NetworkImageView View, string Url)> Logos = [];

    /// <summary>A new character starts with the game's newest season. If the page can't be shown, that's the first one, since the server half takes that.</summary>
    public static void Reset() => Choice.Now = new((Ready ? SeasonList.All.LastOrDefault(s => s.Number is not null) : SeasonList.All.FirstOrDefault()) is { } season ? [season.Id] : []);

    /// <summary>Puts the page in the list the screen has just made. Next and Back go through that list.</summary>
    public static void Add(SideSelectionState first)
    {
        var screen = first.GetComponentInParent<EftAccountSideSelectionScreen>(true);
        var common = screen?._seasonalCommonPerksState;
        if (screen is null || common is null || SeasonList.All.Count == 0) return;
        var at = screen._registeredStates.IndexOf(common);
        if (at < 0) return; // no modifier pages this time
        var page = common.transform.parent.Find(PageName)?.GetComponent<SeasonalCommonPerksState>() ?? Build(common);
        screen._registeredStates.Insert(at, page);
        screen.UI.AddDisposable<EftScreenState>(page);
        _screen = screen;
        Refresh();
    }

    public static string Title(List<Season> seasons) => string.Join(" + ", seasons.Select(s => s.Name.ToUpperInvariant()));

    public static bool Is(SeasonalCommonPerksState page) => page.name == PageName;

    private static SeasonalCommonPerksState Build(SeasonalCommonPerksState common)
    {
        var page = UnityEngine.Object.Instantiate(common.gameObject, common.transform.parent, false).GetComponent<SeasonalCommonPerksState>();
        page.name = PageName;
        page.transform.SetSiblingIndex(common.transform.GetSiblingIndex());
        var box = page._perksContainer.Cast<RectTransform>();
        for (var i = box.childCount - 1; i >= 0; i--)
            if (box.GetChild(i) != page._perkTemplate.transform) UnityEngine.Object.Destroy(box.GetChild(i).gameObject);
        foreach (var layout in new Behaviour?[] { box.GetComponent<LayoutGroup>(), box.GetComponent<ContentSizeFitter>() }) if (layout is not null) layout.enabled = false;

        page._title.text = "CHOOSE A SEASON";
        page._description.text = "Pick one to play it as it was, or several to mix them.";
        Tiles.Clear();
        Logos.Clear();
        var seasons = SeasonList.All;
        var rows = (seasons.Count + 1) / 2;
        for (var i = 0; i < seasons.Count; i++)
        {
            var alone = i == seasons.Count - 1 && i % 2 == 0;
            Tile(page, box, seasons[i], Middle + (alone ? 0 : i % 2 == 0 ? -(Width + Gap) / 2 : (Width + Gap) / 2), -Top - (i / 2) * (Height + Gap));
        }
        var y = -Top - rows * (Height + Gap);
        if (SeasonList.AddOns is { Count: > 0 } addOns)
        {
            var strip = Card(page, box, Middle, y, Width * 2 + Gap, 70);
            Text(page, strip, "ADD-ONS", 18, page._title.color, TextAlignmentOptions.MidlineLeft, 24, 0);
            Text(page, strip, string.Join(", ", addOns.Select(a => $"{a.Name} ({a.Count})")), 16, Grey, TextAlignmentOptions.MidlineLeft, 150, 0);
            Text(page, strip, "Always available", 16, Grey, TextAlignmentOptions.MidlineRight, 24, 0);
            y -= 100;
        }
        // Above the tiles and not below, where it would scroll out of sight with many seasons.
        _status = Text(page, page.transform.Cast<RectTransform>(), "", 16, page._title.color, TextAlignmentOptions.Top, 0, 0);
        _status.fontSize = 20;
        Put(_status.rectTransform, 0, -165, Width * 2, 40);
        box.sizeDelta = new Vector2(box.sizeDelta.x, -y);
        return page;
    }

    private static void Tile(SeasonalCommonPerksState page, RectTransform box, Season season, float x, float y)
    {
        var tile = Card(page, box, x, y, Width, Height);
        var content = new GameObject("Content").AddComponent<RectTransform>();
        Fill(content, tile);
        content.gameObject.AddComponent<CanvasGroup>();
        if (season.GameLogo && page._videoPlayer is { } logo)
        {
            var rect = logo.transform.Cast<RectTransform>();
            rect.SetParent(content, false);
            Put(rect, 0, -20, 560, 150);
        }
        else
        {
            var above = Text(page, content, season.Number is { } number ? $"SEASON {number}" : "CUSTOM SEASON", 20, Color.white, TextAlignmentOptions.Center, 0, 62);
            above.characterSpacing = 20;
            if (season.Logo is not null) Logos.Add((Logo(page, content, 560, 100, -56), season.Logo));
            else
            {
                var name = Text(page, content, season.Name.ToUpperInvariant(), 52, Color.white, TextAlignmentOptions.Center, 40, 10);
                name.characterSpacing = 6;
                (name.enableAutoSizing, name.fontSizeMin, name.fontSizeMax, name.enableWordWrapping) = (true, 20, 52, false);
            }
            if (season.Description is { } about) Text(page, content, about, 16, page._title.color, TextAlignmentOptions.Bottom, 24, 44);
        }
        var edge = new GameObject("Edge").AddComponent<Image>();
        (edge.color, edge.raycastTarget) = (page._title.color, false);
        Fill(edge.rectTransform, tile);
        (edge.rectTransform.anchorMax, edge.rectTransform.offsetMax) = (new Vector2(1, 0), new Vector2(0, 4));
        Text(page, content, $"{season.Common} common and {season.Personal} personal modifiers", 16, Grey, TextAlignmentOptions.Bottom, 0, 18);

        var button = CommonToggles.Box(tile, Template(page));
        button.onClick.AddListener((Action)(() =>
        {
            if (!Choice.Now.Seasons.Remove(season.Id)) Choice.Now.Seasons.Add(season.Id);
            Refresh();
        }));
        Tiles[season.Id] = tile;
    }

    private static SeasonalPersonalPerkView? Template(SeasonalCommonPerksState page) =>
        page.GetComponentInParent<EftAccountSideSelectionScreen>(true)?._seasonalPersonalPerksState?._perkTemplate;

    /// <summary>An empty card with the look of the modifier cards.</summary>
    private static RectTransform Card(SeasonalCommonPerksState page, RectTransform box, float x, float y, float width, float height)
    {
        var card = UnityEngine.Object.Instantiate(page._perkTemplate.gameObject, box, false);
        card.name = "SeasonalCharacterCard";
        UnityEngine.Object.DestroyImmediate(card.GetComponent<SeasonalCommonPerkView>());
        UnityEngine.Object.DestroyImmediate(card.GetComponent<ContentSizeFitter>());
        UnityEngine.Object.DestroyImmediate(card.GetComponent<HorizontalLayoutGroup>());
        foreach (var part in new[] { "Icon", "Info" }) if (card.transform.Find(part) is { } old) UnityEngine.Object.DestroyImmediate(old.gameObject);
        var rect = card.GetComponent<RectTransform>();
        Put(rect, x, y, width, height);
        if (card.transform.Find("Background") is { } back) Fill(back.Cast<RectTransform>(), rect);
        card.SetActive(true);
        return rect;
    }

    private static TextMeshProUGUI Text(SeasonalCommonPerksState page, RectTransform parent, string text, float size, Color color, TextAlignmentOptions align, float side, float up)
    {
        var made = UnityEngine.Object.Instantiate((size > 16 ? page._perkTemplate._name : page._perkTemplate._description).gameObject).GetComponent<TextMeshProUGUI>();
        Fill(made.rectTransform, parent);
        (made.rectTransform.offsetMin, made.rectTransform.offsetMax) = (new Vector2(side, up), new Vector2(-side, align == TextAlignmentOptions.Center ? up : 0));
        (made.enableAutoSizing, made.fontSize, made.color, made.alignment, made.raycastTarget, made.text) = (false, size, color, align, false, text);
        return made;
    }

    /// <summary>A picture that keeps its shape.</summary>
    public static NetworkImageView Logo(SeasonalCommonPerksState page, RectTransform parent, float width, float height, float y)
    {
        var view = UnityEngine.Object.Instantiate(page._perkTemplate._icon.gameObject, parent, false).GetComponent<NetworkImageView>();
        Put(view.GetComponent<RectTransform>(), 0, y, width, height);
        view._image.preserveAspect = true;
        view._image.raycastTarget = false;
        return view;
    }

    /// <summary>The page is about to open. The game only has something to load pictures with once all pages are set up.</summary>
    public static void Opens()
    {
        if (_screen?._seasonalCommonPerksState._imageLoader is not { } loader) return;
        foreach (var (view, url) in Logos) view.Show(url, loader);
    }

    private static void Put(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1);
        (rect.sizeDelta, rect.anchoredPosition) = (new Vector2(width, height), new Vector2(x, y));
    }

    private static void Fill(RectTransform rect, RectTransform parent)
    {
        rect.SetParent(parent, false);
        (rect.anchorMin, rect.anchorMax, rect.offsetMin, rect.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
    }

    private static void Refresh()
    {
        foreach (var (id, tile) in Tiles)
        {
            var on = Choice.Now.Seasons.Contains(id);
            CommonToggles.Check(tile, on);
            tile.Find("Content").GetComponent<CanvasGroup>().alpha = on ? 1 : 0.35f;
            tile.Find("Edge").gameObject.SetActive(on);
            var back = tile.Find("Background");
            (back.GetComponent<CanvasGroup>() ?? back.gameObject.AddComponent<CanvasGroup>()).alpha = on ? 1 : 0.4f;
        }
        if (_status is not null) _status.text = Choice.Now.Chosen.Count switch
        {
            0 => "No season: an ordinary character." + (SeasonList.AddOns.Count > 0 ? " Only add-on modifiers can be picked." : ""),
            1 => $"{Choice.Now.Chosen[0].Name}, with its own values.",
            _ => "Mixed. Where a modifier differs between seasons, you choose which one you want.",
        };

        // Without a season there may be nothing on this page, and then it's left out.
        if (_screen?._registeredStates is not { } pages) return;
        var (common, personal) = (_screen._seasonalCommonPerksState, _screen._seasonalPersonalPerksState);
        var (there, wanted) = (pages.Contains(common), SeasonList.Common.Any(Choice.Now.Has));
        if (!wanted && there) pages.Remove(common);
        else if (wanted && !there) pages.Insert(pages.IndexOf(personal), common);
    }
}

[HarmonyPatch(typeof(SeasonalCommonPerksState), nameof(SeasonalCommonPerksState.RefreshTextsAndViews))]
internal static class SeasonPagePatch
{
    // The copy has no modifiers to show.
    private static bool Prefix(SeasonalCommonPerksState __instance)
    {
        if (!SeasonPage.Is(__instance)) return true;
        SeasonPage.Opens();
        return false;
    }
}
