"""Audit only existing named entrances. No attempt to invent unknown doors or positions."""
import csv,re
from collections import Counter,defaultdict
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def read(path):
    with path.open(encoding='utf8') as f:return list(csv.DictReader(f,delimiter='\t'))
def key(s):return re.sub(r'[^a-z0-9]','',re.sub(r'^the ','',s.casefold().strip()))
def area(s):return key(re.sub(r' \((heroic|epic|legendary)\)$','',s,flags=re.I))
def door(s):
    k=key(re.sub(r'^(entrance to |enter: |enter |portal to )','',s,flags=re.I))
    return {'housefrombeyond':'hutfrombeyond','wildernesscampsite':'campsite'}.get(k,k)
markers=[]
for line in (ROOT/'src/StaticMaps.txt').read_text().splitlines():
    a,slug,image,w,h,scale,*entries=line.split('|')
    for field in entries:
        t,n,did,x,y,quests=field.split('~')
        if t not in ('D','I'):continue
        assert n and 0<=float(x)<=100 and 0<=float(y)<=100
        markers.append((a,slug,image,n,did,x,y,quests.split(';') if quests else []))
assert len(markers)==348
named=[r for r in read(ROOT/'QuestRouteAudit.tsv') if r['Entrance']]
results=[];counts=Counter()
for q in named:
    a=q['Exterior area'];n=q['Entrance']
    associated=[m for m in markers if a and area(m[0])==area(a) and any(key(v)==key(q['Quest']) for v in m[7])]
    labels=[m for m in markers if a and area(m[0])==area(a) and door(m[3])==door(n)]
    if q['Exterior reference conflict']:status='Conflicting exterior references - reject'
    elif not a:status='Named door; exterior not independently documented'
    elif labels or associated:status='Static map marker matches exact exterior + label/quest'
    else:status='Named exterior/door; live or saved location needed'
    candidates=associated or labels
    counts[status]+=1
    results.append([q['Quest'],q['Level'],n,a,status,len(candidates),' · '.join(sorted({m[2] for m in candidates})),q['Entrance source']])
with (ROOT/'tools/KnownDoorwayAudit.tsv').open('w',encoding='utf8',newline='') as f:
    w=csv.writer(f,delimiter='\t',lineterminator='\n');w.writerow(['Quest','Level','Known entrance','Known exterior','Offline audit status','Matching static markers','Map image IDs','Source']);w.writerows(results)
print(f'Checked {len(named)} previously named quest-level entrance records and {len(markers)} existing static doorway markers.')
for label,count in counts.items(): print(count,label)
print('No unknown doorway names were researched or added.')
