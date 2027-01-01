using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Callbacks;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.Locales;

namespace SeasonalCharacter.Server;

/// <summary>
/// What the mod itself says, in the player's language. The code has it in English, and "translations/Seasonal Character/language.json"
/// has the other languages by the English text. The client half finds the same texts among the game's own, with Prefix before them.
/// </summary>
[Injectable(InjectionType.Singleton)]
public sealed partial class ModTexts(SeasonData data, LocaleService locale, SaveServer saves, ISptLogger<SeasonFiles> logger)
{
    public const string Prefix = "SeasonalCharacter/";
    private const string Folder = "Seasonal Character";

    /// <summary>On the account: the language its game was last started in.</summary>
    private const string LanguageKey = "seasonalCharacterLanguage";

    private readonly Dictionary<string, Dictionary<string, string>> _translations = [];

    public Words English => In(SeasonTexts.English);

    [GeneratedRegex(@"\{[^{}]*\}")] private static partial Regex Placeholder();

    public void Load()
    {
        var folder = Path.Combine(ModFolder.Translations, Folder);
        if (!Directory.Exists(folder)) return;
        foreach (var path in Directory.GetFiles(folder, "*.json"))
        {
            var label = $"seasons/{ModFolder.TranslationsName}/{Folder}/{Path.GetFileName(path)}";
            try { _translations[Path.GetFileNameWithoutExtension(path).ToLowerInvariant()] = Read(path, label); }
            catch (Exception e) { logger.Error($"[Seasonal Character] {label} couldn't be read, so it was skipped: {SeasonMistake.Explain(e)}"); }
        }
    }

    private Dictionary<string, string> Read(string path, string label)
    {
        if (JsonNode.Parse(File.ReadAllText(path), documentOptions: ModFolder.Lenient) is not JsonObject lines)
            throw new SeasonMistake("it should start with { and hold the texts.");
        var texts = new Dictionary<string, string>();
        foreach (var (english, node) in lines)
        {
            var text = node?.GetValueKind() == JsonValueKind.String ? node.GetValue<string>() : null;
            if (string.IsNullOrWhiteSpace(text)) continue;
            if (PlaceholdersOf(text).SetEquals(PlaceholdersOf(english))) texts[english] = text;
            else logger.Warning($"[Seasonal Character] {label}: \"{english}\" and its translation don't have the same {{ }} in them, so it stays English");
        }
        return texts;
    }

    private static HashSet<string> PlaceholdersOf(string text) => [.. Placeholder().Matches(text).Select(m => m.Value)];

    public Words In(string language) => new(
        _translations.GetValueOrDefault(language) ?? [],
        _translations.GetValueOrDefault(SeasonTexts.English) ?? [],
        key => locale.GetLocaleDb(language).GetValueOrDefault(key),
        data);

    /// <summary>In the language the player last started the game in.</summary>
    public Words For(MongoId sessionId)
    {
        var account = saves.ProfileExists(sessionId) ? saves.GetProfile(sessionId).ProfileInfo : null;
        return In(account?.ExtensionData?.TryGetValue(LanguageKey, out var language) == true ? $"{language}" : SeasonTexts.English);
    }

    public void NoteLanguage(MongoId sessionId, string language)
    {
        if (!saves.ProfileExists(sessionId) || saves.GetProfile(sessionId).ProfileInfo is not { } account) return;
        account.ExtensionData ??= [];
        account.ExtensionData[LanguageKey] = language;
    }
}

/// <summary>The mod's texts in one language.</summary>
/// <param name="game">Finds one of the game's own texts in that language.</param>
public sealed class Words(Dictionary<string, string> translations, Dictionary<string, string> english, Func<string, string?> game, SeasonData data)
{
    /// <param name="text">In English, with {0} for the first of the values.</param>
    public string Say(string text, params object[] values)
    {
        var said = translations.GetValueOrDefault(text) ?? english.GetValueOrDefault(text) ?? text;
        return values.Length == 0 ? said : string.Format(CultureInfo.InvariantCulture, said, values);
    }

    /// <summary>For the locale, where the client half looks them up.</summary>
    public IEnumerable<KeyValuePair<string, string>> All =>
        english.Keys.Union(translations.Keys).Select(text => KeyValuePair.Create(ModTexts.Prefix + text, Say(text)));

    /// <summary>One of the game's texts, or one that a season file put there.</summary>
    public string? Find(string key) => game(key);

    public string NameOf(SeasonalPerk modifier) => Find($"{modifier.Id} name") ?? data.NameOf(modifier);
}

/// <summary>The game asks for its texts at every start, and when the player picks another language.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class LanguagePatch : AbstractPatch
{
    private static ModTexts _texts = null!;
    public LanguagePatch(ModTexts texts) => _texts = texts;

    protected override MethodBase GetTargetMethod() => typeof(DataCallbacks).GetMethod(nameof(DataCallbacks.GetLocalesGlobal))!;

    [PatchPrefix]
    public static void Prefix(string url, MongoId sessionID) => _texts.NoteLanguage(sessionID, url.Split('/')[^1].ToLowerInvariant());
}
