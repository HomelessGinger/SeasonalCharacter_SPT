using System.Text.Json.Nodes;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Seasons;
using SPTarkov.Server.Core.Utils;

namespace SeasonalCharacter.Server;

/// <summary>Turns one modifier of a season file into one of the game's, and stores what the game has no place for.</summary>
[Injectable(InjectionType.Singleton)]
public sealed class ModifierReader(
    SeasonData data, ModifierIds ids, EffectChecks checks, SeasonMail mail, SeasonPictures pictures, SeasonTexts texts, SeasonLinks links,
    JsonUtil json, ISptLogger<SeasonFiles> logger)
{
    /// <summary>What this mod adds to the game's format.</summary>
    /// <param name="Conflicts">IDs or names, also the ones from the game's own list.</param>
    /// <param name="Needs">The ID or name of the modifier it can't be on without.</param>
    private sealed record Extras(string? Name, string? Description, string? Image, string? SeasonImage, bool? CanUndo, bool? AddToExisting,
        bool Required, JsonObject? Mail, string? SameAs, List<string> Conflicts, string? Needs);

    /// <param name="type">"common" or "personal".</param>
    /// <param name="codeEffects">IDs of the effects that are done by code, this mod's or an add-on's.</param>
    public SeasonalPerk Read(JsonObject source, string type, SeasonFile file, HashSet<string> codeEffects)
    {
        var id = ids.IdOf(source, file);
        var given = source["id"]?.GetValue<string>() is { } sourceId && ModifierIds.IsGameId(sourceId) ? sourceId : id;
        var modifier = source.DeepClone().AsObject();
        var extras = TakeExtras(modifier, type);
        modifier["id"] = id;
        modifier["type"] = type;

        // Before the effects are changed below, since it's for comparing what the files say.
        var value = new JsonArray(modifier["points"]?.DeepClone(), modifier["effects"]?.DeepClone(), extras.Mail?.DeepClone())
            .ToJsonString();

        if (modifier["effects"] is not JsonArray effects) throw new SeasonMistake("it has no \"effects\" list.");
        var (usedCodeEffects, letters) = ReadEffects(effects, id, given, extras, file.Season, codeEffects);

        var imageUrl = modifier["imageUrl"]?.GetValue<string>();
        if (imageUrl is null && extras.Image is null) imageUrl = (data.Find(id) ?? data.Find(given))?.ImageUrl;
        modifier["imageUrl"] = "";
        var sentMail = extras.Mail is null ? null : mail.Read(extras.Mail);
        var perk = json.Deserialize<SeasonalPerk>(modifier.ToJsonString())
            ?? throw new SeasonMistake("the game's format wasn't recognised");
        var allergies = CombineAllergies(perk);

        // Nothing is stored before this, so that a mistake can't leave half of it in effect.
        perk.ImageUrl = PictureFor(id, extras, imageUrl);
        if (sentMail is not null)
        {
            foreach (var letter in letters) mail.Store(letter, sentMail, id);
        }
        StoreSettings(id, extras, allergies, usedCodeEffects);
        StoreTexts(id, given, extras);
        data.Seasons.Values[id] = value;
        links.Add(id, new(given, extras.SameAs, extras.Conflicts, extras.Needs, file.Season));
        return perk;
    }

    /// <summary>Takes out what the game doesn't know, and checks it and the points.</summary>
    private static Extras TakeExtras(JsonObject modifier, string type)
    {
        var name = TakeText("name");
        var description = TakeText("description");
        var image = TakeText("image");
        var seasonImage = TakeText("seasonImage");
        modifier.Remove("enabled");

        if (type == "common") modifier["points"] = null;
        else if (modifier["points"] is not JsonValue value || !value.TryGetValue<int>(out var points) || points == 0)
            throw new SeasonMistake("it needs \"points\": above 0 for a drawback, below 0 for a benefit.");

        var canUndo = TakeFlag("canUndo");
        var addToExisting = TakeFlag("addToExisting");
        if (addToExisting is not null && type != "common") throw new SeasonMistake("\"addToExisting\" only works for common modifiers.");
        var required = TakeFlag("required") == true;
        if (required && type != "common") throw new SeasonMistake("\"required\" only works for common modifiers.");

        var needs = TakeText("needs");
        if (needs is not null && type != "common") throw new SeasonMistake("\"needs\" only works for common modifiers.");
        if (needs is not null && required) throw new SeasonMistake("\"needs\" and \"required\" don't go together.");

        var mail = Take("mail") as JsonObject;
        var conflicts = TakeList("conflictsWith");
        var sameAs = TakeText("sameAs");
        conflicts.AddRange(TakeList("mutuallyExclusiveSeasonalPerkIds"));
        modifier["mutuallyExclusiveSeasonalPerkIds"] = new JsonArray(); // SeasonLinks fills it when all files are read

        return new Extras(name, description, image, seasonImage, canUndo, addToExisting, required, mail, sameAs, conflicts, needs);

        JsonNode? Take(string key)
        {
            var node = modifier[key];
            modifier.Remove(key);
            return node;
        }
        string? TakeText(string key) => Take(key)?.GetValue<string>();
        bool? TakeFlag(string key) => Take(key)?.GetValue<bool>();
        List<string> TakeList(string key) => (Take(key) as JsonArray ?? []).Select(x => x!.GetValue<string>()).ToList();
    }

    /// <summary>
    /// Checks the effects and puts placeholders where the game can't read one. Returns the ones that are done by code, and the
    /// letters that get the modifier's own mail.
    /// </summary>
    private (List<JsonObject> CodeEffects, List<SeasonMail.Letter> Letters) ReadEffects(
        JsonArray effects, string id, string given, Extras extras, string season, HashSet<string> codeEffects)
    {
        var usedCodeEffects = new List<JsonObject>();
        var letters = new List<SeasonMail.Letter>();
        for (var i = 0; i < effects.Count; i++)
        {
            var effect = effects[i] as JsonObject ?? throw new SeasonMistake("an effect isn't a { } block");
            var effectId = effect["effectId"]?.GetValue<string>();
            if (effectId is not null && codeEffects.Contains(effectId))
            {
                if (PrepareCodeEffect(effectId, effect, extras.Name ?? id, season)) usedCodeEffects.Add(effect);
                effects[i] = new JsonObject { ["effectId"] = effectId == Market.Id ? Market.Closed : "stub" };
                continue;
            }

            EffectChecks.CheckGameEffect(effectId, effect);
            if (effectId != "scheduled_mail") continue;
            if (extras.Mail is not null) letters.Add(mail.AddressLetter(effect, id, given));
            else CheckKnownMail(effect);
            effect["periodUnixSeconds"] ??= 604800; // a week
        }
        return (usedCodeEffects, letters);
    }

    /// <summary>
    /// Checks an effect that's done by code, and returns whether to use it. Some come in long lists, so a slip in one of those
    /// shouldn't take the whole modifier with it: they're left out with a warning.
    /// </summary>
    private bool PrepareCodeEffect(string effectId, JsonObject effect, string modifierName, string season)
    {
        var isListed = effectId is Trades.Id or BotLoot.Id;
        string? problem;
        try
        {
            LowercaseIds(effect);
            problem = checks.ProblemOfCodeEffect(effectId, effect);
        }
        catch (Exception e) when (isListed) { problem = SeasonMistake.Explain(e); }

        if (problem is null) return true;
        if (!isListed) throw new SeasonMistake(problem);
        logger.Warning($"[Seasonal Character] {season}: one \"{effectId}\" of \"{modifierName}\" was left out: {problem}");
        return false;
    }

    /// <summary>SPT accepts IDs in capitals but writes its own in small letters, and the effects compare them as text.</summary>
    private static void LowercaseIds(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject block:
                foreach (var (_, value) in block.ToList()) LowercaseIds(value);
                break;
            case JsonArray list:
                foreach (var value in list.ToList()) LowercaseIds(value);
                break;
            case JsonValue value when value.TryGetValue<string>(out var text) && MongoId.IsValidMongoId(text):
                value.ReplaceWith(text.ToLowerInvariant());
                break;
        }
    }

    private void CheckKnownMail(JsonObject effect)
    {
        if (effect["mailTemplateId"]?.GetValue<string>() is not { } template || !data.Mail.ContainsKey(template))
            throw new SeasonMistake("it sends mail, but doesn't say what's in it. Add a \"mail\" block.");
    }

    /// <summary>
    /// The game knows one list of allergens for each modifier. More effects are more draws for that list, or it would do everything
    /// once for each. Returns all draws if there are several, and leaves one of them in the modifier.
    /// </summary>
    private static List<SeasonalPerkEffect> CombineAllergies(SeasonalPerk perk)
    {
        var draws = perk.Effects.Where(e => e.EffectId == "allergy").ToList();
        if (draws.Count <= 1) return [];

        // The game ignores drawn items that its one filter doesn't name, so that filter names everything any of the draws can give.
        var first = draws[0];
        var everything = new SeasonalPerkItemFilter { Include = [.. draws.SelectMany(e => e.ItemFilter?.Include ?? [])], Exclude = [] };
        var combined = first with { ItemFilter = everything };
        perk.Effects = [.. perk.Effects.Where(e => e.EffectId != "allergy" || e == first).Select(e => e == first ? combined : e)];
        return draws;
    }

    /// <summary>The game's own picture from a later season wins, but it's only there with SPT's Season Backport.</summary>
    private string PictureFor(string id, Extras extras, string? imageUrl) =>
        extras.SeasonImage is { } seasonImage && pictures.IsInSpt(seasonImage) ? seasonImage : pictures.Find(extras.Image, imageUrl, id);

    /// <summary>This modifier may replace one with the same ID, so what that one had goes first.</summary>
    private void StoreSettings(string id, Extras extras, List<SeasonalPerkEffect> allergies, List<JsonObject> codeEffects)
    {
        data.CanUndo.Remove(id);
        data.AddToExisting.Remove(id);
        data.Required.Remove(id);
        data.Allergens.Remove(id);
        data.CodeEffects.Remove(id);

        if (extras.CanUndo is { } canUndo) data.CanUndo[id] = canUndo;
        if (extras.AddToExisting is { } addToExisting) data.AddToExisting[id] = addToExisting;
        if (extras.Required) data.Required.Add(id);
        if (allergies.Count > 0) data.Allergens[id] = allergies;
        if (codeEffects.Count > 0) data.CodeEffects[id] = codeEffects;
    }

    private void StoreTexts(string id, string given, Extras extras)
    {
        if (extras.Name is not null) texts.Set($"{id} name", extras.Name);
        if (extras.Description is not null) texts.Set($"{id} description", extras.Description);
        if (extras.Mail?["text"]?.GetValue<string>() is { } letter) texts.Set(SeasonMail.TextKeyOf(id), letter);

        // The name can also come from the file's "text".
        if (texts.Find($"{id} name") is { } name) data.Names[id] = name;
        else if (given != id && data.Names.TryGetValue(given, out var gameName)) data.Names[id] = gameName;
    }
}
