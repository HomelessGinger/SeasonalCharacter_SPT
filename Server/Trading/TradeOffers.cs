using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>One offer of a trader_offers effect. The item comes first, and then its parts.</summary>
public sealed record TradeOffer(List<Item> Items, List<BarterScheme> Cost, int Level, int? Limit);

/// <summary>Makes the offers of a trader_offers effect from what the season file says.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class TradeOffers(TemplateTable templates, GlobalTable globals, PresetHelper presets, ItemHelper items, ICloner cloner)
{
    /// <summary>Something's wrong in the season file. The message is for the player.</summary>
    public sealed class Mistake(string message) : Exception(message);

    /// <exception cref="Mistake">An offer doesn't work.</exception>
    public List<TradeOffer> Build(JsonObject effect)
    {
        var offers = new List<TradeOffer>();
        var usedSeeds = new HashSet<string>();
        foreach (var node in effect["offers"]!.AsArray())
        {
            if (node is not JsonObject offer) throw new Mistake($"every offer of \"{Trades.Id}\" should be a {{ }} block.");
            // The game names an offer when it buys something, so the IDs have to be the same each time.
            var seed = $"{effect["traderId"]}/{offer.ToJsonString()}";
            while (!usedSeeds.Add(seed)) seed += "+";
            offers.Add(new TradeOffer(Goods(offer, seed), Cost(offer), offer["level"]?.GetValue<int>() ?? 1, Limit(offer)));
        }
        return offers;
    }

    private static int? Limit(JsonObject offer)
    {
        if (offer["limit"] is not { } node) return null;
        var limit = node.GetValue<int>();
        return limit > 0 ? limit : throw new Mistake($"a \"limit\" of \"{Trades.Id}\" isn't above 0.");
    }

    private List<BarterScheme> Cost(JsonObject offer)
    {
        if (offer["cost"] is not JsonObject { Count: > 0 } cost) throw new Mistake($"every offer of \"{Trades.Id}\" needs a \"cost\".");
        var schemes = new List<BarterScheme>();
        foreach (var (item, count) in cost)
        {
            var template = Known(item);
            if (count?.GetValue<double>() is not (> 0 and var needed)) throw new Mistake($"a \"cost\" of \"{Trades.Id}\" isn't above 0.");
            schemes.Add(new BarterScheme { Type = "ItemRequirement", Template = template, Count = needed });
        }
        return schemes;
    }

    private MongoId Known(string? item) =>
        templates.HasItem(item) ? new MongoId(item) : throw new Mistake($"there's no item with the ID \"{item}\".");

    private List<Item> Goods(JsonObject offer, string seed)
    {
        var goods = offer["preset"]?.GetValue<string>() is { } preset ? Preset(preset) : Single(offer);
        SetIds(goods, seed);
        var root = goods[0];
        root.ParentId = "hideout";
        root.SlotId = "hideout";
        root.Upd ??= new Upd();
        root.Upd.UnlimitedCount = true;
        root.Upd.StackObjectsCount = 999999;
        return goods;
    }

    private List<Item> Preset(string id)
    {
        if (!MongoId.IsValidMongoId(id) || !globals.ItemPresets.TryGetValue(new MongoId(id), out var preset))
            throw new Mistake($"there's no preset with the ID \"{id}\".");
        return cloner.Clone(preset.Items)!;
    }

    /// <summary>An item with the parts the offer lists, or the way it usually comes.</summary>
    private List<Item> Single(JsonObject offer)
    {
        var template = Known(offer["item"]?.GetValue<string>());
        if (offer["parts"] is not JsonArray parts) return Usual(template);
        var goods = WithParts(template, parts, presets.GetDefaultPreset(template)?.Items);
        FillAmmoBox(goods);
        return goods;
    }

    /// <summary>An item the way it usually comes: a weapon with its parts, a pack with its ammo.</summary>
    public List<Item> Usual(MongoId template)
    {
        // This is a copy already.
        var goods = presets.GetDefaultPreset(template)?.Items is { Count: > 0 } usual ? usual : [new Item { Id = new MongoId(), Template = template }];
        FillAmmoBox(goods);
        return goods;
    }

    private void FillAmmoBox(List<Item> goods)
    {
        var template = goods[0].Template;
        if (items.IsOfBaseclass(template, BaseClasses.AMMO_BOX)) items.AddCartridgesToAmmoBox(goods, templates.Items[template]);
    }

    private List<Item> WithParts(MongoId template, JsonArray parts, List<Item>? usual)
    {
        var root = new Item { Id = new MongoId(), Template = template };
        List<Item> goods = [root];
        Attach(goods, root, parts);

        // What's sewn into a helmet or vest isn't a part anyone would think of listing.
        foreach (var slot in templates.Items[template].Properties?.Slots ?? [])
        {
            if (slot.Required != true || goods.Any(g => g.SlotId == slot.Name)) continue;
            var sewn = usual?.FirstOrDefault(i => i.ParentId?.ToString() == usual[0].Id.ToString() && i.SlotId == slot.Name);
            if (sewn is null) continue;
            sewn.ParentId = root.Id;
            goods.Add(sewn);
        }
        return goods;
    }

    private void Attach(List<Item> goods, Item parent, JsonArray parts)
    {
        foreach (var node in parts)
        {
            var part = node as JsonObject;
            var template = Known(part?["item"]?.GetValue<string>());
            var places = FreePlaces(goods, parent, template);
            // A part that fits in only one place doesn't need to say where.
            var slot = part!["slot"]?.GetValue<string>() ?? places.FirstOrDefault();
            if (slot is null) throw new Mistake($"\"{template}\" doesn't fit on \"{parent.Template}\".");
            if (!places.Contains(slot)) throw new Mistake($"\"{template}\" doesn't fit on \"{parent.Template}\" at \"{slot}\".");

            var item = new Item { Id = new MongoId(), Template = template, ParentId = parent.Id, SlotId = slot };
            goods.Add(item);
            if (part["parts"] is JsonArray ownParts) Attach(goods, item, ownParts);
        }
    }

    /// <summary>The slots of an item that a part fits in and that nothing is in yet.</summary>
    private List<string> FreePlaces(List<Item> goods, Item parent, MongoId part)
    {
        var taken = goods.Where(g => g.ParentId?.ToString() == parent.Id.ToString()).Select(g => g.SlotId).ToHashSet();
        return (templates.Items[parent.Template].Properties?.Slots ?? [])
            .Where(s => s.Properties?.Filters?.FirstOrDefault()?.Filter?.Contains(part) == true && !taken.Contains(s.Name))
            .Select(s => s.Name!)
            .ToList();
    }

    private static void SetIds(List<Item> goods, string seed)
    {
        var newIds = goods.Index().ToDictionary(g => g.Item.Id.ToString(), g => new MongoId(Hash($"{seed}/{g.Index}")));
        foreach (var item in goods)
        {
            item.Id = newIds[item.Id.ToString()];
            if (item.ParentId?.ToString() is { } parent && newIds.TryGetValue(parent, out var newParent)) item.ParentId = newParent;
        }
    }

    private static string Hash(string from) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(from)))[..24];
}
