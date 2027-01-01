using System.Text.Json.Nodes;

namespace SeasonalCharacter.Server;

/// <summary>One file from the seasons folder, with the settings that are for the whole file.</summary>
public sealed class SeasonFile(string name, JsonObject root)
{
    /// <summary>The two lists of modifiers, named like the game's own.</summary>
    public static readonly string[] Types = ["common", "personal"];

    /// <summary>The file's name, with ".json".</summary>
    public string Name => name;
    public JsonObject Root => root;

    /// <summary>What the season or add-on is called.</summary>
    public string Season => root["season"]?.GetValue<string>() ?? Path.GetFileNameWithoutExtension(name);
    public string SeasonId => SeasonChoice.IdOf(Season);

    /// <summary>What it says about the season, if that's text.</summary>
    public string? Description => root["description"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    public string DescriptionKey => $"{SeasonId} description";

    /// <summary>Whether it holds one of the game's own seasons.</summary>
    public bool IsBuiltIn => Flag("builtIn") == true;

    /// <summary>Whether players can choose it as a season. What's in other files is there in every season.</summary>
    public bool IsSeason => Flag("isSeason") ?? IsBuiltIn;

    public int? Number => root["number"]?.GetValue<int>() ?? (IsBuiltIn ? 1 : null);
    public bool IsOn => root["enabled"]?.GetValue<bool>() != false;

    /// <summary>What's in both lists, as it's written. It may not even be a { } block.</summary>
    public IEnumerable<JsonNode?> Modifiers => Types.SelectMany(ModifiersOf);

    /// <summary>Returns null if the file doesn't hold a { } block.</summary>
    public static SeasonFile? Read(string path) =>
        JsonNode.Parse(File.ReadAllText(path), documentOptions: ModFolder.Lenient) is JsonObject root
            ? new(Path.GetFileName(path), root)
            : null;

    public IEnumerable<JsonNode?> ModifiersOf(string type) => root[type] as JsonArray ?? [];

    private bool? Flag(string key) => root[key] is JsonValue value && value.TryGetValue<bool>(out var flag) ? flag : null;
}
