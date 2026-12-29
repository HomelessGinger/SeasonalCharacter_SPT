using System.Reflection;
using System.Text.RegularExpressions;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Callbacks;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Hideout;
using SPTarkov.Server.Core.Models.Spt.Servers;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

[Injectable(InjectionType.Singleton)]
public sealed class CraftTimePatch : AbstractPatch
{
    private static SeasonData _data = null!;
    public CraftTimePatch(SeasonData data) => _data = data;

    protected override MethodBase GetTargetMethod() => typeof(HideoutHelper)
        .GetMethod("GetAdjustedCraftTimeWithSkills", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!;

    [PatchPostfix]
    public static void Postfix(PmcData pmcData, ref int? __result)
    {
        if (__result is { } seconds) __result = (int)Math.Round(seconds * _data.Multiplier(pmcData, "craft_time_multiplicator"));
    }
}

/// <summary>No FiR for Hideout. The game reads the requirement from this list, which it asks for once a character is chosen.</summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class HideoutFirPatch : AbstractPatch
{
    private static SeasonData _data = null!;
    private static SaveServer _saves = null!;
    private static HttpResponseUtil _http = null!;
    private static Lazy<List<HideoutArea>?> _relaxed = null!;

    public HideoutFirPatch(SeasonData data, SaveServer saves, HttpResponseUtil http, HideoutTable hideout, JsonUtil json)
    {
        _data = data;
        _saves = saves;
        _http = http;
        // A copy, because other characters still need the original.
        _relaxed = new(() => json.Deserialize<List<HideoutArea>>(Required().Replace(json.Serialize(hideout.Areas) ?? "[]", "$1false")));
    }

    [GeneratedRegex("(\"isSpawnedInSession\"\\s*:\\s*)true")] private static partial Regex Required();

    protected override MethodBase GetTargetMethod() => typeof(DataCallbacks).GetMethod(nameof(DataCallbacks.GetHideoutAreas))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionID, ref ValueTask<StreamedJsonBody> __result)
    {
        if (!_data.Effects(_saves.FindPmc(sessionID), "hideout_fir").Any(e => e.Mode == "not_require")) return;
        if (_relaxed.Value is { Count: > 0 } areas) __result = new(_http.GetStreamedBody(areas));
    }
}
