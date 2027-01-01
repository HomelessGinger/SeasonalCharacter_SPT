using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>
/// deadline: a character that hasn't reached one of the story's endings in time is wiped, after a backup. The days are real ones and
/// start when it gets the modifier. It only happens when the game starts, never while someone is playing.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Deadline(SeasonData data, SaveServer saves, TemplateTable templates, MailSendService mail, TimeUtil time,
    ModTexts texts, ISptLogger<Deadline> logger)
{
    public const string Id = "deadline";

    /// <summary>
    /// On the character, for each modifier: when its time started, or that it was missed. A backup says it was missed, so that it
    /// can be played on.
    /// </summary>
    public const string Key = "seasonalCharacterDeadline:";

    /// <summary>How a deadline stands. The client half knows these words, and "missed" is also what the character notes.</summary>
    private const string Running = "running", Over = "over", Reached = "reached", Missed = "missed";

    /// <summary>On the account, since the character is gone: its name and where the backup is. Before 1.5.0 it was the whole text.</summary>
    private const string WipedKey = "seasonalCharacterWiped";
    private const string Profiles = "user/profiles", Backups = Profiles + "/SeasonalCharacter-deadline";

    /// <summary>Notes that a modifier's time starts now.</summary>
    public static void Start(SptProfile profile, string modifier, long now)
    {
        if (profile.SptData?.ExtensionData is { } notes) notes[Key + modifier] = now;
    }

    public static void Stop(SptProfile profile, string modifier) => profile.SptData?.ExtensionData?.Remove(Key + modifier);

    /// <summary>What the cards show, and what to say to someone whose character was wiped.</summary>
    public void Describe(MongoId sessionId, JsonObject info)
    {
        if (!saves.ProfileExists(sessionId)) return;
        var profile = saves.GetProfile(sessionId);
        if (profile.ProfileInfo?.IsWiped == true)
        {
            info["wiped"] = WipedText(profile, texts.For(sessionId));
            return;
        }
        var deadlines = new JsonObject();
        foreach (var (modifier, ends, state) in DeadlinesOf(profile))
        {
            deadlines.Add(modifier, new JsonObject { ["ends"] = ends, ["left"] = ends - time.GetTimeStamp(), ["state"] = state });
        }
        info["deadlines"] = deadlines;
    }

    /// <summary>The game is starting: wipes the character if its time is over.</summary>
    public async Task Check(MongoId sessionId)
    {
        if (!saves.ProfileExists(sessionId)) return;
        var profile = saves.GetProfile(sessionId);
        if (profile.ProfileInfo is not { } account || account.IsWiped == true || account.InvalidOrUnloadableProfile == true) return;
        var over = DeadlinesOf(profile).Where(d => d.State == Over).Select(d => d.Modifier).ToList();
        if (over.Count == 0) return;

        var notes = profile.SptData!.ExtensionData!;
        var name = profile.CharacterData!.PmcData!.Info!.Nickname;
        var notesBefore = over.ToDictionary(modifier => modifier, modifier => notes[Key + modifier]);
        string folder;
        try
        {
            foreach (var modifier in over) notes[Key + modifier] = Missed;
            folder = await Backup(sessionId);
        }
        catch (Exception e)
        {
            foreach (var (modifier, note) in notesBefore) notes[Key + modifier] = note;
            logger.Error($"[Seasonal Character] {name} missed the deadline, but wasn't wiped because the backup failed: {e}");
            return;
        }

        account.ExtensionData ??= [];
        account.ExtensionData[WipedKey] = new JsonObject { ["name"] = name, ["folder"] = folder }.ToJsonString();
        account.IsWiped = true;
        await saves.SaveProfileAsync(sessionId);
        logger.Warning($"[Seasonal Character] {WipedText(profile, texts.English)}");
    }

    /// <summary>The new character gets it as a letter too, since that stays.</summary>
    public void Tell(MongoId sessionId, SptProfile profile)
    {
        if (WipedText(profile, texts.For(sessionId)) is not { } text) return;
        profile.ProfileInfo!.ExtensionData!.Remove(WipedKey);
        mail.SendSystemMessageToPlayer(sessionId, text, null, 365 * 24 * 3600);
    }

    private static string? WipedText(SptProfile profile, Words words)
    {
        if (profile.ProfileInfo?.ExtensionData?.TryGetValue(WipedKey, out var value) != true || value?.ToString() is not { } note) return null;
        if (!note.StartsWith('{')) return note;
        var wiped = JsonNode.Parse(note)!;
        return words.Say("{0} didn't reach an ending before the deadline and was wiped. There's a backup. To play {0} again, close the game "
            + "and the server and copy the file from {1} to {2}. The new character will be replaced.",
            wiped["name"]!.ToString(), wiped["folder"]!.ToString(), Profiles);
    }

    /// <summary>How each deadline of a character stands. Starts the ones that have no usable start yet.</summary>
    private IEnumerable<(string Modifier, long Ends, string State)> DeadlinesOf(SptProfile profile)
    {
        if (profile.CharacterData?.PmcData is not { Info: not null } pmc) yield break;
        if (profile.SptData?.ExtensionData is not { } notes) yield break;
        foreach (var modifier in (pmc.SeasonalPerks ?? []).Select(id => id.ToString()))
        {
            var effect = data.CodeEffects.GetValueOrDefault(modifier)?.FirstOrDefault(e => e["effectId"]?.GetValue<string>() == Id);
            if (effect is null) continue;

            var note = notes.TryGetValue(Key + modifier, out var value) ? value?.ToString() : null;
            if (note == Missed)
            {
                yield return (modifier, 0, Missed);
                continue;
            }

            // Without a note the modifier got the effect later. A start in the future means that the computer's clock was ahead.
            var now = time.GetTimeStamp();
            if (!long.TryParse(note, out var start) || start > now)
            {
                start = now;
                notes[Key + modifier] = start;
            }
            var ends = start + (long)(effect["days"]!.GetValue<double>() * 24 * 3600);
            yield return (modifier, ends, StateOf(pmc, ends, now));
        }
    }

    private string StateOf(PmcData pmc, long ends, long now)
    {
        if (ReachedEnding(pmc, ends)) return Reached;
        return ends > now ? Running : Over;
    }

    /// <summary>Whether the character had done the last task of any ending by then. One that only has to be handed in counts.</summary>
    private bool ReachedEnding(PmcData pmc, long ends)
    {
        static bool IsDone(QuestStatusEnum status) => status is QuestStatusEnum.AvailableForFinish or QuestStatusEnum.Success;

        var lastTasks = (templates.Endings.Elements ?? [])
            .SelectMany(e => e.Conditions ?? [])
            .Where(c => c.ConditionType == "Quest")
            .Select(c => c.Target?.Item)
            .ToHashSet();
        var doneAt = (pmc.Quests ?? [])
            .Where(q => IsDone(q.Status) && lastTasks.Contains(q.QId.ToString()))
            .Select(q => q.StatusTimers?.Where(t => IsDone(t.Key)).Select(t => t.Value).DefaultIfEmpty(0).Min() ?? 0)
            .ToList();
        // The game also keeps a list of them, but without the time.
        return doneAt.Count > 0 ? doneAt.Any(t => t <= ends) : pmc.Ending?.Achieved is { Count: > 0 };
    }

    /// <summary>Not among SPT's own backups, which are deleted after a while.</summary>
    /// <returns>The folder it's in. Throws if there's no exact copy.</returns>
    private async Task<string> Backup(MongoId sessionId)
    {
        await saves.SaveProfileAsync(sessionId);
        var folder = $"{Backups}/{DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)}";
        Directory.CreateDirectory(folder);
        var original = $"{Profiles}/{sessionId}.json";
        var copy = $"{folder}/{sessionId}.json";
        File.Copy(original, copy);
        if (!File.ReadAllBytes(original).SequenceEqual(File.ReadAllBytes(copy))) throw new IOException("the copy isn't the same as the profile");
        return folder;
    }
}

[Injectable(InjectionType.Singleton)]
public sealed class DeadlinePatch : AbstractPatch
{
    private static Deadline _deadline = null!;
    private static ISptLogger<DeadlinePatch> _logger = null!;

    public DeadlinePatch(Deadline deadline, ISptLogger<DeadlinePatch> logger)
    {
        _deadline = deadline;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod() => typeof(GameController).GetMethod(nameof(GameController.GameStart))!;

    [PatchPrefix]
    public static void Prefix(MongoId sessionId)
    {
        try
        {
            _deadline.Check(sessionId).GetAwaiter().GetResult();
        }
        catch (Exception e)
        {
            _logger.Error($"[Seasonal Character] the deadline couldn't be checked: {e}");
        }
    }
}
