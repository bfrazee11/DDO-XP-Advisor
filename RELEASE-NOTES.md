# DDO XP Advisor v0.2.2

- Fixed the missing Wynwood Hall → Feywild exit arrow with a player-confirmed outdoor-grid gate location. Scope is exact area ID, region, live map image and scale.
- The gateway works without a locally saved portal or a nearby live gate entity. Local manual corrections and verified live portals retain priority.
- Once inside the Feywild, existing quest-specific entrance guidance resumes, including Cascading Springs Cottage for The Endless Revels.
- Transport instructions use an ASCII arrow to avoid unsupported font glyphs.

Local Release build, 302 automated tests and metadata security preflight verified. Live DH5 testing remains pending.

---

# DDO XP Advisor v0.2.1

## Changes
- Compact resizable main window with collapsible quests, mode selector, live session XP and archived session history. Separate independent arrow overlay.
- Built-in Heroic XP speed route and Heroic & Epic favor route with 412 steps combined; level bands, repeats, intended difficulties, user-supplied favor milestones, manual raid notes and saga claims. Exact quest-level matching distinguishes heroic/epic variants.
- Expanded directed travel graph to 258 links, named transport instructions and menu destinations, conditional shortcuts, route alternatives and scoped live-only transport NPC arrows.
- 134 additional approximate rare-spawn/doorway markers registered to 12 existing map sheets from supplied map references. The Cogs rare spawns have no fixed arrow.
- Percentage-only guide progress display; edit, skip, complete and navigate steps individually.

## Limitations
- The user-supplied favor totals are targets, not recalculated journal totals. No level 19 band was provided. Abbreviations and saga expansions use the existing quest catalog; unspecified Harbor quests were curated, excluding Baudry.
- Raids, XP consumables, saga claims and difficulty changes remain manual. Journal/report timing governs automatic quest stage progression.
- Directions are estimated rather than terrain-aware. Unregistered map sheets and unconfirmed interior transitions remain manual; live NPC positions are required for NPC transport arrows.
- Not tested in a running Dungeon Helper 5 session; local compilation and model tests verified.
