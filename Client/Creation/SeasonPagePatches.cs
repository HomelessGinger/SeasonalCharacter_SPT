using EFT.InputSystem;
using EFT.UI;
using HarmonyLib;

namespace SeasonalCharacter;

[HarmonyPatch(typeof(SeasonalCommonPerksState), nameof(SeasonalCommonPerksState.RefreshTextsAndViews))]
internal static class SeasonPagePatch
{
    // The copy has no modifiers to show.
    private static bool Prefix(SeasonalCommonPerksState __instance)
    {
        if (!SeasonPage.Is(__instance)) return true;
        SeasonPage.Opens();
        return false;
    }
}

// Going on is in a generic class that Harmony doesn't reach (see PickerStart), so this hooks the button itself.
[HarmonyPatch(typeof(TweenAnimatedButton), nameof(TweenAnimatedButton.OnPointerClick))]
internal static class SeasonNextPatch
{
    private static bool Prefix(TweenAnimatedButton __instance)
    {
        if (!SeasonPage.IsNext(__instance) || !__instance._interactable) return true;
        try
        {
            SeasonPage.Confirm();
            return false;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The question about the seasons couldn't be shown: {e}");
            return true;
        }
    }
}

/// <summary>Makes Enter ask the same question as the Next button.</summary>
internal sealed class SeasonKey(IntPtr pointer) : UIInputNode(pointer)
{
    public override ETranslateResult TranslateCommand(ECommand command)
    {
        if (command != ECommand.Enter || !SeasonPage.IsOpen) return ETranslateResult.Ignore;
        try
        {
            if (SeasonPage.CanGoOn) SeasonPage.Confirm();
            return ETranslateResult.Block;
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The question about the seasons couldn't be shown: {e}");
            return ETranslateResult.Ignore;
        }
    }
}
