using EFT.UI;
using TMPro;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>Small things that several screens need.</summary>
internal static class UiHelpers
{
    /// <summary>Shows the game's own window with a question, or with only a message.</summary>
    /// <param name="yes">What happens after a yes. Null for a message, which has nothing to cancel.</param>
    public static void Ask(string text, string title, Action? yes)
    {
        Il2CppSystem.Action accept = yes ?? (() => { });
        Il2CppSystem.Action? cancel = yes is null ? null : (Action)(() => { });
        ItemUiContext.Instance.ShowMessageWindow(text, accept, cancel, title, 0f, true, TextAlignmentOptions.Center, true, false);
    }

    /// <summary>Makes something and all that's in it more or less see-through, without switching it off.</summary>
    public static void SetAlpha(GameObject target, float alpha)
    {
        var group = target.GetComponent<CanvasGroup>() ?? target.AddComponent<CanvasGroup>();
        group.alpha = alpha;
    }

    /// <summary>Fills the whole parent.</summary>
    public static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    /// <summary>Puts something in the same spot as another part of the same parent.</summary>
    public static void PlaceLike(RectTransform rect, RectTransform other)
    {
        rect.anchorMin = other.anchorMin;
        rect.anchorMax = other.anchorMax;
        rect.pivot = other.pivot;
        rect.anchoredPosition = other.anchoredPosition;
        rect.sizeDelta = other.sizeDelta;
    }
}
