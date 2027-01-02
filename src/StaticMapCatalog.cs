using System.Globalization;
using System.Numerics;

namespace DDO.XPAdvisor;

// Factual map-marker names and normalized locations from DDO Nexus public and wilderness map pages.
// No map images, game assets, movement automation or 3D drawing.
internal sealed record MapMarker(bool Door,string Name,uint Did,float Left,float Top,string[] Quests,bool Interaction=false,bool Npc=false);
internal sealed record MapSheet(string Area,string Slug,uint Image,int Width,int Height,float Scale,MapMarker[] Markers,uint AreaDid=0);
internal static class StaticMapCatalog {
    public const uint CeruleanArea=0x70007434,CeruleanImage=0x4100C93D;
    // Observed independent area IDs in local Mapster records; inn ID also reported by user.
    public const uint SaltmarshArea=0x700357A5,SnappingLineInnArea=0x700357AB,SnappingLineInnImage=0x41053E81;
    // Observed in-game gate location, confirmed by the player while standing at the eastern exit.
    public const uint WynwoodArea=0x70034B9F,WynwoodImage=0x41051A40;
    public const uint FeywildArea=0x70033BC9,FeywildImage=0x410519A7;
    public const uint BarrelsBottomArea=0x700251F3,ThreeBarrelArea=0x70002B01,ThreeBarrelImage=0x4100A072;
    public static string KnownAreaName(uint area)=>area switch{FeywildArea=>"The Feywild",BarrelsBottomArea=>"Barrel's Bottom",ThreeBarrelArea=>"Three-Barrel Cove",WynwoodArea=>"Wynwood Hall",CeruleanArea=>"The Cerulean Hills",SaltmarshArea=>"Saltmarsh",SnappingLineInnArea=>"The Snapping Line Inn",_=>""};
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
                if(p.Length!=6||p[0] is not ("D" or "W" or "I" or "N")||string.IsNullOrWhiteSpace(p[1])||!Number(p[3],out float x)||!Number(p[4],out float y)||x<0||x>100||y<0||y>100)continue;
                Hex(p[2],out uint door);
                markers.Add(new(p[0] is "D" or "I",p[1],door,x,y,p[5].Split(';',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries),p[0]=="I",p[0]=="N"));
            }
            var source=row[1].Split('@'); uint areaDid=0;
            if(source.Length>1&&!Hex(source[1],out areaDid))continue;
            result.Add(new(BaseArea(row[0]),source[0],image,width,height,scale,markers.ToArray(),areaDid));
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
    public static MapSheet? FindImage(uint image,uint area=0){
        var sheets=Sheets.Where(s=>s.Image==image&&(s.AreaDid==0||area!=0&&s.AreaDid==area)).Take(2).ToArray();
        return sheets.Length==1?sheets[0]:null;
    }
    public static string CurrentArea(uint area,uint image,string sdk,string social){
        if(FindImage(image,area) is {} sheet)return sheet.Area;
        if(KnownAreaName(area) is {Length:>0} known)return known;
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
        return new(quest,first.Sheet.Area,door,MapSource(first.Sheet));
    }
    // A separate exact quest-level destination label can identify an otherwise
    // unlinked yellow marker. Require one exterior across all matching maps.
    public static EntranceEntry? QuestEntranceByDoor(string quest,string destination){
        if(!Engine.EntranceLabel(destination,destination)||!DoorLookup.TryGetValue(Engine.EntranceLabelKey(destination),out var matches))return null;
        if(matches.Length==0||!matches.All(x=>Engine.SameArea(x.Sheet.Area,matches[0].Sheet.Area)))return null;
        var first=matches[0];
        return new(quest,first.Sheet.Area,first.Marker.Name,MapSource(first.Sheet));
    }
    static string MapSource(MapSheet sheet)=>"https://ddonexus.com/"+(sheet.Slug.StartsWith("Map/")||sheet.Slug.StartsWith("Wilderness/")?sheet.Slug:"Wilderness/"+sheet.Slug);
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
        var exact=sheet.Markers.Where(m=>!m.Door&&!m.Npc&&Engine.PortalAreaName(m.Name,target)).ToArray();
        return exact.Length==1?exact[0]:null;
    }
    // A player-confirmed outdoor position uses the live map identity, not the older Nexus
    // Wynwood map (0x41050F17). Do not project this point into another region/map/cell.
    public const string ConfirmedPortalSource="Built-in confirmed area portal";
    public static Pin? ConfirmedAreaPortal(uint area,byte region,uint instance,bool outdoor,MapPosition? map,string from,string target){
        if(area!=WynwoodArea||region!=4||!outdoor||map is not {Valid:true}||map.Image!=WynwoodImage||
           Math.Abs(map.Scale-1.25f)>.025f||!Engine.SameArea(from,"Wynwood Hall")||!Engine.SameArea(target,"The Feywild"))return null;
        // Capture: MapPoint=(396,301), outdoor-grid position preserved from the actual gate.
        return new(area,region,instance,new Vector3(9757.339f,33518.65f,805.1129f),"The Feywild",DestinationKind.AreaEntrance,ConfirmedPortalSource);
    }
    // Named, individually mapped quest givers must never be interpreted as doors or area exits.
    public static MapMarker? QuestGiver(MapSheet sheet,NavigationTarget req){
        if(!PickupHere(req,sheet.Area)||string.IsNullOrWhiteSpace(req.Npc))return null;
        var matches=sheet.Markers.Where(m=>m.Npc&&Engine.SameText(m.Name,req.Npc)).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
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
    // Five player captures establish the offset of the cropped reference map.
    // The live map has origin (-11000,44000) in pixel/world conversion, scale 1.25.
    // The average translation is (835.443,987.782) pixels; do not apply it
    // to saved, live entity or cache locations, only to cropped reference pixels.
    public static Vector3? FeywildProject(Vector2 referencePixel,uint liveImage,float liveScale,int playerX,int playerY,Vector3 player,uint liveArea){
        if(liveArea!=FeywildArea||liveImage!=FeywildImage||!float.IsFinite(liveScale)||Math.Abs(liveScale-1.25f)>.025f||
           playerX<0||playerY<0||!Engine.Valid(player)||!float.IsFinite(referencePixel.X)||!float.IsFinite(referencePixel.Y))return null;
        // Check the actual global coordinate frame instead of rejecting points outside
        // the cropped bitmap's width/height. Live map offsets can be much larger.
        if(Math.Abs(playerX-(player.X*liveScale-11000f))>3f||Math.Abs(playerY-(44000f-player.Y*liveScale))>3f)return null;
        var destination=referencePixel+new Vector2(835.443f,987.782f);
        return player+new Vector3((destination.X-playerX)/liveScale,(playerY-destination.Y)/liveScale,0);
    }
    public static Vector3? Project(MapSheet sheet,MapMarker marker,uint liveImage,float liveScale,int playerX,int playerY,Vector3 player,uint liveArea=0){
        if(sheet.Image==FeywildImage)return FeywildProject(Pixel(sheet,marker),liveImage,liveScale,playerX,playerY,player,liveArea);
        if(liveImage!=sheet.Image||(sheet.AreaDid!=0&&sheet.AreaDid!=liveArea)||!float.IsFinite(liveScale)||liveScale<=0||Math.Abs(liveScale-sheet.Scale)>sheet.Scale*.02f||
            playerX<0||playerY<0||playerX>sheet.Width||playerY>sheet.Height||!Engine.Valid(player))return null;
        var destination=Pixel(sheet,marker);
        return player+new Vector3((destination.X-playerX)/sheet.Scale,(playerY-destination.Y)/sheet.Scale,0);
    }
    public static string Label(bool calibrated,DestinationKind kind,bool interaction=false)=>Source+(interaction?" interaction estimate":kind==DestinationKind.QuestGiver?" pickup estimate":calibrated?" calibrated map":" map estimate");
    public static bool IsEstimate(Pin pin)=>pin.Source.StartsWith(Source,StringComparison.Ordinal);
}
