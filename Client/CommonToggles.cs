using EFT;
using EFT.SeasonalPerks;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>
/// Lets each season-wide modifier be switched off while creating a character. The game only shows them as a list, so this adds
/// the checkbox from the personal modifiers page to every card and makes the card clickable.
/// </summary>
internal static class CommonToggles
{
    /// <summary>The ones switched off for the character being created.</summary>
    public static readonly HashSet<string> Off = [];

    private const string BoxName = "SeasonalCharacterCheckbox";
    private static readonly Dictionary<int, string> Shown = []; // card → the modifier it shows at the moment; the game reuses cards

    public static void Attach(SeasonalCommonPerkView card, string id)
    {
        if (card.GetComponentInParent<SeasonalCommonPerksState>(true) is null) return; // the same card is used on the Skills screen, where nothing can change
        var key = card.GetInstanceID();
        Shown[key] = id;
        if (card.transform.Find(BoxName) is null) Build(card, key);
        Refresh(card, id);
    }

    private static void Build(SeasonalCommonPerkView card, int key)
    {
        var template = card.GetComponentInParent<EftAccountSideSelectionScreen>(true)?._seasonalPersonalPerksState?._perkTemplate;
        var box = new GameObject(BoxName).AddComponent<RectTransform>();
        box.SetParent(card.transform, false);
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
        button.onClick.AddListener((Action)(() =>
        {
            var id = Shown[key];
            if (!Off.Remove(id)) Off.Add(id);
            Refresh(card, id);
        }));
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

    private static void Refresh(SeasonalCommonPerkView card, string id)
    {
        var on = !Off.Contains(id);
        card.transform.Find($"{BoxName}/On")?.gameObject.SetActive(on);
        card.transform.Find($"{BoxName}/Off")?.gameObject.SetActive(!on);
        foreach (var part in new Component[] { card._icon, card._name, card._description })
        {
            var group = part.gameObject.GetComponent<CanvasGroup>() ?? part.gameObject.AddComponent<CanvasGroup>();
            group.alpha = on ? 1f : 0.35f;
        }
    }
}

[HarmonyPatch(typeof(SeasonalCommonPerkView), nameof(SeasonalCommonPerkView.Show))]
internal static class CommonCardPatch
{
    private static void Postfix(SeasonalCommonPerkView __instance, CommonPerk perk) => CommonToggles.Attach(__instance, perk.Id.ToString());
}

[HarmonyPatch(typeof(SeasonalCommonPerksState), nameof(SeasonalCommonPerksState.RefreshTextsAndViews))]
internal static class CommonTextPatch
{
    // The original says these can't be changed.
    private static void Postfix(SeasonalCommonPerksState __instance) => __instance._description.text = "The season's rules. Click one to switch it off for this character. This can't be changed later.";
}
