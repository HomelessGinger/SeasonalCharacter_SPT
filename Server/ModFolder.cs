using System.Text.Json;

namespace SeasonalCharacter.Server;

/// <summary>Where the mod keeps its files, and how the season files are read.</summary>
internal static class ModFolder
{
    private static readonly string Root = Path.GetDirectoryName(typeof(ModFolder).Assembly.Location)!;

    /// <summary>The player's own season files.</summary>
    public static readonly string Seasons = Path.Combine(Root, "seasons");

    /// <summary>The season files as they came with the mod or an add-on. An update replaces them.</summary>
    public static readonly string Defaults = Path.Combine(Root, "defaults");

    public const string TranslationsName = "translations";
    public static readonly string Translations = Path.Combine(Seasons, TranslationsName);

    public static readonly string Images = Path.Combine(Seasons, "images");

    /// <summary>Season files are written by hand, so comments and trailing commas are fine.</summary>
    public static readonly JsonDocumentOptions Lenient = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        AllowDuplicateProperties = false,
    };
}
