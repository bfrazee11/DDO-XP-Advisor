# DDO XP Advisor 0.2.0 – Dungeon Helper 5

<!-- xp-advisor-release-docs -->
**[Download signed plugin](https://github.com/bfrazee11/DDO-XP-Advisor/releases/latest)** | [Release notes](RELEASE-NOTES.md) | [Release history](release-notes/)

DDO XP Advisor is a community plugin that helps find efficient quests, plan leveling guides, track session XP, and navigate to quest givers, public-area exits, and wilderness destinations.

## What's new
- Color themes and a compact/full quest overlay with a mode drop-down: Recommended, Favor, Guide, and Wilderness.
- Live session XP, XP/min and observed quest turn-ins in the main overlay footer; separate navigation overlay.
- Expanded quest-level filtering: up to 40 levels above or below your character, or all reported quest levels. The Reaper-at-level preset remains exact-level.
- Per-character custom guides with editable order, optional steps, repeats, conditional steps, manual previous/next and completion checks, copy/paste sharing, and a recommended-route template.
- Quest giver, entrance and turn-in guidance; manual route recalculation and three arrow styles.
- Favor prioritization based on the journal and reference favor totals.
- Approximate wilderness destination markers and selected mapped interior doorway transitions. Barovia explorer navigation is excluded; rare destinations remain.
- Local profile backup/restore; session analytics and personal run data retained without a Run History tab.

## Using the plugin
Choose a mode in the main overlay. Open Settings for quest filters, guide editing, navigation options, session analytics, and wilderness XP details. In Guide mode, use Previous, Next / skip, Complete step, or select any step directly. The arrow is a separate resizable overlay.

The plugin uses read-only DH5 data. Some journal changes require opening the in-game quest journal to refresh the exposed records. Turn-ins are inferred from observed journal status transitions, not an independent turn-in event. When live XP counters are unavailable, reported quest XP is identified separately.

Map navigation is an estimate rather than terrain-aware routing. A matching interior doorway is used where established; disconnected or unverified map sheets are not treated as confirmed paths. Optional wilderness steps never require rare kills or explorer completion. Use manual navigation or skip when a route is unavailable. No input automation or in-game reporting is included.

## Credits
Quest and wilderness facts are cross-referenced against DDO Nexus and DDO community map research, including user-provided map references. Source information is retained in the data tables; original map artwork is not bundled. See [third-party notice](THIRD-PARTY-NOTICE.txt). DDO XP Advisor is a community project, not affiliated with Standing Stone Games.
