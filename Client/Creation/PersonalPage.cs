using EFT;
using EFT.SeasonalPerks;
using EFT.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace SeasonalCharacter;

/// <summary>
/// Makes the Personal Modifiers page show the chosen seasons. The game makes a card for every modifier there is, and this hides
/// the others.
/// </summary>
[HarmonyPatch(typeof(SeasonalPersonalPerksState), nameof(SeasonalPersonalPerksState.RefreshViews))]
internal static class PersonalPagePatch
{
    private const string EmptyName = "SeasonalCharacterEmpty";

    private static void Postfix(SeasonalPersonalPerksState __instance)
    {
        if (SeasonList.None is null) return; // an older server half
        var perks = Perks(__instance);
        ShowEmpty(__instance, !perks.Keys.Any(Choice.Now.Shows));
        if (SeasonList.All.Count == 0) return;
        // What's picked stays the version that counts, also when another season is added later.
        foreach (var perk in __instance._selectedPerks) Choice.Now.Pick(perk.Id.ToString());
        ShowCards(__instance, perks);
    }

    private static void ShowCards(SeasonalPersonalPerksState page, Dictionary<string, PersonalPerk> perks)
    {
        var cards = new Dictionary<string, Transform>();
        foreach (var (id, perk) in perks)
        {
            if (!page._perkViewIndex.TryGetValue(perk.Template, out var card) || card is null) continue;
            cards[id] = card.transform;
            var shows = Choice.Now.Shows(id);
            card.gameObject.SetActive(shows);
            if (shows) CardExtras.Versions(card.transform, id, card._name, Points, to => Switch(page, id, to));
        }
        Choice.Sort([.. perks.Keys], cards);

        string? Points(string id) => perks.TryGetValue(id, out var perk) ? $"{perk.Points:+0;-0}" : null;
    }

    /// <summary>Whether the page would show anything. If it doesn't know its modifiers yet, it says so itself.</summary>
    public static bool HasAny(SeasonalPersonalPerksState page) => page._allPerks is null || Perks(page).Keys.Any(Choice.Now.Shows);

    /// <summary>Without a season and add-ons there's nothing on the page, which would look broken without a word about it.</summary>
    private static void ShowEmpty(SeasonalPersonalPerksState page, bool empty)
    {
        var text = page.transform.Find(EmptyName)?.GetComponent<TextMeshProUGUI>();
        if (text is null)
        {
            if (!empty) return;
            text = AddEmptyText(page);
        }
        text.text = Words.Say("There are no modifiers to choose from. Continue without any, or go back and choose a season.");
        text.gameObject.SetActive(empty);
    }

    private static TextMeshProUGUI AddEmptyText(SeasonalPersonalPerksState page)
    {
        var text = UnityEngine.Object.Instantiate(page._description.gameObject, page.transform, false).GetComponent<TextMeshProUGUI>();
        text.name = EmptyName;
        var rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(1200, 80);
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 24;
        text.raycastTarget = false;
        return text;
    }

    private static Dictionary<string, PersonalPerk> Perks(SeasonalPersonalPerksState page)
    {
        var perks = new Dictionary<string, PersonalPerk>();
        foreach (var perk in new Il2CppList.List<PersonalPerk>(page._allPerks)) perks[perk.Id.ToString()] = perk;
        return perks;
    }

    /// <summary>Another version of a modifier was clicked. If the old one was picked, the new one takes its place.</summary>
    private static void Switch(SeasonalPersonalPerksState page, string from, string to)
    {
        if (from == to) return;
        PersonalPerk? oldPick = null;
        foreach (var selected in page._selectedPerks)
        {
            if (selected.Id.ToString() == from) oldPick = selected;
        }
        Choice.Now.Pick(to);
        if (oldPick is null)
        {
            page.RefreshViews();
            return;
        }
        page.TogglePerkSelection(oldPick);
        var newPick = Perks(page)[to];
        // The seasons can differ in what goes together, so the other version may not fit with the rest.
        if (page._perkViewIndex.TryGetValue(newPick.Template, out var card) && card._status != SeasonalPersonalPerkView.ESelectionStatus.Locked)
            page.TogglePerkSelection(newPick);
    }
}

/// <summary>The page opens with what was picked before going back. Some of that may be from a season that isn't chosen any more.</summary>
[HarmonyPatch(typeof(SeasonalPersonalPerksState), nameof(SeasonalPersonalPerksState.ShowState))]
internal static class PersonalPageOpens
{
    private static void Prefix(SeasonalPersonalPerksState __instance) => DropOthers(__instance);

    public static void DropOthers(SeasonalPersonalPerksState page)
    {
        if (SeasonList.All.Count == 0 || page._profileData?.SelectedPerkIds is not { } picks) return;
        var dropped = new List<MongoID>();
        foreach (var id in picks)
        {
            if (!Choice.Now.Shows(id.ToString())) dropped.Add(id);
        }
        foreach (var id in dropped) picks.Remove(id);
    }
}
