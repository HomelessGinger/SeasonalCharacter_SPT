using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Enums.Hideout;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>
/// The shorter effects this mod adds to the game's own: their IDs, and what their settings have to look like. The server half does the
/// first group, the client half the second.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class MoreEffects(TradersTable traders, TemplateTable templates, HideoutTable hideout, Insurance insurance)
{
    public const string EmptyStart = "empty_start", Standing = "trader_standing", NoRepairs = "trader_repair_disabled",
        Barter = "trader_barter_extra", KeepsFir = "container_keeps_fir", Hideout = "hideout_zones";
    private const string Bleeding = "bleeding_always_heavy", Aiming = "aim_strain", Reload = "reload_drops_magazine", Weight = "weight_limits",
        Jams = "malfunctions_known", Extract = "extra_scav_extract", NoScav = "scav_disabled", Lockpick = "padlock_picking",
        Phantoms = "phantom_sounds", Talk = "loose_tongue", Allergy = "allergy_random";

    public static readonly string[] All =
    [
        EmptyStart, Standing, NoRepairs, KeepsFir, Hideout, Deadline.Id, Bleeding, Aiming, Reload, Weight, Jams, Extract, NoScav, Lockpick,
        Phantoms, Talk, Allergy, Barter, Insurance.Id,
    ];

    /// <summary>
    /// What only makes sense for a new character. The game also has its own copy of the hideout, which it only asks for when it
    /// starts.
    /// </summary>
    public static readonly string[] AtStart = [EmptyStart, Hideout];

    /// <summary>The kinds of phantom sounds the client half knows.</summary>
    private static readonly string[] Sounds = ["steps", "voices", "whispers", "threats", "memories", "shots", "mortars", "rareWhispers"];

    /// <summary>What the client half notices that can make a character talk.</summary>
    private static readonly string[] Actions =
    [
        "shot", "damage_dealt", "damage_taken", "heavy_bleeding", "light_bleeding", "fracture", "ricochet", "rocket_launched",
        "weapon_malfunction", "magazine_load_started", "fire_mode_changed", "magazine_checked", "weapon_equipped", "item_picked_up",
        "medicine_use_started", "medicine_effect", "food_drink_use_started", "quest_item_plant_started", "world_interaction",
        "moving_in_bush", "grenade_thrown", "spawned", "gym_qte_succeeded",
    ];

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(string id, JsonObject effect) => id switch
    {
        Standing => StandingProblem(effect),
        KeepsFir => ContainersProblem(effect),
        Insurance.Id => insurance.Problem(effect),
        Barter => BarterProblem(effect),
        Allergy => NumberProblem(id, effect, "count", 1, 10),
        Talk => TalkProblem(effect),
        Deadline.Id => NumberProblem(id, effect, "days", 0.0001, 3650),
        Aiming => NumberProblem(id, effect, "seconds", 0, 600),
        Reload => NumberProblem(id, effect, "chance", 0, 100),
        Weight => NumberProblem(id, effect, "overweight", -1000, 1000) ?? NumberProblem(id, effect, "maximum", -1000, 1000),
        Extract => effect["count"] is { } count && count.GetValue<int>() < 1 ? $"effect \"{id}\" has a \"count\" below 1." : null,
        Hideout => ZonesProblem(effect),
        Lockpick => ItemsProblem(id, effect, "tools") ?? NumberProblem(id, effect, "seconds", 0, 600),
        Phantoms => PhantomsProblem(effect),
        _ => null,
    };

    private static string? NumberProblem(string id, JsonObject effect, string key, double from, double to)
    {
        if (effect[key] is not { } value) return $"effect \"{id}\" needs \"{key}\".";
        var number = value.GetValue<double>();
        return number >= from && number <= to ? null : $"effect \"{id}\" has a \"{key}\" outside {from} to {to}.";
    }

    /// <summary>For a list of items that may be left out.</summary>
    private string? ItemsProblem(string id, JsonObject effect, string key)
    {
        if (effect[key] is not (null or JsonArray)) return $"\"{key}\" of effect \"{id}\" should be a list.";
        foreach (var item in effect[key] as JsonArray ?? [])
        {
            if (!templates.HasItem(item?.GetValue<string>())) return $"there's no item with the ID \"{item}\".";
        }
        return null;
    }

    private string? StandingProblem(JsonObject effect)
    {
        if (effect["traderId"]?.GetValue<string>() is not { } trader) return $"effect \"{Standing}\" needs \"traderId\".";
        if (!traders.HasTrader(trader)) return $"there's no trader with the ID \"{trader}\".";
        return NumberProblem(Standing, effect, "standing", -100, 100);
    }

    private string? ContainersProblem(JsonObject effect)
    {
        // One of them has to exist. The others can be from a version of the game, or a mod, that isn't there.
        var anyExists = effect["containers"] is JsonArray containers && containers.Any(c => templates.HasItem(c?.GetValue<string>()));
        return anyExists ? null : ItemsProblem(KeepsFir, effect, "containers");
    }

    private string? BarterProblem(JsonObject effect)
    {
        if (effect["traderIds"] is not JsonArray { Count: > 0 } traderIds) return $"effect \"{Barter}\" needs \"traderIds\".";
        foreach (var trader in traderIds)
        {
            if (!traders.HasTrader(trader?.GetValue<string>())) return $"there's no trader with the ID \"{trader}\".";
        }
        return NumberProblem(Barter, effect, "count", 1, 100);
    }

    private static string? TalkProblem(JsonObject effect)
    {
        if (effect["lines"] is not JsonArray { Count: > 0 } lines) return $"effect \"{Talk}\" needs \"lines\".";
        foreach (var node in lines)
        {
            if (node is not JsonObject line || line["actions"] is not JsonArray { Count: > 0 } actions || line["phrases"] is not JsonArray { Count: > 0 })
            {
                return $"every line of \"{Talk}\" needs \"actions\" and \"phrases\".";
            }
            if (actions.FirstOrDefault(a => !Actions.Contains(a?.GetValue<string>())) is { } unknown)
            {
                return $"effect \"{Talk}\" doesn't know the action \"{unknown}\". There are {string.Join(", ", Actions)}.";
            }
            if (line["chance"]?.GetValue<double>() is not (>= 0 and <= 100)) return $"a line of \"{Talk}\" needs a \"chance\" from 0 to 100.";
        }
        return null;
    }

    private string? ZonesProblem(JsonObject effect)
    {
        if (effect["zones"] is not JsonObject { Count: > 0 } zones) return $"effect \"{Hideout}\" needs \"zones\".";
        foreach (var (zone, level) in zones)
        {
            var area = Enum.TryParse<HideoutAreas>(zone, out var type) ? hideout.Areas.FirstOrDefault(a => a.Type == type) : null;
            if (area is null) return $"there's no hideout zone called \"{zone}\".";
            var exists = level?.GetValue<int>() is { } number and > 0 && area.Stages?.ContainsKey(number.ToString()) == true;
            if (!exists) return $"the hideout zone \"{zone}\" has no level {level?.ToString() ?? "null"}.";
        }
        return null;
    }

    private static string? PhantomsProblem(JsonObject effect)
    {
        var wrong = NumberProblem(Phantoms, effect, "every", 1, 3600)
            ?? NumberProblem(Phantoms, effect, "chance", 0, 100)
            ?? OptionalNumber("chanceIncrease", 0, 100)
            ?? OptionalNumber("minSounds", 1, 20)
            ?? OptionalNumber("maxSounds", 1, 20)
            ?? OptionalNumber("within", 0, 600)
            ?? OptionalNumber("volume", 0, 1);
        if (wrong is not null) return wrong;

        var fewest = effect["minSounds"]?.GetValue<double>() ?? 1;
        var most = effect["maxSounds"]?.GetValue<double>() ?? 1;
        if (fewest > most) return $"effect \"{Phantoms}\" has more \"minSounds\" than \"maxSounds\".";

        if (effect["sounds"] is not JsonObject { Count: > 0 } sounds) return $"effect \"{Phantoms}\" needs \"sounds\".";
        foreach (var (sound, rule) in sounds)
        {
            if (!Sounds.Contains(sound)) return $"effect \"{Phantoms}\" doesn't know the sound \"{sound}\". There are {string.Join(", ", Sounds)}.";
            if (!IsSoundRule(rule)) return $"the sound \"{sound}\" of \"{Phantoms}\" needs a \"weight\" from 0 to 1000.";
        }
        return null;

        string? OptionalNumber(string key, double from, double to) =>
            effect[key] is null ? null : NumberProblem(Phantoms, effect, key, from, to);
    }

    private static bool IsSoundRule(JsonNode? rule) =>
        rule is JsonObject
        && rule["weight"]?.GetValue<double>() is >= 0 and <= 1000
        && !(rule["after"] is { } after && after.GetValue<double>() < 0);
}
