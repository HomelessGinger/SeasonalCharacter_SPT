using SPTarkov.Server.Core.Models.Eft.Common;

namespace SeasonalCharacter.Server;

/// <summary>
/// SPT asks for the flea market's level, and counts its offers, without saying who it's for. The places that ask say so here first,
/// on the same thread.
/// </summary>
internal static class MarketVisitor
{
    [ThreadStatic] public static PmcData? Now;
}
