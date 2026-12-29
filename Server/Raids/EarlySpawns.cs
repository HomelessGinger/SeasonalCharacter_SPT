using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace SeasonalCharacter.Server;

/// <summary>Runs before other mods change the game's data, so that they find the season's bots and spawns in it.</summary>
[Injectable(TypePriority = OnLoadOrder.Preload - 1)]
public sealed class EarlySpawns(SeasonFiles files, BlackDivision blackDivision, MapSpawns spawns, ISptLogger<EarlySpawns> logger) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        try
        {
            blackDivision.Add();
            spawns.AddToMaps(files.Early(MapSpawns.Extra));
        }
        catch (Exception e)
        {
            logger.Error($"[Seasonal Character] couldn't add its bots to the maps: {e}");
        }
        return Task.CompletedTask;
    }
}
