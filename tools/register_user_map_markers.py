"""Register factual marker locations from supplied annotated maps to known Nexus map sheets.
Only fit axis-aligned affine transforms when at least three independently matched anchors agree.
No map artwork is stored or distributed. Coordinates are estimates, not terrain paths.
"""
import csv,itertools,math,re,sys
from pathlib import Path
root=Path(__file__).resolve().parents[1]
path=root/'src/WildernessNavigation.tsv'
rows=list(csv.DictReader(path.open(),delimiter='\t'))
fields=list(rows[0])
# anchor substring, x/y on supplied image; marker name, x/y, optional named exterior door
maps={
"Ataraxia's Haven":(
 [('rocky beach',610,870),('deadly gazebo',1083,850),('destroyed building',339,587),("scrounger's canyon",558,696),('cackling canyon',992,929),('rock totem',895,967),('lighthouse',330,946),('wildman cave',906,806),('mineshaft IV',692,640),('smugglers hollow',360,798)],
 [('Schenker',774,350),('Schenker',834,374),('Schenker',885,471),('Kithba',481,397),('Kithba',433,498),('Goregra',884,989),('Goregra',946,777),('Goregra',764,865),('Dulk',590,612,'Scrag Cave'),('Bestore',782,318,'Ocean Cave'),('Bororo',792,595,'Mining Cave'),('Hellgut',305,377,'Arena Ruins'),('Mirot',900,805,'Wildman Cave'),('Arboth',304,377),('Dranem',1072,851)]),
"Korthos Island":(
 [('tree of sacrifice',653,550),('algid falls',669,826),('watchful vigil',595,719),('dilapidated aqueduct',691,1027),("adventurer's camp",795,945),('shrine to the devourer',971,900),('sahuagin overlook',778,493),('ventilation shaft',475,483),('abandoned Cannith',248,801),('decrepit catacombs',666,1087),('Cannith aqueduct',865,750),("misery's peak",961,1196)],
 [('Vekz Spluhr',789,475),('Cicic',926,1000),('Zeer',638,991)]),
"Sorrowdusk Isle":(
 [('ogre camp',386,695),("spider's nest",138,775),('ancient ruins',805,692),('scorpion swarm',788,455),('troll sacred place',986,412),('overgrown corridor',588,516),('iron mines',383,520),('ogre cave',242,661),("Lord Grust's Cave",337,784),('hellhound den',785,726),('troll dungeon',1090,480),("Grey Moon's den",1156,464),('temple outpost',792,464),('Sorrowdusk Temple',549,542)],
 [('Kurmer',246,661,'Ogre Cave'),('Barxer',332,784,"Lord Grust's Cave"),('Teargon',782,726,'Hellhound Den'),('Rhath',792,444),('Noozer',973,412),('Kremen',1314,456,'Troll Lair'),('Furley',1085,480,'Troll Dungeon'),('Vermilo',590,510),('Saate',422,334,'Wight Lair'),('Thanolin',435,328)]),
"The Red Fens":(
 [('Raveneye village',1170,550),('top of the ziggurat',715,702),('inlet overlook',580,306),('mudpot',333,767),('giant mushroom forest',553,751),('great red tree',968,1030),('dank cave',1063,543),('hidden waterfall',712,1176),('highest mushroom',567,676),('lone adventurer',1014,850),('hunting platform',782,955)],
 [('Gorger',1283,777),('Beacon',1020,823),('Sharkbiter',1063,543,'Dank Cave'),('Fencreeper',520,816),('Crooktooth',571,969),('Mudfoot',224,789),('Riptide',654,537),('Chokebriar',699,1193),('Anogoreth',973,1019),('Kar Xyr',794,827),('Nab Ren',727,714),('Vyx Ka',1079,552)]),
"Ruins of Gianthold":(
 [('Fields of Immolation',524,1189),('Gate of Shavarath',278,1295),('Crystal Spin Peak',535,973),('Aurum Supply Depot',625,541),("Gnoll's Breath Ridge",1344,889),('Bleeding Rock Falls',1204,594),('Beast And The Brothers',1120,1017),('Brother Who Holds The Horn',799,1529),('Doomed Brother',994,1645),('Father Victorious',1580,1289),("Storm's Heart Summit",1107,1501),('entrance to the Crucible',1439,489),('entrance to the Prison',635,726),('entrance to the Madstone',1339,1719),('entrance to the Aurum',256,509),('entrance to the Hobgoblin',1567,537),('entrance to the Minotaur',806,1729),('entrance to the Orc',1327,506),('entrance to the Rakshasa',890,554),('entrance to the Troll',1001,1756)],
 [('Brazwold',890,719),('Ragath',890,719),('Xilic',270,1275),('Yaga Cracked-Bow',1334,861),('Uthger',1229,1480),('Tarmor',769,1707),('Captain Two-Stone',1472,854),('Lord Jax',754,1308),('Lord Cirrus',1162,1481),('Clan-chief Ogh',1422,1294)]),
"Vale of Twilight":(
 [('Entrance to Meridia',826,991),('Eastern Aqueduct Memorial Pillar',442,482),('Crimson Foot Collapsed Hive',453,635),('Vista',316,1580),('Quarry Bluff',911,1520),('Abandoned Mine Shaft',825,1530),('Floating Bridge',1259,1033),('Fallen Ancient',1378,1168),('Overlook',1708,869),('Central Camp',1498,680),('Wading Pool',1597,576),('Trench',1217,867),('Den of Obscurity',505,1590),('Crimson Foot Hive',863,759),('Twilight Canyon',1822,1018),('Fallen Temple',1650,587),('Eladrin Stronghold',1084,356)],
 [('spider ambush',469,640),('Brynleifur',482,375),('Kwaeshon',849,486),('Pukru',417,800),('Jukree',810,720),('Lykomedes',426,1546),('Fiendish Bat Swarm',825,1534),('Rochussen',592,1371),('Osaran',1688,354),('Halphire',838,1415),('Laurolle Ehouarn',1156,1344),('Johanie Muhurrem',1758,1447),('Rukili Bahena',1558,1515),('Ghelere',1679,1578),('portal to Shavarath',1406,416),('Zackori Nugroho',367,1301),('Smaragdus',1855,725),('Utheseen',1490,679)]),
"Three-Barrel Cove":(
 [('Cutlass Falls',1343,319),('Lady Luck',901,764),('Bazaar Crescent',369,1003),("Admiral Ancker's Encampment",887,438),("Crow's Nest",1053,1367),('Rotten Shark',304,289),('massive archway',491,1232),('Orc Pirate Stronghold',1443,825),('Sea Witch',1076,1427),('Wheeping Cove',910,1293),("Garl's Tomb",1012,846),('Fire Caves',1508,435),("Scoundrel's Run",695,342),("Goldhorn's Repository",387,498),("Rackam's Trial",754,774)],
 [('Ilmarin Tychonn',1299,210),('Dybesh Relix',686,997),('Hafgrim Moonhowler',1409,641),('Scorchtusk',1381,1387),('Captain Dustdyn',1448,835),('Chortle',703,830),('Lacerator',779,1286),('Vitia',479,450),('Thrum',480,305),('Brine',348,803),('Dulse',368,1329),('Admiral Ancker',905,440),('Cannoneer Strinati',868,1102),('Ithun Orenah',1289,450)]),
"The Subterrane - Central":(
 [('Bazaar Ritual Site',608,1170),('Halls of Lunacy',878,802),('devil Fortress of Shavarath',476,474),('Portal to the Battleground',514,592),('Throne of the Ancients',1083,559),('Subterrane - East',1134,779)],
 [('Baktazudes',936,835),('Nuthdronu',716,1192),('Kassask',585,748),('Garamol',1107,584),('Kalbir',784,825),('Spider Queen',784,805),('Tarethru',869,989)]),
"The Subterrane - East":(
 [('Gate of Insanity',785,365),('Madness Aperture',607,480),('Portal to Dementia',741,704),('Subterrane - Jorasco',1013,960),('Beholder Hermitage',920,934)],
 [('Iograxllozx',650,910),('Fire Fiend',826,388),('Render of Madness',585,457),('Xithzul',756,713),('Frost Fiend',225,1181)]),
"The Underdark (Epic)":(
 [('portal gate to Sschindylryn',1015,1195),('Boneyard',1158,1242),('Daycrystals',739,1337),('Cave of the Elements',774,1207),("Dragon's Roost",1290,536),('Spider Hatchery',1576,487),('Tranquility Grove',1655,801),('Riz Malag portal',474,1018),("Nessaleesa's Garden",1270,683),('Grand Waterfall',1010,633),('source of the Demon infestation',270,893)],
 [("Ha'arlax",359,1252),('Ihlazur',266,919),('Chorzan',670,951),('Wayfaring Drider',1192,486),('Hastruun',874,1240),('Hastruun',837,1305),('Hastruun',973,1344),('Uxyndar',598,927),('Phinrae Szind',1179,1214),("last priestess",1386,697),('Uthimez',1727,694),('Banister',1092,1060),('Dimaya',962,1281),('Atrezt',1673,397),('She Who Hunts Among Stones',1271,706),('Ygglyshek',313,1061),('Qlogru',557,1342),('Massrak',826,547),('Kressp',816,374),('Micahrastir',1289,518),('Agathea',1435,1029)]),
"Orchard of the Macabre":(
 [('Doomsphere Tower',336,1179),('flesh maker tower',519,457),('high priest tower',1712,1379),('inferno tower',1557,438),('Stones of Slaughter',1412,1401),('Bone Yard',346,737),('Slaughtergrounds',326,1377),('Overwatch Point',564,743),('Fell Isle',964,1127),('Shadow Plots',1295,1668),('Family Burial Grounds',1742,437),('Inferno of the Damned',1711,737),("Doomsphere's Haunt",332,1446),("Flesh Maker's Laboratory",336,388),('Desecrated Temple of Vol',1489,1639),('Underground Pass',655,1102),("Pyttan's Tomb",506,1467),('Western Crypts',307,966),('Northern Crypts',1023,408),('Eastern Falls',1779,941),('Eastern Crypts',1304,1381),('Burial Chamber',1791,1688)],
 [('Carcass Eaters',343,737),('Parcae',419,1112),('Parcae',337,1203),('Tahareh',437,1285),('Tahareh',514,1340),('Firenze',1215,840),('Firenze',1350,1029),('Palmis Samit',1663,1549),('Palmis Samit',1693,1624),('Otvos Gisun',1798,921,'Eastern crypt entrance'),('Otvos Gisun',1776,943,'Eastern crypt entrance'),('Madellia Braelon',1283,1356,'Eastern crypt entrance'),('Madellia Braelon',1326,1478,'Eastern crypt entrance'),('Madellia Braelon',1162,1392,'Eastern crypt entrance'),('Cymon Durosom',1048,359,'Northern crypt entrance'),('Cymon Durosom',1091,468,'Northern crypt entrance'),('Huckaby Isable',658,1103,'Underground Pass'),('Zombie Train',470,643),('Radhnik Odeen',1699,1719),('Edeva Yllka',1680,499),('Edeva Yllka',1746,437),('Quinny',1788,1688,'Burial Chamber'),('Gwennaelle Ruchelia',259,863,'Western crypt entrance'),('Gwennaelle Ruchelia',374,869,'Western crypt entrance'),('Gwennaelle Ruchelia',352,1025,'Western crypt entrance'),('Pyttan Ayrienne',511,1467,"Pyttan's Tomb")]),
"Aussircaex's Valley":(
 [("Aussircaex's Valley",518,354),('Dragon Landing Ledge',471,1045),("White Dragon's Sanctuary",346,1158)],
 [('Ru[w]enzori',668,655),('Erown',296,832),('Portal to Risia',793,953)]),
"Devil Battlefield":(
 [("Devils' Spine ridge",756,1012),('Citadel atop',378,1157),('Genesis Point base',391,1032),('Flayed Lands',309,922),("Third Legion's Redoubt",1070,865),('Hall of the Third Legion',1198,958),('Shattered Ruins',1069,775),('The Neck',524,988),('Amrath Crater Overlook',1278,615),('Iron Maw Overlook',950,510),('Gullet trenches',680,704),('Shrine to the High Council',783,505),('Outer Wall gate',607,742),('Tower of Despair',523,498)],
 [('Firefang',649,433),('Blackpaw',566,455),('Agrad oxes',604,480),('Demoncrusher',718,554),('Makari',895,529),('Grumnuk',972,545),('Bone Breaker',896,568),('Aspidon',572,766),('Redtooth',370,833),('Lysson',311,875),('Gatesmasher',624,889),('Armisos',1256,795),('Aima',1077,1008),('Kalon',494,1097)]),
}
def fit(pairs):
    # Separately fit x and y, use all agreeing anchors after seed from two.
    def line(part,i):
        xx=[r[i] for r in part];yy=[r[i+2] for r in part];a=sum(xx)/len(xx);b=sum(yy)/len(yy)
        den=sum((x-a)**2 for x in xx)
        if den<1:return None
        m=sum((x-a)*(y-b) for x,y in zip(xx,yy))/den
        return m,b-m*a
    best=None
    for sample in itertools.combinations(pairs,2):
        x=line(sample,0);y=line(sample,1)
        if not x or not y or x[0]<=0 or y[0]<=0:continue
        good=[r for r in pairs if math.hypot(x[0]*r[0]+x[1]-r[2],y[0]*r[1]+y[1]-r[3])<=2.3]
        if len(good)<3:continue
        x=line(good,0);y=line(good,1)
        if not x or not y:continue
        rms=math.sqrt(sum((x[0]*r[0]+x[1]-r[2])**2+(y[0]*r[1]+y[1]-r[3])**2 for r in good)/len(good))
        score=(len(good),-rms)
        if best is None or score>best[0]:best=score,x,y
    return best
# Objective names are local reference facts, not guessed display names. Source file is supplied by user.
if len(sys.argv)!=2: raise SystemExit('Usage: python register_user_map_markers.py <WildernessObjectives.tsv>')
objective_path=Path(sys.argv[1])
objectives=list(csv.DictReader(objective_path.open(),delimiter='\t'))
added=[]
for area,(anchors,markers) in maps.items():
    src=[r for r in rows if r['AreaTier']==area and r['Type']=='explorer']
    pairs=[]
    for word,x,y in anchors:
        matches=[r for r in src if word.lower() in r['Objective'].lower()]
        if len(matches)==1:pairs.append((x,y,float(matches[0]['LeftPercent']),float(matches[0]['TopPercent'])))
    result=fit(pairs)
    if not result or result[0][0]<max(3,len(pairs)*.5):
        print('UNREGISTERED',area,len(pairs));continue
    (count,neg),xx,yy=result
    base=src[0]
    print('REGISTERED',area,count,'of',len(pairs),'RMS',round(-neg,2))
    for name,x,y,*door in markers:
        matches=[r for r in objectives if r['AreaTier']==area and r['Type']=='rares' and re.search(re.escape(name),r['Objective'],re.I)]
        if len(matches)!=1:print('  unresolved name',name);continue
        px=xx[0]*x+xx[1];py=yy[0]*y+yy[1]
        if not(0<=px<=100 and 0<=py<=100):continue
        obj=matches[0]['Objective']
        if any(r['AreaTier']==area and r['Type']=='rares' and r['Objective']==obj and r['MapImageDID']==base['MapImageDID'] and abs(float(r['LeftPercent'])-px)<1 and abs(float(r['TopPercent'])-py)<1 for r in rows+added):continue
        confidence='User map aligned estimate; candidate spawn'+('; exterior door: '+door[0] if door else '')
        added.append(dict(AreaTier=area,Type='rares',Objective=obj,AreaDID=base['AreaDID'],MapImageDID=base['MapImageDID'],Width=base['Width'],Height=base['Height'],LeftPercent=f'{px:.3f}',TopPercent=f'{py:.3f}',MarkerType='User map',Caption=door[0] if door else name,Confidence=confidence,Source='User-supplied annotated map; registered to existing DDO Nexus marker anchors'))
if added:
    with path.open('a') as output:
        writer=csv.DictWriter(output,fieldnames=fields,delimiter='\t',lineterminator='\n')
        writer.writerows(added)
print('Added',len(added))
