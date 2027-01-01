namespace DDO.XPAdvisor;

// Directed factual area links. No world geometry, account-access checks, or movement automation.
public sealed record TravelLink(string From,string To,string[] Labels,string Source);
internal static class RouteCatalog {
    static readonly TravelLink[] BuiltIn=Read();
    static TravelLink[] Read(){
        using var stream=typeof(RouteCatalog).Assembly.GetManifestResourceStream("AreaConnections.tsv");
        if(stream==null)return [];
        using var sr=new StreamReader(stream);
        return sr.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(l=>l.TrimEnd('\r').Split('\t'))
            .Where(x=>x.Length==4&&x[0].Length>0&&x[1].Length>0&&x[3].StartsWith("https://",StringComparison.Ordinal))
            .Select(x=>new TravelLink(x[0],x[1],x[2].Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries),x[3])).ToArray();
    }
    public static int Count=>BuiltIn.Length;
    public static bool IsKnownArea(string? area)=>BuiltIn.Any(e=>Engine.SameArea(e.From,area)||Engine.SameArea(e.To,area));
    public static bool KnownLink(string from,string to)=>BuiltIn.Any(e=>Engine.SameArea(e.From,from)&&Engine.SameArea(e.To,to));
    public static bool LabelMatches(string from,string to,string? label)=>BuiltIn.Any(e=>Engine.SameArea(e.From,from)&&Engine.SameArea(e.To,to)&&
        e.Labels.Any(n=>Engine.SameText(n,label)||Engine.SameArea(n,label)));
    public static TravelLink[] SavedLinks(IEnumerable<SavedDestination> saved)=>saved
        .Where(d=>d.Kind==DestinationKind.AreaEntrance&&(d.TravelVerified||!d.Observed&&d.PreferManual)&&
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
        var paths=new List<string[]>();
        foreach(var exit in exits){
            string firstKey=Engine.AreaRouteKey(exit.To);
            if(blocked.Contains(firstKey))continue;
            var queue=new Queue<string[]>();queue.Enqueue([exit.To]);
            var seen=new HashSet<string>(blocked){firstKey};
            while(queue.TryDequeue(out var route)){
                string key=Engine.AreaRouteKey(route[^1]);
                if(key==goalKey){route[^1]=goal;paths.Add(route);break;}
                if(!edges.TryGetValue(key,out var further))continue;
                foreach(var next in further)if(seen.Add(Engine.AreaRouteKey(next.To)))queue.Enqueue([..route,next.To]);
            }
        }
        return paths.OrderBy(p=>p.Length).ThenBy(p=>p[0],StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
