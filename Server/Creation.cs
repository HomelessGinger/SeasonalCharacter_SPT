using System.Reflection;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Profile;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Services.Commerce;

namespace SeasonalCharacter.Server;

/// <summary>Puts the chosen modifiers on a new character, along with everything the official server would have set up for them.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class CharacterSetup(SeasonData data, SaveServer saves, TemplateTable templates, MailSendService mail, TimeUtil time, IEnumerable<ICreationEffect> addOns, ISptLogger<CharacterSetup> logger)
{
    private const string SentKey = "seasonalCharacterMail:";
    private const long Month = 30 * 24 * 3600;

    public static List<string> Requested(ProfileCreateRequestData request)
    {
        if (request.ExtensionData?.TryGetValue("seasonalPerkIds", out var raw) != true || raw is null) return [];
        var json = raw is JsonElement e ? e : JsonSerializer.SerializeToElement(raw);
        return json.ValueKind == JsonValueKind.Array ? json.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x != "").Distinct().ToList() : [];
    }

    public async ValueTask<string> Finish(ValueTask<string> creating, MongoId sessionId, List<string> requested)
    {
        var result = await creating;
        var pmc = saves.GetProfile(sessionId).CharacterData?.PmcData;
        if (pmc is null) return result;

        // The picker sends the ones to add. A season-wide modifier in that list is one the player switched off.
        var common = data.Common.Where(p => !requested.Remove(p.Id.ToString())).ToList();
        var picked = data.Personal.Where(p => requested.Contains(p.Id.ToString())).ToList();
        if (picked.Count != requested.Count) logger.Warning($"[Seasonal Character] {requested.Count - picked.Count} chosen modifiers aren't available and were skipped");
        var clash = picked.FirstOrDefault(p => p.MutuallyExclusiveSeasonalPerkIds?.Any(x => picked.Any(o => o.Id.ToString() == x.ToString())) == true);
        if (picked.Sum(p => p.Points ?? 0) < 0 || clash is not null)
        {
            logger.Error("[Seasonal Character] the chosen modifiers break the season's rules, so only the common ones were applied");
            picked.Clear();
        }

        var all = common.Concat(picked).ToList();
        pmc.SeasonalPerks = all.Select(p => p.Id).ToList();
        pmc.SeasonalPerkEffectParameters = new SeasonalPerkEffectParameters { Allergy = [] };
        foreach (var perk in all)
            foreach (var effect in perk.Effects ?? [])
                Apply(sessionId, pmc, perk, effect);
        foreach (var addOn in addOns)
            foreach (var settings in data.CodeEffectsOf(pmc, addOn.EffectId).ToList())
                try { addOn.OnCreate(pmc, settings); }
                catch (Exception e) { logger.Error($"[Seasonal Character] the add-on for \"{addOn.EffectId}\" failed, so that effect is missing: {e}"); }
        SendMail(sessionId, saves.GetProfile(sessionId));
        await saves.SaveProfileAsync(sessionId);
        logger.Success($"[Seasonal Character] new character has {picked.Count} chosen and {common.Count} of {data.Common.Count} common modifiers");
        return result;
    }

    private void Apply(MongoId sessionId, PmcData pmc, SeasonalPerk perk, SeasonalPerkEffect effect)
    {
        switch (effect.EffectId)
        {
            case "skill_level_preset":
                var skills = pmc.Skills!.Common!.ToList();
                foreach (var name in effect.SkillIds ?? [])
                {
                    if (!Enum.TryParse<SkillTypes>(name, out var id)) continue;
                    var skill = skills.FirstOrDefault(s => s.Id == id);
                    if (skill is null) skills.Add(skill = new CommonSkill { Id = id });
                    skill.Progress = Math.Max(skill.Progress, (effect.IntValue ?? 0) * 100); // some editions already start higher
                    skill.LastAccess = time.GetTimeStamp();
                }
                pmc.Skills.Common = skills;
                break;
            case "allergy":
                var matches = templates.Items.Values.Where(i => i.Type == "Item" && i.Properties?.QuestItem != true && Matches(i, effect.ItemFilter)
                    && (Named(effect.ItemFilter, i) || i.Properties?.CanSellOnRagfair == true)).Select(i => i.Id).ToArray();
                Random.Shared.Shuffle(matches);
                pmc.SeasonalPerkEffectParameters!.Allergy![perk.Id] = new AllergyPerkEffectParameters { TargetItems = matches.Take(effect.RandomSlotCount ?? matches.Length).ToList() };
                break;
        }
    }

    private static bool Named(SeasonalPerkItemFilter? f, TemplateItem i) => f?.Include?.Any(r => r.Field == "_tpl" && r.Value == i.Id.ToString()) == true;

    private bool Matches(TemplateItem item, SeasonalPerkItemFilter? filter)
    {
        bool Rule(SeasonalPerkFilterEntry r) => r.Field == "_tpl" ? item.Id.ToString() == r.Value : r.Field == "ParentId" && Within(item, r.Value);
        return filter?.Include?.Any(Rule) == true && filter.Exclude?.Any(Rule) != true;
    }

    private bool Within(TemplateItem item, string? parent)
    {
        for (var at = item; ;)
        {
            if (at.Parent.ToString() == parent) return true;
            if (!templates.Items.TryGetValue(at.Parent, out var up)) return false;
            at = up;
        }
    }

    public void SendMail()
    {
        foreach (var (id, profile) in saves.GetProfiles()) SendMail(id, profile);
    }

    /// <summary>Sends whatever is due, counted in real time. Missed periods aren't made up for.</summary>
    private void SendMail(MongoId id, SptProfile profile)
    {
        var pmc = profile.CharacterData?.PmcData;
        if (pmc?.Info is null || profile.SptData is null) return;
        foreach (var effect in data.Effects(pmc, "scheduled_mail").ToList())
        {
            var key = effect.MailTemplateId?.ToString() ?? "";
            if (!data.Mail.TryGetValue(key, out var letter)) continue;
            var sent = profile.SptData!.ExtensionData!;
            var last = sent.TryGetValue(SentKey + key, out var v) && long.TryParse(v?.ToString(), out var t) ? t : 0;
            if (last > 0 && (letter.Once || time.GetTimeStamp() - last < (long)(effect.PeriodUnixSeconds ?? 604800))) continue;
            sent[SentKey + key] = time.GetTimeStamp();
            mail.SendSystemMessageToPlayer(id, letter.Text, Attach(letter), letter.Once ? 12 * Month : Month);
        }
    }

    private List<Item> Attach(Mail letter)
    {
        var items = new List<Item>();
        foreach (var (tpl, count) in letter.Items)
        {
            var max = Math.Max(1, templates.Items[new MongoId(tpl)].Properties?.StackMaxSize ?? 1);
            for (var left = count; left > 0; left -= max)
                items.Add(new Item { Id = new MongoId(), Template = new MongoId(tpl), Upd = new Upd { StackObjectsCount = Math.Min(left, max) } });
        }
        return items;
    }
}

[Injectable(InjectionType.Singleton)]
public sealed class CreateProfilePatch : AbstractPatch
{
    private static CharacterSetup _setup = null!;
    public CreateProfilePatch(CharacterSetup setup) => _setup = setup;

    protected override MethodBase GetTargetMethod() => typeof(CreateProfileService).GetMethod(nameof(CreateProfileService.CreateProfile))!;

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, ProfileCreateRequestData request, ref ValueTask<string> __result) =>
        __result = _setup.Finish(__result, sessionId, CharacterSetup.Requested(request));
}

[Injectable]
public sealed class MailTimer(CharacterSetup setup) : SPTarkov.Server.Core.DI.IOnUpdate
{
    public Task<bool> OnUpdateAsync(long secondsSinceLastRun, CancellationToken cancellationToken)
    {
        if (secondsSinceLastRun < 60) return Task.FromResult(false);
        setup.SendMail();
        return Task.FromResult(true);
    }
}
