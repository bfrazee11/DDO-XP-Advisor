namespace DDO.XPAdvisor;

// Factual quest labels from individual DDO Nexus quest and saga pages; the live journal takes precedence.
internal sealed record NexusQuest(string Name,int Level,string Npc,string[] GiverAreas,string Destination,string Exterior,string Source);
internal static class NexusCatalog {
    static readonly NexusQuest[] Rows=Read();
    static readonly Dictionary<(string,int),NexusQuest> ByQuest=Rows
        .GroupBy(r=>(r.Name.Trim().ToUpperInvariant(),r.Level)).Where(g=>g.Count()==1)
        .ToDictionary(g=>g.Key,g=>g.Single());
    static NexusQuest[] Read(){
        using var stream=typeof(NexusCatalog).Assembly.GetManifestResourceStream("QuestLocations.tsv");
        if(stream==null)return [];
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(x=>x.TrimEnd('\r').Split('\t')).Where(x=>x.Length==7&&int.TryParse(x[1],out _))
            .Select(x=>new NexusQuest(x[0],int.Parse(x[1],System.Globalization.CultureInfo.InvariantCulture),x[2],x[3].Split('·',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries),x[4],x[5],x[6])).ToArray();
    }
    public static int Count=>Rows.Length;
    public static NexusQuest? Find(string name,int level){
        return ByQuest.TryGetValue((name.Trim().ToUpperInvariant(),level),out var match)?match:null;
    }
    public static bool GiverMatches(string npc,NexusQuest n)=>Engine.SameText(npc,n.Npc)||
        (Engine.SameText(n.Name,"Caged Trolls")&&Engine.SameText(npc,"Eratrix d'Phiarlan"));
    public static string? ConfirmedGiverArea(string name,int level,string npc){
        if(Engine.SameText(name,"Captive of the Hidden God")&&(level==7||level==33)&&Engine.SameText(npc,"Wulth Sulfork"))return "The Harbor";
        var n=Find(name,level);
        if(n!=null&&n.GiverAreas.Any(a=>Engine.SameArea(a,"The Land of Barovia")||Engine.SameArea(a,"Blood on the Vine Tavern")||Engine.SameArea(a,"Blue Water Inn")||Engine.SameArea(a,"van Richten's Tower"))){
            if(Engine.SameText(npc,"Livius Lanston")||Engine.SameText(npc,"Ireena Kolyana"))return "Blood on the Vine Tavern";
            if(Engine.SameText(npc,"Rudolph van Richten"))return "Blue Water Inn";
            if(Engine.SameText(npc,"Ezmerelda D'Avenir"))return "van Richten's Tower";
        }
        if(n==null||!GiverMatches(npc,n))return null;
        if(Engine.SameText(name,"Dread Sea Scrolls"))return "The Hut from Beyond";
        if(Engine.SameText(name,"Sunrise"))return "Blood on the Vine Tavern";
        if(n.GiverAreas is {Length:1} a&&new[]{"The Wavecrest Tavern","The Leaky Dinghy","The Wayward Lobster","Hammersmith's Inn","The Ever Full Flagon","Bogwater Tavern","Anvilfire Inn"}.Any(x=>Engine.SameArea(x,a[0])))return a[0];
        return null;
    }
    public static string PreferJournal(string journal,string? reference)=>!string.IsNullOrWhiteSpace(journal)?journal:reference??"";
    public static string Summary(Quest q){
        var n=Find(q.Name,q.Key.Level);if(n==null)return "DDO Nexus: no quest-level reference; using the live journal.";
        bool npc=Engine.SameText(q.Npc,n.Npc),door=Engine.EntranceLabel(q.Entrance,n.Destination);
        return $"DDO Nexus: giver {(n.Npc.Length>0?n.Npc:"unknown")} · entrance {(n.Destination.Length>0?n.Destination:"unknown")}"+(npc&&door?" (journal match)":" (journal labels may differ)");
    }
    // The exact quest-level exterior is independent of the journal's dungeon label.
    // Do not discard a verified Harbor entrance just because the journal says Grove.
    public static EntranceEntry? ResolveEntrance(Quest q){
        if(Engine.SameText(q.Name,"Captive of the Hidden God")&&Engine.SameText(q.Npc,"Wulth Sulfork"))
            return new(q.Name,"The Harbor","Journey to the Isle of Dread","User-confirmed Harbor access");
        var n=Find(q.Name,q.Key.Level);
        var known=EntranceCatalog.Find(q.Name,PreferJournal(n?.Destination??"",q.Entrance));
        if(n!=null&&!string.IsNullOrWhiteSpace(n.Exterior)){
            if(known!=null&&Engine.SameArea(known.Area,n.Exterior))
                return known with{Door=string.IsNullOrWhiteSpace(n.Destination)?known.Door:n.Destination};
            return new(q.Name,n.Exterior,n.Destination,n.Source);
        }
        if(known!=null)return known;
        if(n!=null&&StaticMapCatalog.QuestEntranceByDoor(q.Name,n.Destination) is {} referenceDoor)return referenceDoor;
        // For gaps in the offline catalog, the live journal door label can independently
        // identify a unique known yellow marker. Do not infer an exterior from the giver area.
        return Engine.SameArea(q.Entrance,q.Location)?null:StaticMapCatalog.QuestEntranceByDoor(q.Name,q.Entrance);
    }
    public static string EntranceArea(Quest q)=>ResolveEntrance(q)?.Area??"";
}
