using System.Text.Json.Nodes;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>
/// What goes on for the whole raid: aim_strain, malfunctions_known, phantom_sounds, loose_tongue, picking a lock, and bleedings that
/// get worse.
/// </summary>
[HarmonyPatch(typeof(GameWorld), nameof(GameWorld.DoWorldTick))]
internal static class RaidTick
{
    /// <summary>Light bleedings that turn into heavy ones on the next tick.</summary>
    public static readonly List<(Player Player, ActiveHealthController.LightBleeding Bleeding)> LightBleedings = [];

    private static Player? _aimingPlayer;
    private static float _strainAfter, _strainLasts, _aimedFor, _untilNextStrain;

    private static Player? _knowingPlayer;
    private static float _untilNextCheck;

    public static void StartAiming(Player player, JsonObject settings)
    {
        _strainAfter = MoreEffects.Number(settings, "seconds");
        _strainLasts = Math.Max(1, MoreEffects.Number(settings, "lasts", 3));
        _aimedFor = 0;
        _aimingPlayer = player;
    }

    public static void StartKnowing(Player player, JsonObject settings)
    {
        _knowingPlayer = player;
        _untilNextCheck = 0;
    }

    private static void Postfix(float dt)
    {
        if (LightBleedings.Count > 0) WorsenBleedings();
        if (_aimingPlayer is not null) StrainFromAiming(dt);
        Lockpicking.Tick();
        Phantoms.Tick(dt);
        LooseTongue.Tick(dt);
        if (_knowingPlayer is not null) KnowMalfunctions(dt);
    }

    private static void WorsenBleedings()
    {
        var bleedings = LightBleedings.ToArray();
        LightBleedings.Clear();
        foreach (var (player, bleeding) in bleedings)
        {
            if (player == null || player.ActiveHealthController is not { IsAlive: true } health) continue;
            var bodyPart = bleeding.BodyPart;
            bleeding.ForceRemove();
            health.DoBleed(true, bodyPart);
        }
    }

    private static void StrainFromAiming(float dt)
    {
        if (_aimingPlayer == null)
        {
            _aimingPlayer = null; // The raid is over.
            return;
        }
        if (_aimingPlayer.HandsController is not { IsAiming: true } || _aimingPlayer.ActiveHealthController is not { IsAlive: true } health)
        {
            _aimedFor = 0;
            return;
        }

        if (_aimedFor <= _strainAfter) _untilNextStrain = 0;
        _aimedFor += dt;
        if (_aimedFor <= _strainAfter) return;
        _untilNextStrain -= dt;
        if (_untilNextStrain > 0) return;

        // Again and again for as long as it goes on, each time only for a moment.
        _untilNextStrain = _strainLasts / 2;
        health.ApplyPerkPain(_strainLasts);
        health.ApplyPerkTremor(_strainLasts);
        health.ApplyPerkTunnelVision(_strainLasts);
    }

    /// <summary>Once a second, since the game sets this again whenever the skill's level changes.</summary>
    private static void KnowMalfunctions(float dt)
    {
        _untilNextCheck -= dt;
        if (_untilNextCheck > 0) return;
        _untilNextCheck = 1;
        if (_knowingPlayer == null)
        {
            _knowingPlayer = null; // The raid is over.
            return;
        }
        if (_knowingPlayer.Skills?.TroubleFixingExamineMalfElite is { Value: false } known) known.Value = true;
    }
}

/// <summary>
/// bleeding_always_heavy: a light bleeding turns into a heavy one, on the next tick of the raid (see RaidTick). The game starts
/// bleedings in several places that can't be patched, but it always tells the player about them.
/// </summary>
[HarmonyPatch(typeof(Player), nameof(Player.OnHealthEffectAdded))]
internal static class HeavyBleedingPatch
{
    private static void Postfix(Player __instance, IHealthEffect effect)
    {
        if (effect?.TryCast<ActiveHealthController.LightBleeding>() is not { } bleeding) return;
        if (MoreEffects.Has(__instance, MoreEffects.Bleeding)) RaidTick.LightBleedings.Add((__instance, bleeding));
    }
}
