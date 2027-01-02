# XP Advisor 0.1.17 verification

## Windows build and automated test
Run build-and-sign-community.ps1 from this extracted folder with the existing private author signing directory. The script runs the model test harness before making the DLL and stops if any test, SDK check or assembly security check fails. Verify the final signed filename is DDO-XP-Advisor-v0.1.14-community.zip. Static source audit: python tools/audit_sdk.py. Static results do not certify compilation or live behavior.

## Main quest screen
1. Log in, load the in-game Compendium / Quest Journal, then open Advisor. At level 4 normal range should be 2–10; turn off Hide completed, accepted-only, current-area, XP/time, exact-level, saga and F2P filters to see the full reported normal quest range.
2. Completion regression: compare an unfinished quest with a completed quest and a previously completed quest accepted again. With Hide completed on, the unfinished and reaccepted quests remain, while the completed unaccepted quest disappears. With it off, all return. A first-time accepted quest remains; an ambiguous zero/Solo difficulty alone must not hide it. After turning in or reaccepting, reopen the in-game journal. If behavior differs, open Quest Data > Completion details and capture status code, highest difficulty, favor, classification and accepted state. Prior-life completions must not count.
3. A chain quest whose earlier steps are incomplete and a pack you do not own must still appear if DH5 reports the quest. Unknown status/metadata must not suppress a normal quest. No eligibility text, red names, confirmed access, account ownership, force button, or Eligibility Review tab should appear.
4. Verify a Saltmarsh quest has the pack label, Home Sweet Sewer has Free to play, and a genuinely unverified row has Pack unknown. F2P-only is opt-in; turn it off to restore all pack types.
5. Toggle Saga quests only, choose a particular saga, then all sagas. Verify only the known exact-tier saga members are shown and that uncompleted previous saga quests do not prevent later quests appearing.
6. Select Best XP on Reaper at my level. At level 4 base quest level must be 4, highest total character XP first; turn on adjusted level to see level 2. Select skull, view estimate source, and verify exact-difficulty/skull personal awards replace proxies. Toggle the preset off and verify normal level/rank controls return.
7. Verify estimated total XP and average XP/min, estimated run + travel duration, level sort, current area, search, time and rate filters. Data without a known amount must show unknown instead of fake numbers. Completed runs update the history. A reincarnation clears current-life awards while preserving prior-life timing.
8. Verify raids, slayers, explorer and rare activities do not enter standard ranking. Wilderness tab lists only slayer/explorer/rare objectives and progress.

## Navigation
1. Pick an unaccepted quest with a visible giver. Verify the bearing points toward the matching NPC, not behind the character. Accept the quest and refresh the journal if needed; the overlay must change to the entrance without reselecting.
2. From Harbor choose accepted Heart of the Problem. Verify direct area arrow to Cerulean Hills when the area portal is found. Walk into Cerulean Hills; it must report the exact current map, not Harbor, then target Abandoned Mine Shaft. Check the arrow near a known map point and from a distance, before the entrance is loaded.
3. Test nearby public-hub quest doors and another wilderness static marker. A static or cache estimate must be described as such, and never be automatically persisted as a verified pin.
4. When a target is unknown or on another map, verify appropriate diagnostic instead of pointing arbitrarily. At the real door, manually remember and confirm then return later to verify the same-map saved point.
5. Verify existing independent arrow colors, resizing from corners, direction calibration and mirror setting, mini overlay, and persistence. Never expect obstacle pathfinding or automatic movement.
6. With smoothing enabled, rotate continuously and through the +/-180 degree boundary. The arrow should interpolate rather than jump in fixed angular increments. Change smoothing sensitivity; turn the option off to compare raw bearings. Verify target/map/stage changes, missing data and arrival never animate a previous arrow.
7. Walk toward a mapped doorway. Near the entrance, a matching physical portal should beat a map-note estimate where available; verify the source description. If it still points left, try positive trim and confirm normal long-range/NPC bearings stay unchanged. Reset trim to zero. Stand at the real entrance and confirm a corrected position; verify it overrides the live object origin only on that map. Delete the correction if needed.
8. Run RELEASE-PIPELINE.md's private build and public export steps. Confirm no local SDK DLL, keys, signing request, entitlement or profile data in public source. Verify draft has ZIP and both metadata files before publication; first real release feed sequence 1; subsequent releases increment after verifying old signature. Test the one-time bootstrap install, then publish a higher version and confirm native DH5 detects it. No online publication or native update acceptance has been verified here.

## Scope of tests
The C# model harness includes catalog lookup, ranking without access/chain gates, level/quest filter semantics, saga tiers, F2P, Reaper preset, run estimates, character-profile persistence, live/saved map and navigation geometry, Mapster parsing and static-marker tests. It has not been executed here; run the Windows build.


## Session XP live checks

- Login, open Session XP next to Settings. Character XP begins at zero. Earn non-quest XP and confirm the counter increases when DH5 exposes it.
- Finish a quest, confirm its reported name, award and duration. XP/min is award divided by report completion minutes, without travel. Repeat the same quest and verify two distinct runs. Reaper XP is separate.
- Confirm Start new XP session; verify the old session appears in the dropdown, and the current one is zero. Close/reopen DH5, select old sessions, and confirm rows and totals remain. Switch characters and verify separate history.
- Test level/tier transitions, reincarnation, absent counter/report time, and an interrupted session. Ensure errors are visible and unreadable history is preserved.


## Wilderness remaining XP
- Open the Wilderness tab after journal refresh. In Cerulean Hills, verify Slayer XP counts only milestones above the reported kill count. For explorers and rares, remaining discoveries plus the completion bonus are included. Verify the next award and progress bar against the journal.
- Confirm distinct heroic/epic/legendary tracks and multi-track areas do not cross-match. Missing data must display Unknown, not zero. Rare repeat awards and personal bonuses are not included. Verify the total changes with the selected wilderness filter.


## 0.1.12 camera-relative test
- Reset arrow calibration. In the Cerulean Hills, accept Rosemary's Ballad and navigate to Hargrove Family Farm.
- Stand facing the door; turn only the camera while keeping the character still. Camera-relative arrow should turn continuously relative to the view, not character facing.
- Disable camera-relative arrows and confirm character-relative behavior returns. Re-enable it.
- If the UI still says entrance marker estimate, stand at the true outside door and use Correct entrance position here, then confirm. Walk away and approach again from two directions; check that the arrow now targets the saved location. Verify persistence across restart.
- Inspect a second quest and one area portal. Test different camera elevations and confirm no false height warning for estimated pins or cross-map guidance.

## 0.1.13 area routing test
- In the Grove, accept Rosemary's Ballad from Lily Hargrove and start guidance.
- Confirm the overlay says accepted and entrance area Cerulean Hills, not quest-giver guidance.
- Check that a known direct exit is preferred; if not available, a located Harbor exit is used. If neither is loaded, next area and Harbor alternative should be displayed, not a fake arrow.
- Stand at the correct exit and save its actual location using the overlay if needed. Walk away, test guidance, and restart to verify the local position persists.
- Travel via Harbor and verify the next leg updates to Cerulean Hills; then enter Cerulean Hills and verify destination is Hargrove Family Farm. Test Heart of the Problem in the same way.
- Test a pre-acceptance quest, reverse Grove navigation from Cerulean Hills, and an unrelated area to confirm no guessed Harbor routing.

## 0.1.14 multi-area
- From the Eberron Hall of Heroes, use Guide me to area: The Feywild. Confirm four planned transitions via Marketplace, Harbor and Hut, then Feywild. Each arrow points to the next exit only.
- From Wheloon Docks, accept a quest whose known entrance is in Cerulean Hills; verify next legs via Eveningstar and the Caverns, Grove, then Hills unless a verified saved shorter route exists.
- Test a five-or-more transition chain from a known start; ensure a missing first exit doesn't produce a fabricated coordinate. Confirming a manual exit can supply a new directional link.
- Test backtracking, change quest or acceptance status, verify no stale arrow or cycle.
- Open the in-game journal and click Export live quest route audit. Check the TSV for known and unknown routes; excluded raids/slayer entries should not appear.


## 0.1.15 location regression

1. Accept Housekeeping from Millik Dar in the Grove (Heroic L3, Legendary L32).
2. Guide to the quest: UI must name The Harbor, next area The Harbor.
3. Enter Harbor; arrow should now seek the Hut from Beyond / House from Beyond, not return to the Grove. If no local position is available, it must show an unresolved position, not a wrong arrow. Test Mapster cache enabled/disabled.
4. Confirm an older saved Grove point cannot take precedence or appear as an entrance arrow.
5. Test Immortality Lessons in The Feywild: Duskfall Overlook is a unique exact yellow marker, even when unlinked in the wilderness quest table.
6. Test Down You Go and Rest for the Night: before acceptance the pickup object should be sought; once accepted seek the entrance in Saltmarsh.
7. In Navigation, export live quest route audit after opening the journal. Verify raw and resolved labels are separate, including blank raw fields and SDK bestower fallback; no player identifiers or coordinates.
8. Check non-catalog quest with ambiguous/unavailable marker remains unresolved rather than assuming the giver's area. Existing XP filters, completion, history and session tabs must still function.

Automated C# model tests run with the Windows build/sign script. The offline source/data audit and ZIP integrity are the only tests run in the authoring workspace.


## 0.1.16 database and pickup areas regression

- Build and sign with the established Windows pipeline; confirm the model tests and security checks pass.
- The Wizard's Labyrinth L4/L34: both pickup areas displayed, Wyshbryn Saldar as NPC, Darstil's Tower as entrance label.
- Treasure Hunt: start in either listed pickup area before accepting; verify local NPC guidance, then accept and navigate to The Treasury in the Borderlands.
- Confirm Housekeeping and Rosemary's Ballad still route from the Grove to their independent exterior maps.
- When the exact source lacks an NPC or exterior, verify no fabricated reference is shown; live labels or confirmed pins may fill gaps.


## 0.1.17 navigation regression
- In Snapping Line Inn choose Swim at Your Own Risk, before and after acceptance. Check exact Saltmarsh exit matching; select the exit if no metadata is available. If still unresolved, confirm its physical position and check guidance from another cell on the same map.
- Recheck village quests Heyton's Rest, The Cannith Crystal, Storehouse's Secret and the wilderness quests after acceptance. Check correct area/door labels and no spurious giver arrow.
- Test return links and different floor/map rejection. Run History should be absent, Session XP history retained.
- Offline audit covers only previously named entrances; compare known marker and exterior data without guessing missing doors.


## v0.1.18 public/wilderness map regression

- In Korthos Village accept Heyton's Rest, The Cannith Crystal, and The Storehouse's Secret separately, and confirm the entrance arrow resolves the matching crypt/hall/storehouse marker even outside loaded-object range.
- Check Housekeeping while in the Harbor and while inside the Grove. The Harbor map marker must not be treated as a marker in the Grove. Check a different quest in the Inspired Quarter; it must not share Harbor positions despite the identical map image ID.
- Check An Invitation to Dinner against A Raven at the Door (main castle versus servant's entrance).
- In Saltmarsh, check Hole in the Ground and Campsite as named interaction estimates, not physical door detections.
- Before accepting a public-hub quest, ensure a doorway is not offered as an NPC location unless the exact names match; after acceptance the entrance arrow is expected.
- Verify rows in tools/MapEntranceUpdates.tsv against live positions. Estimates are not automatically saved and the old manual correction feature remains.

## v0.2.1 live smoke tests
- Switch between Recommended/Guide/Wilderness, resize compact overlay and independently toggle/drag the arrow, then inspect archived XP sessions.
- Select each built-in guide; confirm band ordering, Heroic/Epic matching, repeats and intended difficulty, optional manual raids, saga claims and progress after restart.
- Travel from Grove to Harbor/Cerulean, Hall to Feywild via Hut, and Wynwood Hall via Aqal. Verify the exact transport menu text and no cached NPC arrow when the live object is absent.
- Check representative registered rare exterior doorway estimates against the matching game map sheet. Verify Cogs random rares are manual and unknown interiors do not project cross-map arrows.

## v0.2.2 live smoke test
- With no saved Wynwood exit, accept The Endless Revels and select guidance inside Wynwood Hall. Verify the separate arrow targets the east walkway gate. Enter it and verify the destination updates to Cascading Springs Cottage. Confirm other map sheets never receive this captured gate.

## v0.2.3 live smoke test
- Select The Stones Run Red before acceptance in Barrel's Bottom; verify the arrow points to Idas. Repeat for Brood of Flame, following the actual journal giver where applicable.
- Accept either quest, verify arrow to wilderness exit, then Fire Caves entrance after transition.
- Select an unaccepted quest while in Three-Barrel Cove wilderness; verify guidance back to town. Confirm Harbor and Deneith transport routes terminate in Barrel's Bottom.
- Confirm the town and wilderness map markers do not appear in the wrong physical area even though the map image is shared.

## v0.2.4 Feywild calibration smoke test
- With no manual overrides in a test profile, select Make Believe, The Endless Revels, The Icemount Curse, The Thornwright and Witch Hunt from distant landblocks. Check map-estimated arrows and verify live door detection when approaching.
- Confirm an accurate existing live or manually corrected door is unchanged.
- Test a remaining uncaptured quest door and an optional explorer arrow; ensure the map estimate does not disappear beyond the old crop bounds.
- Check Wynwood Hall gate is unchanged and no unrelated map receives the translation.

## v0.2.5 Anvilfire Inn smoke test
- Select each of the three quests outside House Deneith and confirm the route proceeds through the enclave to Anvilfire Inn.
- Enter the inn and check the area identity, then confirm the contact arrows for Alciana d'Deneith, Kirstana of Fairhaven and Laird Stromvauld.
- Accept each quest and verify the entrance or labeled contact fallback, plus the return/turn-in route.
- Navigate to Marketplace from inside the inn, confirm a live exit if exposed, and capture the exit manually if not.
- Enter another House Deneith building; confirm the inn contact estimates do not appear there.
