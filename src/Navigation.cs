namespace DDO.XPAdvisor;

// 2D navigation only. Ordered, documented area connections can bridge a missing direct exit.
internal sealed class Navigation {
    public Quest? Target {get;private set;}
    public string AreaTarget {get;private set;}="";
    bool seekNpc=true,seekEntrance,turnIn;
    public WildernessPoint? WildernessTarget {get;private set;}
    public bool TurnIn=>turnIn;
    public MapPosition? CustomPoint {get;private set;}
    uint customArea;
    string customName="";
    public void StartWaypoint(string area,string name,uint areaDid,MapPosition point){StartArea(area);CustomPoint=point;customArea=areaDid;customName=name;}
    Pin? CustomPin(World w){
        if(CustomPoint is not {Valid:true} p||w.MapPoint is not {Valid:true} here||p.Image!=here.Image||customArea!=w.Area||Math.Abs(p.Scale-here.Scale)>here.Scale*.02f)return null;
        var point=w.Player+new System.Numerics.Vector3((p.X-here.X)/here.Scale,(here.Y-p.Y)/here.Scale,0);
        return new(w.Area,w.Region,w.Instance,point,customName,DestinationKind.Entrance,"Manually saved map estimate");
    }
    public void Recalculate()=>ClearRoute();
    public void StartWilderness(WildernessPoint p){StartArea(p.BaseArea);WildernessTarget=p;}
    public void StartTurnIn(Quest q,Options options){Start(q,options);turnIn=true;seekNpc=true;seekEntrance=false;}
    string entranceArea="",catalogDoor="";
    public string CorrectionEntranceArea=>entranceArea;
    TravelLink[] savedTravel=[];
    string rememberedGiverArea="";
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
    public void Start(Quest q,Options options){ClearRoute();turnIn=false;WildernessTarget=null;CustomPoint=null;Target=q;AreaTarget="";entranceArea=catalogDoor=rememberedGiverArea="";Refresh(q,options);}
    // Refresh from the current journal, not the copy captured when the recommendation was selected.
    public void Refresh(Quest q,Options options){
        if(Target?.Key!=q.Key)return;
        if(Engine.IsAccepted(Target!)!=Engine.IsAccepted(q)||seekNpc!=Engine.SeekNpc(q,options))ClearRoute();
        Target=q;seekNpc=turnIn||Engine.SeekNpc(q,options);seekEntrance=!turnIn&&Engine.SeekEntrance(q,options);
        var known=NexusCatalog.ResolveEntrance(q);catalogDoor=NexusCatalog.PreferJournal(known?.Door??"",NexusCatalog.Find(q.Name,q.Key.Level)?.Destination);
        entranceArea=known?.Area??"";
    }
    public void UpdateSaved(IEnumerable<SavedDestination> saved){
        savedTravel=RouteCatalog.SavedLinks(saved);
        rememberedGiverArea="";
        if(Target is not {} q)return;
        if(string.IsNullOrWhiteSpace(GiverArea(q))&&GiverAreas(q) is not {Length:>0}){
            var giverAreas=saved.Where(d=>d.Kind==DestinationKind.QuestGiver&&d.QuestKey==q.Key.ToString()&&Engine.SameText(d.Label,q.Npc)&&!string.IsNullOrWhiteSpace(d.AreaName)&&Engine.Valid(d.Position))
                .Select(d=>d.AreaName).GroupBy(Engine.AreaRouteKey).Select(g=>g.First()).Take(2).ToArray();
            if(giverAreas.Length==1)rememberedGiverArea=giverAreas[0];
        }
        var known=NexusCatalog.ResolveEntrance(q);
        catalogDoor=NexusCatalog.PreferJournal(known?.Door??"",NexusCatalog.Find(q.Name,q.Key.Level)?.Destination);
        if(known!=null){entranceArea=known.Area;return;}
        // A single previously verified exterior area can be used for future area guidance.
        var areas=saved.Where(d=>d.Kind==DestinationKind.Entrance&&d.QuestKey==q.Key.ToString()&&!string.IsNullOrWhiteSpace(d.AreaName))
            .Select(d=>d.AreaName).GroupBy(Engine.AreaRouteKey).Select(g=>g.First()).Take(2).ToArray();
        entranceArea=areas.Length==1?areas[0]:"";
    }
    public void StartArea(string area){ClearRoute();turnIn=false;WildernessTarget=null;CustomPoint=null;Target=null;AreaTarget=area.Trim();entranceArea=catalogDoor="";seekNpc=false;seekEntrance=false;}
    public void Stop(){ClearRoute();turnIn=false;WildernessTarget=null;CustomPoint=null;Target=null;AreaTarget="";}
    public bool WantsNpc=>Target!=null&&seekNpc;
    public bool WantsEntrance=>CustomPoint!=null||WildernessTarget!=null||Target!=null&&seekEntrance;
    static string[]? GiverAreas(Quest q){
        var n=NexusCatalog.Find(q.Name,q.Key.Level);
        // Keep each listed candidate when the journal and reference agree on the giver.
        // The journal area remains the primary remote goal; in a listed area search locally.
        return n!=null&&(NexusCatalog.GiverMatches(q.Npc,n)||FireCavesGiver(q))?n.GiverAreas:null;
    }
    static bool FireCavesGiver(Quest q)=>q.Key.Level==5&&
        (Engine.SameText(q.Name,"The Stones Run Red")||Engine.SameText(q.Name,"Brood of Flame"))&&
        (Engine.SameText(q.Npc,"Idas")||Engine.SameText(q.Npc,"Bloodeye"));
    static string GiverArea(Quest q){
        if(FireCavesGiver(q))return "Barrel's Bottom";
        if(StaticMapCatalog.AnvilfireGiver(q.Name,q.Key.Level) is {} innGiver&&Engine.SameText(q.Npc,innGiver))return StaticMapCatalog.AnvilfireInn;
        if(NexusCatalog.ConfirmedGiverArea(q.Name,q.Key.Level,q.Npc) is {} verified)return verified;
        var known=GiverAreas(q);
        if(known is {Length:1}&&Engine.SameArea(known[0],"Barrel's Bottom")&&
           (string.IsNullOrWhiteSpace(q.Location)||Engine.SameArea(q.Location,"Three-Barrel Cove")))return known[0];
        return q.Location;
    }
    public NavigationTarget? Request=>Target is {} q?new(q.Key.ToString(),q.Name,q.Npc,rememberedGiverArea.Length>0?rememberedGiverArea:GiverArea(q),catalogDoor.Length>0?catalogDoor:q.Entrance,
        q.AliasDids.Append(q.Key.Did).Distinct().Where(id=>id!=0).ToArray(),false,!turnIn&&Engine.IsAccepted(q),seekNpc,turnIn?"":entranceArea,catalogDoor,q.DestinationDids?.ToArray(),GiverAreas(q),savedTravel,Avoid):
        AreaTarget.Length>0?new(WildernessTarget?.Key??(CustomPoint!=null?"WAYPOINT:"+customArea+":"+CustomPoint.Image+":"+CustomPoint.X+":"+CustomPoint.Y:Engine.AreaRouteKey(AreaTarget)),WildernessTarget?.Name??(CustomPoint!=null?customName:AreaTarget),"",AreaTarget,"",[],true,false,false,TravelLinks:savedTravel,AvoidAreas:Avoid):null;
    public bool MatchesWorld(World w)=>Request is {} r&&w.QuestKey==r.QuestKey&&w.Accepted==r.Accepted&&w.SeekNpc==r.SeekNpc&&Engine.SameTextOrEmpty(w.TargetEntranceArea,r.EntranceArea);
    public Pin? PinFor(World w,DestinationKind kind,IEnumerable<SavedDestination> saved){
        if(!MatchesWorld(w)||Request is not {} r)return null;
        if(kind==DestinationKind.Entrance&&CustomPoint!=null)return CustomPin(w);
        if(kind==DestinationKind.Entrance&&WildernessTarget is {} point)return WildernessNavigation.Pin(w,point);
        // Never allow cached/remembered NPC pins to reappear after acceptance.
        if(kind==DestinationKind.QuestGiver&&!WantsNpc||kind==DestinationKind.Entrance&&!WantsEntrance)return null;
        if(kind==DestinationKind.Entrance&&r.EntranceArea.Length>0&&!Engine.SameArea(w.AreaName,r.EntranceArea))return null;
        // Check each documented next leg in order. A saved direct exit may be
        // usable even if only the alternate exit is currently loaded.
        if(kind==DestinationKind.AreaEntrance&&w.AreaCandidates is {Length:>0} choices){
            foreach(var next in choices){
                var scoped=w with{AreaDestination=next,AreaEntrance=w.AreaEntrance is {} p&&Engine.SameArea(p.Name,next)?p:null};
                if(RouteCatalog.LiveOnly(w.AreaName,next)){
                    if(scoped.AreaEntrance is {} live&&live.Source.StartsWith("Live transport NPC",StringComparison.Ordinal))return Engine.ResolvePin(scoped,r.QuestKey,kind,Array.Empty<SavedDestination>(),DateTime.UtcNow);
                    if(RouteCatalog.RememberedTransport(scoped,next,saved,DateTime.UtcNow) is {} remembered)return remembered;
                    continue;
                }
                if(Engine.ResolvePin(scoped,r.QuestKey,kind,saved,DateTime.UtcNow) is {} found)return found;
            }
            return null;
        }
        if(kind==DestinationKind.AreaEntrance&&RouteCatalog.LiveOnly(w.AreaName,w.AreaDestination)){
            if(w.AreaEntrance is {Source:"Live transport NPC"})return Engine.ResolvePin(w,r.QuestKey,kind,Array.Empty<SavedDestination>(),DateTime.UtcNow);
            return RouteCatalog.RememberedTransport(w,w.AreaDestination,saved,DateTime.UtcNow);
        }
        var validSaved=kind==DestinationKind.Entrance&&r.EntranceArea.Length>0?saved.Where(d=>d.Kind!=DestinationKind.Entrance||Engine.SameArea(d.AreaName,r.EntranceArea)):saved;
        return Engine.ResolvePin(w,r.QuestKey,kind,validSaved,DateTime.UtcNow);
    }
    public ArrowBearing? BearingFor(World w,DestinationKind kind,IEnumerable<SavedDestination> saved,Options options){
        var bearing=Engine.GuidanceBearing(w,PinFor(w,kind,saved),options);
        if(bearing is {} measured)bearing=measured with{Arrived=measured.Distance<=Math.Clamp(options.ArrivalDistance,1,30)&&(measured.Estimated||Math.Abs(measured.HeightDifference)<=Math.Clamp(options.ArrivalDistance,1,30))};
        return kind==DestinationKind.Entrance&&bearing is {Arrived:false} b?
            b with{Direction=Engine.TrimEntranceDirection(b.Direction,b.Distance,options.NearEntranceTrimDegrees)}:bearing;
    }
    public string Status(World w,IEnumerable<SavedDestination> saved,Options? options=null){
        if(Request is not {} r)return "Select a quest or enter an area name.";
        if(!Engine.Fresh(w,DateTime.UtcNow)||!MatchesWorld(w))return w.Diagnostic.Length>0?w.Diagnostic:"Waiting for current map and destination data.";
        if(CustomPoint!=null&&CustomPin(w)==null&&Engine.SameArea(w.AreaName,AreaTarget))return "Custom waypoint is on a different map sheet.";
        if(WildernessTarget is {} point){
            if(WildernessNavigation.SmallRoomMap(w,point))return "Inside the destination room. Advance manually when ready.";
            if(WildernessNavigation.Pin(w,point) is {} pin)return point.DoorLabel.Length>0?"Approximate exterior doorway: "+point.DoorLabel+". Advance manually inside.": "Estimated map waypoint: "+pin.Name+". Not a verified walkable route; rare spawns may vary.";
            if(Engine.SameArea(w.AreaName,point.BaseArea)&&point.Type=="rares"&&Engine.SameArea(point.BaseArea,"The Cogs"))return "Random rare encounter: no fixed spawn location. Search manually.";
            if(Engine.SameArea(w.AreaName,point.BaseArea))return "No confirmed route on this map sheet. Check the doorway/map; advance manually if desired.";
        }
        if(r.AreaOnly&&string.IsNullOrWhiteSpace(w.AreaDestination))return "You are in the requested area.";
        if(w.Forward==null&&!Engine.UsesCamera(w,options??new Options()))return "Camera and character heading unavailable; arrows paused.";
        var n=PinFor(w,DestinationKind.QuestGiver,saved);var e=PinFor(w,DestinationKind.Entrance,saved);var a=PinFor(w,DestinationKind.AreaEntrance,saved);
        if(n==null&&e==null&&a==null){
            if(r.Accepted){
                if(StaticMapCatalog.DirectEntryContact(r)&&Engine.SameArea(w.AreaName,r.EntranceArea))return "Check with "+r.Npc+" in "+r.EntranceArea+" to enter the quest. No local contact position available.";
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
        if(WantsEntrance)labels.Add(e!=null&&(e.Source==StaticMapCatalog.AnvilfireEstimateSource||e.Source==StaticMapCatalog.InteriorEstimateSource)?"Quest entry contact: "+r.Npc+" (estimated)":$"Entrance: {(e!=null?"located":"not located")}");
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
