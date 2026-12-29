using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>allergy: draws the items a character can't stand.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class Allergens(SeasonData data, TemplateTable templates)
{
    public void Choose(PmcData pmc, SeasonalPerk perk)
    {
        var chosen = pmc.SeasonalPerkEffectParameters!.Allergy!;
        // Kept when the modifier is removed, so taking it again can't be used to draw different ones.
        if (chosen.ContainsKey(perk.Id)) return;
        var draws = data.Allergens.GetValueOrDefault(perk.Id.ToString()) ?? perk.Effects?.Where(e => e.EffectId == "allergy").ToList();
        if (draws is not { Count: > 0 }) return;

        var found = new List<MongoId>();
        foreach (var effect in draws)
        {
            var matches = templates.Items.Values.Where(i => CanBeAllergen(i, effect.ItemFilter)).Select(i => i.Id).Except(found).ToArray();
            Random.Shared.Shuffle(matches);
            found.AddRange(matches.Take(effect.RandomSlotCount ?? matches.Length));
        }
        chosen[perk.Id] = new AllergyPerkEffectParameters { TargetItems = found };
    }

    /// <summary>Items that can't be sold on the flea market only count if the filter names them.</summary>
    private bool CanBeAllergen(TemplateItem item, SeasonalPerkItemFilter? filter) =>
        item.Type == "Item"
        && item.Properties?.QuestItem != true
        && Matches(item, filter)
        && (IsNamed(item, filter) || item.Properties?.CanSellOnRagfair == true);

    private static bool IsNamed(TemplateItem item, SeasonalPerkItemFilter? filter) =>
        filter?.Include?.Any(r => r.Field == "_tpl" && r.Value == item.Id.ToString()) == true;

    private bool Matches(TemplateItem item, SeasonalPerkItemFilter? filter)
    {
        bool Fits(SeasonalPerkFilterEntry rule) =>
            rule.Field == "_tpl" ? item.Id.ToString() == rule.Value : rule.Field == "ParentId" && IsWithin(item, rule.Value);

        return filter?.Include?.Any(Fits) == true && filter.Exclude?.Any(Fits) != true;
    }

    private bool IsWithin(TemplateItem item, string? category)
    {
        var current = item;
        while (current.Parent.ToString() != category)
        {
            if (!templates.Items.TryGetValue(current.Parent, out var parent)) return false;
            current = parent;
        }
        return true;
    }
}
