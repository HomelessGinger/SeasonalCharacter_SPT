using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Services.Locales;

namespace SeasonalCharacter.Server;

public record ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.homelessginger.seasonalcharacter";
    public string Name { get; init; } = "SeasonalCharacter";
    public string Author { get; init; } = "homelessginger";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.4.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.1");
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/HomelessGinger/SeasonalCharacter_SPT";
    public bool? IsBundleMod { get; init; } = false;
    public string License { get; init; } = "MIT";
    public bool HasPrepatcher { get; init; }
}

[Injectable(TypePriority = OnLoadOrder.PostLoad + 1)]
public sealed class SeasonalCharacterMod(
    SeasonData data, SeasonFiles files, MapSpawns spawns, Insurance insurance, Market market, CharacterSetup setup,
    LocaleService locale, IEnumerable<IRuntimePatch> patches, ISptLogger<SeasonalCharacterMod> logger) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var english = locale.GetLocaleDb("en");
        foreach (var perk in data.All)
        {
            if (english.TryGetValue($"{perk.Id} name", out var name)) data.Names[perk.Id.ToString()] = name;
        }
        files.Load(english);
        data.Handled.UnionWith(SeasonFiles.Own);
        spawns.FixTasks();
        insurance.Prepare();
        market.Prepare(english);
        EnablePatches();

        try { market.AddOffers(); }
        catch (Exception e) { logger.Error($"[Seasonal Character] couldn't add offers for the items a season's flea market allows: {e.Message}"); }
        await setup.AddToExisting();
        logger.Success($"[Seasonal Character] ready: {data.Personal.Count} to choose from, {data.Common.Count} for everyone");
    }

    /// <summary>One by one, so that a patch that doesn't fit this version of SPT only switches off its own part of the mod.</summary>
    private void EnablePatches()
    {
        foreach (var patch in patches.Where(p => p.GetType().Assembly == typeof(SeasonalCharacterMod).Assembly && !p.IsActive))
        {
            try { patch.Enable(); }
            catch (Exception e) { logger.Error($"[Seasonal Character] {patch.GetType().Name} doesn't work with this version of SPT, so its part of the mod is off: {e.Message}"); }
        }
    }
}
