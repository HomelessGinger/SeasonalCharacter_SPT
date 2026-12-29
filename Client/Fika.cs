using BepInEx.Unity.IL2CPP;

namespace SeasonalCharacter;

/// <summary>Co-op. The mod doesn't need it, but a few things have to be done in another way with it.</summary>
internal static class Fika
{
    public const string Id = "com.fika.core";

    public static bool Installed => IL2CPPChainloader.Instance.Plugins.ContainsKey(Id);
}
