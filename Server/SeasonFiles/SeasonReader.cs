using System.Text;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Seasons;

namespace SeasonalCharacter.Server;

/// <summary>Adds what's in one season file to the game's data.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonReader(
    SeasonData data, ModifierIds ids, ModifierReader modifierReader, SeasonTexts texts, SeasonPictures pictures, Achievements achievements,
    SeasonTasks tasks, Translations translations, ISptLogger<SeasonFiles> logger)
{
    public void Read(SeasonFile file)
    {
        if (!file.IsOn && !file.IsBuiltIn) return;
        if (file.Root["common"] is null && file.Root["personal"] is null)
            throw new SeasonMistake("it has no \"common\" or \"personal\" list.");
        var seasonId = file.IsSeason ? file.SeasonId : null;
        var codeEffects = CodeEffectsOf(file);

        // From here on, a mistake only leaves out the part it's in.
        ReadTexts(file);
        var added = ReadModifiers(file, codeEffects);
        foreach (var perk in added)
        {
            if (seasonId is not null) data.Seasons.SeasonOf[perk.Id.ToString()] = seasonId;
            Place(perk);
        }
        if (file.IsOn)
        {
            ReadAchievements(file, seasonId);
            ReadTasks(file, seasonId);
        }
        translations.Read(file);
        logger.Info($"[Seasonal Character] {file.Season}: {added.Count(p => p.Type == "personal")} to choose from and {added.Count(p => p.Type == "common")} for everyone");

        if (seasonId is null)
        {
            var newCount = added.Count(p => !data.Seasons.SeasonOf.ContainsKey(p.Id.ToString()));
            if (newCount > 0) data.Seasons.AddOns.Add((file.Season, newCount));
        }
        else if (file.IsOn && data.Seasons.All.All(s => s.Id != seasonId)) // a season can be split over several files
        {
            data.Seasons.All.Add(DescribeSeason(file));
        }
    }

    /// <summary>The effects in this file that are done by code.</summary>
    private static HashSet<string> CodeEffectsOf(SeasonFile file)
    {
        var effects = (file.Root["codeEffects"] as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToHashSet();
        if (effects.FirstOrDefault(EffectChecks.IsGameEffect) is { } taken)
            throw new SeasonMistake($"\"codeEffects\" lists \"{taken}\", which the game already has. Pick another ID.");
        effects.UnionWith(SeasonFiles.Own);
        return effects;
    }

    private void ReadTexts(SeasonFile file)
    {
        if (file.IsSeason && file.Description is { } description) texts.Set(file.DescriptionKey, description);
        foreach (var (key, node) in file.Root["text"] as JsonObject ?? [])
        {
            if (node is JsonValue value && value.TryGetValue<string>(out var text)) texts.Set(ids.TextKeyOf(key, file), text);
            else logger.Warning($"[Seasonal Character] {file.Season}: \"{key}\" in \"text\" isn't text, so it was left out");
        }
    }

    private List<SeasonalPerk> ReadModifiers(SeasonFile file, HashSet<string> codeEffects)
    {
        var added = new List<SeasonalPerk>();
        foreach (var type in SeasonFile.Types)
        {
            foreach (var node in file.ModifiersOf(type))
            {
                var source = node as JsonObject;
                var label = source?["name"]?.ToString() ?? source?["id"]?.ToString() ?? "a modifier";
                try
                {
                    if (source is null) throw new SeasonMistake("it isn't a { } block");
                    var isOn = file.IsOn && source["enabled"]?.GetValue<bool>() != false;
                    if (isOn) added.Add(modifierReader.Read(source, type, file, codeEffects));
                    else Hide(ids.IdOf(source, file), label);
                }
                catch (Exception e)
                {
                    var outcome = data.Find(source?["id"]?.ToString()) is null ? "was left out" : "wasn't changed";
                    logger.Warning($"[Seasonal Character] {file.Season}: \"{label}\" {outcome}: {SeasonMistake.Explain(e)}");
                }
            }
        }
        return added;
    }

    /// <summary>Takes out a modifier that's switched off, which an earlier file or SPT may have.</summary>
    private void Hide(string id, string label)
    {
        RemoveFromLists(id);
        data.CodeEffects.Remove(id);
        data.Names.TryAdd(id, label); // so that a conflict with it isn't reported as a mistake
    }

    /// <summary>The same ID as an existing modifier means "use this version instead", in the same place.</summary>
    private void Place(SeasonalPerk perk)
    {
        var list = perk.Type == "common" ? data.Common : data.Personal;
        var index = list.FindIndex(p => p.Id == perk.Id);
        if (index >= 0)
        {
            list[index] = perk;
            return;
        }
        RemoveFromLists(perk.Id.ToString());
        list.Add(perk);
    }

    private void RemoveFromLists(string id)
    {
        data.Common.RemoveAll(p => p.Id.ToString() == id);
        data.Personal.RemoveAll(p => p.Id.ToString() == id);
    }

    private void ReadAchievements(SeasonFile file, string? seasonId)
    {
        foreach (var node in file.Root["achievements"] as JsonArray ?? [])
        {
            var source = node as JsonObject;
            string? problem;
            try { problem = source is null ? "an achievement isn't a { } block" : achievements.Add(source, seasonId); }
            catch (Exception e) { problem = $"the achievement \"{source?["name"] ?? source?["id"]}\" has a mistake in it ({SeasonMistake.Explain(e)})"; }
            if (problem is not null) logger.Warning($"[Seasonal Character] {file.Season}: {problem}, so it was left out");
        }
    }

    private void ReadTasks(SeasonFile file, string? seasonId)
    {
        var switches = file.Modifiers.OfType<JsonObject>().Where(IsTaskSwitch).Select(modifier => ids.IdOf(modifier, file)).ToHashSet();
        foreach (var node in file.Root["tasks"] as JsonArray ?? [])
        {
            try { tasks.Add(node as JsonObject ?? throw new SeasonMistake("it isn't a { } block."), seasonId, switches); }
            catch (Exception e)
            {
                var label = (node as JsonObject)?["name"] ?? (node as JsonObject)?["id"];
                logger.Warning($"[Seasonal Character] {file.Season}: the task \"{label}\" was left out: {SeasonMistake.Explain(e)}");
            }
        }
    }

    private static bool IsTaskSwitch(JsonObject modifier) =>
        (modifier["effects"] as JsonArray ?? []).Any(effect => (effect as JsonObject)?["effectId"]?.ToString() == SeasonTasks.Switch);

    /// <summary>What the game shows about the season.</summary>
    private Season DescribeSeason(SeasonFile file)
    {
        var logo = SeasonText(file, "logo");
        if (logo is not null)
        {
            var url = pictures.Find(logo, null, file.SeasonId);
            logo = url == data.FallbackImage ? null : url;
        }
        var tag = SeasonText(file, "tag") ?? (file.Number is { } number ? $"S{number}" : ShortName(file.Season));
        var isGameLogo = logo is null && file.IsBuiltIn && file.Number == 1;
        return new(file.SeasonId, file.Number, file.Season, tag, isGameLogo, logo, SeasonText(file, "description"));
    }

    private string? SeasonText(SeasonFile file, string key)
    {
        if (file.Root[key] is not { } node) return null;
        if (node is JsonValue value && value.TryGetValue<string>(out var text)) return text;
        logger.Warning($"[Seasonal Character] {file.Season}: the season's \"{key}\" isn't text, so it was left out");
        return null;
    }

    /// <summary>For the cards, which have little room: the first letters of a longer name.</summary>
    private static string ShortName(string name)
    {
        if (name.Length <= 12) return name;
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(4);
        return string.Concat(words.Select(w => Rune.ToUpperInvariant(w.EnumerateRunes().First()).ToString()));
    }
}
