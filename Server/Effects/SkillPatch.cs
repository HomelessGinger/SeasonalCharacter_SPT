using System.Reflection;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;

namespace SeasonalCharacter.Server;

/// <summary>Skill points the server hands out itself: crafting, hideout, quests, healing. The game handles the ones earned in raid.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SkillPatch : AbstractPatch
{
    private const int PointsPerLevel = 100;
    private static SeasonData _data = null!;
    [ThreadStatic] private static int _depth;
    public SkillPatch(SeasonData data) => _data = data;

    protected override MethodBase GetTargetMethod() => typeof(ProfileHelper).GetMethods()
        .Single(m => m.Name == nameof(ProfileHelper.AddSkillPointsToPlayer) && m.GetParameters().Length == 5);

    [PatchPrefix]
    public static bool Prefix(PmcData pmcProfile, SkillTypes skill, ref double pointsToAddToSkill, out double __state)
    {
        _depth++;
        __state = Find(pmcProfile, skill)?.Progress ?? 0;
        var name = skill.ToString();
        if (_data.Effects(pmcProfile, "skill_not_growing").Any(e => e.SkillIds?.Contains(name) == true)) return false;
        // Linked skills are given a share of an already adjusted amount.
        if (_depth == 1) pointsToAddToSkill *= _data.Multiplier(pmcProfile, "skill_experience_multiplicator", name, inRaid: false);
        return true;
    }

    [PatchPostfix]
    public static void Postfix(PmcData pmcProfile, SkillTypes skill, double __state)
    {
        var name = skill.ToString();
        var cap = _data.Effects(pmcProfile, "skill_max_level_cap").Where(e => e.SkillIds?.Contains(name) == true).Min(e => e.IntValue);
        if (cap is not { } level || Find(pmcProfile, skill) is not { } found) return;
        // Never below what the character already had: some editions start with skills above the cap.
        found.Progress = Math.Min(found.Progress, Math.Max(level * PointsPerLevel, __state));
    }

    [PatchFinalizer]
    public static void Finalizer() => _depth--;

    private static CommonSkill? Find(PmcData pmc, SkillTypes skill) => pmc.Skills?.Common?.FirstOrDefault(s => s.Id == skill);
}
