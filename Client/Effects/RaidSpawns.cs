using System.Text.Json.Nodes;
using EFT;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Common.Http;
using Il2CppTask = Il2CppSystem.Threading.Tasks.Task<JsonType.LocalSettings>;

namespace SeasonalCharacter;

/// <summary>
/// The server fits each raid's spawns to the character, but the game takes them from the map list it got when it started. So if the
/// server changed something for this raid, this hands the game the server's list. Other raids are left alone.
/// </summary>
[HarmonyPatch(typeof(EftClientBackendSession), nameof(EftClientBackendSession.LocalRaidStarted))]
internal static class RaidReplyPatch
{
    internal static Il2CppTask? Reply;
    internal static LocalRaidSettings? Settings;

    private static void Postfix(LocalRaidSettings settings, Il2CppTask __result)
    {
        Reply = __result;
        Settings = settings;
    }
}

[HarmonyPatch(typeof(LocalGame), nameof(LocalGame.ModifyBossWaveSettings))]
internal static class RaidSpawnsPatch
{
    // First, so that other mods that change spawns here still have the last word.
    [HarmonyPriority(Priority.First)]
    private static void Prefix(ref Il2CppReferenceArray<BossLocationSpawn> bossLocationSpawn)
    {
        var reply = RaidReplyPatch.Reply;
        var settings = RaidReplyPatch.Settings;
        RaidReplyPatch.Reply = null;
        RaidReplyPatch.Settings = null;
        try
        {
            if (reply is null || !reply.IsCompletedSuccessfully) return;
            if (reply.Result?.locationLoot is not { BossLocationSpawn: { } spawns } raid || !ServerChangedRaid()) return;
            bossLocationSpawn = spawns;
            if (settings?.selectedLocation?.BotLocationModifier is { } modifier
                && raid.BotLocationModifier?.AdditionalHostilitySettings is { } hostility)
            {
                modifier.AdditionalHostilitySettings = hostility;
            }
            Plugin.Log.LogInfo($"spawns on {raid.Id} fitted to your character's modifiers");
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Couldn't fit this raid's spawns to your character's modifiers. Are both halves of the mod the same version? {e}");
        }
    }

    private static bool ServerChangedRaid() => (bool?)JsonNode.Parse(RequestHandler.GetJson("/seasonalcharacter/raid"))?["changed"] == true;
}
