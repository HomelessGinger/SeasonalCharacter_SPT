using System.Text.Json.Nodes;
using EFT;
using EFT.SeasonalPerks;
using EFT.UI;
using Il2CppList = Il2CppSystem.Collections.Generic;

namespace SeasonalCharacter;

/// <summary>
/// The server has changed the character it saves. The game has its own copy, which it sends back after a raid, so that needs the
/// same changes.
/// </summary>
internal static class EditReply
{
    public static void Apply(Profile profile, PerkManager perks, JsonObject reply)
    {
        ReplaceModifiers(perks, reply["modifiers"]!.AsArray());
        ReplaceAllergies(perks, reply["allergy"]!.AsObject());

        foreach (var (name, points) in reply["skills"]!.AsObject())
        {
            if (Enum.TryParse<ESkillId>(name, out var id)) profile.Skills.GetSkill(id)?.SetCurrent((float)points!, true);
        }
        foreach (var (id, standing) in reply["standing"]!.AsObject())
        {
            if (profile.TradersInfo.TryGetValue(new MongoID(id), out var trader)) trader.SetStanding((double)standing!);
        }

        // The game keeps a trader's offers for 20 seconds, and a modifier can change them.
        if (ItemUiContext.Instance.Session?.TryCast<ClientBackendSession>()?._traders is not { } traders) return;
        foreach (var trader in traders) trader.ResetAssortmentTimeout();
    }

    private static void ReplaceModifiers(PerkManager perks, JsonArray modifiers)
    {
        var known = new HashSet<string>();
        foreach (var perk in perks._allCommonPerks) known.Add(perk.Id.ToString());
        foreach (var perk in perks._allPersonalPerks) known.Add(perk.Id.ToString());
        var ids = new Il2CppList.List<MongoID>();
        foreach (var id in modifiers.Select(x => (string)x!).Where(known.Contains)) ids.Add(new MongoID(id));
        perks.ReplacePerks(ids.Cast<Il2CppList.IReadOnlyCollection<MongoID>>());
    }

    /// <summary>What the character is allergic to, by modifier.</summary>
    private static void ReplaceAllergies(PerkManager perks, JsonObject allergies)
    {
        var parameters = new Il2CppList.Dictionary<MongoID, AllergyPerkEffectParametersData>();
        foreach (var (id, items) in allergies)
        {
            var targets = new Il2CppList.List<MongoID>();
            foreach (var item in items!.AsArray()) targets.Add(new MongoID((string)item!));
            parameters[new MongoID(id)] = new AllergyPerkEffectParametersData { TargetItems = targets };
        }
        perks.ReplacePerkEffectParameters(new SeasonalPerkEffectParametersData { Allergy = parameters });
    }
}
