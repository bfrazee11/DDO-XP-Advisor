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
    public const uint DeneithArea=0x70003543;
    public const string AnvilfireInn="Anvilfire Inn",AnvilfireEstimateSource="Anvilfire Inn observed NPC estimate";
    // User-provided observations place the inn's NPCs in the same indoor block family.
    // AreaDid alone identifies the whole enclave, not the inn.
    public static bool InAnvilfire(uint area,byte region,bool indoor,uint? raw,ushort? cell)=>
        area==DeneithArea&&region==1&&indoor&&raw.HasValue&&cell is >0&&(raw.Value&0xFFFF)==0x063E&&(raw.Value>>16)==cell.Value;
    public static string? AnvilfireGiver(string quest,int level)=> (quest,level) switch{
        var q when q.level==6&&Engine.SameText(q.quest,"The Bounty Hunter")=>"Kirstana of Fairhaven",
        var q when q.level==8&&Engine.SameText(q.quest,"Stormcleave Outpost")=>"Alciana d'Deneith",
        var q when q.level==8&&Engine.SameText(q.quest,"Stromvauld's Mine")=>"Laird Stromvauld",
        _=>null
    };
    public static bool AnvilfireContact(NavigationTarget req)=>!req.AreaOnly&&Engine.SameArea(req.Area,AnvilfireInn)&&
        (Engine.SameText(req.Name,"The Bounty Hunter")&&Engine.SameText(req.Npc,"Kirstana of Fairhaven")||
         Engine.SameText(req.Name,"Stormcleave Outpost")&&Engine.SameText(req.Npc,"Alciana d'Deneith")||
         Engine.SameText(req.Name,"Stromvauld's Mine")&&Engine.SameText(req.Npc,"Laird Stromvauld"));
    public static Pin? AnvilfireContactEstimate(NavigationTarget req,uint area,byte region,uint instance,bool indoor,uint? raw,ushort? cell,Vector3 player){
        if(!InAnvilfire(area,region,indoor,raw,cell)||!AnvilfireContact(req)||!Engine.Valid(player))return null;
        // Factual positions from the user's three indoor NPC observations. Cross-cell
        // bearings are estimates only, not verified physical portals or walking paths.
        var point=Engine.SameText(req.Npc,"Kirstana of Fairhaven")?new Vector3(-108.73697f,215.68857f,-98.26993f):
            Engine.SameText(req.Npc,"Alciana d'Deneith")?new Vector3(-94.805275f,230.90158f,-98.26993f):new Vector3(-105.56326f,229.05943f,-98.26993f);
        // Avoid projecting if the indoor coordinate frame is plainly incompatible.
        if(Engine.HorizontalDistance(player,point)>100||Math.Abs(player.Z-point.Z)>15)return null;
        return new(area,region,instance,point,req.Npc,DestinationKind.QuestGiver,AnvilfireEstimateSource);
    }
    public const string InteriorEstimateSource="Observed indoor NPC estimate";
    public static bool DirectEntryContact(NavigationTarget req)=>AnvilfireContact(req)||
        (!req.AreaOnly&&Engine.SameText(req.Name,"Captive of the Hidden God")&&Engine.SameText(req.Npc,"Wulth Sulfork")&&Engine.SameArea(req.EntranceArea,"The Harbor"))||
        (!req.AreaOnly&&Engine.SameText(req.Name,"Dread Sea Scrolls")&&Engine.SameText(req.Npc,"Iris Joll")&&Engine.SameArea(req.EntranceArea,"The Hut from Beyond"));
    // Observations supplied in the local Mapster export. Restrict estimates to an identified
    // interior and compatible coordinate frame. Never use them for a travel NPC or door.
    public static Pin? InteriorContactEstimate(NavigationTarget req,uint area,uint image,byte region,uint instance,bool indoor,uint? raw,ushort? cell,Vector3 player){
        if(AnvilfireContactEstimate(req,area,region,instance,indoor,raw,cell,player) is {} original)return original;
        var here=InteriorArea(area,image,region,indoor,raw,cell);
        if(req.AreaOnly||!indoor||!Engine.SameArea(here,req.Area)||!Engine.Valid(player))return null;
        var records=new (string Name,string Room,Vector3 Position)[]{
            ("Neville Stormhammer","Hammersmith's Inn",new(-37.36f,326.3f,-77.87f)),
            ("Giggs Elorreathi","Hammersmith's Inn",new(-37.49f,327.58f,-77.86f)),
            ("Scholes of Vedykar","Hammersmith's Inn",new(-35.67f,326.41f,-77.7f)),
            ("Keane d'Deneith","Hammersmith's Inn",new(-35.77f,327.88f,-77.87f)),
            ("Master Thorpe","The Ever Full Flagon",new(-17.69f,225.93f,-91.62f)),
            ("Kranig Stoneshield","The Ever Full Flagon",new(-1.19f,228.35f,-91.62f)),
            ("Edvag Goodgold","The Ever Full Flagon",new(-20.38f,243.28f,-91.62f)),
            ("Thurd Steelhand","The Ever Full Flagon",new(-8.58f,239.69f,-91.62f)),
            ("Lorridan Silvermantle","The Ever Full Flagon",new(-7.06f,239.78f,-91.62f)),
            ("Inquisitive Ingaram","The Wayward Lobster",new(-11.76f,-64.87f,-106.87f)),
            ("Iris Joll","The Hut from Beyond",new(15.19f,-14.75f,-227.44f)),
            ("Ireena Kolyana","Blood on the Vine Tavern",new(9.03f,-1.67f,-200f)),
            ("Livius Lanston","Blood on the Vine Tavern",new(23.46f,3.47f,-200f)),
            ("Rudolph van Richten","Blue Water Inn",new(8.44f,-3.55f,-200f)),
            ("Ezmerelda D'Avenir","van Richten's Tower",new(10.63f,-15.1f,-200f))
        };
        foreach(var r in records)if(Engine.SameText(r.Name,req.Npc)&&Engine.SameArea(r.Room,here)&&Engine.HorizontalDistance(player,r.Position)<=100&&Math.Abs(player.Z-r.Position.Z)<=15)
            return new(area,region,instance,r.Position,req.Npc,DestinationKind.QuestGiver,InteriorEstimateSource);
        return null;
    }
    public static string KnownAreaName(uint area)=>area switch{0x7002ECE1=>"van Richten's Tower",0x7002ECE2=>"Blue Water Inn",0x7002ECE3=>"Blood on the Vine Tavern",FeywildArea=>"The Feywild",BarrelsBottomArea=>"Barrel's Bottom",ThreeBarrelArea=>"Three-Barrel Cove",WynwoodArea=>"Wynwood Hall",CeruleanArea=>"The Cerulean Hills",SaltmarshArea=>"Saltmarsh",SnappingLineInnArea=>"The Snapping Line Inn",_=>""};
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
    public static string? InteriorArea(uint area,uint image,byte region,bool indoor,uint? raw,ushort? cell){
        if(InAnvilfire(area,region,indoor,raw,cell))return AnvilfireInn;
        if(indoor&&raw.HasValue&&cell is >0&&(raw.Value>>16)==cell.Value){
            var block=raw.Value&0xFFFF;
            if(region==1){
                if(area==DeneithArea&&block==0x0628)return "Hammersmith's Inn";
                if(area==0x7000354B&&block==0x062A)return "The Ever Full Flagon";
                if(area==0x70003DBA&&block==0x0608)return "The Wayward Lobster";
                if((area==0x70035149||area==0x7003E605)&&block==0x06A2&&image==0x4104F329)return "The Hut from Beyond";
            }
            if(region==2){
                if(area==0x7002ECE1&&block==0x0148)return "van Richten's Tower";
                if(area==0x7002ECE2&&block==0x014A)return "Blue Water Inn";
                if(area==0x7002ECE3&&block==0x014C)return "Blood on the Vine Tavern";
            }
        }
        if(image==0x41009FAB)return "The Wavecrest Tavern";
        if(image==0x410587F9)return "The Leaky Dinghy";
        if(image==0x4104F329)return "The Hut from Beyond";
        return null;
    }
    public static string CurrentArea(uint area,uint image,string sdk,string social,byte region=0,bool indoor=false,uint? raw=null,ushort? cell=null){
        if(Engine.SameArea(sdk,"Guild Airship")||Engine.SameArea(social,"Guild Airship"))return "Guild Airship";
        if(InteriorArea(area,image,region,indoor,raw,cell) is {} interior)return interior;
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
    public static bool IsEstimate(Pin pin)=>pin.Source.StartsWith(Source,StringComparison.Ordinal)||pin.Source==AnvilfireEstimateSource||pin.Source==InteriorEstimateSource;
}
