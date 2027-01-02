# NPC-to-entrance route audit

- 808 quest-level entries checked; 67 directed documented travel links across 38 areas.
- This is a source/data coverage audit, not a live test or a guarantee that every listed NPC location or portal is available.
- A transition is one area change; entering the quest itself is not counted. Counts are calculated shortest paths in the documented graph, not guaranteed globally shortest routes.
- Alternate giver areas reported by DDO Nexus are candidates, not proof a particular NPC is present there.
- Missing references stay unresolved; DH5 journal information, exact local portal metadata and user-confirmed exits can fill these gaps at runtime.

## Coverage

| Measure | Quest-level entries |
|---|---:|
| catalog entries | 808 |
| NPC reference | 544 |
| entrance area reference | 520 |
| both endpoints | 426 |
| All recorded giver areas have a documented route | 203 |
| At least one route | 251 |
| Partial: some candidate giver areas lack a route | 48 |
| Missing exterior reference | 288 |
| Missing or ambiguous exterior reference | 118 |
| Missing NPC reference | 264 |
| At least one 3+ route | 33 |
| No documented route from recorded giver areas | 175 |
| Exterior conflicts between exact-level reference and name-based area | 0 |

## Independent exterior checks

- Housekeeping (L3/L32): Millik Dar, Gatekeepers Grove; exterior The Harbor; door The Hut from Beyond. Reference: https://ddonexus.com/Quest/Housekeeping/Legendary and https://www.ddo.com/guides/ddo-symphony-of-the-fey-guide plus player report. The location is not inferred from the giver area.
- Down You Go and Rest for the Night: Saltmarsh pickup at Hole in the Ground / Campsite, supported by https://ddonexus.com/Wilderness/Saltmarsh and exact individual quest references.
- Treasure Hunt and Violent Delights: Borderlands exterior, independently documented on https://ddonexus.com/Wilderness/The_Borderlands.
- Witch Hunt: Wynwood Hall giver reference and Fallmire Woods entrance in the Feywild, supported by https://ddonexus.com/Wilderness/The_Feywild; different Nexus page variants list different additional hubs, so do not assume additional giver locations.
- Cached Mapster data identifies an NPC-type object named Hut from Beyond, so an exact known exterior + catalog entrance name may now use a local NPC-type cache observation as an estimate. Cache quest IDs describe the observation context and are not treated as entrance associations.
- A Frosty Reception, Quid Pro Quo and Immortality Lessons: exact documented dungeon names match unique yellow-marker exterior maps, even where the map quest association table has no entry. No fuzzy matches.
- An empty exterior is unresolved, never copied from the giver area. Map sources can be incomplete; a name-only exterior shared across tiers is a candidate, not proof of each tier location.

Candidate giver-to-entrance pairs:
- 0-2 transitions: 289
- unresolved: 558
- 3+ transitions: 85

## Examples of routes longer than two transitions

- In The Belly of the Beast (L22): 8 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar > The King's Forest > The Underdark (Epic)
- In The Belly of the Beast (L22): 7 transitions: House Phiarlan Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar > The King's Forest > The Underdark (Epic)
- In The Belly of the Beast (L22): 7 transitions: Hall of Heroes - Eberron > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar > The King's Forest > The Underdark (Epic)
- In The Belly of the Beast (L22): 7 transitions: House Kundarak Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar > The King's Forest > The Underdark (Epic)
- Don't Drink the Water (L22): 6 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar
- In The Belly of the Beast (L22): 6 transitions: The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar > The King's Forest > The Underdark (Epic)
- Reclaiming the Rift (L23): 6 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > The Demonweb (Epic)
- The House of Broken Chains (L22): 6 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Sschindylryn (Epic)
- The House of Death Undone (L22): 6 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Sschindylryn (Epic)
- The House of Rusted Blades (L22): 6 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Sschindylryn (Epic)
- The Portal Opens (L22): 6 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Sschindylryn (Epic)
- Trial By Fury (L23): 6 transitions: Wynwood Hall > The Feywild > The Hut from Beyond > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > The Demonweb (Epic)
- Don't Drink the Water (L22): 5 transitions: Hall of Heroes - Eberron > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar
- Don't Drink the Water (L22): 5 transitions: House Kundarak Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar
- Don't Drink the Water (L22): 5 transitions: House Phiarlan Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar
- In The Belly of the Beast (L22): 5 transitions: The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Eveningstar > The King's Forest > The Underdark (Epic)
- Reclaiming the Rift (L23): 5 transitions: Hall of Heroes - Eberron > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > The Demonweb (Epic)
- Reclaiming the Rift (L23): 5 transitions: House Phiarlan Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > The Demonweb (Epic)
- Reclaiming the Rift (L23): 5 transitions: House Kundarak Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > The Demonweb (Epic)
- The Deal and the Demon (L23): 5 transitions: Hall of Heroes - Eberron > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > The Demonweb (Epic)
- The Deal and the Demon (L23): 5 transitions: House Kundarak Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > The Demonweb (Epic)
- The House of Broken Chains (L22): 5 transitions: Hall of Heroes - Eberron > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Sschindylryn (Epic)
- The House of Broken Chains (L22): 5 transitions: House Kundarak Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Sschindylryn (Epic)
- The House of Broken Chains (L22): 5 transitions: House Phiarlan Enclave > The Marketplace > The Harbor > The Gatekeepers' Grove > Eveningstar Caverns > Sschindylryn (Epic)

## Source data

- QuestRouteAudit.tsv: every catalog quest-level entry, known endpoints, source URLs, calculated route and unresolved origins.
- src/AreaConnections.tsv: directional links and individual source URLs. Standard gate returns may be represented as bidirectional; transport NPC returns are not inferred automatically.
- Coverage is conservative. Not every public area or teleport option is documented, and entry/access prerequisites are deliberately not checked.

Note: the route and bestower audits below reflect the previous dataset snapshot. v0.2.1 directed connections and new registered map markers are maintained in src/AreaConnections.tsv and src/WildernessNavigation.tsv.
