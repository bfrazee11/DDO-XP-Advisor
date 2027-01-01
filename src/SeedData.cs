using System.Globalization;

namespace DDO.XPAdvisor;

// Numeric factual catalog, extracted from the public DDO Nexus quest index, 2026-12-31.
// Duration buckets are heuristic minutes, not measured speed runs. Imported rows may supply exact estimated minutes.
internal sealed record SeedEstimate(string Name,int Level,int? Casual,int? Normal,int? Hard,int? Elite,int? Reaper,double? Minutes,string Duration,string Pack,string Source);
internal static class SeedData {
    const string Header="Quest\tLevel\tCasual\tNormal\tHard\tElite\tReaper\tMinutes\tDuration\tPack\tSource";
    static string Key(string name,int level)=>name.Trim().ToUpperInvariant()+"|"+level;
    static string? Resource(string name) {
        using var stream=typeof(SeedData).Assembly.GetManifestResourceStream(name);
        if(stream==null)return null;
        using var reader=new StreamReader(stream);return reader.ReadToEnd();
    }
    static readonly Dictionary<string,SeedEstimate> BuiltIn=Parse(Resource("QuestXp.tsv")??Header);
    static readonly HashSet<string> Raid=ParseRaids(Resource("RaidExclusions.tsv")??"");
    static readonly HashSet<string> F2P=ParseFreeToPlay(Resource("QuestFreeToPlay.tsv")??"");
    static HashSet<string> ParseFreeToPlay(string text)=>text.Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
        .Select(line=>line.TrimEnd('\r').Split('\t')).Where(a=>a.Length==3&&int.TryParse(a[1],out _))
        .Select(a=>Key(a[0],int.Parse(a[1],CultureInfo.InvariantCulture))).ToHashSet(StringComparer.OrdinalIgnoreCase);
    static Dictionary<string,SeedEstimate> imported=new(StringComparer.OrdinalIgnoreCase);
    static HashSet<string> ParseRaids(string text) {
        var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in text.Split('\n',StringSplitOptions.RemoveEmptyEntries)){
            var parts=line.TrimEnd('\r').Split('\t');
            if(parts.Length==2&&int.TryParse(parts[1],out int level))result.Add(Key(parts[0],level));
        }
        return result;
    }
    public static bool IsRaid(string name,int level)=>Raid.Contains(Key(name,level));
    public static int Count=>BuiltIn.Count;
    public static SeedEstimate? Find(string name,int level)=>imported.TryGetValue(Key(name,level),out var custom)?custom:BuiltIn.GetValueOrDefault(Key(name,level));
    static int? Xp(string text)=>int.TryParse(text,NumberStyles.AllowThousands,CultureInfo.InvariantCulture,out var value)&&value>0&&value<100000000?value:null;
    static double? Minutes(string text,string bucket)=>double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)&&n>0&&n<=600?n:
        bucket switch{"Short"=>10,"Medium"=>20,"Long"=>45,"Very Long"=>90,_=>(double?)null};
    static Dictionary<string,SeedEstimate> Parse(string text) {
        var result=new Dictionary<string,SeedEstimate>(StringComparer.OrdinalIgnoreCase);
        var lines=text.TrimStart('\uFEFF').Split('\n');
        if(lines.Length==0||lines[0].TrimEnd('\r')!=Header)throw new InvalidDataException("XP file must use the supplied TSV header.");
        foreach(var line in lines.Skip(1).Where(x=>!string.IsNullOrWhiteSpace(x))){
            var parts=line.TrimEnd('\r').Split('\t');
            if(parts.Length!=11||string.IsNullOrWhiteSpace(parts[0])||!int.TryParse(parts[1],out int level)||level is <1 or >100)throw new InvalidDataException("Invalid XP catalog row.");
            var row=new SeedEstimate(parts[0],level,Xp(parts[2]),Xp(parts[3]),Xp(parts[4]),Xp(parts[5]),Xp(parts[6]),Minutes(parts[7],parts[8]),parts[8],parts[9],parts[10]);
            if(!result.TryAdd(Key(row.Name,level),row))throw new InvalidDataException("Duplicate quest name and level: "+row.Name);
        }
        return result;
    }
    public static string LoadLocal(string path) {
        if(!File.Exists(path)){imported=new(StringComparer.OrdinalIgnoreCase);return $"{Count} built-in quest/level entries; no custom XP file.";}
        try{
            if(new FileInfo(path).Length>4_000_000)throw new InvalidDataException("XP file is larger than 4 MB.");
            var next=Parse(File.ReadAllText(path));imported=next;
            return $"{Count} built-in entries; {next.Count} custom entries loaded.";
        }catch(Exception ex){return "Custom XP file not loaded; previous data retained: "+ex.Message;}
    }
    // Informational pack labels only; never read or interpret account ownership.
    public static string? Pack(string name,int level)=>BuiltIn.GetValueOrDefault(Key(name,level))?.Pack;
    public static bool IsFreeToPlay(string name,int level)=>F2P.Contains(Key(name,level));
    public static int FreeToPlayCount=>F2P.Count;
    public static string PackLabel(string name,int level){
        string? pack=Pack(name,level);
        bool free=IsFreeToPlay(name,level);
        if(!string.IsNullOrWhiteSpace(pack))return free?pack+" (Free to play)":pack;
        return free?"Free to play":"Pack unknown";
    }
}
