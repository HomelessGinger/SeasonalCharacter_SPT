using EFT;
using EFT.UI;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>The character's Skills screen asks once, while opening, whether this is a season.</summary>
[HarmonyPatch(typeof(SkillsAndMasteringScreen), nameof(SkillsAndMasteringScreen.Show))]
internal static class TabPatch
{
    private static void Prefix(Profile profile, IEftSession session)
    {
        Choice.Now = new(ServerInfo.CharacterSeasons());
        Choice.Creating = false;
        // In a Scav raid these are the Scav's skills, and Scavs have no modifiers.
        if (profile?.Perks is not null && profile.Side != EPlayerSide.Savage) SeasonView.Begin(session?.Cast<IClientSession>());
    }

    private static void Finalizer() => SeasonView.End();
}

[HarmonyPatch(typeof(SeasonalPerksList), nameof(SeasonalPerksList.Show))]
internal static class EditorPatch
{
    private static void Postfix(SeasonalPerksList __instance, Profile profile)
    {
        try { TabLogo.Show(__instance); }
        catch (Exception e) { Plugin.Log.LogError($"The season's name couldn't be shown: {e}"); }
        try { Editor.Opened(__instance, profile); }
        catch (Exception e) { Plugin.Log.LogError($"The Edit button couldn't be added: {e}"); }
    }
}

[HarmonyPatch(typeof(SeasonalPersonalPerkView), nameof(SeasonalPersonalPerkView.OnPointerClick))]
internal static class EditorClickPatch
{
    private static void Postfix(SeasonalPersonalPerkView __instance) => Editor.Clicked(__instance);
}
