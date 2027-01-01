namespace DDO.XPAdvisor;

// Factual labels and exterior areas from the listed public wilderness entrance tables.
// No coordinates, map images, paths or proprietary map data are bundled.
internal sealed record EntranceEntry(string Quest,string Area,string Door,string Source);
internal static class EntranceCatalog {
    static readonly EntranceEntry[] Rows=Read();
    static EntranceEntry[] Read(){
        using var stream=typeof(EntranceCatalog).Assembly.GetManifestResourceStream("QuestEntrances.tsv");
        if(stream==null)return [];
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(s=>s.TrimEnd('\r').Split('\t')).Where(a=>a.Length==4&&a.All(x=>!string.IsNullOrWhiteSpace(x)))
            .Select(a=>new EntranceEntry(a[0],a[1],a[2],a[3])).ToArray();
    }
    public static int Count=>Rows.Length;
    public static EntranceEntry? Find(string quest,string journalDoor=""){
        var matches=Rows.Where(r=>Engine.SameText(r.Quest,quest)).ToArray();
        if(matches.Length==1)return matches[0];
        var sameDoor=matches.Where(r=>Engine.EntranceLabel(r.Door,journalDoor)).ToArray();
        if(sameDoor.Length==1)return sameDoor[0];
        // Multiple published doors can still establish the shared exterior, without guessing which door.
        if(matches.Length>1&&matches.All(r=>Engine.SameArea(r.Area,matches[0].Area)))
            return matches[0] with{Door=""};
        return StaticMapCatalog.QuestEntrance(quest,journalDoor);
    }
}
