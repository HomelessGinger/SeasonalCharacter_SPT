using System.Text.Json.Nodes;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using EFT;
using HarmonyLib;
using SeasonalCharacter;

namespace CodeEffectsExample;

/// <summary>An effect that works in raids: each kill restores part of your stamina.</summary>
[BepInPlugin("com.example.codeeffects", "Example-CodeEffects", "1.0.0")]
[BepInDependency("com.homelessginger.seasonalcharacter", "^1.0.0")]
public sealed class Plugin : BasePlugin
{
    public const string StaminaOnKill = "example_stamina_on_kill";

    public override void Load()
    {
        // Tells Seasonal Character that this effect is taken care of. A second argument can be a method to run at the start of each
        // raid: (Player player, JsonObject settings) => { ... }
        CustomEffects.Register(StaminaOnKill);
        new Harmony("com.example.codeeffects").PatchAll(typeof(Plugin).Assembly);
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.OnBeenKilledByAggressor))]
internal static class KillPatch
{
    private static void Postfix(IPlayer aggressor)
    {
        if (aggressor is null || !aggressor.IsYourPlayer) return;
        var you = aggressor.TryCast<Player>();
        if (you is null) return;
        foreach (JsonObject settings in CustomEffects.Of(you.Profile, Plugin.StaminaOnKill))
        {
            var share = settings["percent"]!.GetValue<float>() / 100;
            Restore(you.Physical.Stamina, share);
            Restore(you.Physical.HandsStamina, share);
        }
    }

    private static void Restore(Stamina stamina, float share)
    {
        var full = stamina.TotalCapacity.Value;
        stamina.UpdateStamina(Math.Min(full, stamina.Current + full * share));
    }
}
