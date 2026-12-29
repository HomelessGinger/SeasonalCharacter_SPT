using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;

namespace SeasonalCharacter.Server;

/// <summary>Finds the season files and decides which of them count.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonFolder(ISptLogger<SeasonFiles> logger)
{
    private List<SeasonFile>? _files;
    private string? _firstSeason;

    /// <summary>The files in the order they count. The game's own season goes first, so the player's files can replace parts of it.</summary>
    public IReadOnlyList<SeasonFile> Files => _files ??= FindFiles();

    /// <summary>The ID of the season SPT's own data belongs to.</summary>
    public string FirstSeason =>
        _firstSeason ??= Files.FirstOrDefault(f => f.IsBuiltIn && f.Number == 1)?.SeasonId ?? SeasonChoice.IdOf("Kord Breach");

    public void ReportSkipped(string fileName, Exception e) =>
        logger.Error($"[Seasonal Character] seasons/{fileName} couldn't be read, so it was skipped: {SeasonMistake.Explain(e)}");

    private List<SeasonFile> FindFiles()
    {
        SeasonDefaults.Apply(logger);
        if (!Directory.Exists(ModFolder.Seasons)) return [];

        var names = Directory.GetFiles(ModFolder.Seasons, "*.json")
            .Select(path => Path.GetFileName(path))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var files = new List<SeasonFile>();
        foreach (var name in names)
        {
            try { files.Add(Read(name)); }
            catch (Exception e) { ReportSkipped(name, e); }
        }

        LeaveOutCopies(files);
        ReportStandIns(files, names);
        return files.OrderBy(f => IsOriginal(f) ? 0 : f.IsBuiltIn ? 1 : 2).ToList();
    }

    private static SeasonFile Read(string name)
    {
        var file = SeasonFile.Read(Path.Combine(ModFolder.Seasons, name))
            ?? throw new SeasonMistake("it should start with { and hold \"common\" and \"personal\" lists.");
        // Everything else needs these, so a mistake in them has to leave out the file before any of it is used.
        _ = (file.Season, file.Number, file.IsOn);
        return file;
    }

    private static bool IsOriginal(SeasonFile file) => file.IsBuiltIn && HasDefault(file.Name);
    private static bool IsCopy(SeasonFile file) => file.IsBuiltIn && !HasDefault(file.Name);
    private static bool HasDefault(string name) => File.Exists(Path.Combine(ModFolder.Defaults, name));

    /// <summary>A player's backup is just as built-in as the file it's a copy of, and which of the two counts shouldn't depend on their names.</summary>
    private void LeaveOutCopies(List<SeasonFile> files)
    {
        foreach (var original in files.Where(IsOriginal).ToList())
        {
            foreach (var copy in files.Where(f => IsCopy(f) && f.SeasonId == original.SeasonId).ToList())
            {
                logger.Warning($"[Seasonal Character] seasons/{copy.Name} isn't used, because {original.Name} is there too. To use it instead, delete {original.Name} and give this file that name.");
                files.Remove(copy);
            }
        }
    }

    /// <summary>With a mistake in the original, a copy is closer to what the player wants than the game's own values.</summary>
    private void ReportStandIns(List<SeasonFile> files, List<string> names)
    {
        var broken = names.Where(name => files.All(f => f.Name != name) && HasDefault(name)).ToList();
        foreach (var copy in files.Where(IsCopy))
        {
            var original = broken.FirstOrDefault(name =>
                copy.Name.StartsWith(Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase));
            if (original is not null) logger.Warning($"[Seasonal Character] seasons/{copy.Name} is used until {original} is fixed.");
        }
    }
}
