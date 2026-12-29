using EFT;

namespace SeasonalCharacter;

/// <summary>Makes a session look like the PvP season for the moment in which a screen decides what to show.</summary>
internal static class SeasonView
{
    private static GameModeDescriptor? _changedMode;
    private static EGameMode _originalMode;

    public static void Begin(IClientSession? session)
    {
        End();
        var mode = session?.GameModeDescriptor;
        if (mode is null || mode.GameMode == EGameMode.PvpSeason) return;
        _changedMode = mode;
        _originalMode = mode.GameMode;
        mode._GameMode_k__BackingField = EGameMode.PvpSeason;
    }

    public static void End()
    {
        if (_changedMode is not null) _changedMode._GameMode_k__BackingField = _originalMode;
        _changedMode = null;
    }
}
