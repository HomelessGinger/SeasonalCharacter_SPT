using EFT.HealthSystem;
using EFT.SeasonalPerks;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>allergy_random: only so many of an allergy's effects each time, drawn anew. The game itself starts all of them.</summary>
[HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ApplyPerkItemUseEffect))]
internal static class AllergyPatch
{
    private static bool Prefix(ActiveHealthController __instance, AllergyPerkEffect effect, ref bool __result)
    {
        if (__instance.Player is not { } player || !player.IsYourPlayer) return true;
        if (CustomEffects.Of(player.Profile, MoreEffects.Allergy).FirstOrDefault() is not { } settings) return true;
        var enabled = effect?._enabledSubEffects;
        var count = (int)MoreEffects.Number(settings, "count", 1);
        if (enabled is null || enabled.Count <= count) return true;

        var candidates = new List<SeasonalPerkSubEffect>();
        foreach (var subEffect in enabled) candidates.Add(subEffect);
        var started = new List<string>();
        // One that can't start right now, because it's already there for example, doesn't use up a turn.
        while (started.Count < count && candidates.Count > 0)
        {
            var i = UnityEngine.Random.Range(0, candidates.Count);
            if (__instance.ApplyAllergySubEffect(candidates[i])) started.Add(candidates[i].GetIl2CppType().Name);
            candidates.RemoveAt(i);
        }
        Plugin.Log.LogDebug($"allergy: {string.Join(", ", started)}");
        __result = started.Count > 0;
        return false;
    }
}

/// <summary>
/// An allergy starts when a use takes something from the item. Medicine with several uses that heals nothing, such as Analgin,
/// loses its use only at the end, so the game never got to the allergy.
/// </summary>
[HarmonyPatch(typeof(ActiveHealthController.MedEffect), nameof(ActiveHealthController.MedEffect.Residue))]
internal static class AllergyMedicinePatch
{
    private static void Postfix(ActiveHealthController.MedEffect __instance)
    {
        if (__instance._perkItemUseEffectsApplied || __instance._interrupted || __instance._wasInterrupted) return;
        if (__instance.MedItem is not { } item) return;
        if (__instance.HealthController is not { } health || health.Player is not { IsYourPlayer: true }) return;
        __instance._perkItemUseEffectsApplied = true;
        health.ApplyPerkItemUseEffects(item);
    }
}
