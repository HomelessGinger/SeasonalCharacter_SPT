using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

/// <summary>Quest experience. Raid experience is multiplied by the game, and DirectExperiencePatch does the rest.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class ExperiencePatch : AbstractPatch
{
    internal const string EffectId = "pmc_experience_multiplicator";
    private static SeasonData _data = null!;
    private static SaveServer _saves = null!;

    public ExperiencePatch(SeasonData data, SaveServer saves)
    {
        _data = data;
        _saves = saves;
    }

    protected override MethodBase GetTargetMethod() => typeof(ProfileHelper).GetMethod(nameof(ProfileHelper.AddExperienceToPmc))!;

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, ref int experienceToAdd)
    {
        var pmc = _saves.GetProfile(sessionId).CharacterData?.PmcData;
        experienceToAdd = (int)Math.Round(experienceToAdd * _data.Multiplier(pmc, EffectId));
    }
}

/// <summary>
/// Experience for healing, eating and examining outside raids. SPT adds that to the character itself, without
/// AddExperienceToPmc.
/// </summary>
public abstract class DirectExperiencePatch : AbstractPatch
{
    private static SeasonData _data = null!;
    protected DirectExperiencePatch(SeasonData data) => _data = data;

    protected static int Of(PmcData? pmc) => pmc?.Info?.Experience ?? 0;

    protected static void Multiply(PmcData? pmc, int before)
    {
        if (pmc?.Info is not { Experience: { } after } info || after <= before) return;
        info.Experience = before + (int)Math.Round((after - before) * _data.Multiplier(pmc, ExperiencePatch.EffectId));
    }
}

[Injectable(InjectionType.Singleton)]
public sealed class HealExperiencePatch(SeasonData data) : DirectExperiencePatch(data)
{
    protected override MethodBase GetTargetMethod() => typeof(HealthController).GetMethod(nameof(HealthController.OffRaidHeal))!;
    [PatchPrefix] public static void Prefix(PmcData pmcData, out int __state) => __state = Of(pmcData);
    [PatchPostfix] public static void Postfix(PmcData pmcData, int __state) => Multiply(pmcData, __state);
}

[Injectable(InjectionType.Singleton)]
public sealed class EatExperiencePatch(SeasonData data) : DirectExperiencePatch(data)
{
    protected override MethodBase GetTargetMethod() => typeof(HealthController).GetMethod(nameof(HealthController.OffRaidEat))!;
    [PatchPrefix] public static void Prefix(PmcData pmcData, out int __state) => __state = Of(pmcData);
    [PatchPostfix] public static void Postfix(PmcData pmcData, int __state) => Multiply(pmcData, __state);
}

[Injectable(InjectionType.Singleton)]
public sealed class ExamineExperiencePatch(SeasonData data) : DirectExperiencePatch(data)
{
    protected override MethodBase GetTargetMethod() => typeof(InventoryController)
        .GetMethod("FlagItemsAsInspectedAndRewardXp", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;
    [PatchPrefix] public static void Prefix(SptProfile fullProfile, out int __state) => __state = Of(fullProfile.CharacterData?.PmcData);
    [PatchPostfix] public static void Postfix(SptProfile fullProfile, int __state) => Multiply(fullProfile.CharacterData?.PmcData, __state);
}
