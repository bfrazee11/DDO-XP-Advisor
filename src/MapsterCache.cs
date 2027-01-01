using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace DDO.XPAdvisor;

// Read-only adapter for the user's already-downloaded community map data.
// We never load Mapster assemblies, make network requests or copy its data into this plugin.
internal sealed record CachePoint(string Type,string Name,uint WeenieId,byte Region,uint Block,ushort Cell,Vector3 Position);
internal sealed record CachedArea(uint Area,CachePoint[] Points,string Status);
internal static class MapCoordinates {
    // The uploaded DDO cache has 13,083 outdoor (cell 0) observations: X/Y are local
    // offsets into a 160-unit tile (all but one X, and every Y, are within 0..160).
    // SDK live landblock X/Y provide the grid location; don't use another game's convention.
    const float OutdoorBlockSize=160;
    public static bool OutdoorOffset(Vector3 p)=>Engine.Valid(p)&&p.X>=0&&p.X<OutdoorBlockSize&&p.Y>=0&&p.Y<OutdoorBlockSize;
    public static Vector3 Outdoor(Vector3 p,byte x,byte y)=>p+new Vector3(x*OutdoorBlockSize,y*OutdoorBlockSize,0);
    public static bool? XInHighByte(uint raw,byte x,byte y){
        var hi=(byte)(raw>>8);var lo=(byte)raw;
        if(hi==lo)return null;
        if(hi==x&&lo==y)return true;
        if(lo==x&&hi==y)return false;
        return null;
    }
    public static Vector3? Convert(CachePoint point,uint playerRaw,ushort playerCell,byte playerX,byte playerY,bool outdoor,bool? xHigh){
        if(!Engine.Valid(point.Position))return null;
        if(!outdoor)return playerRaw==point.Block&&playerCell==point.Cell?point.Position:null;
        if(point.Cell!=0||!OutdoorOffset(point.Position))return null;
        if((point.Block&0xFFFF)==(playerRaw&0xFFFF))return Outdoor(point.Position,playerX,playerY);
        if(xHigh==null)return null; // cannot infer X/Y encoding from a diagonal/ambiguous block
        byte a=(byte)(point.Block>>8),b=(byte)point.Block;
        return Outdoor(point.Position,xHigh.Value?a:b,xHigh.Value?b:a);
    }
}
internal sealed class MapsterCache {
    readonly string[] roots;
    uint area;
    DateTime checkedAt=DateTime.MinValue;
    CachedArea? recent;
    public MapsterCache(string pluginFolder,string localAppData){
        var parent=Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(pluginFolder))??pluginFolder;
        var data=Path.Combine(localAppData,"DungeonHelperData");
        roots=new[]{
            Path.Combine(parent,"Mapster","collector","areas"),
            Path.Combine(data,"plugins","Mapster","collector","areas"),
            Path.Combine(data,"Mapster","collector","areas"),
            Path.Combine(localAppData,"DDO XP Advisor","MapsterCache","areas")
        }.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    static string Str(JsonElement o,string field)=>o.TryGetProperty(field,out var p)&&p.ValueKind==JsonValueKind.String?p.GetString()??"":"";
    static bool UInt(JsonElement o,string field,out uint result){result=0;return o.TryGetProperty(field,out var p)&&p.ValueKind==JsonValueKind.Number&&p.TryGetUInt32(out result);}
    static bool Float(JsonElement o,string field,out float result){result=0;return o.TryGetProperty(field,out var p)&&p.ValueKind==JsonValueKind.Number&&p.TryGetSingle(out result)&&float.IsFinite(result);}
    static bool ValidVersion(string s)=>s.Length==16&&s.All(Uri.IsHexDigit);
    static JsonDocument Open(string path,int maxBytes){
        using var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
        if(fs.Length>maxBytes)throw new InvalidDataException("Cache file too large");
        return JsonDocument.Parse(fs,new JsonDocumentOptions{MaxDepth=32});
    }
    internal static CachedArea Parse(JsonElement root,uint did,string version,bool current){
        if(root.ValueKind!=JsonValueKind.Object||!UInt(root,"AreaDid",out var a)||a!=did||Str(root,"Scope")!="live"||Str(root,"Version")!=version||
            !root.TryGetProperty("Spawns",out var spawns)||spawns.ValueKind!=JsonValueKind.Array)
            throw new InvalidDataException("Cache area, scope or version mismatch");
        var points=new List<CachePoint>();
        foreach(var s in spawns.EnumerateArray().Take(100000)){
            if(s.ValueKind!=JsonValueKind.Object)continue;
            var type=Str(s,"Type");var name=Str(s,"Name");
            // Arrival marks where a character materialized, not a door; QuestDid identifies the
            // instance the observation was made in, not necessarily the portal's destination.
            if(type is not ("Npc" or "Waypoint" or "AdventureArea")||string.IsNullOrWhiteSpace(name)||name.Length>256)continue;
            if(!UInt(s,"Region",out var region)||region>byte.MaxValue||!UInt(s,"WeenieId",out var weenie))continue;
            void Add(JsonElement p){
                if(points.Count>=100000||p.ValueKind!=JsonValueKind.Object||!UInt(p,"LandblockRaw",out var block)||!UInt(p,"CellId",out var cell)||cell>ushort.MaxValue||
                   !Float(p,"PosX",out var x)||!Float(p,"PosY",out var y)||!Float(p,"PosZ",out var z))return;
                points.Add(new(type,name,weenie,(byte)region,block,(ushort)cell,new(x,y,z)));
            }
            if(s.TryGetProperty("Locations",out var locations)&&locations.ValueKind==JsonValueKind.Array&&locations.GetArrayLength()>0)
                foreach(var p in locations.EnumerateArray().Take(100))Add(p);
            else Add(s);
        }
        return new(a,points.Distinct().ToArray(),current?"Mapster cache":"Mapster cache (older local snapshot)");
    }
    public CachedArea Get(uint did,string server){
        if(string.IsNullOrWhiteSpace(server)||server.Contains("Lamannia",StringComparison.OrdinalIgnoreCase))return new(did,[],"Mapster live cache disabled on preview server");
        if(did==area&&recent!=null&&(DateTime.UtcNow-checkedAt).TotalSeconds<15)return recent;
        area=did;checkedAt=DateTime.UtcNow;
        string areaHex=$"0x{did:X8}";
        foreach(var root in roots){
            try{
                var directory=Path.Combine(root,areaHex);
                if(!Directory.Exists(directory))continue;
                string version="";
                try{
                    using var index=Open(Path.Combine(root,"index.json"),2_000_000);
                    var doc=index.RootElement;
                    if(Str(doc,"Scope")=="live"&&doc.TryGetProperty("Areas",out var areas)&&areas.ValueKind==JsonValueKind.Object)
                        version=Str(areas,areaHex);
                }catch{}
                string? file=ValidVersion(version)?Path.Combine(directory,version+".json"):null;
                bool current=file!=null&&File.Exists(file);
                if(!current)file=Directory.EnumerateFiles(directory,"*.json",SearchOption.TopDirectoryOnly)
                    .Where(p=>ValidVersion(Path.GetFileNameWithoutExtension(p))).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
                if(file==null)continue;
                using var contents=Open(file,24_000_000);
                recent=Parse(contents.RootElement,did,Path.GetFileNameWithoutExtension(file),current);
                return recent;
            }catch(InvalidDataException){}catch(IOException){}catch(UnauthorizedAccessException){}catch(JsonException){}
        }
        return recent=new(did,[],"Mapster cache not downloaded for this area");
    }
    public static bool IsCached(Pin p)=>p.Source.StartsWith("Mapster cache",StringComparison.Ordinal);
}
