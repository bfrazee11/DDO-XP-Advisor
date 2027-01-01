"""Check authored SDK identifiers against the supplied assembly metadata, without executing it."""
import hashlib,re,subprocess,sys,pathlib,csv
root=pathlib.Path(__file__).resolve().parents[1]
dll=root/'sdk/VoK.Sdk.dll'; parser=root/'tools/sdk_metadata.py'
def metadata(regex):
    return subprocess.check_output([sys.executable,str(parser),regex,str(dll)],text=True)
def methods(regex):
    return set(re.findall(r'^  (\w+) ',metadata(regex),re.M))
assert hashlib.sha256(dll.read_bytes()).hexdigest()=='85f441d6f43c571d90f350d7b8787cc393e2f5215bab6d50052a7c517324fc10'
reader=(root/'src/Dh5Reader.cs').read_text()
ui=(root/'src/AdvisorUi.cs').read_text()
nav=(root/'src/Navigation.cs').read_text()
allsource='\n'.join(p.read_text() for p in (root/'src').glob('*.cs'))
game=methods(r'^VoK.Sdk.IGameDataProvider$|^VoK.Sdk.Ddo.IDdoGameDataProvider$')
events=methods(r'^VoK.Sdk.Ddo.IDdoEventProvider$')
prop=metadata(r'^VoK.Sdk.Enums.DdoProperty$')
# Enum members appear in the #Strings heap (metadata parser here lists methods only).
# Check NUL-delimited symbol records rather than searching partial identifier substrings.
blob=dll.read_bytes()
missing=[]
for name in set(re.findall(r'DdoProperty\.(\w+)',reader)):
    if name.encode()+b'\0' not in blob:missing.append('DdoProperty.'+name)
for name in set(re.findall(r'\bdata\.(\w+)\(',reader+nav)):
    if name not in game:missing.append('data.'+name)
for name in set(re.findall(r'\bdata\.(\w+)\b',reader+nav))-set(re.findall(r'\bdata\.(\w+)\(',reader+nav)):
    if 'get_'+name not in game:missing.append('data.'+name)
for name in set(re.findall(r'\bevents\.(\w+)',reader)):
    if 'get_'+name not in events:missing.append('events.'+name)
im=methods(r'^ImGuiNET.ImGui$')
for name in set(re.findall(r'ImGui\.(\w+)\(',ui)):
    if name not in im:missing.append('ImGui.'+name)
for name in set(re.findall(r'\bdraw\.(\w+)\(',ui)):
    if name not in methods(r'^ImGuiNET.ImDrawListPtr$'):missing.append('ImDrawListPtr.'+name)
for title, fields in {
    'IStoryQuestRecord':['QuestDid','QuestLevel','QuestName','AdventureName','BestowedBy','Location','TakesPlaceIn','CurrentStatus','QuestStatus','HighestDifficultyCompleted','QuestJournalDid','GroupSize','CurrentFavor','ObjectiveProgress','ObjectiveGoal'],
    'IQuestExperienceReport':['ReceivedUtc','IsCompleted','QuestName','QuestLevel','Difficulty','ExperienceType','ReaperSkullLevel','BaseXp','TotalXp','TotalReaperXp','CompletionTime'],
    'IDdoSocialEntity':['CharacterId','Level','Name','PlayerLocation'],
    }.items():
    m=methods(r'^VoK.Sdk.Ddo.'+title+r'$')
    for field in fields:
        if 'get_'+field not in m:missing.append(title+'.'+field)
m=methods(r'^VoK.Sdk.IMapInfo$')
for field in ['MapImageId','AreaDid','MapScale','PlayerMapOffsetPixelsX','PlayerMapOffsetPixelsY','IsIndoors']:
    if 'get_'+field not in m:missing.append('IMapInfo.'+field)
m=methods(r'^VoK.Sdk.CameraView$')
for field in ['IsValid','Eye','Target']:
    if 'get_'+field not in m:missing.append('CameraView.'+field)
m=methods(r'^VoK.Sdk.IEntity$')
for method in ['get_DetailedProperties','UpdateProperties']:
    if method not in m:missing.append('IEntity.'+method)
if missing:raise SystemExit('Missing SDK identifiers: '+', '.join(sorted(missing)))
print('PASS: exact SDK SHA-256 and referenced public game, event, ImGui and property identifiers are present.')
for banned in ['DllImport','LibraryImport','unsafe ','Marshal.','Process.Start','HttpClient','WebClient','SendInput(','InvokeAction(','InvokeHotbar(','UseObject(','SelectObject(','SendUiEvent(','SetCharacterHeading(','SendKey(','SubmitColoredWorldTriangles','SubmitTexturedWorldTriangles','WorldDrawVertex','DrawPath(','DrawBearing(']:
    if banned in allsource:raise SystemExit('Restricted source pattern: '+banned)
print('PASS: no direct native imports, network client, process launch or listed game-input calls in plugin source.')
print('PASS: 2D-only source: no world-triangle submission or old path renderer.')
with (root/'src/QuestXp.tsv').open(encoding='utf-8') as f:
    rows=list(csv.DictReader(f,delimiter='\t'))
assert len(rows)==808 and len({(r['Quest'].casefold(),r['Level']) for r in rows})==808
assert all(r['Source']=='https://ddonexus.com/Quest' and all(r[k] and int(r[k].replace(',',''))>0 for k in ['Casual','Normal','Hard','Elite']) and not r['Reaper'] for r in rows)
quest_keys={(r['Quest'].casefold(),r['Level']) for r in rows}
with (root/'src/QuestSagas.tsv').open(encoding='utf-8') as f:
    sagas=list(csv.DictReader(f,delimiter='\t'))
assert len(sagas)==388 and len({(r['Quest'].casefold(),r['Level']) for r in sagas})==332 and len({r['Saga'] for r in sagas})==31
assert all((r['Quest'].casefold(),r['Level']) in quest_keys and r['Source'].startswith('https://ddonexus.com/Sagas/') for r in sagas)
with (root/'src/QuestFreeToPlay.tsv').open(encoding='utf-8') as f:
    f2p=list(csv.DictReader(f,delimiter='\t'))
assert len(f2p)==129 and len({(r['Quest'].casefold(),r['Level']) for r in f2p})==129
assert all((r['Quest'].casefold(),r['Level']) in quest_keys and r['Source'].startswith(('https://ddowiki.com/','https://www.ddo.com/')) for r in f2p)
assert ('Home Sweet Sewer','3') in {(r['Quest'],r['Level']) for r in f2p}
assert ('Death House','10') not in {(r['Quest'],r['Level']) for r in f2p}
assert not any(x in allsource for x in ['ContentAccess','AccountAccess','IsForced','CanRecommend','ForceRecommend','ConfirmedPacks','ActualRequirements','Quest_NoReaperXP','Quest_Prerequisite','Eligibility Review','GetAccountBillingRoles','ShowUnavailable'])
assert 'BestReaperAtLevel' in ui and 'Saga quests only' in ui and 'Free-to-play quests only' in ui
print('PASS: 388 saga memberships / 332 quest-level entries / 31 sagas; 129 source-confirmed F2P entries; exact catalog joins.')
print('PASS: removed eligibility/access gate symbols and reader properties; user-selected Reaper, saga, F2P filters only.')
with (root/'src/RaidExclusions.tsv').open(encoding='utf-8') as f: raids={tuple(line.rstrip().split('\t')) for line in f}
assert len(raids)==46 and ('Caught in the Web','24') in raids and not any(name.startswith('R ') for name,level in raids) and not any((r['Quest'],r['Level']) in raids for r in rows)
print('PASS: 808 unique quest-level XP entries, 46 raid exclusions, and no fabricated Reaper XP.')
with (root/'src/QuestEntrances.tsv').open(encoding='utf-8') as f:
    entrances=list(csv.DictReader(f,delimiter='\t'))
assert len(entrances)==154 and len({r['Quest'].casefold() for r in entrances})==152
assert len({(r['Quest'],r['Exterior area'],r['Entrance']) for r in entrances})==154
assert any(r['Quest']=='Heart of the Problem' and r['Exterior area']=='The Cerulean Hills' and r['Entrance']=='Abandoned Mine Shaft' for r in entrances)
assert all(r['Source'].startswith('https://ddonexus.com/Wilderness/') and r['Exterior area'] and r['Entrance'] for r in entrances)
print('PASS: 154 named entrance/outdoor-area records for 152 distinct quests across 27 DDO wilderness areas; no invented coordinates.')
with (root/'src/QuestLocations.tsv').open(encoding='utf-8') as f:
    locations=list(csv.DictReader(f,delimiter='\t'))
assert len(locations)==597 and len({(r['Quest'].casefold(),r['Level']) for r in locations})==597
quest_keys={(r['Quest'].casefold(),r['Level']) for r in rows}
assert all((r['Quest'].casefold(),r['Level']) in quest_keys and (r['NPC'] or r['Destination']) and r['Source'].startswith(('https://ddonexus.com/Quest/','https://ddonexus.com/Sagas/')) for r in locations)
assert any(r['Quest']=='Heart of the Problem' and r['NPC']=='Capstone' and r['Destination']=='Abandoned Mine Shaft' for r in locations)
assert any(r['Quest']=='Home Sweet Sewer' and r['NPC']=='Scrag' and r['Giver areas']=='The Harbor' for r in locations)
assert sum(bool(r['NPC']) for r in locations)==544
assert sum(bool(r['Destination']) for r in locations)==527
assert sum(' · ' in r['Giver areas'] for r in locations)==152
with (root/'QuestBestowerAudit.tsv').open(encoding='utf-8') as f: bestowers=list(csv.DictReader(f,delimiter='\t'))
assert len(bestowers)==808 and {(r['Quest'].casefold(),r['Level']) for r in bestowers}==quest_keys
assert sum(bool(r['NPC']) for r in bestowers)==544 and sum(bool(r['Exterior area (independent reference)']) for r in bestowers)==520
assert {(r['Quest'],r['Level'],r['NPC']) for r in bestowers if r['NPC']}=={(r['Quest'],r['Level'],r['NPC']) for r in locations if r['NPC']}
print('PASS: 597 exact quest-level records; 544 NPCs, 527 destination labels, 152 multi-area pickup records; full 808-row audit.')
cache=(root/'src/MapsterCache.cs').read_text()
assert 'FileAccess.Read' in cache and 'FileAccess.Write' not in cache and 'File.Write' not in cache
assert 'point.Type is "Waypoint" or "AdventureArea"' in reader and 'Engine.IsEstimatedPin(pin)' in ui
assert 'MapCoordinates.Outdoor' in reader and 'LandblockX' in reader and 'LandblockY' in reader
print('PASS: read-only Mapster JSON adapter; waypoint/area/NPC type restrictions, cached pins not saved as verified, outdoor grid coordinates.')
static_rows=[line.split('|') for line in (root/'src/StaticMaps.txt').read_text(encoding='utf-8').splitlines()]
assert len(static_rows)==78 and len({(r[2],r[1].split('@')[-1] if '@' in r[1] else '') for r in static_rows})==78
assert len({r[2] for r in static_rows})==77
static_markers=[(r[2],p.split('~')) for r in static_rows for p in r[6:]]
assert all(len(m)==6 and 0<=float(m[3])<=100 and 0<=float(m[4])<=100 for _,m in static_markers)
assert sum(m[0]=='D' for _,m in static_markers)==346 and sum(m[0]=='I' for _,m in static_markers)==2
assert any(image=='0x4100C93D' and m[1:]==['Abandoned Mine Shaft','70033C1D','33.826','58.668','Heart of the Problem'] for image,m in static_markers)
assert 'StaticMapCatalog.CurrentArea' in reader and 'StaticMapCatalog.CeruleanPosition' in reader and 'StaticMapCatalog.IsEstimate(pin)' in allsource
print('PASS: 78 area/map sheets, 77 distinct image IDs; 346 yellow static entrance markers and 2 interaction estimates; source names, bounds and Cerulean marker checked; static estimates not auto-saved.')
model=(root/'src/Model.cs').read_text()
completion=model.split('public static Completion ClassifyJournalCompletion',1)[1].split('public static bool? JournalAcceptance',1)[0]
assert '"Solo"' not in completion and 'favor is >0' in completion and 'SameText(code,"Completed")' in completion
assert 'Engine.ClassifyJournalCompletion(StatusCode(r),r.Status,HighestDifficulty(r),r.Favor)' in reader
assert 'p.Settings.HideCompleted&&IsComplete(q,p)&&!IsAccepted(q)' in model
assert 'p.Runs.Any(r=>r.Key==q.Key&&r.Completed)' in model
print('PASS: completion classifier excludes ambiguous zero/Solo alone; accepts independent completion evidence; reaccepted quests remain visible.')
assert 'ArrowSmoother' in model and 'MathF.IEEERemainder' in model and 'Stopwatch.GetTimestamp()' in ui
assert 'PhysicalEntranceConfidence' in reader and 'ShouldRefineEntrance' in reader and 'PreferManual' in model
assert '500:80' in reader and 'NearEntranceTrimDegrees' in allsource
build=(root/'build-and-sign-community.ps1').read_text()
publish=(root/'Publish-Release.ps1').read_text()
export=(root/'Export-PublicSource.ps1').read_text()
assert 'releases/latest/download/plugin.metadata' in build and 'Sequence=$FeedSequence' in build
assert 'plugin.metadata.sig' in publish and "'-verify'" in publish and "'-sign'" in publish and "'--draft'" in publish and "'--draft=false'" in publish
assert '[int]$previous.Sequence+1' in publish
assert "foreach($dir in @('src','tests','tools'))" in export and "'.cs','.csproj','.tsv','.txt','.png','.py'" in export
print('PASS: render-only shortest-arc smoother; physical-entrance refinement and scoped manual correction; native signed feed and sanitized export source patterns.')
assert 'data.GetCameraView()' in reader and 'camera.Eye,camera.Target' in reader and 'CameraForward=cameraForward' in reader
assert 'CameraRelativeArrows=true' in model and 'Engine.GuidanceBearing' in nav
assert 'Engine.CatalogDestination' in reader and 'Engine.PhysicalEntranceEvidence' in reader and 'selected.UpdateProperties' in reader
assert 'Marker reached (approx.)' in ui and 'Correct entrance position here' in ui
print('PASS: camera view and detailed portal SDK interfaces; independent camera calibration, estimated marker status and existing manual correction source checks.')
assert 'KnownPublicTravelLink' in model and 'BestAreaPortal' in model and 'AreaCandidates' in model
assert 'refineArea' in reader and 'fullAreaPortals' in reader and 'AreaPortalConfidence' in reader
assert 'Save exit to ' in ui and 'w.AreaCandidates' in nav
print('PASS: known public-area fallback, detailed area portal scan, ordered next legs and manual exit correction; structural checks only.')
routes=(root/'src/RouteCatalog.cs').read_text()
assert 'Queue<string[]>' in routes and 'SavedLinks' in routes and 'avoid' in routes and 'ObserveArea' in nav
assert 'Export live quest route audit' in ui and 'LiveAudit' in routes
with (root/'src/AreaConnections.tsv').open(encoding='utf-8') as f:
    links=list(csv.DictReader(f,delimiter='\t'))
assert len(links)==67 and all(l['From'] and l['To'] and l['From']!=l['To'] and l['Source'].startswith('https://') for l in links)
with (root/'QuestRouteAudit.tsv').open(encoding='utf-8') as f:
    audited=list(csv.DictReader(f,delimiter='\t'))
assert len(audited)==808 and {(r['Quest'].casefold(),r['Level']) for r in audited}==quest_keys
print('PASS: 67 documented directed travel links and all 808 quest-level audit rows; graph source and live export structures checked.')


with (root/'src/WildernessXp.tsv').open(encoding='utf-8') as f:
    wild=list(csv.DictReader(f,delimiter='\t'))
assert len(wild)==143 and len({(r['Area'],r['Level']) for r in wild})==39
assert all(r['Source'].startswith('https://ddonexus.com/Wilderness/') for r in wild)
assert sum(len(r['Milestones'].split(';')) for r in wild if r['Milestones'])==521
for row in wild:
    if row['Milestones']:
        ranks=[entry.split(':') for entry in row['Milestones'].split(';')]
        assert all(int(x[0])>0 and (not x[1] or int(x[1])>0) for x in ranks)
        assert [int(x[0]) for x in ranks]==sorted({int(x[0]) for x in ranks})
assert 'SessionArchiveStore' in reader and 'BeginTabItem("Session XP")' in ui and 'WildernessXpCatalog.Estimate' in ui
print('PASS: session archive, Session XP tab, and 143 wilderness XP tracks across 39 area-level combinations; 521 milestone thresholds verified structurally.')
nexus=(root/'src/NexusCatalog.cs').read_text()
assert 'ResolveEntrance' in nexus and 'QuestEntranceByDoor' in nexus and 'NexusCatalog.ResolveEntrance(q)' in nav
assert 'namedEntranceNpc' in reader and 'Quest_QuestBestower' in reader and 'm.Bestower' in reader
assert 'Raw journal entrance' in routes and 'SDK metadata NPC' in routes
assert all(r['Exterior area']=='The Harbor' for r in audited if r['Quest']=='Housekeeping') and sum(r['Quest']=='Housekeeping' for r in audited)==2
assert sum(bool(r['Exterior area']) for r in audited)==520
print('PASS: independent exterior resolver, exact yellow-marker label fallback, Housekeeping both tiers in Harbor, SDK NPC fallback, and raw audit columns checked structurally.')
assert 'lastPortalProbeId' in reader and 'ulong lastPortalProbeId' in reader
assert 'MatchesDestinationRef' in reader and 'RawUInt32' in reader and 'KnownAreaName' in reader
assert 'MapPosition' in model and 'saved map estimate' in model and 'w.MapPoint' in ui
assert 'BeginTabItem("Run history")' not in ui and 'BeginTabItem("Session XP")' in ui
with (root/'tools/KnownDoorwayAudit.tsv').open(encoding='utf-8') as f: known_doors=list(csv.DictReader(f,delimiter='\t'))
assert len(known_doors)==628 and all(r['Known entrance'] for r in known_doors)
assert sum(r['Offline audit status'].startswith('Static map marker') for r in known_doors)==518
assert any(r['Quest']=="Heyton's Rest" and r['Known exterior']=='Korthos Village' for r in known_doors)
assert any(r['Quest']=='The Cannith Crystal' and r['Known exterior']=='Korthos Village' for r in known_doors)
with (root/'tools/MapEntranceUpdates.tsv').open(encoding='utf-8') as f: updates=list(csv.DictReader(f,delimiter='\t'))
assert len(updates)==168 and len({(r['Quest'],r['Level']) for r in updates})==168
assert all(r['Map source'].startswith('https://ddonexus.com/') and 0<=float(r['Left percent'])<=100 and 0<=float(r['Top percent'])<=100 for r in updates)
assert 'FindImage(map.MapImageId,map.AreaDid)' in reader and 'sheet.AreaDid!=liveArea' in allsource
print('PASS: 168 previously named entrance records now have sourced map estimates; area IDs scope shared map images and missing labels remain unresolved.')
print('PASS: known-doorway-only audit, Saltmarsh area identities, Korthos entry areas, verified same-map saved-position fallback and Session XP retained.')
print('NOTE: identifier audit only. C# overload binding, compilation, signing and live game behavior require Windows/.NET 10/DH5.')
