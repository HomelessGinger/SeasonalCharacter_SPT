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
    /// <summary>
    /// The versions of the mod before this one, newest first. Their season files are built into this DLL as "released/version/name".
    /// Before 1.3.0 they came straight into "seasons", so nothing says which one a player's file was made from. Since then these are
    /// for older files that somebody puts back. Each file names its version at the top, so one that a player changed is never the
    /// same as one of these.
    /// </summary>
    private static readonly string[] ReleasedVersions =
    [
        .. Assembly.GetExecutingAssembly().GetManifestResourceNames()
            .Where(resource => resource.StartsWith("released/"))
            .Select(resource => resource.Split('/')[1])
            .Distinct()
            .OrderByDescending(Version.Parse),
    ];

    /// <summary>Brings every file in "seasons" that has an original in "defaults" up to date.</summary>
    public static void Apply(ISptLogger<SeasonFiles> logger)
    {
        if (!Directory.Exists(ModFolder.Defaults)) return;
        Directory.CreateDirectory(ModFolder.Seasons);
        foreach (var name in FileNames())
        {
            try
            {
                BringUpToDate(name, logger);
            }
            catch (JsonException e)
            {
                logger.Error($"[Seasonal Character] seasons/{name} has a mistake in it, so it couldn't be brought up to date. Fix it, or delete it to get the original: {e.Message}");
            }
            catch (Exception e)
            {
                logger.Error($"[Seasonal Character] seasons/{name} couldn't be brought up to date, so it stays as it is: {e.Message}");
            }
        }
    }

    /// <summary>The season files, and the texts that belong to them, like "translations/Kord Breach/en.json".</summary>
    private static IEnumerable<string> FileNames()
    {
        var texts = Path.Combine(ModFolder.Defaults, ModFolder.TranslationsName);
        return Directory.GetFiles(ModFolder.Defaults, "*.json")
            .Concat(Directory.Exists(texts) ? Directory.GetFiles(texts, "*.json", SearchOption.AllDirectories) : [])
            .Select(path => Path.GetRelativePath(ModFolder.Defaults, path).Replace('\\', '/'));
    }

    private static void BringUpToDate(string name, ISptLogger<SeasonFiles> logger)
    {
        var playersPath = Path.Combine(ModFolder.Seasons, name);
        // A copy of the version the player's file was last brought up to date with.
        var usedPath = Path.Combine(ModFolder.Defaults, "used", name);
        var current = Read(Path.Combine(ModFolder.Defaults, name));
        var used = File.Exists(usedPath) ? Read(usedPath) : null;

        if (File.Exists(playersPath))
        {
            var players = Read(playersPath);
            if (players != current) Update(name, playersPath, players, used, current, logger);
        }
        else
        {
            // Examples can be deleted. A season comes back in its original state.
            if (used is not null && IsOff(current)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(playersPath)!);
            Write(playersPath, current);
        }

        if (used == current) return;
        Directory.CreateDirectory(Path.GetDirectoryName(usedPath)!);
        Write(usedPath, current);
    }

    /// <summary>Replaces the player's file if they never changed it. Otherwise it gets what's new since the version it was made from.</summary>
    private static void Update(string name, string path, string players, string? used, string current, ISptLogger<SeasonFiles> logger)
    {
        if (players == used)
        {
            Write(path, current);
            return;
        }

        var released = ReleasedVersions.Select(version => ReadReleased(version, name)).OfType<string>().ToList();
        if (released.Contains(players))
        {
            if (used is not null) KeepOlderRelease(name, path, players, logger);
            Write(path, current);
        }
        else if (used != current)
        {
            Merge(name, path, players, used is not null ? [used] : released, current, logger);
        }
    }

    private static void KeepOlderRelease(string name, string path, string players, ISptLogger<SeasonFiles> logger)
    {
        // Never over one that's there: that may be the player's own work, and this file is in every older download.
        var keep = !File.Exists(path + ".old");
        if (keep) Write(path + ".old", players);
        var hint = keep ? $" The older one is \"{name}.old\"." : "";
        logger.Warning($"[Seasonal Character] seasons/{name} was the unchanged file of an older version of the mod, so it was replaced with the current one.{hint}");
    }

    /// <param name="bases">Versions the player's file could be made from.</param>
    private static void Merge(string name, string path, string players, List<string> bases, string current, ISptLogger<SeasonFiles> logger)
    {
        var result = SeasonUpdate.Merge(players, bases, current);
        var hint = "";
        if (result.Text != players)
        {
            var backup = UnusedBackupPath(path);
            Write(backup, players);
            Write(path, result.Text);
            hint = $" The file from before is \"{Path.GetFileName(backup)}\".";
        }

        var kept = result.Kept.Count > 0 ? $" and keeps your changes: {string.Join(", ", result.Kept)}" : "";
        logger.Success($"[Seasonal Character] seasons/{name} is up to date{kept}. The order and the comments are the new version's.{hint}");
        if (result.Both.Count > 0)
            logger.Warning($"[Seasonal Character] the update changed these too, and yours count: {string.Join(", ", result.Both)}. The new ones are in defaults/{name}.");
    }

    /// <summary>The first one is "name.old", then "name.old2" and so on. Every backup is the player's own work, so all are kept.</summary>
    private static string UnusedBackupPath(string path)
    {
        var backup = path + ".old";
        for (var number = 2; File.Exists(backup); number++) backup = $"{path}.old{number}";
        return backup;
    }

    private static bool IsOff(string text)
    {
        using var file = JsonDocument.Parse(text, new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return file.RootElement.TryGetProperty("enabled", out var enabled) && enabled.ValueKind == JsonValueKind.False;
    }

    private static string Read(string path) => File.ReadAllText(path).ReplaceLineEndings("\n");

    /// <summary>In one go, so that a crash can't leave half a file.</summary>
    private static void Write(string path, string text)
    {
        File.WriteAllText(path + ".new", text, new UTF8Encoding(false));
        File.Move(path + ".new", path, true);
    }

    /// <summary>Returns null if that version didn't have the file.</summary>
    private static string? ReadReleased(string version, string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"released/{version}/{name}");
        if (stream is null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
