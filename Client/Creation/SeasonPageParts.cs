using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>
/// The parts the season page and the season checkboxes on the Modifiers tab are built from. They're copies of what's on the game's modifier cards, so they look the same.
/// </summary>
internal static class SeasonPageParts
{
    /// <summary>An empty card with the look of the modifier cards.</summary>
    public static RectTransform Card(SeasonalCommonPerkView template, RectTransform box, float x, float y, float width, float height)
    {
        var card = UnityEngine.Object.Instantiate(template.gameObject, box, false);
        card.name = "SeasonalCharacterCard";
        UnityEngine.Object.DestroyImmediate(card.GetComponent<SeasonalCommonPerkView>());
        UnityEngine.Object.DestroyImmediate(card.GetComponent<ContentSizeFitter>());
        UnityEngine.Object.DestroyImmediate(card.GetComponent<HorizontalLayoutGroup>());
        foreach (var name in new[] { "Icon", "Info" })
        {
            if (card.transform.Find(name) is { } part) UnityEngine.Object.DestroyImmediate(part.gameObject);
        }
        var rect = card.GetComponent<RectTransform>();
        Put(rect, x, y, width, height);
        if (card.transform.Find("Background") is { } background) Fill(background.Cast<RectTransform>(), rect);
        card.SetActive(true);
        return rect;
    }

    /// <param name="side">The space to the left and right of it.</param>
    /// <param name="up">How far it's moved up from the bottom, or from the middle if it's centered.</param>
    public static TextMeshProUGUI Text(
        SeasonalCommonPerkView template, RectTransform parent, string text, float size, Color color, TextAlignmentOptions align, float side, float up)
    {
        var model = size > 16 ? template._name : template._description;
        var label = UnityEngine.Object.Instantiate(model.gameObject).GetComponent<TextMeshProUGUI>();
        Fill(label.rectTransform, parent);
        label.rectTransform.offsetMin = new Vector2(side, up);
        label.rectTransform.offsetMax = new Vector2(-side, align == TextAlignmentOptions.Center ? up : 0);
        label.enableAutoSizing = false;
        label.fontSize = size;
        label.color = color;
        label.alignment = align;
        label.raycastTarget = false;
        label.text = text;
        return label;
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

    /// <summary>Gives it a size and a place, counted from the middle of the parent's top edge.</summary>
    public static void Put(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1);
        rect.sizeDelta = new Vector2(width, height);
        rect.anchoredPosition = new Vector2(x, y);
    }

    public static void Fill(RectTransform rect, RectTransform parent)
    {
        rect.SetParent(parent, false);
        UiHelpers.Stretch(rect);
    }
}
