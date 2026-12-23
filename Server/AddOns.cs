using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>
/// For add-ons: an effect that changes a character once, when it's created. Implement it in a server mod and mark the class
/// [Injectable]. For effects that work later, take SeasonData in a constructor, add the effect's ID to Handled and ask CodeEffectsOf.
/// </summary>
public interface ICreationEffect
{
    /// <summary>The effectId used in the season file, where it's also listed under "codeEffects".</summary>
    string EffectId { get; }

    /// <param name="settings">The effect as written in the season file.</param>
    void OnCreate(PmcData pmc, JsonObject settings);
}

/// <summary>Tells the client half which modifiers have effects done by code. It asks once per game start.</summary>
[Injectable]
public sealed class AddOnRouter(JsonUtil json, SeasonData data, IEnumerable<ICreationEffect> server) : StaticRouter(json,
[
    new RouteAction<EmptyRequestData>("/seasonalcharacter/effects", (_, _, _, _, _) => new ValueTask<string>(new JsonObject
    {
        ["server"] = new JsonArray([.. server.Select(e => e.EffectId).Union(data.Handled).Select(e => (JsonNode)e)]),
        ["modifiers"] = new JsonObject(data.CodeEffects.Select(m => KeyValuePair.Create(m.Key, (JsonNode?)new JsonObject
        {
            ["name"] = data.Names.GetValueOrDefault(m.Key, m.Key),
            ["effects"] = new JsonArray([.. m.Value.Select(e => e.DeepClone())]),
        }))),
    }.ToJsonString())),
]);
