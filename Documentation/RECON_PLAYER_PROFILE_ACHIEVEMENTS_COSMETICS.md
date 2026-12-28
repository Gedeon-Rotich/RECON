# RECON Player Profile, Achievements and Cosmetics

## Player profile page
The lobby profile is a multi-tab operator dossier: Overview (callsign, level, XP and career record), Medals (persistent Bronze/Silver/Gold achievements), Matches (completed history) and Armory (cosmetic ownership, rarity, unlock level and equip state). This first version is the authenticated player's own profile; inspecting other players and privacy controls remain future work.

## Career medals
| Achievement | Bronze | Silver | Gold |
|---|---:|---:|---:|
| Combat Veteran | 1 match | 10 matches | 50 matches |
| Confirmed Eliminations | 10 kills | 100 kills | 500 kills |
| Battle Champion | 1 win | 5 wins | 25 wins |
| Damage Dealer | 1,000 damage | 10,000 damage | 50,000 damage |

Progress comes from the dedicated server's validated participant batch. Career totals and medals update in the match-completion transaction alongside XP.

## Cosmetic inventory
Five slots: operator skin, weapon skin, parachute, banner and emblem. Level 1 grants Field Standard, Recruit Banner and First Contact emblem. Level 3 unlocks Carbon weapon finish; level 5 RECON Wings; level 10 Urban Sentinel; level 15 Arctic Pattern; level 20 Veteran Banner; level 30 Solar Descent.

Cosmetics are account-bound and non-statistical. Cloud Code authenticates the player; the coordinator only equips items present in owned inventory. There is no premium currency, loot box or pay-to-win feature. Catalog asset keys are identifiers, not finished Unity art. Meshes, textures, rig/weapon compatibility, parachute effects, previews and runtime application still require Unity asset integration.

## Deployment
Apply 009_player_achievements.sql and 010_cosmetic_inventory.sql after migration 008. Back up PostgreSQL, deploy the coordinator and profile Cloud Code module, then verify unique completion awards, level grants, rejection of unowned equip attempts and replacement of an equipped item within the same slot.
