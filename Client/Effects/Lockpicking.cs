using System.Text.Json.Nodes;
using CommonAssets.Scripts.Game.GameTriggers.Handlers;
using EFT;
using EFT.GameTriggers;
using EFT.Interactive;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace SeasonalCharacter;

/// <summary>
/// padlock_picking: opens the padlocks that otherwise have to be shot off. On the map, a padlock is a target that sets off a
/// trigger when it's hit. The trigger unlocks the door or container behind it, hides the padlock, and plays the sound and sparks.
/// </summary>
internal static class Lockpicking
{
    private const string Multitool = "544fb5454bdc2df8738b456a";

    private static GamePlayerOwner? _owner;
    private static WorldInteractiveObject? _door;
    private static float _seconds, _giveUpAt;
    private static bool _hadWeapon;

    public static bool Busy => _door is not null;

    /// <summary>The padlock on a door or container that's still locked by it.</summary>
    public static HandlerInteractable? PadlockOf(WorldInteractiveObject door)
    {
        if (door.DoorState != EDoorState.Locked || !string.IsNullOrEmpty(door.KeyId)) return null;
        return UnityEngine.Object.FindObjectsOfType<HandlerInteractable>().FirstOrDefault(handler =>
            handler._interactable?.Pointer == door.Pointer
            && handler._interactionType == EInteractionType.Unlock
            && handler.GetComponent<TriggerBallistic>() is { _isDone: false });
    }

    public static bool HasTool(Player player, JsonObject settings)
    {
        var tools = (settings["tools"] as JsonArray)?.Select(id => id!.GetValue<string>()).ToHashSet() ?? [Multitool];
        var items = new Il2CppSystem.Collections.Generic.List<Item>();
        player.InventoryController.Inventory.GetPlayerItemsNonAlloc(items, EPlayerItems.Equipment);
        foreach (var item in items)
        {
            if (tools.Contains(item.TemplateId.ToString())) return true;
        }
        return false;
    }

    /// <summary>The weapon goes away first, then the time starts.</summary>
    public static void Start(GamePlayerOwner owner, WorldInteractiveObject door, float seconds)
    {
        if (_door is not null) return;
        var player = owner.Player;
        _hadWeapon = player.HandsController?.TryCast<Player.EmptyHandsController>() is null;
        _owner = owner;
        _door = door;
        _seconds = seconds;
        var startPosition = player.Position;
        _giveUpAt = Time.time + 6;
        AssemblyCSharpArgumentExtensions.SetEmptyHands(player, result =>
        {
            if (_door is null) return;
            // Or the player went somewhere else in the meantime. The game is still busy with the hands, so the weapon comes back
            // a moment later.
            if (!result.Succeed || (player.Position - startPosition).magnitude > .5f)
            {
                _giveUpAt = Time.time + .2f;
                return;
            }
            _giveUpAt = Time.time + _seconds + 1;
            AssemblyCSharpArgumentExtensions.Plant(player.CurrentManagedState, true, true, _seconds, End);
            owner.ShowObjectivesPanel(Words.Say("Lockpicking {0:F1}"), _seconds);
        });
    }

    /// <summary>The game doesn't say so when it couldn't start, for example because the player walked on.</summary>
    public static void Tick()
    {
        if (_door is null) return;
        if (_owner == null)
        {
            // The raid is over.
            _owner = null;
            _door = null;
        }
        else if (Time.time > _giveUpAt) End(false);
    }

    private static void End(bool done)
    {
        if (_door is not { } door || _owner is not { } owner) return;
        _owner = null;
        _door = null;
        if (owner == null) return;
        owner.CloseObjectivesPanel();
        if (done && door != null && PadlockOf(door) is { } padlock)
        {
            if (Fika.Installed) OpenForEveryone(padlock);
            else Open(padlock);
        }
        if (_hadWeapon && owner.Player is { ActiveHealthController.IsAlive: true } player) player.TrySetLastEquippedWeapon(true, null);
    }

    /// <summary>With Fika, the others only hear of it if it's exactly what a hit does. That includes the sound and the sparks.</summary>
    private static void OpenForEveryone(HandlerInteractable padlock)
    {
        var target = padlock.GetComponent<TriggerBallistic>();
        target.EmitTrigger();
        target._isDone = true;
        Plugin.Log.LogInfo($"picked the padlock of {padlock._interactable?.name} for everyone");
    }

    /// <summary>What a hit does, without the sound and the sparks.</summary>
    private static void Open(HandlerInteractable padlock)
    {
        padlock.GetComponent<TriggerBallistic>()._isDone = true;
        padlock.OnTriggerEvent(new TriggerEvent());
        foreach (var part in padlock.GetComponents<HandlerGameObjectState>())
        {
            if (part._targetState) continue;
            foreach (var shown in part._controlledGameObjects)
            {
                if (shown != null) shown.SetActive(false);
            }
        }
        Plugin.Log.LogInfo($"picked the padlock of {padlock._interactable?.name}");
    }
}

/// <summary>What you can do with the thing you're looking at. The game has nothing for a padlock itself.</summary>
[HarmonyPatch(typeof(InteractionContextHelper), nameof(InteractionContextHelper.GetAvailableActions),
    typeof(GamePlayerOwner), typeof(IInteractive))]
internal static class LockpickPatch
{
    private static void Postfix(GamePlayerOwner owner, IInteractive interactive, ref AvailableInteractionState __result)
    {
        try
        {
            if (interactive?.TryCast<WorldInteractiveObject>() is not { } door) return;
            if (CustomEffects.Of(owner?.Player?.Profile, MoreEffects.Lockpick).FirstOrDefault() is not { } settings) return;
            if (Lockpicking.PadlockOf(door) is null || !Lockpicking.HasTool(owner!.Player, settings)) return;
            __result ??= new AvailableInteractionState();
            __result.Actions ??= new Il2CppSystem.Collections.Generic.List<InteractionAction>();
            __result.Actions.Insert(0, new InteractionAction
            {
                Name = Words.Say("Pick the lock"),
                Action = (Action)(() => Lockpicking.Start(owner, door, MoreEffects.Number(settings, "seconds", 2))),
            });
            __result.Error = null;
            __result.InitSelected();
        }
        catch (Exception e)
        {
            Plugin.Log.LogError($"Picking a padlock couldn't be offered: {e}");
        }
    }
}
