using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>Puts modifiers on a character and takes them off, along with everything the official server would have set up for them.</summary>
/// <param name="logger">CharacterSetup's, so that a character's whole setup is under one name in the log.</param>
[Injectable(InjectionType.Singleton)]
public sealed class ModifierChanges(SeasonData data, TimeUtil time, IEnumerable<IModifierEffect> addOns, Allergens allergens, Market market,
    ISptLogger<CharacterSetup> logger)
{
    public void Apply(SptProfile profile, PmcData pmc, List<SeasonalPerk> removed, List<SeasonalPerk> added)
    {
        pmc.SeasonalPerkEffectParameters ??= new SeasonalPerkEffectParameters();
        pmc.SeasonalPerkEffectParameters.Allergy ??= [];

        // Modifiers whose season file isn't there at the moment stay on the character, for when it's back.
        var remaining = (pmc.SeasonalPerks ?? []).Where(id => removed.All(p => p.Id != id));
        var modifiers = remaining.Concat(added.Select(p => p.Id)).ToList();
        foreach (var perk in removed) Remove(profile, pmc, perk);
        pmc.SeasonalPerks = modifiers;
        // All of them again, not only the new ones: a removed modifier may have hidden what another one gives.
        foreach (var perk in data.All.Where(p => modifiers.Contains(p.Id)))
        {
            StartingSkills.Give(profile, pmc, perk, time.GetTimeStamp());
        }
        foreach (var perk in added) Add(profile, pmc, perk);
    }

    private void Remove(SptProfile profile, PmcData pmc, SeasonalPerk perk)
    {
        var id = perk.Id.ToString();
        StartingSkills.Take(profile, pmc, perk);
        Deadline.Stop(profile, id);
        market.Stop(profile, pmc, id);
        RunAddOns(perk, "undoing", (addOn, settings) => addOn.OnRemoved(pmc, settings));
    }

    private void Add(SptProfile profile, PmcData pmc, SeasonalPerk perk)
    {
        var id = perk.Id.ToString();
        allergens.Choose(pmc, perk);
        if (data.Has(id, Deadline.Id)) Deadline.Start(profile, id, time.GetTimeStamp());
        if (data.Has(id, Market.Id)) Market.Start(profile, id, time.GetTimeStamp());
        RunAddOns(perk, "adding", (addOn, settings) => addOn.OnAdded(pmc, settings));
    }

    private void RunAddOns(SeasonalPerk perk, string what, Action<IModifierEffect, JsonObject> action)
    {
        foreach (var (addOn, settings) in AddOnsOf(perk))
        {
            try
            {
                action(addOn, settings);
            }
            catch (Exception e)
            {
                logger.Error($"[Seasonal Character] {what} \"{addOn.EffectId}\" of {data.NameOf(perk)} failed in its add-on: {e}");
            }
        }
    }

    private IEnumerable<(IModifierEffect AddOn, JsonObject Settings)> AddOnsOf(SeasonalPerk perk) =>
        from settings in data.CodeEffects.GetValueOrDefault(perk.Id.ToString()) ?? []
        from addOn in addOns
        where addOn.EffectId == settings["effectId"]?.GetValue<string>()
        select (addOn, settings);

    /// <summary>
    /// Whether the modifier can be taken off again. The season file decides. If it doesn't say, one-time rewards can't, and the
    /// rest is up to the add-on that does the effect. A required one always stays.
    /// </summary>
    public bool CanUndo(SeasonalPerk perk)
    {
        var id = perk.Id.ToString();
        if (data.Required.Contains(id)) return false;
        if (data.CanUndo.TryGetValue(id, out var says)) return says;
        return !(perk.Effects ?? []).Any(IsOneTimeMail) && AddOnsOf(perk).All(x => x.AddOn.CanUndo);
    }

    private bool IsOneTimeMail(SeasonalPerkEffect effect) =>
        effect.EffectId == ScheduledMail.Id && data.Mail.GetValueOrDefault(effect.MailTemplateId?.ToString() ?? "")?.Once == true;
}
