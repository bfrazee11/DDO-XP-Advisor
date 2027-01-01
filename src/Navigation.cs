namespace DDO.XPAdvisor;

// 2D navigation only. Ordered, documented area connections can bridge a missing direct exit.
internal sealed class Navigation {
    public Quest? Target {get;private set;}
    public string AreaTarget {get;private set;}="";
    bool seekNpc=true,seekEntrance;
    string entranceArea="",catalogDoor="";
    TravelLink[] savedTravel=[];
    readonly List<string> routeHistory=[];
    void ClearRoute()=>routeHistory.Clear();
    // Record actual changes within a navigation run, not a guessed journey. Avoid
    // immediately routing back through areas already traversed when an exit is missing.
    public void ObserveArea(World w){
        if(!MatchesWorld(w)||!Engine.Fresh(w,DateTime.UtcNow)||string.IsNullOrWhiteSpace(w.AreaName))return;
        if(routeHistory.Count>0&&Engine.SameArea(routeHistory[^1],w.AreaName))return;
        int old=routeHistory.FindIndex(a=>Engine.SameArea(a,w.AreaName));
        if(old>=0){routeHistory.RemoveRange(old+1,routeHistory.Count-old-1);return;}
        routeHistory.Add(w.AreaName);
    }
    string[] Avoid=>routeHistory.Count>1?routeHistory.Take(routeHistory.Count-1).ToArray():[];

    public bool Active=>Target!=null||AreaTarget.Length>0;
    public void Start(Quest q,Options options){ClearRoute();Target=q;AreaTarget="";entranceArea=catalogDoor="";Refresh(q,options);}
    // Refresh from the current journal, not the copy captured when the recommendation was selected.
    public void Refresh(Quest q,Options options){
        if(Target?.Key!=q.Key)return;
        if(Engine.IsAccepted(Target!)!=Engine.IsAccepted(q)||seekNpc!=Engine.SeekNpc(q,options))ClearRoute();
        Target=q;seekNpc=Engine.SeekNpc(q,options);seekEntrance=Engine.SeekEntrance(q,options);
        var known=NexusCatalog.ResolveEntrance(q);catalogDoor=NexusCatalog.PreferJournal(known?.Door??"",NexusCatalog.Find(q.Name,q.Key.Level)?.Destination);
        entranceArea=known?.Area??"";
    }
    public void UpdateSaved(IEnumerable<SavedDestination> saved){
        savedTravel=RouteCatalog.SavedLinks(saved);
        if(Target is not {} q)return;
        var known=NexusCatalog.ResolveEntrance(q);
        catalogDoor=NexusCatalog.PreferJournal(known?.Door??"",NexusCatalog.Find(q.Name,q.Key.Level)?.Destination);
        if(known!=null){entranceArea=known.Area;return;}
        // A single previously verified exterior area can be used for future area guidance.
        var areas=saved.Where(d=>d.Kind==DestinationKind.Entrance&&d.QuestKey==q.Key.ToString()&&!string.IsNullOrWhiteSpace(d.AreaName))
            .Select(d=>d.AreaName).GroupBy(Engine.AreaRouteKey).Select(g=>g.First()).Take(2).ToArray();
        entranceArea=areas.Length==1?areas[0]:"";
    }
    public void StartArea(string area){ClearRoute();Target=null;AreaTarget=area.Trim();entranceArea=catalogDoor="";seekNpc=false;seekEntrance=false;}
    public void Stop(){ClearRoute();Target=null;AreaTarget="";}
    public bool WantsNpc=>Target!=null&&seekNpc;
    public bool WantsEntrance=>Target!=null&&seekEntrance;
    static string[]? GiverAreas(Quest q){
        var n=NexusCatalog.Find(q.Name,q.Key.Level);
        // Keep each listed candidate when the journal and reference agree on the giver.
        // The journal area remains the primary remote goal; in a listed area search locally.
        return n!=null&&Engine.SameText(q.Npc,n.Npc)?n.GiverAreas:null;
    }
    public NavigationTarget? Request=>Target is {} q?new(q.Key.ToString(),q.Name,q.Npc,q.Location,catalogDoor.Length>0?catalogDoor:q.Entrance,
        q.AliasDids.Append(q.Key.Did).Distinct().Where(id=>id!=0).ToArray(),false,Engine.IsAccepted(q),seekNpc,entranceArea,catalogDoor,q.DestinationDids?.ToArray(),GiverAreas(q),savedTravel,Avoid):
        AreaTarget.Length>0?new(Engine.AreaRouteKey(AreaTarget),AreaTarget,"",AreaTarget,"",[],true,false,false,TravelLinks:savedTravel,AvoidAreas:Avoid):null;
    public bool MatchesWorld(World w)=>Request is {} r&&w.QuestKey==r.QuestKey&&w.Accepted==r.Accepted&&w.SeekNpc==r.SeekNpc&&Engine.SameTextOrEmpty(w.TargetEntranceArea,r.EntranceArea);
    public Pin? PinFor(World w,DestinationKind kind,IEnumerable<SavedDestination> saved){
        if(!MatchesWorld(w)||Request is not {} r)return null;
        // Never allow cached/remembered NPC pins to reappear after acceptance.
        if(kind==DestinationKind.QuestGiver&&!WantsNpc||kind==DestinationKind.Entrance&&!WantsEntrance)return null;
        if(kind==DestinationKind.Entrance&&r.EntranceArea.Length>0&&!Engine.SameArea(w.AreaName,r.EntranceArea))return null;
        // Check each documented next leg in order. A saved direct exit may be
        // usable even if only the alternate exit is currently loaded.
        if(kind==DestinationKind.AreaEntrance&&w.AreaCandidates is {Length:>0} choices){
            foreach(var next in choices){
                var scoped=w with{AreaDestination=next,AreaEntrance=w.AreaEntrance is {} p&&Engine.SameArea(p.Name,next)?p:null};
                if(Engine.ResolvePin(scoped,r.QuestKey,kind,saved,DateTime.UtcNow) is {} found)return found;
            }
            return null;
        }
        var validSaved=kind==DestinationKind.Entrance&&r.EntranceArea.Length>0?saved.Where(d=>d.Kind!=DestinationKind.Entrance||Engine.SameArea(d.AreaName,r.EntranceArea)):saved;
        return Engine.ResolvePin(w,r.QuestKey,kind,validSaved,DateTime.UtcNow);
    }
    public ArrowBearing? BearingFor(World w,DestinationKind kind,IEnumerable<SavedDestination> saved,Options options){
        var bearing=Engine.GuidanceBearing(w,PinFor(w,kind,saved),options);
        return kind==DestinationKind.Entrance&&bearing is {Arrived:false} b?
            b with{Direction=Engine.TrimEntranceDirection(b.Direction,b.Distance,options.NearEntranceTrimDegrees)}:bearing;
    }
    public string Status(World w,IEnumerable<SavedDestination> saved,Options? options=null){
        if(Request is not {} r)return "Select a quest or enter an area name.";
        if(!Engine.Fresh(w,DateTime.UtcNow)||!MatchesWorld(w))return w.Diagnostic.Length>0?w.Diagnostic:"Waiting for current map and destination data.";
        if(r.AreaOnly&&string.IsNullOrWhiteSpace(w.AreaDestination))return "You are in the requested area.";
        if(w.Forward==null&&!Engine.UsesCamera(w,options??new Options()))return "Camera and character heading unavailable; arrows paused.";
        var n=PinFor(w,DestinationKind.QuestGiver,saved);var e=PinFor(w,DestinationKind.Entrance,saved);var a=PinFor(w,DestinationKind.AreaEntrance,saved);
        if(n==null&&e==null&&a==null){
            if(r.Accepted){
                string door=r.CatalogEntrance.Length>0?r.CatalogEntrance:r.Entrance;
                string exterior=r.EntranceArea.Length>0?$" in {r.EntranceArea}":" (exterior area not verified)";
                string next=w.AreaDestination.Length>0&&!Engine.SameArea(w.AreaName,w.AreaDestination)?$" Next area: {w.AreaDestination}.":"";
                if(w.AreaCandidates is {Length:>1} legs)next+=$" Alternate first exit: {legs[1]}.";
                if(w.PlannedRoutes is not {Length:>0})next=" No documented multi-area route; checking for a direct portal.";
                if(w.AreaCandidates is {Length:>0})return $"Quest entrance: {DisplayArea(door)}{exterior}. Current area: {DisplayArea(w.AreaName)}.{next} No local exit position available. {w.Diagnostic}";
                return $"Looking for {DisplayArea(door)}{exterior}.{next} No entrance position verified in {DisplayArea(w.AreaName)} yet. {w.Diagnostic}";
            }
            return $"No verified {(r.AreaOnly?"area portal":"destination")} in {DisplayArea(w.AreaName)}. Target: {DisplayArea(w.AreaDestination.Length>0?w.AreaDestination:r.Area)}. {w.Diagnostic}";
        }
        var area=a!=null?$"Area entrance: {a.Name}":w.AreaDestination.Length>0?$"Area entrance to {w.AreaDestination}: not located":"";
        if(r.AreaOnly)return area;
        var labels=new List<string>();
        if(WantsNpc)labels.Add($"Quest giver: {(n!=null?"located":"not located")}");
        if(WantsEntrance)labels.Add($"Entrance: {(e!=null?"located":"not located")}");
        if(area.Length>0)labels.Add(area);
        return string.Join(" · ",labels);
    }
    public static string GiverAreaLabel(Quest q){
        var areas=GiverAreas(q);
        if(areas is {Length:>0})return string.Join(" · ",new[]{q.Location}.Concat(areas).Where(a=>!string.IsNullOrWhiteSpace(a)).GroupBy(Engine.AreaRouteKey).Select(g=>g.First()));
        return DisplayArea(q.Location);
    }
    public static string DisplayArea(string? area)=>string.IsNullOrWhiteSpace(area)?"Area unknown":area;
}
