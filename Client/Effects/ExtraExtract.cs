using CommonAssets.Scripts.Game;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>extra_scav_extract: one of the Scavs' extracts that's open in this raid counts as yours too.</summary>
[HarmonyPatch(typeof(ExfiltrationController), nameof(ExfiltrationController.EligiblePoints), typeof(string))]
internal static class ExtractPatch
{
    /// <summary>The raid that Chosen is for, and the last one in which none was open yet.</summary>
    private static ExfiltrationController? _chosenFor, _noneOpenIn;
    private static readonly List<ExfiltrationPoint> Chosen = [];

    // The game itself only calls this overload; the one with a profile ends up here too.
    private static void Postfix(ExfiltrationController __instance, ref Il2CppReferenceArray<ExfiltrationPoint> __result)
    {
        try
        {
            var profile = MoreEffects.CurrentProfile;
            if (__result is null || profile is null || profile.Side == EPlayerSide.Savage) return;
            var count = CustomEffects.Of(profile, MoreEffects.Extract).Sum(e => (int)MoreEffects.Number(e, "count", 1));
            if (count < 1) return;
            // The game asks more than once in a raid.
            if (_chosenFor?.Pointer != __instance.Pointer) Choose(__instance, __result, profile.Id, count);
            if (Chosen.Count > 0) __result = new(__result.Concat(Chosen.Where(point => point != null)).ToArray());
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"The extra Scav extract couldn't be added: {e}");
        }
    }

    private static void Choose(ExfiltrationController raid, Il2CppReferenceArray<ExfiltrationPoint> ownExtracts, string profileId, int count)
    {
        Chosen.Clear();
        var ownPositions = ownExtracts.Select(point => point.transform.position).ToArray();
        var open = (raid.ScavExfiltrationPoints ?? new(0)).Where(point => IsUsable(point, ownPositions)).ToArray();
        System.Random.Shared.Shuffle(open);
        foreach (var point in open.Take(count))
        {
            raid.AssignScavIdToPoint(point, profileId);
            // They only open for Scavs.
            if (point.Status == EExfiltrationStatus.Pending) point.Enable();
            Chosen.Add(point);
        }

        if (Chosen.Count > 0)
        {
            _chosenFor = raid;
            Plugin.Log.LogInfo($"extra Scav extracts in this raid: {string.Join(", ", Chosen.Select(point => point.Settings?.Name))}");
            return;
        }
        // With none open yet, it looks again the next time, but says so only once.
        if (_noneOpenIn?.Pointer != raid.Pointer) Plugin.Log.LogInfo("extra Scav extracts in this raid: none yet");
        _noneOpenIn = raid;
    }

    private static bool IsUsable(ExfiltrationPoint point, Vector3[] ownPositions)
    {
        // The shared ones need a Scav to come along.
        if (point == null || point.TryCast<SharedExfiltrationPoint>() is not null || point.HasRequirements) return false;
        if (point.Status is not (EExfiltrationStatus.RegularMode or EExfiltrationStatus.Pending)) return false;
        // Some of the others are at an extract you have anyway.
        return !ownPositions.Any(position => Vector3.Distance(position, point.transform.position) < 30);
    }
}
