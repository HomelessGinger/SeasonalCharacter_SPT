using System.Reflection;
using System.Text;
using System.Text.Json;
using SPTarkov.Common.Models.Logging;

namespace SeasonalCharacter.Server;

/// <summary>
/// The season files come in "defaults", which an update replaces, and players change their own copy in "seasons". After an
/// update, their copy gets what's new and keeps what they changed. Add-ons can put their file in "defaults" for the same.
/// </summary>
internal static class SeasonDefaults
{
    /// <summary>Before 1.3.0 the files came straight into "seasons". These are the ones players can have from then, newest first.</summary>
    private static readonly string[] Released = ["1.2.0", "1.1.0", "1.0.0"];

    public static void Apply(string seasons, ISptLogger<SeasonFiles> logger)
    {
        var defaults = Path.Combine(Path.GetDirectoryName(seasons)!, "defaults");
        if (!Directory.Exists(defaults)) return;
        Directory.CreateDirectory(seasons);
        foreach (var file in Directory.GetFiles(defaults, "*.json"))
        {
            var name = Path.GetFileName(file);
            try { Apply(name, file, Path.Combine(seasons, name), Path.Combine(defaults, "used", name), logger); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { logger.Error($"[Seasonal Character] seasons/{name} couldn't be brought up to date, so it stays as it is: {e.Message}"); }
            catch (JsonException e) { logger.Error($"[Seasonal Character] seasons/{name} has a mistake in it, so it couldn't be brought up to date. Fix it, or delete it to get the original: {e.Message}"); }
        }
    }

    /// <param name="used">A copy of the version the player's file was last brought up to date with.</param>
    private static void Apply(string name, string file, string own, string used, ISptLogger<SeasonFiles> logger)
    {
        var fresh = Read(file);
        var before = File.Exists(used) ? Read(used) : null;
        if (!File.Exists(own))
        {
            // Examples can be deleted. A season comes back in its original state.
            if (before is not null && IsOff(fresh)) return;
            Write(own, fresh);
        }
        else if (before == fresh) return;
        else if (Read(own) is var mine && mine != fresh)
        {
            var bases = before is not null ? [before] : Released.Select(v => Resource($"{v}/{name}")).OfType<string>().ToList();
            if (bases.Contains(mine)) Write(own, fresh);
            else
            {
                var result = SeasonUpdate.Merge(mine, bases, fresh);
                Write(own + ".old", mine);
                Write(own, result.Text);
                if (result.Kept.Count > 0) logger.Success($"[Seasonal Character] seasons/{name} is up to date and keeps your changes: {string.Join(", ", result.Kept)}. The file from before is \"{name}.old\".");
                if (result.Both.Count > 0) logger.Warning($"[Seasonal Character] the update changed these too, and yours count: {string.Join(", ", result.Both)}. The new ones are in defaults/{name}.");
            }
        }
        Directory.CreateDirectory(Path.GetDirectoryName(used)!);
        Write(used, fresh);
    }

    private static bool IsOff(string text)
    {
        using var root = JsonDocument.Parse(text, new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return root.RootElement.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False;
    }

    private static string Read(string path) => File.ReadAllText(path).ReplaceLineEndings("\n");

    /// <summary>In one go, so that a crash can't leave half a file.</summary>
    private static void Write(string path, string text)
    {
        File.WriteAllText(path + ".new", text, new UTF8Encoding(false));
        File.Move(path + ".new", path, true);
    }

    private static string? Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"released/{name}");
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
