using System.Globalization;
using EFT.SeasonalPerks;
using EFT.UI;
using HarmonyLib;
using TMPro;

namespace SeasonalCharacter;

/// <summary>Adds what the game doesn't know about a modifier to its card. Common modifiers get the same from CommonCardPatch.</summary>
[HarmonyPatch(typeof(SeasonalPersonalPerkView), nameof(SeasonalPersonalPerkView.Show))]
internal static class PermanentPatch
{
    private const string StatusStart = "\n<color=#e0a040>• ";
    /// <summary>The room below the name on the game's cards.</summary>
    private const float TextWidth = 600, TextHeight = 94;
    private const float SmallestText = 11;

    /// <summary>The game's own size. It uses a card again for another modifier, so a smaller one has to be undone.</summary>
    private static float? _textSize;

    private static void Postfix(SeasonalPersonalPerkView __instance, PersonalPerk perk)
    {
        var id = perk.Id.ToString();
        Mark(__instance._description, id);
        CardExtras.Tag(__instance._points, id);
        CardExtras.HideVersions(__instance.transform);
    }

    /// <summary>
    /// Says so on the card if a modifier can't be removed later. When nothing can, there's no need to. Required ones have a tag that
    /// says it. Also shows how a deadline or the flea market stands.
    /// </summary>
    public static void Mark(TextMeshProUGUI description, string id)
    {
        MarkStatus(description, id);
        if (ServerInfo.CanEdit && ServerInfo.Permanent.Contains(id) && !Choice.Now.Requires(id))
        {
            var note = $"\n<color=#b8a878>• {Words.Say("Can't be removed later")}</color>";
            if (!description.text.EndsWith(note)) description.text += note;
        }
        Fit(description);
    }

    /// <summary>Makes a text smaller that's too long for the card. That depends on the language.</summary>
    private static void Fit(TextMeshProUGUI description)
    {
        _textSize ??= description.fontSize;
        var size = _textSize.Value;
        description.fontSize = size;
        while (size > SmallestText && description.GetPreferredValues(description.text, TextWidth, 0).y > TextHeight)
            description.fontSize = size -= 0.5f;
    }

    /// <summary>On a deadline the character has, how long there is left. In character creation there's no character to have one.</summary>
    private static void MarkStatus(TextMeshProUGUI description, string id)
    {
        var text = description.text;
        var oldStatusAt = text.IndexOf(StatusStart, StringComparison.Ordinal);
        if (oldStatusAt >= 0)
        {
            text = text[..oldStatusAt];
            description.text = text;
        }
        if (!Choice.Creating && Status(id) is { } status) description.text = text + StatusStart + status + "</color>";
    }

    private static string? Status(string id)
    {
        if (ServerInfo.Deadlines.TryGetValue(id, out var deadline)) return DeadlineStatus(deadline);
        if (Editor.TasksMissing.Contains(id)) return Words.Say("Restart the game to get its tasks");
        return ServerInfo.Market is { } market && market.Modifier == id ? MarketStatus(market) : null;
    }

    private static string DeadlineStatus(Deadline deadline) => deadline.State switch
    {
        "reached" => Words.Say("Ending reached in time. This character is safe"),
        "missed" => Words.Say("Missed. This is a backup, so it won't be wiped again"),
        "over" => Words.Say("Time ran out. This character is wiped at the next game start"),
        _ => Words.Say("Deadline: {0} ({1})", Date(deadline.Ends), TimeLeft(deadline.Left)),
    };

    private static string MarketStatus(MarketState market)
    {
        if (market.State == "open") return Words.Say("The Flea Market is open");
        if (market.State == "blocked") return Words.Say("Stays closed because of another modifier");
        var opens = Words.Say("Opens by {0} ({1})", Date(market.Ends), TimeLeft(market.Left));
        if (market.Needed <= 0) return opens;
        if (Market.TaskMissing) return $"{Words.Say("Restart the game for its task.")} {opens}";
        return $"{Words.Say("{0} of {1} liters.", Math.Round(market.Liters, 2), Math.Round(market.Needed, 2))} {opens}";
    }

    private static string Date(DateTime at) => at.ToString(Words.Say("MMMM d, yyyy, HH:mm"), CultureInfo.InvariantCulture);

    private static string TimeLeft(TimeSpan time) => time switch
    {
        { TotalDays: >= 2 } => Words.Say("{0} days left", (int)time.TotalDays),
        { TotalHours: >= 2 } => Words.Say("{0} hours left", (int)time.TotalHours),
        { TotalMinutes: >= 2 } => Words.Say("{0} minutes left", (int)time.TotalMinutes),
        _ => Words.Say("about a minute left"),
    };
}
