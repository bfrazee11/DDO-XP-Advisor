namespace DDO.XPAdvisor;

// Factual, tier-specific quest membership, not chain progress or an access check.
internal static class SagaCatalog {
    static readonly Dictionary<(string,int),string[]> Membership=Read();
    static (string,int) Key(string quest,int level)=>(quest.Trim().ToUpperInvariant(),level);
    static Dictionary<(string,int),string[]> Read(){
        using var stream=typeof(SagaCatalog).Assembly.GetManifestResourceStream("QuestSagas.tsv");
        if(stream==null)return new();
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(row=>row.TrimEnd('\r').Split('\t')).Where(a=>a.Length==4&&int.TryParse(a[1],out _))
            .GroupBy(a=>Key(a[0],int.Parse(a[1],System.Globalization.CultureInfo.InvariantCulture)))
            .ToDictionary(g=>g.Key,g=>g.Select(a=>a[2]).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(s=>s).ToArray());
    }
    public static string[] For(string quest,int level)=>Membership.GetValueOrDefault(Key(quest,level))??[];
    public static bool Contains(string quest,int level)=>Membership.ContainsKey(Key(quest,level));
    public static int Count=>Membership.Count;
    public static string[] Names=>Membership.Values.SelectMany(x=>x).Distinct().Order().ToArray();
}
