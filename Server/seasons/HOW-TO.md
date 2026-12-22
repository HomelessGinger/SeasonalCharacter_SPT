# Adding modifiers

Put a `.json` file in this folder and restart the server. `Example.json` is a small working one: copy it and set `"enabled": true`.
A mistake in one modifier only leaves out that one. The server window says which and why.

## Bringing over a new season

The files use the game's own format, so most of a season can be copied:

1. Copy the new season's `perks.json` (from a newer SPT, in `SPT_Data/database/season`) into this folder and rename it, for example to `Season 2.json`.
2. Copy its pictures into `images`. They keep their original names.
3. Names and descriptions live in the game's text file (`locales/global/en.json`). Copy those lines into a `"text"` block at the top of your file:
   `"text": { "69c3cd003ffdba4e68086bd7 name": "Hemophilia", "69c3cd003ffdba4e68086bd7 description": "• Bleeding chance is increased by 25%" }`
4. To play with only the new season, set `builtInSeason` to `false` in `config.json`. Characters made with the old season's modifiers lose them while it's off.

If the new season has an effect this version of the game doesn't know, modifiers using it are left out. Those need new code.

## Parts of a modifier

| Part | Meaning |
|---|---|
| `name`, `description` | What the game shows. Start each line of the description with `•`, and separate lines with `\n`. |
| `points` | Personal ones only. Above 0 is a drawback, below 0 a benefit. |
| `effects` | What it does. See below. |
| `conflictsWith` | Names or IDs of modifiers that can't be picked together with it. |
| `image` | File name in `images`. Existing ones are 272×272 white on transparent PNGs. |
| `mail` | For `scheduled_mail`: `text`, `items` (item ID and amount) and `"once": true` for a single delivery. |
| `id` | Optional. Using an existing modifier's ID replaces that modifier. |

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
| `trader_prices_by_trader_multiplicator` | `traderIds`, `tradeAction` (`buy`), `multiplicator` |
| `item_resource_drain_multiplicator` | `itemFilter`, `multiplicator` |
| `key_durability_multiplicator` | `keyTypes` (`mechanical`), `multiplicator` |
| `pouch_item_filter_restrict` | `itemFilter` |
| `allergy` | `itemFilter`, `randomSlotCount`, `subEffects` |
| `scheduled_mail` | `periodUnixSeconds` (604800 is a week), plus a `mail` block |
| `insurance_disabled`, `flea_market_npc_only`, `fresh_wounds_until_raid_end` | nothing |
| `hideout_fir` | `"mode": "not_require"` |
| `stub` | nothing, and does nothing |

For the longer ones (`itemFilter`, `subEffects`), copy from a built-in modifier in `SPT_Data/database/season/perks.json`.
