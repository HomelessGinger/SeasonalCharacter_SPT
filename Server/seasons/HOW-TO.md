# Adding modifiers

Put a `.json` file in this folder, then restart the server and the game. `Example.json` is a small working one: copy it and set `"enabled": true`.
A mistake in one modifier only leaves out that one. The server window says which and why.

There are two kinds of files:

- **Add-ons**, like `Example.json`. Their modifiers can be used with every season, and without one.
- **Seasons**, like `Example Season.json`. They have `"isSeason": true` and get their own card on the Choose a Season page. Their modifiers are only there for characters of that season.

## Changing the built-in ones

`Kord Breach.json` holds every modifier that comes with the game. Edit it directly. Updating the mod keeps what you changed, added or deleted, and adds what's new. Your file from before is then next to it as `Kord Breach.json.old`. The same goes for the two examples. You can also copy a modifier with its `id` into your own file and change it there. A few things to know:

- `"enabled": false` hides a modifier. At the top of the file it hides all of them. Characters that have a hidden modifier keep it, but its effect stops until it's back.
- Conflicts are written at both modifiers. To remove one, delete the name from both.
- If you change what a modifier does, change its `description` too. Text you leave as it is stays translated in other languages.
- To get the original back, delete the file and restart the server.
- If the file has a mistake in it and can't be read, the modifiers go back to how the game has them, including the ones that do nothing. It isn't updated until you fix it.

## Your own season

Copy `Example Season.json`, rename the copy, set `"enabled": true` and give it a name. These go at the top of the file:

| Part | Meaning |
|---|---|
| `season` | The name. It has to be different from every other season's. Changing it later makes it a new season, and characters of the old one lose its modifiers. |
| `isSeason` | `true` makes it a season. Without it the file is an add-on. |
| `logo` | File name of a PNG in `images`, on a transparent background. It keeps its shape and is shown up to 560×100 on the season's card, so a wide one works best. Without it you see the name. |
| `description` | One short line on the season's card. |
| `tag` | The short name on modifiers when seasons are mixed. Keep it to a few letters. |
| `number` | For the game's own seasons. The highest one is ticked when somebody creates a character. |

`common`, `personal`, `achievements` and `codeEffects` work like in any other file. In a season, `addToExisting` only reaches characters of that season.

### When a modifier is in more than one season

Players can mix seasons. A modifier with the same name (or `id`) in two of them is then one card:

- If everything about it is the same, it's a normal card.
- If the points or effects differ, the card has a button for each season, and a character can have only one of them.
- If it has another name in your season, add `"sameAs": "Hercules"` to it, with the name it has in the other one.
- Without a `description` or `image`, it gets those of the other season.

`conflictsWith` counts for every season's version of a modifier. Somebody who plays only your season always gets your values.

## Bringing over a new season

The files use the game's own format, so most of a season can be copied:

1. Copy the new season's `perks.json` (from a newer SPT, in `SPT_Data/database/season`) into this folder and rename it, for example to `Season 2.json`.
2. Copy its pictures into `images`. They keep their original names.
3. Names and descriptions live in the game's text file (`locales/global/en.json`). Copy those lines into a `"text"` block at the top of your file:
   `"text": { "69c3cd003ffdba4e68086bd7 name": "Hemophilia", "69c3cd003ffdba4e68086bd7 description": "• Bleeding chance is increased by 25%" }`
4. Add `"season": "Its name"`, `"isSeason": true` and `"number": 2` at the top of your file.

If the new season has an effect this version of the game doesn't know, modifiers using it are left out until an add-on does that effect. See "Effects that need code" below.

## Parts of a modifier

| Part | Meaning |
|---|---|
| `name`, `description` | What the game shows. Start each line of the description with `•`, and separate lines with `\n`. |
| `points` | Personal ones only. Above 0 is a drawback, below 0 a benefit. |
| `effects` | What it does. See below. |
| `enabled` | `false` hides it. |
| `canUndo` | Whether a player who turned on `Allow editing` can remove it from a character again. `false` makes it permanent. If you leave it out, a modifier can be removed unless it sends one-time mail or its add-on can't undo it. |
| `addToExisting` | Common ones only. `true` gives it, once, to characters that have modifiers but were made before this one was there. `false` takes it off those again, and they won't get it a second time. |
| `required` | Common ones only. `true` means it's always on: players can't switch it off while creating a character, or remove it later. If they mix seasons and another one has the same modifier, they can still pick that version. Characters that already exist only get it if you also set `addToExisting`. Needs Seasonal Character 1.3.0. |
| `conflictsWith` | Names or IDs of modifiers that can't be picked together with it. |
| `image` | File name in `images`. Existing ones are 272×272 white on transparent PNGs. |
| `mail` | For `scheduled_mail`: `text`, `items` (item ID and amount) and `"once": true` for a single delivery. |
| `id` | Optional. Using an existing modifier's ID replaces that modifier, except in a season, where it becomes that season's version. |
| `sameAs` | In a season: the name this modifier has in another season. See "Your own season" above. |

Without an `id`, one is made from the season and modifier name. Renaming either later removes the modifier from existing characters, so set an `id` if you plan to rename it.

## Effects

For a multiplier, 1 is normal, 1.25 is 25% more and 0.8 is 20% less.

| Effect | Needs |
|---|---|
| `bleeding_chance_multiplicator`, `fracture_chance_multiplicator`, `fall_damage_multiplicator` | `multiplicator` |
| `energy_drain_multiplicator`, `hydration_drain_multiplicator`, `sprint_speed_multiplicator` | `multiplicator` |
| `pmc_experience_multiplicator`, `craft_time_multiplicator` | `multiplicator` |
| `stamina_consumption_body_parts_multiplicator`, `stamina_restore_body_parts_multiplicator` | `bodyPartTypes` (`arms`, `legs`), `multiplicator` |
| `stamina_scale_body_parts` | `bodyPartTypes`, `intValue` (added to maximum stamina) |
| `bush_interaction_multiplicators` | `multiplicatorPrimary`, `multiplicatorSecondary` (noise and slowdown) |
| `skill_experience_multiplicator` | `skillIds`, `multiplicator` |
| `skill_level_preset`, `skill_max_level_cap` | `skillIds`, `intValue` (level) |
| `skill_not_growing` | `skillIds` |
| `trader_prices_by_trader_multiplicator` | `traderIds`, `tradeAction` (`buy`), `multiplicator`. For prices in money, at the trader and for their offers on the flea market. Trades for items stay the same |
| `item_resource_drain_multiplicator` | `itemFilter`, `multiplicator` |
| `key_durability_multiplicator` | `keyTypes` (`mechanical`), `multiplicator` |
| `pouch_item_filter_restrict` | `itemFilter` |
| `allergy` | `itemFilter`, `randomSlotCount`, `subEffects` |
| `scheduled_mail` | `periodUnixSeconds` (604800 is a week), plus a `mail` block |
| `insurance_disabled`, `flea_market_npc_only`, `fresh_wounds_until_raid_end` | nothing |
| `hideout_fir` | `"mode": "not_require"` |
| `extra_spawns` | `bot`, `maps` (a chance from 0 to 100 for each). Optional: `escorts` (how many others come along, such as `3`, or `"1,2,2"` to pick one of these), `zones`, `time` in seconds (leave it out to have them there from the start) |
| `set_spawns` | `bot`, `maps` (the exact chance from 0 to 100 for each, 0 means never), `otherMaps` (the chance on all other maps the bot is on, such as 0). One of the two is enough. Optional, for maps the bot isn't on normally: `escorts`, `zones` and `time`, like above |
| `swap_spawns` | `from`, `to` (kinds of bots), `maps` (a list) |
| `trader_shortage` | `traderId`, `offers` (a list, see below) |
| `trader_offers` | `traderId`, `offers` (a list, see below) |
| `bot_loot` | `bots` (a list), `items` (a chance from 0 to 100 for each item ID). Optional: `maps` (a list, leave it out for every map) |
| `stub` | nothing, and does nothing |

For the longer ones (`itemFilter`, `subEffects`), copy from a modifier in `Kord Breach.json`.

### Bots on maps

`extra_spawns`, `set_spawns` and `swap_spawns` only count in raids of characters with the modifier. This one makes Killa more likely on Interchange, and adds him to Customs:

`{ "effectId": "extra_spawns", "bot": "bossKilla", "maps": { "interchange": 50, "bigmap": 25 } }`

And with this one he's only on Factory:

`{ "effectId": "set_spawns", "bot": "bossKilla", "maps": { "factory4_day": 50, "factory4_night": 50 }, "otherMaps": 0 }`

- Maps: `bigmap` (Customs), `factory4_day`, `factory4_night`, `interchange`, `laboratory`, `lighthouse`, `rezervbase` (Reserve), `sandbox` (Ground Zero), `sandbox_high` (Ground Zero, level 21 and up), `shoreline`, `tarkovstreets`, `woods`.
- Bots: the names the game uses, with the same capitals. For example `bossKilla`, `bossTagilla`, `pmcBot` (Raiders), `exUsec` (Rogues), `pmcBotBlackDiv` (Black Division).
- `pmcBotBlackDivSeason` is the season's Black Division. The game only has places for them on Woods, Shoreline, Streets and Ground Zero (level 21 and up). On other maps you get the usual Black Division instead.
- `extra_spawns` comes on top of what the map already has. A squad gets its own roll. A boss who's already on the map only gets more likely, so there are never two of him: Killa is on Interchange 75% of the time, and an extra 50 makes that 87.5%.
- `set_spawns` replaces the chance the map has, and what `extra_spawns` or a spawn mod made of it. If a bot has several groups on a map, such as the Raiders, each group gets that chance. A boss on a new map brings his usual guards.
- It leaves spawns alone that belong to an event in the raid, such as Partisan or the bosses on Terminal and Icebreaker. `swap_spawns` comes after it: with Raiders at 0 in The Lab, there's nobody Black Division could replace.
- Some tasks need a boss on a certain map. They can't be done while he's never there.

### Offers a trader doesn't have

`trader_shortage` takes offers away from one trader, for characters with the modifier. Use one effect for each trader. This one stops Prapor from selling a plate for money at loyalty level 4:

`{ "effectId": "trader_shortage", "traderId": "54cb50c76803fa8b248b4571", "offers": [ { "item": "656f664200d62bcd2e024077", "pay": "cash", "level": 4 } ] }`

- Only `item` is needed. Leave out the rest to take away every offer of that item from the trader.
- `pay` is `"cash"` or `"barter"`, `level` is the loyalty level, and `plates` is `true` or `false` for armor that comes with or without plates in it.
- Every trader's ID is in Armor Shortage in `Kord Breach.json`, except Therapist (`54cb57776803fa99248b456e`) and Jaeger (`5c0647fdd443bc2504c2d371`). It doesn't work on Fence.
- Offers from other players on the flea market stay.

### Offers only this character gets

`trader_offers` gives one trader more offers, for characters with the modifier. This one has Prapor swap an encryption key for a pack of ammo at loyalty level 3:

`{ "effectId": "trader_offers", "traderId": "54cb50c76803fa8b248b4571", "offers": [ { "item": "5737292724597765e5728562", "level": 3, "cost": { "6a5f9cfcc409750b6e065592": 1 } } ] }`

- `cost` is a list of item IDs with how many of each. For money, use roubles (`5449016a4bdc2d6f028b456f`), dollars (`5696686a4bdc2da3298b456a`) or euros (`569668774bdc2da2298b4568`).
- `level` is the loyalty level, 1 if you leave it out.
- Weapons, helmets and armor come the way SPT has them by default. For another build, use `"preset"` with a preset's ID instead of `"item"`, or list the `parts` yourself, each with its own `parts` if it has any. Black Division in `Kord Breach.json` has examples.
- The stock doesn't run out, and the offers aren't on the flea market. It doesn't work on Fence.

### Extra loot on bots

`bot_loot` puts items in a bot's backpack, pockets or rig, on top of what it already has. If there's no room, the item is left out. This one gives a quarter of the Raiders on Reserve a graphics card:

`{ "effectId": "bot_loot", "bots": ["pmcBot"], "maps": ["rezervbase"], "items": { "57347ca924597744596b4e71": 25 } }`

A mistake in a `trader_offers` or `bot_loot` only leaves out that one effect, not the whole modifier.

## Achievements

A season file can also give achievements the game has but never awards in SPT. They go in a list called `"achievements"` next to `"common"` and `"personal"`:

`"achievements": [ { "id": "6a59f63cacaee8fa5d013981", "name": "Don't Need Any Help", "level": 30, "positiveAtMost": 0 } ]`

| Part | Meaning |
|---|---|
| `id` | The achievement's ID. It has to be one the game knows. |
| `name` | Only for the server window. |
| `level` | The level to reach. |
| `positiveAtMost`, `negativeAtLeast` | How many chosen benefits it may have, and how many drawbacks it needs. |
| `notCounting` | Modifiers that don't count for those two. |
| `modifiers` | Modifiers the character needs to have, all of them. |
| `enabled` | `false` turns it off. |

Only characters with at least one modifier can earn them. They're given at the main menu: when the game starts, after a raid, or within a minute.

## Effects that need code

A `.json` file can only use the effects in the list above. Anything else needs a small add-on mod that does the effect:

1. In your season file, list the new effect's ID under `"codeEffects"`, next to `"season"`. Then use it like any other effect. It can hold any settings you like:
   `"codeEffects": ["my_new_effect"]` and `"effects": [ { "effectId": "my_new_effect", "percent": 40 } ]`
2. Write the code. An effect that works in raids goes in a client plugin, and one that changes the character when it gets the modifier goes in a server mod.
3. Give players your season file and your add-on together. Without the add-on the modifier still shows up but that effect does nothing, and `BepInEx/LogOutput.log` says which add-on is missing. Put it in your zip's `SeasonalCharacter/defaults` folder: players get their own copy in `seasons` and keep their changes when you update (needs Seasonal Character 1.3.0).

A complete example with both kinds is at https://github.com/HomelessGinger/SeasonalCharacter_SPT/tree/main/Examples/CodeEffects
