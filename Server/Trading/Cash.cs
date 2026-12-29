using SPTarkov.Server.Core.Models.Common;

namespace SeasonalCharacter.Server;

/// <summary>Roubles, dollars and euros. SPT's own list of money has GP coins too, which count as an item for trades here.</summary>
internal static class Cash
{
    public const string Roubles = "5449016a4bdc2d6f028b456f";
    public const string Dollars = "5696686a4bdc2da3298b456a";
    public const string Euros = "569668774bdc2da2298b4568";

    public static bool Is(string item) => item is Roubles or Dollars or Euros;
    public static bool Is(MongoId item) => Is(item.ToString());
}
