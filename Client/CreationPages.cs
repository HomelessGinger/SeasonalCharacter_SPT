using EFT;
using EFT.SeasonalPerks;
using EFT.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>Makes the Personal Modifiers page show the chosen seasons. The game makes a card for every modifier there is, and this hides the others.</summary>
[HarmonyPatch(typeof(SeasonalPersonalPerksState), nameof(SeasonalPersonalPerksState.RefreshViews))]
internal static class PersonalPagePatch
{
    private static void Postfix(SeasonalPersonalPerksState __instance)
    {
        if (SeasonList.All.Count == 0) return;
        var perks = Perks(__instance);
        // What's picked stays the version that counts, also when another season is added later.
        foreach (var p in __instance._selectedPerks) Choice.Now.Pick(p.Id.ToString());
        var cards = new Dictionary<string, Transform>();
        foreach (var (id, perk) in perks)
        {
            if (!__instance._perkViewIndex.TryGetValue(perk.Template, out var card) || card is null) continue;
            cards[id] = card.transform;
            var shows = Choice.Now.Shows(id);
            card.gameObject.SetActive(shows);
            if (shows) CardExtras.Versions(card.transform, id, card._name, x => perks.TryGetValue(x, out var p) ? $"{p.Points:+0;-0}" : null, to => Switch(__instance, id, to));
        }
        Choice.Sort([.. perks.Keys], cards);
    }

    private static Dictionary<string, PersonalPerk> Perks(SeasonalPersonalPerksState page)
    {
        var perks = new Dictionary<string, PersonalPerk>();
        foreach (var p in new Il2CppSystem.Collections.Generic.List<PersonalPerk>(page._allPerks)) perks[p.Id.ToString()] = p;
        return perks;
    }

    private static void Switch(SeasonalPersonalPerksState page, string from, string to)
    {
        if (from == to) return;
        PersonalPerk? had = null;
        foreach (var p in page._selectedPerks) if (p.Id.ToString() == from) had = p;
        Choice.Now.Pick(to);
        if (had is null) { page.RefreshViews(); return; }
        page.TogglePerkSelection(had);
        var perk = Perks(page)[to];
        // The seasons can differ in what goes together, so the other version may not fit with the rest.
        if (page._perkViewIndex.TryGetValue(perk.Template, out var card) && card._status != SeasonalPersonalPerkView.ESelectionStatus.Locked) page.TogglePerkSelection(perk);
    }
}

/// <summary>The page opens with what was picked before going back. Some of that may be from a season that isn't chosen any more.</summary>
[HarmonyPatch(typeof(SeasonalPersonalPerksState), nameof(SeasonalPersonalPerksState.ShowState))]
internal static class PersonalPageOpens
{
    private static void Prefix(SeasonalPersonalPerksState __instance)
    {
        if (SeasonList.All.Count == 0 || __instance._profileData?.SelectedPerkIds is not { } picked) return;
        var gone = new List<MongoID>();
        foreach (var id in picked) if (!Choice.Now.Shows(id.ToString())) gone.Add(id);
        foreach (var id in gone) picked.Remove(id);
    }
}

/// <summary>The Common Modifiers page has the first season's logo, which is only right for that season.</summary>
internal static class CommonPageTitle
{
    private const string Name = "SeasonalCharacterTitle";

    public static void Show(SeasonalCommonPerksState page)
    {
        if (page._videoPlayer is not { } logo || SeasonList.All.Count == 0) return;
        var chosen = Choice.Now.Chosen;
        var own = chosen.Count == 1 && chosen[0].GameLogo;
        // Only made clear: the page starts and stops the video, which has to be there for that.
        (logo.gameObject.GetComponent<CanvasGroup>() ?? logo.gameObject.AddComponent<CanvasGroup>()).alpha = own ? 1 : 0;
        var title = page.transform.Find(Name)?.GetComponent<TextMeshProUGUI>();
        if (title is null)
        {
            title = UnityEngine.Object.Instantiate(page._title.gameObject, page.transform, false).GetComponent<TextMeshProUGUI>();
            title.name = Name;
            var (rect, at) = (title.rectTransform, logo.transform.Cast<RectTransform>());
            (rect.anchorMin, rect.anchorMax, rect.pivot) = (at.anchorMin, at.anchorMax, at.pivot);
            (rect.anchoredPosition, rect.sizeDelta) = (at.anchoredPosition, at.sizeDelta);
            (title.enableAutoSizing, title.enableWordWrapping, title.fontSize, title.alignment, title.characterSpacing) = (false, false, 52, TextAlignmentOptions.Center, 6);
        }
        var picture = page.transform.Find(Name + "Logo")?.GetComponent<NetworkImageView>();
        var url = chosen.Count == 1 ? chosen[0].Logo : null;
        if (url is not null && page._imageLoader is { } loader)
        {
            if (picture is null)
            {
                picture = SeasonPage.Logo(page, page.transform.Cast<RectTransform>(), 700, 140, -145);
                picture.name = Name + "Logo";
            }
            picture.gameObject.SetActive(true);
            picture.Show(url, loader);
        }
        else picture?.gameObject.SetActive(false);
        title.gameObject.SetActive(!own && url is null);
        title.text = chosen.Count == 0 ? "ADD-ONS" : SeasonPage.Title(chosen);
    }
}

/// <summary>The Modifiers tab has the first season's logo in the corner. Characters of other seasons get the name of theirs there.</summary>
internal static class TabLogo
{
    private const string Name = "SeasonalCharacterSeason";

    public static void Show(SeasonalPerksList list)
    {
        if (SeasonList.All.Count == 0 || list.transform.Find("SeasonLogo") is not { } logo) return;
        var chosen = Choice.Now.Chosen;
        var own = chosen.Count == 1 && chosen[0].GameLogo;
        (logo.GetComponent<CanvasGroup>() ?? logo.gameObject.AddComponent<CanvasGroup>()).alpha = own ? 1 : 0;
        var text = list.transform.Find(Name)?.GetComponent<TextMeshProUGUI>();
        if (text is null)
        {
            text = UnityEngine.Object.Instantiate(list._commonPerkTemplate._name.gameObject, list.transform, false).GetComponent<TextMeshProUGUI>();
            text.name = Name;
            (text.GetComponent<UnityEngine.UI.LayoutElement>() ?? text.gameObject.AddComponent<UnityEngine.UI.LayoutElement>()).ignoreLayout = true;
            var (rect, at) = (text.rectTransform, logo.Cast<RectTransform>());
            (rect.anchorMin, rect.anchorMax, rect.pivot) = (at.anchorMin, at.anchorMax, at.pivot);
            (rect.anchoredPosition, rect.sizeDelta) = (at.anchoredPosition, at.sizeDelta);
            (text.enableAutoSizing, text.fontSizeMin, text.fontSizeMax, text.enableWordWrapping, text.alignment, text.raycastTarget) = (true, 12, 20, true, TextAlignmentOptions.Center, false);
        }
        text.gameObject.SetActive(!own);
        text.text = chosen.Count == 1 ? chosen[0].Name : string.Join(" + ", chosen.Select(s => s.Tag));
    }
}
