using System.Text.Json.Nodes;
using Comfort.Common;
using EFT;

namespace SeasonalCharacter;

/// <summary>
/// The effects this mod adds to the game's own, as far as they happen in the game. The server half checks their settings, and does
/// the rest of them.
/// </summary>
internal static class MoreEffects
{
    public const string Bleeding = "bleeding_always_heavy";
    public const string Aiming = "aim_strain";
    public const string Reload = "reload_drops_magazine";
    public const string Weight = "weight_limits";
    public const string Jams = "malfunctions_known";
    public const string Extract = "extra_scav_extract";
    public const string NoScav = "scav_disabled";
    public const string Lockpick = "padlock_picking";
    public const string Phantom = "phantom_sounds";
    public const string Talk = "loose_tongue";
    public const string Insurance = "trader_insurance";
    public const string Allergy = "allergy_random";
    public const string Market = "flea_market_event";
    public const string Tasks = "season_tasks";

    /// <summary>The character you're playing in this raid or the hideout, or null outside of them.</summary>
    public static Profile? CurrentProfile => Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer?.Profile : null;

    public static bool Has(Profile? profile, string effect) => CustomEffects.Of(profile, effect).Any();

    /// <summary>Your own character with the effect. Bots go through the same code.</summary>
    public static bool Has(Player? player, string effect) => player != null && player.IsYourPlayer && Has(player.Profile, effect);

    public static float Number(JsonObject settings, string key, float otherwise = 0) => (float?)(double?)settings[key] ?? otherwise;
}
