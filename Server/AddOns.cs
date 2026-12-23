using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>
/// For add-ons: an effect that changes a character once, when it gets the modifier. Implement it in a server mod and mark the
/// class [Injectable]. For effects that work all the time, take SeasonData in a constructor, add the effect's ID to Handled and
/// ask CodeEffectsOf.
/// </summary>
public interface IModifierEffect
{
    /// <summary>The effectId used in the season file, where it's also listed under "codeEffects".</summary>
    string EffectId { get; }

    /// <summary>Runs when the character is created with the modifier, or gets it later.</summary>
    /// <param name="settings">The effect as written in the season file.</param>
    void OnAdded(PmcData pmc, JsonObject settings);

    /// <summary>Return true if OnRemoved puts everything back. Otherwise players can't remove the modifier once they have it, unless the season file sets "canUndo" to true.</summary>
    bool CanUndo => false;

    /// <summary>Runs when the player removes the modifier.</summary>
    void OnRemoved(PmcData pmc, JsonObject settings) { }
}

public sealed record EditRequest : IRequestData
{
    /// <summary>IDs of every modifier the character should have from now on.</summary>
    [JsonPropertyName("modifiers")] public List<string>? Modifiers { get; set; }
}

/// <summary>What the client half asks for: once per game start what it needs to know about the modifiers, at each raid whether its spawns were changed, and a change when the player saves one.</summary>
[Injectable]
public sealed class ModRouter(JsonUtil json, SeasonData data, CharacterSetup setup, MapSpawns spawns, Achievements achievements, IEnumerable<IModifierEffect> server) : StaticRouter(json,
[
    new RouteAction<EmptyRequestData>("/seasonalcharacter/info", (_, _, _, _, _) =>
    {
        var info = new JsonObject
        {
            ["permanent"] = new JsonArray([.. data.Common.Concat(data.Personal).Where(p => !setup.CanUndo(p)).Select(p => (JsonNode)p.Id.ToString())]),
            ["server"] = new JsonArray([.. server.Select(e => e.EffectId).Union(data.Handled).Select(e => (JsonNode)e)]),
            ["modifiers"] = new JsonObject(data.CodeEffects.Select(m => KeyValuePair.Create(m.Key, (JsonNode?)new JsonObject
            {
                ["name"] = data.Names.GetValueOrDefault(m.Key, m.Key),
                ["effects"] = new JsonArray([.. m.Value.Select(e => e.DeepClone())]),
            }))),
        };
        data.Seasons.Describe(info, data);
        return new ValueTask<string>(info.ToJsonString());
    }),
    new RouteAction<EmptyRequestData>("/seasonalcharacter/character", (_, _, sessionId, _, _) => new ValueTask<string>(new JsonObject { ["seasons"] = new JsonArray([.. setup.SeasonsOf(sessionId).Select(s => (JsonNode)s)]) }.ToJsonString())),
    new RouteAction<EmptyRequestData>("/seasonalcharacter/raid", (_, _, sessionId, _, _) => new ValueTask<string>(new JsonObject { ["changed"] = spawns.Changed(sessionId) }.ToJsonString())),
    new RouteAction<EditRequest>("/seasonalcharacter/edit", async (_, request, sessionId, _, _) =>
    {
        var reply = await setup.Edit(sessionId, request.Modifiers);
        await achievements.Check(sessionId);
        return reply.ToJsonString();
    }),
]);
