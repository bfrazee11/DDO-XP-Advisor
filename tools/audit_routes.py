"""Offline coverage audit: every XP-catalog quest level; source-backed candidates, not in-game verification."""
import csv
from collections import defaultdict, deque, Counter
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def read(name):
    with (ROOT/'src'/name).open(encoding='utf-8',newline='') as f:
        return list(csv.DictReader(f,delimiter='\t'))
def area_key(s):
    s=' '.join(s.strip().casefold().split())
    for suffix in (' (epic)',' (heroic)',' (legendary)'):
        if s.endswith(suffix):s=s[:-len(suffix)];break
    if s.startswith('the '):s=s[4:]
    return {"gatekeeper's grove":"gatekeepers' grove","gatekeepers grove":"gatekeepers' grove","gatekeepers’ grove":"gatekeepers' grove","gatekeeper’s grove":"gatekeepers' grove","stormreach harbor":"harbor","eveningstar cavern":"eveningstar caverns","house from beyond":"hut from beyond","king’s forest":"king's forest","kings forest":"king's forest"}.get(s,s)
def door_key(s):
    s=s.strip().lower()
    for prefix in ('entrance to ','enter: ','enter ','portal to '):
        if s.startswith(prefix):s=s[len(prefix):];break
    if s.startswith('the '):s=s[4:]
    key=''.join(ch for ch in s.upper() if ch.isalnum())
    return {'HOUSEFROMBEYOND':'HUTFROMBEYOND','WILDERNESSCAMPSITE':'CAMPSITE'}.get(key,key)
def same_door(a,b):
    key=door_key(b)
    return len(key)>=5 and key not in ('ENTRANCE','DUNGEON','PORTAL','CAVERN','DOORWAY') and door_key(a)==key
xp=read('QuestXp.tsv'); locations=read('QuestLocations.tsv'); entrances=read('QuestEntrances.tsv'); links=read('AreaConnections.tsv')
by_level={(x['Quest'].casefold(),x['Level']):x for x in locations}
assert len(by_level)==len(locations)
by_quest=defaultdict(list); static=defaultdict(list); static_by_door=defaultdict(list)
for e in entrances:by_quest[e['Quest'].casefold()].append(e)
for line in (ROOT/'src'/'StaticMaps.txt').read_text(encoding='utf-8').splitlines():
    row=line.split('|')
    for marker in row[6:]:
        kind,name,did,x,y,quests=marker.split('~')
        if kind not in ('D','I'):continue
        static_by_door[door_key(name)].append({'Exterior area':row[0],'Entrance':name,'Source':'https://ddonexus.com/'+(row[1].split('@')[0] if row[1].startswith(('Map/','Wilderness/')) else 'Wilderness/'+row[1])})
        for q in quests.split(';'):
            if q: static[q.casefold()].append({'Exterior area':row[0],'Entrance':name,'Source':'https://ddonexus.com/'+(row[1].split('@')[0] if row[1].startswith(('Map/','Wilderness/')) else 'Wilderness/'+row[1])})
graph=defaultdict(list)
for link in links:
    graph[area_key(link['From'])].append(link['To'])
assert len({(area_key(x['From']),area_key(x['To'])) for x in links})==len(links)
def shortest(a,b):
    goal=area_key(b); seen={area_key(a)}; Q=deque([[a]])
    while Q:
        route=Q.popleft(); last=area_key(route[-1])
        if last==goal:return route[:-1]+[b]
        for to in graph[last]:
            if area_key(to) not in seen:
                seen.add(area_key(to));Q.append(route+[to])
    return None
def name_based_exterior(q,l):
    refs=by_quest[q];door=l.get('Destination','') if l else ''
    if len(refs)==1:return refs[0]
    same=[r for r in refs if same_door(r['Entrance'],door)]
    if len(same)==1:return same[0]
    if refs and len({area_key(r['Exterior area']) for r in refs})==1:return dict(refs[0],Entrance='')
    all_static=static[q]
    named=[r for r in all_static if same_door(r['Entrance'],door)]
    if named:all_static=named
    if all_static and len({area_key(r['Exterior area']) for r in all_static})==1:
        return all_static[0]
    return None
def exterior(q,l):
    name_ref=name_based_exterior(q,l)
    if l and l.get('Exterior marker'):
        if name_ref and area_key(name_ref['Exterior area'])==area_key(l['Exterior marker']):
            return dict(name_ref,Entrance=name_ref['Entrance'] or l['Destination'])
        return {'Exterior area':l['Exterior marker'],'Entrance':l['Destination'],'Source':l['Source']}
    if name_ref:return name_ref
    if l and same_door(l['Destination'],l['Destination']):
        matches=static_by_door[door_key(l['Destination'])]
        if matches and len({area_key(r['Exterior area']) for r in matches})==1:return matches[0]
    return None
counts=Counter(); pair_counts=Counter(); rows=[]; examples=[]
for x in sorted(xp,key=lambda r:(int(r['Level']),r['Quest'].casefold())):
    q=x['Quest'].casefold(); l=by_level.get((q,x['Level'])); ext=exterior(q,l)
    counts['catalog entries']+=1
    name_ref=name_based_exterior(q,l)
    conflict=bool(l and l['Exterior marker'] and name_ref and area_key(l['Exterior marker'])!=area_key(name_ref['Exterior area']))
    if conflict:counts['Exterior source conflicts']+=1
    has_npc=bool(l and l['NPC'])
    if not has_npc:counts['Missing NPC reference']+=1
    if not ext:counts['Missing exterior reference']+=1
    if has_npc:counts['NPC reference']+=1
    if ext:counts['entrance area reference']+=1
    if has_npc and ext:counts['both endpoints']+=1
    origins=[a.strip() for a in l['Giver areas'].split('·') if a.strip()] if l else []
    routes=[]; gaps=[]
    if l and ext:
        for origin in origins:
            path=shortest(origin,ext['Exterior area'])
            if path is None:
                gaps.append(origin);pair_counts['unresolved']+=1
            else:
                n=len(path)-1
                pair_counts['3+ transitions' if n>2 else '0-2 transitions']+=1
                routes.append((n,' > '.join(path)))
                if n>2:examples.append((n,x['Quest'],x['Level'],routes[-1][1]))
    if not has_npc: status='Missing NPC reference; live journal needed'
    elif not ext: status='Missing or ambiguous exterior reference'
    elif not routes:status='No documented route from recorded giver areas'
    elif gaps:status='Partial: some candidate giver areas lack a route'
    else:status='All recorded giver areas have a documented route'
    counts[status]+=1
    if routes:counts['At least one route']+=1
    if any(n>2 for n,_ in routes):counts['At least one 3+ route']+=1
    rows.append([x['Quest'],x['Level'],x['Pack'],l['NPC'] if l else '',l['Giver areas'] if l else '',ext['Entrance'] if ext else (l['Destination'] if l else ''),ext['Exterior area'] if ext else '',max((n for n,_ in routes),default=''), ' | '.join(f'{n}: {r}' for n,r in sorted(routes)), ' · '.join(gaps),status,l['Source'] if has_npc else '',ext['Source'] if ext else '', 'Exact-level exterior disagrees with name-only map record: '+name_ref['Exterior area'] if conflict else ''])
header=['Quest','Level','Adventure pack','NPC reference','Recorded giver areas (candidates)','Entrance','Exterior area','Longest computed shortest route (transitions)','Computed routes','Unresolved giver areas','Audit status','NPC source','Entrance source','Exterior reference conflict']
assert len(rows)==808 and len({(r[0],r[1]) for r in rows})==808
with (ROOT/'QuestRouteAudit.tsv').open('w',encoding='utf-8',newline='') as f:
    w=csv.writer(f,delimiter='\t',lineterminator='\n');w.writerow(header);w.writerows(rows)
lines=['# NPC-to-entrance route audit','',f'- {len(xp)} quest-level entries checked; {len(links)} directed documented travel links across {len({area_key(l[k]) for l in links for k in ("From","To")})} areas.','- This is a source/data coverage audit, not a live test or a guarantee that every listed NPC location or portal is available.','- A transition is one area change; entering the quest itself is not counted. Counts are calculated shortest paths in the documented graph, not guaranteed globally shortest routes.','- Alternate giver areas reported by DDO Nexus are candidates, not proof a particular NPC is present there.','- Missing references stay unresolved; DH5 journal information, exact local portal metadata and user-confirmed exits can fill these gaps at runtime.','', '## Coverage','', '| Measure | Quest-level entries |','|---|---:|']
for k,v in counts.items():
    if k=="Missing NPC reference; live journal needed":continue
    lines.append(f'| {k} | {v} |')
lines.append(f'| Exterior conflicts between exact-level reference and name-based area | {counts["Exterior source conflicts"]} |')
lines+=['','## Independent exterior checks','', '- Housekeeping (L3/L32): Millik Dar, Gatekeepers Grove; exterior The Harbor; door The Hut from Beyond. Reference: https://ddonexus.com/Quest/Housekeeping/Legendary and https://www.ddo.com/guides/ddo-symphony-of-the-fey-guide plus player report. The location is not inferred from the giver area.', '- Down You Go and Rest for the Night: Saltmarsh pickup at Hole in the Ground / Campsite, supported by https://ddonexus.com/Wilderness/Saltmarsh and exact individual quest references.', '- Treasure Hunt and Violent Delights: Borderlands exterior, independently documented on https://ddonexus.com/Wilderness/The_Borderlands.', '- Witch Hunt: Wynwood Hall giver reference and Fallmire Woods entrance in the Feywild, supported by https://ddonexus.com/Wilderness/The_Feywild; different Nexus page variants list different additional hubs, so do not assume additional giver locations.', '- Cached Mapster data identifies an NPC-type object named Hut from Beyond, so an exact known exterior + catalog entrance name may now use a local NPC-type cache observation as an estimate. Cache quest IDs describe the observation context and are not treated as entrance associations.', '- A Frosty Reception, Quid Pro Quo and Immortality Lessons: exact documented dungeon names match unique yellow-marker exterior maps, even where the map quest association table has no entry. No fuzzy matches.','- An empty exterior is unresolved, never copied from the giver area. Map sources can be incomplete; a name-only exterior shared across tiers is a candidate, not proof of each tier location.','', 'Candidate giver-to-entrance pairs:',*['- '+k+': '+str(v) for k,v in pair_counts.items()],'','## Examples of routes longer than two transitions','']
for n,q,level,route in sorted(set(examples),key=lambda a:(-a[0],a[1],a[2]))[:24]:
    lines.append(f'- {q} (L{level}): {n} transitions: {route}')
lines+=['','## Source data','', '- QuestRouteAudit.tsv: every catalog quest-level entry, known endpoints, source URLs, calculated route and unresolved origins.', '- src/AreaConnections.tsv: directional links and individual source URLs. Standard gate returns may be represented as bidirectional; transport NPC returns are not inferred automatically.', '- Coverage is conservative. Not every public area or teleport option is documented, and entry/access prerequisites are deliberately not checked.','']
(ROOT/'ROUTE-AUDIT.md').write_text('\n'.join(lines),encoding='utf-8')
print('\n'.join(lines[:35]))
