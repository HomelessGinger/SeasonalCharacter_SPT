using EFT;
using EFT.HealthSystem;
using EFT.UI;
using EFT.UI.Health;
using HarmonyLib;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>weight_limits: kilograms on top of where being overweight starts, and of the most a character can carry.</summary>
[HarmonyPatch(typeof(PhysicalBase), nameof(PhysicalBase.UpdateWeightLimits))]
internal static class WeightPatch
{
    private static void Postfix(PhysicalBase __instance)
    {
        if (__instance.TryCast<Physical>()?._player is not { } player || !player.IsYourPlayer) return;
        var extra = ExtraLimits(player.Profile);
        if (extra == Vector2.zero) return;
        __instance.BaseOverweightLimits += extra;
        __instance.WalkOverweightLimits += extra;
        __instance.SprintOverweightLimits += extra;
        __instance.WalkSpeedOverweightLimits += extra;
    }

    /// <summary>x is for where being overweight starts, y for the most the character can carry.</summary>
    public static Vector2 ExtraLimits(Profile? profile)
    {
        var extra = Vector2.zero;
        foreach (var effect in CustomEffects.Of(profile, MoreEffects.Weight))
            extra += new Vector2(MoreEffects.Number(effect, "overweight"), MoreEffects.Number(effect, "maximum"));
        return extra;
    }
}

/// <summary>The weight on the character and presets screens. They calculate the limits themselves.</summary>
[HarmonyPatch(typeof(HealthParameterPanel), nameof(HealthParameterPanel.SetParameterValue))]
internal static class WeightTextPatch
{
    private static void Prefix(HealthParameterPanel __instance, ref ValueStruct value, ref float warningThreshold)
    {
        var profile = MoreEffects.CurrentProfile ?? ItemUiContext.Instance?.Session?.Profile;
        var extra = WeightPatch.ExtraLimits(profile);
        if (extra == Vector2.zero || !ShowsWeightOf(profile!, __instance)) return;
        value.Maximum += extra.y;
        warningThreshold += extra.x;
    }

    /// <summary>The same kind of panel shows other values too, and the character screen can show someone else.</summary>
    private static bool ShowsWeightOf(Profile profile, HealthParameterPanel panel)
    {
        var character = panel.GetComponentInParent<HealthParametersPanel>();
        if (character != null)
            return character._weight?.Pointer == panel.Pointer && character._inventory?.Pointer == profile.Inventory?.Pointer;
        return panel.GetComponentInParent<EquipmentBuildsScreen>()?._weight?.Pointer == panel.Pointer;
    }
}
