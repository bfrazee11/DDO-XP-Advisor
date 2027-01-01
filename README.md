# DDO XP Advisor 0.1.18 – Dungeon Helper 5

<!-- xp-advisor-release-docs -->
**[Download signed plugin](https://github.com/bfrazee11/DDO-XP-Advisor/releases/latest)** | [Release notes](RELEASE-NOTES.md) | [Release history](release-notes/)


DDO XP Advisor is a community plugin for Dungeon Helper 5 that helps you find efficient quests, track XP and navigate to quest givers and entrances. Download the signed community ZIP from the latest release and install it through Dungeon Helper 5. Existing settings and session history are preserved when updating.

## 0.1.18 - Public-area and wilderness entrance map expansion

- Cross-referenced 278 previously named but unmapped quest-level entrances against DDO Nexus public and wilderness map markers. 168 now have sourced map estimates, bringing the original 597-record audit to 487 mapped and 110 still unresolved. See [MapEntranceUpdates.tsv](tools/MapEntranceUpdates.tsv) for exact source, map image/area identity and marker coordinates.
- Added 26 area/map sheets and 131 yellow entrance points; additionally mapped two independently identified Saltmarsh interaction points (Hole in the Ground and Campsite). No unknown doorway names were invented.
- Includes the Harbor, Marketplace, Korthos Village, House enclaves, Barovia, Catacombs, Necropolis, Delera's Graveyard, Morgrave University and more. Exact quest-specific references pick the correct Castle Ravenloft door.
- New map sheets require both the live image ID and the exact area ID; some areas share images. Public-hub entrance markers do not masquerade as NPC pickup positions unless the giver name matches. Live and verified saved positions still take priority.
- The full [KnownDoorwayAudit.tsv](tools/KnownDoorwayAudit.tsv) includes an additional 31 same-name quest-tier candidates via the existing shared-entrance resolver; these are not independent live tier confirmations. No guessed geometry, eligibility checks, 3D pathing or changes to XP tracking.

## 0.1.17 - Saltmarsh and Korthos navigation

- Recognizes Saltmarsh and the Snapping Line Inn as separate areas and resolves exact portal destination references, including nested reference fields.
- Corrects known Korthos village entrance areas for Heyton's Rest and The Cannith Crystal. Adds documented return links from Korthos Island to the village and Saltmarsh to the inn.
- Can inspect selected generic doors for exact destination evidence; generic door names alone are not valid destinations. Does not confuse an unverified dungeon label with a public travel area.
- Manually confirmed exits and entrances can give an estimated bearing on the same indoor map image across cells. Exact live or saved positions still take priority. If the inn exit does not expose usable metadata, use Save exit to Saltmarsh here at the actual outside doorway once.
- Removed the separate Run History tab. Session XP and its saved session history remain; completed-run data still supports XP/min estimates.
- Audited 597 already-named entrance records and 215 existing static doorway markers. See [KnownDoorwayAudit.tsv](tools/KnownDoorwayAudit.tsv). No unknown entrances or positions have been invented. Live game testing remains necessary.

## 0.1.16 – Expanded quest-giver and destination references

- Cross-referenced the DDO Nexus **Bestowed By** (quest giver), **Found In** (all listed pickup areas), and **Destination Area** (quest entrance label) fields separately. Added exact-tier saga **Given by** fallback when an individual page could not supply a name.
- Added 381 NPC references, for 544 of 808 quest-level entries; 514 have pickup area information, 152 list multiple candidates, and 527 have entrance labels. Independently documented exterior map references cover 330 entries.
- Shows listed pickup areas in quest recommendations. Before accepting a quest, navigation can use any matching listed area and documented alternative travel routes. After acceptance, it seeks the entrance, not the NPC.
- The destination label is not necessarily the exterior map. Retains explicit exterior references and live journal/SDK fallbacks. Unknown or conflicting fields are recorded rather than guessed.
- [QuestBestowerAudit.tsv](QuestBestowerAudit.tsv) records coverage and source URLs for every quest-level entry. The 264 unresolved NPC names and 478 unresolved exteriors can still benefit from live DH5 data.

## 0.1.15 – Quest-giver and entrance audit

- Fixes Housekeeping (both Heroic and Legendary): Millik Dar is in Gatekeepers' Grove; the entrance is the Hut from Beyond in the Harbor. The source-backed exterior and canonical door are independent of the journal giver area or inconsistent dungeon label.
- Exact door names from either a quest-level reference or live journal can identify otherwise unlinked yellow static map markers if all matching markers agree on one exterior. Ambiguous matches are not used.
- Quest NPC names use the live journal first, then unambiguous SDK quest-bestower metadata, then an exact quest-level public reference. No eligibility or access checks.
- Recognizes a Mapster NPC-type entrance estimate only when its name matches the independently verified catalog entrance in the correct exterior. Wrong-area saved/live entrance pins are rejected.
- Updated the 808-entry audit: 163 NPC references, 327 exterior references (75 entries have both); 645 NPC references and 481 exterior references still missing from the offline database. Live DH5 can fill additional gaps.
- Use **Navigation > Export live quest route audit** after opening/refreshing the in-game journal. It now includes raw journal labels, SDK bestower names, and reference data side by side. Upload the generated TSV to help improve the catalog; it contains no character/account identifiers or coordinates.

## 0.1.14 – Multi-transition quest routing and audit

- Routes through any number of documented public-area transitions, recalculating after each map change and avoiding previously traversed areas within the selected route.
- Built-in directed area connection catalog with 65 source-linked edges across 38 normalized areas. Exact documented transporter names supplement portal metadata.
- Reuses manually confirmed and newly verified area portals as directional graph links. Legacy unverified observed markers are not promoted into routes.
- Adds an **Export live quest route audit** button on the Navigation tab. Refresh your DDO quest journal first; the report is saved locally in the plugin data folder, with no character identity or network upload.
- [ROUTE-AUDIT.md](ROUTE-AUDIT.md) and [QuestRouteAudit.tsv](QuestRouteAudit.tsv) document coverage and gaps for all 808 catalog quest-level entries. Not every quest has complete source references; unresolved routes are not guessed.
- The algorithm does not automate movement or check access, and actual portal coordinates and availability still depend on DH5, local cache or your confirmed position.

## 0.1.13 – Area-to-area guidance

- Separates the quest giver's location from the quest's entrance area. For Rosemary's Ballad, Lily Hargrove is in the Grove and Hargrove Family Farm is in the Cerulean Hills.
- Prefers a located direct exit between Gatekeepers' Grove and the Cerulean Hills; if unresolved, uses the located Harbor exit instead. Once in the Harbor, recalculates to the Cerulean Hills, then Hargrove Family Farm.
- Checks selected, simple, detailed and typed local Mapster portal data, with exact area labels and destination metadata. No cross-map coordinate guessing.
- Shows the next area even when no portal position is available. Use **Save exit to [area] here**, standing at the actual outside exit, to remember a verified position and reuse it for other quests.
- Public connection reference: [DDO Update 45](https://www.ddo.com/update-notes/ddo-update-45-release-notes) and [DDO Nexus Cerulean Hills](https://ddonexus.com/Wilderness/The_Cerulean_Hills). A connection's existence does not verify its coordinate or current availability.
- The Harbor fallback is scoped to these documented connections, not invented routes for other areas.

## 0.1.12 – Navigation accuracy

- Camera-relative 2D guidance is now the default, with a character-facing fallback and separate calibration settings.
- Uses the player's actual location for directions and horizontal range; keeps height separate from range.
- Reads detailed portal properties and exact linked DDO Nexus destination IDs to distinguish doors from map notes.
- Estimated entrance markers are clearly labelled near the door and never reported as a verified doorway. Correct entrance position here still saves a manually verified location.
- These changes require in-game testing. No precise doorway position was inferred from a screenshot.

## 0.1.11 – Session XP tracking

- The Session XP tab sits beside Settings. The main window shows XP gained in this session. The tab shows total character XP, quest-report XP, reported Reaper XP, quest count, elapsed time and session XP/minute.
- Every completed quest XP report has its own row: name, difficulty, actual report XP, in-quest completion time and XP/minute (no travel time). Missing fields remain unknown. A repeat run is a separate entry; exact duplicate reports are suppressed.
- Character XP uses positive deltas from DH5's current-tier XP counter, not estimates. Quest-report totals are displayed separately and never added to the counter delta. Non-quest XP is included when the game exposes it. Tier changes baseline the new tier to avoid counting unrelated XP; first-sample new-tier gains can be missed. If a counter is unavailable, report totals are shown without pretending they are complete character XP.
- New sessions start on login/plugin load, character/life change or confirmed Start new XP session. Sessions are saved locally per character in `%LocalAppData%\DDO XP Advisor\Sessions`, checkpointed approximately every 10 seconds while readings are available and saved when closed if possible. A crash may lose data since the last successful checkpoint. Interrupted sessions show their last saved time. Select previous sessions from the Session dropdown or refresh the history. The latest 1,000 quest rows per session are retained; aggregate report totals include earlier rows. No network upload or changes to recommendation/navigation behavior.

### Wilderness remaining XP
- Wilderness now shows current objective progress, remaining first-clear base XP, the next slayer milestone and XP award, and remaining discoveries/rare encounters. The filtered-list total includes only known remaining awards.
- `WildernessXp.tsv` contains 143 objective tracks across 39 wilderness area/level combinations, with 521 milestone thresholds (including thresholds with unknown rewards), sourced from DDO Nexus individual wilderness pages. The catalog is incomplete: no estimates are made for unmatched Journal names, levels, goals or absent progress. Some objectives contain unknown awards and show a lower bound rather than a fabricated value. Rare repeat XP is excluded (repeat encounters have no finite remaining XP). Personal buffs, XP potions, VIP and other XP modifiers are excluded. Journal refreshes may be needed for updated progress.

## 0.1.10 – Navigation and native updates

- Arrow bearings interpolate per rendered frame on the shortest angular arc, including the 180-degree boundary. Target changes, missing headings, arrival and long frame gaps immediately reset smoothing. While guiding, SDK heading polls wait 80 ms rather than 200 ms; normal map/object scan caching remains in place. This smooths discrete reported headings but cannot recover measurements the SDK does not expose. Settings: Smooth arrow rotation (default on), Arrow smoothing (default 120 ms, 25–300 ms).
- A physical teleport destination match now outranks a nearby display marker. Close to a known estimated entrance, a bounded full-entity lookup attempts to refine its coordinates. Unverified local marker positions are labeled as estimates rather than automatically saved as verified. If an arrow still points slightly left, positive Close entrance trim rotates only the quest-entrance arrow right, fading out between 10 and 25 world units (default 0; no assumed universal bias). At the actual doorway, use Correct entrance position here to save a manually confirmed point on that map; this takes priority over live object origins. No 3D navigation.
- Supports native Dungeon Helper 5 updates through signed GitHub releases. Older installations without an update source may need a one-time manual installation. MIT license applies to project-authored code; see [THIRD-PARTY-NOTICE.txt](THIRD-PARTY-NOTICE.txt).

## 0.1.9 completion filter fix

The SDK DifficultyType enum uses 0 for Solo. Previously that value alone was treated as proof of completion, which could wrongly hide uncompleted entries. Zero/Solo now requires an explicit completed status, earned favor, a matching completed run this life, or manual completion. Valid nonzero completed-difficulty records still count. Unknown data remains visible. Hide completed hides completed quests **unless currently accepted again**; acceptance and completion evidence remain separate. Reopen the in-game journal after finishing/turning in or reaccepting to refresh the state. Quest Data > Completion details displays raw source values and the classification for diagnosis. No eligibility checks have returned.

## Recommended quests

- Lists normal quests reported by the DH5 compendium. No quest-chain, prerequisite, flagging, ownership, VIP, adventure-pack, minimum access level, account or difficulty-access checks. No red/green eligibility names, eligibility review, or force override. Selecting any displayed quest can start navigation. The game independently decides whether you can actually enter a quest.
- The standard quest level range is current trained level minus two through plus six; narrow it or choose an exact level. Raids, slayers, explorers, rares and known challenge/hidden objectives stay outside normal quest recommendations. Wilderness has a separate tab for slayers, explorers and rares.
- **Best XP on Reaper at my level:** rank by highest total estimated character XP, at the current character's exact base quest level and selected skull count. The optional "Match Reaper adjusted level (base + 2)" setting compares the Reaper-adjusted quest level instead. Example at level 10: without it, base quest level 10; with it, base quest level 8. This is a ranking filter, not a test of access to Reaper. Disabling it restores previous difficulty, objective and rank preferences.
- Ordinary ranking options: average measured XP/min, estimated XP/min, total XP, quest level ascending and descending. Each row displays total XP, efficiency, estimated quest time and travel time, along with the giver area and a distinct entrance area when known.
- Pack or expansion names appear beside the quest name. Free-to-play is a static factual label, not a live ownership check. "Pack unknown" means that no pack or confirmed F2P data was available. A quest with a pack association and a confirmed F2P source shows both. The optional **Free-to-play quests only** filter uses confirmed catalog labels.
- **Saga quests only** shows known saga-member quests in the chosen level range. Choose "All sagas" or a specific heroic, epic or legendary saga. No saga requirement or progress checks. Search includes pack and saga names. Sagas are quest membership, not a promise that a saga reward is available.
- Optional search, current area, accepted-only, hide-completed, minimum XP/min, maximum travel + quest time and tier filters. These are display choices, not eligibility tests. Hide completed is off for new profiles; existing users can turn it off if desired.
- The Quest Data tab replaces Eligibility Review: custom XP/time estimates, favorite, and optional current-life completion record for repeat-XP estimates. No gating or override controls remain.

## XP and catalog data

The embedded QuestXp.tsv has 808 non-raid quest/level rows with Casual, Normal, Hard and Elite base XP from https://ddonexus.com/Quest. It does not contain fabricated Reaper base XP or RXP. Reaper character-XP displays use personal matching recorded total awards first, then custom Reaper XP, then Elite base XP as a labeled proxy (or generic base XP proxy if only the SDK value exists). Exact server bonuses, first-time and repeat bonuses, difficulty adjustments, optional objectives, penalties and group speed are not known in advance. Values prefixed with ~ are estimates; hover over each quest for source details. The distinct Reaper XP objective (RXP) uses recorded matching RXP awards.

Up to eight matching observed runs determine median award/median time or the measured weighted average XP/min (sum of matching awards divided by sum of run and estimated travel times). The party mode is the plugin's selected mode at the time of the report. Previous-life timing, not previous-life XP or completion, may be reused. Settings permit bonus, repeat, and travel estimates. Actual total awards are never multiplied again. Catalog duration buckets estimate Short=10, Medium=20, Long=45, Very Long=90 minutes. Custom estimates can be supplied in Quest Data or via copying QUEST-XP-IMPORT.tsv to %LocalAppData%\DDO XP Advisor\quest-xp.tsv and using Settings > Reload local quest XP file. Blank values mean unknown. Pack/saga/F2P labels use built-in reference data independent of custom XP.

QuestSagas.tsv: 388 membership rows, 332 unique quest-level entries and 31 distinct saga options, sourced from https://ddonexus.com/Sagas and individual saga pages. Matched by exact quest name and level, with a few confirmed aliases mapped to the catalog names. New or unlisted sagas are not inferred.

QuestFreeToPlay.tsv: 129 quest-level confirmations, from the DDO Wiki free-quest category (cached older list, https://ddowiki.com/page/Category:Free_to_Play_quests) plus official Update 73 (Dinosaur Crisis) and Update 77 (Body and Mind) notes. Seven catalog entries have neither a verified F2P source nor a known pack and are labeled Pack unknown; they remain in the main list. Pack labels from the Nexus index are supplemented for The High Road of Shadows, The Catacombs, and Tavern Tales (Toil and Trouble). Sources: https://www.ddo.com/update-notes/ddo-update-73-release-notes, https://www.ddo.com/update-notes/ddo-update-77-release-notes, https://www.gamebanshee.com/dndonline/walkthrough/thecatacombs.php. These catalog facts may lag game changes and are not tied to account unlocks or temporary coupons.

## 2D navigation (preserved from 0.1.7)

- Selection starts guidance to the giver before acceptance and the entrance after acceptance. Already accepted quests never show the giver arrow. Reopen the journal if the acceptance event is stale. Arrows are direct bearings, not obstacle-avoiding routes; no 3D draws or automated movement.
- Live, matching-map SDK NPC and portal data takes priority, then verified saved coordinates, then static/cache estimates. A direct area connection may guide you into the correct map first. When a quest is bestowed at its entrance a matching static exterior door can serve as an estimated pickup point.
- Exact current map image/area IDs outrank stale social location (for example "Harbor" while actually inside Cerulean Hills).
- StaticMaps.txt: 346 yellow entrance markers and 2 documented interaction estimates on 78 area/map sheets (77 distinct image IDs), including public hubs and wilderness areas. New sheets store exact area IDs as well as image IDs. Cerulean Hills projection was calibrated against 16 matching points from a local Mapster cache. Other sheets use SDK map pixel offsets and scale and remain map-based estimates. Not every quest, wilderness, area transition or public hub is covered. Unresolved doorways use the live/cache/name resolver and verified saved points.
- QuestEntrances.tsv: 154 named exterior entrance entries for 152 quests across 27 wilderness areas. QuestLocations.tsv: 597 exact quest-level references to giver or entrance names, including hub quests; 544 have NPC names, 527 have destination labels. Sources include individual quest pages and exact-tier saga Given by tables. DDO Nexus maps are referenced by name/marker coordinates, not artwork.
- Optional read-only locally cached Mapster area JSON adapter. Uses the sibling Mapster plugin's collector/areas cache and LocalAppData paths; fallback %LocalAppData%\DDO XP Advisor\MapsterCache\areas. No Mapster software, private APIs, map artwork, or runtime network access. If there is no verified position or usable estimate, the overlay explains why; no guessed route. Use Correct entrance position here and Confirm entrance position for future visits.
- Resizable Advisor, mini and navigation windows; independent giver, entrance and area arrow colors; size, opacity, font scaling, heading/mirror calibration.

## Credits and disclaimer

Quest, XP and map reference data are credited to DDO Nexus, DDO Wiki and Standing Stone Games, with additional sources listed above and in [THIRD-PARTY-NOTICE.txt](THIRD-PARTY-NOTICE.txt). This plugin was developed with AI assistance. Data may be incomplete or inaccurate; feedback is welcome.
