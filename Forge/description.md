# Seasonal Character

Play your SPT character with Tarkov's seasonal modifiers. When you create a character you get the game's own Common Modifiers and Personal Modifiers pages, with the original artwork, points and rules, and your choices then apply to that character.

## What you get

- **30+ personal modifiers from Season 1 (Kord Breach).** Take drawbacks to earn points and spend them on benefits. For example, Hemophilia (+2) and Incompetent (+10) pay for Kappa Protocol (-12).
- **The season's common modifiers, each optional.** No Insurance, Handyman, Seasoned PMCs and No FiR for Hideout. Click one on the Common Modifiers page to switch it off for that character.
- **The Modifiers tab** in Character > Skills, showing what your character has.
- **Your own modifiers.** Add more with a JSON file, including your own names, pictures, points and conflicts. This is also how a future season can be brought over.

## Requirements

- SPT 5.0.x
- No other mods needed

## Install

1. Close the game and the SPT server.
2. Open the zip and drag the `BepInEx` and `SPT_Runtime` folders into your SPT folder (the one with `EscapeFromTarkov.exe`).
3. Start the server. It should say `[Seasonal Character] ready`.
4. Start the game with a new profile, choose **PvE Zone** and create your character. The PvP Season card stays locked, which is normal. The modifier pages come after choosing your appearance.

**Modifiers can only be chosen while creating a character.** Characters you already have keep working and stay as they are, with an empty Modifiers tab.

## Settings

`SPT_Runtime/user/mods/SeasonalCharacter/config.json`. Restart the server after changing it.

| Setting | Default | What it does |
|---|---|---|
| `builtInSeason` | `true` | Offers the Season 1 modifiers. `false` leaves only the ones you added. |
| `commonModifiers` | all `true` | Set one to `false` to remove it completely. |
| `hideModifiersWithNoEffect` | `true` | Hides Lucky, Unlucky, Armor Shortage and Black Division, which have no effect in SPT's data. |
| `streetTaxRoubles` | `100000` | Weekly payment from Street Tax. The real amount isn't in the game files, so this is a guess. |

## Adding modifiers

Copy `seasons/Example.json`, set `"enabled": true` and restart the server. `seasons/HOW-TO.md` lists every effect and explains how to bring over a new season. If something in your file is wrong, only that modifier is left out and the server window tells you why.

Custom modifiers can combine and adjust the effects the game already has. A completely new kind of effect needs new code.

## Good to know

- Choices can't be changed after the character is created.
- Mods that change insurance have nothing to work with on a character that has No Insurance. Switch it off during creation if you use one.
- Fika hasn't been tested.
- The mod makes no internet connections.

## Uninstall

Close the game and server, then delete:

- `BepInEx/plugins/SeasonalCharacter`
- `SPT_Runtime/user/mods/SeasonalCharacter`

Your characters still load afterwards. Custom modifiers stop working. Season 1 modifiers saved on a character can stay partly active, because the game itself supports them.

## Credits

The Season 1 modifier names, artwork and design belong to Battlestate Games. The mod uses what is already in your game and doesn't include any of their files. The code was written with AI assistance (Claude) and tested in game.

**Licence:** MIT
