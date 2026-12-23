using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Services.Image;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>
/// Adds modifiers from seasons/*.json. A file has the same shape as the game's own season data ("common" and "personal" lists),
/// so a future season can be dropped in as is. Names, pictures and mail can be written next to each modifier; HOW-TO.md explains it.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class SeasonFiles(SeasonData data, LocaleTable locales, ImageRouter images, ImageRouterService imageRoutes, TemplateTable templates, JsonUtil json, ISptLogger<SeasonFiles> logger)
{
    private const string ImageBase = "/files/seasonal-perks/";
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    /// Every effect this version of the game can read, with the values it can't do without. A missing number would be read as 0,
    /// which for a multiplier means "no running at all", and an unknown effect could stop the whole list from loading.
    /// </summary>
    private static readonly Dictionary<string, string[]> Effects = new()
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

    private readonly Dictionary<string, string> _text = [];

    [GeneratedRegex("^[0-9a-f]{24}$")] private static partial Regex GameId();

    private sealed class Problem(string message) : Exception(message);

    public void Load(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.GetFiles(folder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = System.IO.Path.GetFileName(file);
            try { LoadFile(file, System.IO.Path.Combine(folder, "images")); }
            catch (Exception e) when (e is JsonException or InvalidOperationException or IOException or Problem) { logger.Error($"[Seasonal Character] seasons/{name} couldn't be read, so it was skipped: {e.Message}"); }
        }
        if (_text.Count == 0) return;
        foreach (var language in locales.Global.Values)
            language.AddTransformer(words => { if (words is not null) foreach (var (k, v) in _text) words[k] = v; return words; });
    }

    private void LoadFile(string file, string pictures)
    {
        var root = JsonNode.Parse(File.ReadAllText(file), documentOptions: Lenient) as JsonObject ?? throw new Problem("it should start with { and hold \"common\" and \"personal\" lists.");
        if (root["enabled"]?.GetValue<bool>() == false) return;
        var season = root["season"]?.GetValue<string>() ?? System.IO.Path.GetFileNameWithoutExtension(file);
        if (root["common"] is null && root["personal"] is null) throw new Problem("it has no \"common\" or \"personal\" list.");
        if (root["text"] is JsonObject text) foreach (var (k, v) in text) _text[k] = v!.GetValue<string>();

        var byCode = (root["codeEffects"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToHashSet();
        if (byCode.FirstOrDefault(Effects.ContainsKey) is { } taken) throw new Problem($"\"codeEffects\" lists \"{taken}\", which the game already has. Pick another ID.");

        var added = new List<(SeasonalPerk Perk, List<string> Conflicts)>();
        foreach (var type in new[] { "common", "personal" })
            foreach (var node in root[type] as JsonArray ?? [])
            {
                var label = (node as JsonObject)?["name"]?.ToString() ?? (node as JsonObject)?["id"]?.ToString() ?? "a modifier";
                try { added.Add(Read(node as JsonObject ?? throw new Problem("it isn't a { } block"), type, season, pictures, byCode)); }
                catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or Problem) { logger.Warning($"[Seasonal Character] {season}: \"{label}\" was left out: {e.Message}"); }
            }

        foreach (var (perk, _) in added)
        {
            // The same ID as an existing modifier means "use this version instead".
            data.Common.RemoveAll(p => p.Id == perk.Id);
            data.Personal.RemoveAll(p => p.Id == perk.Id);
            (perk.Type == "common" ? data.Common : data.Personal).Add(perk);
        }
        foreach (var (perk, conflicts) in added)
            foreach (var other in conflicts)
            {
                var match = data.Personal.FirstOrDefault(p => p.Id.ToString() == other || data.NameOf(p).Equals(other, StringComparison.OrdinalIgnoreCase));
                if (match is null) { logger.Warning($"[Seasonal Character] {season}: \"{data.NameOf(perk)}\" conflicts with \"{other}\", which doesn't exist"); continue; }
                Exclude(perk, match);
                Exclude(match, perk);
            }
        logger.Info($"[Seasonal Character] {season}: added {added.Count(a => a.Perk.Type == "personal")} to choose from and {added.Count(a => a.Perk.Type == "common")} for everyone");
    }

    private static void Exclude(SeasonalPerk perk, SeasonalPerk other)
    {
        perk.MutuallyExclusiveSeasonalPerkIds ??= [];
        if (!perk.MutuallyExclusiveSeasonalPerkIds.Contains(other.Id)) perk.MutuallyExclusiveSeasonalPerkIds.Add(other.Id);
    }

    private (SeasonalPerk, List<string>) Read(JsonObject source, string type, string season, string pictures, HashSet<string> byCode)
    {
        var o = source.DeepClone().AsObject();
        string? Take(string key) { var v = o[key]?.GetValue<string>(); o.Remove(key); return v; }
        var (name, description, picture) = (Take("name"), Take("description"), Take("image"));
        var given = o["id"]?.GetValue<string>();
        var id = given is not null && GameId().IsMatch(given) ? given : MakeId($"{season}/{given ?? name ?? throw new Problem("it needs an \"id\" or a \"name\"")}");
        o["id"] = id;
        o["type"] = type;

        if (type == "common") o["points"] = null;
        else if (o["points"] is not JsonValue points || !points.TryGetValue<int>(out var worth) || worth == 0)
            throw new Problem("it needs \"points\": above 0 for a drawback, below 0 for a benefit.");

        var mail = o["mail"] as JsonObject; o.Remove("mail");
        var conflicts = (o["conflictsWith"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList(); o.Remove("conflictsWith");
        o["mutuallyExclusiveSeasonalPerkIds"] ??= new JsonArray();
        if (o["effects"] is not JsonArray effects) throw new Problem("it has no \"effects\" list.");
        var code = new List<JsonObject>();
        for (var i = 0; i < effects.Count; i++)
        {
            var effect = effects[i] as JsonObject ?? throw new Problem("an effect isn't a { } block");
            if (effect["effectId"]?.GetValue<string>() is { } effectId && byCode.Contains(effectId))
            {
                code.Add(effect);
                effects[i] = new JsonObject { ["effectId"] = "stub" };
            }
            else Check(effect, id, mail is not null);
        }
        o["imageUrl"] = Picture(picture, o["imageUrl"]?.GetValue<string>(), id, pictures);

        if (mail is not null) data.Mail[id] = ReadMail(mail);
        data.CodeEffects.Remove(id); // this modifier may replace one with the same ID
        if (code.Count > 0) data.CodeEffects[id] = code;
        if (name is not null) _text[$"{id} name"] = name;
        if (description is not null) _text[$"{id} description"] = description;
        if (_text.TryGetValue($"{id} name", out var known)) data.Names[id] = known;
        return (json.Deserialize<SeasonalPerk>(o.ToJsonString()) ?? throw new Problem("the game's format wasn't recognised"), conflicts);
    }

    private void Check(JsonObject effect, string perkId, bool hasMail)
    {
        var id = effect["effectId"]?.GetValue<string>() ?? throw new Problem("an effect has no \"effectId\".");
        if (!Effects.TryGetValue(id, out var needs)) throw new Problem($"this version of the game has no effect called \"{id}\". If an add-on's code does it, list it under \"codeEffects\".");
        foreach (var key in needs) if (effect[key] is null) throw new Problem($"effect \"{id}\" needs \"{key}\".");
        foreach (var key in new[] { "multiplicator", "multiplicatorPrimary", "multiplicatorSecondary" })
            if (effect[key] is JsonNode n && n.GetValue<double>() is < 0 or > 100) throw new Problem($"effect \"{id}\" has a \"{key}\" outside 0 to 100.");
        foreach (var skill in effect["skillIds"] as JsonArray ?? [])
            if (!Enum.TryParse<SkillTypes>(skill!.GetValue<string>(), out _)) throw new Problem($"there's no skill called \"{skill}\".");
        if (id != "scheduled_mail") return;
        if (hasMail) effect["mailTemplateId"] = perkId;
        else if (effect["mailTemplateId"]?.GetValue<string>() is not { } template || !data.Mail.ContainsKey(template))
            throw new Problem("it sends mail, but doesn't say what's in it. Add a \"mail\" block.");
        effect["periodUnixSeconds"] ??= 604800;
    }

    private Mail ReadMail(JsonObject mail)
    {
        var items = new Dictionary<string, int>();
        foreach (var (tpl, count) in mail["items"] as JsonObject ?? [])
        {
            if (!GameId().IsMatch(tpl) || !templates.Items.ContainsKey(new MongoId(tpl))) throw new Problem($"its mail has an item ID that doesn't exist: {tpl}");
            items[tpl] = Math.Max(1, count!.GetValue<int>());
        }
        return new Mail(mail["text"]?.GetValue<string>() ?? "", items, mail["once"]?.GetValue<bool>() ?? false);
    }

    /// <summary>A picture from seasons/images wins, then one SPT already has. Anything else falls back, since a missing one would show as an empty box.</summary>
    private string Picture(string? file, string? url, string id, string folder)
    {
        file ??= url is null ? null : System.IO.Path.GetFileName(url);
        if (file is not null && File.Exists(System.IO.Path.Combine(folder, System.IO.Path.GetFileName(file))))
        {
            images.AddRoute($"{ImageBase}{id}", System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, System.IO.Path.GetFileName(file))));
            return $"{ImageBase}{id}.png";
        }
        if (url is not null && imageRoutes.ExistsByKey(System.IO.Path.ChangeExtension(url, null).ToLowerInvariant())) return url;
        if (file is not null) logger.Warning($"[Seasonal Character] picture not found: seasons/images/{System.IO.Path.GetFileName(file)}");
        return data.FallbackImage;
    }

    private static string MakeId(string from) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(from.ToLowerInvariant())))[..24];
}
