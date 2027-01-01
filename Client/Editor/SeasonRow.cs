using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>The checkboxes for the seasons, above the modifiers. It's a copy of the section with the common ones, with other cards.</summary>
internal sealed class SeasonRow
{
    private readonly SeasonalPerksList _list;
    private readonly GameObject _section;
    private readonly Dictionary<string, RectTransform> _cards = [];

    public SeasonRow(SeasonalPerksList list, Action<string> toggle)
    {
        _list = list;
        var original = list._commonPerksGO;
        _section = UnityEngine.Object.Instantiate(original, original.transform.parent, false);
        _section.name = "SeasonalCharacterSeasons";
        _section.transform.SetSiblingIndex(original.transform.GetSiblingIndex());

        var box = _section.GetComponentInChildren<GridLayoutGroup>(true);
        for (var i = box.transform.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(box.transform.GetChild(i).gameObject);
        // The game shows a key it has no translation for as it is.
        foreach (var heading in _section.GetComponentsInChildren<LocalizedText>(true)) heading.LocalizationKey = Words.Say("SEASONS");

        box.cellSize = new Vector2(box.cellSize.x, 56);
        foreach (var season in SeasonList.All) _cards[season.Id] = AddCard(box.transform.Cast<RectTransform>(), season, () => toggle(season.Id));
    }

    private RectTransform AddCard(RectTransform box, Season season, Action click)
    {
        var template = _list._commonPerkTemplate;
        var card = SeasonPageParts.Card(template, box, 0, 0, 0, 0);
        var counts = $"  <size=13><color=#95a5a8>{Words.Say("{0} common, {1} personal", season.Common, season.Personal)}</color></size>";
        SeasonPageParts.Text(template, card, season.Name.ToUpperInvariant() + counts, 18, template._name.color, TextAlignmentOptions.MidlineLeft, 24, 0);
        CommonToggles.Box(card, _list._personalPerkTemplate).onClick.AddListener(click);
        return card;
    }

    /// <summary>Whether it's on this list and still exists.</summary>
    public bool BelongsTo(SeasonalPerksList list) => _list == list && _section != null;

    public void Show()
    {
        foreach (var (id, card) in _cards) CommonToggles.Check(card, Choice.Now.Seasons.Contains(id));
        _section.SetActive(_cards.Count > 0);
    }

    public void Hide() => _section.SetActive(false);
}
