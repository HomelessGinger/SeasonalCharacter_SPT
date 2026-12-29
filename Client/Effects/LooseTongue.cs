using System.Text.Json.Nodes;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;

namespace SeasonalCharacter;

/// <summary>
/// loose_tongue: now and then, what the character does makes it say something, out loud like any other voice line. The season file
/// says what can be said when, and how likely it is. The patches in LooseTonguePatches.cs only tell this class that something happened.
/// </summary>
internal static class LooseTongue
{
    /// <param name="Items">The items it's for, or null for all.</param>
    private sealed record Line(HashSet<string> Actions, string[]? Items, string[] ExceptItems, float Chance, EPhraseTrigger[] Phrases);

    private static Player? _player;
    private static List<Line> _lines = [];

    // What Tick saw the last time.
    private static IntPtr _hands;
    private static bool _wasJammed, _wasPlanting;

    private static float _untilSpawned, _untilNextBush;

    public static void Start(Player player, JsonObject settings)
    {
        _lines = ReadLines(settings);
        _player = player;
        _hands = player.HandsController?.Pointer ?? default;
        _wasJammed = false;
        _wasPlanting = false;
        _untilSpawned = 3;
        _untilNextBush = 0;
        Plugin.Log.LogInfo($"loose tongue: {_lines.Count} reasons to talk");
    }

    private static List<Line> ReadLines(JsonObject settings) => [.. settings["lines"]!.AsArray().Select(line => new Line(
        [.. line!["actions"]!.AsArray().Select(action => action!.GetValue<string>())],
        ReadIds(line["items"]?["include"]),
        ReadIds(line["items"]?["exclude"]) ?? [],
        MoreEffects.Number(line.AsObject(), "chance"),
        [.. line["phrases"]!.AsArray().Select(ReadPhrase).Where(phrase => phrase != EPhraseTrigger.None)]))];

    private static string[]? ReadIds(JsonNode? list) => (list as JsonArray)?.Select(id => id!.GetValue<string>()).ToArray();

    private static EPhraseTrigger ReadPhrase(JsonNode? name) =>
        Enum.TryParse<EPhraseTrigger>(name!.GetValue<string>(), out var phrase) ? phrase : EPhraseTrigger.None;

    /// <summary>Whether it's the character with the loose tongue.</summary>
    public static bool Is(Player? player) => _player is not null && player != null && player.Pointer == _player.Pointer;
    public static bool Is(IPlayer? player) => _player is not null && player is not null && player.ProfileId == _player.ProfileId;
    public static bool Is(InventoryController? inventory) => _player?.InventoryController is { } own && inventory?.Pointer == own.Pointer;

    public static void Did(string action, Item? item = null) => Talk(_player, _lines, action, item);

    /// <summary>The hideout isn't a raid, so nothing was started there.</summary>
    public static void DidInHideout(Player? player, string action)
    {
        if (CustomEffects.Of(player?.Profile, MoreEffects.Talk).FirstOrDefault() is not { } settings) return;
        Talk(player, ReadLines(settings), action, null);
    }

    private static void Talk(Player? player, List<Line> lines, string action, Item? item)
    {
        if (player == null || player.HealthController is not { IsAlive: true }) return;
        foreach (var line in lines)
        {
            if (!line.Actions.Contains(action) || line.Phrases.Length == 0) continue;
            if (item is not null && !Fits(item, line)) continue;
            if (UnityEngine.Random.value * 100 >= line.Chance) continue;
            var phrase = line.Phrases[UnityEngine.Random.Range(0, line.Phrases.Length)];
            Plugin.Log.LogDebug($"loose tongue: {action}, {phrase}");
            player.Say(phrase, true, 0, (ETagStatus)0, 100, false);
            return;
        }
    }

    /// <summary>The lists have the IDs of kinds of items, and an item's kind belongs to another kind, and so on.</summary>
    private static bool Fits(Item item, Line line)
    {
        if (line.Items is null) return true;
        var kinds = new List<string> { item.TemplateId.ToString() };
        for (var kind = item.Template?.Parent; kind is not null && kinds.Count < 20; kind = kind.Parent) kinds.Add(kind._id.ToString());
        return line.Items.Any(kinds.Contains) && !line.ExceptItems.Any(kinds.Contains);
    }

    /// <summary>What's easier to see than to be told, with every tick of the raid.</summary>
    public static void Tick(float dt)
    {
        if (_player is null) return;
        if (_player == null)
        {
            _player = null; // The raid is over.
            _lines = [];
            return;
        }
        WatchSpawn(dt);
        WatchHands(_player.HandsController);
        WatchPlanting(_player);
        WatchBushes(_player, dt);
    }

    private static void WatchSpawn(float dt)
    {
        if (_untilSpawned <= 0) return;
        _untilSpawned -= dt;
        if (_untilSpawned <= 0) Did("spawned");
    }

    private static void WatchHands(Player.AbstractHandsController? hands)
    {
        if (hands != null && hands.Pointer != _hands)
        {
            _hands = hands.Pointer;
            _wasJammed = false;
            var item = hands.Item;
            if (item?.TryCast<Meds>() is not null) Did("medicine_use_started");
            else if (item?.TryCast<FoodDrink>() is not null) Did("food_drink_use_started");
            else if (item?.TryCast<Weapon>() is not null) Did("weapon_equipped");
        }
        var isJammed = hands?.Item?.TryCast<Weapon>()?.MalfState is { State: not Weapon.EMalfunctionState.None };
        if (isJammed && !_wasJammed) Did("weapon_malfunction");
        _wasJammed = isJammed;
    }

    private static void WatchPlanting(Player player)
    {
        // Picking a lock looks the same as planting something.
        var isPlanting = player.CurrentStateName == EPlayerState.Plant && !Lockpicking.Busy;
        if (isPlanting && !_wasPlanting) Did("quest_item_plant_started");
        _wasPlanting = isPlanting;
    }

    /// <summary>
    /// How often the season asks isn't known. With 1 in 1000, once a second or twice makes no difference anyone would notice.
    /// </summary>
    private static void WatchBushes(Player player, float dt)
    {
        var isMovingInBush = player.MovementContext is { IsInBushZone: true } && player.Velocity.sqrMagnitude > .1f;
        if (!isMovingInBush) return;
        _untilNextBush -= dt;
        if (_untilNextBush > 0) return;
        _untilNextBush = 1;
        Did("moving_in_bush");
    }

    public static void Effect(Player player, IHealthEffect? effect)
    {
        if (!Is(player) || effect is null) return;
        if (effect.TryCast<ActiveHealthController.HeavyBleeding>() is not null) Did("heavy_bleeding");
        else if (effect.TryCast<ActiveHealthController.LightBleeding>() is not null) Did("light_bleeding");
        else if (effect.TryCast<ActiveHealthController.Fracture>() is not null) Did("fracture");
        else if (IsFromMedicine(effect)) Did("medicine_effect");
    }

    private static bool IsFromMedicine(IHealthEffect effect) =>
        effect.TryCast<ActiveHealthController.PainKiller>() is not null
        || effect.TryCast<ActiveHealthController.MedEffect>() is not null
        || effect.TryCast<ActiveHealthController.Regeneration>() is not null
        || effect.TryCast<ActiveHealthController.Stimulator>() is not null;
}
