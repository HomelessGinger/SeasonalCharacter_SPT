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
/// "Kord Breach.json" holds the game's own modifiers the same way, so those can be changed too. The game's data is what's left
/// when that file is missing or has a mistake in it.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class SeasonFiles(SeasonData data, LocaleTable locales, ImageRouter images, ImageRouterService imageRoutes, TemplateTable templates, MapSpawns spawns, Shortage shortage, Trades trades, BotLoot loot, Achievements achievements, JsonUtil json, ISptLogger<SeasonFiles> logger)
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

    /// <summary>Effects done by this mod's own code. They don't need to be listed under "codeEffects".</summary>
    public static readonly string[] Own = [MapSpawns.Extra, MapSpawns.Set, MapSpawns.Swap, Shortage.Id, Trades.Id, BotLoot.Id];

    private string? ProblemOf(string effectId, JsonObject effect) => effectId switch
    {
        Shortage.Id => shortage.Problem(effect),
        Trades.Id => trades.Problem(effect),
        BotLoot.Id => loot.Problem(effect),
        _ => spawns.Problem(effect),
    };

    private static readonly string Folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(typeof(SeasonFiles).Assembly.Location)!, "seasons");
    private List<(string Name, JsonObject Root)>? _seasons;

    /// <summary>The files in the order they count. The game's own season goes first, so the player's files can replace parts of it.</summary>
    private List<(string Name, JsonObject Root)> Seasons()
    {
        if (_seasons is not null) return _seasons;
        var seasons = new List<(string Name, JsonObject Root)>();
        SeasonDefaults.Apply(Folder, logger);
        if (!Directory.Exists(Folder)) return _seasons = seasons;
        foreach (var file in Directory.GetFiles(Folder, "*.json").Order(StringComparer.OrdinalIgnoreCase))
            Try(System.IO.Path.GetFileName(file), () => seasons.Add((System.IO.Path.GetFileName(file),
                JsonNode.Parse(File.ReadAllText(file), documentOptions: Lenient) as JsonObject ?? throw new Problem("it should start with { and hold \"common\" and \"personal\" lists."))));
        return _seasons = seasons.OrderBy(s => IsBuiltIn(s.Root) ? 0 : 1).ToList();
    }

    /// <summary>One kind of effect, straight from the files, for what has to happen before Load. Mistakes are skipped here, since Load reports them.</summary>
    public List<(string Modifier, JsonObject Effect)> Early(string effectId)
    {
        var found = new Dictionary<string, List<JsonObject>>();
        foreach (var (name, root) in Seasons())
            foreach (var node in new[] { "common", "personal" }.SelectMany(type => root[type] as JsonArray ?? []))
                try
                {
                    var on = root["enabled"]?.GetValue<bool>() != false;
                    if (node is not JsonObject modifier || !on && !IsBuiltIn(root)) continue;
                    var id = IdOf(modifier, NameOf(name, root), root);
                    found[id] = !on || modifier["enabled"]?.GetValue<bool>() == false ? []
                        : (modifier["effects"] as JsonArray ?? []).OfType<JsonObject>().Where(e => e["effectId"]?.GetValue<string>() == effectId).ToList();
                }
                catch (Exception e) when (e is InvalidOperationException or FormatException or Problem) { }
        return found.SelectMany(m => m.Value.Select(e => (m.Key, e))).ToList();
    }

    public void Load(IReadOnlyDictionary<string, string> english)
    {
        // SPT's own data is the first season, which its file goes over once more.
        foreach (var p in data.Common.Concat(data.Personal)) data.Seasons.SeasonOf[p.Id.ToString()] = FirstSeason;
        data.Seasons.First = FirstSeason;
        foreach (var (name, root) in Seasons()) Try(name, () => LoadSeason(name, root, System.IO.Path.Combine(Folder, "images")));
        Connect(english);

        // Text that wasn't changed stays the game's own, which is translated.
        foreach (var key in _text.Keys.Where(k => english.GetValueOrDefault(k) == _text[k]).ToList()) _text.Remove(key);
        foreach (var language in locales.Global.Values)
            language.AddTransformer(words =>
            {
                if (words is null) return words;
                foreach (var (k, from) in _sameText) if (words.TryGetValue(from, out var known)) words[k] = known;
                foreach (var (k, v) in _text) words[k] = v;
                // The game has no text for the first line of its message about a new achievement, and would show this name.
                if (words.TryGetValue("Achievements/Tab/SeasonalRarity", out var seasonal)) words.TryAdd("AchievementUnlocked", seasonal);
                return words;
            });
    }

    private void Try(string file, Action load)
    {
        try { load(); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or IOException or Problem) { logger.Error($"[Seasonal Character] seasons/{file} couldn't be read, so it was skipped: {e.Message}"); }
    }

    private static bool IsBuiltIn(JsonObject root) => root["builtIn"] is JsonValue v && v.TryGetValue<bool>(out var yes) && yes;

    private void LoadSeason(string fileName, JsonObject root, string pictures)
    {
        var on = root["enabled"]?.GetValue<bool>() != false;
        if (!on && !IsBuiltIn(root)) return;
        var season = NameOf(fileName, root);
        var seasonId = IsSeason(root) ? SeasonChoice.IdOf(season) : null;
        if (root["common"] is null && root["personal"] is null) throw new Problem("it has no \"common\" or \"personal\" list.");
        if (root["text"] is JsonObject text) foreach (var (k, v) in text) _text[k] = v!.GetValue<string>();

        var byCode = (root["codeEffects"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToHashSet();
        if (byCode.FirstOrDefault(Effects.ContainsKey) is { } taken) throw new Problem($"\"codeEffects\" lists \"{taken}\", which the game already has. Pick another ID.");
        byCode.UnionWith(Own);

        var added = new List<SeasonalPerk>();
        foreach (var type in new[] { "common", "personal" })
            foreach (var node in root[type] as JsonArray ?? [])
            {
                var label = (node as JsonObject)?["name"]?.ToString() ?? (node as JsonObject)?["id"]?.ToString() ?? "a modifier";
                try
                {
                    var source = node as JsonObject ?? throw new Problem("it isn't a { } block");
                    if (on && source["enabled"]?.GetValue<bool>() != false) { added.Add(Read(source, type, season, pictures, byCode, root)); continue; }
                    var hidden = IdOf(source, season, root);
                    data.Common.RemoveAll(p => p.Id.ToString() == hidden);
                    data.Personal.RemoveAll(p => p.Id.ToString() == hidden);
                    data.Names[hidden] = label; // so that a conflict with it isn't reported as a mistake
                }
                catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or Problem) { logger.Warning($"[Seasonal Character] {season}: \"{label}\" {(Existing((node as JsonObject)?["id"]?.ToString()) is null ? "was left out" : "wasn't changed")}: {e.Message}"); }
            }

        foreach (var perk in added)
        {
            if (seasonId is not null) data.Seasons.SeasonOf[perk.Id.ToString()] = seasonId;
            // The same ID as an existing modifier means "use this version instead", in the same place.
            var list = perk.Type == "common" ? data.Common : data.Personal;
            var at = list.FindIndex(p => p.Id == perk.Id);
            if (at >= 0) { list[at] = perk; continue; }
            data.Common.RemoveAll(p => p.Id == perk.Id);
            data.Personal.RemoveAll(p => p.Id == perk.Id);
            list.Add(perk);
        }
        if (on) foreach (var node in root["achievements"] as JsonArray ?? [])
            if ((node is JsonObject source ? achievements.Add(source, seasonId) : "an achievement isn't a { } block") is { } wrong) logger.Warning($"[Seasonal Character] {season}: {wrong}, so it was left out");
        logger.Info($"[Seasonal Character] {season}: {added.Count(p => p.Type == "personal")} to choose from and {added.Count(p => p.Type == "common")} for everyone");
        if (seasonId is not null)
        {
            // A season can be split over several files.
            if (on && data.Seasons.All.All(s => s.Id != seasonId)) data.Seasons.All.Add(SeasonOf(seasonId, season, root, pictures));
        }
        else if (added.Count(p => !data.Seasons.SeasonOf.ContainsKey(p.Id.ToString())) is > 0 and var own) data.Seasons.AddOns.Add((season, own));
    }

    private SeasonalPerk? Existing(string? id) => data.Common.Concat(data.Personal).FirstOrDefault(p => p.Id.ToString() == id);

    private string IdOf(JsonObject source, string season, JsonObject root)
    {
        var given = source["id"]?.GetValue<string>();
        // Two seasons can have the same modifier. It keeps its ID in the older one, where characters may have it already.
        return given is not null && GameId().IsMatch(given) && (!IsSeason(root) || Owner(given, season) == SeasonChoice.IdOf(season)) ? given : SeasonChoice.MakeId($"{season}/{given ?? source["name"]?.GetValue<string>() ?? throw new Problem("it needs an \"id\" or a \"name\"")}");
    }

    /// <summary>What a modifier says about others, for when all files are read.</summary>
    /// <param name="Given">The game's ID for it, which the modifier itself doesn't have if an older season does.</param>
    private sealed record Link(string Given, string? SameAs, List<string> Conflicts, string Season);
    private readonly Dictionary<string, Link> _links = [];
    private readonly Dictionary<string, string> _sameText = [];

    private static string NameOf(string file, JsonObject root) => root["season"]?.GetValue<string>() ?? System.IO.Path.GetFileNameWithoutExtension(file);
    private static bool IsSeason(JsonObject root) => root["isSeason"] is JsonValue v && v.TryGetValue<bool>(out var yes) ? yes : IsBuiltIn(root);
    private static int? NumberOf(JsonObject root) => root["number"]?.GetValue<int>() ?? (IsBuiltIn(root) ? 1 : null);
    private Season SeasonOf(string id, string name, JsonObject root, string pictures)
    {
        var logo = root["logo"]?.GetValue<string>();
        if (logo is not null)
        {
            var url = Picture(logo, null, id, pictures);
            logo = url == data.FallbackImage ? null : url;
        }
        return new(id, NumberOf(root), name, root["tag"]?.GetValue<string>() ?? (NumberOf(root) is { } n ? $"S{n}" : Short(name)), logo is null && IsBuiltIn(root) && NumberOf(root) == 1, logo, root["description"]?.GetValue<string>());
    }

    /// <summary>For the cards, which have little room.</summary>
    private static string Short(string name) => name.Length <= 12 ? name : string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(4).Select(w => char.ToUpperInvariant(w[0])));

    /// <summary>The season SPT's own data belongs to.</summary>
    private string FirstSeason => _first ??= SeasonChoice.IdOf(Seasons().Where(s => IsBuiltIn(s.Root) && NumberOf(s.Root) == 1).Select(s => NameOf(s.Name, s.Root)).FirstOrDefault() ?? "Kord Breach");
    private string? _first;

    private Dictionary<string, string>? _owners;
    private string Owner(string id, string season)
    {
        if (_owners is null)
        {
            _owners = [];
            foreach (var p in data.Common.Concat(data.Personal)) _owners[p.Id.ToString()] = FirstSeason;
            foreach (var (name, root) in Seasons().Where(s => IsSeason(s.Root)))
                foreach (var node in new[] { "common", "personal" }.SelectMany(type => root[type] as JsonArray ?? []))
                    if ((node as JsonObject)?["id"] is JsonValue v && v.TryGetValue<string>(out var given)) _owners.TryAdd(given, SeasonChoice.IdOf(NameOf(name, root)));
        }
        return _owners.GetValueOrDefault(id) ?? SeasonChoice.IdOf(season);
    }

    /// <summary>Finds the modifiers that are in several seasons, and the ones that can't be combined. That takes all files, so it's done last.</summary>
    private void Connect(IReadOnlyDictionary<string, string> english)
    {
        var seasons = data.Seasons;
        if (!seasons.All.Any(s => s.Id == FirstSeason) && seasons.SeasonOf.ContainsValue(FirstSeason) && data.Common.Concat(data.Personal).Any(p => seasons.SeasonOf.GetValueOrDefault(p.Id.ToString()) == FirstSeason))
            seasons.All.Add(new(FirstSeason, 1, "Kord Breach", "S1", true, null, null));
        var sorted = seasons.All.OrderBy(s => s.Number ?? int.MaxValue).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        seasons.All.Clear();
        seasons.All.AddRange(sorted);

        string Id(SeasonalPerk p) => p.Id.ToString();
        string Given(SeasonalPerk p) => _links.GetValueOrDefault(Id(p))?.Given ?? Id(p);
        string? In(SeasonalPerk p) => seasons.SeasonOf.GetValueOrDefault(Id(p));
        bool Is(SeasonalPerk p, string name) => Id(p) == name || Given(p) == name || data.NameOf(p).Equals(name, StringComparison.OrdinalIgnoreCase);

        foreach (var list in new[] { data.Common, data.Personal })
        {
            var groups = new List<List<SeasonalPerk>>();
            foreach (var perk in list.Where(p => In(p) is not null).OrderBy(p => sorted.FindIndex(s => s.Id == In(p))))
            {
                string? Same(SeasonalPerk p) => _links.GetValueOrDefault(Id(p))?.SameAs;
                var group = groups.FirstOrDefault(g => g.All(o => In(o) != In(perk)) && g.Any(o => Given(o) == Given(perk) || Is(o, Same(perk) ?? data.NameOf(perk)) || Same(o) is { } theirs && Is(perk, theirs)));
                if (group is null) groups.Add([perk]);
                else group.Add(perk);
            }
            foreach (var group in groups.Where(g => g.Count > 1))
            {
                var versions = group.Select(Id).ToList();
                foreach (var perk in group)
                {
                    seasons.Versions[Id(perk)] = versions;
                    if (perk.ImageUrl == data.FallbackImage) perk.ImageUrl = group.FirstOrDefault(p => p.ImageUrl != data.FallbackImage)?.ImageUrl ?? perk.ImageUrl;
                    // The game has translations for its own IDs, which are right for a version that's called the same.
                    foreach (var part in new[] { "name", "description" })
                    {
                        var (mine, first) = ($"{Id(perk)} {part}", $"{versions[0]} {part}");
                        if (mine == first) continue;
                        if (english.TryGetValue(first, out var text) && _text.GetValueOrDefault(first, text) == text)
                        {
                            if (_text.GetValueOrDefault(mine, text) != text) continue;
                            _text.Remove(mine);
                            _sameText[mine] = first;
                        }
                        else if (_text.TryGetValue(first, out var changed)) _text.TryAdd(mine, changed);
                    }
                }
            }
        }

        List<SeasonalPerk> VersionsOf(SeasonalPerk p) => seasons.Versions.TryGetValue(Id(p), out var all) ? data.Personal.Where(o => all.Contains(Id(o))).ToList() : [p];
        foreach (var perk in data.Personal.ToList())
        {
            foreach (var version in VersionsOf(perk)) if (version != perk) Exclude(perk, version);
            if (!_links.TryGetValue(Id(perk), out var link)) continue;
            foreach (var name in link.Conflicts)
            {
                var others = data.Personal.Where(p => p != perk && Is(p, name)).ToList();
                if (others.Count == 0 && !data.Names.Any(n => n.Key == name || n.Value.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    logger.Warning($"[Seasonal Character] {link.Season}: \"{data.NameOf(perk)}\" conflicts with \"{name}\", which doesn't exist");
                // Within a season its own rules count. Between seasons, a conflict in one of them is enough.
                foreach (var version in VersionsOf(perk))
                    foreach (var other in others.SelectMany(VersionsOf).Distinct().Where(o => version == perk || In(o) is null || In(o) != In(version)))
                    {
                        if (version == other) continue;
                        Exclude(version, other);
                        Exclude(other, version);
                    }
            }
        }
    }

    private static void Exclude(SeasonalPerk perk, SeasonalPerk other)
    {
        perk.MutuallyExclusiveSeasonalPerkIds ??= [];
        if (!perk.MutuallyExclusiveSeasonalPerkIds.Contains(other.Id)) perk.MutuallyExclusiveSeasonalPerkIds.Add(other.Id);
    }

    private SeasonalPerk Read(JsonObject source, string type, string season, string pictures, HashSet<string> byCode, JsonObject root)
    {
        var id = IdOf(source, season, root);
        var given = source["id"]?.GetValue<string>() is { } own && GameId().IsMatch(own) ? own : id;
        var o = source.DeepClone().AsObject();
        string? Take(string key) { var v = o[key]?.GetValue<string>(); o.Remove(key); return v; }
        var (name, description, picture) = (Take("name"), Take("description"), Take("image"));
        o.Remove("enabled");
        o["id"] = id;
        o["type"] = type;

        if (type == "common") o["points"] = null;
        else if (o["points"] is not JsonValue points || !points.TryGetValue<int>(out var worth) || worth == 0)
            throw new Problem("it needs \"points\": above 0 for a drawback, below 0 for a benefit.");

        var undo = o["canUndo"]?.GetValue<bool>(); o.Remove("canUndo");
        var existing = o["addToExisting"]?.GetValue<bool>(); o.Remove("addToExisting");
        if (existing is not null && type != "common") throw new Problem("\"addToExisting\" only works for common modifiers.");
        var required = o["required"]?.GetValue<bool>() == true; o.Remove("required");
        if (required && type != "common") throw new Problem("\"required\" only works for common modifiers.");
        var mail = o["mail"] as JsonObject; o.Remove("mail");
        var conflicts = (o["conflictsWith"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList(); o.Remove("conflictsWith");
        var sameAs = Take("sameAs");
        conflicts.AddRange((o["mutuallyExclusiveSeasonalPerkIds"] as JsonArray ?? []).Select(x => x!.GetValue<string>()));
        o["mutuallyExclusiveSeasonalPerkIds"] = new JsonArray();
        var value = new JsonArray(o["points"]?.DeepClone(), o["effects"]?.DeepClone(), mail?.DeepClone()).ToJsonString();
        if (o["effects"] is not JsonArray effects) throw new Problem("it has no \"effects\" list.");
        var (code, letters) = (new List<JsonObject>(), new List<string>());
        for (var i = 0; i < effects.Count; i++)
        {
            var effect = effects[i] as JsonObject ?? throw new Problem("an effect isn't a { } block");
            if (effect["effectId"]?.GetValue<string>() is { } effectId && byCode.Contains(effectId))
            {
                var wrong = Own.Contains(effectId) ? ProblemOf(effectId, effect) : null;
                // These come in long lists, so a slip in one shouldn't take the whole modifier with it.
                if (wrong is not null && (effectId is Trades.Id or BotLoot.Id)) logger.Warning($"[Seasonal Character] {season}: one \"{effectId}\" of \"{name ?? id}\" was left out: {wrong}");
                else if (wrong is not null) throw new Problem(wrong);
                else code.Add(effect);
                effects[i] = new JsonObject { ["effectId"] = "stub" };
            }
            else Check(effect, id, mail is not null, letters);
        }
        o["imageUrl"] = Picture(picture, o["imageUrl"]?.GetValue<string>() ?? (picture is null ? (Existing(id) ?? Existing(given))?.ImageUrl : null), id, pictures);

        if (mail is not null) foreach (var letter in letters) data.Mail[letter] = ReadMail(mail);
        data.CanUndo.Remove(id);
        if (undo is { } can) data.CanUndo[id] = can;
        data.AddToExisting.Remove(id);
        if (existing is { } give) data.AddToExisting[id] = give;
        data.Required.Remove(id);
        if (required) data.Required.Add(id);
        data.CodeEffects.Remove(id); // this modifier may replace one with the same ID
        if (code.Count > 0) data.CodeEffects[id] = code;
        if (name is not null) _text[$"{id} name"] = name;
        if (description is not null) _text[$"{id} description"] = description;
        if (_text.TryGetValue($"{id} name", out var known)) data.Names[id] = known;
        else if (given != id && data.Names.TryGetValue(given, out known)) data.Names[id] = known;
        var perk = json.Deserialize<SeasonalPerk>(o.ToJsonString()) ?? throw new Problem("the game's format wasn't recognised");
        data.Seasons.Values[id] = value;
        _links[id] = new(given, sameAs, conflicts, season);
        return perk;
    }

    private void Check(JsonObject effect, string perkId, bool hasMail, List<string> letters)
    {
        var id = effect["effectId"]?.GetValue<string>() ?? throw new Problem("an effect has no \"effectId\".");
        if (!Effects.TryGetValue(id, out var needs)) throw new Problem($"this version of the game has no effect called \"{id}\". If an add-on's code does it, list it under \"codeEffects\".");
        foreach (var key in needs) if (effect[key] is null) throw new Problem($"effect \"{id}\" needs \"{key}\".");
        foreach (var key in new[] { "multiplicator", "multiplicatorPrimary", "multiplicatorSecondary" })
            if (effect[key] is JsonNode n && n.GetValue<double>() is < 0 or > 100) throw new Problem($"effect \"{id}\" has a \"{key}\" outside 0 to 100.");
        foreach (var skill in effect["skillIds"] as JsonArray ?? [])
            if (!Enum.TryParse<SkillTypes>(skill!.GetValue<string>(), out _)) throw new Problem($"there's no skill called \"{skill}\".");
        if (id != "scheduled_mail") return;
        if (hasMail) letters.Add((effect["mailTemplateId"] ??= perkId).GetValue<string>());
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
}
