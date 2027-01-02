# DDO XP Advisor 0.2.9 – Dungeon Helper 5

<!-- xp-advisor-release-docs -->
**[Download signed plugin](https://github.com/bfrazee11/DDO-XP-Advisor/releases/latest)** | [Release notes](RELEASE-NOTES.md) | [Release history](release-notes/)

DDO XP Advisor is a community plugin that helps find efficient quests, plan leveling guides, track session XP, and navigate to quest givers, public-area exits, and wilderness destinations.

## What's new in v0.2.9
- Persistent Save NPC / Confirm NPC and Save entrance / Confirm entrance controls at the top of quest navigation, including when live NPC or entrance arrows are missing, before or after quest acceptance, and in arrow-only mode.
- The Navigation settings tab also always exposes both controls for the selected quest. The compact advisor exposes them when the arrow overlay is hidden.
- Invalid or stale position, wrong verified entrance area, and guild-ship NPC rules disable the relevant action instead of hiding it. A new confirmation is required after a selection, stage, map, instance or interior-cell change.
- Confirmed NPC locations refresh the manual NPC tester export. Quest entrance corrections remain in the local destination database and follow the existing manual-correction priority.
- Cumulative prior v0.2.x fixes and patch notes are included below and in RELEASE-NOTES.md.

## What's new in v0.2.8
- Two automatically maintained NPC-only share files for bug testers: `npc-locations-automatic.json` and `npc-locations-manual.json`.
- Includes quest givers and named transport NPCs, not physical quest entrances or public portals. Guild ships remain excluded.
- The existing `destinations.json` is unchanged as the authoritative local database. Share files are generated at startup from existing records and refreshed after each save or deletion; they never replace local data.
- Settings displays both counts with Copy NPC export file paths and Refresh NPC share files buttons. Files are stored in `%LOCALAPPDATA%\DDO XP Advisor`. Send both JSON files to the maintainer; no character profiles, session history or signing information are included.

## What's new in v0.2.7
- Automatically remembers exact live quest-giver and travel NPC positions as soon as they are discovered, including Wulth Sulfork in the Harbor.
- Last observed travel NPC positions work after the NPC unloads, with same-area, map, region and coordinate-frame checks. Live entities take priority; saved locations are marked approximate.
- Guild ship transport NPCs remain live-only. Saved travel NPC data cannot create or verify a physical portal.
- New NPC discoveries bypass the periodic save cooldown. Manual corrections remain intact. The existing shared destinations.json file is compatible.

## What's new in v0.2.6
- Guild ship navigation recognizes all 12 Windspyre, Volant, Stormglory and Daedalean ship names, including Windspyre Falcon. The shared travel graph uses Anceia d'Lyrandar and Artleblart for the documented destinations.
- Added tavern-area routing for Wavecrest Tavern, the Leaky Dinghy, the Wayward Lobster, Hammersmith's Inn, the Ever Full Flagon, and Bogwater Tavern. Quest-giver and entrance navigation are separate, including the Depths chain, Information is Key and the House Kundarak quests.
- Dread Sea Scrolls (both tiers): navigate to Iris Joll in the Hut from Beyond, including the Harbor doorway.
- Isle of Dread: Wulth Sulfork in the Harbor, the first-visit Captive of the Hidden God wilderness-gate shortcut, Village of Tanaroa, and the wilderness.
- Barovia: recorded all three travel-guide menus; quest-specific drop-point instructions and hub-to-hub shortcuts. Scoped indoor NPC fallback positions are based on local observations.
- Travel NPC arrows require a live entity or a valid previously observed location (v0.2.7); guild ships require a live entity. Unverified exit coordinates are not fabricated. New navigation changes still require local build and in-game validation.

## Changes in v0.2.5 (included in this release)
- Anvilfire Inn in House Deneith is a separate indoor navigation destination, with a mapped exterior entrance and a return route.
- Corrected quest giver and entry areas for Stormcleave Outpost (Alciana d'Deneith), Stromvauld's Mine (Laird Stromvauld) and The Bounty Hunter (Kirstana of Fairhaven).
- Detect the inn by its observed indoor block family, even when it shares the enclave area ID. Estimated NPC contacts are used only as fallbacks; physical door and live NPC guidance take priority.
- Return through the matching live or manually saved exit; no fabricated indoor coordinates.

## Earlier v0.2.x patch notes
- v0.2.4: Five captured Feywild doors recalibrated the cropped reference map, including old crop bounds; live and manual coordinates retained.
- v0.2.3: Heroic Stones Run Red and Brood of Flame use distinct Barrel's Bottom and wilderness identities, giver fallbacks, and shared Fire Caves entry.
- v0.2.2: Confirmed Wynwood Hall east exit to the Feywild; manual and verified live portal priority retained.
- v0.2.1: Built-in leveling guides, compact overlay and named transport routes, session history, wilderness marker additions, percentage-only guide progress.
- v0.2.0: Expanded level ranges, guide editor, quest stages, route recheck, favor ranking, arrow customization, and profile backup/restore.
- Full version-by-version notes are retained in [RELEASE-NOTES.md](RELEASE-NOTES.md).

## Earlier improvements
- Recalibrated the Feywild reference map using five player-confirmed door captures. Corrects quest and optional wilderness map estimates without changing live, cached or saved coordinates.
- Fixed Heroic Fire Caves navigation for The Stones Run Red and Brood of Flame: distinct town and wilderness map identities, named giver markers, and shared quest entrance.
- Wynwood Hall east walkway: built-in confirmed gate to the Feywild, using an in-game coordinate capture scoped to the actual map.
- Compact, resizable quest-guide window with expandable quest lists and mode drop-down: Recommended, Favor, Guide, and Wilderness. A separate independent navigation arrow.
- Integrated live session XP, XP/min, observed turn-ins and a session-history view.
- Expanded quest-level filtering: up to 40 levels above or below your character, or all reported quest levels. The Reaper-at-level preset remains exact-level.
- Per-character custom guides with editable order, optional steps, repeats, conditional steps, manual previous/next, percent progress and copy/paste sharing. Includes two built-in leveling guides: Heroic XP speed route (1–18) and Heroic & Epic favor route (1–28).
- Quest giver, entrance and turn-in guidance; 283 documented directed area links, named travel NPCs and menu choices, optional shortcut notes, manual route recalculation and three arrow styles.
- Favor prioritization based on the journal and reference favor totals.
- Approximate wilderness destination markers and selected mapped interior doorway transitions. Barovia explorer navigation is excluded; rare destinations remain.
- Local profile backup/restore; session analytics and personal run data retained without a Run History tab.

## Using the plugin
Choose a mode in the main overlay. Open Settings for quest filters, guide editing, navigation options, session analytics, and wilderness XP details. In Guide mode, choose a preset from the Guide drop-down. Difficulty notes are recommendations, not in-game controls. Favor targets reproduce the supplied route rather than computed totals. Use Previous, Next / skip, Complete step, or select any step directly. The arrow is a separate resizable overlay.

The plugin uses read-only DH5 data. Some journal changes require opening the in-game quest journal to refresh the exposed records. Turn-ins are inferred from observed journal status transitions, not an independent turn-in event. When live XP counters are unavailable, reported quest XP is identified separately.

Map navigation is an estimate rather than terrain-aware routing. A matching interior doorway is used where established; disconnected or unverified map sheets are not treated as confirmed paths. Optional wilderness steps never require rare kills or explorer completion. Use manual navigation or skip when a route is unavailable. No input automation or in-game reporting is included.

## Credits
Quest and wilderness facts are cross-referenced against DDO Nexus and DDO community map research, including user-provided map references. Source information is retained in the data tables; original map artwork is not bundled. See [third-party notice](THIRD-PARTY-NOTICE.txt). DDO XP Advisor is a community project, not affiliated with Standing Stone Games.
