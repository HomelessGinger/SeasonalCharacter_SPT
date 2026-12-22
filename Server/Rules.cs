using System.Reflection;
using System.Text.RegularExpressions;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Callbacks;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Spt.Servers;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>Skill points the server hands out itself: crafting, hideout, quests, healing. The game handles the ones earned in raid.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SkillPatch : AbstractPatch
{
    private static SeasonData _data = null!;
    [ThreadStatic] private static int _depth;
    public SkillPatch(SeasonData data) => _data = data;

    protected override MethodBase GetTargetMethod() => typeof(ProfileHelper).GetMethods().Single(m => m.Name == nameof(ProfileHelper.AddSkillPointsToPlayer) && m.GetParameters().Length == 5);

    [PatchPrefix]
    public static bool Prefix(PmcData pmcProfile, SkillTypes skill, ref double pointsToAddToSkill, out double __state)
    {
        _depth++;
        __state = Mine(pmcProfile, skill)?.Progress ?? 0;
        var name = skill.ToString();
        if (_data.Effects(pmcProfile, "skill_not_growing").Any(e => e.SkillIds?.Contains(name) == true)) return false;
        if (_depth == 1) pointsToAddToSkill *= _data.Multiplier(pmcProfile, "skill_experience_multiplicator", name); // linked skills are given a share of an already adjusted amount
        return true;
    }

    [PatchPostfix]
    public static void Postfix(PmcData pmcProfile, SkillTypes skill, double __state)
    {
        var name = skill.ToString();
        var cap = _data.Effects(pmcProfile, "skill_max_level_cap").Where(e => e.SkillIds?.Contains(name) == true).Min(e => e.IntValue);
        // Never below what the character already had: some editions start with skills above the cap.
        if (cap is { } level && Mine(pmcProfile, skill) is { } mine) mine.Progress = Math.Min(mine.Progress, Math.Max(level * 100, __state));
    }

    [PatchFinalizer]
    public static void Finalizer() => _depth--;

    private static CommonSkill? Mine(PmcData pmc, SkillTypes skill) => pmc.Skills?.Common?.FirstOrDefault(s => s.Id == skill);
}

[Injectable(InjectionType.Singleton)]
public sealed class CraftTimePatch : AbstractPatch
{
    private static SeasonData _data = null!;
    public CraftTimePatch(SeasonData data) => _data = data;

    protected override MethodBase GetTargetMethod() => typeof(HideoutHelper).GetMethod("GetAdjustedCraftTimeWithSkills", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    [PatchPostfix]
    public static void Postfix(PmcData pmcData, ref int? __result)
    {
        if (__result is { } seconds) __result = (int)Math.Round(seconds * _data.Multiplier(pmcData, "craft_time_multiplicator"));
    }
}

/// <summary>Quest experience. Raid experience is multiplied by the game.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class ExperiencePatch : AbstractPatch
{
    private static SeasonData _data = null!;
    private static SaveServer _saves = null!;
    public ExperiencePatch(SeasonData data, SaveServer saves) => (_data, _saves) = (data, saves);

    protected override MethodBase GetTargetMethod() => typeof(ProfileHelper).GetMethod(nameof(ProfileHelper.AddExperienceToPmc))!;

    [PatchPrefix]
    public static void Prefix(MongoId sessionId, ref int experienceToAdd) =>
        experienceToAdd = (int)Math.Round(experienceToAdd * _data.Multiplier(_saves.GetProfile(sessionId).CharacterData?.PmcData, "pmc_experience_multiplicator"));
}

/// <summary>No FiR for Hideout. The game reads the requirement from this list, which it asks for once a character is chosen.</summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class HideoutFirPatch : AbstractPatch
{
    private static SeasonData _data = null!;
    private static SaveServer _saves = null!;
    private static HttpResponseUtil _http = null!;
    private static Lazy<List<HideoutArea>?> _relaxed = null!;

    public HideoutFirPatch(SeasonData data, SaveServer saves, HttpResponseUtil http, HideoutTable hideout, JsonUtil json)
    {
        (_data, _saves, _http) = (data, saves, http);
        // A copy, because other characters still need the original.
        _relaxed = new(() => json.Deserialize<List<HideoutArea>>(Required().Replace(json.Serialize(hideout.Areas) ?? "[]", "$1false")));
    }

    [GeneratedRegex("(\"isSpawnedInSession\"\\s*:\\s*)true")] private static partial Regex Required();

    protected override MethodBase GetTargetMethod() => typeof(DataCallbacks).GetMethod(nameof(DataCallbacks.GetHideoutAreas))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionID, ref ValueTask<StreamedJsonBody> __result)
    {
        if (_saves.ProfileExists(sessionID) && _data.Effects(_saves.GetProfile(sessionID).CharacterData?.PmcData, "hideout_fir").Any(e => e.Mode == "not_require")
            && _relaxed.Value is { Count: > 0 } areas) __result = new(_http.GetStreamedBody(areas));
    }
}
