# DDO XP Advisor v0.2.6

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
