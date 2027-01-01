using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>The names, descriptions and other texts from the season files, and how they get into the game's languages.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonTexts(LocaleTable locales, Market market, Insurance insurance, ModTexts modTexts)
{
    /// <summary>Its texts are the ones for every language that has nothing else.</summary>
    public const string English = "en";

    public static readonly string[] Parts = ["name", "description"];

    private readonly Dictionary<string, string> _texts = [];

    /// <summary>By text key: the key of the game's own text to use for it, which is translated.</summary>
    private readonly Dictionary<string, string> _gameTexts = [];

    /// <summary>By language: what's said differently in it, by text key.</summary>
    private readonly Dictionary<string, Dictionary<string, string>> _translations = [];

    public string? Find(string key) => _texts.GetValueOrDefault(key);

    /// <summary>What a later file says instead goes for every language, until that file brings translations of its own.</summary>
    public void Set(string key, string text)
    {
        if (_texts.GetValueOrDefault(key) != text)
        {
            foreach (var texts in _translations.Values) texts.Remove(key);
        }
        _texts[key] = text;
    }

    public void Set(string key, string language, string text)
    {
        if (language == English)
        {
            Set(key, text);
            return;
        }
        if (!_translations.TryGetValue(language, out var texts)) _translations[language] = texts = [];
        texts[key] = text;
    }

    /// <summary>One text in several languages. English goes first, because it takes the place of the translations before it.</summary>
    public void Set(string key, IEnumerable<KeyValuePair<string, string>> byLanguage)
    {
        foreach (var (language, text) in byLanguage.OrderBy(t => t.Key != English)) Set(key, language, text);
    }

    /// <summary>
    /// Gives a version of a modifier the words of the oldest one where it has none. The game has translations for its own IDs,
    /// which are right for a version that's called the same.
    /// </summary>
    public void ShareWithVersion(string id, string oldestId, IReadOnlyDictionary<string, string> english)
    {
        if (id == oldestId) return;
        foreach (var part in Parts)
        {
            var (key, oldestKey) = ($"{id} {part}", $"{oldestId} {part}");
            if (english.TryGetValue(oldestKey, out var original) && _texts.GetValueOrDefault(oldestKey, original) == original)
            {
                if (_texts.GetValueOrDefault(key, original) == original) UseGameText(key, oldestKey);
            }
            else if (_texts.TryGetValue(oldestKey, out var changed) && _texts.TryAdd(key, changed))
            {
                foreach (var texts in _translations.Values)
                {
                    if (texts.TryGetValue(oldestKey, out var translated)) texts.TryAdd(key, translated);
                }
            }
        }
    }

    /// <summary>A version with the game's own words is translated, also when the older season's version has other words or is hidden.</summary>
    /// <param name="given">The game's ID for the modifier.</param>
    public void UseGameTexts(string id, string given, IReadOnlyDictionary<string, string> english)
    {
        foreach (var part in Parts)
        {
            var (key, gameKey) = ($"{id} {part}", $"{given} {part}");
            if (english.TryGetValue(gameKey, out var original) && _texts.GetValueOrDefault(key) == original) UseGameText(key, gameKey);
        }
    }

    /// <summary>Puts the texts in every language of the game.</summary>
    public void AddToGame(IReadOnlyDictionary<string, string> english)
    {
        // Text that wasn't changed stays the game's own, which is translated.
        foreach (var key in _texts.Keys.Where(k => english.GetValueOrDefault(k) == _texts[k]).ToList()) _texts.Remove(key);

        foreach (var (name, language) in locales.Global)
        {
            language.AddTransformer(words =>
            {
                if (words is null) return words;
                var translations = _translations.GetValueOrDefault(name) ?? [];
                foreach (var (key, gameKey) in _gameTexts)
                {
                    if (translations.TryGetValue(gameKey, out var text) || words.TryGetValue(gameKey, out text)) words[key] = text;
                }
                foreach (var (key, text) in _texts) words[key] = text;
                foreach (var (key, text) in translations) words[key] = text;
                var own = modTexts.In(name);
                foreach (var (key, text) in own.All.Concat(insurance.Texts(own)).Concat(market.Texts(own, words))) words.TryAdd(key, text);
                // The game has no text for the first line of its message about a new achievement, and would show this name.
                if (words.TryGetValue("Achievements/Tab/SeasonalRarity", out var seasonal)) words.TryAdd("AchievementUnlocked", seasonal);
                return words;
            });
        }
    }

    private void UseGameText(string key, string gameKey)
    {
        _texts.Remove(key);
        _gameTexts[key] = gameKey;
    }
}
