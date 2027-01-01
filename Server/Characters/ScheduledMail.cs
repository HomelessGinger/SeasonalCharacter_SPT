using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>scheduled_mail: letters with items, once or again and again.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class ScheduledMail(SeasonData data, SaveServer saves, TemplateTable templates, MailSendService mail, TimeUtil time, WholeItems whole,
    ModTexts texts)
{
    public const string Id = "scheduled_mail";

    /// <summary>On the character, for each letter: when it was last sent.</summary>
    public const string Key = "seasonalCharacterMail:";
    private const long Week = 7 * 24 * 3600, Month = 30 * 24 * 3600;

    public void SendAll()
    {
        foreach (var (sessionId, profile) in saves.GetProfiles()) Send(sessionId, profile);
    }

    /// <summary>Sends whatever is due, counted in real time. Missed periods aren't made up for.</summary>
    public void Send(MongoId sessionId, SptProfile profile)
    {
        var pmc = profile.CharacterData?.PmcData;
        if (pmc?.Info is null || profile.SptData is null) return;
        foreach (var effect in data.Effects(pmc, Id))
        {
            var template = effect.MailTemplateId?.ToString() ?? "";
            if (!data.Mail.TryGetValue(template, out var letter)) continue;

            var notes = profile.SptData.ExtensionData!;
            var key = Key + (letter.Note ?? template);
            var now = time.GetTimeStamp();
            var lastSent = notes.TryGetValue(key, out var note) && long.TryParse(note?.ToString(), out var noted) ? noted : 0;
            if (lastSent > now)
            {
                // The computer's clock was ahead, so the wait starts over.
                lastSent = now;
                notes[key] = now;
            }
            var period = (long)(effect.PeriodUnixSeconds ?? Week);
            if (lastSent > 0 && (letter.Once || now - lastSent < period)) continue;

            notes[key] = now;
            var text = letter.TextKey is { } textKey ? texts.For(sessionId).Find(textKey) : null;
            mail.SendSystemMessageToPlayer(sessionId, text ?? letter.Text, Attachments(letter), letter.Once ? 12 * Month : Month);
        }
    }

    private List<Item> Attachments(Mail letter)
    {
        var items = new List<Item>();
        foreach (var (tpl, count) in letter.Items)
        {
            var stackSize = Math.Max(1, templates.Items[new MongoId(tpl)].Properties?.StackMaxSize ?? 1);
            for (var left = count; left > 0; left -= stackSize)
            {
                var goods = whole.Make(new MongoId(tpl));
                goods[0].Upd ??= new Upd();
                goods[0].Upd!.StackObjectsCount = Math.Min(left, stackSize);
                items.AddRange(goods);
            }
        }
        return items;
    }
}

/// <summary>Once a minute: letters that are due, and achievements that were earned outside raids.</summary>
[Injectable]
public sealed class MailTimer(ScheduledMail mail, Achievements achievements) : IOnUpdate
{
    public async Task<bool> OnUpdateAsync(long secondsSinceLastRun, CancellationToken cancellationToken)
    {
        if (secondsSinceLastRun < 60) return false;
        mail.SendAll();
        await achievements.CheckAll();
        return true;
    }
}
