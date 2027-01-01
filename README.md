# Seasonal Character

Play your SPT character with Tarkov's seasonal modifiers. When you create a character you choose a season, or mix several, and then get the game's own Common Modifiers and Personal Modifiers pages, with the original artwork, points and rules. Your choices then apply to that character. Season 1 comes with its questline: all 21 Kord Breach tasks.

## What you get

- **A Choose a Season page.** Play one season as it was, mix several, or play without one. It starts with none selected, and tells you what your choice means before you go on. If a modifier has different values in two seasons, you choose which one you want.
- **40+ personal modifiers from Season 2 (UNTAR Control).** With the numbers of the PvP season. New ones include Lockpicker, Advanced Hideout, Schizo, Deadline, Zero to Hero, Friend's Extract and Heavyweight.
- **30+ personal modifiers from Season 1 (Kord Breach).** Take drawbacks to earn points and spend them on benefits. For example, Hemophilia (+2) and Incompetent (+10) pay for Kappa Protocol (-12).
- **The season's common modifiers, each optional.** Kord Breach has No Insurance, Handyman, Seasoned PMCs, Armor Shortage, Black Division, Kord Breach Tasks and No FiR for Hideout. UNTAR Control has No Insurance, Smart PMCs, Supply Shortage and Peace Market. Click one on the Common Modifiers page to switch it off for that character. Seasons and add-ons can make some of theirs always on.
- **Season 1's questline.** All 21 Kord Breach tasks, from Prapor's Uninvited Guests to Lightkeeper's Historical Prospects, with their places on the maps, dialogues, rewards, the two crafts and the trader offers they open. The common modifier Kord Breach Tasks switches them on or off for a character.
- **Black Division, like in the season.** Squads of four can be on Woods, Shoreline, Streets and Ground Zero (level 21+), and they replace the Raiders in The Lab. How often and where is up to you.
- **The season's trades.** 44 offers for what Black Division carries: dogtags, encryption keys, SSDs and laptops buy weapons, armor, ammo packs, cases and more.
- **Six season achievements** for Kord Breach characters: Believer, Don't Need Any Help, I Had a Plan and Genetic Lottery for modifiers, Profit Over Principles and Among Strangers for tasks.
- **The Modifiers tab** in Character > Skills, showing what your character has.
- **An optional Edit button** on that tab, to change the modifiers and seasons of a character you already have. Off by default.
- **In your language.** The modifiers of both seasons, the Kord Breach tasks, and this mod's own screens, messages and letters are in all 20 languages of the game. What the game doesn't translate itself is machine-translated (see Languages under [Settings](#settings)). The names of the seasons and tasks, the settings in F12 and the logs are in English.
- **Everything can be changed.** Hide, rebalance or force any built-in modifier in one JSON file. Updates keep your changes.
- **A cheat, off by default.** Each season has a modifier called Free Points. It gives 10000 points and does nothing else, for every positive modifier without any negative ones. Set `"enabled": true` at it, at the end of the season's file.
- **Your own modifiers.** Add more with a JSON file, including your own names, pictures, points and conflicts. They can be used with every season.
- **Your own seasons.** A JSON file can also be a complete season with its own card, logo and rules.
- **New kinds of effects, for modders.** An add-on mod can bring its own code for effects the game doesn't have.

> **Modders:** a modifier can also do something the game has no effect for, using your own code. [Examples/CodeEffects](Examples/CodeEffects) is a complete, working example with two modifiers, and [the guide](#effects-that-need-code) below explains how it works.

## Installing

Needs SPT 5.0.1 or a later 5.0 version, and no other mods. On 5.0.0, update SPT first.

1. Close the game and the SPT server.
2. Download the zip from [Releases](https://github.com/HomelessGinger/SeasonalCharacter_SPT/releases) and drag its `BepInEx` and `SPT_Runtime` folders into your SPT folder (the one with `EscapeFromTarkov.exe`).
3. Start the server. It should say `[Seasonal Character] ready`.
4. Start the game with a new profile, choose **PvE Zone** and create your character. The PvP Season card stays locked, which is normal. The season and modifier pages come after choosing your appearance.

Characters you already have keep working and stay as they are. To give them modifiers, turn on `Allow editing` (see Settings). You can also give them another season there, or several. Characters with modifiers from before 1.3.0 count as Kord Breach.

Updating from 1.4.0 or 1.4.1: install it over the old version. New are the Season 1 questline, and translations for everything the mod shows. Kord Breach characters with Black Division get Kord Breach Tasks by themselves the first time the server starts, also without `Allow editing`. Those without Black Division stay as they are.

Updating from 1.3.0: install it over the old version. Your changes in the season files and your characters are kept. Characters you already have stay with their season; for UNTAR Control, create a new one.

Updating from 1.2.0: install it over the old version. Changes you made in the season files are kept (see Settings). Characters you already have count as Kord Breach characters and keep what they have. Files with your own modifiers keep working and can be used with every season.

Updating from 1.1.0: install it over the old version. Characters with Black Division get the trades by themselves, and characters who already meet an achievement's rules earn it the next time you reach the main menu.

Updating from 1.0.0: install it over the old version. The first time the server starts, characters you made with 1.0.0 get Black Division and Armor Shortage, which should have been in it from the start. If you don't want them, open `SPT_Runtime/user/mods/SeasonalCharacter/seasons/Kord Breach.json`, set `addToExisting` to `false` at both (or only one) and restart the server and the game. They're then taken off those characters again, and later updates won't bring them back. Characters without any modifiers stay as they are.

To uninstall, close the game and server, then delete `BepInEx/plugins/SeasonalCharacter` and `SPT_Runtime/user/mods/SeasonalCharacter`. Your characters still load. Season 1 modifiers saved on a character can stay partly active, because the game itself supports them.

### The season's own Schizo sounds (optional)

Schizo works without this, with sounds your game already has: steps, voices, shots and mortars. The season's whispers, threats and memories are only in live Tarkov. They're Battlestate's files, so they aren't in the download. If you have live Tarkov with the Season 2 update installed, you can copy them:

1. Close the game.
2. In your live Tarkov folder, open `EscapeFromTarkov_Data/StreamingAssets/Windows/assets/content/audio/prefabs/perks`.
3. Copy `schizophrenia.bundle` (about 39 MB) into `BepInEx/plugins/SeasonalCharacter` in your SPT folder, next to `SeasonalCharacter.dll`. Copy it, don't move it.

To check it, start a raid with a Schizo character. `BepInEx/LogOutput.log` then has a line with `phantom sounds` that ends in `the season's own`. To go back, delete the copy. If the whispers are gone after an update of this mod, copy the file again.

## Settings

**Changing modifiers later.** Off by default. In `BepInEx/config/com.homelessginger.seasonalcharacter.cfg` (made the first time you start the game), set `Allow editing = true`. An **Edit** button then appears in Character > Skills > Modifiers, for characters you already have. Turn it on if you're adding new modifiers and don't want to start over. It can mess up the balance of the game, since you could take a drawback for its points and drop it later.

**The modifiers themselves.** Every built-in modifier is in `Kord Breach.json` (Season 1) or `UNTAR Control.json` (Season 2) in `SPT_Runtime/user/mods/SeasonalCharacter/seasons`. Restart the server and the game after changing it.

| Setting | What it does |
|---|---|
| `enabled` | `false` hides the modifier. Use this to remove one: if you delete its block, the game's own version comes back. At the top of the file, it hides all of them. |
| `name`, `description`, `points` | What the card says, and what it gives or costs. |
| `effects` | What it does, with all its numbers. |
| `conflictsWith` | Modifiers that can't be combined with it. |
| `canUndo` | Whether the Edit button can remove it again. Kappa Protocol starts as `false`, and in Season 2 also Deadline, Zero to Hero, No Love from Fence, Advanced Hideout and Enhanced Secure Container. |
| `addToExisting` | Common modifiers only. `true` gives it once to characters that have modifiers, but were made before this one was there. `false` takes it off those again. |
| `required` | Common modifiers only. `true` means it's always on: it can't be switched off for a new character, or removed later. The card says "Always on" and has no checkbox. None of the built-in ones have it, so add `"required": true` to the ones you want to force. |
| `needs` | Common modifiers only. Another one it can't be on without. Kord Breach Tasks needs Black Division. |
| `mail` | What Street Tax and Kappa Protocol send. |

Lucky and Unlucky are off in that file, because they have no effect in SPT's data.

**Armor Shortage.** Traders don't sell 64 of their armor offers: plates, helmets, face shields, body armor and plate carriers. They're the ones Kord Breach's traders were missing in tarkov.dev's data of the season. You can still find them in raid or buy them from other sellers on the flea market. The list is in the same file with each item's name next to it; delete a line to keep that offer, or set `enabled` to `false` to turn all of it off.

**Black Division.** Its `effects` in the same file have a chance for each map. It's 38%, like in most of the season; the last weeks had 100%. You can add other maps the same way (`HOW-TO.md` lists them). The Lab is the line with `swap_spawns`: delete it to keep the Raiders. Tasks that ask for Raiders count Black Division too while that line is there.

**Peace Market.** In UNTAR Control the flea market starts closed, and in the season all players together had to collect fuel to open it. Here it's just you: take Peacekeeper's task "Reshaping the Market" and hand in 15 liters in full tanks. A metal fuel tank has 5 liters, an expeditionary one 3, and they don't have to be found in raid. Or wait 7 real days, as if the others had collected it; days count while you don't play too. You need the days if you haven't unlocked Peacekeeper yet. The card in the Modifiers tab shows how far you are. Once it's open, it follows the season's rules: other players' offers cost euros, there's no level 15 to reach, fees are 7%, and how many offers you can have depends on your rating. Single items don't need a level either, and class 5 armor that's banned from the flea market otherwise can be bought and sold: body armor, plate carriers, plates, helmets, face shields and masks. Everything else that's banned stays banned. With No Flea Market it stays closed. The 15 liters and 7 days are my own numbers, and which class 5 armor is allowed is my reading of the developers' announcement, because the season's list isn't out yet. Everything is at `flea_market_event` in `UNTAR Control.json`.

**Trades.** They belong to Black Division, so a character without that modifier doesn't have them. You need the trader's usual loyalty level, and they aren't listed on the flea market. Each one is a line or block in the same file: delete the ones you don't want, or change the price.

| You need | Who has it |
|---|---|
| BD dogtag (Ferrum), encryption keys | Every member of the season's squads. In The Lab, about 1 in 3 has the dogtag and 1 in 5 the keys. |
| KORD SSD, rugged laptop | The season's squads: 20% and 8% for each member. In The Lab 5% and 2%. |
| Briefcase with documents | The season's squads: 10% for each member |
| BD dogtag (Green) | Black Division squad leaders on Icebreaker and Terminal |
| BD dogtag (Red) | Wedge on Icebreaker |

Black Division dropped SSDs, laptops and briefcases in the season too, but I couldn't find how often, so those chances are a guess. So is the one for keys in The Lab. They're under `bot_loot`.

**Achievements.** They're for Kord Breach characters. The four for modifiers need level 30 and at least one modifier. Believer needs nothing else, Don't Need Any Help means no benefits, I Had a Plan means 10 drawbacks without counting Underdog, and Genetic Lottery means Hemophilia, Osteoporosis, Polydipsia, Allergic and Third Leg together. Profit Over Principles is for finishing Final Stretch or Consequences of Our Decisions, and Among Strangers for Historical Prospects. The rules are at `achievements` in the same file.

**Tasks.** Kord Breach characters with the common modifier Kord Breach Tasks get them. SPT has the places, items and dialogues, but not the tasks, so this mod adds them. They start with Uninvited Guests - Part 1 at 0.2 reputation with Prapor. Everything is at `tasks` in `Kord Breach.json`. Good to know:

- **On or off.** Kord Breach Tasks is on for new characters and needs Black Division, so switching that off switches the tasks off too. Black Division can be on without the tasks. If you switch the tasks off later with the Edit button, you can still finish the ones you've accepted, but no new ones come. Switch them on again and they go on where you were. Restart the game after either, because it only gets its list of tasks at the start.
- **The case from Shoreline.** Part 2 starts by itself the first time you get out with it. If you die with the case before the BTR Driver has it, you have to find it again. Leave it with the task items in your stash until you go to the Driver, on Woods, Streets or Lighthouse.
- **Therapist's letter.** For Unanswered Calls it comes with her message and goes to the task items in your stash. Move it to your character, in Character > Tasks, before you go to Ground Zero.
- **Fence or Mechanic.** Final Stretch and Consequences of Our Decisions exclude each other. Finishing one fails the other, and the story goes on either way.
- **Lightkeeper's tasks.** You take them and hand them in by talking to him. He gives you the reward right there, so bring some free space in your backpack. Without it the task can't be finished. Historical Prospects gives two Bitcoins and the game lets you take only one into a raid, so put them in your stash afterwards.
- **One raid.** Where a task says "In one raid", dying or leaving starts that part over. Going to another map by a transit still counts as the same raid.
- **Offers.** Five things SPT sells to everyone have to be opened with a task on a character with Kord Breach Tasks, like in the season. That includes characters you already have. Skier's QBZ-191 is new, for the price tarkov.dev has from the season.
- **My estimates.** Planting takes 10 seconds, and Fence waits 60 minutes before he offers What's in the Bag? (the wiki says one to two hours). Nothing says which tasks opened the two crafts, so they come with the tasks that need them.
- **Languages.** The tasks and modifiers are in every language the game has, in `seasons/translations`, with one file for each season and language. The mod's own buttons, messages and letters are in `Seasonal Character` there. Where the game has a translation of its own, that's used: for some of Lightkeeper's and the BTR Driver's lines, for most Season 1 modifiers in 12 languages, and for nearly all modifiers in Russian. The rest is machine-translated with the game's own names for places, skills and items, and no native speaker has read it yet. If something sounds wrong, change it in the file, and please [tell me](https://github.com/HomelessGinger/SeasonalCharacter_SPT/issues) so everyone gets it. The names of the tasks are the same in all languages. Updates keep what you changed. If you change a modifier's name or description in the season file, that's shown in every language instead of the translation. The top of `Kord Breach/en.json` explains the files.

**With other spawn mods.** They have the last word. The squads are normal spawns in the map data, so a spawn mod can change or remove them. If it adds the season's Black Division to a map itself, this mod leaves that map to it. In The Lab only the kind of bot changes, not the chances, places or times. To leave Black Division to another mod completely, set its `enabled` to `false`.

**Updating keeps your changes.** After an update, the server adds what's new to `Kord Breach.json` and leaves everything you changed, added or deleted the way you had it. If you changed anything, the server window lists what it kept, and your file from before is next to it as `Kord Breach.json.old`, or `.old2` and so on if there already is one. The order and the comments come from the new version. If the update changed the same setting as you, yours counts. To get the original back, delete `Kord Breach.json` and restart the server. This also works for changes you made in 1.2.0 or older, as long as you install over the old version instead of deleting it first.

## Good to know

- After adding a modifier or changing one in a file, restart both the server and the game. Your character is kept.
- With `Allow editing` on, the checkboxes at the top decide which seasons a character has. Tick one and its modifiers show up, with its common ones already on. Untick one and its modifiers go, or change to the other season's version. A season stays if the character has a modifier from it that can't be removed. Zero to Hero and Advanced Hideout are only for new characters.
- Changes only work outside raids and follow the same points and conflicts. Skill levels a modifier gave are taken back when you remove it. No FiR for Hideout needs a game restart to take effect, and so does the task of Peace Market.
- Mods that change insurance have nothing to work with on a character that has No Insurance. Switch it off during creation if you use one.
- SPT's Season Backport is optional. It brings Season 2's quests, items and trade offers, this mod brings the modifiers. With both, the modifiers have the season's own pictures, and Enhanced Secure Container is the real Epsilon X. You can add or remove it at any time.
- **Fika:** The Kord Breach tasks have been tested with Fika 3.0.0 and two players in the same raid. Every player does their own: both can destroy the same transmitters, take the case from Shoreline and plant TNT at the same places, whoever goes first. Not all 21 tasks have been played with two. The modifiers have only been tested quickly with Fika. Please let me know if any Fika issues arise and I will try to look into them.
- **Fika, host only:** Black Division is the only modifier that runs off the host: its squads, the ones replacing the Raiders in The Lab, and the extra loot they carry only depend on whether the host has it. If only a joining player has it, it does nothing in that raid. Its trades still belong to each player who has it. The same goes for modifiers you make with `extra_spawns`, `set_spawns`, `swap_spawns` or `bot_loot`. Everything else works for each player on their own. With a headless host, the player who starts the raid counts as the host. Headless was only tested in a few short raids and isn't officially supported.
- Almost every modifier has been checked in the game. If one doesn't do what its card says, please report it.
- The mod makes no internet connections. It only talks to your own SPT server.

## Making your own modifiers and seasons

There are two ways. Start with the first, and only write code if the game has no effect for what you want.

| | You need | You can |
|---|---|---|
| [JSON only](#json-only) | A text editor | Combine and adjust the effects the game already has |
| [JSON and code](#effects-that-need-code) | The .NET 10 SDK and some C# | Do anything a mod can do |

### JSON only

1. Go to `SPT_Runtime/user/mods/SeasonalCharacter/seasons`. The files are there once the server has started with the mod.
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
   - `"canUndo": false` makes it permanent: with `Allow editing` on, it can be added to a character but not removed. Use it for things that can't be put back, such as a one-time reward.
   - To give it a picture, put a PNG in a folder called `images` inside `seasons` and add `"image": "my-picture.png"`.
   - Modifiers under `"common"` instead of `"personal"` go to every new character, and players can switch them off during creation. To make one always on, add `"required": true` to it: then it can't be switched off, or removed later. Personal modifiers can't have it.
5. Restart the server and the game, then create a new character. To add it to one you already have, turn on [`Allow editing`](#settings).

If something is wrong, only that modifier is left out, and the server window says which one and why.

**A whole season** works the same way. Copy `Example Season.json` instead: with `"isSeason": true` the file gets its own card on the Choose a Season page, optionally with your own logo, and its modifiers are only for characters of that season.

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

- **Once, when a character gets the modifier:** a server mod with a class that implements `IModifierEffect`:

  ```csharp
  [Injectable]
  public sealed class BadReputation : IModifierEffect
  {
      public string EffectId => "example_trader_standing";
      public void OnAdded(PmcData pmc, JsonObject settings) { /* change the character here */ }

      // Optional. Without these two, the modifier can't be removed from a character again.
      public bool CanUndo => true;
      public void OnRemoved(PmcData pmc, JsonObject settings) { /* put everything back here */ }
  }
  ```

  If the season file says `canUndo`, that wins over the code. It's the player's own game, so they can always change it.

- **On the server at other times:** use `SeasonData.CodeEffectsOf` in your server mod to find out whether a character has the effect, and add its ID to `SeasonData.Handled`.

**3. Give players the season file and the add-on together.** Without the add-on, the modifier can still be picked but that effect does nothing. `BepInEx/LogOutput.log` then says which add-on is missing.

Put the season file in your zip's `SPT_Runtime/user/mods/SeasonalCharacter/defaults` folder (needs Seasonal Character 1.3.0). Players then get their own copy in `seasons`, and when you update your add-on, they keep what they changed in it. A file you put straight into `seasons` is replaced by every update. Pictures are the exception: they go into `seasons/images`. Keep the file's name the same in every version, and tell players to delete it from both `defaults` and `seasons` when they uninstall your add-on. If an earlier version of your add-on had the file in `seasons`, put it in both folders for one more version. Otherwise the old values count as your players' own changes.

[Examples/CodeEffects](Examples/CodeEffects) has all of this ready to build and copy, with one effect in the game and one on the server.

## Help and bug reports

Open an [issue](https://github.com/HomelessGinger/SeasonalCharacter_SPT/issues) with your SPT version, your other mods, `BepInEx/LogOutput.log` and the text from the server window.

## Building

You need the .NET 10 SDK and an SPT 5.0.1 install that has been started at least once (BepInEx creates `BepInEx/interop` on the first start).

```
dotnet build Client -c Release -p:SptRoot="C:\SPT"
dotnet build Server -c Release -p:SptRoot="C:\SPT"
python package.py
```

`package.py` writes `SeasonalCharacter-1.5.0.zip`.

Each release is built from the tag with its version. To compare your own build with it, add `-p:IncludeSourceRevisionInInformationalVersion=false` to both build commands. The client DLL then comes out identical. The server DLL differs only in a name that .NET generates from the folder it was built in.

- `Client`: BepInEx plugin. Opens the game's modifier pages and tab for a PvE character, adds the switches to the Common Modifiers page, and has the Edit button.
- `Server`: SPT server mod. Checks and saves the choices, sends mail, and applies the effects the server is responsible for.

## Credits

The Season 1 modifier names, artwork and design belong to Battlestate Games. The artwork comes from your own game. The mod only includes the modifiers' names, descriptions and numbers, so that you can edit them. The code was written with AI assistance (Claude).

**Licence:** MIT
