# Seasonal Character

Play your SPT character with Tarkov's seasonal modifiers. When you create a character you get the game's own Common Modifiers and Personal Modifiers pages, with the original artwork, points and rules, and your choices then apply to that character.

## What you get

- **30+ personal modifiers from Season 1 (Kord Breach).** Take drawbacks to earn points and spend them on benefits. For example, Hemophilia (+2) and Incompetent (+10) pay for Kappa Protocol (-12).
- **The season's common modifiers, each optional.** No Insurance, Handyman, Seasoned PMCs and No FiR for Hideout. Click one on the Common Modifiers page to switch it off for that character.
- **The Modifiers tab** in Character > Skills, showing what your character has.
- **Your own modifiers.** Add more with a JSON file, including your own names, pictures, points and conflicts. This is also how a future season can be brought over.
- **New kinds of effects, for modders.** An add-on mod can bring its own code for effects the game doesn't have.

> **Modders:** a modifier can also do something the game has no effect for, using your own code. [Examples/CodeEffects](Examples/CodeEffects) is a complete, working example with two modifiers, and [the guide](#effects-that-need-code) below explains how it works. Needs version 1.1.0 or newer.

## Installing

Needs SPT 5.0.x and no other mods.

1. Close the game and the SPT server.
2. Download the zip from [Releases](https://github.com/HomelessGinger/SeasonalCharacter_SPT/releases) and drag its `BepInEx` and `SPT_Runtime` folders into your SPT folder (the one with `EscapeFromTarkov.exe`).
3. Start the server. It should say `[Seasonal Character] ready`.
4. Start the game with a new profile, choose **PvE Zone** and create your character. The PvP Season card stays locked, which is normal. The modifier pages come after choosing your appearance.

**Modifiers can only be chosen while creating a character.** Characters you already have keep working and stay as they are, with an empty Modifiers tab.

To uninstall, close the game and server, then delete `BepInEx/plugins/SeasonalCharacter` and `SPT_Runtime/user/mods/SeasonalCharacter`. Your characters still load. Season 1 modifiers saved on a character can stay partly active, because the game itself supports them.

## Settings

`SPT_Runtime/user/mods/SeasonalCharacter/config.json`. Restart the server after changing it.

| Setting | Default | What it does |
|---|---|---|
| `builtInSeason` | `true` | Offers the Season 1 modifiers. `false` leaves only the ones you added. |
| `commonModifiers` | all `true` | Set one to `false` to remove it completely. |
| `hideModifiersWithNoEffect` | `true` | Hides Lucky, Unlucky, Armor Shortage and Black Division, which have no effect in SPT's data. |
| `streetTaxRoubles` | `100000` | Weekly payment from Street Tax. The real amount isn't in the game files, so this is a guess. |

## Good to know

- Choices can't be changed after the character is created.
- Mods that change insurance have nothing to work with on a character that has No Insurance. Switch it off during creation if you use one.
- Fika hasn't been tested.
- Almost every modifier has been checked in the game. If one doesn't do what its card says, please report it.
- The mod makes no internet connections. It only talks to your own SPT server.

## Making your own modifiers

There are two ways. Start with the first, and only write code if the game has no effect for what you want.

| | You need | You can |
|---|---|---|
| [JSON only](#json-only) | A text editor | Combine and adjust the effects the game already has |
| [JSON and code](#effects-that-need-code) | The .NET 10 SDK and some C# | Do anything a mod can do |

### JSON only

1. Go to `SPT_Runtime/user/mods/SeasonalCharacter/seasons`.
2. Copy `Example.json`, rename the copy and open it in a text editor.
3. Set `"enabled": true` and give your season a name.
4. Change the modifiers, or add your own. This one is complete:

   ```json
   {
     "season": "My modifiers",
     "personal": [
       {
         "name": "Glass Bones",
         "description": "• Limb fracture chance is increased by 60%\n• Falling from heights deals 50% more damage",
         "points": 5,
         "conflictsWith": ["Sturdy Bones", "Osteoporosis"],
         "effects": [
           { "effectId": "fracture_chance_multiplicator", "multiplicator": 1.6 },
           { "effectId": "fall_damage_multiplicator", "multiplicator": 1.5 }
         ]
       }
     ]
   }
   ```

   - `points` above 0 is a drawback that gives points. Below 0 is a benefit that costs them.
   - To give it a picture, put a PNG in a folder called `images` inside `seasons` and add `"image": "my-picture.png"`.
   - Modifiers under `"common"` instead of `"personal"` go to every new character, and players can switch them off during creation.
5. Restart the server and create a new character.

If something is wrong, only that modifier is left out, and the server window says which one and why.

[HOW-TO.md](Server/seasons/HOW-TO.md) lists every effect and setting, and explains how to bring over a whole new season. It's also in the `seasons` folder of your install.

### Effects that need code

Your season file describes the modifier as usual, and a small add-on mod of yours does the effect.

**1. List the new effect in your season file.** Every effect the game doesn't have goes under `codeEffects`. It can hold any settings you like:

```json
{
  "season": "Code Example",
  "codeEffects": ["example_stamina_on_kill"],
  "personal": [
    {
      "name": "Adrenaline",
      "description": "• Each kill restores 40% of your arm and leg stamina",
      "points": -3,
      "effects": [ { "effectId": "example_stamina_on_kill", "percent": 40 } ]
    }
  ]
}
```

**2. Write the code.** Where it goes depends on when the effect happens:

- **In the game, such as during raids:** a BepInEx plugin. Register the effect when your plugin loads, then use `CustomEffects.Of` wherever you need to know whether a character has it:

  ```csharp
  // In your plugin's Load
  CustomEffects.Register("example_stamina_on_kill");

  // In your own Harmony patch. Gives the settings from the season file, or nothing if the character doesn't have the effect.
  foreach (JsonObject settings in CustomEffects.Of(player.Profile, "example_stamina_on_kill"))
  {
      var percent = settings["percent"]!.GetValue<float>();
  }
  ```

  `Register` also takes a method to run at the start of each raid: `(Player player, JsonObject settings) => { ... }`.

- **Once, when the character is created:** a server mod with a class that implements `ICreationEffect`:

  ```csharp
  [Injectable]
  public sealed class BadReputation : ICreationEffect
  {
      public string EffectId => "example_trader_standing";
      public void OnCreate(PmcData pmc, JsonObject settings) { /* change the new character here */ }
  }
  ```

- **On the server at other times:** use `SeasonData.CodeEffectsOf` in your server mod to find out whether a character has the effect, and add its ID to `SeasonData.Handled`.

**3. Give players the season file and the add-on together.** Without the add-on, the modifier can still be picked but that effect does nothing. `BepInEx/LogOutput.log` then says which add-on is missing.

[Examples/CodeEffects](Examples/CodeEffects) has all of this ready to build and copy, with one effect in the game and one on the server.

## Help and bug reports

Open an [issue](https://github.com/HomelessGinger/SeasonalCharacter_SPT/issues) with your SPT version, your other mods, `BepInEx/LogOutput.log` and the text from the server window.

## Building

You need the .NET 10 SDK and an SPT 5.0 install that has been started at least once (BepInEx creates `BepInEx/interop` on the first start).

```
dotnet build Client -c Release -p:SptRoot="C:\SPT"
dotnet build Server -c Release -p:SptRoot="C:\SPT"
python package.py
```

`package.py` writes `SeasonalCharacter-1.1.0.zip`.

Each release is built from the tag with its version. To compare your own build with it, add `-p:IncludeSourceRevisionInInformationalVersion=false` to both build commands. The client DLL then comes out identical. The server DLL differs only in a name that .NET generates from the folder it was built in.

- `Client`: BepInEx plugin. Opens the game's modifier pages and tab for a PvE character, and adds the switches to the Common Modifiers page.
- `Server`: SPT server mod. Checks and saves the choices, sends mail, and applies the effects the server is responsible for.

## Credits

The Season 1 modifier names, artwork and design belong to Battlestate Games. The mod uses what is already in your game and doesn't include any of their files. The code was written with AI assistance (Claude).

**Licence:** MIT
