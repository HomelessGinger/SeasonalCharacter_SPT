using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>
/// The game applies season modifiers to any character that has them, and has finished screens for choosing and viewing them.
/// It only hides those screens outside the PvP season, so this opens them for PvE.
/// </summary>
[BepInPlugin("com.homelessginger.seasonalcharacter", "homelessginger-SeasonalCharacter", "1.4.1")]
[BepInDependency("com.sptushonka.core")]
[BepInDependency(Fika.Id, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    internal static new ManualLogSource Log = null!;
    internal static ConfigEntry<bool> AllowEditing = null!;

    private readonly Harmony _harmony = new("com.homelessginger.seasonalcharacter");

    public override void Load()
    {
        Log = base.Log;
        AllowEditing = Config.Bind("Modifiers", "Allow editing", false,
            "Adds an Edit button to Character > Skills > Modifiers, which changes the modifiers and seasons of a character you already have.\n" +
            "Turn this on if you're adding new modifiers and want to use them without starting over.\n" +
            "It can mess up the balance of the game: you could take a drawback for its points and drop it when it gets in the way.");

        PatchCharacterCreation();
        PatchModifiersTab();
        PatchSeasonPage();
        Patch("permanent modifiers text", typeof(PermanentPatch));
        Patch("add-on effects", typeof(RaidStartPatch));

        // What the mod's own effects need in the game. Each is on its own, so one that breaks only takes its modifier with it.
        PatchItemsAndExtracts();
        PatchRaidEffects();
        PatchInsurance();
        PatchFleaMarket();
        PatchScavRaids();
        PatchSpawns();
    }

    private void PatchCharacterCreation()
    {
        // The start patch goes last: without the others the pages wouldn't close properly, or what's picked on them would be lost.
        var saving = Patch("saving your picks", typeof(CreatePatch));
        var ending = Patch("character creation (end)", typeof(PickerEnd));
        if (saving && ending) Patch("character creation", typeof(PickerStart));

        // Switching a modifier off only counts if it's also sent, so the cards stay as they were when that part can't work.
        if (saving && Patch("switching off common modifiers", typeof(CommonCardPatch)))
            Patch("common modifiers text", typeof(CommonTextPatch));
    }

    private void PatchModifiersTab()
    {
        // Without the clicks there's nothing to save, so then the tab stays a list.
        if (Patch("Modifiers tab", typeof(TabPatch)) && Patch("editing (clicks)", typeof(EditorClickPatch)))
            Patch("editing", typeof(EditorPatch));
    }

    private void PatchSeasonPage()
    {
        // Without all of these, everything is shown and the server half takes the first season.
        SeasonPage.Ready = Patch("season page", typeof(SeasonPagePatch))
            && Patch("personal modifiers of a season", typeof(PersonalPagePatch))
            && Patch("personal modifiers after going back", typeof(PersonalPageOpens));
        if (SeasonPage.Ready) Patch("season question", typeof(SeasonNextPatch));
    }

    private void PatchItemsAndExtracts()
    {
        Patch("dropped magazines", typeof(ReloadPatch));
        if (Fika.Installed) Patch("dropped magazines (Fika)", typeof(FikaReloadPatch));
        Patch("allergies", typeof(AllergyPatch));
        Patch("allergies (medicine with several uses)", typeof(AllergyMedicinePatch));
        Patch("weight limits", typeof(WeightPatch));
        Patch("weight limits on screen", typeof(WeightTextPatch));
        Patch("extra Scav extract", typeof(ExtractPatch));
    }

    /// <summary>The effects that need something done all through a raid, so none of them work without RaidTick.</summary>
    private void PatchRaidEffects()
    {
        if (!Patch("aiming, malfunctions, bleeding and phantom sounds", typeof(RaidTick))) return;

        Patch("heavy bleeding", typeof(HeavyBleedingPatch));
        CustomEffects.Register(MoreEffects.Aiming, RaidTick.StartAiming);
        CustomEffects.Register(MoreEffects.Jams, RaidTick.StartKnowing);
        CustomEffects.Register(MoreEffects.Phantom, Phantoms.Start);
        Patch("picking padlocks", typeof(LockpickPatch));

        CustomEffects.Register(MoreEffects.Talk, LooseTongue.Start);
        // Without one of these, the character is only quiet about that.
        Patch("talking (health effects)", typeof(TalkEffectPatch));
        Patch("talking (shots)", typeof(TalkShotPatch));
        Patch("talking (damage)", typeof(TalkDamagePatch));
        Patch("talking (hits)", typeof(TalkHitPatch));
        Patch("talking (ricochets)", typeof(TalkRicochetPatch));
        Patch("talking (rockets)", typeof(TalkRocketPatch));
        Patch("talking (fire mode)", typeof(TalkFireModePatch));
        Patch("talking (magazine checks)", typeof(TalkMagazinePatch));
        Patch("talking (loading magazines)", typeof(TalkLoadPatch));
        Patch("talking (loot)", typeof(TalkLootPatch));
        Patch("talking (grenades)", typeof(TalkGrenadePatch));
        Patch("talking (doors)", typeof(TalkInteractionPatch));
        Patch("talking (gym)", typeof(TalkGymPatch));
    }

    private void PatchInsurance()
    {
        if (Patch("insurance", typeof(InsuranceOpenPatch)) && Patch("insurance (money)", typeof(InsurerLabelsPatch)))
            Patch("insurance (prices)", typeof(InsuredItemPricePatch));
    }

    private void PatchFleaMarket()
    {
        if (!Patch("flea market opening", typeof(MarketOpenPatch)) || !Patch("flea market rules", typeof(MarketRulesPatch))) return;

        Patch("flea market screen", typeof(MarketScreenPatch));
        if (Patch("flea market task", typeof(MarketTaskPatch))) Patch("flea market task list", typeof(MarketTaskListPatch));
        if (Patch("flea market money", typeof(MarketMoneyPatch))) Patch("flea market prices", typeof(MarketPricePatch));
    }

    private void PatchScavRaids()
    {
        Patch("no Scav raids", typeof(NoScavPatch));
        Patch("no Scav raids (text)", typeof(NoScavTextPatch));
    }

    private void PatchSpawns()
    {
        if (Patch("spawns (server reply)", typeof(RaidReplyPatch))) Patch("spawns", typeof(RaidSpawnsPatch));
    }

    /// <summary>Applies one patch class. If that fails, the log says so and the rest of the mod goes on without it.</summary>
    /// <returns>Whether it worked, for the patches that depend on it.</returns>
    private bool Patch(string what, Type patch)
    {
        try
        {
            _harmony.CreateClassProcessor(patch).Patch();
            Log.LogInfo($"{what}: ready");
            return true;
        }
        catch (Exception e)
        {
            Log.LogError($"{what}: this game version changed something the mod needs. {e}");
            return false;
        }
    }
}
