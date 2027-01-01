using VoK.Sdk;
using VoK.Sdk.Ddo;

namespace DDO.XPAdvisor;

[PluginId("168f35dd-3984-4548-bdaf-88c0041dff84")]
[PluginName("DDO XP Advisor")]
[PluginIcon("Icon.png")]
public sealed class Plugin : IPlugin {
    Dh5Reader? reader;
    AdvisorUi? ui;
    public byte[]? ToolbarImage=>null;
    public bool WindowVisible {get;set;}
    public void Initialize(IDdoGameDataProvider gameDataProvider,IDdoEventProvider eventProvider,string pluginFolder){
        Dispose();
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DDO XP Advisor");
        var archive=new SessionArchiveStore(root);
        reader=new(gameDataProvider,eventProvider,new MapsterCache(pluginFolder,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),archive);
        ui=new(reader,new Store(root),new Navigation(),this,archive);
    }
    public void ClientFrameStep(){}
    public void ImGui_Render()=>ui?.Render();
    public bool ResetUi(){ui?.ResetPosition();return ui!=null;}
    public void Dispose(){ui?.Dispose();reader?.Dispose();ui=null;reader=null;}
}
