using System.Text.Json.Nodes;
using EFT;

namespace SeasonalCharacter;

/// <summary>
/// phantom_sounds: now and then, a few sounds that aren't there. Only you hear them: bots react to noises the game reports to them,
/// not to what's played. When, how many and from where is as in the season. Its own sounds are in a file of the newer game, which
/// is used if it's next to this DLL (PhantomSeasonSounds). Otherwise it's similar ones this game has, and nothing for the kinds it
/// has no sounds for (PhantomGameSounds). This class decides when there's something to hear, PhantomPlayer plays it.
/// </summary>
internal static class Phantoms
{
    /// <param name="After">How often there has to have been something to hear before this one can come.</param>
    /// <param name="Ways">Each plays a sound of this kind.</param>
    private sealed record Sound(string Name, float Weight, float After, Action[] Ways);

    private static readonly List<Sound> Sounds = [];

    /// <summary>In seconds: how often there may be something to hear, and in how much time its sounds come.</summary>
    private static float _every, _within;
    /// <summary>In percent: the chance at first, what each miss adds to it, and what it is now.</summary>
    private static float _chance, _chanceIncrease, _currentChance;
    private static int _minSounds, _maxSounds;
    private static float _untilNextTry;
    private static int _timesHeard;

    public static void Start(Player player, JsonObject settings)
    {
        Stop();
        _every = MoreEffects.Number(settings, "every", 60);
        _chance = MoreEffects.Number(settings, "chance", 10);
        _chanceIncrease = MoreEffects.Number(settings, "chanceIncrease");
        _minSounds = (int)MoreEffects.Number(settings, "minSounds", 1);
        _maxSounds = (int)MoreEffects.Number(settings, "maxSounds", 1);
        _within = MoreEffects.Number(settings, "within", 10);
        _untilNextTry = _every;
        _currentChance = _chance;
        PhantomPlayer.Start(player, MoreEffects.Number(settings, "volume", 1));

        var seasonSounds = PhantomSeasonSounds.Find();
        var waysByKind = seasonSounds.Count > 0 ? seasonSounds : PhantomGameSounds.Find();
        foreach (var (name, rule) in settings["sounds"]!.AsObject())
        {
            if (!waysByKind.TryGetValue(name, out var ways)) continue;
            var weight = MoreEffects.Number(rule!.AsObject(), "weight");
            if (weight > 0) Sounds.Add(new(name, weight, MoreEffects.Number(rule.AsObject(), "after"), ways));
        }
        var source = seasonSounds.Count > 0 ? "the season's own" : "from this game";
        Plugin.Log.LogInfo($"phantom sounds: {string.Join(", ", Sounds.Select(s => s.Name))}, {source}");
    }

    /// <summary>Runs with every tick of the raid.</summary>
    public static void Tick(float dt)
    {
        if (!PhantomPlayer.Started) return;
        if (PhantomPlayer.RaidIsOver)
        {
            Stop();
            return;
        }
        if (!PhantomPlayer.CanPlay) return;
        PhantomPlayer.PlayDue();

        _untilNextTry -= dt;
        if (_untilNextTry > 0 || Sounds.Count == 0) return;
        _untilNextTry = _every;
        if (UnityEngine.Random.value * 100 >= _currentChance)
        {
            _currentChance += _chanceIncrease;
            return;
        }
        _currentChance = _chance;
        var count = UnityEngine.Random.Range(_minSounds, _maxSounds + 1);
        for (var i = 0; i < count; i++) PhantomPlayer.Later(UnityEngine.Random.Range(0, _within), PlayOne);
        _timesHeard++;
    }

    private static void PlayOne()
    {
        // What "after" counts isn't in the season's data, only its number. Here it's how often there was something to hear.
        var possible = Sounds.Where(s => s.After < _timesHeard).ToList();
        var remaining = UnityEngine.Random.value * possible.Sum(s => s.Weight);
        foreach (var sound in possible)
        {
            remaining -= sound.Weight;
            if (remaining > 0 && sound != possible[^1]) continue;
            Plugin.Log.LogDebug($"phantom: {sound.Name}");
            PhantomPlayer.Pick(sound.Ways)();
            return;
        }
    }

    private static void Stop()
    {
        PhantomPlayer.Stop();
        Sounds.Clear();
        _timesHeard = 0;
    }
}
