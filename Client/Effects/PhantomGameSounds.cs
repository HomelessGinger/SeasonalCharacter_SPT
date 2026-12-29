using System.Text.RegularExpressions;
using EFT;
using UnityEngine;
using Group = BetterAudio.AudioSourceGroupType;

namespace SeasonalCharacter;

/// <summary>
/// Phantom sounds without the season's file: what another player or a Scav could be doing, with sounds this game has. See Phantoms.
/// </summary>
internal static class PhantomGameSounds
{
    // What someone says, but not how they breathe or die, or what's only said in Arena.
    private const string NotSpeech = "breath|agony|death|hurt|_hit|cough|beacon|captur|point|vip|sonar|mortar|match_|requestorders|cooperate";
    private const string Bosses = "reshala|rashala|gluhar|sanitar|killa|tagilla|knight|bigpipe|birdeye|partizan|kaban|kolontay|shturman";
    // Flares, grenade launchers and mounted guns.
    private const string NotRifles = "flare|firework|rsp|ags|utes|gp25|m203|fn40|mk47";

    // All sounds the game has in memory, only while looking for the right ones.
    private static List<(string Name, AudioClip Clip)> _clips = [];
    private static List<(string Name, SoundBank Bank)> _banks = [];

    /// <summary>What plays each kind of sound. Without the kinds this game has nothing for.</summary>
    public static Dictionary<string, Action[]> Find()
    {
        _clips = Resources.FindObjectsOfTypeAll<AudioClip>().Select(c => (c.name, c)).ToList();
        _banks = Resources.FindObjectsOfTypeAll<SoundBank>().Select(b => (b.name, b)).ToList();
        var found = new Dictionary<string, Action?[]>
        {
            ["voices"] =
            [
                Voices($"^(usec|bear)[0-9]+_(?!.*({NotSpeech}))"),
                Voices($"^scav[0-9]+_(?!.*({NotSpeech}))"),
                Voices($"^({Bosses})_(?!.*({NotSpeech}))"),
            ],
            ["steps"] =
            [
                Clips("^item_.*_(eat|drink)(_?[0-9]+)?$", 5, 15),
                Clips("^(rgd|tripwire_grenade)_pin", 5, 18),
                Surgery(),
                Reloading(),
                Steps("^RunWholeGlass$", 3, 7, pause: .45f, near: 6, far: 25),
                Steps("^TreeInteractive", 1, 4, pause: .8f, near: 4, far: 22),
                Steps("^BarbedWire", 1, 4, pause: 1.1f, near: 5, far: 22),
            ],
            ["shots"] = [Bullets(), Gunshots()],
            ["mortars"] = [Clips("^mortar_explosion[0-9]+_(distant|far)$", 30, 200)],
        };
        _clips = [];
        _banks = [];

        var ways = new Dictionary<string, Action[]>();
        foreach (var (kind, plays) in found)
        {
            var possible = plays.OfType<Action>().ToArray();
            if (possible.Length > 0) ways[kind] = possible;
        }
        return ways;
    }

    // Each of these returns what plays such a sound, or null if the game has none.

    private static Action? Clips(string names, float near, float far)
    {
        var clips = ClipsNamed(names);
        if (clips.Length == 0) return null;
        return () => PhantomPlayer.PlayClip(PhantomPlayer.Pick(clips), PhantomPlayer.Around(near, far), 35);
    }

    /// <summary>First whose voice it is, since some have many more lines than others.</summary>
    private static Action? Voices(string names)
    {
        var people = _clips.Where(c => Matches(c.Name, names))
            .GroupBy(c => c.Name.Split('_')[0].ToLowerInvariant(), c => c.Clip)
            .Select(person => person.ToArray())
            .ToArray();
        if (people.Length == 0) return null;
        return () => PhantomPlayer.PlayClip(PhantomPlayer.Pick(PhantomPlayer.Pick(people)), PhantomPlayer.Around(10, 40), 60, Group.Speech);
    }

    /// <summary>Scissors, tweezers, stapler: each is taken out, used and put away.</summary>
    private static Action? Surgery()
    {
        var parts = _clips.Where(c => Matches(c.Name, "^item_surgicalkit_[0-9]+_"))
            .GroupBy(c => c.Name)
            .OrderBy(sameName => sameName.Key, StringComparer.Ordinal)
            .Select(sameName => sameName.First().Clip)
            .ToArray();
        if (parts.Length == 0) return null;
        return () =>
        {
            var position = PhantomPlayer.Around(5, 15);
            var after = 0f;
            foreach (var part in parts)
            {
                PhantomPlayer.PlayClip(part, position, 30, after: after);
                after += part.length + .1f;
            }
        };
    }

    /// <summary>The magazine comes out, and a moment later one goes in.</summary>
    private static Action? Reloading()
    {
        var guns = ClipsEndingIn("_mag_out")
            .Join(ClipsEndingIn("_mag_in"), magOut => magOut.Gun, magIn => magIn.Gun, (magOut, magIn) => (Out: magOut.Clip, In: magIn.Clip))
            .ToArray();
        if (guns.Length == 0) return null;
        return () =>
        {
            var gun = PhantomPlayer.Pick(guns);
            var position = PhantomPlayer.Around(5, 18);
            PhantomPlayer.PlayClip(gun.Out, position, 35);
            PhantomPlayer.PlayClip(gun.In, position, 35, after: gun.Out.length + UnityEngine.Random.Range(.5f, 1.1f));
        };

        static IEnumerable<(string Gun, AudioClip Clip)> ClipsEndingIn(string ending) => _clips
            .Where(c => c.Name.EndsWith(ending, StringComparison.OrdinalIgnoreCase))
            .Select(c => (c.Name[..^ending.Length].ToLowerInvariant(), c.Clip));
    }

    private static Action? Bullets()
    {
        var clips = ClipsNamed("^(bullet_whiz|sonic_impact_)");
        if (clips.Length == 0) return null;
        return () =>
        {
            var count = UnityEngine.Random.Range(1, 5);
            for (var i = 0; i < count; i++)
            {
                var after = i * UnityEngine.Random.Range(.12f, .5f);
                PhantomPlayer.PlayClip(PhantomPlayer.Pick(clips), PhantomPlayer.Around(1, 3.5f), 60, Group.Impacts, after);
            }
        };
    }

    private static Action? Gunshots()
    {
        var guns = BanksNamed($"^(?!.*({NotRifles})).*_main$").Where(b => b.SourceType == Group.Gunshots).ToArray();
        if (guns.Length == 0) return null;
        return () =>
        {
            var times = UnityEngine.Random.Range(1, 7);
            var pause = UnityEngine.Random.Range(.15f, 1.4f);
            PhantomPlayer.PlaySeries(PhantomPlayer.Pick(guns), times, pause, near: 90, far: 300, shots: true);
        };
    }

    /// <param name="maxTimes">One more than the most there can be.</param>
    private static Action? Steps(string names, int minTimes, int maxTimes, float pause, float near, float far)
    {
        var banks = BanksNamed(names);
        if (banks.Length == 0) return null;
        return () => PhantomPlayer.PlaySeries(PhantomPlayer.Pick(banks), UnityEngine.Random.Range(minTimes, maxTimes), pause, near, far);
    }

    private static AudioClip[] ClipsNamed(string names) => [.. _clips.Where(c => Matches(c.Name, names)).Select(c => c.Clip)];

    private static SoundBank[] BanksNamed(string names) => [.. _banks.Where(b => Matches(b.Name, names)).Select(b => b.Bank)];

    private static bool Matches(string name, string pattern) =>
        Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
