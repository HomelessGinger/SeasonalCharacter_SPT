using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;

namespace SeasonalCharacter;

/// <summary>reload_drops_magazine: sometimes a reload is the quick one, which drops the old magazine.</summary>
[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.ReloadMag))]
internal static class ReloadPatch
{
    internal static bool Prefix(Player.FirearmController __instance, Magazine magazine, Callback callback)
    {
        var player = __instance._player;
        if (player == null || !player.IsYourPlayer || __instance.Item?.GetCurrentMagazine() is null) return true;
        var chance = CustomEffects.Of(player.Profile, MoreEffects.Reload).Sum(e => MoreEffects.Number(e, "chance"));
        if (chance <= 0 || UnityEngine.Random.value * 100 >= chance) return true;
        __instance.QuickReloadMag(magazine, callback);
        return false;
    }
}

/// <summary>Fika's players have a ReloadMag of their own, which doesn't call the game's.</summary>
[HarmonyPatch]
internal static class FikaReloadPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.DeclaredMethod("Fika.Core.Main.ClientClasses.HandsControllers.FikaClientFirearmController:ReloadMag");

    private static bool Prefix(Player.FirearmController __instance, Magazine magazine, Callback callback) =>
        ReloadPatch.Prefix(__instance, magazine, callback);
}
