using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

/// <summary>Questions about the game's data that most effects ask. IDs come from season files, so they can be anything.</summary>
internal static class GameLookup
{
    public static bool HasItem(this TemplateTable templates, string? id) =>
        id is not null && MongoId.IsValidMongoId(id) && templates.Items.ContainsKey(new MongoId(id));

    public static bool HasTrader(this TradersTable traders, string? id) =>
        id is not null && MongoId.IsValidMongoId(id) && traders.GetTrader(new MongoId(id)) is not null;

    /// <summary>The player's main character, or null if there's no such profile or it has no character yet.</summary>
    public static PmcData? FindPmc(this SaveServer saves, MongoId sessionId) =>
        saves.ProfileExists(sessionId) ? saves.GetProfile(sessionId).CharacterData?.PmcData : null;
}
