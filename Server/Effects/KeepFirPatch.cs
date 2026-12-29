using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Services.InRaid;

namespace SeasonalCharacter.Server;

/// <summary>
/// container_keeps_fir: what's in the secure container stays Found in Raid when a raid ends badly. SPT takes that away in two
/// places.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class KeepFirPatch : AbstractPatch
{
    private static SeasonData _data = null!;
    public KeepFirPatch(SeasonData data) => _data = data;

    protected override MethodBase GetTargetMethod() =>
        typeof(LocationLifecycleService).GetMethod("HandlePostRaidPmc", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    [PatchPrefix]
    public static void Prefix(SptProfile fullServerProfile, EndLocalRaidRequestData request, out HashSet<string>? __state)
    {
        __state = null;
        var effects = _data.CodeEffectsOf(fullServerProfile.CharacterData?.PmcData, MoreEffects.KeepsFir).ToList();
        if (effects.Count == 0 || request.Results?.Profile?.Inventory?.Items is not { } items) return;
        var container = items.FirstOrDefault(i => i.SlotId == "SecuredContainer");
        if (container is null || !effects.Any(e => IsFor(e, container.Template))) return;
        __state = FoundInRaid(items, container);
    }

    [PatchPostfix]
    public static void Postfix(SptProfile fullServerProfile, HashSet<string>? __state)
    {
        if (__state is not { Count: > 0 }) return;
        foreach (var item in fullServerProfile.CharacterData!.PmcData!.Inventory!.Items!)
        {
            if (item.Upd is { } upd && __state.Contains(item.Id.ToString())) upd.SpawnedInSession = true;
        }
    }

    /// <summary>Without a list the effect is for every secure container.</summary>
    private static bool IsFor(JsonObject effect, MongoId container) =>
        effect["containers"] is not JsonArray listed || listed.Any(c => c!.GetValue<string>() == container.ToString());

    /// <summary>The IDs of everything inside that was found in this raid, however deep.</summary>
    private static HashSet<string> FoundInRaid(List<Item> items, Item container)
    {
        var children = items.ToLookup(i => i.ParentId?.ToString() ?? "");
        var found = new HashSet<string>();
        var open = new Queue<Item>([container]);
        while (open.TryDequeue(out var parent))
        {
            foreach (var item in children[parent.Id.ToString()])
            {
                if (item.Upd?.SpawnedInSession == true) found.Add(item.Id.ToString());
                open.Enqueue(item);
            }
        }
        return found;
    }
}
