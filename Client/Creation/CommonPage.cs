using EFT.SeasonalPerks;
using EFT.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>Every card with a common modifier, both in character creation and on the Modifiers tab.</summary>
[HarmonyPatch(typeof(SeasonalCommonPerkView), nameof(SeasonalCommonPerkView.Show))]
internal static class CommonCardPatch
{
    private static void Postfix(SeasonalCommonPerkView __instance, CommonPerk perk)
    {
        var id = perk.Id.ToString();
        PermanentPatch.Mark(__instance._description, id);
        CommonToggles.Shown(__instance, id);
    }
}

[HarmonyPatch(typeof(SeasonalCommonPerksState), nameof(SeasonalCommonPerksState.RefreshTextsAndViews))]
internal static class CommonTextPatch
{
    private static void Postfix(SeasonalCommonPerksState __instance)
    {
        if (SeasonPage.Is(__instance)) return;
        // The original says these can't be changed.
        __instance._description.text = Description();
        CommonPageTitle.Show(__instance);
        CommonToggles.Sort(__instance);
    }

    private static string Description()
    {
        var rules = Choice.Now.Seasons.Count switch
        {
            0 => Words.Say("Rules from add-ons."),
            1 => Words.Say("The season's rules."),
            _ => Words.Say("The seasons' rules."),
        };
        var someAreFixed = SeasonList.Common.Any(id => Choice.Now.Shows(id) && Choice.Now.Requires(id));
        var click = someAreFixed
            ? Words.Say("Click one with a checkbox to switch it off for this character.")
            : Words.Say("Click one to switch it off for this character.");
        var later = ServerInfo.CanEdit
            ? Words.Say("You can change this later in Character > Skills > Modifiers.")
            : Words.Say("This can't be changed later.");
        return $"{rules} {click} {later}";
    }
}

/// <summary>
/// The Common Modifiers page has the first season's logo, which is only right for that season. The others get their own logo or
/// name.
/// </summary>
internal static class CommonPageTitle
{
    private const string TitleName = "SeasonalCharacterTitle";
    private const string PictureName = "SeasonalCharacterTitleLogo";

    public static void Show(SeasonalCommonPerksState page)
    {
        if (page._videoPlayer is not { } gameLogo || SeasonList.None is null) return;
        var chosen = Choice.Now.Chosen;
        var fitsGameLogo = Choice.Now.FitsGameLogo;
        // Only made clear: the page starts and stops the video, which has to be there for that.
        UiHelpers.SetAlpha(gameLogo.gameObject, fitsGameLogo ? 1 : 0);

        var title = page.transform.Find(TitleName)?.GetComponent<TextMeshProUGUI>()
            ?? AddTitle(page, gameLogo.transform.Cast<RectTransform>());
        var pictureUrl = chosen.Count == 1 ? chosen[0].Logo : null;
        ShowPicture(page, pictureUrl);
        title.gameObject.SetActive(!fitsGameLogo && pictureUrl is null);
        title.text = chosen.Count == 0 ? Words.Say("ADD-ONS") : string.Join(" + ", chosen.Select(s => s.Name.ToUpperInvariant()));
    }

    private static TextMeshProUGUI AddTitle(SeasonalCommonPerksState page, RectTransform gameLogo)
    {
        var title = UnityEngine.Object.Instantiate(page._title.gameObject, page.transform, false).GetComponent<TextMeshProUGUI>();
        title.name = TitleName;
        UiHelpers.PlaceLike(title.rectTransform, gameLogo);
        title.enableAutoSizing = false;
        title.enableWordWrapping = false;
        title.fontSize = 52;
        title.alignment = TextAlignmentOptions.Center;
        title.characterSpacing = 6;
        return title;
    }

    private static void ShowPicture(SeasonalCommonPerksState page, string? url)
    {
        var picture = page.transform.Find(PictureName)?.GetComponent<NetworkImageView>();
        if (url is null || page._imageLoader is not { } loader)
        {
            picture?.gameObject.SetActive(false);
            return;
        }
        if (picture is null)
        {
            picture = SeasonPageParts.Logo(page, page.transform.Cast<RectTransform>(), 700, 140, -145);
            picture.name = PictureName;
        }
        picture.gameObject.SetActive(true);
        picture.Show(url, loader);
    }
}
