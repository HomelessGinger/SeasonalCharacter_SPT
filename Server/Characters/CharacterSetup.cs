using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Servers;

namespace SeasonalCharacter.Server;

/// <summary>
/// Decides which modifiers a character has: when it's created, when the player edits it, and when a season file adds one for
/// everyone.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class CharacterSetup(SeasonData data, SaveServer saves, ModifierChanges changes, ScheduledMail mail, Deadline deadline,
    ModTexts texts, ISptLogger<CharacterSetup> logger)
{
    /// <summary>On the character, for each modifier: whether AddToExisting has dealt with it, and how.</summary>
    private const string ExistingKey = "seasonalCharacterExisting:";
    private const string Decided = "decided", Added = "added", Off = "off";

    /// <summary>Everything the mod notes about one character, as opposed to the account.</summary>
    private static readonly string[] CharacterNotes = [ScheduledMail.Key, StartingSkills.Key, ExistingKey, Deadline.Key, Market.Key];

    /// <summary>Gives a new character its modifiers, once SPT has created it.</summary>
    public async ValueTask<string> Finish(ValueTask<string> creating, MongoId sessionId, List<string> requested)
    {
        var result = await creating;
        var profile = saves.GetProfile(sessionId);
        if (profile.CharacterData?.PmcData is not { } pmc) return result;

        var seasons = data.Seasons.TakeFrom(requested);
        var common = TakeCommon(requested, seasons);
        var picked = PickPersonal(requested, seasons);

        ForgetEarlierCharacter(profile);
        pmc.SeasonalPerks = [];
        pmc.SeasonalPerkEffectParameters = new SeasonalPerkEffectParameters { Allergy = [] };
        // First, so that what the modifiers give stays.
        if (common.Concat(picked).Any(p => data.Has(p.Id.ToString(), MoreEffects.EmptyStart))) EmptyStartEffect.Empty(pmc);
        changes.Apply(profile, pmc, [], [.. common, .. picked]);
        NoteDecided(profile, data.Common);
        SeasonChoice.Save(profile, seasons);
        mail.Send(sessionId, profile);
        deadline.Tell(sessionId, profile);
        await saves.SaveProfileAsync(sessionId);

        logger.Success($"[Seasonal Character] new character ({NamesOf(seasons)}) has {picked.Count} chosen and {common.Count} common modifiers");
        return result;
    }

    /// <summary>The season-wide modifiers of a new character. Takes their IDs out of the request.</summary>
    private List<SeasonalPerk> TakeCommon(List<string> requested, List<string> seasons)
    {
        var wanted = new List<SeasonalPerk>();
        foreach (var perk in data.Common)
        {
            // The picker sends the ones to add. A season-wide modifier in that list is one the player switched off.
            var switchedOff = requested.Remove(perk.Id.ToString());
            if (!switchedOff && data.Seasons.IsIn(perk, seasons)) wanted.Add(perk);
        }
        var common = data.Seasons.OneOfEach(wanted);

        // The picker doesn't let the player switch these off. This is for a client half that doesn't know about them.
        var missing = RequiredIn(seasons).Where(p => !common.Any(c => data.Seasons.Same(c, p))).ToList();
        common.AddRange(data.Seasons.OneOfEach(missing));
        common.RemoveAll(p => !data.HasNeeded(p, common.ToList()));
        if (missing.Count == 0) return common;

        var names = string.Join(" and ", missing.Select(data.NameOf).Distinct());
        var them = missing.Count > 1 ? "them" : "it";
        logger.Warning($"[Seasonal Character] {names} can't be switched off in this season, so the character has {them} anyway");
        return common;
    }

    private List<SeasonalPerk> PickPersonal(List<string> requested, List<string> seasons)
    {
        var picked = data.Personal.Where(p => requested.Contains(p.Id.ToString()) && data.Seasons.IsIn(p, seasons)).ToList();
        if (picked.Count != requested.Count)
        {
            logger.Warning($"[Seasonal Character] {requested.Count - picked.Count} chosen modifiers aren't available and were skipped");
        }
        if (BrokenRule(picked, texts.English) is { } why)
        {
            logger.Error($"[Seasonal Character] {why} Only the common modifiers were applied.");
            picked.Clear();
        }
        return picked;
    }

    /// <summary>A wiped profile starts over, so what an earlier character received doesn't count.</summary>
    private static void ForgetEarlierCharacter(SptProfile profile)
    {
        if (profile.SptData?.ExtensionData is not { } notes) return;
        foreach (var key in notes.Keys.Where(k => k is not null && CharacterNotes.Any(k.StartsWith)).ToList()) notes.Remove(key);
    }

    /// <summary>
    /// Changes an existing character. The answer has an "error" for the player, or everything the running game needs to know, since
    /// it has its own copy of the character.
    /// </summary>
    /// <param name="requestedSeasons">Null if they stay the same.</param>
    public async Task<JsonObject> Edit(MongoId sessionId, List<string>? requested, List<string>? requestedSeasons)
    {
        var profile = saves.GetProfile(sessionId);
        var words = texts.For(sessionId);
        if (requested is null)
            return Error(words.Say("The game sent a request the server doesn't understand. Are both halves of the mod the same version?"));
        if (profile?.CharacterData?.PmcData is not { Info: not null } pmc) return Error(words.Say("This profile has no character yet."));

        var known = data.All.ToList();
        var wanted = known.Where(p => requested.Contains(p.Id.ToString())).ToList();
        if (wanted.Count != requested.Distinct().Count())
            return Error(words.Say("The server doesn't have some of these modifiers any more. Restart the game."));

        var current = ModifiersOf(pmc);
        var removed = known.Where(p => current.Contains(p.Id.ToString()) && !wanted.Contains(p)).ToList();
        var added = wanted.Where(p => !current.Contains(p.Id.ToString())).ToList();
        var seasonsBefore = data.Seasons.Of(profile);
        var seasons = data.Seasons.Change(seasonsBefore, requestedSeasons);
        if (WhyNot(wanted, removed, added, seasonsBefore, seasons, words) is { } why) return Error(why);

        var skillsBefore = SkillsOf(pmc);
        var standingBefore = StandingOf(pmc);
        changes.Apply(profile, pmc, removed, added);
        NoteDecided(profile, [.. added, .. removed, .. LinkedTo([.. added, .. removed]), .. data.Common.Where(p => IsNew(SeasonOf(p), seasonsBefore, seasons))]);
        SeasonChoice.Save(profile, seasons);
        mail.Send(sessionId, profile);
        await saves.SaveProfileAsync(sessionId);
        logger.Success($"[Seasonal Character] {pmc.Info.Nickname} ({NamesOf(seasons)}): {added.Count} modifiers added, {removed.Count} removed");

        var allergens = pmc.SeasonalPerkEffectParameters!.Allergy!;
        return new JsonObject
        {
            ["modifiers"] = Ids(pmc.SeasonalPerks!),
            ["skills"] = Differences(skillsBefore, SkillsOf(pmc)),
            ["standing"] = Differences(standingBefore, StandingOf(pmc)),
            ["allergy"] = new JsonObject(allergens.Select(a => KeyValuePair.Create(a.Key.ToString(), (JsonNode?)Ids(a.Value.TargetItems ?? [])))),
        };
    }

    private static JsonObject Error(string why) => new() { ["error"] = why };

    private static JsonArray Ids(IEnumerable<MongoId> ids) => new([.. ids.Select(id => (JsonNode)id.ToString())]);

    /// <summary>Why the player can't change the character like this, or null if it's fine.</summary>
    private string? WhyNot(List<SeasonalPerk> wanted, List<SeasonalPerk> removed, List<SeasonalPerk> added,
        List<string> seasonsBefore, List<string> seasons, Words words)
    {
        var required = RequiredIn(seasons).ToList();
        var stuck = removed.FirstOrDefault(p => !changes.CanUndo(p) || (required.Any(r => data.Seasons.Same(r, p)) && !Has(wanted, p)));
        if (stuck is not null) return words.Say("{0} can't be removed.", words.NameOf(stuck));

        var missing = required.FirstOrDefault(p => IsNew(SeasonOf(p), seasonsBefore, seasons) && !Has(wanted, p));
        if (missing is not null) return words.Say("{0} is always on in {1}.", words.NameOf(missing), NamesOf([SeasonOf(missing)!]));

        var left = wanted.FirstOrDefault(p => IsNew(SeasonOf(p), seasons, seasonsBefore));
        if (left is not null)
            return words.Say("{0} is from {1}, so the character has to keep that season.", words.NameOf(left), NamesOf([SeasonOf(left)!]));

        var late = added.FirstOrDefault(p => data.AtStartOnly(p.Id.ToString()));
        if (late is not null) return words.Say("{0} can only be picked for a new character.", words.NameOf(late));

        var foreign = added.FirstOrDefault(p => !data.Seasons.IsIn(p, seasons));
        if (foreign is not null) return words.Say("{0} is from a season this character doesn't have.", words.NameOf(foreign));

        var alone = wanted.FirstOrDefault(p => !data.HasNeeded(p, wanted));
        if (alone is not null)
            return words.Say("{0} needs {1}.", words.NameOf(alone), words.NameOf(data.Find(data.Needs[alone.Id.ToString()])!));

        if (data.Seasons.Twice(wanted) is var (twice, _)) return words.Say("You can only have one version of {0}.", words.NameOf(data.Find(twice)!));
        return BrokenRule(wanted.Where(data.Personal.Contains).ToList(), words);
    }

    /// <summary>
    /// "addToExisting" in a season file: true gives the modifier to characters made before it was there, false takes it back from
    /// those that got it that way. Each character gets it once at most, so a player who removes it, or says false, is left alone
    /// after that, also when an update of the mod brings the setting back. One that needs another modifier waits for that one.
    /// </summary>
    public async Task AddToExisting()
    {
        foreach (var (id, profile) in saves.GetProfiles())
        {
            try
            {
                await AddToExisting(id, profile);
            }
            catch (Exception e)
            {
                logger.Error($"[Seasonal Character] couldn't give the new modifiers to {profile.CharacterData?.PmcData?.Info?.Nickname}: {e}");
            }
        }
    }

    private async Task AddToExisting(MongoId sessionId, SptProfile profile)
    {
        if (profile.CharacterData?.PmcData is not { Info: not null } pmc || profile.SptData?.ExtensionData is not { } notes) return;
        var current = ModifiersOf(pmc);
        var had = data.Common.Where(p => current.Contains(p.Id.ToString())).ToList();
        var seasons = data.Seasons.Of(profile);
        var added = new List<SeasonalPerk>();
        var removed = new List<SeasonalPerk>();
        var notesChanged = false;
        foreach (var perk in data.Common)
        {
            var id = perk.Id.ToString();
            if (!data.AddToExisting.TryGetValue(id, out var give) || !data.Seasons.IsIn(perk, seasons)) continue;
            var key = ExistingKey + id;
            var note = notes.TryGetValue(key, out var value) ? value?.ToString() : null;
            if (give)
            {
                if (note is not null || !data.HasNeeded(perk, had.Concat(added))) continue;
                if (CanGetLater(id, current)) added.Add(perk);
                notes[key] = Decided;
            }
            else
            {
                if (note == Off) continue;
                if (note == Added && current.Contains(id)) removed.Add(perk);
                notes[key] = Off;
            }
            notesChanged = true;
        }
        if (!notesChanged) return;

        added = data.Seasons.OneOfEach(added);
        var staying = had.Except(removed).Concat(added).ToList();
        removed.AddRange(had.Where(p => !removed.Contains(p) && !data.HasNeeded(p, staying)));
        added.RemoveAll(p => !data.HasNeeded(p, staying));
        foreach (var perk in added) notes[ExistingKey + perk.Id] = Added;
        if (added.Count + removed.Count > 0) changes.Apply(profile, pmc, removed, added);
        await saves.SaveProfileAsync(sessionId);

        if (added.Count > 0)
        {
            var are = added.Count > 1 ? "are" : "is";
            logger.Success($"[Seasonal Character] {pmc.Info.Nickname} now has {string.Join(" and ", added.Select(data.NameOf))}, which {are} new "
                + "since the character was made. To undo it, set \"addToExisting\" to false in the season file.");
        }
        if (removed.Count > 0)
        {
            logger.Success($"[Seasonal Character] {pmc.Info.Nickname} no longer has {string.Join(" and ", removed.Select(data.NameOf))}");
        }
    }

    /// <summary>Without any modifiers it's an ordinary character, which stays one. And one version of a modifier is enough.</summary>
    private bool CanGetLater(string modifier, HashSet<string> current) =>
        current.Count > 0
        && !current.Contains(modifier)
        && !data.AtStartOnly(modifier)
        && data.Seasons.Versions.GetValueOrDefault(modifier)?.Any(current.Contains) != true;

    /// <summary>The player has chosen whether to have these, so AddToExisting leaves them alone.</summary>
    private static void NoteDecided(SptProfile profile, IEnumerable<SeasonalPerk> perks)
    {
        if (profile.SptData?.ExtensionData is not { } notes) return;
        foreach (var perk in perks) notes[ExistingKey + perk.Id] = Decided;
    }

    /// <summary>The ones that need any of these.</summary>
    private IEnumerable<SeasonalPerk> LinkedTo(List<SeasonalPerk> perks) =>
        data.Common.Where(p => data.Find(data.Needs.GetValueOrDefault(p.Id.ToString())) is { } needed && Has(perks, needed));

    public List<string> SeasonsOf(MongoId sessionId) => data.Seasons.Of(saves.ProfileExists(sessionId) ? saves.GetProfile(sessionId) : null);

    private string? SeasonOf(SeasonalPerk perk) => data.Seasons.SeasonOf.GetValueOrDefault(perk.Id.ToString());

    private static bool IsNew(string? season, List<string> before, List<string> after) =>
        season is not null && after.Contains(season) && !before.Contains(season);

    /// <summary>Whether the modifier or another season's version of it is among these.</summary>
    private bool Has(List<SeasonalPerk> perks, SeasonalPerk perk) => perks.Any(p => data.Seasons.Same(p, perk));

    private string NamesOf(List<string> seasons)
    {
        var names = data.Seasons.All.Where(s => seasons.Contains(s.Id)).Select(s => s.Name).ToList();
        return names.Count == 0 ? "no season" : string.Join(" + ", names);
    }

    private IEnumerable<SeasonalPerk> RequiredIn(List<string> seasons) =>
        data.Common.Where(p => data.Required.Contains(p.Id.ToString()) && data.Seasons.IsIn(p, seasons));

    /// <summary>Which of the game's rules for personal modifiers these break, in words for the player, or null.</summary>
    private static string? BrokenRule(List<SeasonalPerk> personal, Words words)
    {
        var points = personal.Sum(p => p.Points ?? 0);
        if (points < 0) return words.Say("The modifiers cost {0} more points than you have.", -points);
        foreach (var perk in personal)
        {
            var other = personal.FirstOrDefault(o => perk.MutuallyExclusiveSeasonalPerkIds?.Contains(o.Id) == true);
            if (other is not null) return words.Say("{0} and {1} can't be combined.", words.NameOf(perk), words.NameOf(other));
        }
        return null;
    }

    private static HashSet<string> ModifiersOf(PmcData pmc) => (pmc.SeasonalPerks ?? []).Select(id => id.ToString()).ToHashSet();

    private static Dictionary<string, double> SkillsOf(PmcData pmc) =>
        (pmc.Skills?.Common ?? []).GroupBy(s => s.Id.ToString()).ToDictionary(g => g.Key, g => g.First().Progress);

    private static Dictionary<string, double> StandingOf(PmcData pmc) =>
        (pmc.TradersInfo ?? []).ToDictionary(t => t.Key.ToString(), t => t.Value.Standing ?? 0);

    /// <summary>The new values of what changed.</summary>
    private static JsonObject Differences(Dictionary<string, double> before, Dictionary<string, double> after) =>
        new(after.Where(x => before.GetValueOrDefault(x.Key) != x.Value).Select(x => KeyValuePair.Create(x.Key, (JsonNode?)x.Value)));
}
