using System.Reflection;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Services.InRaid;

namespace SeasonalCharacter.Server;

[Injectable(InjectionType.Singleton)]
public sealed class RaidSpawnsPatch : AbstractPatch
{
    private static MapSpawns _spawns = null!;
    private static ISptLogger<RaidSpawnsPatch> _logger = null!;

    public RaidSpawnsPatch(MapSpawns spawns, ISptLogger<RaidSpawnsPatch> logger)
    {
        _spawns = spawns;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod() =>
        typeof(LocationLifecycleService).GetMethod(nameof(LocationLifecycleService.GenerateLocationAndLoot))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, LocationBase __result)
    {
        try
        {
            _spawns.Prepare(sessionId, __result);
        }
        catch (Exception e)
        {
            _logger.Error($"[Seasonal Character] couldn't fit the map's spawns to the character: {e}");
        }
    }
}
