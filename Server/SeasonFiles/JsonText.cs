using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SeasonalCharacter.Server;

/// <summary>A value and where it is in the text. The parts of a list have names too, so that they can be told apart.</summary>
internal sealed class JsonPart
{
    public JsonTokenType Kind;
    public int Start, End;

    /// <summary>The value written in one fixed way, so that layout, comments and the order of settings don't matter.</summary>
    public string Value = "";

    /// <summary>What's in it. Start is where the part's name begins, or the part itself in a list.</summary>
    public readonly List<(string Name, int Start, JsonPart Part)> Parts = [];

    public bool HasParts => Kind is JsonTokenType.StartObject or JsonTokenType.StartArray;
    public JsonPart? Find(string name) => Parts.LastOrDefault(p => p.Name == name).Part;
    public bool Same(JsonPart other) => Value == other.Value;
}

/// <summary>A JSON file of which the places of all values are known, so that it can be changed without losing its layout and comments.</summary>
internal sealed class JsonText
{
    /// <summary>The settings that tell the blocks of a list apart. The first group that a block has counts.</summary>
    private static readonly string[][] Identities =
        [["id"], ["name"], ["effectId", "traderId", "bot"], ["field", "value"], ["item", "preset", "pay", "slot"]];

    /// <summary>One character for each byte, so that places in it are the ones the reader gives.</summary>
    public readonly string Raw;
    public readonly JsonPart Root;

    public JsonText(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        Raw = Encoding.Latin1.GetString(bytes);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        reader.Read();
        Root = Read(ref reader);
        while (reader.Read()) { } // finds mistakes after the end
    }

    private static JsonPart Read(ref Utf8JsonReader reader)
    {
        var part = new JsonPart { Kind = reader.TokenType, Start = (int)reader.TokenStartIndex };
        switch (part.Kind)
        {
            case JsonTokenType.StartObject:
                ReadObject(ref reader, part);
                break;
            case JsonTokenType.StartArray:
                ReadList(ref reader, part);
                break;
            case JsonTokenType.String:
                part.Value = Quote(reader.GetString()!);
                break;
            case JsonTokenType.Number:
                part.Value = reader.GetDouble().ToString("R", CultureInfo.InvariantCulture);
                break;
            default:
                part.Value = part.Kind.ToString();
                break;
        }
        part.End = (int)reader.BytesConsumed;
        return part;
    }

    private static void ReadObject(ref Utf8JsonReader reader, JsonPart block)
    {
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            var name = reader.GetString()!;
            var start = (int)reader.TokenStartIndex;
            reader.Read();
            block.Parts.Add((name, start, Read(ref reader)));
        }
        var settings = block.Parts.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => $"{Quote(p.Name)}:{p.Part.Value}");
        block.Value = $"{{{string.Join(',', settings)}}}";
    }

    private static void ReadList(ref Utf8JsonReader reader, JsonPart list)
    {
        var seen = new Dictionary<string, int>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            var part = Read(ref reader);
            var identity = IdentityOf(part);
            seen[identity] = seen.GetValueOrDefault(identity) + 1;
            list.Parts.Add(($"{identity}#{seen[identity]}", part.Start, part));
        }
        list.Value = $"[{string.Join(',', list.Parts.Select(p => p.Part.Value))}]";
    }

    private static string Quote(string text) => $"\"{JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(text)}\"";

    /// <summary>What stays the same when somebody changes a value in it.</summary>
    private static string IdentityOf(JsonPart part)
    {
        if (part.Kind != JsonTokenType.StartObject) return part.Value;
        foreach (var settings in Identities)
        {
            // An offer has an item or a preset.
            var applies = part.Find(settings[0]) is not null || settings[0] == "item" && part.Find("preset") is not null;
            if (applies) return string.Join('|', settings.Select(s => part.Find(s)?.Value));
        }
        return part.Value;
    }
}
