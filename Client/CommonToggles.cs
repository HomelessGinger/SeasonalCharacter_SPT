using EFT;
using EFT.SeasonalPerks;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>
/// Lets each season-wide modifier be switched off. The game only shows them as a list, so this adds the checkbox from the
/// personal modifiers to a card and makes the card clickable.
/// </summary>
internal static class CommonToggles
{
    /// <summary>The ones switched off for the character being created.</summary>
    public static readonly HashSet<string> Off = [];

    private const string BoxName = "SeasonalCharacterCheckbox";
    private sealed record Card(string Id, Func<string, bool>? IsOn, Action<string>? Toggle);
    private static readonly Dictionary<int, Card> Cards = []; // the game reuses cards for other modifiers

    public static string? IdOf(SeasonalCommonPerkView card) => Cards.GetValueOrDefault(card.GetInstanceID())?.Id;

    /// <summary>A card is about to show this modifier, without a checkbox until Attach adds one.</summary>
    public static void Shown(SeasonalCommonPerkView card, string id)
    {
        Cards[card.GetInstanceID()] = new(id, null, null);
        card.transform.Find(BoxName)?.gameObject.SetActive(false);
        Fade(card, false);
        CardExtras.Tag(card._name, id);
        CardExtras.Versions(card.transform, id, card._name, _ => null, null);
        if (card.GetComponentInParent<SeasonalCommonPerksState>(true) is not { } page) return; // on the Modifiers tab, where only editing changes anything
        card.gameObject.SetActive(Choice.Now.Shows(id));
        Attach(card, id, card.GetComponentInParent<EftAccountSideSelectionScreen>(true)?._seasonalPersonalPerksState?._perkTemplate,
            x => !Off.Contains(x) || Choice.Now.Requires(x), Choice.Now.Requires(id) ? null : x => { if (!Off.Remove(x)) Off.Add(x); });
        CardExtras.Versions(card.transform, id, card._name, _ => null, to =>
        {
            if (to == id) return;
            Choice.Now.Pick(to);
            if (Off.Remove(id)) Off.Add(to);
            page.RefreshTextsAndViews();
        });
    }

    /// <summary>What the server half leaves out: the ones switched off, and the versions of the others that weren't picked.</summary>
    public static IEnumerable<string> LeftOut() => SeasonList.All.Count == 0 ? Off : SeasonList.Common.Where(id => Choice.Now.Has(id) && (Off.Contains(id) && !Choice.Now.Requires(id) || !Choice.Now.Shows(id)));

    public static void Sort(SeasonalCommonPerksState page)
    {
        var (order, cards) = (new List<string>(), new Dictionary<string, Transform>());
        foreach (var card in page._perkViews)
            if (IdOf(card) is { } id) { order.Add(id); cards[id] = card.transform; }
        Choice.Sort(order, cards);
    }

    /// <param name="template">Where the checkbox is copied from.</param>
    /// <param name="toggle">What a click does, or null if this one can't be changed.</param>
    public static void Attach(SeasonalCommonPerkView card, string id, SeasonalPersonalPerkView? template, Func<string, bool> isOn, Action<string>? toggle)
    {
        Cards[card.GetInstanceID()] = new(id, isOn, toggle);
        if (card.transform.Find(BoxName) is null) Build(card, template);
        Refresh(card);
    }

    private static void Build(SeasonalCommonPerkView card, SeasonalPersonalPerkView? template)
    {
        var key = card.GetInstanceID();
        Box(card.transform, template).onClick.AddListener((Action)(() =>
        {
            Cards[key].Toggle?.Invoke(Cards[key].Id);
            Refresh(card);
        }));
    }

    /// <summary>Adds a checkbox to a card and makes the whole card clickable.</summary>
    public static Button Box(Transform card, SeasonalPersonalPerkView? template)
    {
        var box = new GameObject(BoxName).AddComponent<RectTransform>();
        box.SetParent(card, false);
        (box.anchorMin, box.anchorMax, box.offsetMin, box.offsetMax) = (Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        box.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        // Clear and on top of the card, so the whole card takes the click.
        var surface = box.gameObject.AddComponent<Image>();
        surface.color = Color.clear;
        if (template is not null)
        {
            Copy(template._selectedStatusObject, box, "On");
            Copy(template._notSelectedStatusObject, box, "Off");
        }
        var button = box.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        return button;
    }

    public static void Check(Transform card, bool on)
    {
        card.Find($"{BoxName}/On")?.gameObject.SetActive(on);
        card.Find($"{BoxName}/Off")?.gameObject.SetActive(!on);
    }

    private static void Copy(GameObject source, RectTransform parent, string name)
    {
        var copy = UnityEngine.Object.Instantiate(source, parent, false);
        copy.name = name;
        var rect = copy.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = new Vector2(-8, -8);
        foreach (var graphic in copy.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
    }

    private static void Refresh(SeasonalCommonPerkView card)
    {
        if (Cards[card.GetInstanceID()] is not { IsOn: { } isOn } shown) return;
        var on = isOn(shown.Id);
        card.transform.Find(BoxName)?.gameObject.SetActive(true);
        card.transform.Find($"{BoxName}/On")?.gameObject.SetActive(on && shown.Toggle is not null);
        card.transform.Find($"{BoxName}/Off")?.gameObject.SetActive(!on);
        Fade(card, !on);
    }

    private static void Fade(SeasonalCommonPerkView card, bool faded)
    {
        foreach (var part in new Component[] { card._icon, card._name, card._description })
        {
            var group = part.gameObject.GetComponent<CanvasGroup>() ?? part.gameObject.AddComponent<CanvasGroup>();
            group.alpha = faded ? 0.35f : 1f;
        }
    }
}

[HarmonyPatch(typeof(SeasonalCommonPerkView), nameof(SeasonalCommonPerkView.Show))]
internal static class CommonCardPatch
{
    private static void Postfix(SeasonalCommonPerkView __instance, CommonPerk perk)
    {
        PermanentPatch.Mark(__instance._description, perk.Id.ToString());
        CommonToggles.Shown(__instance, perk.Id.ToString());
    }
}

[HarmonyPatch(typeof(SeasonalCommonPerksState), nameof(SeasonalCommonPerksState.RefreshTextsAndViews))]
internal static class CommonTextPatch
{
    // The original says these can't be changed.
    private static void Postfix(SeasonalCommonPerksState __instance)
    {
        if (SeasonPage.Is(__instance)) return;
        __instance._description.text = (Choice.Now.Seasons.Count switch { 0 => "Rules from add-ons. ", 1 => "The season's rules. ", _ => "The seasons' rules. " }) + (SeasonList.Common.Any(id => Choice.Now.Shows(id) && Choice.Now.Requires(id)) ? "Click one with a checkbox to switch it off for this character. " : "Click one to switch it off for this character. ")
            + (ServerInfo.CanEdit ? "You can change this later in Character > Skills > Modifiers." : "This can't be changed later.");
        CommonPageTitle.Show(__instance);
        CommonToggles.Sort(__instance);
    }
}
