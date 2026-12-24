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
    public SemanticVersioning.Version Version { get; init; } = new("1.3.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/HomelessGinger/SeasonalCharacter_SPT";
    public bool? IsBundleMod { get; init; } = false;
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; }
}

/// <summary>What a scheduled_mail effect sends. The game only stores an ID for it; the official server knew the contents.</summary>
public sealed record Mail(string Text, Dictionary<string, int> Items, bool Once);

[Injectable(InjectionType.Singleton)]
public sealed class SeasonData(SeasonTable season)
{
    public string FallbackImage { get; } = season.Perks.Personal?.FirstOrDefault(p => p.Effects?.Any(e => e.EffectId == "stub") == true)?.ImageUrl ?? "";
    /// <summary>By mail template ID. The season files can replace these two, which only matter if their built-in modifiers are missing from the files.</summary>
    public Dictionary<string, Mail> Mail { get; } = new()
    {
        ["69ce6921603956f0c003054c"] = new("Kappa Protocol: your secure container is attached. Don't lose it.", new() { ["5c093ca986f7740a1867ab12"] = 1 }, Once: true),
        ["69ce6b95603956f0c0030557"] = new("Some local Scavs left this for you. They say it's for keeping the peace.", new() { ["5449016a4bdc2d6f028b456f"] = 150_000, ["5696686a4bdc2da3298b456a"] = 1_000, ["569668774bdc2da2298b4568"] = 1_000 }, Once: false),
    };
    public Dictionary<string, string> Names { get; } = [];
    /// <summary>Effects done by an add-on's code, by modifier ID, exactly as written in the season file. The game only sees a placeholder for them.</summary>
    public Dictionary<string, List<JsonObject>> CodeEffects { get; } = [];

    /// <summary>For add-ons: IDs of effects your server code does, so players aren't told that the add-on is missing. IModifierEffect ones are known already.</summary>
    public HashSet<string> Handled { get; } = [];

    /// <summary>What a season file says under "canUndo", by modifier ID. Only the ones that say anything.</summary>
    public Dictionary<string, bool> CanUndo { get; } = [];

    /// <summary>What a season file says under "addToExisting", by modifier ID. Only the ones that say anything.</summary>
    public Dictionary<string, bool> AddToExisting { get; } = [];

    /// <summary>IDs of common modifiers with "required" in their season file: they can't be switched off.</summary>
    public HashSet<string> Required { get; } = [];

    public SeasonChoice Seasons { get; } = new();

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
public sealed class SeasonalCharacterMod(SeasonData data, SeasonFiles files, MapSpawns spawns, CharacterSetup setup, LocaleService locale, IEnumerable<IRuntimePatch> patches, ISptLogger<SeasonalCharacterMod> logger) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var english = locale.GetLocaleDb("en");
        foreach (var p in data.Common.Concat(data.Personal)) if (english.TryGetValue($"{p.Id} name", out var name)) data.Names[p.Id.ToString()] = name;
        files.Load(english);
        data.Handled.UnionWith(SeasonFiles.Own);
        spawns.FixTasks();

        foreach (var p in patches.Where(p => p.GetType().Assembly == typeof(SeasonalCharacterMod).Assembly && !p.IsActive))
            try { p.Enable(); }
            catch (Exception e) { logger.Error($"[Seasonal Character] {p.GetType().Name} doesn't work with this version of SPT, so its part of the mod is off: {e.Message}"); }
        await setup.AddToExisting();
        logger.Success($"[Seasonal Character] ready: {data.Personal.Count} to choose from, {data.Common.Count} for everyone");
    }
}
