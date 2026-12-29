using EFT;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>Plays phantom sounds around the player, each when its time has come. See Phantoms.</summary>
internal static class PhantomPlayer
{
    /// <summary>Most sounds aren't in memory until they're needed, so they get a moment to load.</summary>
    public const float LoadingTime = .5f;

    private static readonly List<(float At, Action Play)> Coming = [];
    private static float _volume;

    /// <summary>Who hears the sounds. Null when nothing was started.</summary>
    public static Player? Listener { get; private set; }

    public static bool Started => Listener is not null;

    public static bool RaidIsOver => Listener == null;

    /// <summary>False while the player is dead. With Fika, someone may still revive them.</summary>
    public static bool CanPlay => Listener!.ActiveHealthController is { IsAlive: true } && BetterAudio.Instantiated;

    public static void Start(Player listener, float volume)
    {
        Listener = listener;
        _volume = volume;
    }

    public static void Stop()
    {
        Listener = null;
        Coming.Clear();
    }

    public static void Later(float seconds, Action play) => Coming.Add((Time.time + seconds, play));

    /// <summary>What's played may add more to the end of the list, so this goes through it backwards.</summary>
    public static void PlayDue()
    {
        for (var i = Coming.Count - 1; i >= 0; i--)
        {
            var (at, play) = Coming[i];
            if (Time.time < at) continue;
            Coming.RemoveAt(i);
            play();
        }
    }

    public static T Pick<T>(T[] choices) => choices[UnityEngine.Random.Range(0, choices.Length)];

    /// <summary>A random place this many meters from the player.</summary>
    public static Vector3 Around(float near, float far)
    {
        var offset = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(near, far);
        return Listener!.Position + new Vector3(offset.x, 1, offset.y);
    }

    public static PlayOptions Options()
    {
        var options = PlayOptions.Default.Clone();
        options.volume = _volume;
        return options;
    }

    public static void PlayClip(AudioClip clip, Vector3 position, int reach,
        BetterAudio.AudioSourceGroupType group = BetterAudio.AudioSourceGroupType.Character, float after = 0)
    {
        if (clip == null) return;
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        Later(LoadingTime + after, () =>
        {
            if (clip == null) return;
            var options = Options();
            BetterAudio.Instance.PlayAtPoint(position, clip, group, reach, ref options);
        });
    }

    /// <summary>The same sound a few times from someone who moves a little: steps, branches, wire. Shots come from one place.</summary>
    public static void PlaySeries(SoundBank bank, int times, float pause, float near, float far, bool shots = false)
    {
        var start = Around(near, far);
        var step = shots ? Vector3.zero : Around(1, 1) - Listener!.Position - Vector3.up;
        bank.LoadAudioData();
        for (var i = 0; i < times; i++)
        {
            var position = start + step * (i * .8f);
            Later(LoadingTime + i * pause * UnityEngine.Random.Range(.9f, 1.1f), () => PlayBank(position));
        }
        UnloadLater(bank, 10 + times * pause);

        void PlayBank(Vector3 position)
        {
            if (bank == null) return;
            var options = Options();
            // The sound of a shot takes a while to get here.
            if (shots) BetterAudio.Instance.PlayAtPointWithPhysicalDelay(position, bank, ref options);
            else BetterAudio.Instance.PlayAtPoint(position, bank, ref options);
        }
    }

    /// <summary>For every LoadAudioData. The game counts who needs a sound.</summary>
    public static void UnloadLater(SoundBank bank, float seconds) => Later(seconds, () =>
    {
        if (bank != null) bank.UnloadAudioData();
    });
}
