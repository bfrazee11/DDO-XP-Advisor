namespace DDO.XPAdvisor;

// Directed factual area links. No world geometry, account-access checks, or movement automation.
public sealed record TravelLink(string From,string To,string[] Labels,string Source,string Menu="",string Condition="",bool LiveOnly=false);
internal static class RouteCatalog {
    static readonly TravelLink[] BuiltIn=Read();
    static TravelLink[] Read(){
        using var stream=typeof(RouteCatalog).Assembly.GetManifestResourceStream("AreaConnections.tsv");
        if(stream==null)return [];
        using var sr=new StreamReader(stream);
        return sr.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(l=>l.TrimEnd('\r').Split('\t'))
            .Where(x=>x.Length>=4&&x[0].Length>0&&x[1].Length>0&&x[3].Length>0)
            .Select(x=>new TravelLink(x[0],x[1],x[2].Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries),x[3],x.Length>4?x[4]:"",x.Length>5?x[5]:"",x.Length>6&&x[6]=="NPC")).ToArray();
    }
    public static int Count=>BuiltIn.Length;
    public static bool IsKnownArea(string? area)=>BuiltIn.Any(e=>Engine.SameArea(e.From,area)||Engine.SameArea(e.To,area));
    public static bool KnownLink(string from,string to)=>BuiltIn.Any(e=>Engine.SameArea(e.From,from)&&Engine.SameArea(e.To,to));
    public static bool LabelMatches(string from,string to,string? label)=>BuiltIn.Any(e=>Engine.SameArea(e.From,from)&&Engine.SameArea(e.To,to)&&
        e.Labels.Any(n=>Engine.SameText(n,label)||Engine.SameArea(n,label)));
    public static TravelLink? Link(string from,string to)=>BuiltIn.FirstOrDefault(e=>Engine.SameArea(e.From,from)&&Engine.SameArea(e.To,to));
    public static bool LiveOnly(string from,string to)=>Link(from,to)?.LiveOnly==true;
    static (string Hub,string Menu)? BaroviaDestination(NavigationTarget req){
        // Travel menu destinations are wilderness drop points, not separate game areas.
        foreach(var row in new (string Quest,string Hub,string Menu)[]{
            ("Death House","Blood on the Vine Tavern","Death House"),
            ("Fresh-baked Dreams","Blood on the Vine Tavern","Old Bonegrinder"),
            ("An Invitation to Dinner","Blood on the Vine Tavern","Castle Ravenloft"),
            ("Oath of Vengeance","Blue Water Inn","Argynvostholt"),
            ("A Raven at the Door","Blue Water Inn","the Servant's Quarters of Castle Ravenloft"),
            ("Mad Tea Party","Blue Water Inn","Wachterhaus"),
            ("Sealed in Amber","Blue Water Inn","the Amber Temple"),
            ("The Final Vintage","van Richten's Tower","the Wizard of Wines"),
            ("Wrath of the Earth","van Richten's Tower","Yester Hill"),
            ("Ravens' Bane","van Richten's Tower","the Ruins of Berez"),
            ("Sunrise","van Richten's Tower","the Abbey of Saint Markovia")
        })if(Engine.SameText(req.Name,row.Quest))return(row.Hub,row.Menu);
        return null;
    }
    public static string[][] QuestPaths(NavigationTarget req,string current,string goal){
        if(Engine.SameArea(goal,"The Land of Barovia")&&BaroviaDestination(req) is {} drop&&
           new[]{"Blood on the Vine Tavern","Blue Water Inn","van Richten's Tower"}.Any(h=>Engine.SameArea(h,current))&&
           !Engine.SameArea(current,drop.Hub)){
            // All hub pairs have verified direct guide choices. Do not route back into the wilderness first.
            if(req.AvoidAreas?.Any(a=>Engine.SameArea(a,drop.Hub))!=true)
                return [[drop.Hub,goal],[goal]];
        }
        return Paths(current,goal,req.TravelLinks,req.AvoidAreas);
    }
    public static string Step(string from,string to,NavigationTarget? request=null){
        var leg=Link(from,to);
        if(leg==null)return "Travel to "+to;
        if(request!=null&&Engine.SameArea(to,"The Land of Barovia")&&BaroviaDestination(request) is {} drop&&Engine.SameArea(from,drop.Hub))
            return "Speak to "+leg.Labels[0]+" -> "+drop.Menu;
        string action=leg.Labels.Length==0?"Travel to "+to:
            (leg.LiveOnly?"Speak to ":"Use ")+leg.Labels[0]+(leg.Menu.Length>0?" -> "+leg.Menu:" -> "+to);
        return action+(leg.Condition.Length>0?" (optional: "+leg.Condition+")":"");
    }
    public static string Conditions(string from,IEnumerable<string> route){
        var conditions=new List<string>();
        foreach(var next in route){var leg=Link(from,next);if(leg is {Condition.Length:>0})conditions.Add(leg.Condition);from=next;}
        return string.Join("; ",conditions.Distinct());
    }
    // A prior live observation can guide to the same named NPC on the same map and
    // coordinate frame, even for a different destination in that NPC's menu.
    // It is not evidence of a physical portal or a new route.
    public static Pin? RememberedTransport(World w,string next,IEnumerable<SavedDestination> saved,DateTime now){
        if(!Engine.Fresh(w,now)||Engine.SameArea(w.AreaName,"Guild Airship")||!LiveOnly(w.AreaName,next)||w.MapPoint is not {Valid:true} map||!w.LandblockRaw.HasValue)return null;
        var candidates=saved.Where(d=>d.Kind==DestinationKind.AreaEntrance&&(d.Observed||d.PreferManual)&&!string.IsNullOrWhiteSpace(d.TransportNpc)&&
            d.Area==w.Area&&d.Region==w.Region&&d.ObservedMapImage==map.Image&&Engine.SameArea(d.AreaName,w.AreaName)&&
            Engine.SameCoordinateFrame(w,d)&&Engine.Valid(d.Position)&&LabelMatches(w.AreaName,next,d.TransportNpc)).ToArray();
        if(candidates.Length==0)return null;
        // Conflicting sightings do not silently choose a position.
        var best=candidates.FirstOrDefault(d=>!d.Observed&&d.PreferManual)??candidates.FirstOrDefault(d=>Engine.SameArea(d.Label,next))??candidates[0];
        if(candidates.Any(d=>Engine.Distance(d.Position,best.Position)>5))return null;
        return new(w.Area,w.Region,w.Instance,best.Position,next,DestinationKind.AreaEntrance,best.Observed?"Last observed travel NPC":"Manually saved travel NPC");
    }
    public static TravelLink[] SavedLinks(IEnumerable<SavedDestination> saved)=>saved
        .Where(d=>string.IsNullOrEmpty(d.TransportNpc)&&d.Kind==DestinationKind.AreaEntrance&&(d.TravelVerified||!d.Observed&&d.PreferManual)&&
            !string.IsNullOrWhiteSpace(d.AreaName)&&!string.IsNullOrWhiteSpace(d.Label)&&!Engine.SameArea(d.AreaName,d.Label)&&
            d.QuestKey==Engine.AreaRouteKey(d.Label)&&Engine.Valid(d.Position))
        .Select(d=>new TravelLink(d.AreaName,d.Label,[],"Local confirmed exit"))
        .GroupBy(d=>(Engine.AreaRouteKey(d.From),Engine.AreaRouteKey(d.To))).Select(g=>g.First()).ToArray();
    public static string LiveAudit(IEnumerable<Quest> quests,IEnumerable<SavedDestination> saved){
        var points=saved.ToArray();var local=SavedLinks(points);
        static string Field(string? value){
            string s=(value??"").Replace('\t',' ').Replace('\r',' ').Replace('\n',' ');
            return s.Length>0&&(s[0] is '=' or '+' or '-' or '@')?"'"+s:s;
        }
        var rows=new List<string>{"Quest\tLevel\tNPC\tGiver area\tEntrance\tExterior area\tTransitions\tPlanned route\tStatus\tRaw journal NPC\tRaw journal giver area\tRaw journal entrance\tSDK metadata NPC\tReference NPC\tReference giver areas\tReference destination\tReference exterior\tReference source"};
        foreach(var q in quests.Where(q=>!Engine.ExcludedType(q)).OrderBy(q=>q.Key.Level).ThenBy(q=>q.Name)){
            string exterior=NexusCatalog.EntranceArea(q);
            if(exterior.Length==0){
                var known=points.Where(d=>d.Kind==DestinationKind.Entrance&&d.QuestKey==q.Key.ToString()&&
                    !string.IsNullOrWhiteSpace(d.AreaName)).Select(d=>d.AreaName).GroupBy(Engine.AreaRouteKey).Take(2).ToArray();
                if(known.Length==1)exterior=known[0].First();
            }
            string[]? route=null;
            if(!string.IsNullOrWhiteSpace(q.Location)&&exterior.Length>0)
                route=Engine.SameArea(q.Location,exterior)?[]:Paths(q.Location,exterior,local).FirstOrDefault();
            string status=string.IsNullOrWhiteSpace(q.Npc)||string.IsNullOrWhiteSpace(q.Location)?"Missing journal giver information":
                exterior.Length==0?"Exterior not documented or saved":route==null?"No documented route":
                route.Length>2?"3+ transitions":"0-2 transitions";
            var reference=NexusCatalog.Find(q.Name,q.Key.Level);var entrance=NexusCatalog.ResolveEntrance(q);
            string[] fields=[q.Name,q.Key.Level.ToString(),q.Npc,q.Location,q.Entrance,exterior,
                route?.Length.ToString()??"",route!=null?string.Join(" > ",new[]{q.Location}.Concat(route)):"",status,q.RawNpc??q.Npc,q.RawGiverArea??q.Location,q.RawEntrance??q.Entrance,q.MetadataNpc,
                reference?.Npc??"",reference!=null?string.Join(" · ",reference.GiverAreas):"",reference?.Destination??"",entrance?.Area??"",entrance?.Source??""];
            rows.Add(string.Join("\t",fields.Select(Field)));
        }
        return string.Join(Environment.NewLine,rows)+Environment.NewLine;
    }

    // Find a shortest continuation for every first hop. Each search excludes the starting
    // area, so a fallback cannot claim that going straight back is progress.
    // No fixed hop cap: the visited set bounds the search by the finite number of areas.
    public static string[][] Paths(string from,string goal,IEnumerable<TravelLink>? additional=null,string[]? avoid=null){
        if(string.IsNullOrWhiteSpace(from)||string.IsNullOrWhiteSpace(goal)||Engine.SameArea(from,goal))return [];
        var edges=BuiltIn.Concat(additional??Array.Empty<TravelLink>())
            .Where(e=>!string.IsNullOrWhiteSpace(e.From)&&!string.IsNullOrWhiteSpace(e.To)&&!Engine.SameArea(e.From,e.To))
            .GroupBy(e=>Engine.AreaRouteKey(e.From)).ToDictionary(g=>g.Key,g=>g.GroupBy(e=>Engine.AreaRouteKey(e.To)).Select(a=>a.First()).ToArray());
        string startKey=Engine.AreaRouteKey(from), goalKey=Engine.AreaRouteKey(goal);
        if(!edges.TryGetValue(startKey,out var exits))return [];
        var blocked=(avoid??[]).Select(Engine.AreaRouteKey).ToHashSet();
        blocked.Add(startKey);blocked.Remove(goalKey);
        var paths=new List<(string[] Route,int Conditions)>();
        foreach(var exit in exits){
            string firstKey=Engine.AreaRouteKey(exit.To);
            if(blocked.Contains(firstKey))continue;
            var queue=new PriorityQueue<(string[] Route,int Conditions),(int Conditions,int Hops)>();
            int initial=exit.Condition.Length>0?1:0;
            queue.Enqueue(([exit.To],initial),(initial,1));
            var seen=new HashSet<string>(blocked);
            while(queue.TryDequeue(out var state,out _)){
                var route=state.Route;
                string key=Engine.AreaRouteKey(route[^1]);
                if(!seen.Add(key))continue;
                if(key==goalKey){route[^1]=goal;paths.Add((route,state.Conditions));break;}
                if(!edges.TryGetValue(key,out var further))continue;
                foreach(var next in further)if(!seen.Contains(Engine.AreaRouteKey(next.To))){
                    int count=state.Conditions+(next.Condition.Length>0?1:0);
                    queue.Enqueue(([..route,next.To],count),(count,route.Length+1));
                }
            }
        }
        // Keep nearby alternatives and genuine shortcuts, not sprawling detours through unrelated hubs.
        if(paths.Count==0)return [];
        int safest=paths.Min(p=>p.Conditions);
        int shortest=paths.Where(p=>p.Conditions==safest).Min(p=>p.Route.Length);
        return paths.Where(p=>p.Route.Length<=shortest+1).OrderBy(p=>p.Conditions).ThenBy(p=>p.Route.Length).ThenBy(p=>p.Route[0],StringComparer.OrdinalIgnoreCase).Select(p=>p.Route).ToArray();
    }
}
