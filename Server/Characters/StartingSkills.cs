using System.Text.Json;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Models.Enums;

namespace SeasonalCharacter.Server;

/// <summary>skill_level_preset: skills that start at a higher level.</summary>
internal static class StartingSkills
{
    /// <summary>On the character, for each modifier: how much it added to each skill, so that part can be taken back.</summary>
    public const string Key = "seasonalCharacterSkills:";
    private const int PointsPerLevel = 100;

    /// <summary>Raises skills to the modifier's starting level. Ones that are higher already stay as they are.</summary>
    public static void Give(SptProfile profile, PmcData pmc, SeasonalPerk perk, long now)
    {
        foreach (var effect in perk.Effects?.Where(e => e.EffectId == "skill_level_preset") ?? [])
        {
            var skills = pmc.Skills!.Common!.ToList();
            var given = Given(profile, perk);
            foreach (var name in effect.SkillIds ?? [])
            {
                if (!Enum.TryParse<SkillTypes>(name, out var id)) continue;
                var skill = skills.FirstOrDefault(s => s.Id == id);
                if (skill is null)
                {
                    skill = new CommonSkill { Id = id };
                    skills.Add(skill);
                }
                var extra = (effect.IntValue ?? 0) * PointsPerLevel - skill.Progress;
                if (extra <= 0) continue;
                skill.Progress += extra;
                skill.LastAccess = now;
                given[name] = given.GetValueOrDefault(name) + extra;
            }
            pmc.Skills.Common = skills;
            if (given.Count > 0) profile.SptData!.ExtensionData![Key + perk.Id] = JsonSerializer.Serialize(given);
        }
    }

    /// <summary>Takes back what Give added. Points earned since then stay.</summary>
    public static void Take(SptProfile profile, PmcData pmc, SeasonalPerk perk)
    {
        foreach (var (name, extra) in Given(profile, perk))
        {
            var skill = pmc.Skills?.Common?.FirstOrDefault(s => s.Id.ToString() == name);
            if (skill is not null) skill.Progress = Math.Max(0, skill.Progress - extra);
        }
        profile.SptData?.ExtensionData?.Remove(Key + perk.Id);
    }

    private static Dictionary<string, double> Given(SptProfile profile, SeasonalPerk perk)
    {
        if (profile.SptData?.ExtensionData?.TryGetValue(Key + perk.Id, out var note) != true) return [];
        return note?.ToString() is { Length: > 0 } text ? JsonSerializer.Deserialize<Dictionary<string, double>>(text) ?? [] : [];
    }
}
