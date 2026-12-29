using EFT;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>The season's own phantom sounds, from a file of the newer game that the player can put next to this DLL. See Phantoms.</summary>
internal static class PhantomSeasonSounds
{
    private const string FileName = "schizophrenia.bundle";

    /// <param name="Bank">Its name in the season's file.</param>
    /// <param name="Angle">How far from where you look, in degrees: 180 is behind you. Null for a sound without a direction.</param>
    private sealed record Kind(string Bank, Vector2? Angle, Vector2 Distance);

    private static readonly Dictionary<string, Kind> Kinds = new()
    {
        ["steps"] = new("schizophrenia_real", new(90, 270), new(10, 30)),
        ["voices"] = new("schizophrenia_voice", new(90, 270), new(25, 45)),
        ["whispers"] = new("schizophrenia_whispers", new(120, 240), new(2, 6)),
        ["threats"] = new("schizophrenia_hard_camshake", new(120, 240), new(3, 7)),
        ["memories"] = new("schizophrenia_flashbacks", new(90, 300), new(15, 35)),
        ["shots"] = new("schizophrenia_shooting", null, new(3, 6)),
        ["mortars"] = new("schizophrenia_mortarBank", new(90, 270), new(30, 200)),
        ["rareWhispers"] = new("schizophrenia_rare", new(90, 270), new(3, 5)),
    };
    private static readonly Kind MortarsIndoors = new("schizophrenia_mortar_indoor", new(90, 270), new(5, 30));

    /// <summary>Stays open, since the game has no use for it otherwise.</summary>
    private static AssetBundle? _file;

    /// <summary>What plays each kind of sound. Empty without the file.</summary>
    public static Dictionary<string, Action[]> Find()
    {
        var banks = OpenBanks();
        var ways = new Dictionary<string, Action[]>();
        foreach (var (name, kind) in Kinds)
        {
            if (!banks.ContainsKey(kind.Bank)) continue;
            var hasIndoors = name == "mortars" && banks.ContainsKey(MortarsIndoors.Bank);
            ways[name] = [() =>
            {
                var isIndoors = hasIndoors && PhantomPlayer.Listener!.Environment == EnvironmentType.Indoor;
                var kindHere = isIndoors ? MortarsIndoors : kind;
                Play(banks[kindHere.Bank], kindHere);
            }];
        }
        return ways;
    }

    private static Dictionary<string, SoundBank> OpenBanks()
    {
        var banks = new Dictionary<string, SoundBank>();
        try
        {
            var path = Path.Combine(Path.GetDirectoryName(typeof(PhantomSeasonSounds).Assembly.Location)!, FileName);
            if (_file == null && File.Exists(path))
            {
                _file = AssetBundle.LoadFromFile(path);
                if (_file != null) _file.LoadAllAssets();
            }
            if (_file == null) return banks;
            foreach (var bank in Resources.FindObjectsOfTypeAll<SoundBank>())
            {
                if (bank.name.StartsWith("schizophrenia_", StringComparison.Ordinal)) banks[bank.name] = bank;
            }
            if (banks.Count == 0) Plugin.Log.LogWarning($"{FileName} has no sounds this game can use, so phantom sounds are from the game itself.");
        }
        catch (Exception e)
        {
            Plugin.Log.LogWarning($"{FileName} couldn't be used, so phantom sounds are from the game itself: {e}");
        }
        return banks;
    }

    private static void Play(SoundBank bank, Kind kind)
    {
        var player = PhantomPlayer.Listener;
        if (bank == null || player == null) return;
        var position = player.Position + Vector3.up;
        if (kind.Angle is { } angle)
        {
            var direction = Quaternion.Euler(0, player.Rotation.x + UnityEngine.Random.Range(angle.x, angle.y), 0) * Vector3.forward;
            position += direction * UnityEngine.Random.Range(kind.Distance.x, kind.Distance.y);
        }
        bank.LoadAudioData();
        PhantomPlayer.Later(PhantomPlayer.LoadingTime, () =>
        {
            if (bank == null || player == null) return;
            var options = PhantomPlayer.Options();
            options.environment = player.Environment;
            if (kind.Angle is null)
            {
                options.atListener = true;
                options.spatialBlend = 0;
            }
            BetterAudio.Instance.PlayAtPoint(position, bank, ref options);
        });
        // The longest is 25 seconds.
        PhantomPlayer.UnloadLater(bank, 40);
    }
}
