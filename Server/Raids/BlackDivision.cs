using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>
/// The game knows the season's Black Division, but SPT has no data for them. Their gear is in SPT under two other Black Division
/// types; which parts, their health and what they carry comes from tarkov.dev's data of the season.
/// </summary>
/// <param name="logger">MapSpawns', so that everything about spawns is under one name in the log.</param>
[Injectable(InjectionType.Singleton)]
public sealed class BlackDivision(BotTable bots, BotConfig config, ICloner cloner, ISptLogger<MapSpawns> logger)
{
    private const string Season = "pmcbotblackdivseason", Usual = "pmcbotblackdiv", Other = "blackdivision";
    private const string Dogtag = "6a461aed7391ab085a093760", Keys = "6a5f9cfcc409750b6e065592";

    private static readonly EquipmentSlots[] SeasonSlots =
        [EquipmentSlots.Headwear, EquipmentSlots.Earpiece, EquipmentSlots.FirstPrimaryWeapon, EquipmentSlots.Holster];

    private static readonly HashSet<string> SeasonGear =
    [
        // Helmets: Bastion, Bastion with armor plate
        "5ea17ca01412a1425304d1c0", "66b5f65ca7f72d197e70bcd6",
        // Headsets: Sordin, ComTac IV, V and II
        "5aa2ba71e5b5b000137b758f", "628e4e576d783146b124c64d", "66b5f693acff495a294927e3", "5645bcc04bdc2d363b8b4572",
        // M60E6, M4A1, Mk 17, both HK 416A5
        "661ceb1b9311543c7104149b", "5447a9cd4bdc2dbd208b4567", "6165ac306ef05c2ce828ef74", "5bb2475ed4351e00853264e3", "6a15ae2ae5267ba21c07f98f",
        // USP .45, Five-seveN, P226R
        "6193a720f8ee7e52e42109ed", "5d3eb3b0a4b93615055e84d2", "56d59856d2720bd8418b456a",
    ];

    /// <summary>Adds the season's bots, unless SPT or another mod has them.</summary>
    public void Add()
    {
        if (bots.Types.GetValueOrDefault(Season) is not null) return;
        if (cloner.Clone(bots.Types.GetValueOrDefault(Usual)) is not { } bot)
        {
            logger.Warning("[Seasonal Character] this version of SPT has no Black Division bots");
            return;
        }
        SetGear(bot);
        SetHealth(bot);
        bots.Types[Season] = bot;
        CopySettings();
    }

    /// <summary>The look and weapons of one type, the backpacks of the other.</summary>
    private void SetGear(BotType bot)
    {
        var look = cloner.Clone(bots.Types.GetValueOrDefault(Other)?.DifficultyVariants?.GetValueOrDefault("hard"));
        var packs = cloner.Clone(bot.DifficultyVariants?.GetValueOrDefault("easy"));
        bot.DifficultyVariants = null;
        if (look?.BotInventory?.Equipment is not { } gear) return;
        if (packs?.BotInventory?.Equipment.GetValueOrDefault(EquipmentSlots.Backpack) is not { Count: > 0 } backpacks) return;

        foreach (var slot in SeasonSlots)
        {
            var worn = gear[slot].Where(i => SeasonGear.Contains(i.Key.ToString())).ToDictionary();
            if (worn.Count > 0) gear[slot] = worn;
        }
        gear[EquipmentSlots.Backpack] = backpacks;
        look.BotInventory.Items.Backpack = packs.BotInventory.Items.Backpack;
        // Everyone carries these (see CopySettings), so a second one should be rare.
        look.BotInventory.Items.Backpack[new MongoId(Keys)] = 1;
        look.BotGeneration.Items.BackpackLoot = packs.BotGeneration.Items.BackpackLoot;
        look.BotChances.EquipmentChances["Backpack"] = 100;

        bot.BotInventory = look.BotInventory;
        bot.BotGeneration = look.BotGeneration;
        bot.BotChances = look.BotChances;
        bot.BotAppearance = look.BotAppearance;
        bot.FirstNames = look.FirstNames;
    }

    private static void SetHealth(BotType bot)
    {
        static MinMax<double> Exactly(double health) => new(health, health);

        foreach (var body in bot.BotHealth.BodyParts)
        {
            body.Head = Exactly(60);
            body.Chest = Exactly(150);
            body.Stomach = Exactly(120);
            body.LeftArm = Exactly(100);
            body.RightArm = Exactly(100);
            body.LeftLeg = Exactly(110);
            body.RightLeg = Exactly(110);
        }
    }

    /// <summary>SPT's settings for the usual Black Division count for the season's too, and everyone has a dogtag and keys.</summary>
    private void CopySettings()
    {
        var durabilities = config.Durability.BotDurabilities;
        if (durabilities.TryGetValue(Usual, out var durability)) durabilities.TryAdd(Season, durability);
        if (config.ItemSpawnLimits.TryGetValue(Usual, out var limits)) config.ItemSpawnLimits.TryAdd(Season, limits);
        config.GuaranteedLoot.TryAdd(Season, new Dictionary<MongoId, double>(config.GuaranteedLoot.GetValueOrDefault(Usual) ?? [])
        {
            [new MongoId(Dogtag)] = 100,
            [new MongoId(Keys)] = 100,
        });
    }
}
