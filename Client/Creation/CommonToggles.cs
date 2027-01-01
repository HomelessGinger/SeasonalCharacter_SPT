using EFT.UI;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>
/// Lets each season-wide modifier be switched off. The game only shows them as a list, so this adds the checkbox from the
/// personal modifiers to a card and makes the card clickable.
/// </summary>
internal static class CommonToggles
{
    private const string BoxName = "SeasonalCharacterCheckbox";

    /// <summary>The modifier a card shows. IsOn is null without a checkbox, Toggle if it can't be changed.</summary>
    private sealed record Card(string Id, Func<string, bool>? IsOn, Action<string>? Toggle);

    /// <summary>By the card's instance ID. The game reuses cards for other modifiers.</summary>
    private static readonly Dictionary<int, Card> Cards = [];

    /// <summary>
    /// The ones switched off for the character being created. A modifier's versions share one entry (see Choice.Place), so it
    /// stays off when the seasons change.
    /// </summary>
    public static readonly HashSet<string> Off = [];

    public static string? IdOf(SeasonalCommonPerkView card) => Cards.GetValueOrDefault(card.GetInstanceID())?.Id;

    /// <summary>A card is about to show this modifier, without a checkbox until Attach adds one.</summary>
    public static void Shown(SeasonalCommonPerkView card, string id)
    {
        Cards[card.GetInstanceID()] = new(id, null, null);
        card.transform.Find(BoxName)?.gameObject.SetActive(false);
        Fade(card, false);
        CardExtras.Tag(card._name, id);
        CardExtras.HideVersions(card.transform);

        // On the Modifiers tab only editing changes anything.
        if (card.GetComponentInParent<SeasonalCommonPerksState>(true) is { } page) ShowInCreation(card, id, page);
    }

    private static void ShowInCreation(SeasonalCommonPerkView card, string id, SeasonalCommonPerksState page)
    {
        card.gameObject.SetActive(Choice.Now.Shows(id));
        var template = card.GetComponentInParent<EftAccountSideSelectionScreen>(true)?._seasonalPersonalPerksState?._perkTemplate;
        Attach(card, id, template, x => !IsSwitchedOff(x), Choice.Now.Requires(id) ? null : SwitchOnOrOff);
        CardExtras.Versions(card.transform, id, card._name, null, to =>
        {
            if (to == id) return;
            Choice.Now.Pick(to);
            page.RefreshTextsAndViews();
        });
    }

    private static bool IsSwitchedOff(string id) => Off.Contains(Choice.Place(id)) && !Choice.Now.Requires(id);

    private static void SwitchOnOrOff(string id)
    {
        var on = IsSwitchedOff(id);
        var places = Links.With(id, on).Select(Choice.Place);
        if (on) Off.ExceptWith(places);
        else Off.UnionWith(places);
    }

    /// <summary>What the server half leaves out: the ones switched off, and the versions of the others that weren't picked.</summary>
    public static IEnumerable<string> LeftOut()
    {
        if (SeasonList.All.Count == 0) return Off;
        return SeasonList.Common.Where(id => Choice.Now.Has(id) && (IsSwitchedOff(id) || !Choice.Now.Shows(id)));
    }

    public static void Sort(SeasonalCommonPerksState page)
    {
        var order = new List<string>();
        var cards = new Dictionary<string, Transform>();
        foreach (var card in page._perkViews)
        {
            if (IdOf(card) is not { } id) continue;
            order.Add(id);
            cards[id] = card.transform;
        }
        Choice.Sort(order, cards);
    }

    /// <param name="template">Where the checkbox is copied from.</param>
    /// <param name="toggle">What a click does, or null if this one can't be changed.</param>
    public static void Attach(
        SeasonalCommonPerkView card, string id, SeasonalPersonalPerkView? template, Func<string, bool> isOn, Action<string>? toggle)
    {
        var key = card.GetInstanceID();
        Cards[key] = new(id, isOn, toggle);
        if (card.transform.Find(BoxName) is null)
        {
            Box(card.transform, template).onClick.AddListener((Action)(() =>
            {
                var shown = Cards[key];
                shown.Toggle?.Invoke(shown.Id);
                // Others may have changed with it.
                foreach (var other in card.transform.parent.GetComponentsInChildren<SeasonalCommonPerkView>(false)) Refresh(other);
            }));
        }
        Refresh(card);
    }

    /// <summary>Adds a checkbox to a card and makes the whole card clickable.</summary>
    public static Button Box(Transform card, SeasonalPersonalPerkView? template)
    {
        var box = new GameObject(BoxName).AddComponent<RectTransform>();
        box.SetParent(card, false);
        UiHelpers.Stretch(box);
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

    /// <summary>Sets a card's checkbox. One that's on and can't be changed has no checkmark, since there's nothing to click.</summary>
    public static void Check(Transform card, bool on, bool canChange = true)
    {
        card.Find($"{BoxName}/On")?.gameObject.SetActive(on && canChange);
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
        if (Cards.GetValueOrDefault(card.GetInstanceID()) is not { IsOn: { } isOn } shown) return;
        var on = isOn(shown.Id);
        card.transform.Find(BoxName)?.gameObject.SetActive(true);
        Check(card.transform, on, canChange: shown.Toggle is not null);
        Fade(card, !on);
    }

    private static void Fade(SeasonalCommonPerkView card, bool faded)
    {
        var alpha = faded ? 0.35f : 1f;
        UiHelpers.SetAlpha(card._icon.gameObject, alpha);
        UiHelpers.SetAlpha(card._name.gameObject, alpha);
        UiHelpers.SetAlpha(card._description.gameObject, alpha);
    }
}
