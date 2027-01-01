using EFT.UI.Matchmaker;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>scav_disabled, on the screen where you pick PMC or Scav.</summary>
[HarmonyPatch(typeof(MatchMakerSideSelectionScreen), nameof(MatchMakerSideSelectionScreen.ScavAvailable), MethodType.Getter)]
internal static class NoScavPatch
{
    private static void Postfix(MatchMakerSideSelectionScreen __instance, ref bool __result)
    {
        if (__result && MoreEffects.Has(__instance._profile, MoreEffects.NoScav)) __result = false;
    }
}

/// <summary>The game's own reasons are about cooldowns and groups.</summary>
[HarmonyPatch(typeof(MatchMakerSideSelectionScreen), nameof(MatchMakerSideSelectionScreen.SetScavAvailable))]
internal static class NoScavTextPatch
{
    private static void Postfix(MatchMakerSideSelectionScreen __instance)
    {
        if (!MoreEffects.Has(__instance._profile, MoreEffects.NoScav)) return;
        __instance._savagesBigButton.interactable = false;
        __instance._savageBlockMessage.text = Words.Say("This character can't play as a Scav");
    }
}
