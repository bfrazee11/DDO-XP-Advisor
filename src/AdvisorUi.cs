using System.Numerics;
using ImGuiNET;

namespace DDO.XPAdvisor;
internal sealed class AdvisorUi : IDisposable {
    readonly Dh5Reader reader;
    readonly Store store;
    readonly SessionArchiveStore sessionArchive;
    SessionArchiveResult? sessionHistory;
    string? sessionHistoryKey;
    Guid? historyLiveId,viewedSession;
    bool confirmSessionReset;
    string sessionHistoryError="";
    readonly Navigation nav;
    readonly Plugin plugin;
    readonly ArrowSmoother[] arrowSmoothers=[new(),new(),new()];
    void ResetArrows(){foreach(var smoother in arrowSmoothers)smoother.Reset();}
    ArrowBearing? SmoothArrow(World w,DestinationKind kind,ArrowBearing? b,Options options,double now){
        // Separate per-role state. A stage/map/target/source/calibration change snaps to the new bearing.
        string scope=$"{w.QuestKey}|{w.Area}|{w.Region}|{w.Instance}|{(w.OutdoorGrid?0u:w.LandblockRaw.GetValueOrDefault())}|{(w.OutdoorGrid?(ushort)0:w.CellId.GetValueOrDefault())}|{w.Accepted}|{w.SeekNpc}|{w.AreaDestination}|{w.TargetEntranceArea}|{b?.Label}|{b?.Source}|{Engine.UsesCamera(w,options)}|{options.CameraHeadingOffset}|{options.MirrorCameraArrow}|{options.ArrowHeadingOffset}|{options.MirrorArrow}|{options.NearEntranceTrimDegrees}|{options.ArrowSmoothingMs}";
        return arrowSmoothers[(int)kind].Update(b,scope,now,options.ArrowSmoothingMs,options.SmoothArrowRotation);
    }
    Profile profile=new();
    Character? current;
    string? key;
    bool writable=true,destinationsWritable=true,dirty,reset,disposed;
    string message="";
    bool settingsOpen,guideResetConfirm,restoreProfileConfirm;
    bool historyView;
    string guideName="New guide",guideSearch="",guideText="",guideArea="",pointSearch="";
    Guid selectedGuideStep;
    string guideRouteToken="";
    DateTime lastMotionAt=DateTime.UtcNow;
    Vector3 lastMotionPosition;
    uint motionArea;
    bool stalled;
    Vector4 Accent=>profile.Settings.Theme switch{UiTheme.Emerald=>new(.26f,.84f,.57f,1),UiTheme.Violet=>new(.71f,.47f,.98f,1),UiTheme.Classic=>new(.85f,.77f,.55f,1),_=>new(.23f,.79f,.94f,1)};

    DateTime saved=DateTime.MinValue, nextDestinationSave=DateTime.MinValue;
    List<SavedDestination> destinations=[];
    string search="",journalSearch="",areaInput="",wildernessSearch="";
    WildernessFilter wildernessFilter=WildernessFilter.All;bool wildernessCurrentArea=false;
    bool reviewAllLevels=false;
    QuestKey? selected,reviewKey;
    float editMinutes;
    int editNormal,editHard,editElite,editReaper;
    bool lifeResetArmed,completeArmed;
    string areaCorrectionKey="",questCorrectionKey="",questCorrectionNotice="";
    public AdvisorUi(Dh5Reader reader,Store store,Navigation navigation,Plugin plugin,SessionArchiveStore sessionArchive){
        this.reader=reader;this.store=store;this.sessionArchive=sessionArchive;nav=navigation;this.plugin=plugin;
        message=SeedData.LoadLocal(Path.Combine(store.Root,"quest-xp.tsv"));
        try{destinations=store.LoadDestinations();}
        catch(Exception e){destinationsWritable=false;message="Destinations could not be read; writing disabled to preserve original: "+e.Message;}
    }
    void Save(){
        if(!dirty||current==null||!writable)return;
        try{store.Save(current,profile);dirty=false;saved=DateTime.UtcNow;}
        catch(Exception e){message="Save failed: "+e.Message;saved=DateTime.UtcNow;}
    }
    void Changed(){dirty=true;}
    public void ResetPosition(){reset=true;plugin.WindowVisible=true;}
    void Observe(Snapshot snap){
        if(snap.Character==null){
            questCorrectionKey=questCorrectionNotice=areaCorrectionKey="";
            if(current!=null)Save();
            current=null;key=null;selected=null;reviewKey=null;nav.Stop();
            reader.SetWorldTarget(null);
            return;
        }
        var c=snap.Character;string next=Dh5Reader.IdentityKey(c);
        if(key!=next){
            questCorrectionKey=questCorrectionNotice=areaCorrectionKey="";
            Save();key=next;current=c;profile=new();guideRouteToken="";dirty=false;writable=true;nav.Stop();selected=reviewKey=null;
            try{profile=store.Load(c);}
            catch(Exception ex){writable=false;message="Profile could not be loaded. Saving disabled to preserve original: "+ex.Message;}
        }
        current=c;
        if((profile.LastLevel>0&&c.Level<profile.LastLevel)||(profile.Life.HasValue&&c.Life.HasValue&&profile.Life!=c.Life)){
            profile.ResetLife();nav.Stop();selected=reviewKey=null;Changed();message="New life / level decrease detected. Current-life completion history cleared.";
        }
        if(profile.LifeStarted==default){profile.LifeStarted=DateTime.UtcNow;Changed();}
        if(profile.LastLevel!=c.Level){profile.LastLevel=c.Level;Changed();}
        if(c.Life.HasValue&&profile.Life!=c.Life){profile.Life=c.Life;Changed();}
        reader.SetPartyMode(profile.Settings.Party);reader.SetRefresh(profile.Settings.RefreshMs);
        reader.SetUseMapsterCache(profile.Settings.UseMapsterCache);
        while(reader.TryRun(out var tuple)){
            if(tuple.Key!=key)continue;
            var r=tuple.Run;
            if(profile.Runs.Any(x=>x.Key==r.Key&&x.Difficulty==r.Difficulty&&x.Skull==r.Skull&&x.TotalXp==r.TotalXp&&
              Math.Abs(x.Minutes-r.Minutes)<.001&&Math.Abs((x.At-r.At).TotalSeconds)<90))continue;
            profile.Runs.Add(r);
            if(profile.Runs.Count>5000)profile.Runs.RemoveRange(0,profile.Runs.Count-5000);
            Changed();message="Quest XP report saved. Reopen the journal after turning in.";
        }
        // Keep selection through journal refresh; update only the observed quest stage and labels.
        if(nav.Target is {} t&&snap.Quests.FirstOrDefault(q=>q.Key==t.Key) is {} live){
            bool wasAccepted=Engine.IsAccepted(t);
            nav.Refresh(live,profile.Settings);
            if(!wasAccepted&&Engine.IsAccepted(live)){RecalculateRoute();questCorrectionKey="";questCorrectionNotice="";message="Quest accepted. Guidance now points to its entrance.";}
        }
        ObserveGuide(snap);
        if(!nav.Active){questCorrectionKey=questCorrectionNotice=areaCorrectionKey="";}
        else if(nav.Request is {} pending&&questCorrectionKey.Length>0){
            bool validNpc=questCorrectionKey==Engine.ManualCorrectionKey(snap.World,pending,DestinationKind.QuestGiver,nav.CorrectionEntranceArea)&&
                Engine.ManualCorrectionBlockReason(snap.World,pending,DestinationKind.QuestGiver,DateTime.UtcNow,nav.CorrectionEntranceArea).Length==0;
            bool validEntrance=questCorrectionKey==Engine.ManualCorrectionKey(snap.World,pending,DestinationKind.Entrance,nav.CorrectionEntranceArea)&&
                Engine.ManualCorrectionBlockReason(snap.World,pending,DestinationKind.Entrance,DateTime.UtcNow,nav.CorrectionEntranceArea).Length==0;
            if(!validNpc&&!validEntrance)questCorrectionKey="";
        }
        nav.UpdateSaved(destinations);
        nav.ObserveArea(snap.World);
        reader.SetWorldTarget(nav.Request);
        RememberDestinations(snap.World);
        if(nav.Active&&Engine.Fresh(snap.World,DateTime.UtcNow)){
            if(motionArea!=snap.World.Area||Engine.Distance(lastMotionPosition,snap.World.Player)>3){motionArea=snap.World.Area;lastMotionPosition=snap.World.Player;lastMotionAt=DateTime.UtcNow;}
            stalled=(DateTime.UtcNow-lastMotionAt).TotalSeconds>25;
        }else{lastMotionAt=DateTime.UtcNow;stalled=false;}
        if(dirty&&(DateTime.UtcNow-saved).TotalSeconds>2)Save();
    }
    void RememberDestinations(World w){
        if(!destinationsWritable||!profile.Settings.RememberVerifiedDestinations||nav.Request is not {} req||!nav.MatchesWorld(w))return;
        var now=DateTime.UtcNow;
        var updated=new List<SavedDestination>(destinations);bool changed=false;string learned="";
        foreach(var pin in new[]{w.Npc,w.Entrance,w.AreaEntrance}){
            if(Engine.ObservedDestination(w,req,pin,now) is not {} value)continue;
            var old=updated.FindIndex(d=>d.QuestKey==value.QuestKey&&d.Kind==value.Kind&&d.Area==value.Area&&d.Region==value.Region);
            // Never replace a manual correction. New discoveries bypass the cooldown,
            // so a fast acceptance or zone transition cannot lose a fresh observation.
            if(old>=0){
                var previous=updated[old];
                if(!previous.Observed||now<nextDestinationSave)continue;
                if(Engine.SameCoordinateFrame(w,previous)&&Engine.Distance(previous.Position,value.Position)<5&&
                    previous.TransportNpc==value.TransportNpc&&previous.ObservedMapImage==value.ObservedMapImage&&
                    (previous.TravelVerified||!value.TravelVerified))continue;
                updated[old]=value;
            }else {
                updated.Add(value);
                if(value.Kind==DestinationKind.QuestGiver||!string.IsNullOrEmpty(value.TransportNpc))learned=!string.IsNullOrEmpty(value.TransportNpc)?value.TransportNpc:value.Label;
            }
            changed=true;
        }
        if(!changed)return;
        nextDestinationSave=now.AddSeconds(5);
        try{store.SaveDestinations(updated);destinations=updated;nav.UpdateSaved(destinations);if(learned.Length>0)message="NPC location saved: "+learned;}
        catch(Exception e){destinationsWritable=false;message="Could not save verified destinations: "+e.Message;}
    }
    public void Render(){
        if(disposed)return;
        var snap=reader.Current;
        Observe(snap);var s=profile.Settings;
        if(nav.Active&&s.ShowArrowOverlay&&(!s.HideArrowInQuest||snap.World.Diagnostic!="Inside the selected quest"))ArrowOverlay(snap.World);else ResetArrows();
        if(s.ShowMini&&snap.Character!=null)Mini(snap);
        if(settingsOpen&&current!=null)SettingsWindow(snap);
        if(!plugin.WindowVisible)return;
        bool open=plugin.WindowVisible;
        if(reset){ImGui.SetNextWindowPos(new Vector2(60,80),ImGuiCond.Always);ImGui.SetNextWindowSize(new Vector2(360,420),ImGuiCond.Always);reset=false;}
        else ImGui.SetNextWindowSize(new Vector2(360,420),ImGuiCond.FirstUseEver);
        Resizable(new Vector2(270,240));
        ImGui.SetNextWindowBgAlpha(Math.Clamp(s.WindowOpacity,.2f,1f));
        ImGui.PushStyleColor(ImGuiCol.Text,s.TextColor);
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive,new Vector4(Accent.X*.28f,Accent.Y*.28f,Accent.Z*.28f,1));
        ImGui.PushStyleColor(ImGuiCol.Button,new Vector4(Accent.X*.31f,Accent.Y*.31f,Accent.Z*.31f,1));
        if(ImGui.Begin("DDO XP Advisor###DDOXPAdvisorCompactGuide",ref open,ImGuiWindowFlags.None)){
            PushScaledFont(new Vector2(360,420));
            if(snap.Character is {} c)ImGui.TextColored(Accent,$"{c.Name}   •   Level {c.Level}   •   {Engine.TierFor(c.Level)}");
            else ImGui.TextUnformatted("Log in to a character.");
            if(current!=null){
                ImGui.SetNextItemWidth(Math.Max(100,ImGui.GetContentRegionAvail().X*.55f));
                if(Choose("##View",ref s.View)){Changed();if(s.View==AdvisorView.Guide)guideRouteToken="";historyView=false;}
                ImGui.SameLine();if(ImGui.SmallButton("Settings"))settingsOpen=!settingsOpen;
                if(ImGui.SmallButton(historyView?"Quests":"XP history"))historyView=!historyView;
                ImGui.SameLine();if(ImGui.SmallButton(s.ShowArrowOverlay?"Hide arrow":"Show arrow")){s.ShowArrowOverlay=!s.ShowArrowOverlay;Changed();}
                if(!historyView&&nav.Active){
                    ImGui.TextColored(Accent,nav.Request?.Name??"");
                    if((!s.ShowArrowOverlay||s.HideArrowInQuest&&snap.World.Diagnostic=="Inside the selected quest")&&nav.Request is {} correctionReq)
                        QuestCorrectionControls(snap.World,correctionReq,"main");
                    if(snap.World.AreaDestination.Length>0&&nav.MatchesWorld(snap.World))
                        ImGui.TextWrapped(RouteCatalog.Step(snap.World.AreaName,snap.World.AreaDestination,nav.Request));
                    else ImGui.TextWrapped(nav.Status(snap.World,destinations,s));
                    if(ImGui.SmallButton("Recheck route"))RecalculateRoute();
                    ImGui.SameLine();if(ImGui.SmallButton("Stop")){nav.Stop();reader.SetWorldTarget(null);}
                }
                float footer=ImGui.GetFrameHeightWithSpacing()*3.1f;
                if(ImGui.BeginChild("##AdvisorContent",new Vector2(0,Math.Max(60,ImGui.GetContentRegionAvail().Y-footer)))){
                    if(historyView)SessionTab(snap);else switch(s.View){
                        case AdvisorView.Recommended:Recommendations(snap);break;
                        case AdvisorView.Favor:FavorView(snap);break;
                        case AdvisorView.Guide:GuideView(snap);break;
                        case AdvisorView.Wilderness:WildernessNavigationView(snap);break;
                    }
                }ImGui.EndChild();
                ImGui.Separator();SessionFooter(snap);
            }
            ImGui.PopFont();
        }
        ImGui.End();ImGui.PopStyleColor(3);
        plugin.WindowVisible=open;
    }
    void RecalculateRoute(){nav.Recalculate();reader.SetWorldTarget(nav.Request);reader.RequestRouteRecheck();ResetArrows();lastMotionAt=DateTime.UtcNow;}
    void SessionFooter(Snapshot snap){
        if(snap.Session is not {} ss){ImGui.TextDisabled("Waiting for session data");return;}
        var rate=ss.XpPerMinute(DateTime.UtcNow);
        ImGui.TextColored(Accent,ss.HasCounter?$"Session XP  {ss.CharacterXp:N0}":$"Reported XP  {ss.QuestXp:N0}");
        ImGui.TextUnformatted($"XP/min  {rate?.ToString("N0")??"—"}   |   {ss.ElapsedMinutes(DateTime.UtcNow):N0} min");
        ImGui.TextUnformatted($"Reports {ss.Reports}  |  Turn-ins {ss.TurnedIn}");
    }
    void SettingsWindow(Snapshot snap){
        ImGui.SetNextWindowSize(new Vector2(670,580),ImGuiCond.FirstUseEver);Resizable(new Vector2(350,260));
        if(ImGui.Begin("XP Advisor Settings###AdvisorSettings",ref settingsOpen)){
            PushScaledFont(new Vector2(670,580));
            if(ImGui.BeginTabBar("##Settings")){
                if(ImGui.BeginTabItem("General")){Settings();ImGui.EndTabItem();}
                if(ImGui.BeginTabItem("Quest data")){QuestData(snap);ImGui.EndTabItem();}
                if(ImGui.BeginTabItem("Navigation")){NavigationTab(snap);ImGui.EndTabItem();}
                if(ImGui.BeginTabItem("Guide builder")){GuideBuilder(snap);ImGui.EndTabItem();}
                if(ImGui.BeginTabItem("Session analytics")){Analytics(snap);ImGui.EndTabItem();}
                if(ImGui.BeginTabItem("Wilderness XP")){Wilderness(snap);ImGui.EndTabItem();}
                ImGui.EndTabBar();
            }ImGui.PopFont();
        }ImGui.End();
    }
    LevelGuide? ActiveGuide=>profile.Guides.FirstOrDefault(g=>g.Id==profile.ActiveGuide);
    void SelectGuide(LevelGuide g){profile.ActiveGuide=g.Id;guideRouteToken="";Changed();}
    void GuideSelect(){
        if(ImGui.BeginCombo("Guide",ActiveGuide?.Name??"Choose a guide")){
            foreach(var g in profile.Guides)if(ImGui.Selectable(g.Name+"##"+g.Id,profile.ActiveGuide==g.Id))SelectGuide(g);
            foreach(var name in BuiltInGuides.Names)if(ImGui.Selectable("Preset: "+name+"##preset"+name)){
                var existing=profile.Guides.FirstOrDefault(g=>g.Name==name);
                if(existing==null){existing=BuiltInGuides.Create(name);profile.Guides.Add(existing);}
                SelectGuide(existing);
            }
            ImGui.EndCombo();
        }
    }
    Quest? ResolveQuest(Snapshot snap,GuideStep step)=>BuiltInGuides.Resolve(step,snap.Quests);
    void RouteGuide(Snapshot snap,bool force=false){
        var g=ActiveGuide;if(g==null)return;var progress=profile.Progress(g);
        if(progress.Index<0||progress.Index>=g.Steps.Count){if(force){nav.Stop();reader.SetWorldTarget(null);}return;}
        var step=g.Steps[progress.Index];
        string token=$"{g.Id}|{progress.Index}|{step.Id}|{progress.Phase}|{progress.Repeats}";
        if(!force&&guideRouteToken==token)return;
        if(step.Kind==GuideKind.Quest&&ResolveQuest(snap,step) is {} q){
            if(progress.Phase==GuidePhase.TurnIn){nav.StartTurnIn(q,profile.Settings);nav.UpdateSaved(destinations);reader.SetWorldTarget(nav.Request);}
            else StartGuidance(q);
        }else if(step.Kind==GuideKind.Wilderness&&WildernessNavigation.Points.FirstOrDefault(p=>p.Key==step.Target) is {} point){nav.StartWilderness(point);reader.SetWorldTarget(nav.Request);}
        else if(step.Kind==GuideKind.Waypoint&&step.Area.Length>0){if(step.MapPoint is {Valid:true} mp)nav.StartWaypoint(step.Area,step.Name,step.MapArea,mp);else nav.StartArea(step.Area);reader.SetWorldTarget(nav.Request);}
        else{nav.Stop();reader.SetWorldTarget(null);if(step.Kind==GuideKind.Quest) return;}
        questCorrectionKey=questCorrectionNotice=areaCorrectionKey="";guideRouteToken=token;RecalculateRoute();
    }
    void ObserveGuide(Snapshot snap){
        if(profile.Settings.View!=AdvisorView.Guide||!profile.Settings.AutoGuide||ActiveGuide is not {} g||snap.Character==null)return;
        var progress=profile.Progress(g);if(progress.Index<0||progress.Index>=g.Steps.Count){if(guideRouteToken.Length>0){nav.Stop();reader.SetWorldTarget(null);guideRouteToken="";}return;}
        var step=g.Steps[progress.Index];
        if(!GuideFiles.Applies(step,snap.Character,profile.Settings.Party))return; // manual navigation remains available
        if(step.Kind==GuideKind.Quest&&ResolveQuest(snap,step) is {} q){
            if(progress.Phase==GuidePhase.Accept&&Engine.IsAccepted(q)){progress.Phase=GuidePhase.Enter;Changed();}
            if(progress.Phase==GuidePhase.Enter&&profile.Runs.Any(r=>r.Key==q.Key&&r.Completed&&r.At>=progress.Since)){progress.Phase=GuidePhase.TurnIn;Changed();}
            if(progress.Phase==GuidePhase.TurnIn&&snap.JournalFresh&&q.JournalAccepted==false&&Engine.SameText(q.JournalCode,"Completed")){progress.Complete(g);Changed();}
        }
        RouteGuide(snap);
    }
    void GuideMove(Snapshot snap,LevelGuide g,int index){profile.Progress(g).Move(g,index);Changed();RouteGuide(snap,true);}
    void GuideView(Snapshot snap){
        GuideSelect();if(ImGui.Button("Edit / create guides"))settingsOpen=true;
        if(ActiveGuide is not {} g)return;
        var progress=profile.Progress(g);progress.Index=Math.Clamp(progress.Index,0,g.Steps.Count);
        ImGui.ProgressBar(g.Steps.Count==0?0:(float)progress.Done.Count/g.Steps.Count,new Vector2(-1,0),$"{(g.Steps.Count==0?0:100.0*progress.Done.Count/g.Steps.Count):0}% complete");
        if(progress.Index<g.Steps.Count){
            var step=g.Steps[progress.Index];
            ImGui.TextColored(Accent,step.Name);
            ImGui.TextWrapped(step.Kind==GuideKind.Quest?progress.Phase switch{GuidePhase.Accept=>"Accept quest from giver",GuidePhase.Enter=>"Enter and complete quest",_=>"Return to quest giver / turn in"}:step.Kind==GuideKind.Wilderness?"Optional destination • no completion required":step.Kind.ToString());
            if(step.Band.Length>0)ImGui.TextDisabled("Character level "+step.Band);
            if(step.Note.Length>0)ImGui.TextWrapped(step.Note);
            if(step.Kind==GuideKind.Quest&&ResolveQuest(snap,step)==null)ImGui.TextWrapped("Exact quest not in current journal. Refresh the in-game journal or advance manually.");
            if(step.Area.Length>0)ImGui.TextDisabled(step.Area);
            if(snap.Character is {} c&&!GuideFiles.Applies(step,c,profile.Settings.Party))ImGui.TextDisabled("Condition not met — skip or proceed manually.");
            if(step.Repeat>1){
                ImGui.TextUnformatted($"Repeat {progress.Repeats+1}/{step.Repeat}");
                if(step.Note.StartsWith("Reaper → Elite → Hard → Normal")){
                    string[] difficulties=["Reaper","Elite","Hard","Normal"];
                    ImGui.TextColored(Accent,"Planned run: "+(progress.Repeats<4?difficulties[progress.Repeats]:"Reaper"));
                }
            }
        }else ImGui.TextColored(Accent,"End of guide");
        if(ImGui.Button("Previous"))GuideMove(snap,g,Math.Max(0,progress.Index-1));
        ImGui.SameLine();if(ImGui.Button("Next / skip"))GuideMove(snap,g,progress.Index+1);
        ImGui.SameLine();if(ImGui.Button("Return to guide"))RouteGuide(snap,true);
        if(progress.Index<g.Steps.Count&&ImGui.Button("Complete step")){progress.Complete(g);Changed();RouteGuide(snap,true);}
        if(ImGui.Checkbox("Automatic quest steps",ref profile.Settings.AutoGuide))Changed();
        void StepRow(int i){
            var step=g.Steps[i];ImGui.PushID(step.Id.ToString());
            if(ImGui.Selectable($"{(i==progress.Index?"▶ ":"")}{step.Name}{(step.Optional?" (optional)":"")}",i==progress.Index))GuideMove(snap,g,i);
            if(ImGui.IsItemHovered()&&ImGui.BeginTooltip()){
                ImGui.TextWrapped(step.Note.Length>0?step.Note:step.Kind.ToString());ImGui.EndTooltip();
            }
            ImGui.PopID();
        }
        foreach(var group in g.Steps.Select((step,index)=>(step,index)).GroupBy(x=>x.step.Band)){
            if(group.Key.Length==0){foreach(var entry in group)StepRow(entry.index);continue;}
            if(ImGui.TreeNode("Level "+group.Key+" · "+group.Count()+" steps")){
                foreach(var entry in group)StepRow(entry.index);
                ImGui.TreePop();
            }
        }
    }
    void AddStep(LevelGuide guide,GuideStep step){guide.Steps.Add(step);Changed();}
    void GuideBuilder(Snapshot snap){
        GuideSelect();ImGui.InputText("Guide name",ref guideName,200);
        if(ImGui.Button("Create guide")){var g=new LevelGuide{Name=string.IsNullOrWhiteSpace(guideName)?"New guide":guideName.Trim()};profile.Guides.Add(g);SelectGuide(g);}
        ImGui.SameLine();if(ImGui.Button("Import clipboard"))try{var g=GuideFiles.Import(ImGui.GetClipboardText());profile.Guides.Add(g);SelectGuide(g);}catch(Exception e){message=e.Message;}
        if(ActiveGuide is not {} guide)return;
        if(ImGui.InputText("Rename",ref guide.Name,200))Changed();
        if(ImGui.Button("Export guide"))ImGui.SetClipboardText(GuideFiles.Export(guide));
        ImGui.SameLine();if(ImGui.Button("Duplicate")){var g=GuideFiles.Import(GuideFiles.Export(guide));g.Name+=" (copy)";profile.Guides.Add(g);SelectGuide(g);return;}
        ImGui.SameLine();if(ImGui.Button("Reset guide progress"))guideResetConfirm=!guideResetConfirm;
        if(guideResetConfirm&&ImGui.Button("Confirm reset")){profile.GuideProgresses.Remove(guide.Id);guideResetConfirm=false;guideRouteToken="";Changed();}
        var estimates=guide.Steps.Where(x=>x.Kind==GuideKind.Quest).Select(x=>(step:x,q:ResolveQuest(snap,x))).Where(x=>x.q!=null).Select(x=>(x.step,score:Engine.Score(x.q!,profile,snap.Character?.Level??x.q!.Key.Level))).ToArray();
        ImGui.TextWrapped($"{guide.Steps.Count} steps | known XP {estimates.Sum(x=>(x.score.XP??0)*x.step.Repeat):N0} | known minutes {estimates.Sum(x=>(x.score.Minutes??0)*x.step.Repeat):N0}");
        if(ImGui.TreeNode("Add quests / bulk add")){
            ImGui.InputText("Search name, area, pack, level or saga",ref guideSearch,200);
            var candidates=snap.Quests.Where(q=>!Engine.ExcludedType(q)&&(Engine.MatchesSearch(q,guideSearch)||q.Key.Level.ToString()==guideSearch||SagaCatalog.For(q.Name,q.Key.Level).Any(x=>x.Contains(guideSearch,StringComparison.OrdinalIgnoreCase)))).OrderBy(q=>q.Location).ThenBy(q=>q.Key.Level).ToArray();
            if(guideSearch.Length>0&&ImGui.Button($"Add all {candidates.Length} matches"))foreach(var q in candidates)AddStep(guide,new(){Name=q.Name,Quest=q.Key,Area=q.Location});
            if(ImGui.BeginChild("##GuideCandidates",new Vector2(0,140))){
                foreach(var q in candidates.Take(200)){ImGui.PushID(q.Key.ToString());if(ImGui.SmallButton("+"))AddStep(guide,new(){Name=q.Name,Quest=q.Key,Area=q.Location});ImGui.SameLine();ImGui.TextUnformatted($"L{q.Key.Level} {q.Name}");ImGui.PopID();}
            }ImGui.EndChild();ImGui.TreePop();
        }
        if(ImGui.TreeNode("Templates / custom steps")){
            if(ImGui.Button("Add recommended route"))foreach(var q in Engine.Rank(snap,profile).Take(15).OrderBy(q=>q.Quest.Location))AddStep(guide,new(){Name=q.Quest.Name,Quest=q.Quest.Key,Area=q.Quest.Location});
            ImGui.InputText("Step label",ref guideText,200);ImGui.InputText("Area / waypoint",ref guideArea,200);
            if(ImGui.Button("Add travel step"))AddStep(guide,new(){Kind=GuideKind.Waypoint,Name=guideText.Length>0?guideText:guideArea,Area=guideArea});
            ImGui.SameLine();if(ImGui.Button("Training reminder"))AddStep(guide,new(){Kind=GuideKind.Training,Name=guideText.Length>0?guideText:"Train next level",Area=guideArea});
            if(snap.World.MapPoint is {Valid:true} here&&Engine.Fresh(snap.World,DateTime.UtcNow)&&ImGui.Button("Save current map position"))AddStep(guide,new(){Kind=GuideKind.Waypoint,Name=guideText.Length>0?guideText:"Custom waypoint",Area=snap.World.AreaName,MapArea=snap.World.Area,MapPoint=here});
            if(ImGui.Button("Add optional note"))AddStep(guide,new(){Kind=GuideKind.Note,Name=guideText,Optional=true});
            ImGui.TreePop();
        }
        ImGui.TextDisabled("Drag a step vertically to reorder; select a step to edit.");
        for(int i=0;i<guide.Steps.Count;i++){
            var step=guide.Steps[i];ImGui.PushID(step.Id.ToString());if(ImGui.Selectable((i+1)+". "+step.Name,selectedGuideStep==step.Id))selectedGuideStep=step.Id;
            if(ImGui.IsItemActive()&&Math.Abs(ImGui.GetMouseDragDelta().Y)>ImGui.GetFrameHeightWithSpacing()){
                int to=Math.Clamp(i+Math.Sign(ImGui.GetMouseDragDelta().Y),0,guide.Steps.Count-1);
                if(to!=i){var gp=profile.Progress(guide);Guid? active=gp.Index<guide.Steps.Count?guide.Steps[gp.Index].Id:null;guide.Steps.RemoveAt(i);guide.Steps.Insert(to,step);gp.Index=active.HasValue?guide.Steps.FindIndex(x=>x.Id==active.Value):guide.Steps.Count;Changed();}
                ImGui.ResetMouseDragDelta();ImGui.PopID();break;
            }
            if(selectedGuideStep==step.Id){
                if(ImGui.InputText("Name",ref step.Name,200))Changed();
                if(ImGui.Checkbox("Optional",ref step.Optional))Changed();
                if(ImGui.SliderInt("Repeat",ref step.Repeat,1,20))Changed();
                if(ImGui.InputInt("Min level (0 = any)",ref step.MinLevel))Changed();
                if(ImGui.InputInt("Max level (0 = any)",ref step.MaxLevel))Changed();
                if(ImGui.BeginCombo("Party route",step.Party)){foreach(string mode in new[]{"Any","Solo","Group"})if(ImGui.Selectable(mode,step.Party==mode)){step.Party=mode;Changed();}ImGui.EndCombo();}
                if(ImGui.Button("Remove step")){var gp=profile.Progress(guide);gp.Done.Remove(step.Id);guide.Steps.RemoveAt(i);if(gp.Index>=i)gp.Move(guide,Math.Clamp(gp.Index-1,0,guide.Steps.Count));Changed();ImGui.PopID();break;}
            }ImGui.PopID();
        }
    }
    void FavorView(Snapshot snap){
        var s=profile.Settings;
        if(ImGui.BeginCombo("Patron",s.FavorPatron)){foreach(var name in new[]{"All"}.Concat(FavorCatalog.Patrons))if(ImGui.Selectable(name,s.FavorPatron==name)){s.FavorPatron=name;Changed();}ImGui.EndCombo();}
        if(Choose("Difficulty",ref s.Difficulty))Changed();
        if(ImGui.Checkbox("Only positive or unknown favor gains",ref s.FavorOnlyGain))Changed();
        ImGui.InputText("Search",ref search,200);
        var list=Engine.Rank(snap,profile,true,search).Select(r=>(r,f:FavorCatalog.Find(r.Quest),gain:FavorCatalog.Gain(r.Quest,s.Difficulty)))
            .Where(x=>x.f!=null&&(s.FavorPatron=="All"||x.f.Patron==s.FavorPatron)&&(!s.FavorOnlyGain||x.gain!=0)&&profile.Find(x.r.Quest.Key)?.Blacklisted!=true)
            .OrderByDescending(x=>x.gain??-1).ThenByDescending(x=>x.r.XpPerMinute??0);
        foreach(var item in list){var q=item.r.Quest;ImGui.PushID(q.Key.ToString());if(ImGui.Selectable($"{q.Name} · +{item.gain?.ToString()??"?"} favor · {item.f!.Patron}",selected==q.Key)){selected=q.Key;StartGuidance(q);}ImGui.PopID();}
        if(ImGui.TreeNode("Patron milestones (known journal favor)")){foreach(var m in FavorCatalog.Milestones(snap.Quests))ImGui.TextWrapped($"{m.Patron}: {m.Favor:N0} known{(m.Next.HasValue?$" / {m.Next:N0} next ({m.Rank})":"")}");ImGui.TreePop();}
        ImGui.TextDisabled("Favor uses the journal's current value and sourced difficulty totals.");
    }
    void WildernessNavigationView(Snapshot snap){
        ImGui.InputText("Area / objective",ref pointSearch,200);
        Choose("Activity",ref wildernessFilter);ImGui.Checkbox("Current area only",ref wildernessCurrentArea);
        if(ImGui.Button("Slayer and journal XP details"))settingsOpen=true;
        var points=WildernessNavigation.Points.Where(p=>(wildernessFilter==WildernessFilter.All||wildernessFilter==WildernessFilter.Explorers&&p.Type=="explorer"||wildernessFilter==WildernessFilter.Rares&&p.Type=="rares")&&(!wildernessCurrentArea||Engine.SameArea(snap.Character?.Area,p.BaseArea))&&(p.AreaTier+" "+p.Name).Contains(pointSearch,StringComparison.OrdinalIgnoreCase))
          .OrderByDescending(p=>Engine.SameArea(snap.Character?.Area,p.BaseArea)).ThenBy(p=>p.AreaTier).ThenBy(p=>WildernessNavigation.Pin(snap.World,p) is {} pin?Engine.Distance(snap.World.Player,pin.Position):double.MaxValue).ThenBy(p=>p.Name).ToArray();
        if(points.Length>0)ImGui.TextDisabled($"{points.Length} estimated markers · optional destinations");
        foreach(var p in points.Take(300)){ImGui.PushID(p.Key);if(ImGui.SmallButton("Go")){nav.StartWilderness(p);RecalculateRoute();}ImGui.SameLine();
            if(ActiveGuide is {} g){if(ImGui.SmallButton("+ guide"))AddStep(g,new(){Kind=GuideKind.Wilderness,Name=p.Name,Area=p.AreaTier,Target=p.Key,Optional=true});ImGui.SameLine();}
            ImGui.TextWrapped($"{p.Name} · {p.AreaTier}");if(ImGui.IsItemHovered())ImGui.SetTooltip(p.Confidence);ImGui.PopID();}
        if(points.Length>300)ImGui.TextDisabled("Search to narrow the results.");
    }
    void Analytics(Snapshot snap){
        SessionFooter(snap);if(snap.Session is not {} ss)return;
        var timed=ss.Quests.Where(q=>q.Minutes is >0).ToArray();
        ImGui.TextUnformatted($"Session length: {ss.ElapsedMinutes(DateTime.UtcNow):N1} min");
        ImGui.TextUnformatted($"XP/hour: {(ss.XpPerMinute(DateTime.UtcNow)*60)?.ToString("N0")??"—"}");
        ImGui.TextUnformatted($"Average reported XP/quest: {(ss.Reports>0?((double)ss.QuestXp/ss.Reports).ToString("N0"):"—")}");
        ImGui.TextUnformatted($"Average quest duration: {(timed.Length>0?timed.Average(x=>x.Minutes!.Value).ToString("N1"):"—")} min");
        if(ImGui.Button("Reset live session"))confirmSessionReset=!confirmSessionReset;
        if(confirmSessionReset&&ImGui.Button("Confirm session reset")){reader.RequestSessionReset();confirmSessionReset=false;}
        if(ss.HasCounter)ImGui.TextUnformatted($"Other / difference from reports: {ss.CharacterXp-ss.QuestXp:N0} XP (not wildlife-specific)");
        if(timed.OrderByDescending(x=>x.XpPerMinute??0).FirstOrDefault() is {} best)ImGui.TextWrapped($"Most efficient report: {best.Name} — {best.XpPerMinute:N0} XP/min");
        ImGui.TextUnformatted($"Quest report time: {timed.Sum(x=>x.Minutes!.Value):N1} min");
        ImGui.TextUnformatted($"Observed life duration: {(DateTime.UtcNow-profile.LifeStarted).TotalHours:N1} hours");
        if(profile.PriorLifeMinutes.Count>0)ImGui.TextUnformatted($"Previous observed life: {profile.PriorLifeMinutes[^1]/60:N1} hours");
        ImGui.TextUnformatted($"Current-life recorded runs: {profile.Runs.Count} | Prior-life runs: {profile.PastRuns.Count}");
        if(ImGui.TreeNode("Adventure pack XP (matched reports)")){foreach(var pack in ss.Quests.Select(q=>(q,match:snap.Quests.FirstOrDefault(j=>Engine.SameText(j.Name,q.Name)&&j.Key.Level==q.Level))).Where(x=>x.match!=null).GroupBy(x=>x.match!.Adventure).OrderByDescending(g=>g.Sum(x=>x.q.TotalXp??0)))ImGui.TextWrapped($"{pack.Key}: {pack.Sum(x=>x.q.TotalXp??0):N0}");ImGui.TreePop();}
        if(ImGui.TreeNode("Personal best quest times")){foreach(var row in profile.Runs.Where(r=>r.Completed&&r.Minutes>0).GroupBy(r=>r.Key).Select(g=>g.MinBy(r=>r.Minutes)!).OrderBy(r=>r.Minutes).Take(50))ImGui.TextWrapped($"{snap.Quests.FirstOrDefault(q=>q.Key==row.Key)?.Name??row.Key.ToString()} — {row.Minutes:N1} min");ImGui.TreePop();}
    }
    static bool Choose<T>(string label,ref T val) where T:struct,Enum {
        bool changed=false;if(ImGui.BeginCombo(label,val.ToString())){
            foreach(var x in Enum.GetValues<T>())if(ImGui.Selectable(x.ToString(),EqualityComparer<T>.Default.Equals(val,x))){val=x;changed=true;}
            ImGui.EndCombo();
        }return changed;
    }
    static string RankName(QuestSort sort)=>sort switch{
        QuestSort.AverageXpPerMinute=>"Average XP / minute",QuestSort.XpPerMinute=>"Estimated XP / minute",
        QuestSort.TotalXP=>"Total XP",QuestSort.LevelAscending=>"Quest level (low to high)",
        QuestSort.LevelDescending=>"Quest level (high to low)",_=>sort.ToString()};
    static bool ChooseRank(ref QuestSort sort){
        bool changed=false;
        if(ImGui.BeginCombo("Rank by",RankName(sort))){
            foreach(var value in new[]{QuestSort.AverageXpPerMinute,QuestSort.XpPerMinute,QuestSort.TotalXP,QuestSort.LevelAscending,QuestSort.LevelDescending})
                if(ImGui.Selectable(RankName(value),sort==value)){sort=value;changed=true;}
            ImGui.EndCombo();
        }
        return changed;
    }
    // Every window retains native ImGui corner resizing. Font and arrow scale follow its dimensions.
    static void Resizable(Vector2 min)=>ImGui.SetNextWindowSizeConstraints(min,new Vector2(4096,4096));
    float Scale(Vector2 reference){
        if(!profile.Settings.AutoWindowScale)return 1;
        var size=ImGui.GetWindowSize();
        return Math.Clamp(Math.Min(size.X/reference.X,size.Y/reference.Y),.65f,2.5f);
    }
    void PushScaledFont(Vector2 reference)=>ImGui.PushFont(ImGui.GetFont(),ImGui.GetFontSize()*Math.Clamp(profile.Settings.FontScale*Scale(reference),.55f,3f));
    void Mini(Snapshot snap){
        var s=profile.Settings;
        var rows=Engine.Rank(snap,profile).Take(3).ToArray();
        ImGui.SetNextWindowSize(new Vector2(380,195),ImGuiCond.FirstUseEver);
        Resizable(new Vector2(210,115));
        if(ImGui.Begin("XP Advisor · Next quests###XPAdvisorMini")){
            PushScaledFont(new Vector2(380,195));
            if(s.XpGoal>0&&Engine.EffectiveGoal(s)==Goal.LevelXP){
                double sum=0;int count=0;foreach(var r in rows.Where(r=>r.XP.HasValue)){sum+=r.XP!.Value;count++;if(sum>=s.XpGoal)break;}
                ImGui.TextUnformatted(sum>=s.XpGoal?$"Manual XP goal: about {count} quests ({sum:N0} XP)":$"Manual XP goal: {sum:N0} / {s.XpGoal:N0} estimated from ranked quests");
            }
            if(rows.Length==0)ImGui.TextWrapped("No quests match the filters. Open Advisor or refresh journal.");
            foreach(var r in rows){
                ImGui.TextWrapped($"L{r.Quest.Key.Level} {QuestTitle(r.Quest)}");
                ImGui.TextWrapped($"{XpLabel(r,s)} | {Rate(r,s)} | {TimeLabel(r,s)}");
                ImGui.TextWrapped("    Giver area: "+Navigation.GiverAreaLabel(r.Quest));
                if(Engine.EntranceAreaFor(r.Quest) is { Length: >0 } exterior&&!Engine.SameArea(exterior,r.Quest.Location))ImGui.TextWrapped("    Entrance area: "+exterior);
            }
            if(nav.Active)ImGui.TextWrapped(nav.Status(snap.World,destinations));
            if(ImGui.SmallButton("Open advisor"))plugin.WindowVisible=true;
            ImGui.PopFont();
        }ImGui.End();
    }
    void ArrowOverlay(World world){
        if(nav.Request is not {} req)return;
        var s=profile.Settings;
        var npc=nav.WantsNpc?nav.BearingFor(world,DestinationKind.QuestGiver,destinations,s):null;
        var entrance=nav.WantsEntrance?nav.BearingFor(world,DestinationKind.Entrance,destinations,s):null;
        var area=nav.BearingFor(world,DestinationKind.AreaEntrance,destinations,s);
        ImGui.SetNextWindowSize(req.AreaOnly?new Vector2(260,150):new Vector2(260,225),ImGuiCond.FirstUseEver);
        Resizable(req.AreaOnly?new Vector2(185,90):new Vector2(225,165));
        ImGui.SetNextWindowBgAlpha(s.ShowArrowBackground?Math.Clamp(s.ArrowBackgroundOpacity,0,1):0);
        if(ImGui.Begin("Quest navigation###XPAdvisorArrowOverlay",ImGuiWindowFlags.NoCollapse)){
            PushScaledFont(req.AreaOnly?new Vector2(260,150):new Vector2(260,225));
            ImGui.TextWrapped(req.Name);
            QuestCorrectionControls(world,req,"arrow");
            if(!s.ArrowOnly&&!req.AreaOnly){
                ImGui.TextDisabled(req.Accepted?"Accepted • quest entrance":nav.WantsNpc?"Before acceptance • quest giver":"Quest entrance");
                if(req.Accepted&&req.EntranceArea.Length>0)ImGui.TextWrapped("Entrance area: "+req.EntranceArea);
            }
            var scale=Scale(req.AreaOnly?new Vector2(260,150):new Vector2(260,225));
            double now=System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency;
            if(entrance!=null||npc!=null)area=null;
            if(entrance==null&&npc==null&&nav.MatchesWorld(world)&&world.AreaCandidates is {Length:>0} legs){
                string next=area?.Label??world.AreaDestination;
                if(string.IsNullOrWhiteSpace(next))next=legs[0];
                ImGui.TextWrapped(RouteCatalog.Step(world.AreaName,next,req));
                if(world.PlannedRoutes is {Length:>0} plans){
                    var route=plans.FirstOrDefault(p=>Engine.SameArea(p[0],next))??plans[0];
                    string conditions=RouteCatalog.Conditions(world.AreaName,route);
                    if(conditions.Length>0)ImGui.TextWrapped("Conditional route: "+conditions);
                    if(!s.ArrowOnly&&ImGui.TreeNode("Route / alternatives")){
                        ImGui.TextWrapped(string.Join(" → ",route));
                        foreach(var alt in plans.Where(p=>!Engine.SameArea(p[0],next)).Take(6)){
                            string note=RouteCatalog.Conditions(world.AreaName,alt);
                            ImGui.TextWrapped(RouteCatalog.Step(world.AreaName,alt[0],req)+" | "+alt.Length+" transitions"+(note.Length>0?" | "+note:""));
                        }
                        ImGui.TreePop();
                    }
                }
            }
            area=SmoothArrow(world,DestinationKind.AreaEntrance,area,s,now);
            npc=SmoothArrow(world,DestinationKind.QuestGiver,npc,s,now);
            entrance=SmoothArrow(world,DestinationKind.Entrance,entrance,s,now);
            if(!s.ArrowOnly&&(area!=null||npc!=null||entrance!=null))ImGui.TextDisabled(Engine.UsesCamera(world,s)?"Camera-relative direction":s.CameraRelativeArrows?"Character-relative (camera unavailable)":"Character-relative direction");
            if(area!=null)DrawArrow(area,area.Source.Contains("travel NPC",StringComparison.OrdinalIgnoreCase)||area.Source=="Live transport NPC"?"Travel NPC":"Area entrance",s.AreaArrowColor,scale,s.ArrowSize,s.ArrowStyle);
            if(npc!=null)DrawArrow(npc,"Quest giver",s.NpcArrowColor,scale,s.ArrowSize,s.ArrowStyle);
            if(entrance!=null)DrawArrow(entrance,nav.WildernessTarget!=null?"Wilderness waypoint":"Quest entrance",s.EntranceArrowColor,scale,s.ArrowSize,s.ArrowStyle);
            if(area==null&&npc==null&&entrance==null)ImGui.TextWrapped(nav.Status(world,destinations,s));
            if(entrance is {Estimated:true,Distance:<=15})ImGui.TextWrapped("Approximate marker nearby. Look for the actual doorway; correct its position if needed.");
            if(!s.ArrowOnly&&entrance==null&&npc==null&&(area==null||area.Estimated)&&nav.MatchesWorld(world)&&Engine.Fresh(world,DateTime.UtcNow)&&world.AreaCandidates is {Length:>0} routes){
                foreach(string next in routes){
                    string key=$"{req.QuestKey}|{world.Area}|{world.Region}|{world.Instance}|{next}";
                    ImGui.PushID(key);
                    if(ImGui.SmallButton("Save exit to "+next+" here"))areaCorrectionKey=key;
                    if(areaCorrectionKey==key){
                        ImGui.TextWrapped("Stand at the actual exit to "+next+" before confirming.");
                        if(ImGui.SmallButton("Confirm exit position")){
                            SaveDestination(world with{AreaDestination=next},req,DestinationKind.AreaEntrance);areaCorrectionKey="";
                        }
                        ImGui.SameLine();if(ImGui.SmallButton("Cancel"))areaCorrectionKey="";
                    }
                    ImGui.PopID();
                }
            }
            if(stalled&&!s.ArrowOnly)ImGui.TextDisabled("No movement detected; recalculate if the route seems stuck.");
            if(ImGui.SmallButton("Recalculate route"))RecalculateRoute();
            if(ActiveGuide!=null&&ImGui.SmallButton("Return to guide"))RouteGuide(reader.Current,true);
            ImGui.SameLine();if(ImGui.SmallButton("Stop guidance")){nav.Stop();reader.SetWorldTarget(null);questCorrectionKey=questCorrectionNotice=areaCorrectionKey="";}
            ImGui.PopFont();
        }else ResetArrows();ImGui.End();
    }
    static void DrawArrow(ArrowBearing b,string role,Vector4 rgba,float scale,float multiplier,ArrowStyle style){
        var size=Math.Clamp(43*scale*Math.Clamp(multiplier,.5f,2.5f),18,132);
        var pos=ImGui.GetCursorScreenPos();var center=pos+new Vector2(size*.5f);
        var draw=ImGui.GetWindowDrawList();uint color=ImGui.ColorConvertFloat4ToU32(rgba);
        if(b.Arrived){draw.AddCircle(center,size*.28f,color,24,Math.Max(2,size*.08f));draw.AddCircleFilled(center,size*.1f,color);}
        else if(b.Direction.LengthSquared()>.001f){
            var f=Vector2.Normalize(b.Direction);var right=new Vector2(-f.Y,f.X);
            var tip=center+f*size*.43f;var basePoint=center-f*size*.02f;
            if(style==ArrowStyle.Chevron){draw.AddLine(tip,center-f*size*.20f+right*size*.3f,color,size*.1f);draw.AddLine(tip,center-f*size*.20f-right*size*.3f,color,size*.1f);}
            else if(style==ArrowStyle.Compass){draw.AddCircle(center,size*.44f,color,32,Math.Max(1,size*.04f));draw.AddTriangleFilled(tip,center+right*size*.15f,center-right*size*.15f,color);draw.AddLine(center,center-f*size*.31f,color,size*.07f);}
            else{draw.AddTriangleFilled(tip,basePoint+right*size*.28f,basePoint-right*size*.28f,color);draw.AddLine(center-f*size*.34f,center+f*size*.05f,color,size*.15f);}
        }else{draw.AddCircle(center,size*.24f,color,24,Math.Max(2,size*.06f));}
        ImGui.Dummy(new Vector2(size,size));ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.TextColored(rgba,role);
        ImGui.TextWrapped($"{b.Label} · {(b.Arrived?(b.Estimated?"Marker reached (approx.)":"Arrived"):$"{b.Distance:0.0} units (horizontal)")}");
        if(b.Estimated||b.Source.Contains("physical quest entrance",StringComparison.OrdinalIgnoreCase)||b.Source=="Last verified location"||b.Source=="Saved destination"||b.Source=="Manually corrected entrance"||b.Source=="Manually corrected area portal"||b.Source==StaticMapCatalog.ConfirmedPortalSource||b.Source.Contains("entrance marker estimate",StringComparison.OrdinalIgnoreCase)||b.Source.StartsWith("Mapster cache",StringComparison.Ordinal)||b.Source.StartsWith("DDO Nexus static",StringComparison.Ordinal))ImGui.TextDisabled(b.Source);
        if(!b.Estimated&&Math.Abs(b.HeightDifference)>3)ImGui.TextDisabled(b.HeightDifference>0?"Destination above":"Destination below");
        ImGui.EndGroup();
    }
    static string Rate(Result r,Options s){
        if(Engine.EffectiveSort(s)!=QuestSort.XpPerMinute&&r.AverageXpPerMinute is double avg)return $"{avg:N0}/min avg";
        return r.XpPerMinute is double rate?$"{(r.Source.StartsWith("Personal")?"":"~")}{rate:N0}/min":"unranked";
    }
    static string TimeLabel(Result r,Options s)=>r.Minutes is double m?$"{(r.Source.Contains("personal time")?"":"~")}{m:0.#}m quest + {Math.Clamp(s.TravelMinutes,0,60):0.#}m travel":"Time unknown";
    static string XpLabel(Result r,Options s)=>r.XP is double xp?$"{(r.Source.StartsWith("Personal")?"":"~")}{xp:N0} {(Engine.EffectiveGoal(s)==Goal.ReaperXP?"RXP":"XP")}":"XP unknown";
    void StartGuidance(Quest quest){nav.Start(quest,profile.Settings);nav.UpdateSaved(destinations);reader.SetWorldTarget(nav.Request);questCorrectionKey=questCorrectionNotice=areaCorrectionKey="";}
    static string QuestTitle(Quest quest)=>quest.Name+" — "+Engine.PackLabel(quest);
    void SagaFilters(Options s){
        if(ImGui.Checkbox("Saga quests only",ref s.SagaOnly))Changed();
        if(s.SagaOnly&&ImGui.BeginCombo("Saga",string.IsNullOrWhiteSpace(s.SelectedSaga)?"All sagas":s.SelectedSaga)){
            if(ImGui.Selectable("All sagas",string.IsNullOrWhiteSpace(s.SelectedSaga))){s.SelectedSaga="";Changed();}
            foreach(string name in SagaCatalog.Names)if(ImGui.Selectable(name,Engine.SameText(name,s.SelectedSaga))){s.SelectedSaga=name;Changed();}
            ImGui.EndCombo();
        }
        if(ImGui.Checkbox("Free-to-play quests only",ref s.FreeToPlayOnly))Changed();
    }
    void Recommendations(Snapshot snap){
        var s=profile.Settings;
        if(ImGui.TreeNode("Quest filters")){
        if(ImGui.Checkbox("Best XP on Reaper at my level",ref s.BestReaperAtLevel))Changed();
        if(s.BestReaperAtLevel){
            ImGui.TextWrapped("Ranks character XP (not RXP), highest total first, at your current level. No difficulty access check.");
            if(ImGui.Checkbox("Match Reaper adjusted level (base + 2)",ref s.ReaperAdjustedLevel))Changed();
            if(snap.Character is {} atLevel)
                ImGui.TextUnformatted($"Base quest level: {(s.ReaperAdjustedLevel?atLevel.Level-2:atLevel.Level)} | R{s.Skull}");
        }else{
            if(Choose("Difficulty",ref s.Difficulty)){if(s.Difficulty!=Difficulty.Reaper&&s.Goal==Goal.ReaperXP)s.Goal=Goal.LevelXP;Changed();}
            if(Choose("Objective",ref s.Goal)){if(s.Goal==Goal.ReaperXP)s.Difficulty=Difficulty.Reaper;Changed();}
            if(ChooseRank(ref s.Sort))Changed();
        }
        if(Engine.EffectiveDifficulty(s)==Difficulty.Reaper&&ImGui.SliderInt("Reaper skulls",ref s.Skull,1,10))Changed();
        if(!s.BestReaperAtLevel&&snap.Character is {} c){
            if(ImGui.Checkbox("All quest levels",ref s.AllQuestLevels))Changed();
            if(!s.AllQuestLevels&&ImGui.TreeNode("Level range")){if(ImGui.SliderInt("Levels below",ref s.LevelBelow,0,40))Changed();if(ImGui.SliderInt("Levels above",ref s.LevelAbove,0,40))Changed();ImGui.TreePop();}
            var (min,max)=Engine.LevelRange(c,s);
            ImGui.TextUnformatted($"Quest level range: {min}–{max} (your level {c.Level})");
            int exact=s.ExactQuestLevel;
            if(exact!=0&&(exact<min||exact>max)){s.ExactQuestLevel=0;exact=0;Changed();}
            if(ImGui.BeginCombo("Quest level",exact==0?"All in range":exact.ToString())){
                if(ImGui.Selectable("All in range",exact==0)){s.ExactQuestLevel=0;Changed();}
                for(int level=min;level<=max;level++)if(ImGui.Selectable(level.ToString(),exact==level)){s.ExactQuestLevel=level;Changed();}
                ImGui.EndCombo();
            }
        }
        SagaFilters(s);
        if(ImGui.TreeNode("XP / time / area filters")){
            if(ImGui.InputInt("Minimum XP/min (0 = off)",ref s.MinimumXpPerMinute)){s.MinimumXpPerMinute=Math.Clamp(s.MinimumXpPerMinute,0,10000000);Changed();}
            if(ImGui.InputInt("Maximum quest + travel minutes (0 = off)",ref s.MaximumTripMinutes)){s.MaximumTripMinutes=Math.Clamp(s.MaximumTripMinutes,0,600);Changed();}
            if(ImGui.Checkbox("Only current area",ref s.OnlyCurrentArea))Changed();
            if(s.OnlyCurrentArea&&string.IsNullOrWhiteSpace(snap.Character?.Area))ImGui.TextDisabled("Current area not reported by DH5 yet.");
            if(ImGui.Checkbox("Only accepted quests",ref s.OnlyAccepted))Changed();
            if(ImGui.Button("Clear XP / time / area filters")){s.MinimumXpPerMinute=s.MaximumTripMinutes=0;s.OnlyCurrentArea=s.OnlyAccepted=false;Changed();}
            ImGui.TreePop();
        }
        if(ImGui.Checkbox("Hide completed quests",ref s.HideCompleted))Changed();
        ImGui.TreePop();}
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##QuestSearch",ref search,200);
        if(ImGui.IsItemHovered()&&ImGui.BeginTooltip()){ImGui.TextUnformatted("Search quests, packs or sagas");ImGui.EndTooltip();}
        var rows=Engine.Rank(snap,profile,false,search);
        if(s.GroupByArea)rows=rows.GroupBy(r=>r.Quest.Location).SelectMany(g=>g).ToArray();
        ImGui.TextUnformatted($"{rows.Length} matching quests");
        if(s.XpGoal>0&&Engine.EffectiveGoal(s)==Goal.LevelXP){
            double sum=0;int count=0;foreach(var r in rows.Where(r=>r.XP.HasValue)){sum+=r.XP!.Value;count++;if(sum>=s.XpGoal)break;}
            ImGui.TextUnformatted(sum>=s.XpGoal?$"Manual XP goal: about {count} quests ({sum:N0} XP)":$"Manual XP goal: {sum:N0} / {s.XpGoal:N0} estimated from matching quests");
        }
        if(rows.Length==0)ImGui.TextWrapped("No quests match the filters. Open the game's journal / compendium, or clear filters.");
        if(!snap.JournalFresh)ImGui.TextWrapped("Refresh the in-game journal to update accepted/completed status. Rankings use the last reported quests.");
        ImGui.Separator();
        if(rows.Length==0)return;
        void Entry(Result r){
            var q=r.Quest;
            ImGui.PushID(q.Key.ToString());
            string label=$"L{q.Key.Level}  {QuestTitle(q)}{(Engine.IsAccepted(q)?" • active":"")}";
            if(ImGui.TreeNode(label)){
                ImGui.TextWrapped($"{XpLabel(r,s)}  |  {Rate(r,s)}  |  {TimeLabel(r,s)}");
                ImGui.TextWrapped("Giver: "+q.Npc+" · "+Navigation.GiverAreaLabel(q));
                string exterior=Engine.EntranceAreaFor(q);
                if(exterior.Length>0)ImGui.TextWrapped("Entrance: "+exterior);
                if(ImGui.SmallButton(nav.Target?.Key==q.Key?"Recheck guidance":"Navigate")){
                    selected=q.Key;
                    if(nav.Target?.Key==q.Key)RecalculateRoute();else StartGuidance(q);
                }
                if(ImGui.TreeNode("Quest details")){Detail(r,s);ImGui.TreePop();}
                ImGui.TreePop();
            }
            ImGui.PopID();
        }
        if(s.GroupByArea){
            foreach(var group in rows.GroupBy(r=>r.Quest.Location)){
                if(ImGui.TreeNode($"{Navigation.DisplayArea(group.Key)} ({group.Count()})")){
                    foreach(var r in group)Entry(r);
                    ImGui.TreePop();
                }
            }
        }else foreach(var r in rows)Entry(r);
    }
    static void Detail(Result r,Options s){
        ImGui.TextWrapped(QuestTitle(r.Quest));
        ImGui.TextWrapped($"{r.Quest.Adventure} | Quest giver: {r.Quest.Npc} | Giver area: {Navigation.GiverAreaLabel(r.Quest)} | Enter: {NexusCatalog.PreferJournal(NexusCatalog.Find(r.Quest.Name,r.Quest.Key.Level)?.Destination??"",r.Quest.Entrance)}");
        
        if(Engine.EntranceAreaFor(r.Quest) is { Length: >0 } exterior)ImGui.TextWrapped("Entrance area: "+exterior);
        var sagas=SagaCatalog.For(r.Quest.Name,r.Quest.Key.Level);
        if(sagas.Length>0)ImGui.TextWrapped("Saga: "+string.Join(", ",sagas));
        ImGui.TextUnformatted($"XP {r.XP?.ToString("N0")??"?"} · Time {r.Minutes?.ToString("0.0")??"?"} min · {Rate(r,s)}");
        ImGui.TextWrapped(r.Source+"; travel estimate is included in XP/min.");
        if(r.RateSamples>0)ImGui.TextUnformatted($"Observed average: {r.AverageXpPerMinute:N0}/min over {r.RateSamples} matching run(s)");
        if(SeedData.Find(r.Quest.Name,r.Quest.Key.Level) is {} xp){
            static string F(int? n)=>n?.ToString("N0")??"—";
            ImGui.TextWrapped($"Base XP: Casual {F(xp.Casual)} | Normal {F(xp.Normal)} | Hard {F(xp.Hard)} | Elite {F(xp.Elite)} | Reaper {F(xp.Reaper)}");
        }
    }
    void QuestData(Snapshot snap){
        ImGui.TextWrapped("Optional personal XP and time estimates. Pack and saga labels are informational.");
        ImGui.Checkbox("All levels",ref reviewAllLevels);
        ImGui.InputText("Find quest / pack / saga",ref journalSearch,200);
        var settings=profile.Settings;var (minLevel,maxLevel)=Engine.LevelRange(current!,settings);
        var rows=snap.Quests.Where(q=>!Engine.ExcludedType(q))
          .Where(q=>reviewAllLevels||q.Key.Level>=minLevel&&q.Key.Level<=maxLevel||q.Key==reviewKey)
          .Where(q=>Engine.MatchesSearch(q,journalSearch))
          .OrderBy(q=>q.Key.Level).ThenBy(q=>q.Name).Take(5000).ToArray();
        ImGui.TextUnformatted($"{rows.Length} quests");
        if(ImGui.BeginChild("##JournalList",new Vector2(0,Math.Max(80,ImGui.GetWindowHeight()*.27f)))){
            foreach(var q in rows){
                if(ImGui.Selectable($"L{q.Key.Level} {QuestTitle(q)}###data{q.Key}",reviewKey==q.Key)){
                    reviewKey=q.Key;var o=profile.Find(q.Key);
                    editMinutes=(float)(o?.Minutes??0);editNormal=o?.NormalXp??0;editHard=o?.HardXp??0;editElite=o?.EliteXp??0;editReaper=o?.ReaperBaseXp??0;
                    completeArmed=false;
                }
            }
        }ImGui.EndChild();
        if(snap.Quests.FirstOrDefault(q=>q.Key==reviewKey&&!Engine.ExcludedType(q)) is not {} qx)return;
        ImGui.TextWrapped($"{QuestTitle(qx)} · Level {qx.Key.Level}");
        var sagas=SagaCatalog.For(qx.Name,qx.Key.Level);
        if(sagas.Length>0)ImGui.TextWrapped("Saga: "+string.Join(", ",sagas));
        ImGui.TextWrapped($"Journal: {qx.JournalStatus}");
        ImGui.TextWrapped($"Completed this life: {(Engine.IsComplete(qx,profile)?"Yes":"Not established")} | Accepted now: {(Engine.IsAccepted(qx)?"Yes":"Not established")}");
        if(ImGui.TreeNode("Completion details")){
            ImGui.TextWrapped(qx.CompletionEvidence.Length>0?qx.CompletionEvidence:"No raw journal details reported.");
            ImGui.TextWrapped($"Journal classification: {qx.Status}; recorded completions: {profile.Runs.Count(r=>r.Key==qx.Key&&r.Completed)}; manual completion: {profile.ConfirmedCompletion.Contains(qx.Key)}");
            ImGui.TreePop();
        }
        var ov=profile.Find(qx.Key)??new QuestOverride{Did=qx.Key.Did,Level=qx.Key.Level,Name=qx.Name};
        void Apply(Action<QuestOverride> a){a(profile.Edit(qx));Changed();}
        bool favourite=ov.Favourite;
        if(ImGui.Checkbox("Favourite",ref favourite))Apply(o=>o.Favourite=favourite);
        bool blacklisted=ov.Blacklisted;if(ImGui.Checkbox("Blacklist from recommendations",ref blacklisted))Apply(o=>o.Blacklisted=blacklisted);
        int rating=ov.Rating;if(ImGui.SliderInt("Personal difficulty (0 = unrated)",ref rating,0,5))Apply(o=>o.Rating=rating);
        ImGui.Checkbox("Confirm finished on this life (for repeat XP estimates)",ref completeArmed);
        if(completeArmed&&ImGui.Button("Mark completed on this life")){profile.ConfirmedCompletion.Add(qx.Key);Changed();completeArmed=false;}
        if(profile.ConfirmedCompletion.Contains(qx.Key)&&ImGui.Button("Remove manual completion")){profile.ConfirmedCompletion.Remove(qx.Key);Changed();}
        ImGui.Separator();ImGui.TextUnformatted("Optional quest-specific data (0 = unknown)");
        ImGui.InputFloat("Estimated run minutes",ref editMinutes);
        ImGui.InputInt("Normal base XP",ref editNormal);ImGui.InputInt("Hard base XP",ref editHard);
        ImGui.InputInt("Elite base XP",ref editElite);ImGui.InputInt("Reaper character XP base",ref editReaper);
        if(ImGui.Button("Save XP/time data")){
            Apply(o=>{o.Minutes=float.IsFinite(editMinutes)&&editMinutes>0&&editMinutes<=600?editMinutes:null;
                o.NormalXp=Positive(editNormal);o.HardXp=Positive(editHard);o.EliteXp=Positive(editElite);o.ReaperBaseXp=Positive(editReaper);});
            message="Quest estimate saved.";
        }
    }
    static int? Positive(int v)=>v>0&&v<=100000000?v:null;
    void Wilderness(Snapshot snap){
        ImGui.TextWrapped("Slayers, explorers and rare encounters reported by your quest journal. Separate from normal quest XP rankings.");
        Choose("Activity type",ref wildernessFilter);
        ImGui.InputText("Search name / area",ref wildernessSearch,200);
        ImGui.Checkbox("Current area only",ref wildernessCurrentArea);
        var rows=Engine.WildernessRows(snap,wildernessFilter,wildernessSearch,wildernessCurrentArea);
        var estimates=rows.Select(q=>WildernessXpCatalog.Estimate(q)).ToArray();
        long known=estimates.Sum(x=>x?.KnownRemainingXp??0);
        int unknown=estimates.Count(x=>x==null||!x.FullyKnown);
        string totalRemaining=unknown==0?known.ToString("N0"):known==0?"Unknown":$"at least {known:N0}";
        ImGui.TextUnformatted($"{rows.Length} wilderness objectives | Remaining base XP: {totalRemaining}");
        if(unknown>0)ImGui.TextWrapped($"{unknown} objectives have missing progress or XP data; total covers known awards only.");
        ImGui.TextWrapped("DDO Nexus base rewards before character bonuses. Rare XP includes first encounters and completion only, not repeat kills. Refresh your journal for current progress.");
        if(rows.Length==0)ImGui.TextWrapped("No matching wilderness records. Open or refresh the in-game journal; DH5 may not publish every objective.");
        if(ImGui.BeginChild("##WildernessList",new Vector2(0,0))){
            foreach(var q in rows){
                ImGui.PushID(q.Key.ToString());
                string progress=q.ObjectiveGoal is >0?$"{q.ObjectiveProgress?.ToString("N0")??"?"} / {q.ObjectiveGoal.Value:N0}":q.ObjectiveProgress is uint n?$"{n:N0} recorded":"Progress not reported";
                ImGui.TextWrapped($"{Engine.WildernessCategory(q)} | {q.Name}{(q.Key.Level>0?$" (L{q.Key.Level})":"")}");
                ImGui.TextDisabled("    Area: "+Navigation.DisplayArea(q.Location.Length>0?q.Location:q.Entrance));
                ImGui.TextUnformatted($"    {progress} | {q.JournalStatus}");
                if(q.ObjectiveProgress is uint count&&q.ObjectiveGoal is >0)
                    ImGui.ProgressBar(Math.Clamp((float)count/q.ObjectiveGoal.Value,0,1),new Vector2(-1,0),progress);
                if(WildernessXpCatalog.Estimate(q) is {} xp){
                    string remain=xp.FullyKnown?$"{xp.RemainingXp.GetValueOrDefault():N0}":xp.KnownRemainingXp>0?$"at least {xp.KnownRemainingXp:N0} (some awards unknown)":"Unknown";
                    ImGui.TextWrapped($"    Remaining base XP: {remain}");
                    if(xp.Needed>0)ImGui.TextWrapped(Engine.WildernessCategory(q)==WildernessKind.Slayer?
                        $"    Next milestone: {xp.NextGoal:N0} | {xp.Needed:N0} kills left | {xp.NextXp?.ToString("N0")??"Unknown"} XP":
                        $"    {xp.Needed:N0} discoveries/encounters left | next award: {xp.NextXp?.ToString("N0")??"Unknown"} XP");
                }else ImGui.TextDisabled("    Remaining XP: Unknown (no matching goal or progress data)");
                ImGui.Separator();ImGui.PopID();
            }
        }ImGui.EndChild();
    }
    void NavigationTab(Snapshot snap){
        ImGui.TextWrapped("Export includes raw journal giver and entrance names, SDK bestower metadata, and independent reference locations.");
        if(ImGui.SmallButton("Export live quest route audit")){
            if(!snap.JournalFresh||snap.Quests.Length==0)message="Open or refresh the in-game quest journal before exporting.";
            else try{
                string path=Path.Combine(store.Root,"quest-route-audit-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+".tsv");
                File.WriteAllText(path,RouteCatalog.LiveAudit(snap.Quests,destinations));
                message="Quest route audit saved to "+path;
            }catch(Exception e){message="Quest route audit export failed: "+e.Message;}
        }
        ImGui.InputText("Go to area",ref areaInput,128);
        if(ImGui.Button("Guide me to area")&&!string.IsNullOrWhiteSpace(areaInput)){
            nav.StartArea(areaInput);reader.SetWorldTarget(nav.Request);questCorrectionKey=questCorrectionNotice=areaCorrectionKey="";
        }
        if(nav.Request is not {} req){ImGui.TextWrapped("Select a quest in Recommended or type a destination, e.g. Cerulean Hills.");return;}
        ImGui.TextUnformatted(req.Name);
        QuestCorrectionControls(snap.World,req,"settings");
        if(!req.AreaOnly){
            ImGui.TextWrapped($"Quest giver: {req.Npc} | Giver area: {Navigation.DisplayArea(req.Area)} | Enter: {(req.CatalogEntrance.Length>0?req.CatalogEntrance:req.Entrance)}");
            if(req.EntranceArea.Length>0)ImGui.TextWrapped("Entrance area: "+req.EntranceArea);
            if(nav.Target is {} quest)ImGui.TextWrapped(NexusCatalog.Summary(quest));
            if(req.GiverAreas is {Length:>0} areas)ImGui.TextWrapped("Listed pickup areas: "+string.Join(" · ",areas));
        }
        var w=snap.World;
        if(!string.IsNullOrWhiteSpace(w.AreaName))ImGui.TextUnformatted("Current area: "+w.AreaName);
        if(!string.IsNullOrWhiteSpace(w.AreaDestination))ImGui.TextUnformatted("Next area: "+(nav.PinFor(w,DestinationKind.AreaEntrance,destinations)?.Name??w.AreaDestination));
        ImGui.TextWrapped(nav.Status(w,destinations));
        var s=profile.Settings;
        if(!req.AreaOnly){
            ImGui.TextWrapped(req.Accepted?"Quest accepted: entrance guidance only.":"Before acceptance: "+(s.AutoQuestStage?"automatically guide to quest giver.":"manual arrow preference."));
            if(ImGui.Checkbox("Automatically choose quest giver / entrance",ref s.AutoQuestStage))Changed();
            if(!s.AutoQuestStage&&!req.Accepted&&Choose("Before acceptance arrows",ref s.ArrowMode))Changed();
        }
        if(ImGui.Button("Stop guidance")){nav.Stop();reader.SetWorldTarget(null);return;}
        ImGui.TextWrapped("Gold: next area portal (including verified alternate routes). Green: quest giver before acceptance. Blue: quest entrance after acceptance. If journal updates are delayed, reopen the in-game quest journal. Colors are configurable.");
        foreach(var kind in req.AreaOnly?new[]{DestinationKind.AreaEntrance}:Enum.GetValues<DestinationKind>().Where(k=>k==DestinationKind.AreaEntrance||k==DestinationKind.QuestGiver&&nav.WantsNpc||k==DestinationKind.Entrance&&nav.WantsEntrance).ToArray()){
            var pin=nav.PinFor(w,kind,destinations);
            ImGui.TextWrapped($"{kind}: {(pin==null?"Not located in current area":pin.Name+" ("+pin.Source+")")}");
        }
        ImGui.Separator();
        // Area corrections remain separate from quest NPC and quest entrance controls.
        string exitKey=Engine.ManualCorrectionKey(w,req,DestinationKind.AreaEntrance,nav.CorrectionEntranceArea);
        string exitBlocked=CorrectionBlocked(w,req,DestinationKind.AreaEntrance);
        ImGui.BeginDisabled(exitBlocked.Length>0);
        if(ImGui.SmallButton("Save area exit"))areaCorrectionKey=exitKey;
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.BeginDisabled(exitBlocked.Length>0||areaCorrectionKey!=exitKey);
        if(ImGui.SmallButton("Confirm area exit")){SaveDestination(w,req,DestinationKind.AreaEntrance);areaCorrectionKey="";}
        ImGui.EndDisabled();
        if(areaCorrectionKey==exitKey){ImGui.TextWrapped("Stand at the correct exit or travel NPC.");if(ImGui.SmallButton("Cancel exit correction"))areaCorrectionKey="";}
        string areaKey=Engine.AreaRouteKey(w.AreaDestination);
        foreach(var d in destinations.Where(d=>d.QuestKey==req.QuestKey||d.QuestKey==areaKey).ToArray()){
            ImGui.PushID(d.Kind+"-"+d.Area+"-"+d.Region);
            ImGui.TextUnformatted($"{(string.IsNullOrEmpty(d.TransportNpc)?d.Kind.ToString():d.TransportNpc)} · {Navigation.DisplayArea(d.AreaName)} · map 0x{d.Area:X8}");
            ImGui.SameLine();
            if(destinationsWritable&&ImGui.SmallButton("Delete saved point")){
                var updated=destinations.Where(x=>x!=d).ToList();
                try{store.SaveDestinations(updated);destinations=updated;profile.Settings.RememberVerifiedDestinations=false;Changed();message="Point removed. Automatic remembering paused; re-enable in Settings if desired.";}catch(Exception ex){message=ex.Message;}
            }
            ImGui.PopID();
        }
    }
    string CorrectionBlocked(World w,NavigationTarget req,DestinationKind kind)=>!destinationsWritable?"Location saving is disabled.":Engine.ManualCorrectionBlockReason(w,req,kind,DateTime.UtcNow,nav.CorrectionEntranceArea);
    void QuestCorrectionControls(World w,NavigationTarget req,string scope){
        if(req.AreaOnly)return;
        ImGui.PushID("quest-corrections-"+scope);
        string npcBlocked=CorrectionBlocked(w,req,DestinationKind.QuestGiver),entranceBlocked=CorrectionBlocked(w,req,DestinationKind.Entrance);
        string npcKey=Engine.ManualCorrectionKey(w,req,DestinationKind.QuestGiver,nav.CorrectionEntranceArea);
        string entranceKey=Engine.ManualCorrectionKey(w,req,DestinationKind.Entrance,nav.CorrectionEntranceArea);
        if(questCorrectionKey.Length>0&&
            (questCorrectionKey!=npcKey&&questCorrectionKey!=entranceKey||questCorrectionKey==npcKey&&npcBlocked.Length>0||questCorrectionKey==entranceKey&&entranceBlocked.Length>0))questCorrectionKey="";
        void Row(DestinationKind kind,string key,string blocked,string saveLabel,string confirmLabel){
            float available=ImGui.GetContentRegionAvail().X;
            bool sideBySide=available>=ImGui.CalcTextSize(saveLabel).X+ImGui.CalcTextSize(confirmLabel).X+32;
            ImGui.BeginDisabled(blocked.Length>0);
            if(ImGui.SmallButton(saveLabel)){questCorrectionKey=key;questCorrectionNotice="";}
            ImGui.EndDisabled();
            if(sideBySide)ImGui.SameLine();
            ImGui.BeginDisabled(blocked.Length>0||questCorrectionKey!=key);
            if(ImGui.SmallButton(confirmLabel)){
                SaveDestination(w,req,kind);questCorrectionNotice=message;questCorrectionKey="";
            }
            ImGui.EndDisabled();
        }
        Row(DestinationKind.QuestGiver,npcKey,npcBlocked,"Save NPC","Confirm NPC");
        Row(DestinationKind.Entrance,entranceKey,entranceBlocked,"Save entrance","Confirm entrance");
        if(questCorrectionKey.Length>0){
            ImGui.TextWrapped(questCorrectionKey==npcKey?"Stand beside the actual quest giver, then confirm.":"Stand at the actual outside quest entrance, then confirm.");
            if(ImGui.SmallButton("Cancel correction"))questCorrectionKey="";
        }else if(questCorrectionNotice.Length>0)ImGui.TextWrapped(questCorrectionNotice);
        if(npcBlocked.Length>0)ImGui.TextWrapped(npcBlocked);
        if(entranceBlocked.Length>0&&entranceBlocked!=npcBlocked)ImGui.TextWrapped(entranceBlocked);
        ImGui.PopID();
    }
    void SaveDestination(World w,NavigationTarget req,DestinationKind kind){
        string blocked=CorrectionBlocked(w,req,kind);
        if(blocked.Length>0||!nav.MatchesWorld(w)){message=blocked.Length>0?blocked:"Selection changed; retry the correction.";return;}
        string label=kind switch{DestinationKind.AreaEntrance=>w.AreaDestination,DestinationKind.QuestGiver=>req.Npc.Length>0?req.Npc:req.Name+" - quest giver",_=>req.CatalogEntrance.Length>0?req.CatalogEntrance:req.Entrance.Length>0?req.Entrance:req.Name+" - entrance"};
        string key=kind==DestinationKind.AreaEntrance?Engine.AreaRouteKey(w.AreaDestination):req.QuestKey;
        var transport=kind==DestinationKind.AreaEntrance&&RouteCatalog.LiveOnly(w.AreaName,w.AreaDestination)?RouteCatalog.Link(w.AreaName,w.AreaDestination):null;
        if(transport!=null&&(Engine.SameArea(w.AreaName,"Guild Airship")||w.MapPoint is not {Valid:true}||!w.LandblockRaw.HasValue||transport.Labels.Length==0)){
            message="This travel NPC requires live navigation or a valid local map.";return;
        }
        var record=new SavedDestination(key,kind,w.Area,w.Region,w.Player,w.AreaName,label,false,w.LandblockRaw,w.OutdoorGrid,w.CellId,
            kind is DestinationKind.Entrance or DestinationKind.AreaEntrance,kind==DestinationKind.AreaEntrance&&transport==null,w.MapPoint,
            transport?.Labels[0]??"",w.MapPoint?.Image??0);
        var updated=destinations.Where(d=>!(d.QuestKey==record.QuestKey&&d.Kind==record.Kind&&d.Area==record.Area&&d.Region==record.Region)).Append(record).ToList();
        try{store.SaveDestinations(updated);destinations=updated;nav.UpdateSaved(destinations);message=kind==DestinationKind.QuestGiver?"NPC location saved.":kind==DestinationKind.Entrance?"Quest entrance saved.":"Area destination saved.";}catch(Exception ex){message="Destination save failed: "+ex.Message;}
    }
    void SessionTab(Snapshot snap){
        if(snap.Character is not {} c)return;
        var live=snap.Session;var identity=Dh5Reader.IdentityKey(c);
        void Reload(){
            try{sessionHistory=sessionArchive.Load(c);sessionHistoryError="";}
            catch(Exception ex){sessionHistoryError="History could not be loaded: "+ex.Message;}
        }
        if(sessionHistoryKey!=identity||historyLiveId!=live?.Id){
            sessionHistoryKey=identity;historyLiveId=live?.Id;viewedSession=null;confirmSessionReset=false;
            sessionHistory=null;Reload();
        }
        if(ImGui.SmallButton("Refresh"))Reload();
        ImGui.SameLine();
        if(ImGui.SmallButton("New session"))confirmSessionReset=true;
        if(confirmSessionReset){
            ImGui.TextWrapped("Archive the current session and start at zero?");
            if(ImGui.Button("Confirm new session")){reader.RequestSessionReset();viewedSession=null;confirmSessionReset=false;}
            ImGui.SameLine();if(ImGui.Button("Cancel"))confirmSessionReset=false;
        }
        if(reader.SessionStorageWarning.Length>0)ImGui.TextWrapped(reader.SessionStorageWarning);
        if(sessionHistoryError.Length>0)ImGui.TextWrapped(sessionHistoryError);
        if(sessionHistory is {Unreadable:>0})ImGui.TextWrapped($"{sessionHistory.Unreadable} unreadable session files were preserved.");
        var old=(sessionHistory?.Sessions??[]).Where(x=>x.Id!=live?.Id).ToArray();
        var selectedSession=viewedSession.HasValue?old.FirstOrDefault(x=>x.Id==viewedSession.Value):null;
        string Label(SessionSummary x)=>$"{x.Started.ToLocalTime():g} | {(x.HasCounter?x.CharacterXp:x.QuestXp):N0} XP | {x.Reports} reports";
        if(ImGui.BeginCombo("Session",selectedSession==null?"Current session":Label(selectedSession))){
            if(ImGui.Selectable("Current session",selectedSession==null))viewedSession=null;
            foreach(var x in old)if(ImGui.Selectable(Label(x)+"###session"+x.Id,viewedSession==x.Id))viewedSession=x.Id;
            ImGui.EndCombo();
        }
        var value=selectedSession??live;
        if(value==null){ImGui.TextWrapped("Waiting for character XP and quest reports.");return;}
        bool historic=selectedSession!=null;
        DateTime asOf=historic?value.EndedAt??value.UpdatedAt:DateTime.UtcNow;
        ImGui.TextUnformatted($"Started: {value.Started.ToLocalTime():g}  |  {value.ElapsedMinutes(asOf):0.0} min");
        if(historic)ImGui.TextUnformatted(value.EndedAt.HasValue?$"Ended: {value.EndedAt.Value.ToLocalTime():g}":$"Last saved: {value.UpdatedAt.ToLocalTime():g} (not closed)");
        ImGui.TextUnformatted(value.HasCounter?$"Total character XP: {value.CharacterXp:N0}":$"Reported quest XP: {value.QuestXp:N0} (character counter unavailable)");
        if(value.HasCounter&&!value.CounterAvailable)ImGui.TextWrapped("The XP counter was unavailable at the last read; total may be incomplete.");
        if(value.HasCounter)ImGui.TextUnformatted($"Quest-report XP: {value.QuestXp:N0} (separate report total, not added)");
        ImGui.TextUnformatted($"Reported Reaper XP: {value.ReaperXp:N0}  |  Completed quest reports: {value.Reports}");
        ImGui.TextUnformatted($"Session XP/min: {value.XpPerMinute(asOf)?.ToString("N0")??"Unknown"}");
        ImGui.Separator();
        if(value.Quests.Length==0){ImGui.TextWrapped("Completed quests will appear here when DH5 sends an XP report.");return;}
        if(value.Reports>value.Quests.Length)ImGui.TextWrapped("Showing the latest 1,000 quest reports; totals include earlier reports.");
        foreach(var q in value.Quests.Reverse()){
            ImGui.PushID(q.At.Ticks.ToString()+q.Name);
            if(ImGui.TreeNode($"{q.Name} · {q.TotalXp?.ToString("N0")??"?"} XP")){
                ImGui.TextWrapped($"{(q.Level.HasValue?$"L{q.Level} ":"")}{q.Difficulty}  |  {q.Minutes?.ToString("0.0")??"?"} min");
                ImGui.TextWrapped($"XP/min: {q.XpPerMinute?.ToString("N0")??"Unknown"}");
                ImGui.TextDisabled(q.At.ToLocalTime().ToString("g"));
                ImGui.TreePop();
            }
            ImGui.PopID();
        }
    }
    void Settings(){
        ImGui.TextUnformatted($"{SeedData.Count} quest XP entries; {SagaCatalog.Count} saga quest-level entries; {SeedData.FreeToPlayCount} free-to-play entries.");
        if(ImGui.Button("Reload local quest XP file"))message=SeedData.LoadLocal(Path.Combine(store.Root,"quest-xp.tsv"));
        var s=profile.Settings;
        if(ImGui.Checkbox("Include all tiers in level range",ref s.AutoTier))Changed();
        if(!s.AutoTier&&Choose("Tier",ref s.Tier))Changed();
        if(ImGui.Checkbox("All quest levels",ref s.AllQuestLevels))Changed();
        if(!s.AllQuestLevels){if(ImGui.SliderInt("Quest levels below",ref s.LevelBelow,0,40))Changed();
        if(ImGui.SliderInt("Quest levels above",ref s.LevelAbove,0,40))Changed();}
        if(ImGui.InputInt("XP still needed (manual goal; 0 = off)",ref s.XpGoal)){s.XpGoal=Math.Clamp(s.XpGoal,0,100000000);Changed();}
        if(Choose("Party mode",ref s.Party))Changed();
        if(ImGui.SliderFloat("Estimated XP bonus (%)",ref s.BonusPercent,0,300))Changed();
        if(ImGui.SliderFloat("Repeat award multiplier",ref s.RepeatFactor,0,1))Changed();
        if(ImGui.SliderFloat("Travel minutes",ref s.TravelMinutes,0,20))Changed();
        if(ImGui.SliderFloat("Solo time multiplier",ref s.SoloTimeFactor,.2f,3))Changed();
        if(ImGui.SliderFloat("Group time multiplier",ref s.GroupTimeFactor,.2f,3))Changed();
        ImGui.TextWrapped("Level window and first/repeat bonuses are user-set estimates, not the exact server XP formula. Personal recorded totals are not multiplied again.");
        if(Choose("Theme",ref s.Theme))Changed();
        if(Choose("Arrow style",ref s.ArrowStyle))Changed();
        if(ImGui.Checkbox("Group quest recommendations by area",ref s.GroupByArea))Changed();
        if(ImGui.Checkbox("Arrow-only display",ref s.ArrowOnly))Changed();
        if(ImGui.Checkbox("Hide arrow inside selected quest",ref s.HideArrowInQuest))Changed();
        if(ImGui.SliderFloat("Arrival distance",ref s.ArrivalDistance,1,30))Changed();
        if(ImGui.SliderInt("Navigation refresh (ms)",ref s.RefreshMs,80,1000))Changed();
        int nextXP=(int)Math.Clamp(s.NextLevelXpTarget,0,int.MaxValue),capXP=(int)Math.Clamp(s.LevelCapXpTarget,0,int.MaxValue);
        if(ImGui.InputInt("Next level total XP (0 = off)",ref nextXP)){s.NextLevelXpTarget=Math.Max(0,nextXP);Changed();}
        if(ImGui.InputInt("Level cap total XP (0 = off)",ref capXP)){s.LevelCapXpTarget=Math.Max(0,capXP);Changed();}
        if(ImGui.Button("Copy character profile backup"))ImGui.SetClipboardText(Store.ExportProfile(profile));
        if(ImGui.Button("Restore profile from clipboard")){restoreProfileConfirm=true;}
        if(restoreProfileConfirm){ImGui.TextWrapped("This replaces the current character's guide progress, preferences and recorded runs.");if(ImGui.Button("Confirm restore"))try{profile=Store.ImportProfile(ImGui.GetClipboardText());restoreProfileConfirm=false;Changed();Save();}catch(Exception e){message=e.Message;}ImGui.SameLine();if(ImGui.Button("Cancel restore"))restoreProfileConfirm=false;}

        if(ImGui.Checkbox("Show mini overlay",ref s.ShowMini))Changed();
        if(ImGui.SliderFloat("Window/font scale",ref s.FontScale,.7f,1.8f))Changed();
        if(ImGui.SliderFloat("Window opacity",ref s.WindowOpacity,.2f,1))Changed();
        if(ImGui.ColorEdit4("Text color",ref s.TextColor))Changed();
        if(ImGui.Checkbox("Scale contents when dragging window corners",ref s.AutoWindowScale))Changed();
        if(ImGui.Checkbox("Automatically guide to selected quest",ref s.AutoNavigateSelection))Changed();
        if(ImGui.Checkbox("Automatically save discovered NPCs and portals",ref s.RememberVerifiedDestinations))Changed();
        ImGui.TextDisabled("Guild ship transport NPCs always use live positions.");
        ImGui.TextWrapped($"NPC share files: {store.AutomaticNpcCount} automatic, {store.ManualNpcCount} manual.");
        if(ImGui.Button("Copy NPC export file paths")){
            ImGui.SetClipboardText(Path.Combine(store.Root,Store.AutomaticNpcFile)+Environment.NewLine+Path.Combine(store.Root,Store.ManualNpcFile));
            message="NPC export paths copied.";
        }
        if(destinationsWritable&&ImGui.Button("Refresh NPC share files")){
            store.RefreshNpcExports(destinations);
            message=store.NpcExportWarning.Length==0?"NPC share files refreshed.":"NPC share export warning: "+store.NpcExportWarning;
        }
        if(store.NpcExportWarning.Length>0)ImGui.TextWrapped("NPC share export warning: "+store.NpcExportWarning);
        if(ImGui.Checkbox("Use locally cached Mapster pins",ref s.UseMapsterCache))Changed();
        if(ImGui.Checkbox("Show 2D navigation overlay",ref s.ShowArrowOverlay))Changed();
        if(ImGui.Checkbox("Automatically guide to giver before acceptance and entrance after",ref s.AutoQuestStage))Changed();
        if(!s.AutoQuestStage&&Choose("Arrow mode before acceptance",ref s.ArrowMode))Changed();
        if(ImGui.Checkbox("Show Wilderness tab (slayers, explorers, rares)",ref s.ShowWildernessTab))Changed();
        if(ImGui.ColorEdit4("Quest giver arrow color",ref s.NpcArrowColor))Changed();
        if(ImGui.ColorEdit4("Quest entrance arrow color",ref s.EntranceArrowColor))Changed();
        if(ImGui.ColorEdit4("Area entrance arrow color",ref s.AreaArrowColor))Changed();
        if(ImGui.SliderFloat("Arrow size",ref s.ArrowSize,.5f,2.5f))Changed();
        if(ImGui.Checkbox("Camera-relative arrows",ref s.CameraRelativeArrows))Changed();
        ImGui.TextWrapped("Arrows point relative to your view, using your character position. If the camera is unavailable, character facing is used.");
        if(ImGui.Checkbox("Smooth arrow rotation",ref s.SmoothArrowRotation))Changed();
        if(s.SmoothArrowRotation&&ImGui.SliderFloat("Arrow smoothing (ms)",ref s.ArrowSmoothingMs,25,300))Changed();
        if(ImGui.SliderFloat("Close entrance trim (degrees; right is +)",ref s.NearEntranceTrimDegrees,-25,25))Changed();
        if(ImGui.Button("Reset entrance trim")){s.NearEntranceTrimDegrees=0;Changed();}
        ImGui.TextWrapped("If a doorway arrow points slightly left, try a small positive trim. For a misplaced marker, use Correct entrance position here at the actual door.");
        if(ImGui.Checkbox("Arrow overlay background",ref s.ShowArrowBackground))Changed();
        if(ImGui.SliderFloat("Arrow background opacity",ref s.ArrowBackgroundOpacity,0,1))Changed();
        if(s.CameraRelativeArrows){
            if(ImGui.SliderFloat("Camera calibration (degrees)",ref s.CameraHeadingOffset,-180,180))Changed();
            if(ImGui.Checkbox("Mirror camera arrows",ref s.MirrorCameraArrow))Changed();
        }else{
            if(ImGui.SliderFloat("Character calibration (degrees)",ref s.ArrowHeadingOffset,-180,180))Changed();
            if(ImGui.Checkbox("Mirror character arrows",ref s.MirrorArrow))Changed();
        }
        if(ImGui.Button("Reset arrow calibration")){
            s.ArrowHeadingOffset=s.CameraHeadingOffset=s.NearEntranceTrimDegrees=0;
            s.MirrorArrow=s.MirrorCameraArrow=false;Changed();
        }
        ImGui.SameLine();if(ImGui.Button("Reverse arrows 180 degrees")){
            if(s.CameraRelativeArrows)s.CameraHeadingOffset=s.CameraHeadingOffset>=0?s.CameraHeadingOffset-180:s.CameraHeadingOffset+180;
            else s.ArrowHeadingOffset=s.ArrowHeadingOffset>=0?s.ArrowHeadingOffset-180:s.ArrowHeadingOffset+180;
            Changed();
        }
        ImGui.TextWrapped("Camera and character calibration are independent. Reset arrow calibration to remove old offsets and entrance trim. Window size and content scale follow the corner grip.");
        ImGui.Separator();
        ImGui.Checkbox("Confirm current-life reset (clears runs/manual completions)",ref lifeResetArmed);
        if(lifeResetArmed&&ImGui.Button("Reset life history")){profile.ResetLife();lifeResetArmed=false;Changed();nav.Stop();message="Current-life history reset; reopen game journal.";}
        if(ImGui.Button("Save now")){Changed();Save();}
        ImGui.TextWrapped(store.Root);
    }
    public void Dispose(){if(disposed)return;Save();disposed=true;nav.Stop();reader.SetWorldTarget(null);}
}
