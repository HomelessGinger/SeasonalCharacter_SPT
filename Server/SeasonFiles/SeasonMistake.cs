namespace SeasonalCharacter.Server;

/// <summary>A mistake in a season file, with a message that tells the player what to fix.</summary>
internal sealed class SeasonMistake(string message) : Exception(message)
{
    /// <summary>For the server window. Not every mistake in a file comes with a message that helps to find it.</summary>
    public static string Explain(Exception e) => e switch
    {
        NullReferenceException or ArgumentNullException => "there's a null where a value belongs.",
        InvalidOperationException or FormatException => $"a value is of the wrong kind, such as text where a number belongs. {e.Message}",
        _ => e.Message,
    };
}
