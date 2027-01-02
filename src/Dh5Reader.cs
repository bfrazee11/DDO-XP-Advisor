using System.Collections.Concurrent;
using System.Numerics;
using VoK.Sdk;
using VoK.Sdk.Ddo;
using VoK.Sdk.Ddo.Enums;
using VoK.Sdk.Enums;
using VoK.Sdk.Properties;

namespace DDO.XPAdvisor;

// Read-only adapter. Observes normal game events, never sends input or modifies game state.
internal sealed class Dh5Reader : IDisposable {
    readonly IDdoGameDataProvider data;
    readonly MapsterCache mapster;
    readonly SessionArchiveStore archive;
    sealed record SessionCheckpoint(Character Owner,SessionSummary Summary);
    SessionCheckpoint? checkpoint;
    string sessionStorageWarning="";
    public string SessionStorageWarning=>Volatile.Read(ref sessionStorageWarning);
    void Persist(SessionCheckpoint entry,bool finish){
        try{
            archive.Save(entry.Owner,finish?entry.Summary with{EndedAt=DateTime.UtcNow}:entry.Summary);
            Volatile.Write(ref sessionStorageWarning,"");
        }catch(Exception ex){Volatile.Write(ref sessionStorageWarning,"Session save failed: "+ex.Message);}
    }
    int useMapster=1;
    public void SetUseMapsterCache(bool enabled)=>Volatile.Write(ref useMapster,enabled?1:0);
    readonly CancellationTokenSource stop=new();
    readonly ConcurrentQueue<(string Key,long Epoch,RawQuest[] Rows)> journals=new();
    readonly ConcurrentQueue<(string Key,long Epoch,RawRun Run)> reports=new();
    readonly ConcurrentQueue<(string Key,Run Run)> output=new();
    readonly Dictionary<(uint,uint?),Meta> cache=new();
    readonly Dictionary<uint,string> areaNames=new();
    Snapshot snapshot=Snapshot.Empty();
    long epoch, areaEpoch;
    int resetSessionRequested;
    public void RequestSessionReset()=>Interlocked.Exchange(ref resetSessionRequested,1);
    NavigationTarget? target;
    string socialArea="";
    long socialAreaEpoch=-1;
    World? lastScan;
    string fullScanKey="";DateTime fullScanAt=DateTime.MinValue;Pin? fullEntrance; EntranceCandidate[] fullAreaPortals=[];
    ulong lastPortalProbeId; DateTime lastPortalProbeAt=DateTime.MinValue;
    long lastScanEpoch=-1;
    uint lastScanImage;
    int partyMode;
    public void SetPartyMode(PartyMode mode)=>Volatile.Write(ref partyMode,(int)mode);
    volatile bool disposed;
    public Snapshot Current=>Volatile.Read(ref snapshot);
    public bool TryRun(out (string Key,Run Run) run)=>output.TryDequeue(out run);
    public static string IdentityKey(Character c)=>c.Server+"|"+c.Id;
    string? IdentityNow() {
        try {ulong? id=data.GetCurrentCharacterId();string? server=data.GetServerName();return id is >0 and <ulong.MaxValue&&!string.IsNullOrWhiteSpace(server)?server+"|"+id.Value:null;}
        catch{return null;}
    }
    sealed record RawQuest(uint Did,int Level,string Name,string Arc,string Npc,string Location,string Entrance,
        string Status,int? StatusCode,uint? Highest,uint? JournalDid,uint? Group,int? Favor,uint? Progress,uint? Goal);
    sealed record RawRun(string Name,int? Level,uint? Diff,int? Skull,string Experience,int? Base,int? Total,int? Reaper,double? Minutes,DateTime At,PartyMode Party);
    sealed record Meta(bool Read,uint[] Aliases,int? Base,int? EpicBase,double? Minutes,bool NonDungeon,bool Raid,bool Slayer,WildernessKind Wilderness,uint[] DestinationDids,string Bestower="");
    public Dh5Reader(IDdoGameDataProvider data,IDdoEventProvider events,MapsterCache mapster,SessionArchiveStore archive){
        this.data=data;this.mapster=mapster;this.archive=archive;
        events.OnLogin?.AddHandler(_=>Reset("Character changed"));
        events.OnLogout?.AddHandler(()=>Reset("Logged out"));
        events.OnMapAreaChange?.AddHandler(_=>{Interlocked.Increment(ref areaEpoch);Volatile.Write(ref snapshot,Current with{World=World.Empty});return Task.CompletedTask;});
        events.OnAllStoryQuestRecords?.AddHandler(records=>{
            if(disposed)return Task.CompletedTask;
            try{
                long e=Volatile.Read(ref epoch);string? key=IdentityNow();if(key==null||records==null)return Task.CompletedTask;
                var list=records.Where(r=>r!=null&&r.QuestDid!=0&&r.QuestLevel<=100&&!string.IsNullOrWhiteSpace(r.QuestName))
                    .Select(r=>new RawQuest(r.QuestDid,(int)r.QuestLevel,r.QuestName??"",r.AdventureName??"",r.BestowedBy??"",
                        r.Location??"",r.TakesPlaceIn??"",r.CurrentStatus??"",r.QuestStatus,r.HighestDifficultyCompleted,r.QuestJournalDid,r.GroupSize,r.CurrentFavor,r.ObjectiveProgress,r.ObjectiveGoal))
                    .Take(10000).ToArray();
                if(key==IdentityNow()&&e==Volatile.Read(ref epoch)&&list.Length>0)journals.Enqueue((key,e,list));
            }catch{ /* ignore malformed event */ }
            return Task.CompletedTask;
        });
        events.OnQuestExperienceReport?.AddHandler(r=>{
            if(disposed)return Task.CompletedTask;
            try{
                long e=Volatile.Read(ref epoch);string? key=IdentityNow();
                if(key!=null&&r!=null&&r.IsCompleted&&e==Volatile.Read(ref epoch)){
                    var run=new RawRun(r.QuestName??"",r.QuestLevel,r.Difficulty,r.ReaperSkullLevel,r.ExperienceType.ToString(),
                        r.BaseXp,r.TotalXp,r.TotalReaperXp,r.CompletionTime?.TotalMinutes,r.ReceivedUtc.Year>2000?r.ReceivedUtc:DateTime.UtcNow,(PartyMode)Volatile.Read(ref partyMode));
                    if(key==IdentityNow())reports.Enqueue((key,e,run));
                }
            }catch{}
            return Task.CompletedTask;
        });
        _=Task.Run(Loop);
    }
    Task Reset(string status){Interlocked.Increment(ref epoch);Volatile.Write(ref snapshot,Snapshot.Empty(status));return Task.CompletedTask;}
    public void RequestRouteRecheck(){Interlocked.Increment(ref areaEpoch);Volatile.Write(ref snapshot,Current with{World=World.Empty});}
    int refreshMs=80;
    public void SetRefresh(int ms)=>Volatile.Write(ref refreshMs,Math.Clamp(ms,80,1000));
    public void SetWorldTarget(NavigationTarget? value){
        var prior=Volatile.Read(ref target);
        Volatile.Write(ref target,value);
        if(prior?.QuestKey!=value?.QuestKey||prior?.Accepted!=value?.Accepted||prior?.SeekNpc!=value?.SeekNpc||prior?.EntranceArea!=value?.EntranceArea)RequestRouteRecheck();
    }
    static bool Equal(string? a,string? b)=>string.Equals(a?.Trim(),b?.Trim(),StringComparison.OrdinalIgnoreCase);
    static string StatusCode(RawQuest r)=>r.StatusCode.HasValue?((QuestStatus)unchecked((uint)r.StatusCode.Value)).ToString():"";
    static string HighestDifficulty(RawQuest r)=>r.Highest.HasValue?((DifficultyType)r.Highest.Value).ToString():"";
    static Completion Status(RawQuest r)=>Engine.ClassifyJournalCompletion(StatusCode(r),r.Status,HighestDifficulty(r),r.Favor);
    static string CompletionEvidence(RawQuest r)=>
        $"Status code: {(r.StatusCode.HasValue?$"{StatusCode(r)} ({r.StatusCode.Value})":"not reported")}; highest difficulty: {(r.Highest.HasValue?$"{HighestDifficulty(r)} ({r.Highest.Value})":"not reported")}; current favor: {r.Favor?.ToString()??"not reported"}";
    static double? Num(IProperty? p){
        if(p==null)return null;
        return p switch {
            IUInt32Property u=>u.UInt32Value,
            IInt32Property i=>i.Int32Value,
            IInt64Property l=>l.Int64Value,
            IFloatProperty f=>f.FloatValue,
            IDoubleProperty d=>d.DoubleValue,
            IByteProperty b=>b.ByteValue,
            _=>p.Value switch{byte x=>x,ushort x=>x,uint x=>x,ulong x=>x,sbyte x=>x,short x=>x,int x=>x,long x=>x,
                float x=>x,double x=>x,bool x=>x?1:0,_=>null}
        };
    }
    static double? Prop(IPropertyCollection? p,DdoProperty id)=>Num(p?.GetProperty((uint)id));
    static int? PosInt(double? v,int max=100000000)=>v is double d&&double.IsFinite(d)&&d>=1&&d<=max&&Math.Truncate(d)==d?(int)d:null;
    static uint? Did(IProperty p){
        var n=Num(p);
        return n is double d&&d>65535&&d<=uint.MaxValue&&Math.Truncate(d)==d?(uint)d:null;
    }
    static bool NonEmpty(IProperty? p){
        if(p==null)return false;
        if(p is IArrayProperty a)return a.Properties?.Any(NonEmpty)==true;
        if(Num(p) is double d)return d!=0;
        if(p is IStringProperty s)return !string.IsNullOrWhiteSpace(s.StringValue);
        return true; // nonempty property of an unfamiliar representation
    }
    static string? Text(IProperty? p)=>p switch {
        IStringProperty v=>v.StringValue,
        IStringInfoProperty v=>v.Text,
        _=>p?.Value as string
    };
    static bool IsRaid(IPropertyCollection p)=>Prop(p,DdoProperty.Quest_GroupSizeType)==(uint)GroupSizeType.Raid||
        Prop(p,DdoProperty.Quest_MaxPartySize)>=12||Prop(p,DdoProperty.Quest_MinPartySize)>=12||NonEmpty(p.GetProperty((uint)DdoProperty.Quest_IsRaidOfTheWeek));
    static WildernessKind WildernessType(IPropertyCollection p)=>
        NonEmpty(p.GetProperty((uint)DdoProperty.Quest_Slayer))?WildernessKind.Slayer:
        NonEmpty(p.GetProperty((uint)DdoProperty.Quest_Explore))?WildernessKind.Explorer:
        NonEmpty(p.GetProperty((uint)DdoProperty.Quest_RareEncounter))?WildernessKind.Rare:WildernessKind.None;
    static bool IsSlayer(IPropertyCollection p)=>WildernessType(p)!=WildernessKind.None;
    static bool IsNonDungeon(IPropertyCollection p)=>NonEmpty(p.GetProperty((uint)DdoProperty.Quest_DAS_IsChallenge))||NonEmpty(p.GetProperty((uint)DdoProperty.Quest_IsHiddenObjective));
    static bool KnownQuestMetadata(IPropertyCollection p)=>p.GetProperty((uint)DdoProperty.Quest_Name)!=null||
        p.GetProperty((uint)DdoProperty.Quest_IsDungeonQuest)!=null||p.GetProperty((uint)DdoProperty.Quest_QuestBestower)!=null||
        p.GetProperty((uint)DdoProperty.Quest_Story_Quest_Uses_UI)!=null||p.GetProperty((uint)DdoProperty.Quest_StoryVector_Referenced_DID)!=null||
        p.GetProperty((uint)DdoProperty.Quest_GroupSizeType)!=null;
    // Only read data needed for rankings, objective type and navigation.
    // No account/subscription query, quest prerequisites, flags or availability inference.
    Meta ReadMeta(uint did,uint? journalDid){
        var key=(did,journalDid);
        if(cache.TryGetValue(key,out var entry))return entry;
        var miss=new Meta(false,[],null,null,null,false,false,false,WildernessKind.None,[]);
        try{
            var primary=data.GetWeenieProperties(did);
            if((primary==null||primary.Properties==null||!primary.Properties.Any())&&journalDid is uint j&&j!=0&&j!=did)primary=data.GetWeenieProperties(j);
            if(primary==null||primary.Properties==null||!primary.Properties.Any())return miss;
            var aliases=new HashSet<uint>();var destinationDids=new HashSet<uint>();
            var bestowers=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int? xp=null,epic=null;double? minutes=null;
            bool nonDungeon=false,raid=false,slayer=false,recognized=false;
            var wilderness=WildernessKind.None;
            void Read(IPropertyCollection p){
                recognized|=KnownQuestMetadata(p);
                // Quest bestower is a different field from related area/dungeon. Only recover
                // a confident name from the explicit bestower property; never assume its area.
                try{
                    if(p.GetProperty((uint)DdoProperty.Quest_QuestBestower) is {} bestower){
                        string? name=Text(bestower);
                        if(string.IsNullOrWhiteSpace(name)&&Did(bestower) is uint bestowerDid&&data.GetWeenieProperties(bestowerDid) is {} entity)
                            name=Text(entity.GetProperty((uint)DdoProperty.Name))??entity.Name;
                        if(!string.IsNullOrWhiteSpace(name)&&name.Length<=256)bestowers.Add(name.Trim());
                    }
                }catch{}
                if(p.GetProperty((uint)DdoProperty.Quest_DestinationAreaDID) is {} destination&&Did(destination) is uint targetDid)destinationDids.Add(targetDid);
                xp??=PosInt(Prop(p,DdoProperty.Quest_BaseXPOverride))??PosInt(Prop(p,DdoProperty.Quest_CompletionXP));
                epic??=PosInt(Prop(p,DdoProperty.Quest_BaseEpicXPOverride));
                minutes??=PosInt(Prop(p,DdoProperty.Quest_LengthMins),600);
                nonDungeon|=IsNonDungeon(p);raid|=IsRaid(p);slayer|=IsSlayer(p);
                if(wilderness==WildernessKind.None)wilderness=WildernessType(p);
            }
            Read(primary);
            // Explicit dungeon aliases are still useful for matching quest entrance IDs.
            if(primary.GetProperty((uint)DdoProperty.Quest_StoryVector_Referenced_DID) is {} aliasProp&&Did(aliasProp) is uint alias&&alias!=did){
                aliases.Add(alias);
                if(data.GetWeenieProperties(alias) is {} dungeon)Read(dungeon);
            }
            if(journalDid is uint jd&&jd!=0&&jd!=did&&!aliases.Contains(jd)&&data.GetWeenieProperties(jd) is {} journal&&KnownQuestMetadata(journal))Read(journal);
            entry=new(recognized,aliases.ToArray(),xp,epic,minutes,nonDungeon,raid,slayer,wilderness,destinationDids.ToArray(),bestowers.Count==1?bestowers.First():"");
            cache[key]=entry;return entry;
        }catch{return miss;}
    }
    Quest ToQuest(RawQuest r){
        var m=ReadMeta(r.Did,r.JournalDid);
        string journalCode=StatusCode(r);
        bool? active=Engine.JournalAcceptance(journalCode,r.Status);
        bool raid=m.Raid||SeedData.IsRaid(r.Name,r.Level)||r.Group==(uint)GroupSizeType.Raid||r.Group is >=12;
        bool slayer=m.Slayer||r.Name.StartsWith("Slayer:",StringComparison.OrdinalIgnoreCase)||r.Name.StartsWith("Slayers:",StringComparison.OrdinalIgnoreCase)||
            r.Name.StartsWith("Exploration:",StringComparison.OrdinalIgnoreCase)||r.Name.StartsWith("Rare Encounters:",StringComparison.OrdinalIgnoreCase);
        var nexus=NexusCatalog.Find(r.Name,r.Level);
        string giver=NexusCatalog.PreferJournal(r.Npc,NexusCatalog.PreferJournal(m.Bestower,nexus?.Npc));
        string giverArea=NexusCatalog.PreferJournal(r.Location,nexus!=null&&Engine.SameText(giver,nexus.Npc)&&nexus.GiverAreas is {Length:1} areas?areas[0]:null);
        if(StaticMapCatalog.AnvilfireGiver(r.Name,r.Level) is {} innGiver&&Engine.SameText(giver,innGiver))giverArea=StaticMapCatalog.AnvilfireInn;
        if(NexusCatalog.ConfirmedGiverArea(r.Name,r.Level,giver) is {} verified)giverArea=verified;
        string door=NexusCatalog.PreferJournal(r.Entrance,nexus?.Destination);
        return new(new(r.Did,r.Level),r.Name,r.Arc,giver,giverArea,door,Status(r),r.Status,m.Read,
            r.Level<20?m.Base:m.EpicBase,m.Minutes,m.NonDungeon,
            m.Aliases.Concat(r.JournalDid is uint j&&j!=0?new[]{j}:Array.Empty<uint>()).Distinct().ToArray(),
            raid,slayer,active,m.Wilderness,r.Progress,r.Goal,m.DestinationDids,CompletionEvidence(r),r.Npc,r.Location,r.Entrance,m.Bestower,r.Favor,journalCode);
    }
    static readonly DdoProperty[] PortalQuestFields=[DdoProperty.Teleport_Quest,DdoProperty.Teleport_DungeonQuest,DdoProperty.Teleport_DefaultQuest,DdoProperty.Teleport_QuestList,DdoProperty.Dungeon_PortalQuestList,DdoProperty.Teleport_DungeonQuestInfo];
    static readonly DdoProperty[] PortalFields=[DdoProperty.PortalDestination,DdoProperty.PortalPlaceName,DdoProperty.Teleport_Destination,DdoProperty.DoorPortal_Destination,DdoProperty.Teleport_Destination_1,DdoProperty.Teleport_Destination_2,DdoProperty.Teleport_Destination_3,DdoProperty.Teleport_Destination_4,DdoProperty.Teleport_Destination_5,DdoProperty.Teleport_Destination_6,DdoProperty.Teleport_Destination_Epic,DdoProperty.Teleport_DestinationOverride];
    static uint? PortalDid(IProperty p){
        if(Did(p) is uint id)return id;
        // RawUInt32 is only consulted for a four-byte reference within portal fields,
        // and only exact known quest/area IDs can match.
        return p.Raw is {Length:4} && p.RawUInt32>65535?p.RawUInt32:null;
    }
    static bool MatchesDestinationRef(IProperty? p,HashSet<uint> ids,int depth=0){
        if(p==null||depth>4)return false;
        if(p is IArrayProperty array)return (array.Properties??Array.Empty<IProperty>()).Any(x=>MatchesDestinationRef(x,ids,depth+1));
        return PortalDid(p) is uint id&&ids.Contains(id);
    }
    static bool MatchesQuestRef(IProperty? p,HashSet<uint> ids,int depth=0){
        if(p==null||depth>3)return false;
        if(p is IArrayProperty a)return (a.Properties??Array.Empty<IProperty>()).Any(x=>
            (x is IArrayProperty||PortalQuestFields.Any(f=>(uint)f==x.PropertyId)||x.PropertyId==p.PropertyId)&&MatchesQuestRef(x,ids,depth+1));
        return PortalDid(p) is uint d&&ids.Contains(d);
    }
    static bool IsQuestLocationNote(IProperty? prop){
        if(prop==null)return false;
        var value=Num(prop);
        if(value==(uint)MapNoteType.Quest_Location||value==(uint)MapNoteType.Quest_Location_Active)return true;
        string? name=prop is IEnumProperty enumProp?enumProp.EnumString:Text(prop);
        return Equal(name,"Quest_Location")||Equal(name,"Quest_Location_Active");
    }
    // A map note may contain the quest ID but its display marker can be offset
    // from the doorway. Prefer actual teleport destination properties.
    static bool PhysicalPortal(Func<uint,IProperty?> get)=>Engine.PhysicalEntranceEvidence(
        IsQuestLocationNote(get((uint)DdoProperty.MapNote_Type)),
        PortalFields.Any(f=>f!=DdoProperty.PortalPlaceName&&NonEmpty(get((uint)f))),
        PortalQuestFields.Any(f=>NonEmpty(get((uint)f))));
    static string EntranceSource(bool physical,string prefix)=>physical?prefix+" physical quest entrance":prefix+" entrance marker estimate";
    int PortalMatch(Func<uint,IProperty?> get,HashSet<uint> ids,string? entityName,string? alternateName,NavigationTarget req,bool knownExterior,uint? catalogDestination=null){
        bool hasPortal=PortalFields.Any(f=>NonEmpty(get((uint)f)))||PortalQuestFields.Any(f=>NonEmpty(get((uint)f)));
        bool mapNote=IsQuestLocationNote(get((uint)DdoProperty.MapNote_Type));
        // UI_Map_QuestDID also appears on giver markers. Only a quest-location note establishes an entrance.
        bool explicitMatch=PortalQuestFields.Any(f=>MatchesQuestRef(get((uint)f),ids));
        bool explicitQuest=PortalQuestFields.Any(f=>NonEmpty(get((uint)f)));
        bool didMatch=explicitMatch||mapNote&&MatchesQuestRef(get((uint)DdoProperty.UI_Map_QuestDID),ids);
        // Do not allow name-only fallback to select a portal with a conflicting quest ID.
        if(explicitQuest&&!explicitMatch)return 0;
        if(didMatch)return Engine.EntranceConfidence(req,[],true,hasPortal,mapNote,knownExterior);
        // Match an exact destination DID even when the property is a nested list.
        var destinationIds=(req.DestinationDids??[]).ToHashSet();
        if(catalogDestination is uint knownDid)destinationIds.Add(knownDid);
        bool destinationMatch=!explicitQuest&&destinationIds.Count>0&&PortalFields.Any(f=>f!=DdoProperty.PortalPlaceName&&MatchesDestinationRef(get((uint)f),destinationIds));
        if(destinationMatch)return Engine.EntranceConfidence(req,[],false,hasPortal,mapNote,knownExterior,true);
        // A pickup NPC must not become an entrance unless its portal/quest evidence above proves it.
        if(!string.IsNullOrWhiteSpace(req.Npc)&&(Equal(entityName,req.Npc)||Equal(alternateName,req.Npc)))return 0;
        var names=new List<string?>{entityName,alternateName,Text(get((uint)DdoProperty.Name)),Text(get((uint)DdoProperty.MapNote_StringInfo)),Text(get((uint)DdoProperty.PortalPlaceName))};
        // Some portals expose their destination as a text or DID rather than a quest reference.
        if(hasPortal)foreach(var field in PortalFields){
            if(get((uint)field) is not {} prop)continue;
            names.Add(Text(prop));
            if(PortalDid(prop) is uint id)names.Add(AreaNameFor(id));
        }
        return Engine.EntranceConfidence(req,names,didMatch,hasPortal,mapNote,knownExterior);
    }
    string AreaNameFor(uint did) {
        if(StaticMapCatalog.KnownAreaName(did) is {Length:>0} known)return known;
        if(areaNames.TryGetValue(did,out var name))return name;
        try{
            var p=data.GetWeenieProperties(did);
            if(p==null)return "";
            name=Text(p.GetProperty((uint)DdoProperty.Area_Name))??Text(p.GetProperty((uint)DdoProperty.Name))??p.Name??"";
            if(!string.IsNullOrWhiteSpace(name))areaNames[did]=name;
            return name;
        }catch{return "";}
    }
    bool DestinationMatches(IProperty? p,string area,int depth=0){
        if(p==null||depth>3)return false;
        if(Engine.PortalAreaName(Text(p),area))return true;
        if(p is IArrayProperty array)return (array.Properties??Array.Empty<IProperty>()).Any(child=>DestinationMatches(child,area,depth+1));
        return PortalDid(p) is uint id&&Engine.PortalAreaName(AreaNameFor(id),area);
    }
    int AreaPortalConfidence(Func<uint,IProperty?> get,string? entityName,string? alternateName,string area,string from){
        if(string.IsNullOrWhiteSpace(area)||Engine.SameArea(from,area))return 0;
        // A verified exact transport NPC name is independent of its quest/map-note metadata.
        if(RouteCatalog.LiveOnly(from,area))return RouteCatalog.LabelMatches(from,area,entityName)||RouteCatalog.LabelMatches(from,area,alternateName)||RouteCatalog.LabelMatches(from,area,Text(get((uint)DdoProperty.Name)))?130:0;
        // Quest-location notes and explicit quest portals are not public area transitions.
        if(IsQuestLocationNote(get((uint)DdoProperty.MapNote_Type))||
            PortalQuestFields.Any(f=>NonEmpty(get((uint)f))))return 0;
        bool destination=PortalFields.Any(f=>f!=DdoProperty.PortalPlaceName&&NonEmpty(get((uint)f)));
        var note=get((uint)DdoProperty.MapNote_Type);var code=Num(note);
        string? noteName=note is IEnumProperty e?e.EnumString:Text(note);
        bool areaNote=code==(uint)MapNoteType.AdventureArea||code==(uint)MapNoteType.Travel||Equal(noteName,"AdventureArea")||Equal(noteName,"Travel");
        if(destination&&PortalFields.Any(f=>f!=DdoProperty.PortalPlaceName&&DestinationMatches(get((uint)f),area)))return areaNote?100:120;
        var names=new[]{entityName,alternateName,Text(get((uint)DdoProperty.Name)),Text(get((uint)DdoProperty.MapNote_StringInfo)),Text(get((uint)DdoProperty.PortalPlaceName))};
        bool label=names.Any(n=>Engine.PortalAreaName(n,area));
        // Exact documented transporter NPC/object label; position is an estimate until confirmed.
        if(names.Any(n=>RouteCatalog.LabelMatches(from,area,n)))return 75;
        if(label&&(areaNote||destination))return 85;
        // An exact area/exit label may be visible without its properties. This is only
        // an estimate for a documented public connection, never a fuzzy NPC match.
        if(Engine.KnownPublicTravelLink(from,area)&&label)return names.Any(n=>Engine.ExplicitAreaPortalLabel(n,area))?65:60;
        return 0;
    }
    static string AreaPortalSource(int confidence,string prefix)=>confidence==130?"Live transport NPC":confidence>=120?prefix+" verified area portal":prefix+" area portal marker estimate";
    static World Waiting(string why)=>World.Empty with{Diagnostic=why};
    async Task<World> ReadWorld(Character c,NavigationTarget req) {
        try{
            long scanEpoch=Volatile.Read(ref areaEpoch);
            var map=await data.GetMapInfoAsync().ConfigureAwait(false);
            if(map==null||map.AreaDid==0||!map.IsValid)return Waiting("Map information is not ready");
            ILocation? loc=null;try{loc=data.GetEntityLocation(c.Id);}catch{}
            if(loc==null||loc.Position==null||loc.Region!=map.Region){
                try{var me=await data.GetCurrentCharacterAsync().ConfigureAwait(false);if(me!=null&&!me.IsDeleted&&me.InstanceId==c.Id&&me.Location?.Region==map.Region)loc=me.Location;}catch{}
            }
            bool located=loc!=null&&loc.Region==map.Region&&loc.Position is Vector3 p0&&Engine.Valid(p0);
            var local=located?loc!.Position!.Value:map.Position;
            var pos=local;
            if(!Engine.Valid(pos))return Waiting("Player position is unavailable");
            byte region=map.Region;uint instance=located?loc!.InstanceId:0;
            uint? playerBlock=located?loc!.LandblockRaw:null;
            ushort? playerCell=located?loc!.CellId:null;
            bool outdoor=located&&!map.IsIndoors&&!loc!.Indoors&&loc.CellId==0&&MapCoordinates.OutdoorOffset(pos);
            if(outdoor)pos=MapCoordinates.Outdoor(pos,loc!.LandblockX,loc.LandblockY);
            bool? cacheXHigh=outdoor?MapCoordinates.XInHighByte(loc!.LandblockRaw,loc.LandblockX,loc.LandblockY):null;
            bool useCache=Volatile.Read(ref useMapster)!=0;
            string cacheStatus="";
            var ids=req.QuestDids.ToHashSet();
            string area=StaticMapCatalog.CurrentArea(map.AreaDid,map.MapImageId,AreaNameFor(map.AreaDid),socialAreaEpoch==scanEpoch?socialArea:"",region,located&&loc!.Indoors,playerBlock,playerCell);
            var sheet=StaticMapCatalog.InteriorArea(map.AreaDid,map.MapImageId,region,located&&loc!.Indoors,playerBlock,playerCell)!=null?null:StaticMapCatalog.FindImage(map.MapImageId,map.AreaDid);
            // The wilderness map's exact area ID is a second independent identity for the main
            // Cerulean exterior, but never apply it to an identified secondary/indoor image.
            if(sheet==null&&map.AreaDid==StaticMapCatalog.CeruleanArea&&outdoor)
                sheet=StaticMapCatalog.FindImage(StaticMapCatalog.CeruleanImage);
            if(!req.AreaOnly&&sheet==null&&!RouteCatalog.IsKnownArea(area)){
                var inside=await data.GetInstanceQuestDidAsync().ConfigureAwait(false);
                if(inside.HasValue&&ids.Contains(inside.Value)&&await data.InTownAsync().ConfigureAwait(false)==false)return Waiting("Inside the selected quest");
            }
            bool Here(string name)=>Engine.SameArea(area,StaticMapCatalog.BaseArea(name));
            bool knownExterior=Here(req.EntranceArea);
            var staticDoor=sheet!=null?StaticMapCatalog.Entrance(sheet,req):null;
            uint? catalogDestination=Engine.CatalogDestination(staticDoor,req,knownExterior);
            var plannedRoutes=Engine.AreaRoutes(req,area);
            var areaCandidates=plannedRoutes.Length>0?plannedRoutes.Select(p=>p[0]).ToArray():Engine.AreaDestinations(req,area,area);
            if(req.EntranceArea.Length>0&&knownExterior&&(req.Accepted||!req.SeekNpc)){areaCandidates=[];plannedRoutes=[];}
            // The journal's TakesPlaceIn can be an instanced dungeon name, not an actual exterior region.
            // Use verified exterior-area information first; never send accepted quests back to a separate giver area.
            string areaDestination=areaCandidates.FirstOrDefault()??"";
            var forward=(loc?.Heading is Quaternion q?Engine.ForwardFromRotation(q):null)??Engine.ForwardFromRotation(map.Rotation);
            Vector2? cameraForward=null;
            try{
                var camera=data.GetCameraView();
                if(camera.IsValid)cameraForward=Engine.CameraDirection(camera.Eye,camera.Target);
            }catch{}
            var captured=DateTime.UtcNow;
            var mapPoint=new MapPosition(map.MapImageId,map.MapScale,map.PlayerMapOffsetPixelsX,map.PlayerMapOffsetPixelsY);
            if(lastScanEpoch==scanEpoch&&lastScanImage==map.MapImageId&&lastScan is {} prior&&prior.QuestKey==req.QuestKey&&prior.Area==map.AreaDid&&prior.Region==region&&prior.Instance==instance&&
                prior.OutdoorGrid==outdoor&&(outdoor||prior.LandblockRaw==playerBlock&&prior.CellId==playerCell)&&prior.Accepted==req.Accepted&&prior.SeekNpc==req.SeekNpc&&Engine.SameTextOrEmpty(prior.TargetEntranceArea,req.EntranceArea)&&(prior.AreaDestination==areaDestination||areaCandidates.Any(n=>Engine.SameArea(n,prior.AreaDestination)))&&(prior.AreaCandidates??[]).SequenceEqual(areaCandidates)&&(captured-prior.At).TotalSeconds is >=0 and <.9)
                return prior with{Player=pos,Forward=forward,CameraForward=cameraForward,PlannedRoutes=plannedRoutes,AreaName=area,At=captured,LandblockRaw=playerBlock,CellId=playerCell,MapPoint=mapPoint.Valid?mapPoint:null,
                    Npc=useCache||prior.Npc==null||!MapsterCache.IsCached(prior.Npc)?prior.Npc:null,
                    Entrance=useCache||prior.Entrance==null||!MapsterCache.IsCached(prior.Entrance)?prior.Entrance:null,
                    AreaEntrance=useCache||prior.AreaEntrance==null||!MapsterCache.IsCached(prior.AreaEntrance)?prior.AreaEntrance:null};
            Pin? npc=null,entrance=null,areaPortal=null,selectedInnContact=null;
            bool MatchesGiver(string? name)=>Equal(name,req.Npc)||
                (Engine.SameText(req.Name,"Caged Trolls")&&
                 (Engine.SameText(req.Npc,"Aratrix d'Phiarlan")||Engine.SameText(req.Npc,"Eratrix d'Phiarlan"))&&
                 (Engine.SameText(name,"Aratrix d'Phiarlan")||Engine.SameText(name,"Eratrix d'Phiarlan")));
            bool seekInnContact=Engine.SameArea(area,req.EntranceArea)&&StaticMapCatalog.DirectEntryContact(req)&&(req.Accepted||!req.SeekNpc);
            var loadedInnContacts=new List<Pin>();
            var doors=new List<EntranceCandidate>();
            var connections=new List<EntranceCandidate>();
            string doorName=req.CatalogEntrance.Length>0?req.CatalogEntrance:req.Entrance.Length>0?req.Entrance:req.Name;
            Pin? Live(ISimpleEntity entity,string label,DestinationKind kind,string source){
                var l=entity.Location;
                if(entity.IsDeleted||entity.InstanceId==c.Id||l==null||!located||l.Region!=region||l.InstanceId!=instance)return null;
                var ep=l.Position??entity.Position;
                if(ep is not Vector3 p||!Engine.Valid(p))return null;
                if(outdoor){
                    if(l.Indoors||l.CellId!=0||!MapCoordinates.OutdoorOffset(p))return null;
                    cacheXHigh??=MapCoordinates.XInHighByte(l.LandblockRaw,l.LandblockX,l.LandblockY);
                    p=MapCoordinates.Outdoor(p,l.LandblockX,l.LandblockY);
                }else if(l.LandblockRaw!=playerBlock||l.CellId!=loc!.CellId)return null;
                return new Pin(map.AreaDid,region,instance,p,label,kind,source);
            }
            IEntity? selected=null;try{selected=await data.GetSelectedObjectAsync().ConfigureAwait(false);}catch{}
            if(selected!=null&&!selected.IsDeleted){
                IProperty? Get(uint id)=>selected.GetProperty(id)??selected.InstanceProperties?.GetProperty(id)??selected.DetailedProperties?.GetProperty(id)??selected.WeeniePropertyCollection?.GetProperty(id);
                if(!req.AreaOnly&&req.SeekNpc&&!string.IsNullOrWhiteSpace(req.Npc)&&MatchesGiver(selected.Name))npc=Live(selected,req.Npc,DestinationKind.QuestGiver,"Selected matching NPC");
                if(seekInnContact&&(MatchesGiver(selected.Name)||MatchesGiver(selected.WeenieName)))
                    selectedInnContact=Live(selected,req.Npc,DestinationKind.QuestGiver,"Selected matching NPC");
                try{
                    int confidence=req.AreaOnly?0:PortalMatch(Get,ids,selected.Name,selected.WeenieName,req,knownExterior,catalogDestination);
                    bool physical=confidence>0&&PhysicalPortal(Get);
                    // Request metadata only for the user's selected plausible entrance, never combat targets.
                    if(!req.AreaOnly&&(req.Accepted||!req.SeekNpc)&&(knownExterior||req.EntranceArea.Length==0)&&!physical&&(confidence>0||Engine.GenericDoorLabel(selected.Name)||Engine.GenericDoorLabel(selected.WeenieName))&&Live(selected,doorName,DestinationKind.Entrance,"Candidate") is {} candidatePin&&
                        Engine.HorizontalDistance(pos,candidatePin.Position)<=25&&
                        (selected.InstanceId!=lastPortalProbeId||(captured-lastPortalProbeAt).TotalSeconds>=3)){
                        lastPortalProbeId=selected.InstanceId;lastPortalProbeAt=captured;
                        try{
                            await selected.UpdateProperties(PortalFields.Concat(PortalQuestFields).Append(DdoProperty.MapNote_Type).Append(DdoProperty.UI_Map_QuestDID).Select(f=>(uint)f).Distinct().ToArray())
                                .WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
                            confidence=PortalMatch(Get,ids,selected.Name,selected.WeenieName,req,knownExterior,catalogDestination);
                            physical=confidence>0&&PhysicalPortal(Get);
                        }catch{}
                    }
                    if(confidence>0&&Live(selected,doorName,DestinationKind.Entrance,EntranceSource(physical,"Selected")) is {} picked)
                        doors.Add(new(picked,Engine.PhysicalEntranceConfidence(confidence,physical)+1));
                    bool selectedAreaCandidate=areaCandidates.Length>0&&(PortalFields.Any(f=>NonEmpty(Get((uint)f)))||Engine.GenericDoorLabel(selected.Name)||Engine.GenericDoorLabel(selected.WeenieName)||areaCandidates.Any(n=>AreaPortalConfidence(Get,selected.Name,selected.WeenieName,n,area) is >0 and <120||
                        Engine.PortalAreaName(selected.Name,n)||Engine.PortalAreaName(selected.WeenieName,n)));
                    if(selectedAreaCandidate&&Live(selected,"Area exit",DestinationKind.AreaEntrance,"Candidate") is {} selectedPosition&&
                       Engine.HorizontalDistance(pos,selectedPosition.Position)<=25&&
                       (selected.InstanceId!=lastPortalProbeId||(captured-lastPortalProbeAt).TotalSeconds>=3)){
                        lastPortalProbeId=selected.InstanceId;lastPortalProbeAt=captured;
                        try{
                            await selected.UpdateProperties(PortalFields.Append(DdoProperty.MapNote_Type).Append(DdoProperty.MapNote_StringInfo).Select(f=>(uint)f).Distinct().ToArray())
                                .WaitAsync(TimeSpan.FromMilliseconds(500)).ConfigureAwait(false);
                        }catch{}
                    }
                    foreach(var candidate in areaCandidates){
                        int score=AreaPortalConfidence(Get,selected.Name,selected.WeenieName,candidate,area);
                        if(score>0&&Live(selected,candidate,DestinationKind.AreaEntrance,AreaPortalSource(score,"Selected")) is {} selectedPortal)connections.Add(new(selectedPortal,score+1));
                    }
                }catch{}
            }
            var npcs=new List<Pin>();
            IReadOnlyList<ISimpleEntity>? entities=null;try{entities=await data.GetSimpleEntitiesAsync().ConfigureAwait(false);}catch{}
            if(entities!=null)foreach(var entity in entities){
                if(entity==null||entity.IsDeleted||entity.InstanceId==c.Id||entity.Location is not {} l||l.Region!=region||l.InstanceId!=instance)continue;
                if(outdoor&&!l.Indoors&&l.CellId==0)cacheXHigh??=MapCoordinates.XInHighByte(l.LandblockRaw,l.LandblockX,l.LandblockY);
                try{
                    var props=entity.WeeniePropertyCollection;
                    IProperty? Get(uint id)=>props?.GetProperty(id);
                    var display=Text(Get((uint)DdoProperty.Name))??entity.WeenieName;
                    // A unique exact-name NPC actually loaded in the same instance is stronger than map-label spelling.
                    if(!req.AreaOnly&&req.SeekNpc&&npc==null&&!string.IsNullOrWhiteSpace(req.Npc)&&(MatchesGiver(display)||MatchesGiver(entity.WeenieName))&&
                        Live(entity,req.Npc,DestinationKind.QuestGiver,"Loaded matching NPC") is {} n)npcs.Add(n);
                    if(seekInnContact&&(MatchesGiver(display)||MatchesGiver(entity.WeenieName))&&Live(entity,req.Npc,DestinationKind.QuestGiver,"Loaded matching NPC") is {} innLive)loadedInnContacts.Add(innLive);
                    int confidence=req.AreaOnly?0:PortalMatch(Get,ids,display,entity.WeenieName,req,knownExterior,catalogDestination);
                    bool physical=confidence>0&&PhysicalPortal(Get);
                    if(confidence>0&&Live(entity,doorName,DestinationKind.Entrance,EntranceSource(physical,"Live")) is {} d)
                        doors.Add(new(d,Engine.PhysicalEntranceConfidence(confidence,physical)));
                    foreach(var candidate in areaCandidates){
                        int score=AreaPortalConfidence(Get,display,entity.WeenieName,candidate,area);
                        if(score>0&&Live(entity,candidate,DestinationKind.AreaEntrance,AreaPortalSource(score,"Loaded")) is {} a)connections.Add(new(a,score));
                    }
                }catch{}
            }
            if(npc==null&&npcs.Count==1)npc=npcs[0];
            entrance=Engine.BestEntrance(doors);
            // The simple entity list contains weenie metadata, but some map-note/portal fields
            // exist only on the instance. Query the public full-entity snapshot less often, only
            // for an unresolved entrance in the appropriate area. Never send a game action.
            string scanKey=$"{scanEpoch}|{req.QuestKey}|{map.AreaDid}|{region}|{instance}|{req.Accepted}|{req.SeekNpc}|{req.EntranceArea}|{string.Join(",",areaCandidates)}|{outdoor}|{(outdoor?0u:playerBlock.GetValueOrDefault())}|{(outdoor?(ushort)0:playerCell.GetValueOrDefault())}";
            if(fullScanKey!=scanKey){fullScanKey=scanKey;fullScanAt=DateTime.MinValue;fullEntrance=null;fullAreaPortals=[];}
            Vector3? staticPoint=null;
            if(sheet!=null&&located&&loc!=null&&staticDoor!=null&&(sheet.Image!=StaticMapCatalog.FeywildImage||outdoor&&region==4)){
                staticPoint=sheet.Image==StaticMapCatalog.CeruleanImage&&outdoor?
                    StaticMapCatalog.CeruleanPosition(sheet,staticDoor,loc.LandblockRaw,local,pos):
                    StaticMapCatalog.Project(sheet,staticDoor,map.MapImageId,map.MapScale,map.PlayerMapOffsetPixelsX,map.PlayerMapOffsetPixelsY,pos,map.AreaDid);
            }
            // Near a map marker, look for the actual doorway even if static guidance exists.
            bool refineDoor=Engine.ShouldRefineEntrance(entrance,pos,staticPoint.HasValue,staticPoint)&&!req.AreaOnly&&(req.Accepted||!req.SeekNpc)&&(knownExterior||req.EntranceArea.Length==0)&&located;
            // A public portal can expose its destination only through instance properties.
            // Look for the direct route even when an alternate exit or estimate is loaded.
            bool refineArea=located&&areaCandidates.Length>0&&!connections.Any(x=>x.Confidence>=120&&Engine.SameArea(x.Pin.Name,areaCandidates[0]));
            if(refineDoor||refineArea){
                if((captured-fullScanAt).TotalSeconds>=3){
                    fullScanAt=captured;fullEntrance=null;fullAreaPortals=[];
                    var detailedAreas=new List<EntranceCandidate>();
                    try{
                        var detailed=await data.GetEntitiesAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                        if(detailed!=null)foreach(var entity in detailed){
                            if(entity==null||entity.IsDeleted||entity.InstanceId==c.Id||entity.Location is not {} el||el.Region!=region||el.InstanceId!=instance)continue;
                            IProperty? Get(uint id)=>entity.GetProperty(id)??entity.InstanceProperties?.GetProperty(id)??entity.DetailedProperties?.GetProperty(id)??entity.WeeniePropertyCollection?.GetProperty(id);
                            if(refineDoor){
                                int confidence=PortalMatch(Get,ids,entity.Name,entity.WeenieName,req,knownExterior,catalogDestination);
                                bool physical=confidence>0&&PhysicalPortal(Get);
                                if(confidence>0&&Live(entity,doorName,DestinationKind.Entrance,EntranceSource(physical,"Full entity")) is {} dp)
                                    doors.Add(new(dp,Engine.PhysicalEntranceConfidence(confidence,physical)));
                            }
                            if(refineArea)foreach(var candidate in areaCandidates){
                                int score=AreaPortalConfidence(Get,entity.Name,entity.WeenieName,candidate,area);
                                if(score>0&&Live(entity,candidate,DestinationKind.AreaEntrance,AreaPortalSource(score,"Full entity")) is {} ap)
                                    detailedAreas.Add(new(ap,score));
                            }
                        }
                        fullEntrance=Engine.BestEntrance(doors);fullAreaPortals=detailedAreas.ToArray();
                    }catch{}
                }
                if(fullEntrance!=null&&(captured-fullScanAt).TotalSeconds<3.5&&fullEntrance.Area==map.AreaDid&&fullEntrance.Region==region&&fullEntrance.Instance==instance&&
                    (entrance==null||!Engine.IsEstimatedPin(fullEntrance)))entrance=fullEntrance;
            }
            if((captured-fullScanAt).TotalSeconds<3.5)connections.AddRange(fullAreaPortals);
            // Only use already downloaded positions from the exact map and region.
            // Cache QuestDid is observation context, not a destination quest reference.
            // For waypoint entrance evidence, read its actual SDK weenie metadata when available.
            if(useCache&&located&&loc!=null){
                var cached=mapster.Get(map.AreaDid,c.Server);cacheStatus=cached.Status;
                var cachedNpcs=new List<EntranceCandidate>();var cachedDoors=new List<EntranceCandidate>();var cachedAreas=new List<EntranceCandidate>();
                var portalMetadata=new Dictionary<uint,IPropertyCollection?>();
                foreach(var point in cached.Points){
                    if(point.Region!=region)continue;
                    bool npcMatch=npc==null&&!req.AreaOnly&&req.SeekNpc&&point.Type=="Npc"&&(Here(req.Area)||req.GiverAreas?.Any(Here)==true)&&MatchesGiver(point.Name);
                    bool portal=point.Type is "Waypoint" or "AdventureArea";
                    // Some interactive entrances are classified as NPC in Mapster (e.g. Hut from Beyond).
                    // Require the exact catalog door AND its independently known exterior for this exception.
                    bool namedEntranceNpc=point.Type=="Npc"&&knownExterior&&Engine.EntranceLabel(point.Name,req.CatalogEntrance);
                    bool wantDoor=entrance==null&&doors.Count==0&&!req.AreaOnly&&(req.Accepted||!req.SeekNpc)&&(knownExterior||req.EntranceArea.Length==0)&&(portal||namedEntranceNpc);
                    bool namedTransport=point.Type=="Npc"&&areaCandidates.Any(n=>RouteCatalog.LabelMatches(area,n,point.Name));
                    bool wantArea=areaCandidates.Length>0&&(portal||namedTransport)&&!connections.Any(p=>p.Confidence>=120&&Engine.SameArea(p.Pin.Name,areaCandidates[0]));
                    if(!npcMatch&&!wantDoor&&!wantArea)continue;
                    // Unique exact labels only. Generic "Waypoint" and arrival points cannot prove a door.
                    if(!npcMatch&&!namedTransport&&!areaCandidates.Any(n=>Engine.PortalAreaName(point.Name,n))&&
                        !Engine.EntranceLabel(point.Name,req.Entrance)&&!Engine.EntranceLabel(point.Name,req.CatalogEntrance)&&
                        !Engine.EntranceLabel(point.Name,req.Name)&&(!(wantDoor||wantArea)||point.WeenieId==0))continue;
                    Vector3? p=MapCoordinates.Convert(point,loc.LandblockRaw,loc.CellId,loc.LandblockX,loc.LandblockY,outdoor,cacheXHigh);
                    if(p==null)continue;
                    Pin PinAt(string name,DestinationKind kind)=>new(map.AreaDid,region,instance,p.Value,name,kind,cached.Status);
                    if(npcMatch)cachedNpcs.Add(new(PinAt(req.Npc,DestinationKind.QuestGiver),100));
                    if(!portal&&!namedTransport&&!namedEntranceNpc)continue;
                    
                    if(point.WeenieId!=0&&!portalMetadata.ContainsKey(point.WeenieId)){
                        try{portalMetadata[point.WeenieId]=data.GetWeenieProperties(point.WeenieId);}catch{portalMetadata[point.WeenieId]=null;}
                    }
                    IProperty? Get(uint id)=>portalMetadata.TryGetValue(point.WeenieId,out var metadata)?metadata?.GetProperty(id):null;
                    if(wantArea)foreach(var nextArea in areaCandidates){
                        if(RouteCatalog.LiveOnly(area,nextArea))continue;
                        int score=AreaPortalConfidence(Get,point.Name,null,nextArea,area);
                        if(score>0||Engine.PortalAreaName(point.Name,nextArea))
                            cachedAreas.Add(new(PinAt(nextArea,DestinationKind.AreaEntrance),score>=120?90:55));
                    }
                    if(!wantDoor||point.Name.StartsWith("Back to ",StringComparison.OrdinalIgnoreCase)||point.Name.StartsWith("Exit to ",StringComparison.OrdinalIgnoreCase))continue;
                    int confidence=PortalMatch(Get,ids,point.Name,null,req,knownExterior,catalogDestination);
                    // A typed waypoint with exact journal/catalog name in a separately known exterior
                    // can provide an estimated cached location; an internal or generic waypoint cannot.
                    if(confidence==0&&knownExterior&&!PortalQuestFields.Any(f=>NonEmpty(Get((uint)f)))&&(Engine.EntranceLabel(point.Name,req.Entrance)||Engine.EntranceLabel(point.Name,req.CatalogEntrance)||portal&&Engine.EntranceLabel(point.Name,req.Name)))confidence=50;
                    if(confidence>0)cachedDoors.Add(new(PinAt(doorName,DestinationKind.Entrance),confidence));
                }
                if(npc==null&&npcs.Count==0)npc=Engine.BestEntrance(cachedNpcs);
                if(entrance==null&&doors.Count==0)entrance=Engine.BestEntrance(cachedDoors);
                connections.AddRange(cachedAreas);
                cacheStatus+=$" · {cached.Points.Length} usable local records";
            }
            // Published static markers are usable beyond the client object-streaming radius.
            // They remain estimates and never overwrite a verified saved position.
            string staticStatus="";
            if(sheet!=null&&located&&loc!=null&&(sheet.Image!=StaticMapCatalog.FeywildImage||outdoor&&region==4)){
                bool calibrated=sheet.Image==StaticMapCatalog.CeruleanImage&&outdoor;
                Vector3? Position(MapMarker marker)=>calibrated?
                    StaticMapCatalog.CeruleanPosition(sheet,marker,loc.LandblockRaw,local,pos):
                    StaticMapCatalog.Project(sheet,marker,map.MapImageId,map.MapScale,map.PlayerMapOffsetPixelsX,map.PlayerMapOffsetPixelsY,pos,map.AreaDid);
                Pin? StaticPin(MapMarker marker,string label,DestinationKind kind){
                    var point=Position(marker);
                    return point is Vector3 v&&Engine.Valid(v)?new(map.AreaDid,region,instance,v,label,kind,StaticMapCatalog.Label(calibrated,kind,marker.Interaction)):null;
                }
                if(npc==null&&StaticMapCatalog.QuestGiver(sheet,req) is {} giverMarker){
                    npc=StaticPin(giverMarker,giverMarker.Name,DestinationKind.QuestGiver);
                    if(npc!=null)staticStatus="Mapped quest giver matched.";
                }
                if(!req.AreaOnly&&(knownExterior||req.EntranceArea.Length==0)&&StaticMapCatalog.Entrance(sheet,req) is {} marker){
                    if(entrance==null&&doors.Count==0&&(req.Accepted||!req.SeekNpc))
                        entrance=StaticPin(marker,marker.Name,DestinationKind.Entrance);
                    // A wilderness giver can stand at the dungeon door. This fallback is only
                    // enabled when the journal/reference identifies the actual map as the giver area.
                    if(npc==null&&npcs.Count==0&&StaticMapCatalog.PickupHere(req,area)&&
                       (!sheet.Slug.StartsWith("Map/",StringComparison.Ordinal)||Engine.EntranceLabel(marker.Name,req.Npc)))
                        npc=StaticPin(marker,marker.Name+" (pickup near entrance)",DestinationKind.QuestGiver);
                    staticStatus=entrance!=null||npc!=null?"Static marker matched.":"Static marker matched; map coordinate projection unavailable.";
                }
                foreach(var candidate in areaCandidates){
                    if(RouteCatalog.LiveOnly(area,candidate))continue;
                    if(StaticMapCatalog.AreaPortal(sheet,candidate) is not {} portal)continue;
                    if(StaticMapCatalog.InteriorArea(map.AreaDid,map.MapImageId,region,located&&loc!.Indoors,playerBlock,playerCell)!=null)continue;
                    if(StaticPin(portal,candidate,DestinationKind.AreaEntrance) is {} ap)connections.Add(new(ap,45));
                }
                if(staticStatus.Length==0)staticStatus=$"Static map: {sheet.Markers.Count(m=>m.Door)} entrance markers.";
            }
            if(located){
                foreach(var candidate in areaCandidates){
                    if(StaticMapCatalog.ConfirmedAreaPortal(map.AreaDid,region,instance,outdoor,mapPoint,area,candidate) is {} confirmed)
                        connections.Add(new(confirmed,115));
                }
            }
            if(located&&(seekInnContact||StaticMapCatalog.InteriorArea(map.AreaDid,map.MapImageId,region,loc!.Indoors,playerBlock,playerCell)!=null)){
                var innContact=StaticMapCatalog.InteriorContactEstimate(req,map.AreaDid,map.MapImageId,region,instance,loc!.Indoors,playerBlock,playerCell,pos);
                if(req.SeekNpc&&npc==null&&npcs.Count==0)npc=innContact;
                // A physical quest entrance retains priority. The contact is an
                // explicitly labelled interaction fallback, never remembered as a door.
                var entryContact=selectedInnContact??(loadedInnContacts.Count==1?loadedInnContacts[0]:null)??innContact;
                if(seekInnContact&&knownExterior&&entrance==null&&doors.Count==0&&entryContact!=null)
                    entrance=entryContact with{Kind=DestinationKind.Entrance,Name="Check with "+entryContact.Name,Source=innContact?.Source??StaticMapCatalog.InteriorEstimateSource};
            }
            areaPortal=Engine.BestAreaPortal(areaCandidates,connections.Where(c=>!RouteCatalog.LiveOnly(area,c.Pin.Name)||c.Pin.Source.StartsWith("Live transport NPC",StringComparison.Ordinal)));
            if(areaPortal!=null)areaDestination=areaPortal.Name;
            if(Volatile.Read(ref target) is not {} latest||latest.QuestKey!=req.QuestKey||latest.Accepted!=req.Accepted||latest.SeekNpc!=req.SeekNpc||!Engine.SameTextOrEmpty(latest.EntranceArea,req.EntranceArea)||scanEpoch!=Volatile.Read(ref areaEpoch))return Waiting("Area or selection changed");
            string diag=!located?"Using map position; live entity matching needs local instance data":
                entities==null?"Loaded entity list unavailable":$"{entities.Count} loaded objects; {doors.Count} matching entrance candidates. "+
                (doors.Count>0&&entrance==null?"Ambiguous entrance matches: select the correct door.":areaCandidates.Length>0&&areaPortal==null?"No matching area exit found yet.":entrance==null?"Entrance may be outside the loaded area.":"Entrance located.");
            if(cacheStatus.Length>0)diag+=" "+cacheStatus+".";
            if(staticStatus.Length>0)diag+=" "+staticStatus;
            if(areaCandidates.Length>0)diag+=plannedRoutes.Length>0?$" Area exits checked: {string.Join(" or ",areaCandidates)}.":" No documented route; checking for an exact direct portal."; 
            diag+=$" Map 0x{map.AreaDid:X8}, image 0x{map.MapImageId:X8}.";
            var result=new World(map.AreaDid,region,instance,located,pos,forward,area,req.QuestKey,npc,entrance,DateTime.UtcNow,areaPortal,areaDestination,diag,req.Accepted,req.SeekNpc,req.EntranceArea,playerBlock,outdoor,playerCell,cameraForward,areaCandidates,plannedRoutes,mapPoint.Valid?mapPoint:null);
            lastScan=result;lastScanEpoch=scanEpoch;lastScanImage=map.MapImageId;return result;
        }catch(Exception ex){return Waiting("Navigation read failed: "+ex.GetType().Name);}
    }
    async Task Loop(){
        long lastEpoch=-1;Character? character=null;Quest[] rows=[];bool fresh=false;DateTime lastLevel=DateTime.MinValue;
        string state="Open DDO's quest journal/compendium to load quests";
        var seen=new Dictionary<string,DateTime>();
        var session=new SessionTracker();
        Character? sessionOwner=null;
        DateTime lastSessionSave=DateTime.MinValue;
        void SaveSession(bool finish){
            if(sessionOwner==null||session.Summary is not {} summary)return;
            var entry=new SessionCheckpoint(sessionOwner,summary);
            if(disposed&&!finish)return;
            Volatile.Write(ref checkpoint,entry);
            if(finish||(DateTime.UtcNow-lastSessionSave).TotalSeconds>=10){
                Persist(entry,finish);lastSessionSave=DateTime.UtcNow;
            }
            if(finish){Volatile.Write(ref checkpoint,null);lastSessionSave=DateTime.MinValue;}
        }
        RawQuest[] rawRows=[];DateTime lastMetadataRetry=DateTime.MinValue;
        while(!stop.IsCancellationRequested){
            long e=Volatile.Read(ref epoch);
            try{
                if(e!=lastEpoch){SaveSession(true);session.Reset();sessionOwner=null;lastEpoch=e;character=null;rows=[];fresh=false;lastScan=null;fullScanKey="";fullEntrance=null;fullAreaPortals=[];cache.Clear();seen.Clear();lastLevel=DateTime.MinValue;lastMetadataRetry=DateTime.MinValue;rawRows=[];areaNames.Clear();}
                string? key=IdentityNow();
                if(key==null){
                    character=null;rows=[];rawRows=[];fresh=false;Publish(Snapshot.Empty(),e);await Task.Delay(500,stop.Token).ConfigureAwait(false);continue;
                }
                if(character==null||IdentityKey(character)!=key||Volatile.Read(ref resetSessionRequested)!=0||(DateTime.UtcNow-lastLevel).TotalSeconds>2){
                    long beforeSocial=Volatile.Read(ref areaEpoch);
                    var social=await data.GetPlayerSocialEntityAsync().ConfigureAwait(false);
                    ulong? id=data.GetCurrentCharacterId();string? server=data.GetServerName();
                    if(social==null||id==null||social.CharacterId!=id||social.Level==0||social.Level>100||string.IsNullOrWhiteSpace(server)||key!=IdentityNow()){
                        Publish(Snapshot.Empty("Waiting for character level"),e);await Task.Delay(500,stop.Token).ConfigureAwait(false);continue;
                    }
                    string name=social.Name??"";
                    int? life=null;long? tierXp=null;ExperienceTotals? totals=null;
                    try{
                        var me=await data.GetCurrentCharacterAsync().ConfigureAwait(false);
                        if(me!=null&&!me.IsDeleted&&me.InstanceId==id){
                            uint field=(uint)DdoProperty.Reincarnation_FullReincarnationCount;
                            uint heroic=(uint)DdoProperty.Character_TotalXP,epic=(uint)DdoProperty.Character_TotalEpicXP,legendary=(uint)DdoProperty.Character_TotalLegendaryXP;
                            await me.UpdateProperties(new[]{field,heroic,epic,legendary}).ConfigureAwait(false);
                            long? ReadXp(uint xpField){
                                var x=Num(me.GetProperty(xpField)??me.InstanceProperties?.GetProperty(xpField));
                                return x is double amount&&amount>=0&&amount<=1e12&&Math.Truncate(amount)==amount?(long)amount:null;
                            }
                            totals=new(ReadXp(heroic),ReadXp(epic),ReadXp(legendary));
                            tierXp=totals.For(Engine.TierFor((int)social.Level));
                            var n=Num(me.GetProperty(field)??me.InstanceProperties?.GetProperty(field));
                            if(n is double v&&v>=0&&v<=100000&&Math.Truncate(v)==v)life=(int)v;
                        }
                    }catch{}
                    socialArea=social.PlayerLocation??"";socialAreaEpoch=beforeSocial==Volatile.Read(ref areaEpoch)?beforeSocial:-1;
                    string actualArea=socialArea;
                    try{
                        var currentMap=await data.GetMapInfoAsync().ConfigureAwait(false);
                        if(currentMap!=null&&currentMap.IsValid&&currentMap.AreaDid!=0&&beforeSocial==Volatile.Read(ref areaEpoch)){
                            ILocation? currentLocation=null;try{currentLocation=data.GetEntityLocation(id.Value);}catch{}
                            actualArea=StaticMapCatalog.CurrentArea(currentMap.AreaDid,currentMap.MapImageId,AreaNameFor(currentMap.AreaDid),socialArea,currentMap.Region,currentLocation?.Region==currentMap.Region&&currentLocation.Indoors,currentLocation?.LandblockRaw,currentLocation?.CellId);
                        }
                    }catch{}
                    var next=new Character(server,id.Value,name,(int)social.Level,life,tierXp,actualArea,totals);
                    if(character!=null&&(IdentityKey(character)!=key||next.Level<character.Level||
                        (next.Life.HasValue&&character.Life.HasValue&&next.Life!=character.Life))){
                        rows=[];rawRows=[];fresh=false;lastScan=null;fullScanKey="";fullEntrance=null;fullAreaPortals=[];cache.Clear();seen.Clear();state="Character/life changed; reopen quest journal";
                        // Discard queued old data while switching; wait for a new event for safety.
                        while(journals.TryDequeue(out _)){}
                        while(reports.TryDequeue(out _)){}
                    }
                    if(e!=Volatile.Read(ref epoch)||disposed)continue;
                    if(Interlocked.Exchange(ref resetSessionRequested,0)!=0||session.NeedsNewSession(next)){
                        SaveSession(true);session.Reset();
                    }
                    session.Observe(next,DateTime.UtcNow);sessionOwner=next;SaveSession(false);
                    character=next;lastLevel=DateTime.UtcNow;
                }
                while(journals.TryDequeue(out var journal)){
                    if(journal.Key!=key||journal.Epoch!=e)continue;
                    rawRows=journal.Rows;cache.Clear();lastMetadataRetry=DateTime.UtcNow;
                    rows=rawRows.Select(ToQuest).GroupBy(q=>q.Key).Where(g=>g.Count()==1).Select(g=>g.First()).ToArray();
                    session.ObserveJournal(rows);fresh=rows.Length>0;state=fresh?$"Journal loaded: {rows.Length} quests":"No usable quest records; reopen journal";
                }
                if(fresh&&rawRows.Length>0&&(DateTime.UtcNow-lastMetadataRetry).TotalSeconds>30&&rows.Any(q=>!q.MetadataRead)){
                    // A weenie may not have been cached in the client at the first compendium event.
                    foreach(var k in cache.Where(x=>!x.Value.Read).Select(x=>x.Key).ToArray())cache.Remove(k);
                    rows=rawRows.Select(ToQuest).GroupBy(q=>q.Key).Where(g=>g.Count()==1).Select(g=>g.First()).ToArray();lastMetadataRetry=DateTime.UtcNow;
                }
                while(reports.TryDequeue(out var rr)){
                    if(rr.Key!=key||rr.Epoch!=e)continue;
                    var r=rr.Run;
                    // Session reports do not depend on journal completeness, difficulty
                    // availability or recommendation filters. Unknown duration stays unknown.
                    var reportDifficulty=r.Diff is uint d?((DifficultyType)d).ToString():"Unknown";
                    var row=new SessionQuest(r.At,string.IsNullOrWhiteSpace(r.Name)?"Unnamed quest report":r.Name,r.Level,reportDifficulty,
                        r.Total is >=0?r.Total:null,r.Reaper is >=0?r.Reaper:null,r.Minutes is double duration&&double.IsFinite(duration)&&duration>0?duration:null);
                    session.AddReport(row);
                    if(r.Diff is not uint diff||r.Minutes is not double minutes||!double.IsFinite(minutes)||minutes<=0)continue;
                    var difficulty=((DifficultyType)diff).ToString() switch{
                        "Casual" or "Epic_Casual"=>Difficulty.Casual,"Normal" or "Epic"=>Difficulty.Normal,"Hard" or "Epic_Hard"=>Difficulty.Hard,"Elite" or "EliteFinished" or "Epic_Elite"=>Difficulty.Elite,
                        "Reaper" or "Epic_Reaper"=>Difficulty.Reaper,_=>(Difficulty?)null};
                    if(difficulty==null)continue;
                    var tier=r.Experience switch{"Heroic"=>Tier.Heroic,"Epic"=>Tier.Epic,"Legendary"=>Tier.Legendary,_=>(Tier?)null};
                    var candidates=rows.Where(q=>Equal(q.Name,r.Name)&&(!tier.HasValue||q.Tier==tier)).ToArray();
                    if(candidates.Length!=1&&r.Level.HasValue)candidates=candidates.Where(q=>q.Key.Level==r.Level).ToArray();
                    if(candidates.Length!=1)continue; // ambiguous name/tier never marks a quest complete
                    var q=candidates[0];if(Engine.ExcludedType(q))continue;
                    string sig=q.Key+"|"+difficulty+"|"+r.Skull+"|"+minutes.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+"|"+r.Total+"|"+r.Reaper;
                    var at=r.At.Year>2000?r.At:DateTime.UtcNow;
                    if(seen.TryGetValue(sig,out var prior)&&Math.Abs((at-prior).TotalSeconds)<90)continue;
                    seen[sig]=at;
                    // Party mode is tagged by the current plugin setting at ingestion; actual group size is not inferred.
                    output.Enqueue((key,new Run(at,q.Key,difficulty.Value,r.Skull??0,r.Party,r.Base,r.Total,r.Reaper,minutes,true)));
                    // Preserve rankings and guidance, but prompt for a refreshed accepted/completed state.
                    fresh=false;state="Quest finished. Reopen the journal after turn-in to refresh quest status.";
                }
                SaveSession(false);
                long area=Volatile.Read(ref areaEpoch);
                World world=Volatile.Read(ref target) is {} req?await ReadWorld(character,req).ConfigureAwait(false):World.Empty;
                if(area!=Volatile.Read(ref areaEpoch))world=World.Empty;
                if(e==Volatile.Read(ref epoch)&&key==IdentityNow())Publish(new(world.Valid&&!string.IsNullOrWhiteSpace(world.AreaName)?character with{Area=world.AreaName}:character,rows,fresh,state,world,DateTime.UtcNow,session.Summary),e);
            }catch(Exception ex){Publish(Snapshot.Empty("Read error: "+ex.GetType().Name),e);}
            try{await Task.Delay(Volatile.Read(ref target)==null?500:Volatile.Read(ref refreshMs),stop.Token).ConfigureAwait(false);}catch(OperationCanceledException){break;}
        }
        SaveSession(true);
    }
    void Publish(Snapshot value,long e){if(!disposed&&e==Volatile.Read(ref epoch))Volatile.Write(ref snapshot,value);}
    public void Dispose(){disposed=true;stop.Cancel();if(Volatile.Read(ref checkpoint) is {} entry)Persist(entry,true);Volatile.Write(ref snapshot,Snapshot.Empty("Disposed"));}
}
