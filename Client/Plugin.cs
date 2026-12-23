using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.UI;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>
/// The game applies season modifiers to any character that has them, and has finished screens for choosing and viewing them.
/// It only hides those screens outside the PvP season, so this opens them for PvE.
/// </summary>
[BepInPlugin("com.homelessginger.seasonalcharacter", "homelessginger-SeasonalCharacter", "1.3.0")]
[BepInDependency("com.sptushonka.core")]
public sealed class Plugin : BasePlugin
{
    internal static new ManualLogSource Log = null!;
    internal static ConfigEntry<bool> AllowEditing = null!;

    public override void Load()
    {
        Log = base.Log;
        AllowEditing = Config.Bind("Modifiers", "Allow editing", false,
            "Adds an Edit button to Character > Skills > Modifiers, which changes the modifiers of a character you already have.\n" +
            "Turn this on if you're adding new modifiers and want to use them without starting over.\n" +
            "It can mess up the balance of the game: you could take a drawback for its points and drop it when it gets in the way.");
        var harmony = new Harmony("com.homelessginger.seasonalcharacter");
        // The end patch goes first: without it, the start patch must not run.
        if (Patch(harmony, "character creation (end)", typeof(PickerEnd))) Patch(harmony, "character creation", typeof(PickerStart));
        // Switching a modifier off only counts if it's also sent, so the cards stay as they were when that part can't work.
        if (Patch(harmony, "saving your picks", typeof(CreatePatch)) && Patch(harmony, "switching off common modifiers", typeof(CommonCardPatch)))
            Patch(harmony, "common modifiers text", typeof(CommonTextPatch));
        // Without the clicks there's nothing to save, so then the tab stays a list.
        if (Patch(harmony, "Modifiers tab", typeof(TabPatch)) && Patch(harmony, "editing (clicks)", typeof(EditorClickPatch))) Patch(harmony, "editing", typeof(EditorPatch));
        // Without all of these, everything is shown and the server half takes the first season.
        SeasonPage.Ready = Patch(harmony, "season page", typeof(SeasonPagePatch)) && Patch(harmony, "personal modifiers of a season", typeof(PersonalPagePatch))
            && Patch(harmony, "personal modifiers after going back", typeof(PersonalPageOpens));
        Patch(harmony, "permanent modifiers text", typeof(PermanentPatch));
        Patch(harmony, "add-on effects", typeof(RaidStartPatch));
        if (Patch(harmony, "spawns (server reply)", typeof(RaidReplyPatch))) Patch(harmony, "spawns", typeof(RaidSpawnsPatch));
    }

    private static bool Patch(Harmony harmony, string what, Type patch)
    {
        try { harmony.CreateClassProcessor(patch).Patch(); Log.LogInfo($"{what}: ready"); return true; }
        catch (Exception e) { Log.LogError($"{what}: this game version changed something the mod needs. {e}"); return false; }
    }
}

/// <summary>Makes a session look like the PvP season for the moment in which a screen decides what to show.</summary>
internal static class SeasonView
{
    private static GameModeDescriptor? _mode;
    private static EGameMode _was;

    public static void Begin(IClientSession? session)
    {
        End();
        var mode = session?.GameModeDescriptor;
        if (mode is null || mode.GameMode == EGameMode.PvpSeason) return;
        (_mode, _was) = (mode, mode.GameMode);
        mode._GameMode_k__BackingField = EGameMode.PvpSeason;
    }

    public static void End()
    {
        if (_mode is not null) _mode._GameMode_k__BackingField = _was;
        _mode = null;
    }
}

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
        if (!SeasonPage.Ready) return;
        try { SeasonPage.Add(__instance); }
        catch (Exception e) { Plugin.Log.LogError($"The season page couldn't be added: {e}"); }
    }
}

/// <summary>The request that creates the character leaves the picks out unless this is a season. It is built before the first await.</summary>
[HarmonyPatch(typeof(CreateProfileOperation), nameof(CreateProfileOperation.CreateProfile))]
internal static class CreatePatch
{
    private static void Prefix(CreateProfileOperation __instance, CreateProfileOperation.PreliminaryProfileData preliminaryProfile)
    {
        if (Choice.Creating)
        {
            var picks = preliminaryProfile.SelectedPerkIds;
            // An earlier try, for example with a name that was taken, may have left some.
            foreach (var id in SeasonList.Common.Concat(SeasonList.All.Select(s => s.Id)).Append(SeasonList.None).OfType<string>()) picks.Remove(new MongoID(id));
            // A common modifier among the picks tells the server half to leave it out.
            foreach (var id in CommonToggles.LeftOut()) picks.Add(new MongoID(id));
            // The seasons go along the same way.
            foreach (var season in Choice.Now.Seasons) picks.Add(new MongoID(season));
            if (Choice.Now.Seasons.Count == 0 && SeasonList.None is { } none) picks.Add(new MongoID(none));
        }
        SeasonView.Begin(__instance._session?.Cast<IClientSession>());
    }
    private static void Finalizer() => SeasonView.End();
}

/// <summary>The character's Skills screen asks once, while opening, whether this is a season.</summary>
[HarmonyPatch(typeof(SkillsAndMasteringScreen), nameof(SkillsAndMasteringScreen.Show))]
internal static class TabPatch
{
    private static void Prefix(Profile profile, IEftSession session)
    {
        Choice.Now = new(ServerInfo.CharacterSeasons());
        Choice.Creating = false;
        if (profile?.Perks is not null) SeasonView.Begin(session?.Cast<IClientSession>());
    }

    private static void Finalizer() => SeasonView.End();
}
