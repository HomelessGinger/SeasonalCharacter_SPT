using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SeasonalCharacter;

/// <summary>
/// The Modifiers tab has the first season's logo in the corner. Characters of other seasons get the name of theirs there.
/// </summary>
internal static class TabLogo
{
    private const string Name = "SeasonalCharacterSeason";

    public static void Show(SeasonalPerksList list)
    {
        if (SeasonList.None is null || list.transform.Find("SeasonLogo") is not { } gameLogo) return;
        var chosen = Choice.Now.Chosen;
        var fitsGameLogo = Choice.Now.FitsGameLogo;
        UiHelpers.SetAlpha(gameLogo.gameObject, fitsGameLogo ? 1 : 0);

        var text = list.transform.Find(Name)?.GetComponent<TextMeshProUGUI>() ?? AddText(list, gameLogo.Cast<RectTransform>());
        text.gameObject.SetActive(!fitsGameLogo);
        text.text = chosen.Count == 1 ? chosen[0].Name : string.Join(" + ", chosen.Select(s => s.Tag));
    }

    private static TextMeshProUGUI AddText(SeasonalPerksList list, RectTransform gameLogo)
    {
        var model = list._commonPerkTemplate._name.gameObject;
        var text = UnityEngine.Object.Instantiate(model, list.transform, false).GetComponent<TextMeshProUGUI>();
        text.name = Name;
        var layout = text.GetComponent<LayoutElement>() ?? text.gameObject.AddComponent<LayoutElement>();
        layout.ignoreLayout = true;
        UiHelpers.PlaceLike(text.rectTransform, gameLogo);
        text.enableAutoSizing = true;
        text.fontSizeMin = 12;
        text.fontSizeMax = 20;
        text.enableWordWrapping = true;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }
}
