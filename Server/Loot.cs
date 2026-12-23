using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Loot;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

/// <summary>bot_loot: things some bots may carry on top of what they usually do, in the raids of characters with the modifier.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class BotLoot(SeasonData data, BotTable bots, TemplateTable templates, LocationTable locations, MapSpawns raids, SaveServer saves, BotGeneratorHelper helper)
{
    public const string Id = "bot_loot";

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        if (effect["bots"] is not JsonArray { Count: > 0 } who) return $"effect \"{Id}\" needs \"bots\".";
        foreach (var bot in who)
            if (bot?.GetValue<string>() is not { } name || !Enum.TryParse<WildSpawnType>(name, out _) || bots.Types.GetValueOrDefault(name.ToLowerInvariant()) is null) return $"there's no bot called \"{bot}\". Capitals matter.";
        foreach (var map in effect["maps"] as JsonArray ?? [])
            if (locations.GetLocation(map!.GetValue<string>())?.Base is null) return $"there's no map called \"{map}\".";
        if (effect["items"] is not JsonObject { Count: > 0 } items) return $"effect \"{Id}\" needs \"items\".";
        foreach (var (tpl, chance) in items)
        {
            if (!MongoId.IsValidMongoId(tpl) || !templates.Items.ContainsKey(new MongoId(tpl))) return $"there's no item with the ID \"{tpl}\".";
            if (chance?.GetValue<double>() is not (>= 0 and <= 100)) return $"effect \"{Id}\" needs a chance from 0 to 100 for each item.";
        }
        return null;
    }

    public void Add(MongoId sessionId, MongoId botId, BotGenerationDetails bot, BotBaseInventory inventory)
    {
        if (bot.RoleLowercase is not { } role || !saves.ProfileExists(sessionId)) return;
        foreach (var effect in data.CodeEffectsOf(saves.GetProfile(sessionId).CharacterData?.PmcData, Id))
        {
            if (!effect["bots"]!.AsArray().Any(b => b!.GetValue<string>().Equals(role, StringComparison.OrdinalIgnoreCase))) continue;
            if (effect["maps"] is JsonArray maps && !maps.Any(m => raids.IsOn(sessionId, m!.GetValue<string>()))) continue;
            foreach (var (tpl, chance) in effect["items"]!.AsObject())
            {
                if (Random.Shared.NextDouble() * 100 >= chance!.GetValue<double>()) continue;
                var template = templates.Items[new MongoId(tpl)];
                var item = new Item { Id = new MongoId(), Template = template.Id, Upd = helper.GenerateExtraPropertiesForItem(template, role) };
                helper.AddItemWithChildrenToEquipmentSlot(botId, [EquipmentSlots.Backpack, EquipmentSlots.Pockets, EquipmentSlots.TacticalVest], item.Id, item.Template, [item], inventory);
            }
        }
    }
}

/// <summary>First, while there's still room in the bot's pockets.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class BotLootPatch : AbstractPatch
{
    private static BotLoot _loot = null!;
    private static ISptLogger<BotLootPatch> _logger = null!;
    public BotLootPatch(BotLoot loot, ISptLogger<BotLootPatch> logger) => (_loot, _logger) = (loot, logger);

    protected override MethodBase GetTargetMethod() => typeof(BotLootGenerator).GetMethod(nameof(BotLootGenerator.GenerateLoot))!;

    [PatchPrefix]
    public static void Prefix(MongoId botId, MongoId sessionId, BotGenerationDetails botGenerationDetails, BotBaseInventory botInventory)
    {
        try { _loot.Add(sessionId, botId, botGenerationDetails, botInventory); }
        catch (Exception e) { _logger.Error($"[Seasonal Character] couldn't add a modifier's loot to a bot: {e}"); }
    }
}
