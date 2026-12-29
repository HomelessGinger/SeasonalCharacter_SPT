using System.Reflection;
using System.Text.Json;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Services.Profile;

namespace SeasonalCharacter.Server;

[Injectable(InjectionType.Singleton)]
public sealed class CreateProfilePatch : AbstractPatch
{
    private static CharacterSetup _setup = null!;
    public CreateProfilePatch(CharacterSetup setup) => _setup = setup;

    protected override MethodBase GetTargetMethod() => typeof(CreateProfileService).GetMethod(nameof(CreateProfileService.CreateProfile))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, ProfileCreateRequestData request, ref ValueTask<string> __result) =>
        __result = _setup.Finish(__result, sessionId, Requested(request));

    /// <summary>What the game's modifier pages sent along. SPT doesn't know that part of the request.</summary>
    private static List<string> Requested(ProfileCreateRequestData request)
    {
        if (request.ExtensionData?.TryGetValue("seasonalPerkIds", out var raw) != true || raw is null) return [];
        var json = raw is JsonElement element ? element : JsonSerializer.SerializeToElement(raw);
        if (json.ValueKind != JsonValueKind.Array) return [];
        return json.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString()!)
            .Where(x => x != "")
            .Distinct()
            .ToList();
    }
}
