using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Enums;

namespace SeasonalCharacter.Server;

/// <summary>Finds mistakes in the effects of a modifier before the game does.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class EffectChecks(MapSpawns spawns, Shortage shortage, Trades trades, BotLoot loot, Market market, MoreEffects more)
{
    /// <summary>
    /// Every effect this version of the game can read, with the values it can't do without. A missing number would be read as 0,
    /// which for a multiplier means "no running at all", and an unknown effect could stop the whole list from loading.
    /// </summary>
    private static readonly Dictionary<string, string[]> GameEffects = new()
    {
        ["allergy"] = ["itemFilter", "randomSlotCount", "subEffects"],
        ["bleeding_chance_multiplicator"] = ["multiplicator"],
        ["bush_interaction_multiplicators"] = ["multiplicatorPrimary", "multiplicatorSecondary"],
        ["craft_time_multiplicator"] = ["multiplicator"],
        ["energy_drain_multiplicator"] = ["multiplicator"],
        ["fall_damage_multiplicator"] = ["multiplicator"],
        ["flea_market_npc_only"] = [],
        ["fracture_chance_multiplicator"] = ["multiplicator"],
        ["fresh_wounds_until_raid_end"] = [],
        ["hideout_fir"] = ["mode"],
        ["hydration_drain_multiplicator"] = ["multiplicator"],
        ["insurance_disabled"] = [],
        ["item_resource_drain_multiplicator"] = ["itemFilter", "multiplicator"],
        ["key_durability_multiplicator"] = ["keyTypes", "multiplicator"],
        ["lucky"] = [],
        ["pmc_experience_multiplicator"] = ["multiplicator"],
        ["pouch_item_filter_restrict"] = ["itemFilter"],
        ["scheduled_mail"] = [],
        ["skill_experience_multiplicator"] = ["skillIds", "multiplicator"],
        ["skill_level_preset"] = ["skillIds", "intValue"],
        ["skill_max_level_cap"] = ["skillIds", "intValue"],
        ["skill_not_growing"] = ["skillIds"],
        ["sprint_speed_multiplicator"] = ["multiplicator"],
        ["stamina_consumption_body_parts_multiplicator"] = ["bodyPartTypes", "multiplicator"],
        ["stamina_restore_body_parts_multiplicator"] = ["bodyPartTypes", "multiplicator"],
        ["stamina_scale_body_parts"] = ["bodyPartTypes", "intValue"],
        ["stub"] = [],
        ["trader_prices_by_trader_multiplicator"] = ["traderIds", "tradeAction", "multiplicator"],
        ["unlucky"] = [],
    };

    private static readonly string[] Multipliers = ["multiplicator", "multiplicatorPrimary", "multiplicatorSecondary"];

    public static bool IsGameEffect(string effectId) => GameEffects.ContainsKey(effectId);

    /// <summary>What's wrong with an effect that's done by code, or null. Only an add-on knows what's right for its own effects.</summary>
    public string? ProblemOfCodeEffect(string effectId, JsonObject effect)
    {
        if (!SeasonFiles.Own.Contains(effectId)) return null;
        return effectId switch
        {
            Shortage.Id => shortage.Problem(effect),
            Trades.Id => trades.Problem(effect),
            BotLoot.Id => loot.Problem(effect),
            Market.Id => market.Problem(effect),
            SeasonTasks.Switch => null,
            _ when MoreEffects.All.Contains(effectId) => more.Problem(effectId, effect),
            MapSpawns.Extra or MapSpawns.Set or MapSpawns.Swap => spawns.Problem(effect),
            _ => throw new InvalidOperationException($"nothing checks the effect \"{effectId}\""),
        };
    }

    /// <summary>Throws if the game couldn't use the effect as it's written.</summary>
    public static void CheckGameEffect(string? effectId, JsonObject effect)
    {
        if (effectId is null) throw new SeasonMistake("an effect has no \"effectId\".");
        if (!GameEffects.TryGetValue(effectId, out var neededKeys))
            throw new SeasonMistake($"this version of the game has no effect called \"{effectId}\". If an add-on's code does it, list it under \"codeEffects\".");

        foreach (var key in neededKeys)
        {
            if (effect[key] is null) throw new SeasonMistake($"effect \"{effectId}\" needs \"{key}\".");
        }
        foreach (var key in Multipliers)
        {
            if (effect[key]?.GetValue<double>() is < 0 or > 100)
                throw new SeasonMistake($"effect \"{effectId}\" has a \"{key}\" outside 0 to 100.");
        }
        foreach (var skill in effect["skillIds"] as JsonArray ?? [])
        {
            if (!Enum.TryParse<SkillTypes>(skill!.GetValue<string>(), out _))
                throw new SeasonMistake($"there's no skill called \"{skill}\".");
        }
        if (effect["inRaidsOnly"] is { } inRaidsOnly)
        {
            if (effectId != "skill_experience_multiplicator") throw new SeasonMistake($"\"inRaidsOnly\" doesn't work for \"{effectId}\".");
            _ = inRaidsOnly.GetValue<bool>(); // throws if it's something else
        }
        if (effectId == "trader_prices_by_trader_multiplicator") CheckTradeAction(effect);
    }

    private static void CheckTradeAction(JsonObject effect)
    {
        var action = effect["tradeAction"]?.GetValue<string>().ToLowerInvariant();
        if (action is not ("buy" or "sell" or "repair" or "insurance" or "treatment"))
            throw new SeasonMistake($"\"tradeAction\" is \"buy\", \"repair\", \"insurance\" or \"treatment\", not \"{effect["tradeAction"]}\".");
    }
}
