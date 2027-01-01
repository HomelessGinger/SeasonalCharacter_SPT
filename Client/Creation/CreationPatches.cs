using EFT;
using EFT.UI;
using HarmonyLib;

namespace SeasonalCharacter;

// Character creation decides which pages it has in AccountSideSelectionScreen<,>.IsSeasonalPerksEnabled. That class is generic and
// the game runs a compiled copy of it that Harmony doesn't reach, so these hook the plain methods just before and just after it.
[HarmonyPatch(typeof(EftAccountSideSelectionScreen.EftAccountSideSelectionScreenController), MethodType.Constructor,
    typeof(Profile), typeof(Profile), typeof(CreateProfileOperation.PreliminaryProfileData), typeof(IClientSession), typeof(bool), typeof(string))]
internal static class PickerStart
{
    private static void Postfix(IClientSession session)
    {
        CommonToggles.Off.Clear();
        SeasonPage.Reset();
        Choice.Creating = true;
        CustomEffects.WarnAboutMissing();
        SeasonView.Begin(session);
    }
}

[HarmonyPatch(typeof(SideSelectionState), nameof(SideSelectionState.Init))]
internal static class PickerEnd
{
    private static void Prefix(SideSelectionState __instance)
    {
        SeasonView.End();
        if (ServerInfo.Wiped() is { } news) UiHelpers.Ask(news, Words.Say("Deadline missed"), null);
        if (!SeasonPage.Ready) return;
        try { SeasonPage.Add(__instance); }
        catch (Exception e) { Plugin.Log.LogError($"The season page couldn't be added: {e}"); }
    }
}

/// <summary>
/// The request that creates the character leaves the picks out unless this is a season. It is built before the first await.
/// </summary>
[HarmonyPatch(typeof(CreateProfileOperation), nameof(CreateProfileOperation.CreateProfile))]
internal static class CreatePatch
{
    private static void Prefix(CreateProfileOperation __instance, CreateProfileOperation.PreliminaryProfileData preliminaryProfile)
    {
        if (Choice.Creating) AddChoices(preliminaryProfile);
        SeasonView.Begin(__instance._session?.Cast<IClientSession>());
    }

    private static void Finalizer() => SeasonView.End();

    /// <summary>The game only sends the picks, so what the server half needs to know besides them goes along as picks too.</summary>
    private static void AddChoices(CreateProfileOperation.PreliminaryProfileData preliminaryProfile)
    {
        var picks = preliminaryProfile.SelectedPerkIds;

        // An earlier try, for example with a name that was taken, may have left some.
        foreach (var id in SeasonList.Common) picks.Remove(new MongoID(id));
        foreach (var season in SeasonList.All) picks.Remove(new MongoID(season.Id));
        if (SeasonList.None is { } oldNone) picks.Remove(new MongoID(oldNone));

        // A common modifier among the picks tells the server half to leave it out.
        foreach (var id in CommonToggles.LeftOut()) picks.Add(new MongoID(id));

        foreach (var season in Choice.Now.Seasons) picks.Add(new MongoID(season));
        if (Choice.Now.Seasons.Count == 0 && SeasonList.None is { } none) picks.Add(new MongoID(none));
    }
}
