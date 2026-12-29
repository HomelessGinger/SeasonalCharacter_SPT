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
    private const string PermanentNote = "\n<color=#b8a878>• Can't be removed later</color>";
    private const string StatusStart = "\n<color=#e0a040>• ";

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
        if (!ServerInfo.CanEdit || !ServerInfo.Permanent.Contains(id) || Choice.Now.Requires(id)) return;
        if (!description.text.EndsWith(PermanentNote)) description.text += PermanentNote;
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
        return ServerInfo.Market is { } market && market.Modifier == id ? MarketStatus(market) : null;
    }

    private static string DeadlineStatus(Deadline deadline) => deadline.State switch
    {
        "reached" => "Ending reached in time. This character is safe",
        "missed" => "Missed. This is a backup, so it won't be wiped again",
        "over" => "Time ran out. This character is wiped at the next game start",
        _ => $"Deadline: {Date(deadline.Ends)} ({TimeLeft(deadline.Left)})",
    };

    private static string MarketStatus(MarketState market)
    {
        if (market.State == "open") return "The Flea Market is open";
        if (market.State == "blocked") return "Stays closed because of another modifier";
        var opens = $"Opens by {Date(market.Ends)} ({TimeLeft(market.Left)})";
        if (market.Needed <= 0) return opens;
        if (Market.TaskMissing) return $"Restart the game for its task. {opens}";
        return $"{market.Liters:0.##} of {market.Needed:0.##} liters. {opens}";
    }

    private static string Date(DateTime at) => at.ToString("MMMM d, yyyy, HH:mm", CultureInfo.InvariantCulture);

    private static string TimeLeft(TimeSpan time) => time switch
    {
        { TotalDays: >= 2 } => $"{(int)time.TotalDays} days left",
        { TotalHours: >= 2 } => $"{(int)time.TotalHours} hours left",
        { TotalMinutes: >= 2 } => $"{(int)time.TotalMinutes} minutes left",
        _ => "about a minute left",
    };
}
