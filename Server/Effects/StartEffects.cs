using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Enums.Hideout;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace SeasonalCharacter.Server;

/// <summary>
/// empty_start: a new character has nothing but pockets, a stash and what belongs to the hideout. CharacterSetup does it before the
/// other modifiers do anything. As an IModifierEffect it's one that can't be taken off again.
/// </summary>
[Injectable]
public sealed class EmptyStartEffect : IModifierEffect
{
    public string EffectId => MoreEffects.EmptyStart;
    public void OnAdded(PmcData pmc, JsonObject settings) { }

    /// <summary>Takes everything a new character got from its edition. The pockets themselves stay.</summary>
    public static void Empty(PmcData pmc)
    {
        if (pmc.Inventory is not { Items: { } items } inventory) return;
        var children = items.ToLookup(i => i.ParentId?.ToString() ?? "");
        var removed = new HashSet<string>();
        foreach (var root in new[] { inventory.Equipment, inventory.Stash, inventory.SortingTable })
        {
            foreach (var item in children[root?.ToString() ?? "-"])
            {
                if (item.SlotId == "Pockets") RemoveContents(item);
                else Remove(item);
            }
        }
        items.RemoveAll(i => removed.Contains(i.Id.ToString()));
        inventory.FastPanel?.Clear();
        pmc.InsuredItems?.RemoveAll(i => removed.Contains(i.ItemId?.ToString() ?? ""));

        void Remove(Item item)
        {
            if (removed.Add(item.Id.ToString())) RemoveContents(item);
        }

        void RemoveContents(Item item)
        {
            foreach (var part in children[item.Id.ToString()]) Remove(part);
        }
    }
}

/// <summary>trader_standing: the reputation a character starts with, or has from when it gets the modifier.</summary>
[Injectable]
public sealed class StandingEffect(SaveServer saves) : IModifierEffect
{
    public string EffectId => MoreEffects.Standing;

    public void OnAdded(PmcData pmc, JsonObject settings)
    {
        var trader = new MongoId(settings["traderId"]!.GetValue<string>());
        var standing = settings["standing"]!.GetValue<double>();
        if (pmc.TradersInfo?.GetValueOrDefault(trader) is { } info) info.Standing = standing;

        // Your Scav has its own copy, which SPT keeps the same for Fence.
        if (trader != Traders.FENCE || pmc.SessionId is not { } sessionId || !saves.ProfileExists(sessionId)) return;
        var scav = saves.GetProfile(sessionId).CharacterData?.ScavData;
        if (scav?.TradersInfo?.GetValueOrDefault(trader) is { } scavInfo) scavInfo.Standing = standing;
    }
}

/// <summary>hideout_zones: zones that are built from the start, with everything SPT does when a player finishes one.</summary>
[Injectable]
public sealed class HideoutEffect(HideoutTable hideout, HideoutHelper helper, TimeUtil time, ICloner cloner) : IModifierEffect
{
    /// <summary>The broken wall is repaired at this level.</summary>
    private const int RepairedWall = 6;

    public string EffectId => MoreEffects.Hideout;

    public void OnAdded(PmcData pmc, JsonObject settings)
    {
        foreach (var (zone, level) in settings["zones"]!.AsObject())
        {
            Build(pmc, Enum.Parse<HideoutAreas>(zone), level!.GetValue<int>());
        }
        // The broken wall shows up once the water collector and the medstation are there.
        helper.StartHideoutWall(pmc);
    }

    private void Build(PmcData pmc, HideoutAreas type, int level)
    {
        var built = pmc.Hideout?.Areas?.FirstOrDefault(a => a.Type == type);
        var area = hideout.Areas.FirstOrDefault(a => a.Type == type);
        if (built is null || area?.Stages is not { } stages) return;

        // An edition or a prestige may have built more than this already.
        for (var next = (built.Level ?? 0) + 1; next <= level && stages.TryGetValue(next.ToString(), out var stage); next++)
        {
            built.Level = next;
            built.CompleteTime = 0;
            built.Constructing = false;
            // Copies, since SPT changes some of them while it's at it.
            foreach (var bonus in stage.Bonuses ?? []) helper.ApplyPlayerUpgradesBonus(pmc, cloner.Clone(bonus)!);
        }
        helper.StartAutoUpgrade(built, time.GetTimeStamp());
        // None of what the wall did is left once it's repaired.
        if (type == HideoutAreas.EmergencyWall && built.Level == RepairedWall) helper.RemoveHideoutWallBuffsAndDebuffs(area, pmc);
    }
}
