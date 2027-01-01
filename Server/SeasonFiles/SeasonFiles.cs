using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Seasons;

namespace SeasonalCharacter.Server;

/// <summary>
/// Adds modifiers from seasons/*.json. A file has the same shape as the game's own season data ("common" and "personal" lists),
/// so a future season can be dropped in as is. Names, pictures and mail can be written next to each modifier; HOW-TO.md explains it.
/// "Kord Breach.json" holds the game's own modifiers the same way, so those can be changed too. The game's data is what's left
/// when that file is missing or has a mistake in it.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonFiles(
    SeasonData data, SeasonFolder folder, ModifierIds ids, SeasonReader reader, SeasonLinks links, SeasonMail mail, SeasonTexts texts,
    ModTexts modTexts)
{
    /// <summary>Effects done by this mod's own code. They don't need to be listed under "codeEffects".</summary>
    public static readonly string[] Own =
        [MapSpawns.Extra, MapSpawns.Set, MapSpawns.Swap, Shortage.Id, Trades.Id, BotLoot.Id, Market.Id, SeasonTasks.Switch, .. MoreEffects.All];

    /// <summary>One kind of effect, straight from the files, for what has to happen before Load. Mistakes are skipped here, since Load reports them.</summary>
    public List<(string Modifier, JsonObject Effect)> Early(string effectId)
    {
        var found = new Dictionary<string, List<JsonObject>>();
        foreach (var file in folder.Files.Where(f => f.IsOn || f.IsBuiltIn))
        {
            foreach (var modifier in file.Modifiers.OfType<JsonObject>())
            {
                try
                {
                    // A later file replaces what an earlier one says about the same modifier, also by switching it off.
                    var id = ids.IdOf(modifier, file);
                    var isOn = file.IsOn && modifier["enabled"]?.GetValue<bool>() != false;
                    found[id] = isOn ? EffectsOf(modifier, effectId) : [];
                }
                catch (Exception) { }
            }
        }
        return found.SelectMany(m => m.Value.Select(effect => (m.Key, effect))).ToList();
    }

    public void Load(IReadOnlyDictionary<string, string> english)
    {
        LeaveOutLaterSeasons();
        // SPT's own data is the first season, which its file goes over once more.
        foreach (var perk in data.All)
        {
            var id = perk.Id.ToString();
            data.Seasons.SeasonOf[id] = folder.FirstSeason;
            foreach (var effect in perk.Effects ?? [])
            {
                if (effect.MailTemplateId is { } letter) mail.Claim(letter.ToString(), id);
            }
        }
        data.Seasons.First = folder.FirstSeason;

        foreach (var file in folder.Files)
        {
            try { reader.Read(file); }
            catch (Exception e) { folder.ReportSkipped(file.Name, e); }
        }
        links.Connect(english);
        modTexts.Load();
        texts.AddToGame(english);
    }

    private static List<JsonObject> EffectsOf(JsonObject modifier, string effectId) =>
        (modifier["effects"] as JsonArray ?? []).OfType<JsonObject>().Where(e => e["effectId"]?.GetValue<string>() == effectId).ToList();

    /// <summary>
    /// SPT's Season Backport puts the modifiers of a later season in SPT's list, but most of them don't do anything there. Those of
    /// a season this mod has come from its file. Of the rest, only the ones that work are kept.
    /// </summary>
    private void LeaveOutLaterSeasons()
    {
        var firstSeasons = FindFirstSeasons();
        if (firstSeasons.Count == 0) return;

        // SPT's list also has another order, and the game shows the modifiers in the order they come.
        var order = firstSeasons.Keys.Index().ToDictionary(x => x.Item, x => x.Index);
        foreach (var list in new[] { data.Common, data.Personal })
        {
            list.RemoveAll(perk => firstSeasons.TryGetValue(perk.Id.ToString(), out var number) ? number > 1 : !DoesSomething(perk));
            var sorted = list.OrderBy(p => order.GetValueOrDefault(p.Id.ToString(), int.MaxValue)).ToList();
            list.Clear();
            list.AddRange(sorted);
        }
    }

    /// <summary>By modifier ID, in the order of the files: the number of the first of the game's seasons that has it.</summary>
    private static Dictionary<string, int> FindFirstSeasons()
    {
        var seasons = new Dictionary<string, int>();
        if (!Directory.Exists(ModFolder.Defaults)) return seasons;
        foreach (var path in Directory.GetFiles(ModFolder.Defaults, "*.json"))
        {
            try
            {
                if (SeasonFile.Read(path) is not { IsBuiltIn: true, Number: { } number } file) continue;
                foreach (var modifier in file.Modifiers)
                {
                    if (modifier?["id"]?.GetValue<string>() is { } id)
                        seasons[id] = Math.Min(number, seasons.GetValueOrDefault(id, number));
                }
            }
            catch (Exception) { } // SeasonDefaults has reported it
        }
        return seasons;
    }

    private static bool DoesSomething(SeasonalPerk perk) =>
        perk.Effects?.Any(e => e.EffectId is { } id && id != "stub" && EffectChecks.IsGameEffect(id)) == true;
}
