# DDO XP Advisor v0.2.9

- Keep Save NPC / Confirm NPC and Save entrance / Confirm entrance visible whenever guiding a selected quest, regardless of live pin availability or quest stage.
- Place the controls at the top of the arrow overlay, including arrow-only mode, in Navigation settings, and in the compact advisor when the arrow overlay is not displayed.
- Keep invalid actions visible but disabled, with the reason shown. Require explicit confirmation in the current quest, map, instance and frame. Preserve the guild ship exception and verified exterior safeguards.
- Manual NPC corrections refresh the tester share files. Manual entrance corrections remain in the authoritative local destination file.
- Includes all previous v0.2.x patch notes, even if some versions were already published. Historical validation statements describe only the corresponding old version.

Validation for v0.2.9: source reviewed and developer archive verified; .NET SDK unavailable here. New compilation, regression tests, metadata audit and live DH5 testing are pending.

## Included v0.2.8 changes

- Separate automatic and manual NPC-only JSON share exports for testers.
- Include quest givers and documented transport NPCs; exclude guild ships and physical portal/quest entrance records.
- Preserve the existing local destination database and generate exports on load, save and deletion.
- Show share-file counts and provide path-copy and manual refresh controls.
- Export file failures are reported separately without disabling local destination saves.

New regression tests cover classification, legacy migration, round-trip, updates and deletion. .NET build, automated tests, security audit and live DH5 validation remain pending.

## Included v0.2.7 changes

- Remember live quest givers and named transport NPCs immediately, including Wulth Sulfork.
- Guide back to a last observed travel NPC in the matching map, region and coordinate frame, even outside entity-load range.
- Keep guild ships live-only. Never convert a saved NPC into a physical portal or new route.
- Preserve manual corrections and previous saved files. Mark reused travel NPC positions approximate.
- Added regression tests for observed NPCs, remembered transport, wrong maps, guild ship exclusion, stale observations and physical portal isolation.

Validation: source reviewed; .NET build and regression tests remain pending where the SDK is unavailable. Live DH5 test required.

## Included v0.2.6 changes

- Added aliases for all twelve guild airship models so quest routes can start from a named ship, including Windspyre Falcon.
- Fixed documented transport NPC recognition when the entity also has map-note or quest metadata.
- Added six tavern travel destinations and exact quest giver references; separated accepted quest entrance destinations.
- Dread Sea Scrolls redirects both tiers to Iris Joll inside the Hut from Beyond.
- Isle of Dread Harbor route explains Wulth Sulfork, the Captive of the Hidden God gate shortcut, and Village of Tanaroa.
- Added Barovia guide menu destinations, direct hub-to-hub travel, quest-specific wilderness drop instructions, and observed indoor contact positions.
- Retains every v0.2.5 Anvilfire change listed below.

Validation: updated source and data checks; full .NET build, automated C# tests, security audit and live DH5 test pending. Local signing/publishing unchanged.

## Included changes from v0.2.5

- Added Anvilfire Inn in House Deneith to the directed travel graph, including its mapped outdoor entrance and its return route.
- Added complete quest giver and quest entry area references for Stormcleave Outpost, Stromvauld's Mine and The Bounty Hunter.
- Recognize the inn by the observed indoor block family rather than treating the shared House Deneith area ID as the interior.
- Use the three observed NPC locations as estimated fallback contacts. Live matching quest givers and physical quest entrances take priority; the accepted quest contact fallback is explicitly labeled.
- No invented indoor exit coordinates. Its return route uses a matching live or manually saved exit when available.
- Retains the Feywild calibration; no Barovia changes.

For v0.2.5 only, release build succeeded with zero errors or warnings; 349 automated tests and metadata security preflight passed. Live DH5 testing remains pending.


## Included v0.2.4 changes

- Corrected the cropped Feywild reference map offset using five player-confirmed entrance captures.
- Corrected quest entrance and wilderness map estimates, including locations beyond the old crop bounds.
- Kept live, cached and manually corrected coordinates unchanged. The Wynwood Hall gate remains unchanged.
- Scoped calibration to the confirmed area, map, outdoor coordinate frame and scale. No other map or transport changes.

Release compilation succeeded with zero warnings and errors; 330 automated tests and metadata security preflight passed. The five calibrated static markers are within 8 horizontal game units of supplied captures. Other destinations remain estimates. Live DH5 testing remains pending.


## Included v0.2.3 changes

- Fixed missing navigation arrows for Heroic The Stones Run Red and Brood of Flame.
- Corrected the shared map image ambiguity between Barrel's Bottom and Three-Barrel Cove wilderness.
- Added map-based quest giver fallback markers for Idas and Bloodeye, plus the town-to-wilderness transition. Both accepted quests target the shared Fire Caves entrance.
- Updated transport routes to lead to the town first when arriving from Stormreach.
- Added regression checks for both quest stages and shared-map safety.

Local Release build, 320 automated tests and metadata security preflight verified. Live DH5 testing remains pending. Map-based markers are estimates.


## Included v0.2.2 changes

- Fixed the missing Wynwood Hall â†’ Feywild exit arrow with a player-confirmed outdoor-grid gate location. Scope is exact area ID, region, live map image and scale.
- The gateway works without a locally saved portal or a nearby live gate entity. Local manual corrections and verified live portals retain priority.
- Once inside the Feywild, existing quest-specific entrance guidance resumes, including Cascading Springs Cottage for The Endless Revels.
- Transport instructions use an ASCII arrow to avoid unsupported font glyphs.

Local Release build, 302 automated tests and metadata security preflight verified. Live DH5 testing remains pending.


## Included v0.2.1 changes

### Changes
- Compact resizable main window with collapsible quests, mode selector, live session XP and archived session history. Separate independent arrow overlay.
- Built-in Heroic XP speed route and Heroic & Epic favor route with 412 steps combined; level bands, repeats, intended difficulties, user-supplied favor milestones, manual raid notes and saga claims. Exact quest-level matching distinguishes heroic/epic variants.
- Expanded directed travel graph to 258 links, named transport instructions and menu destinations, conditional shortcuts, route alternatives and scoped live-only transport NPC arrows.
- 134 additional approximate rare-spawn/doorway markers registered to 12 existing map sheets from supplied map references. The Cogs rare spawns have no fixed arrow.
- Percentage-only guide progress display; edit, skip, complete and navigate steps individually.

### Limitations
- The user-supplied favor totals are targets, not recalculated journal totals. No level 19 band was provided. Abbreviations and saga expansions use the existing quest catalog; unspecified Harbor quests were curated, excluding Baudry.
- Raids, XP consumables, saga claims and difficulty changes remain manual. Journal/report timing governs automatic quest stage progression.
- Directions are estimated rather than terrain-aware. Unregistered map sheets and unconfirmed interior transitions remain manual; live NPC positions are required for NPC transport arrows.
- Not tested in a running Dungeon Helper 5 session; local compilation and model tests verified.


## Included v0.2.0 changes

### Changes
- Expanded recommendation level range to 40 levels on either side, plus an all-levels toggle.
- Mode drop-down, separate Settings window, themed main window, compact view, integrated session XP footer.
- Character-specific guide editor and progress, step conditions, optional wilderness stops, repeat counts, shareable guide JSON, manual navigation, and journal/report-driven quest stages.
- Route recheck invalidates live and full object-scan caches; entrance stage uses the latest journal acceptance state. Fixed canonical Housekeeping door label mismatch.
- Favor-prioritized list, patron filter and known milestone totals; favorites, blacklists and difficulty ratings.
- Approximate wilderness map marker catalog, King's Forest user-map estimates, selected known exterior-to-interior transitions; Barovia explorer destinations excluded.
- Arrow overlays: adjustment of arrival distance, three styles, optional arrow-only details, refresh frequency, and inactivity hint.
- Local backup/restore, session analytical summaries, personal best times, observed life duration.

### Important limitations
- DH5 journal update events determine how quickly automatic quest stage transitions and inferred turn-in counts can occur. Reopening the game quest journal may be necessary. No automatic input or in-game bug reporting.
- Approximate markers are straight-line directional targets, not a verified walking path. Unknown room/door pairings (including several Lamordia and Darklake interiors) remain unverified; named exterior waypoints are listed separately. Composite interiors are not projected across disconnected rooms. Wilderness objective completion is manual.
- Level XP thresholds are manually configurable because verified automatic thresholds were unavailable. Some analytics and advanced optimization are not yet implemented. No live DH5 playtest was performed.

