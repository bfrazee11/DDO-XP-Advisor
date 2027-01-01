using System.Globalization;
using System.Numerics;

namespace DDO.XPAdvisor;

// Factual map-marker names and normalized locations from DDO Nexus wilderness pages.
// No map images, game assets, movement automation or 3D drawing.
internal sealed record MapMarker(bool Door,string Name,uint Did,float Left,float Top,string[] Quests);
internal sealed record MapSheet(string Area,string Slug,uint Image,int Width,int Height,float Scale,MapMarker[] Markers);
internal static class StaticMapCatalog {
    public const uint CeruleanArea=0x70007434,CeruleanImage=0x4100C93D;
    const string Source="DDO Nexus static";
    static readonly MapSheet[] Sheets=Read();
    static readonly Dictionary<string,(MapSheet Sheet,MapMarker Marker)[]> DoorLookup=Sheets
        .SelectMany(s=>s.Markers.Where(m=>m.Door).Select(m=>(Sheet:s,Marker:m)))
        .GroupBy(x=>Engine.EntranceLabelKey(x.Marker.Name)).ToDictionary(g=>g.Key,g=>g.ToArray());
    static bool Number(string s,out float value)=>float.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&float.IsFinite(value);
    static bool Hex(string s,out uint value)=>uint.TryParse(s.StartsWith("0x")?s[2..]:s,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out value);
    static MapSheet[] Read(){
        using var stream=typeof(StaticMapCatalog).Assembly.GetManifestResourceStream("StaticMaps.txt");
        if(stream==null)return [];
        using var sr=new StreamReader(stream);
        var result=new List<MapSheet>();
        while(sr.ReadLine() is {} line){
            var row=line.Split('|');
            if(row.Length<6||!Hex(row[2],out uint image)||!int.TryParse(row[3],out int width)||!int.TryParse(row[4],out int height)||width<=0||height<=0||
               !Number(row[5],out float scale)||scale<=0)continue;
            var markers=new List<MapMarker>();
            foreach(var field in row.Skip(6)){
                var p=field.Split('~');
                if(p.Length!=6||p[0] is not ("D" or "W")||string.IsNullOrWhiteSpace(p[1])||!Number(p[3],out float x)||!Number(p[4],out float y)||x<0||x>100||y<0||y>100)continue;
                Hex(p[2],out uint door);
                markers.Add(new(p[0]=="D",p[1],door,x,y,p[5].Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)));
            }
            result.Add(new(BaseArea(row[0]),row[1],image,width,height,scale,markers.ToArray()));
        }
        return result.ToArray();
    }
    public static int SheetCount=>Sheets.Length;
    public static int DoorCount=>Sheets.Sum(s=>s.Markers.Count(m=>m.Door));
    public static string BaseArea(string area){
        foreach(string suffix in new[]{" (Epic)"," (Heroic)"," (Legendary)"})
            if(area.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))return area[..^suffix.Length];
        return area;
    }
    public static MapSheet? FindImage(uint image){
        var sheets=Sheets.Where(s=>s.Image==image).Take(2).ToArray();
        return sheets.Length==1?sheets[0]:null;
    }
    public static string CurrentArea(uint area,uint image,string sdk,string social){
        if(FindImage(image) is {} sheet)return sheet.Area;
        if(area==CeruleanArea)return "The Cerulean Hills";
        return !string.IsNullOrWhiteSpace(sdk)?BaseArea(sdk):social;
    }
    // If multiple maps contain the same doorway, the exterior can still be identified.
    // Only use an exact quest association (or a unique exact journal door to disambiguate).
    public static EntranceEntry? QuestEntrance(string quest,string journalDoor){
        var matches=Sheets.SelectMany(s=>s.Markers.Where(m=>m.Door&&m.Quests.Any(q=>Engine.SameText(q,quest))).Select(m=>(Sheet:s,Marker:m))).ToArray();
        var named=matches.Where(x=>Engine.EntranceLabel(x.Marker.Name,journalDoor)).ToArray();
        if(named.Length>0)matches=named;
        if(matches.Length==0||!matches.All(x=>Engine.SameArea(x.Sheet.Area,matches[0].Sheet.Area)))return null;
        var first=matches[0];
        string door=matches.All(x=>Engine.EntranceLabel(x.Marker.Name,first.Marker.Name))?first.Marker.Name:"";
        return new(quest,first.Sheet.Area,door,"https://ddonexus.com/Wilderness/"+first.Sheet.Slug);
    }
    // A separate exact quest-level destination label can identify an otherwise
    // unlinked yellow marker. Require one exterior across all matching maps.
    public static EntranceEntry? QuestEntranceByDoor(string quest,string destination){
        if(!Engine.EntranceLabel(destination,destination)||!DoorLookup.TryGetValue(Engine.EntranceLabelKey(destination),out var matches))return null;
        if(matches.Length==0||!matches.All(x=>Engine.SameArea(x.Sheet.Area,matches[0].Sheet.Area)))return null;
        var first=matches[0];
        return new(quest,first.Sheet.Area,first.Marker.Name,"https://ddonexus.com/Wilderness/"+first.Sheet.Slug);
    }
    public static MapMarker? Entrance(MapSheet sheet,NavigationTarget req){
        if(req.AreaOnly||req.EntranceArea.Length>0&&!Engine.SameArea(sheet.Area,BaseArea(req.EntranceArea)))return null;
        var associated=sheet.Markers.Where(m=>m.Door&&m.Quests.Any(q=>Engine.SameText(q,req.Name))).ToArray();
        var named=associated.Where(m=>Engine.EntranceLabel(m.Name,req.Entrance)||Engine.EntranceLabel(m.Name,req.CatalogEntrance)).ToArray();
        if(named.Length==1)return named[0];
        if(associated.Length==1)return associated[0];
        if(associated.Length>1||req.EntranceArea.Length==0)return null;
        // Some public markers lack quest links; only accept an exact independently known exterior + door label.
        named=sheet.Markers.Where(m=>m.Door&&(Engine.EntranceLabel(m.Name,req.Entrance)||Engine.EntranceLabel(m.Name,req.CatalogEntrance))).ToArray();
        return named.Length==1?named[0]:null;
    }
    public static MapMarker? AreaPortal(MapSheet sheet,string target){
        var exact=sheet.Markers.Where(m=>!m.Door&&Engine.PortalAreaName(m.Name,target)).ToArray();
        return exact.Length==1?exact[0]:null;
    }
    public static bool PickupHere(NavigationTarget req,string actualArea)=>!req.AreaOnly&&req.SeekNpc&&!req.Accepted&&
        (Engine.SameArea(BaseArea(req.Area),actualArea)||req.GiverAreas?.Any(n=>Engine.SameArea(BaseArea(n),actualArea))==true);
    public static Vector2 Pixel(MapSheet sheet,MapMarker m)=>new(sheet.Width*m.Left/100f,sheet.Height*m.Top/100f);
    public static Vector3? CeruleanPosition(MapSheet sheet,MapMarker marker,uint raw,Vector3 local,Vector3 player){
        if(sheet.Image!=CeruleanImage||!MapCoordinates.OutdoorOffset(local)||!Engine.Valid(player))return null;
        // Sixteen exact matches between published map markers and uploaded Mapster observations
        // establish the map origin and 1.25 pixels/unit, low landblock byte = grid X.
        var pixels=Pixel(sheet,marker);
        var globalTarget=new Vector2(25964.8f+pixels.X/sheet.Scale,28475.2f-pixels.Y/sheet.Scale);
        var globalPlayer=MapCoordinates.Outdoor(local,(byte)raw,(byte)(raw>>8));
        float px=(globalPlayer.X-25964.8f)*sheet.Scale,py=(28475.2f-globalPlayer.Y)*sheet.Scale;
        if(px< -5||px>sheet.Width+5||py< -5||py>sheet.Height+5)return null;
        return player+new Vector3(globalTarget.X-globalPlayer.X,globalTarget.Y-globalPlayer.Y,0);
    }
    public static Vector3? Project(MapSheet sheet,MapMarker marker,uint liveImage,float liveScale,int playerX,int playerY,Vector3 player){
        if(liveImage!=sheet.Image||!float.IsFinite(liveScale)||liveScale<=0||Math.Abs(liveScale-sheet.Scale)>sheet.Scale*.02f||
            playerX<0||playerY<0||playerX>sheet.Width||playerY>sheet.Height||!Engine.Valid(player))return null;
        var destination=Pixel(sheet,marker);
        return player+new Vector3((destination.X-playerX)/sheet.Scale,(playerY-destination.Y)/sheet.Scale,0);
    }
    public static string Label(bool calibrated,DestinationKind kind)=>Source+(kind==DestinationKind.QuestGiver?" pickup estimate":calibrated?" calibrated map":" map estimate");
    public static bool IsEstimate(Pin pin)=>pin.Source.StartsWith(Source,StringComparison.Ordinal);
}
