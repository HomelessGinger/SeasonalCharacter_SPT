using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>
/// trader_offers: offers a trader only has for characters with the modifier. They're added to the copy of the offers SPT makes for
/// each request, so they aren't in the trader's own list, and other characters and mods don't see them.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Trades(SeasonData data, TradersTable traders, TemplateTable templates, GlobalTable globals, PresetHelper presets, ItemHelper items, SaveServer saves, ICloner cloner)
{
    public const string Id = "trader_offers";
    private const string Fence = "579dc571d53a0658a154fbec";

    private sealed record Offer(List<Item> Items, List<BarterScheme> Cost, int Level);

    private sealed class Mistake(string message) : Exception(message);

    /// <summary>By effect, since the same one is asked for with every look at a trader.</summary>
    private readonly ConcurrentDictionary<JsonObject, List<Offer>> _built = new(ReferenceEqualityComparer.Instance);

    /// <summary>What's wrong with an effect in a season file, or null.</summary>
    public string? Problem(JsonObject effect)
    {
        if (effect["traderId"]?.GetValue<string>() is not { } trader) return $"effect \"{Id}\" needs \"traderId\".";
        if (!MongoId.IsValidMongoId(trader) || traders.GetTrader(new MongoId(trader)) is null) return $"there's no trader with the ID \"{trader}\".";
        if (trader == Fence) return $"\"{Id}\" doesn't work on Fence, whose offers are the same for everyone.";
        if (effect["offers"] is not JsonArray) return $"effect \"{Id}\" needs \"offers\".";
        try { _ = Build(effect); return null; }
        catch (Mistake e) { return e.Message; }
    }

    /// <param name="locked">Whether the offers of higher loyalty levels are wanted too.</param>
    public void Apply(MongoId sessionId, MongoId traderId, TraderAssort? assort, bool locked)
    {
        if (assort?.Items is null || assort.BarterScheme is null || assort.LoyalLevelItems is null || !saves.ProfileExists(sessionId)) return;
        var pmc = saves.GetProfile(sessionId).CharacterData?.PmcData;
        var level = pmc?.TradersInfo?.GetValueOrDefault(traderId)?.LoyaltyLevel ?? 1;
        foreach (var effect in data.CodeEffectsOf(pmc, Id).Where(e => e["traderId"]!.GetValue<string>() == traderId.ToString()))
            foreach (var offer in _built.GetOrAdd(effect, Build).Where(o => locked || o.Level <= level))
            {
                var root = offer.Items[0].Id;
                if (assort.LoyalLevelItems.ContainsKey(root)) continue;
                assort.Items.AddRange(cloner.Clone(offer.Items)!);
                assort.BarterScheme[root] = [cloner.Clone(offer.Cost)!];
                assort.LoyalLevelItems[root] = offer.Level;
            }
    }

    private List<Offer> Build(JsonObject effect)
    {
        var (offers, used) = (new List<Offer>(), new HashSet<string>());
        foreach (var node in effect["offers"]!.AsArray())
        {
            if (node is not JsonObject offer) throw new Mistake($"every offer of \"{Id}\" should be a {{ }} block.");
            // The game names an offer when it buys something, so the IDs have to be the same each time.
            var seed = $"{effect["traderId"]}/{offer.ToJsonString()}";
            while (!used.Add(seed)) seed += "+";
            offers.Add(new Offer(Goods(offer, seed), Cost(offer), offer["level"]?.GetValue<int>() ?? 1));
        }
        return offers;
    }

    private List<BarterScheme> Cost(JsonObject offer)
    {
        if (offer["cost"] is not JsonObject { Count: > 0 } cost) throw new Mistake($"every offer of \"{Id}\" needs a \"cost\".");
        return [.. cost.Select(c => new BarterScheme { Type = "ItemRequirement", Template = Known(c.Key), Count = c.Value?.GetValue<double>() is > 0 and var n ? n : throw new Mistake($"a \"cost\" of \"{Id}\" isn't above 0.") })];
    }

    private MongoId Known(string? tpl) => tpl is not null && MongoId.IsValidMongoId(tpl) && templates.Items.ContainsKey(new MongoId(tpl)) ? new MongoId(tpl) : throw new Mistake($"there's no item with the ID \"{tpl}\".");

    private List<Item> Goods(JsonObject offer, string seed)
    {
        List<Item> goods;
        if (offer["preset"]?.GetValue<string>() is { } preset)
        {
            if (!MongoId.IsValidMongoId(preset) || !globals.ItemPresets.TryGetValue(new MongoId(preset), out var found)) throw new Mistake($"there's no preset with the ID \"{preset}\".");
            goods = cloner.Clone(found.Items)!;
        }
        else
        {
            var tpl = Known(offer["item"]?.GetValue<string>());
            var standard = cloner.Clone(presets.GetDefaultPreset(tpl)?.Items);
            if (offer["parts"] is JsonArray parts)
            {
                goods = [new Item { Id = new MongoId(), Template = tpl }];
                Attach(goods, goods[0], parts);
                // What's sewn into a helmet or vest isn't a part anyone would think of listing.
                foreach (var slot in (templates.Items[tpl].Properties?.Slots ?? []).Where(s => s.Required == true && goods.All(g => g.SlotId != s.Name)))
                    if (standard?.FirstOrDefault(i => i.ParentId?.ToString() == standard[0].Id.ToString() && i.SlotId == slot.Name) is { } sewn)
                    {
                        sewn.ParentId = goods[0].Id;
                        goods.Add(sewn);
                    }
            }
            else goods = standard is { Count: > 0 } ? standard : [new Item { Id = new MongoId(), Template = tpl }];
            if (items.IsOfBaseclass(tpl, new MongoId("543be5cb4bdc2deb348b4568"))) items.AddCartridgesToAmmoBox(goods, templates.Items[tpl]);
        }

        var ids = goods.Select((g, i) => (Old: g.Id.ToString(), New: new MongoId(Hash($"{seed}/{i}")))).ToDictionary(x => x.Old, x => x.New);
        foreach (var item in goods)
        {
            item.Id = ids[item.Id.ToString()];
            if (item.ParentId?.ToString() is { } parent && ids.TryGetValue(parent, out var now)) item.ParentId = now;
        }
        var root = goods[0];
        (root.ParentId, root.SlotId) = ("hideout", "hideout");
        root.Upd ??= new Upd();
        (root.Upd.UnlimitedCount, root.Upd.StackObjectsCount) = (true, 999999);
        return goods;
    }

    private void Attach(List<Item> goods, Item parent, JsonArray parts)
    {
        foreach (var node in parts)
        {
            var part = node as JsonObject;
            var tpl = Known(part?["item"]?.GetValue<string>());
            var slots = templates.Items[parent.Template].Properties?.Slots?.ToList() ?? [];
            // A part that fits in only one place doesn't need to say where.
            var places = slots.Where(s => s.Properties?.Filters?.FirstOrDefault()?.Filter?.Contains(tpl) == true && !goods.Any(g => g.ParentId?.ToString() == parent.Id.ToString() && g.SlotId == s.Name)).Select(s => s.Name!).ToList();
            var slot = part!["slot"]?.GetValue<string>() ?? places.FirstOrDefault();
            if (slot is null || !places.Contains(slot)) throw new Mistake($"\"{tpl}\" doesn't fit on \"{parent.Template}\"{(slot is null ? "" : $" at \"{slot}\"")}.");
            var item = new Item { Id = new MongoId(), Template = tpl, ParentId = parent.Id, SlotId = slot };
            goods.Add(item);
            if (part["parts"] is JsonArray more) Attach(goods, item, more);
        }
    }

    private static string Hash(string from) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(from)))[..24];
}
