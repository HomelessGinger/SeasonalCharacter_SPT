using System.Globalization;
using EFT;

namespace SeasonalCharacter;

/// <summary>
/// What the mod says on the screen, in the game's language. The code has it in English, and the server half puts the translations
/// among the game's own texts. Whatever has none there stays English.
/// </summary>
internal static class Words
{
    /// <summary>What the server half puts before the English text to make the key.</summary>
    private const string Prefix = "SeasonalCharacter/";

    /// <param name="text">In English, with {0} for the first of the values.</param>
    public static string Say(string text, params object[] values)
    {
        var said = Find(Prefix + text) ?? text;
        return values.Length == 0 ? said : string.Format(CultureInfo.InvariantCulture, said, values);
    }

    /// <summary>One of the game's texts. The game answers with the key if it doesn't have it.</summary>
    public static string? Find(string key)
    {
        var text = LocalizationExtensions.Localized(key, null);
        return string.IsNullOrEmpty(text) || text == key ? null : text;
    }
}
