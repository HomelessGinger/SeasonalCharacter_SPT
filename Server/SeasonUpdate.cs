using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SeasonalCharacter.Server;

/// <summary>
/// Brings a season file up to date and keeps what the player changed in it. It compares three versions: the player's, the one
/// theirs was made from, and the new one. What the player changed, added or deleted stays that way, and the rest comes from the
/// new version, with its comments.
/// </summary>
public static partial class SeasonUpdate
{
    /// <param name="Kept">What the player changed.</param>
    /// <param name="Both">What the player and the new version both changed. The player's counts.</param>
    public sealed record Result(string Text, List<string> Kept, List<string> Both);

    /// <param name="bases">Versions the player's file could be made from, newest first. The closest one counts. With none, everything in it counts as the player's.</param>
    public static Result Merge(string mine, IReadOnlyCollection<string> bases, string fresh)
    {
        var (have, now) = (new Document(mine), new Document(fresh));
        var from = bases.Select(b => new Document(b)).MinBy(b => new Merger(have, b, b).Changes);
        var merger = new Merger(have, from, now);
        var text = merger.Text();
        _ = new Document(text); // throws if it can't be read any more
        return new(text, [.. merger.Kept.Distinct()], [.. merger.Both.Distinct()]);
    }

    /// <summary>A value and where it is in the text. The parts of a list have names too, so that they can be told apart.</summary>
    private sealed class Node
    {
        public JsonTokenType Kind;
        public int Start, End;
        public string Value = "";
        public readonly List<(string Name, int Start, Node Node)> Parts = [];
        public bool Holds => Kind is JsonTokenType.StartObject or JsonTokenType.StartArray;
        public Node? Part(string name) => Parts.LastOrDefault(p => p.Name == name).Node;
        public bool Same(Node other) => Value == other.Value;
    }

    private sealed class Document
    {
        /// <summary>One character for each byte, so that places in it are the ones the reader gives.</summary>
        public readonly string Raw;
        public readonly Node Root;

        public Document(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            Raw = Encoding.Latin1.GetString(bytes);
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            reader.Read();
            Root = Read(ref reader);
            while (reader.Read()) { } // finds mistakes after the end
        }

        private static Node Read(ref Utf8JsonReader reader)
        {
            var node = new Node { Kind = reader.TokenType, Start = (int)reader.TokenStartIndex };
            if (node.Kind == JsonTokenType.StartObject)
            {
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    var (name, start) = (reader.GetString()!, (int)reader.TokenStartIndex);
                    reader.Read();
                    node.Parts.Add((name, start, Read(ref reader)));
                }
                node.Value = $"{{{string.Join(',', node.Parts.OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => $"{Quote(p.Name)}:{p.Node.Value}"))}}}";
            }
            else if (node.Kind == JsonTokenType.StartArray)
            {
                var seen = new Dictionary<string, int>();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    var part = Read(ref reader);
                    var name = NameOf(part);
                    seen[name] = seen.GetValueOrDefault(name) + 1;
                    node.Parts.Add(($"{name}#{seen[name]}", part.Start, part));
                }
                node.Value = $"[{string.Join(',', node.Parts.Select(p => p.Node.Value))}]";
            }
            else node.Value = node.Kind switch
            {
                JsonTokenType.String => Quote(reader.GetString()!),
                JsonTokenType.Number => reader.GetDouble().ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                _ => node.Kind.ToString(),
            };
            node.End = (int)reader.BytesConsumed;
            return node;
        }

        private static string Quote(string text) => $"\"{JavaScriptEncoder.UnsafeRelaxedJsonEscaping.Encode(text)}\"";

        /// <summary>What stays the same when somebody changes a value in it.</summary>
        private static string NameOf(Node part)
        {
            if (part.Kind != JsonTokenType.StartObject) return part.Value;
            foreach (var names in new[] { new[] { "id" }, ["name"], ["effectId", "traderId", "bot"], ["field", "value"], ["item", "preset", "pay", "slot"] })
                if (part.Part(names[0]) is not null || names[0] == "item" && part.Part("preset") is not null) return string.Join('|', names.Select(n => part.Part(n)?.Value));
            return part.Value;
        }
    }

    [GeneratedRegex(@"\G[ \t]*(//[^\n]*)?(\n|\z)")] private static partial Regex RestOfLine();

    private sealed class Merger
    {
        private readonly Document _mine, _new;
        private readonly List<(int Start, int End, string Text)> _edits = [];
        private readonly HashSet<int> _commas = [];
        public readonly List<string> Kept = [], Both = [];
        public int Changes { get; private set; }

        public Merger(Document mine, Document? from, Document fresh)
        {
            (_mine, _new) = (mine, fresh);
            Compare(mine.Root, from?.Root, fresh.Root, []);
        }

        private void Compare(Node mine, Node? from, Node fresh, string[] path)
        {
            if (mine.Same(fresh) || from is not null && mine.Same(from)) return;
            if (!mine.Holds || mine.Kind != fresh.Kind)
            {
                if (from is not null && !from.Same(fresh)) Both.Add(Name(path));
                Note(path);
                _edits.Add((fresh.Start, fresh.End, _mine.Raw[mine.Start..mine.End]));
                return;
            }
            if (from?.Kind != mine.Kind) from = null;
            foreach (var (name, start, node) in fresh.Parts)
            {
                var before = from?.Part(name);
                if (mine.Part(name) is { } kept) Compare(kept, before, node, [.. path, Label(name, node)]);
                else if (before is not null) { Note([.. path, Label(name, node)]); Remove(start, node.End); }
            }
            int? after = null; // the part of the new version that what's added comes after
            foreach (var (name, start, node) in mine.Parts)
            {
                var at = fresh.Parts.FindLastIndex(p => p.Name == name);
                if (at >= 0) { after = at; continue; }
                if (from?.Part(name) is { } before)
                {
                    if (node.Same(before)) continue; // the new version doesn't have it any more
                    Both.Add(Name([.. path, Label(name, node)]));
                }
                Note([.. path, Label(name, node)]);
                Insert(fresh, after, _mine.Raw[start..node.End], Comment(_mine.Raw, node.End));
            }
        }

        private void Note(string[] path) { Changes++; Kept.Add(Name(path)); }

        private static string Label(string name, Node node) => (node.Part("name") ?? node.Part("id"))?.Value.Trim('"') ?? name;

        /// <summary>For the server window: the modifier and the setting, or only the setting if it's for the whole file.</summary>
        private static string Name(string[] path) => path.Length > 1 && path[0] is "common" or "personal" or "achievements" ? $"{path[1]}{(path.Length > 2 ? $" ({path[2]})" : "")}" : path.FirstOrDefault() ?? "everything";

        /// <summary>The comment behind a value on the same line.</summary>
        private static string Comment(string raw, int end)
        {
            while (end < raw.Length && raw[end] is ' ' or '\t' or ',') end++;
            var rest = RestOfLine().Match(raw, end);
            return rest is { Success: true, Groups: [_, { Length: > 0 } comment, ..] } ? $" {comment.Value.TrimEnd()}" : "";
        }

        private int LineStart(int at) => at == 0 ? 0 : _new.Raw.LastIndexOf('\n', at - 1) + 1;
        private bool FirstOnLine(int at) => _new.Raw[LineStart(at)..at].All(c => c is ' ' or '\t');
        private string Indent(int at) => new([.. _new.Raw[LineStart(at)..].TakeWhile(c => c is ' ' or '\t')]);

        /// <summary>Behind the comma that follows, if there is one.</summary>
        private (int At, bool Comma) Behind(int end)
        {
            var at = end;
            while (at < _new.Raw.Length && char.IsWhiteSpace(_new.Raw[at])) at++;
            return at < _new.Raw.Length && _new.Raw[at] == ',' ? (at + 1, true) : (end, false);
        }

        private void Remove(int start, int end)
        {
            (end, _) = Behind(end);
            var rest = RestOfLine().Match(_new.Raw, end);
            if (rest.Success && FirstOnLine(start)) (start, end) = (LineStart(start), end + rest.Length);
            else while (end < _new.Raw.Length && _new.Raw[end] == ' ') end++;
            _edits.Add((start, end, ""));
        }

        private void Insert(Node into, int? after, string text, string comment)
        {
            var (at, indent) = (into.Start + 1, into.Parts.Count > 0 && FirstOnLine(into.Parts[0].Start) ? Indent(into.Parts[0].Start) : Indent(into.Start) + "  ");
            if (after is { } index)
            {
                (at, var comma) = Behind(into.Parts[index].Node.End);
                if (!comma && _commas.Add(at)) _edits.Add((at, at, ","));
            }
            var rest = RestOfLine().Match(_new.Raw, at);
            if (rest.Success) _edits.Add((at + rest.Length, at + rest.Length, $"{indent}{text},{comment}\n"));
            else _edits.Add((at, at, $" {text},"));
        }

        public string Text()
        {
            var (made, at) = (new StringBuilder(), 0);
            // Where something's added right before a part that goes, that comes first. OrderBy keeps the rest in order.
            foreach (var (start, end, text) in _edits.OrderBy(e => e.Start).ThenBy(e => e.End))
            {
                made.Append(_new.Raw, at, start - at).Append(text);
                at = end;
            }
            made.Append(_new.Raw, at, _new.Raw.Length - at);
            return Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(WithoutLastCommas(made.ToString())));
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "SYSLIB1045", Justification = "Private to a nested class, and only runs after an update.")]
        private static string WithoutLastCommas(string text) =>
            Regex.Replace(text, @"(""(?:\\.|[^""\\])*""|//[^\n]*)|,(?=(?>(?:\s|//[^\n]*)*)[\]}])", m => m.Groups[1].Value);
    }
}
