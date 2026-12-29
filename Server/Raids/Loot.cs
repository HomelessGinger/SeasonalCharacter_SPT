using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Generators.Loot;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Helpers.Items;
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
public sealed class BotLoot(SeasonData data, BotTable bots, TemplateTable templates, LocationTable locations, MapSpawns raids, SaveServer saves,
    BotGeneratorHelper helper, BotLootGenerator generator, WholeItems whole)
{
    public const string Id = "bot_loot";

    private const string GpCoin = "5d235b4d86f7742e017bc88a";

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        if (effect["bots"] is not JsonArray { Count: > 0 } names) return $"effect \"{Id}\" needs \"bots\".";
        foreach (var name in names)
        {
            if (!IsBot(name?.GetValue<string>())) return $"there's no bot called \"{name}\". Capitals matter.";
        }
        foreach (var map in effect["maps"] as JsonArray ?? [])
        {
            if (locations.GetLocation(map!.GetValue<string>())?.Base is null) return $"there's no map called \"{map}\".";
        }
        if (effect["items"] is not JsonObject { Count: > 0 } items) return $"effect \"{Id}\" needs \"items\".";
        foreach (var (item, chance) in items)
        {
            if (!templates.HasItem(item)) return $"there's no item with the ID \"{item}\".";
            if (chance?.GetValue<double>() is not (>= 0 and <= 100)) return $"effect \"{Id}\" needs a chance from 0 to 100 for each item.";
        }
        return null;
    }

    private bool IsBot(string? name) =>
        name is not null && Enum.TryParse<WildSpawnType>(name, out _) && bots.Types.GetValueOrDefault(name.ToLowerInvariant()) is not null;

    public void Add(MongoId sessionId, MongoId botId, BotGenerationDetails bot, BotBaseInventory inventory)
    {
        // A player's own Scav is made the same way as the others.
        if (bot.IsPlayerScav || bot.RoleLowercase is not { } role) return;
        foreach (var effect in data.CodeEffectsOf(saves.FindPmc(sessionId), Id))
        {
            if (!effect["bots"]!.AsArray().Any(b => b!.GetValue<string>().Equals(role, StringComparison.OrdinalIgnoreCase))) continue;
            if (effect["maps"] is JsonArray maps && !maps.Any(m => raids.IsOn(sessionId, m!.GetValue<string>()))) continue;
            foreach (var (item, chance) in effect["items"]!.AsObject())
            {
                if (Random.Shared.NextDouble() * 100 < chance!.GetValue<double>()) Give(item, botId, role, bot.IsPmc, inventory);
            }
        }
    }

    private void Give(string itemId, MongoId botId, string role, bool isPmc, BotBaseInventory inventory)
    {
        var template = templates.Items[new MongoId(itemId)];
        var goods = whole.Make(template.Id);
        var item = goods[0];
        if (helper.GenerateExtraPropertiesForItem(template, role) is { } state)
            item.Upd = state with { FireMode = state.FireMode ?? item.Upd?.FireMode };

        // SPT has usual amounts for all kinds of money.
        if (Cash.Is(itemId) || itemId == GpCoin) generator.RandomiseMoneyStackSize(role, template, item);
        else if (whole.IsAmmo(template.Id)) generator.RandomiseAmmoStackSize(isPmc, template, item);

        helper.AddItemWithChildrenToEquipmentSlot(botId, [EquipmentSlots.Backpack, EquipmentSlots.Pockets, EquipmentSlots.TacticalVest],
            item.Id, item.Template, goods, inventory);
    }
}

/// <summary>Items the way they should be found: weapons and helmets with their usual parts, armor with what's sewn in, and full ammo packs.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class WholeItems(TemplateTable templates, PresetHelper presets, ItemHelper items)
{
    /// <summary>The item comes first, and then its parts.</summary>
    public List<Item> Make(MongoId tpl)
    {
        // The preset is a copy already, but with the same IDs each time.
        List<Item> goods = presets.GetDefaultPreset(tpl)?.Items is { Count: > 0 } usual
            ? usual.ReplaceIDs().ToList()
            : [new Item { Id = new MongoId(), Template = tpl }];
        goods[0].ParentId = null;
        goods[0].SlotId = null;
        if (items.IsOfBaseclass(tpl, BaseClasses.AMMO_BOX)) items.AddCartridgesToAmmoBox(goods, templates.Items[tpl]);
        return goods;
    }

    public bool IsAmmo(MongoId tpl) => items.IsOfBaseclass(tpl, BaseClasses.AMMO);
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
