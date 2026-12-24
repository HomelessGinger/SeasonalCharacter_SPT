using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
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

/// <summary>Puts the chosen modifiers on a character, along with everything the official server would have set up for them.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class CharacterSetup(SeasonData data, SaveServer saves, TemplateTable templates, MailSendService mail, TimeUtil time, IEnumerable<IModifierEffect> addOns, ISptLogger<CharacterSetup> logger)
{
    private const string SentKey = "seasonalCharacterMail:";
    private const string SkillKey = "seasonalCharacterSkills:";
    private const string ExistingKey = "seasonalCharacterExisting:";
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
        var profile = saves.GetProfile(sessionId);
        if (profile.CharacterData?.PmcData is not { } pmc) return result;

        // The picker sends the ones to add. A season-wide modifier in that list is one the player switched off.
        var seasons = data.Seasons.TakeFrom(requested);
        var common = data.Seasons.OneOfEach(data.Common.Where(p => !requested.Remove(p.Id.ToString()) && data.Seasons.IsIn(p, seasons)).ToList());
        // The picker doesn't let the player switch these off. This is for a client half that doesn't know about them.
        var missing = data.Common.Where(p => data.Seasons.IsIn(p, seasons) && data.Required.Contains(p.Id.ToString()) && !common.Any(c => data.Seasons.Same(c, p))).ToList();
        common.AddRange(data.Seasons.OneOfEach(missing));
        if (missing.Count > 0) logger.Warning($"[Seasonal Character] {string.Join(" and ", missing.Select(data.NameOf).Distinct())} can't be switched off in this season, so the character has {(missing.Count > 1 ? "them" : "it")} anyway");
        var picked = data.Personal.Where(p => requested.Contains(p.Id.ToString()) && data.Seasons.IsIn(p, seasons)).ToList();
        if (picked.Count != requested.Count) logger.Warning($"[Seasonal Character] {requested.Count - picked.Count} chosen modifiers aren't available and were skipped");
        if (BreaksRules(picked) is { } why)
        {
            logger.Error($"[Seasonal Character] {why} Only the common modifiers were applied.");
            picked.Clear();
        }

        // A wiped profile starts over, so what an earlier character received doesn't count.
        if (profile.SptData?.ExtensionData is { } notes)
            foreach (var key in notes.Keys.Where(k => k is not null && (k.StartsWith(SentKey) || k.StartsWith(SkillKey) || k.StartsWith(ExistingKey))).ToList()) notes.Remove(key);
        pmc.SeasonalPerks = [];
        pmc.SeasonalPerkEffectParameters = new SeasonalPerkEffectParameters { Allergy = [] };
        Change(profile, pmc, [], [.. common, .. picked]);
        Decided(profile, data.Common);
        SeasonChoice.Save(profile, seasons);
        SendMail(sessionId, profile);
        await saves.SaveProfileAsync(sessionId);
        logger.Success($"[Seasonal Character] new character ({(seasons.Count == 0 ? "no season" : string.Join(" + ", data.Seasons.All.Where(s => seasons.Contains(s.Id)).Select(s => s.Name)))}) has {picked.Count} chosen and {common.Count} common modifiers");
        return result;
    }

    /// <summary>
    /// Changes an existing character. The answer has an "error" for the player, or everything the running game needs to know, since
    /// it has its own copy of the character.
    /// </summary>
    public async Task<JsonObject> Edit(MongoId sessionId, List<string>? requested)
    {
        var profile = saves.GetProfile(sessionId);
        static JsonObject No(string why) => new() { ["error"] = why };
        if (requested is null) return No("The game sent a request the server doesn't understand. Are both halves of the mod the same version?");
        if (profile?.CharacterData?.PmcData is not { Info: not null } pmc) return No("This profile has no character yet.");

        var known = data.Common.Concat(data.Personal).ToList();
        var wanted = known.Where(p => requested.Contains(p.Id.ToString())).ToList();
        if (wanted.Count != requested.Distinct().Count()) return No("The server doesn't have some of these modifiers any more. Restart the game.");
        var had = (pmc.SeasonalPerks ?? []).Select(x => x.ToString()).ToHashSet();
        var removed = known.Where(p => had.Contains(p.Id.ToString()) && !wanted.Contains(p)).ToList();
        var seasons = data.Seasons.Of(profile);
        var required = data.Common.Where(p => data.Required.Contains(p.Id.ToString()) && data.Seasons.IsIn(p, seasons)).ToList();
        if (removed.FirstOrDefault(p => !CanUndo(p) || required.Any(r => data.Seasons.Same(r, p))) is { } stuck) return No($"{data.NameOf(stuck)} can't be removed.");
        if (BreaksRules(wanted.Where(data.Personal.Contains)) is { } why) return No(why);
        if (data.Seasons.Twice(wanted) is var (one, _)) return No($"You can only have one version of {data.Names.GetValueOrDefault(one, one)}.");

        var (skills, standing) = (Skills(pmc), Standing(pmc));
        pmc.SeasonalPerkEffectParameters ??= new SeasonalPerkEffectParameters();
        pmc.SeasonalPerkEffectParameters.Allergy ??= [];
        var added = wanted.Where(p => !had.Contains(p.Id.ToString())).ToList();
        Change(profile, pmc, removed, added);
        Decided(profile, [.. added, .. removed]);
        SendMail(sessionId, profile);
        await saves.SaveProfileAsync(sessionId);
        logger.Success($"[Seasonal Character] {pmc.Info.Nickname}: {added.Count} modifiers added, {removed.Count} removed");

        return new JsonObject
        {
            ["modifiers"] = new JsonArray([.. pmc.SeasonalPerks!.Select(x => (JsonNode)x.ToString())]),
            ["skills"] = Differences(skills, Skills(pmc)),
            ["standing"] = Differences(standing, Standing(pmc)),
            ["allergy"] = new JsonObject(pmc.SeasonalPerkEffectParameters.Allergy.Select(a =>
                KeyValuePair.Create(a.Key.ToString(), (JsonNode?)new JsonArray([.. (a.Value.TargetItems ?? []).Select(x => (JsonNode)x.ToString())])))),
        };
    }

    /// <summary>
    /// "addToExisting" in a season file: true gives the modifier to characters made before it was there, false takes it back from
    /// those that got it that way. Each character gets it once at most, so a player who removes it, or says false, is left alone
    /// after that, also when an update of the mod brings the setting back.
    /// </summary>
    public async Task AddToExisting()
    {
        foreach (var (id, profile) in saves.GetProfiles())
            try
            {
                if (profile.CharacterData?.PmcData is not { Info: not null } pmc || profile.SptData?.ExtensionData is not { } notes) continue;
                var had = (pmc.SeasonalPerks ?? []).Select(x => x.ToString()).ToHashSet();
                var (added, removed, news) = (new List<SeasonalPerk>(), new List<SeasonalPerk>(), false);
                foreach (var perk in data.Common)
                {
                    if (!data.AddToExisting.TryGetValue(perk.Id.ToString(), out var yes) || !data.Seasons.IsIn(perk, data.Seasons.Of(profile))) continue;
                    var key = ExistingKey + perk.Id;
                    var note = notes.TryGetValue(key, out var n) ? n?.ToString() : null;
                    if (yes ? note is not null : note == "off") continue;
                    var has = had.Contains(perk.Id.ToString());
                    if (yes && had.Count > 0 && !has) added.Add(perk); // without any modifiers it's an ordinary character, which stays one
                    if (!yes && note == "added" && has) removed.Add(perk);
                    notes[key] = !yes ? "off" : added.Contains(perk) ? "added" : "decided";
                    news = true;
                }
                if (!news) continue;
                if (added.Count + removed.Count > 0)
                {
                    pmc.SeasonalPerkEffectParameters ??= new SeasonalPerkEffectParameters();
                    pmc.SeasonalPerkEffectParameters.Allergy ??= [];
                    Change(profile, pmc, removed, added);
                }
                await saves.SaveProfileAsync(id);
                if (added.Count > 0) logger.Success($"[Seasonal Character] {pmc.Info.Nickname} now has {string.Join(" and ", added.Select(data.NameOf))}, which {(added.Count > 1 ? "are" : "is")} new since the character was made. To undo it, set \"addToExisting\" to false in the season file.");
                if (removed.Count > 0) logger.Success($"[Seasonal Character] {pmc.Info.Nickname} no longer has {string.Join(" and ", removed.Select(data.NameOf))}");
            }
            catch (Exception e) { logger.Error($"[Seasonal Character] couldn't give the new modifiers to {profile.CharacterData?.PmcData?.Info?.Nickname}: {e}"); }
    }

    public List<string> SeasonsOf(MongoId sessionId) => data.Seasons.Of(saves.ProfileExists(sessionId) ? saves.GetProfile(sessionId) : null);

    /// <summary>The player has chosen whether to have these, so AddToExisting leaves them alone.</summary>
    private static void Decided(SptProfile profile, IEnumerable<SeasonalPerk> perks)
    {
        if (profile.SptData?.ExtensionData is { } notes) foreach (var perk in perks) notes[ExistingKey + perk.Id] = "decided";
    }

    private static Dictionary<string, double> Skills(PmcData pmc) => (pmc.Skills?.Common ?? []).GroupBy(s => s.Id.ToString()).ToDictionary(g => g.Key, g => g.First().Progress);
    private static Dictionary<string, double> Standing(PmcData pmc) => (pmc.TradersInfo ?? []).ToDictionary(t => t.Key.ToString(), t => t.Value.Standing ?? 0);
    private static JsonObject Differences(Dictionary<string, double> before, Dictionary<string, double> after) =>
        new(after.Where(x => before.GetValueOrDefault(x.Key) != x.Value).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));

    /// <summary>
    /// Whether the modifier can be taken off again. The season file decides. If it doesn't say, one-time rewards can't, and the
    /// rest is up to the add-on that does the effect. A required one always stays.
    /// </summary>
    public bool CanUndo(SeasonalPerk perk) => !data.Required.Contains(perk.Id.ToString()) && (data.CanUndo.TryGetValue(perk.Id.ToString(), out var says) ? says
        : !(perk.Effects ?? []).Any(e => e.EffectId == "scheduled_mail" && data.Mail.GetValueOrDefault(e.MailTemplateId?.ToString() ?? "")?.Once == true) && CodeOf(perk).All(x => x.AddOn.CanUndo));

    private string? BreaksRules(IEnumerable<SeasonalPerk> personal)
    {
        var picked = personal.ToList();
        if (picked.Sum(p => p.Points ?? 0) is < 0 and var points) return $"The modifiers cost {-points} more points than you have.";
        foreach (var p in picked)
            if (picked.FirstOrDefault(o => p.MutuallyExclusiveSeasonalPerkIds?.Contains(o.Id) == true) is { } other)
                return $"{data.NameOf(p)} and {data.NameOf(other)} can't be combined.";
        return null;
    }

    private void Change(SptProfile profile, PmcData pmc, List<SeasonalPerk> removed, List<SeasonalPerk> added)
    {
        // Modifiers whose season file isn't there at the moment stay on the character, for when it's back.
        var now = (pmc.SeasonalPerks ?? []).Where(x => removed.All(p => p.Id != x)).Concat(added.Select(p => p.Id)).ToList();
        foreach (var perk in removed)
        {
            TakeSkills(profile, pmc, perk);
            Run(perk, "undoing", (addOn, settings) => addOn.OnRemoved(pmc, settings));
        }
        pmc.SeasonalPerks = now;
        // All of them again, not only the new ones: a removed modifier may have hidden what another one gives.
        foreach (var perk in data.Common.Concat(data.Personal).Where(p => now.Contains(p.Id))) GiveSkills(profile, pmc, perk);
        foreach (var perk in added)
        {
            ChooseAllergens(pmc, perk);
            Run(perk, "adding", (addOn, settings) => addOn.OnAdded(pmc, settings));
        }
    }

    private IEnumerable<(IModifierEffect AddOn, JsonObject Settings)> CodeOf(SeasonalPerk perk) =>
        from settings in data.CodeEffects.GetValueOrDefault(perk.Id.ToString()) ?? []
        from addOn in addOns
        where addOn.EffectId == settings["effectId"]?.GetValue<string>()
        select (addOn, settings);

    private void Run(SeasonalPerk perk, string what, Action<IModifierEffect, JsonObject> action)
    {
        foreach (var (addOn, settings) in CodeOf(perk))
            try { action(addOn, settings); }
            catch (Exception e) { logger.Error($"[Seasonal Character] {what} \"{addOn.EffectId}\" of {data.NameOf(perk)} failed in its add-on: {e}"); }
    }

    /// <summary>Raises skills to the modifier's starting level, and notes by how much so that part can be taken back.</summary>
    private void GiveSkills(SptProfile profile, PmcData pmc, SeasonalPerk perk)
    {
        foreach (var effect in perk.Effects?.Where(e => e.EffectId == "skill_level_preset") ?? [])
        {
            var skills = pmc.Skills!.Common!.ToList();
            var given = Given(profile, perk);
            foreach (var name in effect.SkillIds ?? [])
            {
                if (!Enum.TryParse<SkillTypes>(name, out var id)) continue;
                var skill = skills.FirstOrDefault(s => s.Id == id);
                if (skill is null) skills.Add(skill = new CommonSkill { Id = id });
                var extra = (effect.IntValue ?? 0) * 100 - skill.Progress;
                if (extra <= 0) continue; // already higher
                skill.Progress += extra;
                skill.LastAccess = time.GetTimeStamp();
                given[name] = given.GetValueOrDefault(name) + extra;
            }
            pmc.Skills.Common = skills;
            if (given.Count > 0) profile.SptData!.ExtensionData![SkillKey + perk.Id] = JsonSerializer.Serialize(given);
        }
    }

    /// <summary>Takes back what GiveSkills added. Points earned since then stay.</summary>
    private static void TakeSkills(SptProfile profile, PmcData pmc, SeasonalPerk perk)
    {
        foreach (var (name, extra) in Given(profile, perk))
            if (pmc.Skills?.Common?.FirstOrDefault(s => s.Id.ToString() == name) is { } skill) skill.Progress = Math.Max(0, skill.Progress - extra);
        profile.SptData?.ExtensionData?.Remove(SkillKey + perk.Id);
    }

    private static Dictionary<string, double> Given(SptProfile profile, SeasonalPerk perk) =>
        profile.SptData?.ExtensionData?.TryGetValue(SkillKey + perk.Id, out var note) == true && note?.ToString() is { Length: > 0 } text
            ? JsonSerializer.Deserialize<Dictionary<string, double>>(text) ?? [] : [];

    private void ChooseAllergens(PmcData pmc, SeasonalPerk perk)
    {
        var chosen = pmc.SeasonalPerkEffectParameters!.Allergy!;
        // Kept when the modifier is removed, so taking it again can't be used to draw different ones.
        if (chosen.ContainsKey(perk.Id)) return;
        foreach (var effect in perk.Effects?.Where(e => e.EffectId == "allergy") ?? [])
        {
            var matches = templates.Items.Values.Where(i => i.Type == "Item" && i.Properties?.QuestItem != true && Matches(i, effect.ItemFilter)
                && (Named(effect.ItemFilter, i) || i.Properties?.CanSellOnRagfair == true)).Select(i => i.Id).ToArray();
            Random.Shared.Shuffle(matches);
            chosen[perk.Id] = new AllergyPerkEffectParameters { TargetItems = matches.Take(effect.RandomSlotCount ?? matches.Length).ToList() };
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
public sealed class MailTimer(CharacterSetup setup, Achievements achievements) : SPTarkov.Server.Core.DI.IOnUpdate
{
    public async Task<bool> OnUpdateAsync(long secondsSinceLastRun, CancellationToken cancellationToken)
    {
        if (secondsSinceLastRun < 60) return false;
        setup.SendMail();
        await achievements.CheckAll();
        return true;
    }
}
