using System.Globalization;
using System.Numerics;
using System.Text.Json;
namespace DDO.XPAdvisor;

public enum AdvisorView { Recommended, Favor, Guide, Wilderness }
public enum GuideKind { Quest, Wilderness, Waypoint, Training, Note }
public enum GuidePhase { Accept, Enter, TurnIn }
public enum UiTheme { Ocean, Emerald, Violet, Classic }
public enum ArrowStyle { Triangle, Chevron, Compass }
public sealed class GuideStep {
    public Guid Id=Guid.NewGuid();
    public GuideKind Kind;
    public string Name="", Area="", Target="", Band="", Note="";
    public int QuestLevel;
    public QuestKey Quest;
    public bool Optional;
    public int MinLevel, MaxLevel, Repeat=1;
    public string Party="Any";
    public MapPosition? MapPoint;
    public uint MapArea;
}
public sealed class LevelGuide {
    public Guid Id=Guid.NewGuid();
    public string Name="New guide";
    public List<GuideStep> Steps=[];
}
// Built-in user-supplied leveling plans are copied per character on selection.
public static class BuiltInGuides {
    static readonly string[][] Rows=Read();
    static string[][] Read(){
        using var stream=typeof(BuiltInGuides).Assembly.GetManifestResourceStream("BuiltInGuides.tsv");
        if(stream==null)return [];
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd().Split('\n',StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(line=>line.TrimEnd('\r').Split('\t')).Where(row=>row.Length==8).ToArray();
    }
    public static string[] Names=>Rows.Select(row=>row[0]).Distinct().ToArray();
    public static LevelGuide Create(string name){
        var guide=new LevelGuide{Name=name};
        foreach(var row in Rows.Where(row=>row[0]==name)){
            guide.Steps.Add(new GuideStep{Kind=row[2]=="Quest"?GuideKind.Quest:GuideKind.Note,
                Band=row[1],Name=row[3],QuestLevel=int.TryParse(row[4],out int level)?level:0,
                Repeat=int.TryParse(row[5],out int count)?Math.Clamp(count,1,100):1,Optional=row[6]=="yes",Note=row[7]});
        }
        return guide;
    }
    public static Quest? Resolve(GuideStep step,IEnumerable<Quest> journal){
        if(step.Kind!=GuideKind.Quest)return null;
        var rows=journal.Where(q=>!Engine.ExcludedType(q)).ToArray();
        if(step.Quest.Did!=0&&rows.FirstOrDefault(q=>q.Key==step.Quest) is {} exact)return exact;
        // Never bind to another difficulty tier or ambiguous name.
        var matches=rows.Where(q=>Engine.SameText(q.Name,step.Name)&&(step.QuestLevel>0?q.Key.Level==step.QuestLevel:
            int.TryParse(step.Band.Split('–')[0],out var band)&&(q.Key.Level>=20)==(band>=20))).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }
}
public sealed class GuideProgress {
    public int Index, Repeats;
    public GuidePhase Phase;
    public DateTime Since=DateTime.UtcNow;
    public HashSet<Guid> Done=[];
    public void Move(LevelGuide guide,int index){
        Index=Math.Clamp(index,0,guide.Steps.Count);Phase=GuidePhase.Accept;Repeats=0;Since=DateTime.UtcNow;
    }
    public void Complete(LevelGuide guide){
        if(Index>=guide.Steps.Count)return;
        var step=guide.Steps[Index];
        if(++Repeats<Math.Clamp(step.Repeat,1,100)){Phase=GuidePhase.Accept;Since=DateTime.UtcNow;return;}
        Done.Add(step.Id);Move(guide,Index+1);
    }
}
public static class GuideFiles {
    static readonly JsonSerializerOptions Json=new(){IncludeFields=true,WriteIndented=true};
    public static string Export(LevelGuide guide)=>JsonSerializer.Serialize(guide,Json);
    public static LevelGuide Import(string json){
        if(json.Length>1_000_000)throw new InvalidDataException("Guide too large.");
        var g=JsonSerializer.Deserialize<LevelGuide>(json,Json)??throw new InvalidDataException("Empty guide.");
        if(string.IsNullOrWhiteSpace(g.Name)||g.Name.Length>200||g.Steps==null||g.Steps.Count>2000||
            g.Steps.Any(s=>s==null||!Enum.IsDefined(s.Kind)||s.Name==null||s.Area==null||s.Target==null||s.Band==null||s.Note==null||s.Party==null||s.Repeat<1||s.Repeat>100))
            throw new InvalidDataException("Invalid guide.");
        g.Id=Guid.NewGuid();foreach(var s in g.Steps)s.Id=Guid.NewGuid();return g;
    }
    public static bool Applies(GuideStep s,Character c,PartyMode party)=>(s.MinLevel<=0||c.Level>=s.MinLevel)&&(s.MaxLevel<=0||c.Level<=s.MaxLevel)&&(s.Party=="Any"||s.Party==party.ToString());
}
public sealed record FavorInfo(string Quest,int Level,string Patron,int Normal,int Hard,int Elite);
public static class FavorCatalog {
    static readonly FavorInfo[] rows=Read();
    static FavorInfo[] Read(){
        using var stream=typeof(FavorCatalog).Assembly.GetManifestResourceStream("QuestFavor.tsv")!;
        using var reader=new StreamReader(stream);
        reader.ReadLine();var result=new List<FavorInfo>();string? line;
        while((line=reader.ReadLine())!=null){var a=line.Split('\t');if(a.Length>=7&&int.TryParse(a[1],out int level)&&int.TryParse(a[4],out int n)&&int.TryParse(a[5],out int h)&&int.TryParse(a[6],out int e))result.Add(new(a[0],level,a[2],n,h,e));}
        return result.ToArray();
    }
    public static FavorInfo? Find(Quest q)=>rows.FirstOrDefault(r=>r.Level==q.Key.Level&&Engine.SameText(r.Quest,q.Name));
    public static IEnumerable<(string Patron,int Favor,int? Next,string Rank)> Milestones(IEnumerable<Quest> quests){
        var totals=quests.Where(q=>q.CurrentFavor.HasValue).Select(q=>(q,f:Find(q))).Where(x=>x.f!=null)
            .GroupBy(x=>x.f!.Patron).ToDictionary(g=>g.Key,g=>g.GroupBy(x=>x.q.Name,StringComparer.OrdinalIgnoreCase).Sum(z=>z.Max(x=>Math.Max(0,x.q.CurrentFavor!.Value))));
        using var stream=typeof(FavorCatalog).Assembly.GetManifestResourceStream("PatronMilestones.tsv")!;
        using var reader=new StreamReader(stream);reader.ReadLine();var ranks=new List<(string Patron,int Favor,string Rank)>();string? line;
        while((line=reader.ReadLine())!=null){var a=line.Split('	');if(a.Length>=3&&int.TryParse(a[1],out int n))ranks.Add((a[0],n,a[2]));}
        foreach(var t in totals.OrderBy(x=>x.Key)){
            var sorted=ranks.Where(r=>r.Patron==t.Key).OrderBy(r=>r.Favor).ToArray();
            var next=sorted.FirstOrDefault(r=>r.Favor>t.Value);
            yield return (t.Key,t.Value,next.Favor>0?next.Favor:null,next.Rank??"");
        }
    }
    public static string[] Patrons=>rows.Select(r=>r.Patron).Distinct().OrderBy(x=>x).ToArray();
    public static int? Gain(Quest q,Difficulty d){
        var r=Find(q);if(r==null||q.CurrentFavor==null)return null;
        int potential=d switch{Difficulty.Casual=>0,Difficulty.Normal=>r.Normal,Difficulty.Hard=>r.Hard,_=>r.Elite};
        return Math.Max(0,potential-q.CurrentFavor.Value);
    }
}
public sealed record WildernessPoint(string AreaTier,string Type,string Name,uint Area,uint Image,int Width,int Height,float X,float Y,string Confidence,string Source){
    public string Key=>$"{AreaTier}|{Type}|{Name}|{Image:X8}|{X:R}|{Y:R}";
    public string BaseArea=>StaticMapCatalog.BaseArea(AreaTier);
    public string DoorLabel=>Confidence.Contains("; exterior door: ")?Confidence.Split("; exterior door: ")[1]:"";
}
public sealed record WildernessDoor(string AreaTier,string Name,uint Exterior,uint Interior,int Width,int Height,float X,float Y,bool SmallRoom,string[] Objectives);
public static class WildernessNavigation {
    static uint Hex(string value)=>uint.TryParse(value,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out var id)?id:0;
    static float Num(string value)=>float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var n)?n:float.NaN;
    static IEnumerable<string[]> Rows(string resource){
        using var stream=typeof(WildernessNavigation).Assembly.GetManifestResourceStream(resource)!;
        using var reader=new StreamReader(stream);reader.ReadLine();string? line;
        while((line=reader.ReadLine())!=null)yield return line.Split('\t');
    }
    public static readonly WildernessPoint[] Points=Rows("WildernessNavigation.tsv").Where(a=>a.Length>=13)
        .Select(a=>new WildernessPoint(a[0],a[1],a[2],Hex(a[3]),Hex(a[4]),(int)Num(a[5]),(int)Num(a[6]),Num(a[7]),Num(a[8]),a[11],a[12]))
        .Where(p=>p.Image!=0&&p.Width>0&&p.Height>0&&p.X is >=0 and <=100&&p.Y is >=0 and <=100&&!(p.Type=="explorer"&&p.AreaTier.Contains("Barovia",StringComparison.OrdinalIgnoreCase))).ToArray();
    public static readonly WildernessDoor[] Doors=Rows("WildernessDoors.tsv").Where(a=>a.Length>=10)
        .Select(a=>new WildernessDoor(a[0],a[1],Hex(a[2]),Hex(a[3]),(int)Num(a[4]),(int)Num(a[5]),Num(a[6]),Num(a[7]),a[8]=="yes",a[9].Split(';'))).ToArray();
    public static WildernessDoor? Door(WildernessPoint p)=>Doors.FirstOrDefault(d=>d.AreaTier==p.AreaTier&&d.Interior==p.Image&&d.Objectives.Any(o=>Engine.SameText(o,p.Name)));
    static Pin? Project(World w,uint image,int width,int height,float x,float y,string label){
        if(w.MapPoint is not {Valid:true} map||map.Image!=image||width<=0||height<=0)return null;
        Vector3 point;
        if(image==StaticMapCatalog.FeywildImage){
            if(!w.OutdoorGrid||w.Region!=4||width!=1970||height!=1907||
               StaticMapCatalog.FeywildProject(new Vector2(width*x/100,height*y/100),image,map.Scale,map.X,map.Y,w.Player,w.Area) is not Vector3 calibrated)return null;
            point=calibrated;
        }else{
            if(map.X>width||map.Y>height)return null;
            point=w.Player+new Vector3((width*x/100-map.X)/map.Scale,(map.Y-height*y/100)/map.Scale,0);
        }
        return Engine.Valid(point)?new(w.Area,w.Region,w.Instance,point,label,DestinationKind.Entrance,"Wilderness map estimate"):null;
    }
    public static Pin? Pin(World w,WildernessPoint p){
        if(p.Type=="rares"&&Engine.SameArea(p.BaseArea,"The Cogs"))return null; // no fixed rare spawn positions
        if(w.MapPoint?.Image==p.Image&&w.Area==p.Area){var d=Door(p);if(d?.SmallRoom==true||p.Confidence.Contains("Exterior doorway only")||p.Image is 0x4105F904 or 0x4103CD34 or 0x4104CDD7)return null;return Project(w,p.Image,p.Width,p.Height,p.X,p.Y,p.DoorLabel.Length>0?p.DoorLabel:p.Name);}
        if(Door(p) is {} door)return Project(w,door.Exterior,door.Width,door.Height,door.X,door.Y,door.Name);
        return null;
    }
    public static bool SmallRoomMap(World w,WildernessPoint p)=>Door(p) is {SmallRoom:true} door&&w.MapPoint?.Image==door.Interior;
}
