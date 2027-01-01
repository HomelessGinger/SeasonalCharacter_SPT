# Adding modifiers

Put a `.json` file in this folder, then restart the server and the game. `Example.json` is a small working one: copy it and set `"enabled": true`.
A mistake in one modifier only leaves out that one. The server window says which and why.

There are two kinds of files:

- **Add-ons**, like `Example.json`. Their modifiers can be used with every season, and without one.
- **Seasons**, like `Example Season.json`. They have `"isSeason": true` and get their own card on the Choose a Season page. Their modifiers are only there for characters of that season.

## Changing the built-in ones

`Kord Breach.json` (Season 1) and `UNTAR Control.json` (Season 2) hold every modifier that comes with the mod. What's said about `Kord Breach.json` here goes for both, unless it says otherwise. Edit them directly. Updating the mod keeps what you changed, added or deleted, and adds what's new. If you changed anything, your file from before is then next to it as `Kord Breach.json.old`, or `.old2` and so on if there already is one. The same goes for the two examples. You can also copy a modifier with its `id` into your own file and change it there. If several seasons have that modifier, this only changes the version of the oldest one. For another season's version, edit that season's file. A few things to know:

- To remove a modifier, set `"enabled": false` at it. If you delete its block in `Kord Breach.json` instead, the game's own version of it comes back.
- `"enabled": false` hides a modifier. At the top of the file it hides all of them. Characters that have a hidden modifier keep it, but its effect stops until it's back.
- Both seasons have a cheat that's off: `Free Points`, the last modifier in each file. It gives 10000 points and does nothing else, so you can take every positive modifier without any negative ones. Set `"enabled": true` at it in the seasons you want it for. For a season of your own, copy its block.
- Conflicts are written at both modifiers. To remove one, delete the name from both.
- If you change what a modifier does, change its `description` too. Text you leave as it is stays translated in other languages, its letter included, and what you change is shown to everyone the way you wrote it.
- To get the original back, delete the file and restart the server. The two examples don't come back by themselves: copy them from the `defaults` folder next to this one.
- Keep backups in another folder. A copy of `Kord Breach.json` in this one is only used while the original can't be read, and the server window says so.
- If the file has a mistake in it and can't be read, the modifiers of Kord Breach go back to how the game has them, including the ones that do nothing. For `UNTAR Control.json`, the season is gone until you fix it, because this version of the game doesn't have it. Neither file is updated in the meantime.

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

`common`, `personal`, `achievements`, `tasks` and `codeEffects` work like in any other file. In a season, `addToExisting` only reaches characters of that season.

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
| `required` | Common ones only. `true` means it's always on: players can't switch it off while creating a character, or remove it later. If they mix seasons and another one has the same modifier, they can still pick that version while creating the character. Characters that already exist only get it if you also set `addToExisting`, and not if they were made with it switched off. Needs Seasonal Character 1.3.0. |
| `needs` | Common ones only. The name or ID of another common modifier it can't be on without. Switching that one off switches this one off too, and switching either on brings the other along, though this one can be switched off again. If the other one has `"enabled": false`, this one is off as well. It doesn't go together with `required`. With `addToExisting`, only characters that have the other one get it. Needs Seasonal Character 1.5.0. |
| `conflictsWith` | Names or IDs of modifiers that can't be picked together with it. |
| `image` | File name in `images`. Existing ones are 272×272 white on transparent PNGs. |
| `seasonImage` | Optional: the address of a picture from another server mod, such as SPT's Season Backport. It's used while that mod is there, and `image` otherwise. To use your own picture either way, delete this part. |
| `mail` | For `scheduled_mail`: `text`, `items` (item ID and amount) and `"once": true` for a single delivery. Optional: `ifMissing`, such as `{ "ID of an item from a mod": "ID of what to send without it" }`. |
| `id` | Optional: 24 characters, only 0-9 and a-f in small letters, such as `5f0c1d2e3a4b5c6d7e8f9a0b`. Make up your own. Using an existing modifier's ID replaces that modifier, except in a season, where it becomes that season's version. |
| `sameAs` | In a season: the name this modifier has in another season. See "Your own season" above. |

Without an `id`, one is made from the season and modifier name. Renaming either later removes the modifier from existing characters, so set an `id` if you plan to rename it. Anything else than 24 of those characters counts as a name, and doesn't keep the modifier when the season is renamed.

## Effects

For a multiplier, 1 is normal, 1.25 is 25% more and 0.8 is 20% less. The game ignores a multiplier of exactly 0, so use `0.00001` for "never" or "nothing".

| Effect | Needs |
|---|---|
| `bleeding_chance_multiplicator`, `fracture_chance_multiplicator`, `fall_damage_multiplicator` | `multiplicator` |
| `energy_drain_multiplicator`, `hydration_drain_multiplicator`, `sprint_speed_multiplicator` | `multiplicator` |
| `pmc_experience_multiplicator`, `craft_time_multiplicator` | `multiplicator` |
| `stamina_consumption_body_parts_multiplicator`, `stamina_restore_body_parts_multiplicator` | `bodyPartTypes` (`arms`, `legs`), `multiplicator` |
| `stamina_scale_body_parts` | `bodyPartTypes`, `intValue` (added to maximum stamina) |
| `bush_interaction_multiplicators` | `multiplicatorPrimary`, `multiplicatorSecondary` (slowdown and noise) |
| `skill_experience_multiplicator` | `skillIds`, `multiplicator`. Optional: `"inRaidsOnly": true` leaves out what you learn outside of raids, such as crafting in the hideout |
| `skill_level_preset`, `skill_max_level_cap` | `skillIds`, `intValue` (level) |
| `skill_not_growing` | `skillIds` |
| `trader_prices_by_trader_multiplicator` | `traderIds`, `tradeAction` (`buy`, `repair`, `insurance` or `treatment`), `multiplicator`. Use one effect for each action. `buy` is for prices in money, at the trader and for their offers on the flea market; trades for items stay the same, `trader_barter_extra` is for those. With `repair`, the game only multiplies what the trader adds to an item's own repair price, so the total changes by less |
| `item_resource_drain_multiplicator` | `itemFilter`, `multiplicator` |
| `key_durability_multiplicator` | `keyTypes` (`mechanical` for keys, `electronic` for keycards), `multiplicator` (the chance that a use is free: 0.4 means 40%) |
| `pouch_item_filter_restrict` | `itemFilter` |
| `allergy` | `itemFilter`, `randomSlotCount` (how many items are drawn from the filter), `subEffects`. More than one in a modifier means more draws, which all do what the first one says |
| `scheduled_mail` | `periodUnixSeconds` (604800 is a week), plus a `mail` block |
| `insurance_disabled`, `flea_market_npc_only`, `fresh_wounds_until_raid_end` | nothing |
| `hideout_fir` | `"mode": "not_require"` |
| `extra_spawns` | `bot`, `maps` (a chance from 0 to 100 for each). Optional: `escorts` (how many others come along, such as `3`, or `"1,2,2"` to pick one of these), `zones`, `time` in seconds (leave it out to have them there from the start) |
| `set_spawns` | `bot`, `maps` (the exact chance from 0 to 100 for each, 0 means never), `otherMaps` (the chance on all other maps the bot is on, such as 0). One of the two is enough. Optional, for maps the bot isn't on normally: `escorts`, `zones` and `time`, like above |
| `swap_spawns` | `from`, `to` (kinds of bots), `maps` (a list) |
| `trader_shortage` | `traderId`, `offers` (a list, see below) |
| `trader_offers` | `traderId`, `offers` (a list, see below) |
| `bot_loot` | `bots` (a list), `items` (a chance from 0 to 100 for each item ID). Optional: `maps` (a list, leave it out for every map) |
| `empty_start` | nothing. The character starts with an empty stash and only pockets. Can't be undone, or added to a character that exists |
| `trader_standing` | `traderId`, `standing` (the reputation the character gets with that trader, such as `-7`). Set once, and can't be undone |
| `trader_repair_disabled` | nothing. Traders don't repair, repair kits still work |
| `container_keeps_fir` | nothing. What's in the secure container stays Found in Raid when you die. Optional: `containers` (a list of item IDs) for only these containers. IDs that aren't in the game are skipped, as long as one is |
| `bleeding_always_heavy` | nothing. A light bleeding turns into a heavy one |
| `aim_strain` | `seconds`. After aiming for that long: hand tremor, pain and tunnel vision until you stop. Optional: `lasts` (seconds the effects go on for after you stop, 3 if you leave it out) |
| `reload_drops_magazine` | `chance` from 0 to 100. That many reloads drop the old magazine on the ground |
| `weight_limits` | `overweight` (kilograms you can carry more before you're overweight), `maximum` (kilograms on top of the most you can carry). Below 0 makes it less |
| `malfunctions_known` | nothing. You see what's wrong with a jammed weapon without inspecting it |
| `extra_scav_extract` | Optional: `count` (1 if you leave it out). Each raid as a PMC, that many random Scav extracts are open for you too. They're in your list of extracts |
| `scav_disabled` | nothing. The character can't play as a Scav |
| `hideout_zones` | `zones`: the level for each hideout zone, such as `{ "Vents": 1, "BitcoinFarm": 1 }`, with the names from `UNTAR Control.json`. The character starts with them built. Can't be undone, or added to a character that exists |
| `padlock_picking` | `seconds` (how long a padlock takes, without a sound), `tools` (a list of item IDs, one of them has to be on the character). Tools don't wear out |
| `deadline` | `days`: how many real days the character has to reach one of the story's endings, from when it gets the modifier. After that it's wiped the next time the game starts, with a backup in `user/profiles/SeasonalCharacter-deadline`. The Modifiers tab shows the time left. While the modifier is off in the file, nobody is wiped |
| `phantom_sounds` | `every` (seconds) and `chance` (0 to 100): that often, there may be sounds that aren't there. `sounds`: which kinds, each with a `weight` (a higher one comes more often) and optionally `after` (how often there was something in this raid before that kind can come). There are `steps`, `voices`, `whispers`, `threats`, `memories`, `shots`, `mortars` and `rareWhispers`. Optional: `chanceIncrease` (added to the chance each time nothing happens), `minSounds` and `maxSounds` (1 if you leave them out), `within` (seconds they're spread over, 10 if you leave it out) and `volume` from 0 to 1. Bots don't hear them. Without the season's own sound file, similar sounds of this game are used, and there are no `whispers`, `threats`, `memories` and `rareWhispers` |
| `loose_tongue` | `lines`: a list of what makes the character say something, each with `actions`, `chance` (0 to 100, every time it happens) and `phrases` (the game's names for its voice lines). For `item_picked_up`, `items` says which kinds of items. The names are all in `UNTAR Control.json` |
| `allergy_random` | `count`. Goes with `allergy`: only that many of its effects each time, drawn anew. Without it, you get all of them |
| `trader_insurance` | `traderId`, `currency` (the item ID of roubles, dollars or euros), `percent` (a list with a number for each loyalty level). For a trader who doesn't insure gear normally. Also works with `insurance_disabled`. Optional: `storageHours` (how long he keeps what came back), `returnChance` (0 to 100, SPT's setting or 85 if you leave it out) and `excluded` (a list of item categories). The first three of these, and `percent`, are the same for all characters who can insure there |
| `trader_barter_extra` | `traderIds`, `count`: how many more of each item these traders want in a trade that isn't for money, at the trader and on the flea market |
| `flea_market_event` | `days`. The flea market is closed until then, see [below](#a-flea-market-that-opens-later) |
| `season_tasks` | nothing. For common or personal modifiers: only characters with it get the `tasks` of the same file, see [below](#tasks) |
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
- `limit` is how many the character can buy until the trader restocks, such as `"limit": 2`. Some editions of the game get a bit more, like with the trader's own limits. Without it, the stock doesn't run out.
- The offers aren't on the flea market. It doesn't work on Fence.

### A flea market that opens later

With `flea_market_event`, the character only sees traders' offers on the flea market until `days` have passed since getting the modifier. Those are real days, and `0` opens it at once. Everything else is optional:

`{ "effectId": "flea_market_event", "days": 7, "liters": 15, "traderId": "5935c25fb3acc3127c3d8cd9", "items": { "5d1b36a186f7742523398433": 5, "5d1b371186f774253763a656": 3 }, "currencies": ["569668774bdc2da2298b4568"], "minLevel": 1, "feePercent": 7 }`

- `items` is a list of items to hand in for opening it sooner, each with how much it counts. `liters` is how much it takes in all, and `traderId` who gives the task. They only work together. The task's texts talk about fuel, so it's best with things that have liters.
- `currencies` is the money it takes, as item IDs: roubles, dollars or euros. Other players' offers in anything else are converted to the first one.
- `minLevel` and `feePercent` replace the usual level 15 and 5%.
- `"itemLevels": false` lifts the levels that single items or whole categories ask for. Things that ask for more than level 79 aren't meant for players and stay locked.
- `"allowedItems": ["655746010177119f4a097ff7"]` is a list of items that can be bought and sold although they're banned from the flea market. Only characters with the modifier see other players' offers of them, and only once it's open.
- `offers` is how many offers the character can have at once: a list of `from` and `to` (the flea market rating), `count` and `countForSpecialEditions`. `UNTAR Control.json` has a full one.
- A modifier with `flea_market_npc_only`, such as No Flea Market, keeps it closed.

### Extra loot on bots

`bot_loot` puts items in a bot's backpack, pockets or rig, on top of what it already has. If there's no room, the item is left out. Weapons, helmets and armor come with their usual parts, ammo packs are full, and money and loose ammo come in the amounts bots usually have. Your own Scav doesn't get any of it. This one gives a quarter of the Raiders on Reserve a graphics card:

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
| `tasks` | Tasks by their IDs. Finishing one of them earns it, with or without modifiers, and the settings above except `level` don't count then. |
| `enabled` | `false` turns it off. |

Apart from the ones for `tasks`, only characters with at least one modifier can earn them. They're given at the main menu: when the game starts, after a raid, or within a minute.

## Tasks

A season file can add tasks for its characters, in a list called `"tasks"`. If the file isn't a season, every character gets them. To let players switch them off, add a modifier with the effect `season_tasks` to the file, like Kord Breach Tasks: then only characters with it get them. If a character loses it, it can still finish the tasks it has started, but gets no new ones. The ones in `Kord Breach.json` are good examples to copy. A mistake in a task leaves out only that task, and the server window says what's wrong.

| Part | Meaning |
|---|---|
| `id` | 24 characters from 0 to 9 and a to f, different from every other task's. Don't change it later. |
| `name`, `description` | What the task list shows. |
| `startMessage`, `finishMessage` | The trader's messages. Both optional. |
| `descriptionLine`, `finishLine` | The ID of a line in the game's dialogues, to use as the description or the finish message in all languages. |
| `traderId` | Who gives it. |
| `type` | The icon: `PickUp`, `Exploration`, `Elimination` or `Completion`. |
| `location` | The map's ID, or `any`. |
| `image` | A picture the game has, like `/files/quest/icon/596a108786f7741ddc2d31b1.jpg`. |
| `startReputation` | The reputation it takes, by trader: `{ "54cb50c76803fa8b248b4571": 0.2 }`. |
| `startTasks` | How far other tasks have to be: `{ "task ID": "finished" }`. `started` also counts when it's finished, `running` only until then, and `ended` is finished or failed. |
| `waitMinutes` | How long it takes after `startTasks` until it's offered. |
| `startsItself` | `true` starts it without asking, at the end of the first raid after which `startTasks` fits. `waitMinutes` doesn't count for these. |
| `startsWithItem` | The task isn't offered. It starts by itself the first time a character gets out of a raid with this item. |
| `given` | Items the trader hands out at the start: `{ "item ID": 6 }`. |
| `rewards` | The same, and `"experience": 6000`. Weapons come fully built and ammo packs full. |
| `unlocks` | Trader offers it opens, see below. |
| `crafts` | IDs of crafts it opens. They have to be crafts of the game that wait for a task. |
| `failsWith` | Tasks that make this one fail when they're finished: `["task ID"]`. |
| `dialogueId`, `inBufferZoneOnly` | For a dialogue the game has, like the BTR Driver's or Lightkeeper's. |
| `instantComplete` | `true` finishes the task without going back to the trader. |
| `enabled` | `false` leaves it out. |

`"objectives"` is a list. Each needs its own `id`, a `text` and one of these:

| Part | Meaning |
|---|---|
| `visit` | A zone to go to. |
| `find` | A task item to find. |
| `handOver` | An item to hand in. `count` is how many, and `"foundInRaid": true` only takes those found in raid. |
| `plant` | An item to leave at a `zone`. `seconds` is how long it takes, 10 if you leave it out, and `count` how many. |
| `destroy` | Something to shoot, by its zone. |
| `kill` | `any`, `pmc`, `scav`, `blackDivision` or `anyButBlackDivision`. `count` is how many, `"map": ["bigmap"]` where, `"hours": [22, 8]` between which hours of the raid, and `wearing` a list of items of which you need to wear one. |
| `extract` | An exit to get out by, or a list of which any will do. `map` works here too. |
| `transit` | A transit to another map to use. |
| `flare` | A zone to fire a flare at. |
| `read` | An item to read. |
| `variable` | Something a dialogue of the game sets, by its ID. |
| `finishTask` | Another task to finish. |

`find`, `handOver` and `plant` also take a list of items of which any will do, or `"pmcDogtags"` for the dogtags of all PMCs. These work with all of them:

- `optionalFor` makes it an optional part of another objective, by that one's `id`.
- `after` is a list of objectives that have to be done before this one shows up.
- `"oneRaid": true` starts it over if the raid ends before the whole task's one-raid objectives are done. A transit doesn't end a raid.

Zones, exits and transits have to be on the game's maps already.

**Offers.** `"unlocks": [ { "traderId": "5935c25fb3acc3127c3d8cd9", "item": "689b3fffa1295e322207a677", "level": 1 } ]` keeps an offer the trader already has closed until the task is finished. With a `cost` it's a new offer, written like the ones in `trader_offers`, and `limit` is how many you can buy until he restocks. Only characters who can get the task are affected.

**Lightkeeper and the BTR Driver** give their rewards in the raid, straight into the backpack, and a task can't be finished without room for them. If one of their tasks has `instantComplete` and is only finished after the raid, the character gets the experience but not the items, so give those only experience.

**Texts and translations.** The texts of a season can also be in `translations/name of the season file/language.json`, like `translations/Kord Breach/en.json`. They're used before the ones in the season file, an empty one counts as missing, and what a language doesn't have is shown in English. The game's two seasons have a file for each of its languages, and the names of the languages are at the top of `Kord Breach/en.json`. A line is the ID of a task or modifier with what it is, or only the ID for an objective. `"ID mail"` is a modifier's letter, and `"season description"` the line on the season's tile:

`{ "6a4f5b7a5bf30a99be02698c description": "...", "6a4f5b7a5bf30a99be02698c finishMessage": "...", "6a4f536ffbc8e969860a978a": "..." }`

`translations/Seasonal Character` has the mod's own buttons, messages and letters, by their English text. For other words in English, make an `en.json` there with the lines you want to change.

## Effects that need code

A `.json` file can only use the effects in the list above. Anything else needs a small add-on mod that does the effect:

1. In your season file, list the new effect's ID under `"codeEffects"`, next to `"season"`. Then use it like any other effect. It can hold any settings you like:
   `"codeEffects": ["my_new_effect"]` and `"effects": [ { "effectId": "my_new_effect", "percent": 40 } ]`
2. Write the code. An effect that works in raids goes in a client plugin, and one that changes the character when it gets the modifier goes in a server mod.
3. Give players your season file and your add-on together. Without the add-on the modifier still shows up but that effect does nothing, and `BepInEx/LogOutput.log` says which add-on is missing. Put it in your zip's `SPT_Runtime/user/mods/SeasonalCharacter/defaults` folder: players get their own copy in `seasons` and keep their changes when you update (needs Seasonal Character 1.3.0). Pictures go straight into `SPT_Runtime/user/mods/SeasonalCharacter/seasons/images`. Keep the file's name the same in every version. To uninstall your add-on, players delete the file from both folders.

A complete example with both kinds is at https://github.com/HomelessGinger/SeasonalCharacter_SPT/tree/main/Examples/CodeEffects
