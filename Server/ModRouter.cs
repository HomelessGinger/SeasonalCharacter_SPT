using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

public sealed record EditRequest : IRequestData
{
    /// <summary>IDs of every modifier the character should have from now on.</summary>
    [JsonPropertyName("modifiers")] public List<string>? Modifiers { get; set; }

    /// <summary>IDs of every season it should have from now on. Null leaves them as they are.</summary>
    [JsonPropertyName("seasons")] public List<string>? Seasons { get; set; }
}

public sealed record HeadlessRaidRequest : IRequestData
{
    [JsonPropertyName("headlessSessionID")] public string Host { get; set; } = "";
}

/// <summary>
/// What the client half asks for: once per game start what it needs to know about the modifiers, at each raid whether its spawns were
/// changed, and a change when the player saves one.
/// </summary>
[Injectable]
public sealed class ModRouter(JsonUtil json, SeasonData data, CharacterSetup setup, ModifierChanges changes, MapSpawns spawns,
    Achievements achievements, Deadline deadline, Market market, IEnumerable<IModifierEffect> serverEffects) : StaticRouter(json,
[
    new RouteAction<EmptyRequestData>("/seasonalcharacter/info", (_, _, _, _, _) => Answer(ModifierInfo(data, changes, serverEffects))),
    new RouteAction<EmptyRequestData>("/seasonalcharacter/character", (_, _, sessionId, _, _) =>
    {
        var info = new JsonObject { ["seasons"] = List(setup.SeasonsOf(sessionId)) };
        deadline.Describe(sessionId, info);
        market.Describe(sessionId, info);
        return Answer(info);
    }),
    new RouteAction<EmptyRequestData>("/seasonalcharacter/raid", (_, _, sessionId, _, _) =>
        Answer(new JsonObject { ["changed"] = spawns.Changed(sessionId) })),
    // Fika's own request. Its server mod answers it, this only remembers who sent it.
    new RouteAction<HeadlessRaidRequest>("/fika/raid/headless/start", (_, request, sessionId, output, _) =>
    {
        if (MongoId.IsValidMongoId(request.Host)) spawns.StartedBy(new MongoId(request.Host), sessionId);
        return new(output ?? "");
    }),
    new RouteAction<EditRequest>("/seasonalcharacter/edit", async (_, request, sessionId, _, _) =>
    {
        var reply = await setup.Edit(sessionId, request.Modifiers, request.Seasons);
        await achievements.Check(sessionId);
        return reply.ToJsonString();
    }),
])
{
    private static ValueTask<string> Answer(JsonObject json) => new(json.ToJsonString());

    private static JsonArray List(IEnumerable<string> values) => new([.. values.Select(v => (JsonNode)v)]);

    private static JsonObject ModifierInfo(SeasonData data, ModifierChanges changes, IEnumerable<IModifierEffect> serverEffects)
    {
        var all = data.All.ToList();
        var info = new JsonObject
        {
            ["permanent"] = List(all.Where(p => !changes.CanUndo(p)).Select(p => p.Id.ToString())),
            ["atStartOnly"] = List(all.Select(p => p.Id.ToString()).Where(data.AtStartOnly)),
            ["server"] = List(serverEffects.Select(e => e.EffectId).Union(data.Handled)),
            ["modifiers"] = new JsonObject(data.CodeEffects.Select(m => KeyValuePair.Create(m.Key, (JsonNode?)new JsonObject
            {
                ["name"] = data.Names.GetValueOrDefault(m.Key, m.Key),
                ["effects"] = new JsonArray([.. m.Value.Select(e => e.DeepClone())]),
            }))),
        };
        data.Seasons.Describe(info, data);
        return info;
    }
}
