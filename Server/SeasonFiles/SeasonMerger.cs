using System.Text;
using System.Text.RegularExpressions;

namespace SeasonalCharacter.Server;

/// <summary>Collects what a player changed in a season file, and makes the same changes in the text of the new version.</summary>
internal sealed partial class SeasonMerger
{
    private readonly JsonText _players, _current;

    /// <summary>What to replace in the new version's text.</summary>
    private readonly List<(int Start, int End, string Text)> _edits = [];

    /// <summary>Where a comma was added already.</summary>
    private readonly HashSet<int> _commas = [];

    public readonly List<string> Kept = [], Both = [];
    public int Changes { get; private set; }

    /// <param name="origin">The version the player's file was made from.</param>
    public SeasonMerger(JsonText players, JsonText? origin, JsonText current)
    {
        _players = players;
        _current = current;
        Compare(players.Root, origin?.Root, current.Root, []);
    }

    [GeneratedRegex(@"\G[ \t]*(//[^\n]*)?(\n|\z)")] private static partial Regex RestOfLine();

    /// <summary>Texts and comments are matched first, so that a comma in one of them is left alone.</summary>
    [GeneratedRegex(@"(""(?:\\.|[^""\\])*""|//[^\n]*)|,(?=(?>(?:\s|//[^\n]*)*)[\]}])")] private static partial Regex LastCommas();

    /// <summary>The new version with the player's changes.</summary>
    public string Text()
    {
        var merged = new StringBuilder();
        var at = 0;
        // Where something's added right before a part that goes, that comes first. OrderBy keeps the rest in order.
        foreach (var (start, end, text) in _edits.OrderBy(e => e.Start).ThenBy(e => e.End))
        {
            merged.Append(_current.Raw, at, start - at).Append(text);
            at = end;
        }
        merged.Append(_current.Raw, at, _current.Raw.Length - at);
        var withoutLastCommas = LastCommas().Replace(merged.ToString(), m => m.Groups[1].Value);
        return Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(withoutLastCommas));
    }

    private void Compare(JsonPart players, JsonPart? origin, JsonPart current, string[] path)
    {
        if (players.Same(current)) return;
        if (origin is not null && players.Same(origin)) return;
        if (!players.HasParts || players.Kind != current.Kind)
        {
            if (origin is not null && !origin.Same(current)) Both.Add(Describe(path));
            NoteChange(path);
            _edits.Add((current.Start, current.End, _players.Raw[players.Start..players.End]));
            return;
        }
        if (origin?.Kind != players.Kind) origin = null;
        CompareParts(players, origin, current, path);
        AddPlayersParts(players, origin, current, path);
    }

    /// <summary>Goes through what the new version has: the player may have changed or deleted it.</summary>
    private void CompareParts(JsonPart players, JsonPart? origin, JsonPart current, string[] path)
    {
        foreach (var (name, start, part) in current.Parts)
        {
            string[] partPath = [.. path, Label(name, part)];
            var before = origin?.Find(name);
            if (players.Find(name) is { } kept)
            {
                Compare(kept, before, part, partPath);
            }
            else if (before is not null)
            {
                NoteChange(partPath);
                Remove(start, part.End);
            }
        }
    }

    /// <summary>Adds what only the player's file has.</summary>
    private void AddPlayersParts(JsonPart players, JsonPart? origin, JsonPart current, string[] path)
    {
        int? previous = null; // the part of the new version that what's added comes after
        foreach (var (name, start, part) in players.Parts)
        {
            var index = current.Parts.FindLastIndex(p => p.Name == name);
            if (index >= 0)
            {
                previous = index;
                continue;
            }
            string[] partPath = [.. path, Label(name, part)];
            if (origin?.Find(name) is { } before)
            {
                if (part.Same(before)) continue; // the new version doesn't have it any more
                Both.Add(Describe(partPath));
            }
            NoteChange(partPath);
            Insert(current, previous, _players.Raw[start..part.End], CommentBehind(_players.Raw, part.End));
        }
    }

    private void NoteChange(string[] path)
    {
        Changes++;
        Kept.Add(Describe(path));
    }

    private static string Label(string name, JsonPart part) => (part.Find("name") ?? part.Find("id"))?.Value.Trim('"') ?? name;

    /// <summary>For the server window: the modifier and the setting, or only the setting if it's for the whole file.</summary>
    private static string Describe(string[] path)
    {
        if (path.Length == 0) return "everything";
        if (path.Length == 1 || path[0] is not ("common" or "personal" or "achievements" or "tasks")) return path[0];
        return path.Length > 2 ? $"{path[1]} ({path[2]})" : path[1];
    }

    /// <summary>The comment behind a value on the same line. The text is in bytes here, and some that end a letter would count as a space.</summary>
    private static string CommentBehind(string raw, int end)
    {
        while (end < raw.Length && raw[end] is ' ' or '\t' or ',') end++;
        var comment = RestOfLine().Match(raw, end).Groups[1].Value;
        return comment.Length > 0 ? $" {comment.TrimEnd(' ', '\t')}" : "";
    }

    private int LineStart(int at) => at == 0 ? 0 : _current.Raw.LastIndexOf('\n', at - 1) + 1;
    private bool IsFirstOnLine(int at) => _current.Raw[LineStart(at)..at].All(c => c is ' ' or '\t');
    private string Indent(int at) => new([.. _current.Raw[LineStart(at)..].TakeWhile(c => c is ' ' or '\t')]);

    /// <summary>The place behind the comma that follows, or the same place if there's none.</summary>
    private (int At, bool HasComma) BehindComma(int end)
    {
        var at = end;
        while (at < _current.Raw.Length && char.IsWhiteSpace(_current.Raw[at])) at++;
        return at < _current.Raw.Length && _current.Raw[at] == ',' ? (at + 1, true) : (end, false);
    }

    /// <summary>Takes out a part with its comma, and the whole line if nothing else is on it.</summary>
    private void Remove(int start, int end)
    {
        (end, _) = BehindComma(end);
        var rest = RestOfLine().Match(_current.Raw, end);
        if (rest.Success && IsFirstOnLine(start))
        {
            start = LineStart(start);
            end += rest.Length;
        }
        else
        {
            while (end < _current.Raw.Length && _current.Raw[end] == ' ') end++;
        }
        _edits.Add((start, end, ""));
    }

    /// <param name="previous">The part it comes after. Without one, it comes first.</param>
    private void Insert(JsonPart into, int? previous, string text, string comment)
    {
        var at = into.Start + 1;
        if (previous is { } index)
        {
            (at, var hasComma) = BehindComma(into.Parts[index].Part.End);
            if (!hasComma && _commas.Add(at)) _edits.Add((at, at, ","));
        }

        var rest = RestOfLine().Match(_current.Raw, at);
        if (rest.Success)
        {
            var hasPartsOnLines = into.Parts.Count > 0 && IsFirstOnLine(into.Parts[0].Start);
            var indent = hasPartsOnLines ? Indent(into.Parts[0].Start) : Indent(into.Start) + "  ";
            _edits.Add((at + rest.Length, at + rest.Length, $"{indent}{text},{comment}\n"));
        }
        else
        {
            _edits.Add((at, at, $" {text},"));
        }
    }
}
