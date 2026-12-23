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
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; } = new() { ["com.homelessginger.seasonalcharacter"] = new("^1.1.0") };
    public string? Url { get; init; }
    public bool? IsBundleMod { get; init; } = false;
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; }
}

/// <summary>An effect that happens once, when the character is created: more or less standing with every trader.</summary>
[Injectable]
public sealed class BadReputation : ICreationEffect
{
    public string EffectId => "example_trader_standing";

    public void OnCreate(PmcData pmc, JsonObject settings)
    {
        var change = settings["change"]!.GetValue<double>();
        foreach (var trader in pmc.TradersInfo!.Values) trader.Standing = Math.Round((trader.Standing ?? 0) + change, 2);
    }
}
