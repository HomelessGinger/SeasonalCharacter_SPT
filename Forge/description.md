# Seasonal Character

Play your SPT character with Tarkov's seasonal modifiers. When you create a character you get the game's own Common Modifiers and Personal Modifiers pages, with the original artwork, points and rules, and your choices then apply to that character.

## What you get

- **30+ personal modifiers from Season 1 (Kord Breach).** Take drawbacks to earn points and spend them on benefits. For example, Hemophilia (+2) and Incompetent (+10) pay for Kappa Protocol (-12).
- **The season's common modifiers, each optional.** No Insurance, Handyman, Seasoned PMCs and No FiR for Hideout. Click one on the Common Modifiers page to switch it off for that character.
- **The Modifiers tab** in Character > Skills, showing what your character has.
- **An optional Edit button** on that tab, to change the modifiers of a character you already have. Off by default.
- **Everything can be changed.** Hide or rebalance any built-in modifier in one JSON file.
- **Your own modifiers.** Add more with a JSON file, including your own names, pictures, points and conflicts. This is also how a future season can be brought over.
- **New kinds of effects, for modders.** An add-on mod can bring its own code for effects the game doesn't have.

## Requirements

- SPT 5.0.x
- No other mods needed

## Install

1. Close the game and the SPT server.
2. Open the zip and drag the `BepInEx` and `SPT_Runtime` folders into your SPT folder (the one with `EscapeFromTarkov.exe`).
3. Start the server. It should say `[Seasonal Character] ready`.
4. Start the game with a new profile, choose **PvE Zone** and create your character. The PvP Season card stays locked, which is normal. The modifier pages come after choosing your appearance.

Characters you already have keep working and stay as they are, with an empty Modifiers tab. To give them modifiers, turn on `Allow editing` (see Settings).

## Settings

**Changing modifiers later.** Off by default. In `BepInEx/config/com.homelessginger.seasonalcharacter.cfg` (made the first time you start the game), set `Allow editing = true`. An **Edit** button then appears in Character > Skills > Modifiers, for characters you already have. Turn it on if you're adding new modifiers and don't want to start over. It can mess up the balance of the game, since you could take a drawback for its points and drop it later.

**The modifiers themselves.** Every built-in modifier is in `SPT_Runtime/user/mods/SeasonalCharacter/seasons/Kord Breach.json`. Restart the server and the game after changing it.

| Setting | What it does |
|---|---|
| `enabled` | `false` hides the modifier. At the top of the file, it hides all of them. |
| `name`, `description`, `points` | What the card says, and what it gives or costs. |
| `effects` | What it does, with all its numbers. |
| `conflictsWith` | Modifiers that can't be combined with it. |
| `canUndo` | Whether the Edit button can remove it again. Only Kappa Protocol starts as `false`. |
| `mail` | What Street Tax and Kappa Protocol send. Street Tax's real amount isn't in the game files, so 100 000 roubles is a guess. |

Lucky, Unlucky, Armor Shortage and Black Division are off in that file, because they have no effect in SPT's data.

Updating the mod replaces `Kord Breach.json`. To keep a change, copy that modifier with its `id` into your own file in the same folder. Your version is then used instead.

## Adding modifiers

Copy `seasons/Example.json`, set `"enabled": true` and restart the server and the game. `seasons/HOW-TO.md` lists every effect and explains how to bring over a new season. If something in your file is wrong, only that modifier is left out and the server window tells you why.

With a JSON file alone, custom modifiers can combine and adjust the effects the game already has. A completely new kind of effect needs a small add-on mod with code. There's a [guide](https://github.com/HomelessGinger/SeasonalCharacter_SPT#making-your-own-modifiers) and a [working example](https://github.com/HomelessGinger/SeasonalCharacter_SPT/tree/main/Examples/CodeEffects) on GitHub.

## Good to know

- After adding a modifier or changing one in a file, restart both the server and the game. Your character is kept.
- With `Allow editing` on, changes only work outside raids and follow the same points and conflicts. Skill levels a modifier gave are taken back when you remove it. No FiR for Hideout needs a game restart to take effect.
- Mods that change insurance have nothing to work with on a character that has No Insurance. Switch it off during creation if you use one.
- Fika hasn't been tested.
- Almost every modifier has been checked in the game. If one doesn't do what its card says, please report it.
- The mod makes no internet connections. It only talks to your own SPT server.

## Uninstall

Close the game and server, then delete:

- `BepInEx/plugins/SeasonalCharacter`
- `SPT_Runtime/user/mods/SeasonalCharacter`

Your characters still load afterwards. Custom modifiers stop working. Season 1 modifiers saved on a character can stay partly active, because the game itself supports them.

## Help and bug reports

Post in the comments here or open an [issue on GitHub](https://github.com/HomelessGinger/SeasonalCharacter_SPT/issues). Include your SPT version, your other mods, `BepInEx/LogOutput.log` and the text from the server window.

## Credits

The Season 1 modifier names, artwork and design belong to Battlestate Games. The artwork comes from your own game. The mod only includes the modifiers' names, descriptions and numbers, so that you can edit them. The code was written with AI assistance (Claude).

**Licence:** MIT
