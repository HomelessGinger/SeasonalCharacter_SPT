using System.Text.Json.Nodes;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace SeasonalCharacter.Server;

/// <summary>
/// For add-ons: an effect that changes a character once, when it gets the modifier. Implement it in a server mod and mark the
/// class [Injectable]. For effects that work all the time, take SeasonData in a constructor, add the effect's ID to Handled and
/// ask CodeEffectsOf.
/// </summary>
public interface IModifierEffect
{
    /// <summary>The effectId used in the season file, where it's also listed under "codeEffects".</summary>
    string EffectId { get; }

    /// <summary>Runs when the character is created with the modifier, or gets it later.</summary>
    /// <param name="settings">The effect as written in the season file.</param>
    void OnAdded(PmcData pmc, JsonObject settings);

    /// <summary>
    /// Return true if OnRemoved puts everything back. Otherwise players can't remove the modifier once they have it, unless the
    /// season file sets "canUndo" to true.
    /// </summary>
    bool CanUndo => false;

    /// <summary>Runs when the player removes the modifier.</summary>
    void OnRemoved(PmcData pmc, JsonObject settings) { }
}
