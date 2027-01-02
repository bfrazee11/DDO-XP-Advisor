# DDO XP Advisor 0.2.6 – Dungeon Helper 5

<!-- xp-advisor-release-docs -->
**[Download signed plugin](https://github.com/bfrazee11/DDO-XP-Advisor/releases/latest)** | [Release notes](RELEASE-NOTES.md) | [Release history](release-notes/)

DDO XP Advisor is a community plugin that helps find efficient quests, plan leveling guides, track session XP, and navigate to quest givers, public-area exits, and wilderness destinations.

## What's new in v0.2.6
- Guild ship navigation recognizes all 12 Windspyre, Volant, Stormglory and Daedalean ship names, including Windspyre Falcon. The shared travel graph uses Anceia d'Lyrandar and Artleblart for the documented destinations.
- Added tavern-area routing for Wavecrest Tavern, the Leaky Dinghy, the Wayward Lobster, Hammersmith's Inn, the Ever Full Flagon, and Bogwater Tavern. Quest-giver and entrance navigation are separate, including the Depths chain, Information is Key and the House Kundarak quests.
- Dread Sea Scrolls (both tiers): navigate to Iris Joll in the Hut from Beyond, including the Harbor doorway.
- Isle of Dread: Wulth Sulfork in the Harbor, the first-visit Captive of the Hidden God wilderness-gate shortcut, Village of Tanaroa, and the wilderness.
- Barovia: recorded all three travel-guide menus; quest-specific drop-point instructions and hub-to-hub shortcuts. Scoped indoor NPC fallback positions are based on local observations.
- Travel NPC arrows require a matching live entity; an unverified exit/coordinate is not fabricated. New navigation changes still require local build and in-game validation.

## Changes in v0.2.5 (included in this release)
- Anvilfire Inn in House Deneith is a separate indoor navigation destination, with a mapped exterior entrance and a return route.
- Corrected quest giver and entry areas for Stormcleave Outpost (Alciana d'Deneith), Stromvauld's Mine (Laird Stromvauld) and The Bounty Hunter (Kirstana of Fairhaven).
- Detect the inn by its observed indoor block family, even when it shares the enclave area ID. Estimated NPC contacts are used only as fallbacks; physical door and live NPC guidance take priority.
- Return through the matching live or manually saved exit; no fabricated indoor coordinates.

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
