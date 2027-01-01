using System.Text.Json.Nodes;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace SeasonalCharacter.Server;

/// <summary>Reads the mail of modifiers, and keeps the mail of different modifiers apart.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class SeasonMail(SeasonData data, TemplateTable templates)
{
    /// <summary>By mail template ID: the modifier it belongs to.</summary>
    private readonly Dictionary<string, string> _modifierOf = [];

    /// <param name="Id">The mail template ID.</param>
    /// <param name="Note">The ID under which a character notes when it was sent.</param>
    public readonly record struct Letter(string Id, string Note);

    /// <summary>Notes which modifier has a mail template, unless another one has it already.</summary>
    public void Claim(string letterId, string modifierId) => _modifierOf.TryAdd(letterId, modifierId);

    public static string TextKeyOf(string modifierId) => $"{modifierId} mail";

    public void Store(Letter letter, Mail mail, string modifierId)
    {
        data.Mail[letter.Id] = mail with { Note = letter.Note, TextKey = TextKeyOf(modifierId) };
        Claim(letter.Id, modifierId);
    }

    /// <summary>Mail is found by its ID. A modifier with its own mail can't use one that belongs to another modifier, or both would send the same.</summary>
    /// <param name="given">The game's ID for the modifier, which differs from its own if an older season has it too.</param>
    public Letter AddressLetter(JsonObject effect, string modifierId, string given)
    {
        var asked = effect["mailTemplateId"]?.GetValue<string>();
        var id = asked ?? modifierId;
        if (_modifierOf.GetValueOrDefault(id, modifierId) != modifierId) id = SeasonChoice.MakeId($"{modifierId}/{id}");
        effect["mailTemplateId"] = id;
        // Versions of a modifier with the same ID in their files count as one for when it was sent, so that changing to another season's doesn't send more.
        return new(id, given == modifierId ? id : asked ?? given);
    }

    public Mail Read(JsonObject mail)
    {
        var items = new Dictionary<string, int>();
        foreach (var (template, count) in mail["items"] as JsonObject ?? [])
        {
            // "ifMissing" names what to send if this one isn't in the player's version of the game.
            var sent = Exists(template) ? template : mail["ifMissing"]?[template]?.GetValue<string>() ?? template;
            if (!Exists(sent)) throw new SeasonMistake($"its mail has an item ID that doesn't exist: {sent}");
            items[sent] = Math.Max(1, count!.GetValue<int>());
        }
        return new Mail(mail["text"]?.GetValue<string>() ?? "", items, mail["once"]?.GetValue<bool>() ?? false);
    }

    // Stricter than GameLookup.HasItem, which also takes capital letters.
    private bool Exists(string itemId) => ModifierIds.IsGameId(itemId) && templates.Items.ContainsKey(new MongoId(itemId));
}
