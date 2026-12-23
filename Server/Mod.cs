using System.Text.Json;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Locales;

namespace SeasonalCharacter.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.homelessginger.seasonalcharacter";
    public string Name { get; init; } = "SeasonalCharacter";
    public string Author { get; init; } = "homelessginger";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.1.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/HomelessGinger/SeasonalCharacter_SPT";
    public bool? IsBundleMod { get; init; } = false;
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; }
}

public sealed class Config
{
    /// <summary>Season-wide modifiers every new character gets. Turn one off here and it disappears from the game too.</summary>
    public Dictionary<string, bool> CommonModifiers { get; set; } = [];
    /// <summary>Kord Breach, the season that comes with the game. Turn it off to use only the ones in the seasons folder.</summary>
    public bool BuiltInSeason { get; set; } = true;
    /// <summary>Modifiers whose effect only ever existed on the official servers. They would do nothing here, so they're hidden.</summary>
    public bool HideModifiersWithNoEffect { get; set; } = true;
    public int StreetTaxRoubles { get; set; } = 100_000;
}

/// <summary>What a scheduled_mail effect sends. The game only stores an ID for it; the official server knew the contents.</summary>
public sealed record Mail(string Text, Dictionary<string, int> Items, bool Once);

[Injectable(InjectionType.Singleton)]
public sealed class SeasonData(SeasonTable season)
{
    public Config Config { get; set; } = new();
    public string FallbackImage { get; } = season.Perks.Personal?.FirstOrDefault(p => p.Effects?.Any(e => e.EffectId == "stub") == true)?.ImageUrl ?? "";
    public Dictionary<string, Mail> Mail { get; } = [];
    public Dictionary<string, string> Names { get; } = new()
    {
        ["69c41a19cd28c936320a7523"] = "No Insurance", ["69c41a86383fc5c9ad03f3d5"] = "Handyman", ["69c41adf883efd5e3b09ccae"] = "Seasoned PMCs",
        ["69ce5d9296f3b267fa08f137"] = "Armor Shortage", ["69ce5e104e0a1c7ca20781c9"] = "Black Division", ["69ce5eb3e4b79de94a0d78c8"] = "No FiR for Hideout",
    };
    /// <summary>Effects done by an add-on's code, by modifier ID, exactly as written in the season file. The game only sees a placeholder for them.</summary>
    public Dictionary<string, List<JsonObject>> CodeEffects { get; } = [];

    /// <summary>For add-ons: IDs of effects your server code does, so players aren't told that the add-on is missing. ICreationEffect ones are known already.</summary>
    public HashSet<string> Handled { get; } = [];

    public string NameOf(SeasonalPerk p) => Names.GetValueOrDefault(p.Id.ToString(), p.Id.ToString());
    public List<SeasonalPerk> Common => season.Perks.Common ?? [];
    public List<SeasonalPerk> Personal => season.Perks.Personal ?? [];

    public IEnumerable<SeasonalPerkEffect> Effects(PmcData? pmc, string effectId)
    {
        if (pmc?.SeasonalPerks is not { Count: > 0 } mine) return [];
        var ids = mine.Select(x => x.ToString()).ToHashSet();
        return Common.Concat(Personal).Where(p => ids.Contains(p.Id.ToString())).SelectMany(p => p.Effects ?? []).Where(e => e.EffectId == effectId);
    }

    /// <summary>For add-ons: the settings of every effect with this ID that the character has.</summary>
    public IEnumerable<JsonObject> CodeEffectsOf(PmcData? pmc, string effectId) =>
        (pmc?.SeasonalPerks ?? []).SelectMany(id => CodeEffects.GetValueOrDefault(id.ToString()) ?? []).Where(e => e["effectId"]?.GetValue<string>() == effectId);

    public double Multiplier(PmcData? pmc, string effectId, string? skill = null) =>
        Effects(pmc, effectId).Where(e => skill is null || e.SkillIds?.Contains(skill) == true).Aggregate(1.0, (a, e) => a * (double)(e.Multiplicator ?? 1));
}

[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public sealed class SeasonalCharacterMod(SeasonData data, SeasonFiles files, LocaleService locale, IEnumerable<IRuntimePatch> patches, ISptLogger<SeasonalCharacterMod> logger) : IOnLoad
{
    // Neither the game nor SPT has any code behind these.
    private static readonly HashSet<string> NoEffect = ["Armor Shortage", "Black Division"];
    private static readonly HashSet<string> NoEffectIds = ["lucky", "unlucky"];

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var folder = System.IO.Path.GetDirectoryName(typeof(SeasonalCharacterMod).Assembly.Location)!;
        var file = System.IO.Path.Combine(folder, "config.json");
        try
        {
            if (File.Exists(file))
                data.Config = JsonSerializer.Deserialize<Config>(File.ReadAllText(file), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? new();
        }
        catch (JsonException e) { logger.Error($"[Seasonal Character] config.json has a mistake in it, so the defaults are in use: {e.Message}"); }

        data.Mail["69ce6921603956f0c003054c"] = new("Kappa Protocol: your secure container is attached. Don't lose it.", new() { ["5c093ca986f7740a1867ab12"] = 1 }, Once: true);
        data.Mail["69ce6b95603956f0c0030557"] = new("Some local Scavs left this for you. They say it's for keeping the peace.", new() { ["5449016a4bdc2d6f028b456f"] = data.Config.StreetTaxRoubles }, Once: false);
        var english = locale.GetLocaleDb("en");
        foreach (var p in data.Common.Concat(data.Personal)) if (english.TryGetValue($"{p.Id} name", out var name)) data.Names[p.Id.ToString()] = name;

        if (!data.Config.BuiltInSeason) { data.Common.Clear(); data.Personal.Clear(); }
        files.Load(System.IO.Path.Combine(folder, "seasons"));

        data.Common.RemoveAll(p => data.Config.CommonModifiers.TryGetValue(data.NameOf(p), out var on) && !on || data.Config.HideModifiersWithNoEffect && NoEffect.Contains(data.NameOf(p)));
        if (data.Config.HideModifiersWithNoEffect) data.Personal.RemoveAll(p => p.Effects?.Any(e => NoEffectIds.Contains(e.EffectId ?? "")) == true);

        foreach (var p in patches.Where(p => p.GetType().Assembly == typeof(SeasonalCharacterMod).Assembly && !p.IsActive))
            try { p.Enable(); }
            catch (Exception e) { logger.Error($"[Seasonal Character] {p.GetType().Name} doesn't work with this version of SPT, so its part of the mod is off: {e.Message}"); }
        logger.Success($"[Seasonal Character] ready: {data.Personal.Count} to choose from, {data.Common.Count} for everyone");
        return Task.CompletedTask;
    }
}
