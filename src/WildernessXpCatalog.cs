namespace DDO.XPAdvisor;

internal sealed record WildernessEstimate(long? RemainingXp,long KnownRemainingXp,uint NextGoal,uint Needed,int? NextXp,bool FullyKnown);
internal static class WildernessXpCatalog {
    sealed record Track(string Area,int Level,WildernessKind Kind,string Name,(uint Goal,int? Xp)[] Ranks,int Each,int Bonus,uint Goal);
    static readonly Track[] Tracks=Read();
    public static int Count=>Tracks.Length;
    static Track[] Read(){
        using var stream=typeof(WildernessXpCatalog).Assembly.GetManifestResourceStream("WildernessXp.tsv");
        if(stream==null)return [];
        using var reader=new StreamReader(stream);
        var result=new List<Track>();
        while(reader.ReadLine() is {} line){
            var a=line.Split('\t');
            if(a.Length!=9||!int.TryParse(a[1],out int level)||!Enum.TryParse<WildernessKind>(a[2],out var kind))continue;
            var ranks=new List<(uint,int?)>();
            foreach(var item in a[4].Split(';',StringSplitOptions.RemoveEmptyEntries)){
                var pair=item.Split(':');
                if(pair.Length==2&&uint.TryParse(pair[0],out uint g)&&g>0)ranks.Add((g,int.TryParse(pair[1],out int x)?x:null));
            }
            if(kind==WildernessKind.Slayer&&ranks.Count>0)result.Add(new(a[0],level,kind,a[3],ranks.OrderBy(x=>x.Item1).ToArray(),0,0,0));
            else if((kind is WildernessKind.Explorer or WildernessKind.Rare)&&int.TryParse(a[5],out int each)&&int.TryParse(a[6],out int bonus)&&uint.TryParse(a[7],out uint goal)&&goal>0)
                result.Add(new(a[0],level,kind,a[3],[],each,bonus,goal));
        }
        return result.ToArray();
    }
    static string StripTier(string s){
        foreach(string suffix in new[]{" (Heroic)"," (Epic)"," (Legendary)"})
            if(s.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))return s[..^suffix.Length].Trim();
        return s.Trim();
    }
    static string ObjectiveArea(string s){
        string text=StripTier(s);
        foreach(string prefix in new[]{"Slayer:","Slayers:","Epic Slayer:","Explorer:","Explorers:","Exploration:","Rare Encounters:","Rare Encounter:"})
            if(text.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))return text[prefix.Length..].Trim();
        return "";
    }
    static bool MatchArea(string a,string b)=>Engine.SameArea(StripTier(a),StripTier(b));
    public static WildernessEstimate? Estimate(Quest q){
        if(q.ObjectiveProgress is not uint progress||q.ObjectiveGoal is not uint goal||goal==0)return null;
        var kind=Engine.WildernessCategory(q);
        var candidates=Tracks.Where(t=>t.Level==q.Key.Level&&t.Kind==kind).ToArray();
        bool GoalMatches(Track t)=>t.Kind==WildernessKind.Slayer?t.Ranks.Any(r=>r.Goal==goal):t.Goal==goal;
        var exact=candidates.Where(t=>t.Name.Length>0&&Engine.SameText(StripTier(t.Name),StripTier(q.Name))&&GoalMatches(t)).ToArray();
        Track? track=exact.Length==1?exact[0]:null;
        if(track==null&&exact.Length==0){
            // Generic section names are omitted on single-track Nexus pages. Require the area,
            // exact level, category and a matching journal goal; never guess a named sub-track.
            string area=ObjectiveArea(q.Name);
            var generic=candidates.Where(t=>t.Name.Length==0&&GoalMatches(t)&&
                (MatchArea(t.Area,area)||MatchArea(t.Area,q.Location)||MatchArea(t.Area,q.Entrance))).ToArray();
            if(generic.Length==1)track=generic[0];
        }
        if(track==null)return null;
        if(track.Kind==WildernessKind.Slayer){
            if(progress>track.Ranks[^1].Goal)return null;
            var pending=track.Ranks.Where(r=>r.Goal>progress).ToArray();
            if(pending.Length==0)return new(0,0,track.Ranks[^1].Goal,0,0,true);
            long known=pending.Where(r=>r.Xp.HasValue).Sum(r=>(long)r.Xp!.Value);
            bool complete=pending.All(r=>r.Xp.HasValue);
            return new(complete?known:null,known,pending[0].Goal,pending[0].Goal-progress,pending[0].Xp,complete);
        }
        if(progress>goal)return null;
        uint remains=goal-progress;
        long total=remains==0?0:(long)remains*track.Each+track.Bonus;
        return new(total,total,goal,remains,remains==0?0:track.Each+(remains==1?track.Bonus:0),true);
    }
}
