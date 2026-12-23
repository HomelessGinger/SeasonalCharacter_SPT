using System.Text.Json.Nodes;
using SeasonalCharacter.Server;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Mod;

namespace CodeEffectsExample.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.example.codeeffects";
    public string Name { get; init; } = "CodeEffects";
    public string Author { get; init; } = "Example";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.0.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; } = new() { ["com.homelessginger.seasonalcharacter"] = new("^1.0.0") };
    public string? Url { get; init; }
    public bool? IsBundleMod { get; init; } = false;
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; }
}

/// <summary>An effect that happens once, when the character gets the modifier: more or less standing with every trader.</summary>
[Injectable]
public sealed class BadReputation : IModifierEffect
{
    public string EffectId => "example_trader_standing";

    public void OnAdded(PmcData pmc, JsonObject settings) => Change(pmc, settings["change"]!.GetValue<double>());

    // The code knows how to put everything back, so other modifiers with this effect can be removed again.
    // "Bad Reputation" itself can't, because its season file says "canUndo": false.
    public bool CanUndo => true;
    public void OnRemoved(PmcData pmc, JsonObject settings) => Change(pmc, -settings["change"]!.GetValue<double>());

    private static void Change(PmcData pmc, double by)
    {
        foreach (var trader in pmc.TradersInfo!.Values) trader.Standing = Math.Round((trader.Standing ?? 0) + by, 2);
    }
}
