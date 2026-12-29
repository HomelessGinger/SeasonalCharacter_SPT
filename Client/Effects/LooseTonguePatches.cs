using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.Hideout;
using EFT.InventoryLogic;
using HarmonyLib;

namespace SeasonalCharacter;

[HarmonyPatch(typeof(Player), nameof(Player.OnHealthEffectAdded))]
internal static class TalkEffectPatch
{
    private static void Postfix(Player __instance, IHealthEffect effect) => LooseTongue.Effect(__instance, effect);
}

[HarmonyPatch(typeof(Player), nameof(Player.OnMakingShot))]
internal static class TalkShotPatch
{
    private static void Postfix(Player __instance)
    {
        if (LooseTongue.Is(__instance)) LooseTongue.Did("shot");
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.ApplyDamageInfo))]
internal static class TalkDamagePatch
{
    private static void Postfix(Player __instance, DamageInfo damageInfo)
    {
        if (damageInfo.Damage > 0 && LooseTongue.Is(__instance)) LooseTongue.Did("damage_taken");
    }
}

/// <summary>
/// What you hit. In someone else's Fika raid, the damage is done in the host's game, but your own still counts your hits.
/// </summary>
[HarmonyPatch(typeof(BaseStatisticsManager), nameof(BaseStatisticsManager.OnEnemyDamage))]
internal static class TalkHitPatch
{
    private static void Postfix(DamageInfo damage)
    {
        if (damage.Damage > 0 && LooseTongue.Is(damage.Player?.iPlayer)) LooseTongue.Did("damage_dealt");
    }
}

[HarmonyPatch(typeof(BodyPartCollider), nameof(BodyPartCollider.Deflects))]
internal static class TalkRicochetPatch
{
    private static void Postfix(BodyPartCollider __instance, Shot shot, bool __result)
    {
        if (__result && (LooseTongue.Is(__instance.Player) || LooseTongue.Is(shot?.Player?.iPlayer))) LooseTongue.Did("ricochet");
    }
}

[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.LaunchRocketShot))]
internal static class TalkRocketPatch
{
    private static void Postfix(Player.FirearmController __instance)
    {
        if (LooseTongue.Is(__instance._player)) LooseTongue.Did("rocket_launched");
    }
}

[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.ChangeFireMode))]
internal static class TalkFireModePatch
{
    private static void Postfix(Player.FirearmController __instance, bool __result)
    {
        if (__result && LooseTongue.Is(__instance._player)) LooseTongue.Did("fire_mode_changed");
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.OnMagazineCheckHandler))]
internal static class TalkMagazinePatch
{
    private static void Postfix(Player __instance)
    {
        if (LooseTongue.Is(__instance)) LooseTongue.Did("magazine_checked");
    }
}

[HarmonyPatch(typeof(Player.PlayerInventoryController), nameof(Player.PlayerInventoryController.LoadMagazine))]
internal static class TalkLoadPatch
{
    private static void Postfix(Player.PlayerInventoryController __instance)
    {
        if (LooseTongue.Is(__instance)) LooseTongue.Did("magazine_load_started");
    }
}

[HarmonyPatch(typeof(BaseStatisticsManager), nameof(BaseStatisticsManager.OnGrabLoot))]
internal static class TalkLootPatch
{
    private static void Postfix(Item item)
    {
        if (item is not null) LooseTongue.Did("item_picked_up", item);
    }
}

[HarmonyPatch(typeof(Player.BaseGrenadeHandsController), nameof(Player.BaseGrenadeHandsController.Throw))]
internal static class TalkGrenadePatch
{
    private static void Postfix(Player.BaseGrenadeHandsController __instance)
    {
        if (LooseTongue.Is(__instance._player)) LooseTongue.Did("grenade_thrown");
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.ExecuteInteraction))]
internal static class TalkInteractionPatch
{
    private static void Postfix(Player __instance)
    {
        if (LooseTongue.Is(__instance)) LooseTongue.Did("world_interaction");
    }
}

[HarmonyPatch(typeof(WorkoutBehaviour), nameof(WorkoutBehaviour.OnSingleQteFinished))]
internal static class TalkGymPatch
{
    private static void Postfix(WorkoutBehaviour __instance, bool succeed)
    {
        if (succeed) LooseTongue.DidInHideout(__instance._playerOwner?.Player, "gym_qte_succeeded");
    }
}
