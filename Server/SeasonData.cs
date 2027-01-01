using System.Text.Json;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>What a scheduled_mail effect sends. The game only stores an ID for it; the official server knew the contents.</summary>
public sealed record Mail(string Text, Dictionary<string, int> Items, bool Once)
{
    /// <summary>The ID under which a character notes when it was sent, if that's another one. The versions of a modifier share it.</summary>
    public string? Note { get; init; }

    /// <summary>Where the game has the text, which can be translated. Null for the two that don't come from a season file.</summary>
    public string? TextKey { get; init; }
}

/// <summary>The modifiers and what the season files say about them.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonData(SeasonTable season)
{
    /// <summary>The bear of "Underdog", which has no effect of its own. Another mod's list may have other modifiers without one.</summary>
    public string FallbackImage { get; } = FindFallback(season.Perks.Personal)?.ImageUrl ?? "";

    /// <summary>By mail template ID. The season files can replace these two, which only matter if their built-in modifiers are missing from the files.</summary>
    public Dictionary<string, Mail> Mail { get; } = new()
    {
        ["69ce6921603956f0c003054c"] = new(
            "Kappa Protocol: your secure container is attached. Don't lose it.",
            new() { ["5c093ca986f7740a1867ab12"] = 1 },
            Once: true),
        ["69ce6b95603956f0c0030557"] = new(
            "Some local Scavs left this for you. They say it's for keeping the peace.",
            new() { [Cash.Roubles] = 150_000, [Cash.Dollars] = 1_000, [Cash.Euros] = 1_000 },
            Once: false),
    };

    /// <summary>By modifier ID, in English.</summary>
    public Dictionary<string, string> Names { get; } = [];

    /// <summary>Effects done by an add-on's code, by modifier ID, exactly as written in the season file. The game only sees a placeholder for them.</summary>
    public Dictionary<string, List<JsonObject>> CodeEffects { get; } = [];

    /// <summary>For modifiers with several "allergy" effects: all of them, by modifier. The game only gets the first.</summary>
    public Dictionary<string, List<SeasonalPerkEffect>> Allergens { get; } = [];

    /// <summary>For add-ons: IDs of effects your server code does, so players aren't told that the add-on is missing. IModifierEffect ones are known already.</summary>
    public HashSet<string> Handled { get; } = [];

    /// <summary>What a season file says under "canUndo", by modifier ID. Only the ones that say anything.</summary>
    public Dictionary<string, bool> CanUndo { get; } = [];

    /// <summary>What a season file says under "addToExisting", by modifier ID. Only the ones that say anything.</summary>
    public Dictionary<string, bool> AddToExisting { get; } = [];

    /// <summary>IDs of common modifiers with "required" in their season file: they can't be switched off.</summary>
    public HashSet<string> Required { get; } = [];

    /// <summary>By ID of a common modifier: the one it can't be on without.</summary>
    public Dictionary<string, string> Needs { get; } = [];

    public SeasonChoice Seasons { get; } = new();

    public List<SeasonalPerk> Common => season.Perks.Common ?? [];
    public List<SeasonalPerk> Personal => season.Perks.Personal ?? [];
    internal IEnumerable<SeasonalPerk> All => Common.Concat(Personal);

    public string NameOf(SeasonalPerk p) => Names.GetValueOrDefault(p.Id.ToString(), p.Id.ToString());

    internal SeasonalPerk? Find(string? id) => All.FirstOrDefault(p => p.Id.ToString() == id);

    /// <summary>Whether what this modifier needs is among these, in any season's version. Also true if it doesn't need any.</summary>
    internal bool HasNeeded(SeasonalPerk perk, IEnumerable<SeasonalPerk> others) =>
        Find(Needs.GetValueOrDefault(perk.Id.ToString())) is not { } needed || others.Any(other => Seasons.Same(other, needed));

    /// <summary>The game's effects of one kind that the character has.</summary>
    public IEnumerable<SeasonalPerkEffect> Effects(PmcData? pmc, string effectId)
    {
        if (pmc?.SeasonalPerks is not { Count: > 0 } mine) return [];
        var ids = mine.Select(x => x.ToString()).ToHashSet();
        return All.Where(p => ids.Contains(p.Id.ToString())).SelectMany(p => p.Effects ?? []).Where(e => e.EffectId == effectId);
    }

    /// <summary>For add-ons: the settings of every effect with this ID that the character has.</summary>
    public IEnumerable<JsonObject> CodeEffectsOf(PmcData? pmc, string effectId) =>
        (pmc?.SeasonalPerks ?? [])
            .SelectMany(id => CodeEffects.GetValueOrDefault(id.ToString()) ?? [])
            .Where(e => IsEffect(e, effectId));

    /// <summary>Whether a modifier is only for a new character, because of what it does or how the game keeps it.</summary>
    public bool AtStartOnly(string modifier) => MoreEffects.AtStart.Any(e => Has(modifier, e));

    public bool Has(string modifier, string codeEffect) =>
        CodeEffects.GetValueOrDefault(modifier)?.Any(e => IsEffect(e, codeEffect)) == true;

    /// <param name="inRaid">Pass false for something that happens outside raids, which leaves out effects with "inRaidsOnly".</param>
    public double Multiplier(PmcData? pmc, string effectId, string? skill = null, bool inRaid = true) =>
        Effects(pmc, effectId)
            .Where(e => skill is null || e.SkillIds?.Contains(skill) == true)
            .Where(e => inRaid || !InRaidsOnly(e))
            .Aggregate(1.0, (product, e) => product * (double)(e.Multiplicator ?? 1));

    private static SeasonalPerk? FindFallback(List<SeasonalPerk>? personal) =>
        personal?.FirstOrDefault(p => p.Id == "6a578b8c5372fb646802e5fa")
        ?? personal?.FirstOrDefault(p => p.Effects?.Any(e => e.EffectId == "stub") == true);

    private static bool IsEffect(JsonObject effect, string effectId) => effect["effectId"]?.GetValue<string>() == effectId;

    // Not one of the game's own settings, so it's among the ones SPT doesn't know.
    private static bool InRaidsOnly(SeasonalPerkEffect e) =>
        e.ExtensionData?.TryGetValue("inRaidsOnly", out var on) == true && on is JsonElement { ValueKind: JsonValueKind.True } or true;
}
