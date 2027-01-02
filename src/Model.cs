using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace DDO.XPAdvisor;

public enum Tier { Heroic, Epic, Legendary }
public enum Difficulty { Normal, Hard, Elite, Reaper, Casual }
public enum Goal { LevelXP, ReaperXP }
public enum PartyMode { Solo, Group }
public enum Completion { Unknown, NotCompleted, Active, Completed }
public enum WildernessKind { None, Slayer, Explorer, Rare }
public enum WildernessFilter { All, Slayers, Explorers, Rares }
public enum QuestSort { XpPerMinute, TotalXP, AverageXpPerMinute, LevelAscending, LevelDescending }
public readonly record struct QuestKey(uint Did, int Level) {
    public override string ToString() => $"{Did:X8}-{Level}";
}
public sealed record Quest(
    QuestKey Key, string Name, string Adventure, string Npc, string Location, string Entrance,
    Completion Status, string JournalStatus, bool MetadataRead, int? BaseXp, double? Minutes, bool NonDungeon,
    IReadOnlyList<uint> AliasDids, bool IsRaid=false, bool IsSlayer=false, bool? JournalAccepted=null,
    WildernessKind Wilderness=WildernessKind.None, uint? ObjectiveProgress=null, uint? ObjectiveGoal=null, IReadOnlyList<uint>? DestinationDids=null, string CompletionEvidence="", string? RawNpc=null, string? RawGiverArea=null, string? RawEntrance=null, string MetadataNpc="", int? CurrentFavor=null,string JournalCode="") {
    public Tier Tier => Key.Level < 20 ? DDO.XPAdvisor.Tier.Heroic : Key.Level < 30 ? DDO.XPAdvisor.Tier.Epic : DDO.XPAdvisor.Tier.Legendary;
}
public sealed record ExperienceTotals(long? Heroic,long? Epic,long? Legendary) {
    public long? For(Tier tier)=>tier switch{Tier.Heroic=>Heroic,Tier.Epic=>Epic,_=>Legendary};
}
public sealed record Character(string Server, ulong Id, string Name, int Level, int? Life, long? TierXp=null, string Area="",ExperienceTotals? Experience=null);
public sealed record SessionQuest(DateTime At,string Name,int? Level,string Difficulty,int? TotalXp,int? ReaperXp,double? Minutes) {
    public double? XpPerMinute=>TotalXp is >=0&&Minutes is double m&&double.IsFinite(m)&&m>0?TotalXp.Value/m:null;
}
public sealed record SessionSummary(Guid Id,DateTime Started,DateTime UpdatedAt,DateTime? EndedAt,long CharacterXp,bool HasCounter,bool CounterAvailable,long QuestXp,long ReaperXp,int Reports,SessionQuest[] Quests,int TurnedIn=0) {
    public double ElapsedMinutes(DateTime now)=>Math.Max(0,((EndedAt??now)-Started).TotalMinutes);
    public double? XpPerMinute(DateTime now)=>HasCounter&&ElapsedMinutes(now)>0?CharacterXp/ElapsedMinutes(now):null;
}
// The SDK's character XP counters are independent from the quest report list.
// Never add a reported award to the counter delta: that would double-count it.
public sealed class SessionTracker {
    string? server;
    ulong id;
    int? life;
    int lastLevel;
    Tier tier;
    long? counter;
    DateTime started,updated;
    Guid sessionId;
    bool hasCounter,available;
    long characterXp,questXp,reaperXp;
    int reports,turnedIn;
    readonly Dictionary<QuestKey,bool> accepted=[];
    public void ObserveJournal(IEnumerable<Quest> rows){
        foreach(var q in rows.Where(q=>!Engine.ExcludedType(q))){
            if(q.JournalAccepted is not bool active)continue;
            if(accepted.TryGetValue(q.Key,out bool prior)&&prior&&!active&&(Engine.SameText(q.JournalCode,"Completed")||Engine.SameText(q.JournalStatus,"Turned In")))turnedIn++;
            accepted[q.Key]=active;
        }
    }
    readonly List<SessionQuest> quests=[];
    readonly HashSet<SessionQuest> seen=[];
    SessionQuest[]? cached;
    public void Reset(){
        server=null;id=0;life=null;lastLevel=0;counter=null;started=updated=default;sessionId=Guid.Empty;
        hasCounter=available=false;characterXp=questXp=reaperXp=0;reports=turnedIn=0;accepted.Clear();
        quests.Clear();seen.Clear();cached=null;
    }
    public bool NeedsNewSession(Character c)=>server!=c.Server||id!=c.Id||c.Level<lastLevel||(life.HasValue&&c.Life.HasValue&&life!=c.Life);
    public void Observe(Character c,DateTime now){
        var nextTier=Engine.TierFor(c.Level);
        long? next=c.Experience?.For(nextTier)??c.TierXp;
        if(next is <0)next=null;
        if(NeedsNewSession(c)){
            Reset();server=c.Server;id=c.Id;life=c.Life;started=updated=now;sessionId=Guid.NewGuid();tier=nextTier;counter=next;
            hasCounter=available=next.HasValue;lastLevel=c.Level;return;
        }
        updated=now;if(c.Life.HasValue)life=c.Life;lastLevel=c.Level;
        if(tier!=nextTier){
            // Capture final XP earned in the old tier when the game exposes its counter.
            // Baseline the new tier at its current total; do not mistake a tier's initialization
            // or carryover XP for an award earned this session.
            var oldFinal=c.Experience?.For(tier);
            if(counter.HasValue&&oldFinal.HasValue&&oldFinal.Value>=counter.Value)characterXp+=oldFinal.Value-counter.Value;
            tier=nextTier;counter=next;
        }else if(next.HasValue){
            if(counter.HasValue&&next.Value>=counter.Value)characterXp+=next.Value-counter.Value;
            counter=next; // a lower counter is a rebase, not a negative award
        }
        available=next.HasValue;hasCounter|=available;
    }
    public bool AddReport(SessionQuest row){
        if(server==null||row.At<started||!seen.Add(row))return false;
        reports++;if(row.At>updated)updated=row.At;
        if(row.TotalXp is >=0)questXp+=row.TotalXp.Value;
        if(row.ReaperXp is >=0)reaperXp+=row.ReaperXp.Value;
        quests.Add(row);
        if(quests.Count>1000)quests.RemoveAt(0);
        cached=null;return true;
    }
    public SessionSummary? Summary=>server==null?null:new(sessionId,started,updated,null,characterXp,hasCounter,available,questXp,reaperXp,reports,cached??=quests.ToArray(),turnedIn);
}
public sealed record SessionArchiveResult(SessionSummary[] Sessions,int Unreadable);
public sealed class SessionArchiveStore(string root) {
    readonly object gate=new();
    string Folder(Character c)=>Path.Combine(root,"Sessions",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(c.Server+"|"+c.Id))));
    static SessionSummary Read(string path){
        if(new FileInfo(path).Length>10_000_000)throw new InvalidDataException("Session file too large.");
        var row=JsonSerializer.Deserialize<SessionSummary>(File.ReadAllText(path));
        if(row==null||row.Id==Guid.Empty||row.Quests==null||row.Started==default||row.UpdatedAt<row.Started||(row.EndedAt.HasValue&&row.EndedAt.Value<row.Started)||row.Reports<row.Quests.Length)
            throw new InvalidDataException("Invalid session record.");
        return row;
    }
    public void Save(Character c,SessionSummary value){
        lock(gate){
            var folder=Folder(c);Directory.CreateDirectory(folder);
            var path=Path.Combine(folder,value.Id.ToString("N")+".json");
            if(File.Exists(path)){
                var old=Read(path);
                if(old.UpdatedAt>value.UpdatedAt||(old.EndedAt.HasValue&&!value.EndedAt.HasValue))return;
            }
            var temporary=path+".tmp";
            File.WriteAllText(temporary,JsonSerializer.Serialize(value));
            File.Move(temporary,path,true);
        }
    }
    public SessionArchiveResult Load(Character c){
        lock(gate){
            var folder=Folder(c);if(!Directory.Exists(folder))return new([],0);
            var result=new List<SessionSummary>();int unreadable=0;
            foreach(var path in Directory.EnumerateFiles(folder,"*.json")){
                try{result.Add(Read(path));}catch{unreadable++;}
            }
            return new(result.OrderByDescending(x=>x.Started).ToArray(),unreadable);
        }
    }
}
public sealed record Run(DateTime At, QuestKey Key, Difficulty Difficulty, int Skull, PartyMode Party,
    int? BaseXp, int? TotalXp, int? ReaperXp, double Minutes, bool Completed);
public enum DestinationKind { QuestGiver, Entrance, AreaEntrance }
public enum ArrowMode { Both, QuestGiver, Entrance, Auto }
public sealed record Pin(uint Area, byte Region, uint Instance, Vector3 Position, string Name, DestinationKind Kind, string Source);
public sealed record World(uint Area, byte Region, uint Instance, bool Valid, Vector3 Player, Vector2? Forward, string AreaName, string QuestKey, Pin? Npc, Pin? Entrance, DateTime At, Pin? AreaEntrance=null, string AreaDestination="", string Diagnostic="", bool Accepted=false, bool SeekNpc=true, string TargetEntranceArea="", uint? LandblockRaw=null, bool OutdoorGrid=false, ushort? CellId=null, Vector2? CameraForward=null, string[]? AreaCandidates=null, string[][]? PlannedRoutes=null,MapPosition? MapPoint=null) {
    public static World Empty => new(0,0,0,false,default,null,"","",null,null,DateTime.MinValue);
}
public sealed record NavigationTarget(string QuestKey, string Name, string Npc, string Area, string Entrance, uint[] QuestDids, bool AreaOnly=false, bool Accepted=false, bool SeekNpc=true, string EntranceArea="", string CatalogEntrance="", uint[]? DestinationDids=null, string[]? GiverAreas=null, TravelLink[]? TravelLinks=null, string[]? AvoidAreas=null);
public sealed record EntranceCandidate(Pin Pin,int Confidence);
// A manually confirmed point on an exact map image can give an estimated bearing
// across interior cells without assuming their local coordinate frames are shared.
public sealed record MapPosition(uint Image,float Scale,int X,int Y){
    public bool Valid=>Image!=0&&float.IsFinite(Scale)&&Scale>0&&X>=0&&Y>=0;
}
public sealed record SavedDestination(string QuestKey, DestinationKind Kind, uint Area, byte Region, Vector3 Position, string AreaName, string Label, bool Observed=false, uint? LandblockRaw=null, bool OutdoorGrid=false, ushort? CellId=null, bool PreferManual=false, bool TravelVerified=false,MapPosition? MapPoint=null,string TransportNpc="",uint ObservedMapImage=0);
public sealed record ArrowBearing(Vector2 Direction, double Distance, bool Arrived, float HeightDifference, string Label, string Source, bool Estimated=false);
public sealed record Snapshot(Character? Character, Quest[] Quests, bool JournalFresh, string Status, World World, DateTime At, SessionSummary? Session=null) {
    public static Snapshot Empty(string status="Waiting for character") => new(null,[],false,status,World.Empty,DateTime.MinValue);
}
public sealed class Options {
    public AdvisorView View=AdvisorView.Recommended;
    public UiTheme Theme=UiTheme.Ocean;
    public ArrowStyle ArrowStyle=ArrowStyle.Triangle;
    public bool Compact,ArrowOnly,GroupByArea,AutoGuide=true,HideArrowInQuest=true;
    public float ArrivalDistance=2.5f;
    public int RefreshMs=80;
    public long NextLevelXpTarget,LevelCapXpTarget;
    public string FavorPatron="All";
    public bool FavorOnlyGain=true;
    public Difficulty Difficulty = Difficulty.Reaper;
    public int Skull = 1;
    public Goal Goal = Goal.LevelXP;
    public PartyMode Party = PartyMode.Solo;
    public bool AutoTier = true;
    public Tier Tier = Tier.Heroic;
    public int LevelOverride = 0, Below = 2, Above = 6, XpGoal = 0;
    // New range controls default to all allowed levels even with an older saved profile.
    public bool AllQuestLevels=false;
    public int LevelBelow=2, LevelAbove=6, ExactQuestLevel=0, MinimumXpPerMinute=0, MaximumTripMinutes=0;
    public bool OnlyCurrentArea=false, OnlyAccepted=false, ShowWildernessTab=true;
    public bool BestReaperAtLevel=false, ReaperAdjustedLevel=false, SagaOnly=false, FreeToPlayOnly=false;
    public string SelectedSaga="";
    public bool AutoQuestStage=true;
    public bool HideCompleted = false, ShowMini = false;
    public QuestSort Sort = QuestSort.AverageXpPerMinute;
    public float BonusPercent = 0, RepeatFactor = 1, TravelMinutes = 2, SoloTimeFactor = 1, GroupTimeFactor = .75f;
    public float FontScale = 1, WindowOpacity = .96f;
    public Vector4 TextColor = new(.92f,.94f,.96f,1);
    public bool AutoWindowScale = true, ShowArrowOverlay = true, AutoNavigateSelection = true, ShowArrowBackground = true, MirrorArrow = false, RememberVerifiedDestinations = true;
    public bool UseMapsterCache=true;
    public ArrowMode ArrowMode = ArrowMode.Auto;
    public float ArrowSize = 1, ArrowBackgroundOpacity = .85f, ArrowHeadingOffset = 0;
    public bool SmoothArrowRotation=true;
    public bool CameraRelativeArrows=true, MirrorCameraArrow=false;
    public float CameraHeadingOffset=0;
    public float ArrowSmoothingMs=120, NearEntranceTrimDegrees=0;
    public Vector4 NpcArrowColor = new(.35f,.95f,.55f,1), EntranceArrowColor = new(.2f,.72f,1,1), AreaArrowColor = new(1,.76f,.2f,1);
}
public sealed class QuestOverride {
    public uint Did;
    public int Level;
    public string Name = "";
    public bool Favourite,Blacklisted;
    public int Rating;
    public double? Minutes;
    public int? NormalXp, HardXp, EliteXp, ReaperBaseXp;
}
public sealed class Profile {
    public Options Settings = new();
    public List<LevelGuide> Guides=[];
    public Dictionary<Guid,GuideProgress> GuideProgresses=[];
    public Guid ActiveGuide;
    public DateTime LifeStarted;
    public List<double> PriorLifeMinutes=[];
    public GuideProgress Progress(LevelGuide g){if(!GuideProgresses.TryGetValue(g.Id,out var progress))GuideProgresses[g.Id]=progress=new();return progress;}
    public List<Run> Runs = [];
    public List<Run> PastRuns = [];
    public List<QuestOverride> Overrides = [];
    public HashSet<QuestKey> ConfirmedCompletion = [];
    public int LastLevel;
    public int? Life;
    public QuestOverride? Find(QuestKey key) => Overrides.FirstOrDefault(o=>o.Did==key.Did&&o.Level==key.Level);
    public QuestOverride Edit(Quest q) {
        var o=Find(q.Key);
        if(o!=null)return o;
        o=new(){Did=q.Key.Did,Level=q.Key.Level,Name=q.Name};
        Overrides.Add(o);return o;
    }
    public void ResetLife() {
        // Retain timing only for previous lives; never use past awards for current-life estimates.
        ConfirmedCompletion.Clear();
        if(LifeStarted!=default)PriorLifeMinutes.Add(Math.Max(0,(DateTime.UtcNow-LifeStarted).TotalMinutes));
        LifeStarted=DateTime.UtcNow;
        PastRuns.AddRange(Runs);if(PastRuns.Count>5000)PastRuns.RemoveRange(0,PastRuns.Count-5000);
        Runs.Clear();
    }
}
public sealed record Result(Quest Quest, double? XP, double? Minutes, string Source, double? XpPerMinute, double? AverageXpPerMinute=null, int RateSamples=0);

public static class Engine {
    // DH5 SDK DifficultyType.Solo is numeric zero: zero alone is not proof
    // that the compendium has a recorded completion. A solo completion needs
    // independent journal/favor/recorded-run evidence just like an unknown difficulty.
    public static Completion ClassifyJournalCompletion(string? code,string? status,string? highest,int? favor){
        if(SameText(code,"Completed")||SameText(status,"Completed")||favor is >0||
           new[]{"Casual","Normal","Hard","Elite","EliteFinished","Epic","Epic_Casual","Epic_Hard","Epic_Elite","Reaper","Epic_Reaper"}.Any(d=>SameText(highest,d)))
            return Completion.Completed;
        if(JournalAcceptance(code,status)==true)return Completion.Active;
        if(new[]{"Not Started","Not Completed","Not Begun","Available","Not Bestowed","Ready to Bestow"}.Any(s=>SameText(status,s)))return Completion.NotCompleted;
        return Completion.Unknown;
    }
    public static bool? JournalAcceptance(string? code,string? status){
        if(SameText(code,"Underway"))return true;
        if(new[]{"Underway","In Progress","Active","Accepted","Bestowed","In Journal","Quest Accepted"}.Any(x=>SameText(status,x)))return true;
        if(new[]{"Failed","Completed"}.Any(x=>SameText(code,x))||new[]{"Not Started","Not Completed","Not Begun","Available","Not Bestowed","Ready to Bestow","Completed","Failed","Abandoned"}.Any(x=>SameText(status,x)))return false;
        return null;
    }
    public static bool IsAccepted(Quest q)=>q.JournalAccepted??(q.Status==Completion.Active||JournalAcceptance(null,q.JournalStatus)==true);
    public static bool SeekNpc(Quest q,Options s)=>!IsAccepted(q)&&(s.AutoQuestStage||s.ArrowMode!=ArrowMode.Entrance);
    public static bool SeekEntrance(Quest q,Options s)=>IsAccepted(q)||(!s.AutoQuestStage&&(s.ArrowMode is ArrowMode.Both or ArrowMode.Entrance));
    public static string AreaGoal(NavigationTarget req){
        return req.AreaOnly?req.Area:req.Accepted||!req.SeekNpc?
            (!string.IsNullOrWhiteSpace(req.EntranceArea)?req.EntranceArea:SameArea(req.Entrance,req.Area)||!RouteCatalog.IsKnownArea(req.Entrance)?"":req.Entrance):req.Area;
    }
    public static string[][] AreaRoutes(NavigationTarget req,string current){
        if(!req.AreaOnly&&!req.Accepted&&req.SeekNpc&&req.GiverAreas?.Any(g=>SameArea(current,g))==true)return [];
        var goal=AreaGoal(req);
        var primary=RouteCatalog.QuestPaths(req,current,goal);
        if(primary.Length==0&&req.AvoidAreas is {Length:>0})primary=RouteCatalog.Paths(current,goal,req.TravelLinks);
        if(!req.AreaOnly&&!req.Accepted&&req.SeekNpc&&primary.Length==0&&req.GiverAreas is {Length:>0} candidates)
            return candidates.SelectMany(g=>RouteCatalog.Paths(current,g,req.TravelLinks,req.AvoidAreas))
                .OrderBy(p=>p.Length).ThenBy(p=>p[0],StringComparer.OrdinalIgnoreCase)
                .GroupBy(p=>AreaRouteKey(p[0])).Select(g=>g.First()).ToArray();
        return primary;
    }
    public static string[] AreaDestinations(NavigationTarget req,string area,string mapArea){
        string current=string.IsNullOrWhiteSpace(mapArea)?area:mapArea;
        string goal=AreaGoal(req);
        if(SameArea(current,goal))return [];
        if(!req.AreaOnly&&!req.Accepted&&req.SeekNpc&&req.GiverAreas?.Any(g=>SameArea(current,g))==true)return [];
        var routes=AreaRoutes(req,current);
        // No known route: probe for an exact live portal to the goal, not guessed intermediate areas.
        if(routes.Length>0)return routes.Select(p=>p[0]).ToArray();
        if(!req.AreaOnly&&!req.Accepted&&req.SeekNpc&&req.GiverAreas is {Length:>0} candidates)
            return new[]{goal}.Concat(candidates).Where(g=>!string.IsNullOrWhiteSpace(g)).GroupBy(AreaRouteKey).Select(g=>g.First()).ToArray();
        return string.IsNullOrWhiteSpace(goal)?[]:[goal];
    }
    public static Pin? BestAreaPortal(IEnumerable<string> orderedAreas,IEnumerable<EntranceCandidate> candidates){
        var available=candidates.Where(p=>p.Pin.Kind==DestinationKind.AreaEntrance).ToArray();
        foreach(var next in orderedAreas){
            var pin=BestEntrance(available.Where(p=>SameArea(p.Pin.Name,next)));
            if(pin!=null)return pin;
        }
        return null;
    }
    public static bool KnownPublicTravelLink(string from,string to)=>RouteCatalog.KnownLink(from,to);
    public static string EntranceLabelKey(string? value){
        if(string.IsNullOrWhiteSpace(value))return "";
        string s=value.Trim();
        foreach(var prefix in new[]{"Entrance to ","Enter: ","Enter ","Portal to "})
            if(s.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)){s=s[prefix.Length..];break;}
        // A punctuation/spacing variation is allowed, not a substring or approximate name.
        if(s.StartsWith("the ",StringComparison.OrdinalIgnoreCase))s=s[4..];
        var key=new string(s.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return key switch{"HOUSEFROMBEYOND"=>"HUTFROMBEYOND","WILDERNESSCAMPSITE"=>"CAMPSITE",_=>key};
    }
    public static bool EntranceLabel(string? candidate,string? expected){
        string key=EntranceLabelKey(expected);
        return key.Length>=5&&key is not ("ENTRANCE" or "DUNGEON" or "PORTAL" or "CAVERN" or "DOORWAY")&&EntranceLabelKey(candidate)==key;
    }
    public static int EntranceConfidence(NavigationTarget req,IEnumerable<string?> names,bool exactQuestDid,bool portalEvidence,bool questLocationNote,bool knownExterior,bool exactDestinationDid=false){
        if(!string.IsNullOrWhiteSpace(req.EntranceArea)&&!knownExterior)return 0;
        if(exactQuestDid)return 100;
        if(exactDestinationDid&&portalEvidence)return 95;
        var labels=names.Where(n=>!string.IsNullOrWhiteSpace(n)).ToArray();
        bool door=labels.Any(n=>(!SameArea(req.Entrance,req.Area)||knownExterior)&&EntranceLabel(n,req.Entrance)||EntranceLabel(n,req.CatalogEntrance));
        bool quest=labels.Any(n=>EntranceLabel(n,req.Name));
        if(questLocationNote&&(quest||door))return 90;
        if(portalEvidence&&door)return 80;
        if(portalEvidence&&quest)return 70;
        if(knownExterior&&labels.Any(n=>EntranceLabel(n,req.CatalogEntrance)||EntranceLabel(n,req.Name)))return 50;
        return 0;
    }
    public static Pin? BestEntrance(IEnumerable<EntranceCandidate> options){
        var candidates=options.Where(o=>o.Confidence>0&&Valid(o.Pin.Position)).OrderByDescending(o=>o.Confidence).ToArray();
        if(candidates.Length==0)return null;
        var best=candidates[0];
        // Duplicate map notes/door objects within a few world units refer to the same location.
        // Two equally strong, spatially different matches are ambiguous.
        return candidates.Any(c=>c.Confidence==best.Confidence&&Distance(c.Pin.Position,best.Pin.Position)>4)?null:best.Pin;
    }
    public static string EntranceAreaFor(Quest q)=>NexusCatalog.EntranceArea(q);

    public static (int Min,int Max) LevelRange(Character c,Options s)=>s.AllQuestLevels?(1,100):(Math.Max(1,c.Level-Math.Clamp(s.LevelBelow,0,100)),Math.Min(100,c.Level+Math.Clamp(s.LevelAbove,0,100)));
    public static bool LevelMatches(Quest q,Character c,Options s){
        if(s.BestReaperAtLevel)return q.Key.Level==(s.ReaperAdjustedLevel?c.Level-2:c.Level);
        var (min,max)=LevelRange(c,s);
        int exact=s.ExactQuestLevel>=min&&s.ExactQuestLevel<=max?s.ExactQuestLevel:0;
        return q.Key.Level>=min&&q.Key.Level<=max&&(exact==0||q.Key.Level==exact);
    }
    public static double? EffectiveRate(Result r)=>r.AverageXpPerMinute??r.XpPerMinute;
    public static Tier TierFor(int level) => level<20?Tier.Heroic:level<30?Tier.Epic:Tier.Legendary;
    public static bool IsComplete(Quest q, Profile p) => q.Status==Completion.Completed||p.ConfirmedCompletion.Contains(q.Key)||p.Runs.Any(r=>r.Key==q.Key&&r.Completed);
    public static bool HideAsCompleted(Quest q,Profile p)=>p.Settings.HideCompleted&&IsComplete(q,p)&&!IsAccepted(q);
    // Reaper preset is a ranking preference only, never a server access/chain test.
    public static Difficulty EffectiveDifficulty(Options s)=>s.BestReaperAtLevel||s.Goal==Goal.ReaperXP?Difficulty.Reaper:s.Difficulty;
    public static Goal EffectiveGoal(Options s)=>s.BestReaperAtLevel?Goal.LevelXP:s.Goal;
    public static QuestSort EffectiveSort(Options s)=>s.BestReaperAtLevel?QuestSort.TotalXP:s.Sort;
    public static string PackLabel(Quest q)=>SeedData.PackLabel(q.Name,q.Key.Level);
    public static bool MatchesSaga(Quest q,Options s)=>!s.SagaOnly||
        SagaCatalog.For(q.Name,q.Key.Level).Any(saga=>string.IsNullOrWhiteSpace(s.SelectedSaga)||SameText(saga,s.SelectedSaga));
    public static bool MatchesSearch(Quest q,string filter)=>string.IsNullOrWhiteSpace(filter)||
        new[]{q.Name,q.Adventure,q.Location,q.Entrance,PackLabel(q)}.Concat(SagaCatalog.For(q.Name,q.Key.Level)).Any(v=>v.Contains(filter,StringComparison.OrdinalIgnoreCase));
    public static Result Score(Quest q, Profile p, int level) {
        var s=p.Settings;var difficulty=EffectiveDifficulty(s);var goal=EffectiveGoal(s);
        var o=p.Find(q.Key);
        var seed=SeedData.Find(q.Name,q.Key.Level);
        var runs=p.Runs.Where(r=>r.Key==q.Key&&r.Completed&&r.Difficulty==difficulty&&r.Party==s.Party&&
            (difficulty!=Difficulty.Reaper||r.Skull==s.Skull)&&r.Minutes>0&&double.IsFinite(r.Minutes)).OrderByDescending(r=>r.At).Take(8).ToArray();
        var oldTimes=p.PastRuns.Where(r=>r.Key==q.Key&&r.Completed&&r.Difficulty==difficulty&&r.Party==s.Party&&(difficulty!=Difficulty.Reaper||r.Skull==s.Skull)&&r.Minutes>0&&double.IsFinite(r.Minutes)).OrderByDescending(r=>r.At).Take(8);
        double? medianTime=Median(runs.Select(r=>r.Minutes))??Median(oldTimes.Select(r=>r.Minutes));
        double? duration=medianTime??o?.Minutes??q.Minutes??seed?.Minutes;
        if(duration is double d && medianTime==null)duration=d*(s.Party==PartyMode.Solo?s.SoloTimeFactor:s.GroupTimeFactor);
        if(duration is double m && (!double.IsFinite(m)||m<=0))duration=null;
        double? xp=null;string source="No XP data";
        if(goal==Goal.ReaperXP) {
            if(difficulty==Difficulty.Reaper){xp=Median(runs.Where(r=>r.ReaperXp is >=0).Select(r=>(double)r.ReaperXp!.Value));source=xp.HasValue?"Personal RXP":"No RXP history";}
        }else{
            // Prefer observed actual awards. Avoid applying configured bonuses again to historic totals.
            xp=Median(runs.Where(r=>r.TotalXp is >=0).Select(r=>(double)r.TotalXp!.Value));
            if(xp.HasValue)source="Personal award";
            else{
                int? baseXp=difficulty switch {
                    Difficulty.Casual=>seed?.Casual, Difficulty.Normal=>o?.NormalXp??seed?.Normal??q.BaseXp, Difficulty.Hard=>o?.HardXp??seed?.Hard,
                    Difficulty.Elite=>o?.EliteXp??seed?.Elite, Difficulty.Reaper=>o?.ReaperBaseXp??seed?.Reaper??o?.EliteXp??seed?.Elite, _=>null};
                // If the only known data is a game base-XP override, do not fabricate difficulty-specific XP.
                if(baseXp is >0){
                    xp=baseXp.Value*(1+Math.Clamp(s.BonusPercent,0,500)/100.0);
                    if(IsComplete(q,p))xp*=Math.Clamp(s.RepeatFactor,0,1);
                    source=difficulty==Difficulty.Reaper&&o?.ReaperBaseXp==null&&seed?.Reaper==null?"Elite base proxy (Reaper base unknown)":"Estimated from base";
                }else if(q.BaseXp is >0){
                    xp=q.BaseXp.Value*(1+Math.Clamp(s.BonusPercent,0,500)/100.0);
                    if(IsComplete(q,p))xp*=Math.Clamp(s.RepeatFactor,0,1);
                    source="Base XP proxy (difficulty unknown)";
                }
            }
        }
        double? rate=xp.HasValue&&duration.HasValue?xp.Value/(duration.Value+Math.Clamp(s.TravelMinutes,0,60)):null;
        string timeSource=medianTime.HasValue?"personal time":o?.Minutes.HasValue==true?"custom time":q.Minutes.HasValue?"game-listed duration":seed?.Minutes!=null?"catalog estimated time":"no time data";
        if(goal==Goal.LevelXP&&seed!=null&&runs.Length==0&&o?.NormalXp==null&&o?.HardXp==null&&o?.EliteXp==null&&o?.ReaperBaseXp==null)source+=$" ({seed.Source})";
        var rateRuns=runs.Where(r=>((goal==Goal.ReaperXP?r.ReaperXp:r.TotalXp) is >=0)&&(goal!=Goal.ReaperXP||difficulty==Difficulty.Reaper)).ToArray();
        double? average=rateRuns.Length>0?rateRuns.Sum(r=>(double)(goal==Goal.ReaperXP?r.ReaperXp!.Value:r.TotalXp!.Value))/rateRuns.Sum(r=>r.Minutes+Math.Clamp(s.TravelMinutes,0,60)):null;
        return new(q,xp,duration,source+"; "+timeSource,rate,average,rateRuns.Length);
    }
    public static Result[] Rank(Snapshot snap, Profile p, bool all=false, string filter="") {
        if(snap.Character is not {} c)return [];
        var s=p.Settings;
        // Rank normal quests actually reported by the compendium. No ownership, flag,
        // chain, prerequisite, min-level access, group access or eligibility checks.
        var rows=snap.Quests.Where(q=>!ExcludedType(q)&&LevelMatches(q,c,s)&&(s.BestReaperAtLevel||s.AutoTier||q.Tier==s.Tier))
            .Where(q=>MatchesSearch(q,filter)&&MatchesSaga(q,s)&&(!s.FreeToPlayOnly||SeedData.IsFreeToPlay(q.Name,q.Key.Level)))
            .Where(q=>!s.OnlyAccepted||IsAccepted(q))
            .Where(q=>!s.OnlyCurrentArea||SameArea(c.Area,q.Location)||SameArea(c.Area,q.Entrance)||SameArea(c.Area,EntranceAreaFor(q)))
            .Where(q=>all||(!HideAsCompleted(q,p)&&p.Find(q.Key)?.Blacklisted!=true))
            .Select(q=>Score(q,p,c.Level))
            .Where(r=>s.MinimumXpPerMinute<=0||EffectiveRate(r) is double rate&&rate>=s.MinimumXpPerMinute)
            .Where(r=>s.MaximumTripMinutes<=0||r.Minutes is double minutes&&minutes+Math.Clamp(s.TravelMinutes,0,60)<=s.MaximumTripMinutes);
        double? Value(Result r)=>EffectiveSort(s) switch{
            QuestSort.TotalXP=>r.XP,QuestSort.XpPerMinute=>r.XpPerMinute,
            QuestSort.LevelAscending=>-r.Quest.Key.Level,QuestSort.LevelDescending=>r.Quest.Key.Level,
            _=>EffectiveRate(r)};
        return rows.OrderByDescending(r=>!s.BestReaperAtLevel&&!all&&p.Find(r.Quest.Key)?.Favourite==true)
            .ThenByDescending(r=>Value(r).HasValue).ThenByDescending(r=>Value(r)??0)
            .ThenByDescending(r=>EffectiveRate(r)??0)
            .ThenByDescending(r=>r.XP??0).ThenBy(r=>Math.Abs(c.Level-r.Quest.Key.Level)).ThenBy(r=>r.Quest.Name).ToArray();
    }
    public static WildernessKind WildernessCategory(Quest q){
        if(q.Wilderness!=WildernessKind.None)return q.Wilderness;
        if(q.Name.StartsWith("Slayer:",StringComparison.OrdinalIgnoreCase)||q.Name.StartsWith("Slayers:",StringComparison.OrdinalIgnoreCase))return WildernessKind.Slayer;
        if(q.Name.StartsWith("Exploration:",StringComparison.OrdinalIgnoreCase)||q.Name.StartsWith("Explorer:",StringComparison.OrdinalIgnoreCase)||q.Name.StartsWith("Explorers:",StringComparison.OrdinalIgnoreCase))return WildernessKind.Explorer;
        if(q.Name.StartsWith("Rare Encounters:",StringComparison.OrdinalIgnoreCase)||q.Name.StartsWith("Rare Encounter:",StringComparison.OrdinalIgnoreCase))return WildernessKind.Rare;
        return q.IsSlayer?WildernessKind.Slayer:WildernessKind.None;
    }
    public static bool ExcludedType(Quest q)=>q.NonDungeon||q.IsRaid||WildernessCategory(q)!=WildernessKind.None;
    public static Quest[] WildernessRows(Snapshot snap,WildernessFilter filter,string search,bool currentAreaOnly=false)=>snap.Quests
        .Where(q=>!q.IsRaid&&WildernessCategory(q)!=WildernessKind.None)
        .Where(q=>filter switch{WildernessFilter.Slayers=>WildernessCategory(q)==WildernessKind.Slayer,WildernessFilter.Explorers=>WildernessCategory(q)==WildernessKind.Explorer,WildernessFilter.Rares=>WildernessCategory(q)==WildernessKind.Rare,_=>true})
        .Where(q=>string.IsNullOrWhiteSpace(search)||q.Name.Contains(search,StringComparison.OrdinalIgnoreCase)||q.Location.Contains(search,StringComparison.OrdinalIgnoreCase)||q.Entrance.Contains(search,StringComparison.OrdinalIgnoreCase)||q.Adventure.Contains(search,StringComparison.OrdinalIgnoreCase))
        .Where(q=>!currentAreaOnly||SameArea(snap.Character?.Area,q.Location)||SameArea(snap.Character?.Area,q.Entrance))
        .OrderBy(q=>q.Location).ThenBy(q=>WildernessCategory(q)).ThenBy(q=>q.Key.Level).ThenBy(q=>q.Name).ToArray();
    static double? Median(IEnumerable<double> seq){var a=seq.Where(double.IsFinite).OrderBy(v=>v).ToArray();return a.Length==0?null:(a[(a.Length-1)/2]+a[a.Length/2])/2;}
    public static bool Valid(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
    public static double Distance(Vector3 a,Vector3 b)=>Vector3.Distance(a,b);
    public static bool Fresh(World w,DateTime now) => w.Valid&&w.Area!=0&&Valid(w.Player)&&(now-w.At).TotalSeconds is >=0 and <2.5;
    public static bool SameText(string? a,string? b) =>
        !string.IsNullOrWhiteSpace(a)&&!string.IsNullOrWhiteSpace(b)&&string.Equals(a.Trim(),b.Trim(),StringComparison.OrdinalIgnoreCase);
    public static bool SameTextOrEmpty(string? a,string? b)=>string.IsNullOrWhiteSpace(a)&&string.IsNullOrWhiteSpace(b)||SameText(a,b);
    static string NormalizeArea(string text) {
        var s=StaticMapCatalog.BaseArea(text.Trim()).ToLowerInvariant();if(s.StartsWith("the "))s=s[4..];
        s=string.Join(" ",s.Split(' ',StringSplitOptions.RemoveEmptyEntries));
        return s switch{
            "windspyre sparrow" or "windspyre falcon" or "windspyre gryphon" or "volant signet" or "volant manifest" or "volant alcazar" or "stormglory bolt" or "stormglory tempest" or "stormglory typhoon" or "daedalean glaive" or "daedalean trefoil" or "daedalean kraken" or "guild ship" or "guild airship"=>"guild airship",
            "blood and wine tavern" or "blood on the vine tavern"=>"blood on the vine tavern",
            "village of tanaroa"=>"isle of dread - village of tanaroa",
            "gatekeeper's grove" or "gatekeepers grove" or "gatekeepers’ grove" or "gatekeeper’s grove"=>"gatekeepers' grove",
            "stormreach harbor"=>"harbor",
            "the twelve enclave" or "twelve enclave"=>"twelve",
            "house jorasco"=>"house jorasco enclave",
            "house kundarak"=>"house kundarak enclave",
            "house deneith"=>"house deneith enclave",
            "anvil fire inn"=>"anvilfire inn",
            "house phiarlan"=>"house phiarlan enclave",
            "house cannith"=>"house cannith enclave",
            "hall of heroes (eberron)"=>"hall of heroes - eberron",
            "hall of heroes (forgotten realms)"=>"hall of heroes - forgotten realms",
            "land of lamordia"=>"lamordia",
            "sharn clifftop tower district" or "sharn - tower district" or "clifftop tower district"=>"sharn - clifftop tower district",
            "cliffside docks district" or "sharn cliffside docks district"=>"sharn - cliffside docks district",
            "aussircaex’s valley"=>"aussircaex's valley",
            "three barrel cove"=>"three-barrel cove",
            "spinner’s prison"=>"spinner's prison",
            "eveningstar cavern"=>"eveningstar caverns",
            "house from beyond"=>"hut from beyond",
            "king’s forest" or "kings forest"=>"king's forest",
            _=>s
        };
    }
    public static string AreaRouteKey(string area)=>"AREA:"+NormalizeArea(area);
    public static bool PortalAreaName(string? candidate,string? expected){
        if(string.IsNullOrWhiteSpace(candidate)||string.IsNullOrWhiteSpace(expected))return false;
        if(SameArea(candidate,expected))return true;
        string n=candidate.Trim();
        foreach(var prefix in new[]{"Enter ","Entrance to ","To ","Go to ","Travel to ","Portal to ","Gate to ","Exit to ","Back to ","Return to "})
            if(n.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&SameArea(n[prefix.Length..],expected))return true;
        foreach(var suffix in new[]{" Entrance"," Gate"," Portal"," Exit"})
            if(n.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)&&SameArea(n[..^suffix.Length],expected))return true;
        return false;
    }
    public static bool GenericDoorLabel(string? label){
        if(string.IsNullOrWhiteSpace(label))return false;
        var name=label.Trim();
        return new[]{"Door","Exit","Entrance","Portal","Doorway","Front Door","Back Door","Exit Door"}.Any(n=>SameText(n,name));
    }
    public static bool ExplicitAreaPortalLabel(string? candidate,string? expected){
        if(string.IsNullOrWhiteSpace(candidate)||string.IsNullOrWhiteSpace(expected)||SameArea(candidate,expected))return false;
        return PortalAreaName(candidate,expected);
    }
    public static bool SameArea(string? a,string? b) => !string.IsNullOrWhiteSpace(a)&&!string.IsNullOrWhiteSpace(b)&&NormalizeArea(a)==NormalizeArea(b);
    public static Vector2? ForwardFromRotation(Quaternion q){
        if(!float.IsFinite(q.X)||!float.IsFinite(q.Y)||!float.IsFinite(q.Z)||!float.IsFinite(q.W)||q.LengthSquared()<.00001f)return null;
        // Live DDO report: the SDK heading faces the opposite of the previous +Y assumption.
        var d=Vector3.Transform(-Vector3.UnitY,Quaternion.Normalize(q));var f=new Vector2(d.X,d.Y);
        return f.LengthSquared()>.00001f?Vector2.Normalize(f):null;
    }
    // Use a horizontal world-space camera look vector, independent of character rotation.
    // Do not use the camera's position as the origin of the quest bearing.
    public static Vector2? CameraDirection(Vector3 eye,Vector3 target){
        if(!Valid(eye)||!Valid(target))return null;
        var flat=new Vector2(target.X-eye.X,target.Y-eye.Y);
        float length=flat.LengthSquared();
        return float.IsFinite(length)&&length>.00001f?Vector2.Normalize(flat):null;
    }
    public static bool UsesCamera(World w,Options s)=>s.CameraRelativeArrows&&w.CameraForward is Vector2 f&&
        float.IsFinite(f.X)&&float.IsFinite(f.Y)&&float.IsFinite(f.LengthSquared())&&f.LengthSquared()>.00001f;
    public static ArrowBearing? GuidanceBearing(World w,Pin? pin,Options s)=>UsesCamera(w,s)?
        Bearing(w with{Forward=w.CameraForward},pin,s.CameraHeadingOffset,s.MirrorCameraArrow):
        Bearing(w,pin,s.ArrowHeadingOffset,s.MirrorArrow);
    public static bool PhysicalEntranceEvidence(bool mapNote,bool destination,bool explicitTeleportQuest)=>
        !mapNote&&(destination||explicitTeleportQuest);
    internal static uint? CatalogDestination(MapMarker? marker,NavigationTarget req,bool knownExterior)=>
        knownExterior&&marker is {Door:true,Did:>0}&&marker.Quests.Any(q=>SameText(q,req.Name))?marker.Did:null;
    public static double HorizontalDistance(Vector3 a,Vector3 b)=>Vector2.Distance(new(a.X,a.Y),new(b.X,b.Y));
    public static bool IsEstimatedPin(Pin pin)=> (pin.Source is "Last observed travel NPC" or "Manually saved travel NPC")||MapsterCache.IsCached(pin)||StaticMapCatalog.IsEstimate(pin)||(pin.Source.Contains("entrance marker estimate",StringComparison.OrdinalIgnoreCase)||pin.Source.Contains("area portal marker estimate",StringComparison.OrdinalIgnoreCase)||pin.Source.Contains("saved map estimate",StringComparison.OrdinalIgnoreCase)||pin.Source.Contains("Wilderness map estimate",StringComparison.OrdinalIgnoreCase));
    // User-confirmed correction controls remain visible independently of live arrows and quest stage.
    public static string ManualCorrectionBlockReason(World w,NavigationTarget req,DestinationKind kind,DateTime now,string verifiedExterior=""){
        if(kind!=DestinationKind.AreaEntrance&&req.AreaOnly)return "Select a quest first.";
        if(w.Diagnostic=="Inside the selected quest")return "Return to the public quest entrance.";
        if(!Fresh(w,now)||w.QuestKey!=req.QuestKey||w.Accepted!=req.Accepted||w.SeekNpc!=req.SeekNpc||
            !SameTextOrEmpty(w.TargetEntranceArea,req.EntranceArea)||string.IsNullOrWhiteSpace(w.AreaName))return "Waiting for valid current location.";
        if(kind==DestinationKind.QuestGiver&&SameArea(w.AreaName,"Guild Airship"))return "Guild ship NPC locations are live-only.";
        if(kind==DestinationKind.Entrance){
            var exterior=string.IsNullOrWhiteSpace(verifiedExterior)?req.EntranceArea:verifiedExterior;
            if(!string.IsNullOrWhiteSpace(exterior)&&!SameArea(w.AreaName,exterior))return "Entrance: travel to "+exterior+".";
        }
        if(kind==DestinationKind.AreaEntrance){
            if(string.IsNullOrWhiteSpace(w.AreaDestination)||SameArea(w.AreaName,w.AreaDestination))return "No next area selected.";
            if(RouteCatalog.LiveOnly(w.AreaName,w.AreaDestination)&&
                (SameArea(w.AreaName,"Guild Airship")||w.MapPoint is not {Valid:true}||!w.LandblockRaw.HasValue))return "This travel NPC requires live navigation or a valid local map.";
        }
        return "";
    }
    // Changing quest, stage, map, instance, interior cell or destination requires a fresh confirmation.
    public static string ManualCorrectionKey(World w,NavigationTarget req,DestinationKind kind,string verifiedExterior="")=>
        $"{req.QuestKey}|{req.Accepted}|{req.SeekNpc}|{req.Npc}|{req.Entrance}|{verifiedExterior}|{kind}|{w.Area}|{w.Region}|{w.Instance}|{AreaRouteKey(w.AreaName)}|{w.MapPoint?.Image}|{w.OutdoorGrid}|{(w.OutdoorGrid?0u:w.LandblockRaw)}|{(w.OutdoorGrid?(ushort)0:w.CellId)}|{(kind==DestinationKind.AreaEntrance?w.AreaDestination:"")}";
    public static SavedDestination? ObservedDestination(World w,NavigationTarget req,Pin? pin,DateTime now){
        if(pin==null||!Fresh(w,now)||w.QuestKey!=req.QuestKey||w.Accepted!=req.Accepted||w.SeekNpc!=req.SeekNpc||
            !SameTextOrEmpty(w.TargetEntranceArea,req.EntranceArea)||string.IsNullOrWhiteSpace(w.AreaName)||
            pin.Area!=w.Area||pin.Region!=w.Region||pin.Instance!=w.Instance||!Valid(pin.Position)||
            IsEstimatedPin(pin)||pin.Source==StaticMapCatalog.ConfirmedPortalSource)return null;
        if(pin.Kind==DestinationKind.QuestGiver&&(SameArea(w.AreaName,"Guild Airship")||!req.SeekNpc||req.AreaOnly||
            !SameText(req.Npc,pin.Name)||pin.Source is not ("Selected matching NPC" or "Loaded matching NPC")))return null;
        if(pin.Kind==DestinationKind.AreaEntrance&&(string.IsNullOrWhiteSpace(w.AreaDestination)||!SameArea(pin.Name,w.AreaDestination)))return null;
        bool transporter=pin.Kind==DestinationKind.AreaEntrance&&pin.Source=="Live transport NPC";
        string transport="";
        uint image=w.MapPoint is {Valid:true} mp?mp.Image:0;
        if(transporter){
            if(SameArea(w.AreaName,"Guild Airship"))return null;
            var link=RouteCatalog.Link(w.AreaName,w.AreaDestination);
            if(link is not {LiveOnly:true}||link.Labels.Length==0||image==0||!w.LandblockRaw.HasValue)return null;
            transport=link.Labels[0];
        }else if(pin.Kind==DestinationKind.AreaEntrance&&RouteCatalog.LiveOnly(w.AreaName,w.AreaDestination))return null;
        var key=pin.Kind==DestinationKind.AreaEntrance?AreaRouteKey(w.AreaDestination):w.QuestKey;
        return new(key,pin.Kind,w.Area,w.Region,pin.Position,w.AreaName,pin.Name,true,w.LandblockRaw,w.OutdoorGrid,w.CellId,false,
            !transporter&&pin.Kind==DestinationKind.AreaEntrance&&pin.Source.Contains("verified area portal",StringComparison.Ordinal),null,transport,image);
    }
    public static bool ShouldRefineEntrance(Pin? entrance,Vector3 player,bool staticReady,Vector3? staticPoint)=>
        entrance!=null?IsEstimatedPin(entrance)&&HorizontalDistance(entrance.Position,player)<=45:
        !staticReady||staticPoint is Vector3 point&&HorizontalDistance(point,player)<=45;
    // Real teleport metadata outweighs a decorative map-note/marker bearing.
    public static int PhysicalEntranceConfidence(int confidence,bool physical)=>confidence>0&&physical?confidence+35:confidence;
    public static Vector2 TrimEntranceDirection(Vector2 direction,double distance,float degrees){
        if(!float.IsFinite(degrees)||!double.IsFinite(distance)||direction.LengthSquared()<.00001f)return direction;
        float weight=(float)Math.Clamp((25-distance)/15,0,1);
        float angle=Math.Clamp(degrees,-25,25)*weight*MathF.PI/180;
        float c=MathF.Cos(angle),s=MathF.Sin(angle);
        return new(direction.X*c-direction.Y*s,direction.X*s+direction.Y*c);
    }
    public static Pin? ResolvePin(World w,string questKey,DestinationKind kind,IEnumerable<SavedDestination> saved,DateTime now){
        if(!Fresh(w,now)||w.QuestKey!=questKey)return null;
        var live=kind switch{DestinationKind.QuestGiver=>w.Npc,DestinationKind.Entrance=>w.Entrance,_=>w.AreaEntrance};
        if(kind==DestinationKind.AreaEntrance && (string.IsNullOrWhiteSpace(w.AreaDestination)||SameArea(w.AreaName,w.AreaDestination)))return null;
        if(live!=null&&(live.Kind!=kind||live.Area!=w.Area||live.Region!=w.Region||live.Instance!=w.Instance||!Valid(live.Position)))live=null;
        var storageKey=kind==DestinationKind.AreaEntrance?AreaRouteKey(w.AreaDestination):questKey;
        var matches=saved.Where(s=>string.IsNullOrEmpty(s.TransportNpc)&&s.QuestKey==storageKey&&s.Kind==kind&&s.Area==w.Area&&s.Region==w.Region&&Valid(s.Position)&&SameCoordinateFrame(w,s)&&(s.ObservedMapImage==0||w.MapPoint==null||s.ObservedMapImage==w.MapPoint.Image)&&(s.MapPoint==null||w.MapPoint==null||s.MapPoint.Image==w.MapPoint.Image)).Take(2).ToArray();
        // An explicitly corrected entrance is more accurate than the portal object origin.
        if((kind is DestinationKind.Entrance or DestinationKind.AreaEntrance)&&matches.Length==1&&matches[0].PreferManual&&!matches[0].Observed)
            return new Pin(w.Area,w.Region,w.Instance,matches[0].Position,matches[0].Label,kind,kind==DestinationKind.Entrance?"Manually corrected entrance":"Manually corrected area portal");
        if(live!=null&&!IsEstimatedPin(live))return live;
        if(matches.Length==1)return new Pin(w.Area,w.Region,w.Instance,matches[0].Position,matches[0].Label,kind,matches[0].Observed?"Last verified location":"Saved destination");
        if(live!=null)return live;
        // Indoor local coordinates are cell-relative. Only project an explicit manual
        // correction from the identical map image and scale; never use another floor/map.
        if((kind is DestinationKind.Entrance or DestinationKind.AreaEntrance) && !w.OutdoorGrid && w.MapPoint is {Valid:true} current){
            var projected=saved.Where(s=>string.IsNullOrEmpty(s.TransportNpc)&&s.QuestKey==storageKey&&s.Kind==kind&&s.Area==w.Area&&s.Region==w.Region&&
                s.PreferManual&&!s.Observed&&!s.OutdoorGrid&&s.MapPoint is {Valid:true} target&&target.Image==current.Image&&Math.Abs(target.Scale-current.Scale)<=current.Scale*.02f).Take(2).ToArray();
            if(projected.Length==1){
                var target=projected[0].MapPoint!;
                var point=w.Player+new Vector3(((float)target.X-current.X)/current.Scale,((float)current.Y-target.Y)/current.Scale,0);
                if(Valid(point))return new Pin(w.Area,w.Region,w.Instance,point,projected[0].Label,kind,"Manually saved map estimate");
            }
        }
        return null;
    }
    public static bool SameCoordinateFrame(World w,SavedDestination s)=>
        w.LandblockRaw==null?s.LandblockRaw==null:
        s.LandblockRaw!=null&&w.OutdoorGrid==s.OutdoorGrid&&(w.OutdoorGrid||w.LandblockRaw==s.LandblockRaw&&w.CellId==s.CellId);
    public static ArrowBearing? Bearing(World w,Pin? pin,float offsetDegrees,bool mirror){
        if(pin==null||w.Forward is not Vector2 forward||!Valid(pin.Position)||!Valid(w.Player)||
            pin.Area!=w.Area||pin.Region!=w.Region||pin.Instance!=w.Instance||!float.IsFinite(forward.X)||!float.IsFinite(forward.Y)||forward.LengthSquared()<.00001f)return null;
        var delta=pin.Position-w.Player;var flat=new Vector2(delta.X,delta.Y);
        float angle=(float.IsFinite(offsetDegrees)?offsetDegrees:0)*MathF.PI/180;
        float c=MathF.Cos(angle),s=MathF.Sin(angle);
        var f=Vector2.Normalize(forward);
        f=new Vector2(c*f.X-s*f.Y,s*f.X+c*f.Y);
        var right=new Vector2(f.Y,-f.X);
        var dir=flat.LengthSquared()<.00001f?Vector2.Zero:Vector2.Normalize(new Vector2(Vector2.Dot(flat,right)*(mirror?-1:1),-Vector2.Dot(flat,f)));
        double distance=flat.Length();
        bool estimated=IsEstimatedPin(pin);
        bool reached=distance<=2.5&&(estimated||Math.Abs(delta.Z)<=2.5f);
        return new(dir,distance,reached,delta.Z,pin.Name,pin.Source,estimated);
    }

}
// Render-only angular interpolation. Measured world bearing and distance remain unchanged.
public sealed class ArrowSmoother {
    string? scope;
    double startTime,lastTime;
    float startAngle,targetAngle;
    public void Reset()=>scope=null;
    static float Delta(float from,float to)=>MathF.IEEERemainder(to-from,2*MathF.PI);
    float At(double now,float duration){
        float t=(float)Math.Clamp((now-startTime)/(duration/1000.0),0,1);
        // Continuous, shortest-arc linear interpolation; exact at end, no overshoot.
        return startAngle+Delta(startAngle,targetAngle)*t;
    }
    public ArrowBearing? Update(ArrowBearing? raw,string identity,double now,float durationMs,bool enabled=true){
        if(raw==null||raw.Arrived||!enabled||!double.IsFinite(now)||
           !float.IsFinite(raw.Direction.X)||!float.IsFinite(raw.Direction.Y)||raw.Direction.LengthSquared()<.00001f){
            Reset();return raw;
        }
        float duration=float.IsFinite(durationMs)?Math.Clamp(durationMs,25,300):120;
        float wanted=MathF.Atan2(raw.Direction.Y,raw.Direction.X);
        if(scope!=identity||now<lastTime||now-lastTime>.4){
            scope=identity;startAngle=targetAngle=wanted;startTime=now;lastTime=now;return raw;
        }
        float angle=At(now,duration);
        if(MathF.Abs(Delta(targetAngle,wanted))>.0001f){
            startAngle=angle;targetAngle=wanted;startTime=now;
        }
        lastTime=now;
        return raw with{Direction=new Vector2(MathF.Cos(angle),MathF.Sin(angle))};
    }
}

public sealed class Store {
    static readonly JsonSerializerOptions Json = new(){IncludeFields=true,WriteIndented=true,Converters={new JsonStringEnumConverter()}};
    public string Root {get;}
    public Store(string root){Root=root;Directory.CreateDirectory(Root);}
    string PathFor(Character c)=>Path.Combine(Root,Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(c.Server+"|"+c.Id)))+".json");
    public Profile Load(Character c) {
        var path=PathFor(c); if(!File.Exists(path))return new();
        var p=JsonSerializer.Deserialize<Profile>(File.ReadAllText(path),Json)??throw new InvalidDataException("Profile is empty.");
        if(p.Settings==null||p.Runs==null||p.PastRuns==null||p.Overrides==null||p.ConfirmedCompletion==null||p.Guides==null||p.GuideProgresses==null||p.PriorLifeMinutes==null||p.Guides.Any(g=>g==null||g.Steps==null||g.Steps.Any(x=>x==null))||p.GuideProgresses.Values.Any(g=>g==null||g.Done==null)||
            p.Overrides.Any(o=>o==null)||p.Runs.Any(r=>r==null)||p.PastRuns.Any(r=>r==null))throw new InvalidDataException("Invalid profile fields.");
        return p;
    }
    public void Save(Character c,Profile p)=>Write(PathFor(c),p);
    public static string ExportProfile(Profile p)=>JsonSerializer.Serialize(p,Json);
    public static Profile ImportProfile(string json){
        if(json.Length>5_000_000)throw new InvalidDataException("Profile too large.");
        var p=JsonSerializer.Deserialize<Profile>(json,Json)??throw new InvalidDataException("Empty profile.");
        if(p.Settings==null||p.Runs==null||p.PastRuns==null||p.Overrides==null||p.ConfirmedCompletion==null||p.Guides==null||p.GuideProgresses==null||p.PriorLifeMinutes==null||
        p.Guides.Any(g=>g==null||g.Steps==null||g.Steps.Any(x=>x==null))||p.GuideProgresses.Values.Any(g=>g==null||g.Done==null))throw new InvalidDataException("Invalid profile.");
        return p;
    }
    public const string AutomaticNpcFile="npc-locations-automatic.json",ManualNpcFile="npc-locations-manual.json";
    public string NpcExportWarning {get;private set;}="";
    public int AutomaticNpcCount {get;private set;}
    public int ManualNpcCount {get;private set;}
    // Shareable views only. The existing destination database remains the source of truth.
    public static (SavedDestination[] Automatic,SavedDestination[] Manual) NpcExports(IEnumerable<SavedDestination> destinations){
        var points=new List<SavedDestination>();
        foreach(var d in destinations){
            if(Engine.SameArea(d.AreaName,"Guild Airship"))continue;
            if(d.Kind==DestinationKind.QuestGiver){points.Add(d);continue;}
            if(d.Kind!=DestinationKind.AreaEntrance)continue;
            if(!string.IsNullOrWhiteSpace(d.TransportNpc)){points.Add(d with{TravelVerified=false});continue;}
            // Older versions allowed manually marking a documented transport leg as an area
            // entrance. Classify that manual point for export without changing the local file.
            if(!d.Observed&&!string.IsNullOrWhiteSpace(d.Label)&&d.QuestKey==Engine.AreaRouteKey(d.Label)&&RouteCatalog.Link(d.AreaName,d.Label) is {LiveOnly:true,Labels.Length:>0} known)
                points.Add(d with{TransportNpc=known.Labels[0],TravelVerified=false,ObservedMapImage=d.ObservedMapImage!=0?d.ObservedMapImage:d.MapPoint?.Image??0});
        }
        var ordered=points.OrderBy(d=>d.AreaName,StringComparer.OrdinalIgnoreCase)
            .ThenBy(d=>!string.IsNullOrWhiteSpace(d.TransportNpc)?d.TransportNpc:d.Label,StringComparer.OrdinalIgnoreCase)
            .ThenBy(d=>d.QuestKey,StringComparer.Ordinal).ThenBy(d=>d.Area).ThenBy(d=>d.Region).ToArray();
        return (ordered.Where(d=>d.Observed).ToArray(),ordered.Where(d=>!d.Observed).ToArray());
    }
    public void RefreshNpcExports(IEnumerable<SavedDestination> destinations){
        var (automatic,manual)=NpcExports(destinations);
        AutomaticNpcCount=automatic.Length;ManualNpcCount=manual.Length;
        var problems=new List<string>();
        // Failure of one optional share file must not disable canonical location saving.
        void Export(string name,SavedDestination[] entries){
            var path=Path.Combine(Root,name);
            try{
                string json=JsonSerializer.Serialize(entries,Json);
                if(!File.Exists(path)||File.ReadAllText(path)!=json)Write(path,entries);
            }catch(Exception ex){problems.Add(name+": "+ex.Message);}
        }
        Export(AutomaticNpcFile,automatic);Export(ManualNpcFile,manual);
        NpcExportWarning=string.Join("; ",problems);
    }
    public List<SavedDestination> LoadDestinations(){
        var f=Path.Combine(Root,"destinations.json");
        if(!File.Exists(f)){
            if(!File.Exists(Path.Combine(Root,AutomaticNpcFile))&&!File.Exists(Path.Combine(Root,ManualNpcFile)))RefreshNpcExports(Array.Empty<SavedDestination>());
            else NpcExportWarning="Local destination database missing; existing NPC share files preserved.";
            return [];
        }
        var entries=JsonSerializer.Deserialize<List<SavedDestination>>(File.ReadAllText(f),Json)??throw new InvalidDataException("Missing destinations.");
        if(entries.Any(x=>x==null||x.Area==0||string.IsNullOrWhiteSpace(x.QuestKey)||!Engine.Valid(x.Position)||!Enum.IsDefined(x.Kind))||
            entries.GroupBy(x=>(x.QuestKey,x.Kind,x.Area,x.Region)).Any(g=>g.Count()>1))throw new InvalidDataException("Invalid or duplicate destination.");
        RefreshNpcExports(entries);
        return entries;
    }
    public void SaveDestinations(List<SavedDestination> destinations){
        Write(Path.Combine(Root,"destinations.json"),destinations);
        RefreshNpcExports(destinations);
    }
    void Write<T>(string path,T data){var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,JsonSerializer.Serialize(data,Json));File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}}
}
