# Seasonal Character

Play your SPT character with Tarkov's seasonal modifiers. When you create a character you choose a season, or mix several, and then get the game's own Common Modifiers and Personal Modifiers pages, with the original artwork, points and rules. Your choices then apply to that character.

## What you get

- **A Choose a Season page.** Play one season as it was, mix several, or play without one. If a modifier has different values in two seasons, you choose which one you want.
- **30+ personal modifiers from Season 1 (Kord Breach).** Take drawbacks to earn points and spend them on benefits. For example, Hemophilia (+2) and Incompetent (+10) pay for Kappa Protocol (-12).
- **The season's common modifiers, each optional.** No Insurance, Handyman, Seasoned PMCs, Armor Shortage, Black Division and No FiR for Hideout. Click one on the Common Modifiers page to switch it off for that character. Seasons and add-ons can make some of theirs always on.
- **Black Division, like in the season.** Squads of four can be on Woods, Shoreline, Streets and Ground Zero (level 21+), and they replace the Raiders in The Lab. How often and where is up to you.
- **The season's trades.** 44 offers for what Black Division carries: dogtags, encryption keys, SSDs and laptops buy weapons, armor, ammo packs, cases and more.
- **Four season achievements** for your character's modifiers: Believer, Don't Need Any Help, I Had a Plan and Genetic Lottery.
- **The Modifiers tab** in Character > Skills, showing what your character has.
- **An optional Edit button** on that tab, to change the modifiers of a character you already have. Off by default.
- **Everything can be changed.** Hide, rebalance or force any built-in modifier in one JSON file. Updates keep your changes.
- **Your own modifiers.** Add more with a JSON file, including your own names, pictures, points and conflicts. They can be used with every season.
- **Your own seasons.** A JSON file can also be a complete season with its own card, logo and rules.
- **New kinds of effects, for modders.** An add-on mod can bring its own code for effects the game doesn't have.

## Requirements

- SPT 5.0.x
- No other mods needed

## Install

1. Close the game and the SPT server.
2. Open the zip and drag the `BepInEx` and `SPT_Runtime` folders into your SPT folder (the one with `EscapeFromTarkov.exe`).
3. Start the server. It should say `[Seasonal Character] ready`.
4. Start the game with a new profile, choose **PvE Zone** and create your character. The PvP Season card stays locked, which is normal. The season and modifier pages come after choosing your appearance.

Characters you already have keep working and stay as they are. To give them modifiers, turn on `Allow editing` (see Settings).

Updating from 1.2.0: install it over the old version. Changes you made in the season files are kept, from this version on (see Settings). Characters you already have count as Kord Breach characters and keep what they have. Files with your own modifiers keep working and can be used with every season.

Updating from 1.1.0: install it over the old version. Characters with Black Division get the trades by themselves, and characters who already meet an achievement's rules earn it the next time you reach the main menu.

Updating from 1.0.0: install it over the old version. The first time the server starts, characters you made with 1.0.0 get Black Division and Armor Shortage, which should have been in it from the start. If you don't want them, open `SPT_Runtime/user/mods/SeasonalCharacter/seasons/Kord Breach.json`, set `addToExisting` to `false` at both (or only one) and restart the server and the game. They're then taken off those characters again, and later updates won't bring them back. Characters without any modifiers stay as they are.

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
| `addToExisting` | Common modifiers only. `true` gives it once to characters that have modifiers, but were made before this one was there. `false` takes it off those again. |
| `required` | Common modifiers only. `true` means it's always on: it can't be switched off for a new character, or removed later. The card says "Always on" and has no checkbox. None of the built-in ones have it, so add `"required": true` to the ones you want to force. |
| `mail` | What Street Tax and Kappa Protocol send. |

Lucky and Unlucky are off in that file, because they have no effect in SPT's data.

**Armor Shortage.** Traders don't sell 64 of their armor offers: plates, helmets, face shields, body armor and plate carriers. They're the ones Kord Breach's traders were missing in tarkov.dev's data of the season. You can still find them in raid or buy them from other sellers on the flea market. The list is in the same file with each item's name next to it; delete a line to keep that offer, or set `enabled` to `false` to turn all of it off.

**Black Division.** Its `effects` in the same file have a chance for each map. It's 38%, like in most of the season; the last weeks had 100%. You can add other maps the same way (`HOW-TO.md` lists them). The Lab is the line with `swap_spawns`: delete it to keep the Raiders. Tasks that ask for Raiders count Black Division too while that line is there.

**Trades.** They belong to Black Division, so a character without that modifier doesn't have them. You need the trader's usual loyalty level, and they aren't listed on the flea market. Each one is a line or block in the same file: delete the ones you don't want, or change the price.

**Achievements.** All four need level 30 and at least one modifier. Believer needs nothing else, Don't Need Any Help means no benefits, I Had a Plan means 10 drawbacks without counting Underdog, and Genetic Lottery means Hemophilia, Osteoporosis, Polydipsia, Allergic and Third Leg together. The rules are at `achievements` in the same file. The season's two achievements for tasks aren't in, because those tasks aren't in SPT.

**With other spawn mods.** They have the last word. The squads are normal spawns in the map data, so a spawn mod can change or remove them. If it adds the season's Black Division to a map itself, this mod leaves that map to it. In The Lab only the kind of bot changes, not the chances, places or times. To leave Black Division to another mod completely, set its `enabled` to `false`.

**Updating keeps your changes.** After an update, the server adds what's new to `Kord Breach.json` and leaves everything you changed, added or deleted the way you had it. The server window lists what it kept, and your file from before is next to it as `Kord Breach.json.old`. If the update changed the same setting as you, yours counts. To get the original back, delete `Kord Breach.json` and restart the server. This also works for changes you made in 1.2.0 or older, as long as you install over the old version instead of deleting it first.

## Adding modifiers and seasons

Copy `seasons/Example.json`, set `"enabled": true` and restart the server and the game. For a complete season with its own card and logo, copy `seasons/Example Season.json` instead. `seasons/HOW-TO.md` lists every effect and setting. If something in your file is wrong, only that modifier is left out and the server window tells you why.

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
