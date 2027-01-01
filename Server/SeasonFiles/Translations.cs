using System.Text.Json;
using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>
/// The texts of a season file in other languages: "translations/name of the season file/language.json". English counts for every
/// language that has nothing else, and an empty text counts as missing. The translations that came with the mod don't count for a
/// modifier whose texts the player changed, because they'd say what it was before.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed class Translations(LocaleTable locales, SeasonTexts texts, ModifierIds ids, ISptLogger<SeasonFiles> logger)
{
    /// <summary>The line with the season's own description, which has no ID in its file.</summary>
    private const string SeasonDescription = "season description";

    /// <summary>Comes after the file's own texts, because these go before them.</summary>
    public void Read(SeasonFile file)
    {
        var name = Path.GetFileNameWithoutExtension(file.Name);
        var folder = Path.Combine(ModFolder.Translations, name);
        if (!Directory.Exists(folder)) return;
        var changed = ChangedTexts(file);
        // English goes first, because a new English text takes the place of the translations before it.
        foreach (var path in Directory.GetFiles(folder, "*.json").OrderBy(p => LanguageOf(p) != SeasonTexts.English).ThenBy(LanguageOf))
        {
            var label = $"{ModFolder.TranslationsName}/{name}/{Path.GetFileName(path)}";
            try { ReadLanguage(file, path, label, changed); }
            catch (Exception e) { logger.Error($"[Seasonal Character] seasons/{label} couldn't be read, so it was skipped: {SeasonMistake.Explain(e)}"); }
        }
    }

    private static string LanguageOf(string path) => Path.GetFileNameWithoutExtension(path).ToLowerInvariant();

    /// <param name="changed">The lines where a translation has to be the player's own to count.</param>
    private void ReadLanguage(SeasonFile file, string path, string label, HashSet<string> changed)
    {
        var language = LanguageOf(path);
        if (!locales.Global.ContainsKey(language))
            throw new SeasonMistake($"the game has no language called \"{language}\". It has {string.Join(", ", locales.Global.Keys.Order())}.");
        var lines = Lines(path) ?? throw new SeasonMistake("it should start with { and hold the texts.");
        var originalPath = Path.Combine(ModFolder.Defaults, Path.GetRelativePath(ModFolder.Seasons, path));
        var originals = changed.Count > 0 && File.Exists(originalPath) ? Lines(originalPath) : null;

        foreach (var (line, node) in lines)
        {
            if (node?.GetValueKind() != JsonValueKind.String)
            {
                logger.Warning($"[Seasonal Character] seasons/{label}: \"{line}\" isn't text, so it was left out");
                continue;
            }
            var text = node.GetValue<string>();
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (changed.Contains(line) && originals?[line]?.ToString() == text) continue;
            var key = line == SeasonDescription ? file.DescriptionKey : ids.TextKeyOf(GameTask.TextKeyOf(line), file);
            texts.Set(key, language, text);
        }
    }

    private static JsonObject? Lines(string path) => JsonNode.Parse(File.ReadAllText(path), documentOptions: ModFolder.Lenient) as JsonObject;

    /// <summary>The texts of the season and its modifiers that are different from the ones the file came with.</summary>
    private static HashSet<string> ChangedTexts(SeasonFile file)
    {
        try
        {
            var path = Path.Combine(ModFolder.Defaults, file.Name);
            if (!File.Exists(path) || SeasonFile.Read(path) is not { } original) return [];
            return TextsOf(file).Except(TextsOf(original)).Select(t => t.Line).ToHashSet();
        }
        catch (JsonException) { return []; } // SeasonDefaults has reported it
    }

    private static IEnumerable<(string Line, string Text)> TextsOf(SeasonFile file)
    {
        if (file.Description is { } description) yield return (SeasonDescription, description);
        foreach (var modifier in file.Modifiers.OfType<JsonObject>())
        {
            var id = modifier["id"]?.ToString() ?? "";
            foreach (var part in SeasonTexts.Parts)
            {
                if (modifier[part] is { } text) yield return ($"{id} {part}", text.ToString());
            }
            if ((modifier["mail"] as JsonObject)?["text"] is { } letter) yield return (SeasonMail.TextKeyOf(id), letter.ToString());
        }
    }
}
