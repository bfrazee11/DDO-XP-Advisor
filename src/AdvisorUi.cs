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
    DateTime saved=DateTime.MinValue, nextDestinationSave=DateTime.MinValue;
    List<SavedDestination> destinations=[];
    string search="",journalSearch="",areaInput="",wildernessSearch="";
    WildernessFilter wildernessFilter=WildernessFilter.All;bool wildernessCurrentArea=false;
    bool reviewAllLevels=false;
    QuestKey? selected,reviewKey;
    float editMinutes;
    int editNormal,editHard,editElite,editReaper;
    bool confirmSpot,confirmEntranceHere,lifeResetArmed,completeArmed;
    string areaCorrectionKey="";
    DestinationKind markKind=DestinationKind.QuestGiver;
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
            if(current!=null)Save();
            current=null;key=null;selected=null;reviewKey=null;nav.Stop();
            reader.SetWorldTarget(null);
            return;
        }
        var c=snap.Character;string next=Dh5Reader.IdentityKey(c);
        if(key!=next){
            Save();key=next;current=c;profile=new();dirty=false;writable=true;nav.Stop();selected=reviewKey=null;
            try{profile=store.Load(c);}
            catch(Exception ex){writable=false;message="Profile could not be loaded. Saving disabled to preserve original: "+ex.Message;}
        }
        current=c;
        if((profile.LastLevel>0&&c.Level<profile.LastLevel)||(profile.Life.HasValue&&c.Life.HasValue&&profile.Life!=c.Life)){
            profile.ResetLife();nav.Stop();selected=reviewKey=null;Changed();message="New life / level decrease detected. Current-life completion history cleared.";
        }
        if(profile.LastLevel!=c.Level){profile.LastLevel=c.Level;Changed();}
        if(c.Life.HasValue&&profile.Life!=c.Life){profile.Life=c.Life;Changed();}
        reader.SetPartyMode(profile.Settings.Party);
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
            if(!wasAccepted&&Engine.IsAccepted(live)){markKind=DestinationKind.Entrance;confirmSpot=false;message="Quest accepted. Guidance now points to its entrance.";}
        }
        nav.UpdateSaved(destinations);
        nav.ObserveArea(snap.World);
        reader.SetWorldTarget(nav.Request);
        RememberDestinations(snap.World);
        if(dirty&&(DateTime.UtcNow-saved).TotalSeconds>2)Save();
    }
    void RememberDestinations(World w){
        if(!destinationsWritable||!profile.Settings.RememberVerifiedDestinations||nav.Request is not {} req||
            !nav.MatchesWorld(w)||!Engine.Fresh(w,DateTime.UtcNow)||DateTime.UtcNow<nextDestinationSave)return;
        var updated=new List<SavedDestination>(destinations);bool changed=false;
        foreach(var pin in new[]{w.Npc,w.Entrance,w.AreaEntrance}){
            if(pin==null||Engine.IsEstimatedPin(pin)||pin.Area!=w.Area||pin.Region!=w.Region||pin.Instance!=w.Instance||!Engine.Valid(pin.Position))continue;
            string storageKey=pin.Kind==DestinationKind.AreaEntrance?Engine.AreaRouteKey(w.AreaDestination):w.QuestKey;
            var old=updated.FindIndex(d=>d.QuestKey==storageKey&&d.Kind==pin.Kind&&d.Area==w.Area&&d.Region==w.Region);
            if(old>=0&&(!updated[old].Observed||Engine.SameCoordinateFrame(w,updated[old])&&Engine.Distance(updated[old].Position,pin.Position)<5&&
                (pin.Kind!=DestinationKind.AreaEntrance||updated[old].TravelVerified||!pin.Source.Contains("verified area portal",StringComparison.Ordinal))))continue;
            var value=new SavedDestination(storageKey,pin.Kind,w.Area,w.Region,pin.Position,w.AreaName,pin.Name,true,w.LandblockRaw,w.OutdoorGrid,w.CellId,false,pin.Kind==DestinationKind.AreaEntrance&&pin.Source.Contains("verified area portal",StringComparison.Ordinal));
            if(old>=0)updated[old]=value;else updated.Add(value);changed=true;
        }
        if(!changed)return;
        nextDestinationSave=DateTime.UtcNow.AddSeconds(5);
        try{store.SaveDestinations(updated);destinations=updated;}catch(Exception e){destinationsWritable=false;message="Could not save verified destinations: "+e.Message;}
    }
    public void Render(){
        if(disposed)return;
        var snap=reader.Current;
        Observe(snap);var s=profile.Settings;
        if(nav.Active&&s.ShowArrowOverlay)ArrowOverlay(snap.World);else ResetArrows();
        if(s.ShowMini&&snap.Character!=null)Mini(snap);
        if(!plugin.WindowVisible)return;
        bool open=plugin.WindowVisible;
        if(reset){ImGui.SetNextWindowPos(new Vector2(60,80),ImGuiCond.Always);ImGui.SetNextWindowSize(new Vector2(790,620),ImGuiCond.Always);reset=false;}
        else ImGui.SetNextWindowSize(new Vector2(790,620),ImGuiCond.FirstUseEver);
        Resizable(new Vector2(380,300));
        ImGui.SetNextWindowBgAlpha(Math.Clamp(s.WindowOpacity,.2f,1f));
        ImGui.PushStyleColor(ImGuiCol.Text,s.TextColor);
        if(ImGui.Begin("DDO XP Advisor###DDOXPAdvisor",ref open,ImGuiWindowFlags.None)){
            PushScaledFont(new Vector2(790,620));
            if(snap.Character is {} c){ImGui.TextUnformatted($"{c.Name}  |  Level {c.Level}  |  {c.Server}");if(c.TierXp is long xp)ImGui.TextUnformatted($"{Engine.TierFor(c.Level)} XP: {xp:N0}");}
            else ImGui.TextUnformatted("Log in to a character.");
            if(snap.Session is {} liveSession)ImGui.TextUnformatted(liveSession.HasCounter?$"Session XP: {liveSession.CharacterXp:N0}":$"Session reported XP: {liveSession.QuestXp:N0}");
            ImGui.TextWrapped(snap.Status);
            if(message.Length>0)ImGui.TextWrapped(message);
            if(current!=null){
                if(ImGui.BeginTabBar("##XPAdvisorTabs")){
                    if(ImGui.BeginTabItem("Recommended")){Recommendations(snap);ImGui.EndTabItem();}
                    if(ImGui.BeginTabItem("Quest data")){QuestData(snap);ImGui.EndTabItem();}
                    if(ImGui.BeginTabItem("Navigation")){NavigationTab(snap);ImGui.EndTabItem();}
                    if(s.ShowWildernessTab&&ImGui.BeginTabItem("Wilderness")){Wilderness(snap);ImGui.EndTabItem();}
                    if(ImGui.BeginTabItem("Run history")){History(snap);ImGui.EndTabItem();}
                    if(ImGui.BeginTabItem("Settings")){Settings();ImGui.EndTabItem();}
                    if(ImGui.BeginTabItem("Session XP")){SessionTab(snap);ImGui.EndTabItem();}
                    ImGui.EndTabBar();
                }
            }
            ImGui.PopFont();
        }
        ImGui.End();ImGui.PopStyleColor();
        plugin.WindowVisible=open;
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
        ImGui.SetNextWindowSize(new Vector2(340,180),ImGuiCond.FirstUseEver);
        Resizable(new Vector2(190,90));
        ImGui.SetNextWindowBgAlpha(s.ShowArrowBackground?Math.Clamp(s.ArrowBackgroundOpacity,0,1):0);
        if(ImGui.Begin("Quest navigation###XPAdvisorArrowOverlay",ImGuiWindowFlags.NoCollapse)){
            PushScaledFont(new Vector2(340,180));
            ImGui.TextWrapped(req.Name);
            if(!req.AreaOnly){
                ImGui.TextDisabled(req.Accepted?"Accepted • quest entrance":nav.WantsNpc?"Before acceptance • quest giver":"Quest entrance");
                if(req.Accepted&&req.EntranceArea.Length>0)ImGui.TextWrapped("Entrance area: "+req.EntranceArea);
            }
            var scale=Scale(new Vector2(340,180));
            double now=System.Diagnostics.Stopwatch.GetTimestamp()/(double)System.Diagnostics.Stopwatch.Frequency;
            if(entrance!=null||npc!=null)area=null;
            if(area!=null)ImGui.TextWrapped("Next area: "+area.Label);
            else if(entrance==null&&npc==null&&nav.MatchesWorld(world)&&world.AreaCandidates is {Length:>0} legs)
                ImGui.TextWrapped((world.PlannedRoutes is {Length:>0}?"Next area: ":"Checking direct portal to: ")+legs[0]+(legs.Length>1?" (or via "+legs[1]+")":""));
            if(entrance==null&&npc==null&&nav.MatchesWorld(world)&&world.PlannedRoutes is {Length:>0} plans){
                string? next=area?.Label??world.AreaDestination;
                var route=plans.FirstOrDefault(p=>Engine.SameArea(p[0],next))??plans[0];
                ImGui.TextWrapped($"{route.Length} area transition(s) remaining: {string.Join(" > ",route)}");
            }
            area=SmoothArrow(world,DestinationKind.AreaEntrance,area,s,now);
            npc=SmoothArrow(world,DestinationKind.QuestGiver,npc,s,now);
            entrance=SmoothArrow(world,DestinationKind.Entrance,entrance,s,now);
            if(area!=null||npc!=null||entrance!=null)ImGui.TextDisabled(Engine.UsesCamera(world,s)?"Camera-relative direction":s.CameraRelativeArrows?"Character-relative (camera unavailable)":"Character-relative direction");
            if(area!=null)DrawArrow(area,"Area entrance",s.AreaArrowColor,scale,s.ArrowSize);
            if(npc!=null)DrawArrow(npc,"Quest giver",s.NpcArrowColor,scale,s.ArrowSize);
            if(entrance!=null)DrawArrow(entrance,"Quest entrance",s.EntranceArrowColor,scale,s.ArrowSize);
            if(area==null&&npc==null&&entrance==null)ImGui.TextWrapped(nav.Status(world,destinations,s));
            if(entrance is {Estimated:true,Distance:<=15})ImGui.TextWrapped("Approximate marker nearby. Look for the actual doorway; correct its position if needed.");
            if(req.Accepted&&(entrance==null||entrance.Distance<=25||entrance.Source.StartsWith("DDO Nexus static",StringComparison.Ordinal))&&nav.MatchesWorld(world)&&Engine.Fresh(world,DateTime.UtcNow)&&
               (req.EntranceArea.Length==0||Engine.SameArea(world.AreaName,req.EntranceArea))){
                if(ImGui.SmallButton("Correct entrance position here")){confirmEntranceHere=!confirmEntranceHere;}
                if(confirmEntranceHere){
                    ImGui.TextWrapped("Stand at the center of the actual outside quest door before confirming. This correction takes priority on this map.");
                    if(ImGui.SmallButton("Confirm entrance position")){SaveDestination(world,req,DestinationKind.Entrance);confirmEntranceHere=false;}
                    ImGui.SameLine();if(ImGui.SmallButton("Cancel"))confirmEntranceHere=false;
                }
            }
            if(entrance==null&&npc==null&&(area==null||area.Estimated)&&nav.MatchesWorld(world)&&Engine.Fresh(world,DateTime.UtcNow)&&world.AreaCandidates is {Length:>0} routes){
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
            if(ImGui.SmallButton("Stop guidance")){nav.Stop();reader.SetWorldTarget(null);confirmEntranceHere=false;areaCorrectionKey="";}
            ImGui.PopFont();
        }else ResetArrows();ImGui.End();
    }
    static void DrawArrow(ArrowBearing b,string role,Vector4 rgba,float scale,float multiplier){
        var size=Math.Clamp(43*scale*Math.Clamp(multiplier,.5f,2.5f),18,132);
        var pos=ImGui.GetCursorScreenPos();var center=pos+new Vector2(size*.5f);
        var draw=ImGui.GetWindowDrawList();uint color=ImGui.ColorConvertFloat4ToU32(rgba);
        if(b.Arrived){draw.AddCircle(center,size*.28f,color,24,Math.Max(2,size*.08f));draw.AddCircleFilled(center,size*.1f,color);}
        else if(b.Direction.LengthSquared()>.001f){
            var f=Vector2.Normalize(b.Direction);var right=new Vector2(-f.Y,f.X);
            var tip=center+f*size*.43f;var basePoint=center-f*size*.02f;
            draw.AddTriangleFilled(tip,basePoint+right*size*.28f,basePoint-right*size*.28f,color);
            draw.AddLine(center-f*size*.34f,center+f*size*.05f,color,size*.15f);
        }else{draw.AddCircle(center,size*.24f,color,24,Math.Max(2,size*.06f));}
        ImGui.Dummy(new Vector2(size,size));ImGui.SameLine();
        ImGui.BeginGroup();
        ImGui.TextColored(rgba,role);
        ImGui.TextWrapped($"{b.Label} · {(b.Arrived?(b.Estimated?"Marker reached (approx.)":"Arrived"):$"{b.Distance:0.0} units (horizontal)")}");
        if(b.Estimated||b.Source.Contains("physical quest entrance",StringComparison.OrdinalIgnoreCase)||b.Source=="Last verified location"||b.Source=="Saved destination"||b.Source=="Manually corrected entrance"||b.Source=="Manually corrected area portal"||b.Source.Contains("entrance marker estimate",StringComparison.OrdinalIgnoreCase)||b.Source.StartsWith("Mapster cache",StringComparison.Ordinal)||b.Source.StartsWith("DDO Nexus static",StringComparison.Ordinal))ImGui.TextDisabled(b.Source);
        if(!b.Estimated&&Math.Abs(b.HeightDifference)>3)ImGui.TextDisabled(b.HeightDifference>0?"Destination above":"Destination below");
        ImGui.EndGroup();
    }
    static string Rate(Result r,Options s){
        if(Engine.EffectiveSort(s)!=QuestSort.XpPerMinute&&r.AverageXpPerMinute is double avg)return $"{avg:N0}/min avg";
        return r.XpPerMinute is double rate?$"{(r.Source.StartsWith("Personal")?"":"~")}{rate:N0}/min":"unranked";
    }
    static string TimeLabel(Result r,Options s)=>r.Minutes is double m?$"{(r.Source.Contains("personal time")?"":"~")}{m:0.#}m quest + {Math.Clamp(s.TravelMinutes,0,60):0.#}m travel":"Time unknown";
    static string XpLabel(Result r,Options s)=>r.XP is double xp?$"{(r.Source.StartsWith("Personal")?"":"~")}{xp:N0} {(Engine.EffectiveGoal(s)==Goal.ReaperXP?"RXP":"XP")}":"XP unknown";
    void StartGuidance(Quest quest){nav.Start(quest,profile.Settings);nav.UpdateSaved(destinations);markKind=Engine.IsAccepted(quest)?DestinationKind.Entrance:DestinationKind.QuestGiver;reader.SetWorldTarget(nav.Request);confirmSpot=confirmEntranceHere=false;areaCorrectionKey="";}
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
        ImGui.InputText("Search quests / packs / sagas",ref search,200);
        var rows=Engine.Rank(snap,profile,false,search);
        ImGui.TextUnformatted($"{rows.Length} matching quests");
        if(s.XpGoal>0&&Engine.EffectiveGoal(s)==Goal.LevelXP){
            double sum=0;int count=0;foreach(var r in rows.Where(r=>r.XP.HasValue)){sum+=r.XP!.Value;count++;if(sum>=s.XpGoal)break;}
            ImGui.TextUnformatted(sum>=s.XpGoal?$"Manual XP goal: about {count} quests ({sum:N0} XP)":$"Manual XP goal: {sum:N0} / {s.XpGoal:N0} estimated from matching quests");
        }
        if(rows.Length==0)ImGui.TextWrapped("No quests match the filters. Open the game's journal / compendium, or clear filters.");
        if(!snap.JournalFresh)ImGui.TextWrapped("Refresh the in-game journal to update accepted/completed status. Rankings use the last reported quests.");
        ImGui.Separator();
        if(ImGui.BeginChild("##QPList",new Vector2(0,Math.Max(90,ImGui.GetWindowHeight()*.37f)))){
            foreach(var r in rows){
                ImGui.PushID(r.Quest.Key.ToString());
                string label=$"L{r.Quest.Key.Level,2}   {QuestTitle(r.Quest)}{(Engine.IsAccepted(r.Quest)?" [accepted]":"")}";
                bool clicked=ImGui.Selectable(label,selected==r.Quest.Key);
                if(clicked){
                    if(selected!=r.Quest.Key){nav.Stop();confirmSpot=false;}
                    selected=r.Quest.Key;
                    if(s.AutoNavigateSelection)StartGuidance(r.Quest);
                }
                if(ImGui.IsItemHovered()&&ImGui.BeginTooltip()){
                    ImGui.TextUnformatted($"{r.Quest.Adventure}  |  {r.Quest.Location}");
                    ImGui.TextUnformatted($"XP: {r.XP?.ToString("N0")??"?"}    minutes: {r.Minutes?.ToString("0.0")??"?"}");
                    ImGui.TextUnformatted(r.Source);if(r.RateSamples>0)ImGui.TextUnformatted($"Observed avg: {r.AverageXpPerMinute:N0} {(Engine.EffectiveGoal(s)==Goal.ReaperXP?"RXP":"XP")}/min across {r.RateSamples} matching run(s), including travel estimate.");var saga=SagaCatalog.For(r.Quest.Name,r.Quest.Key.Level);if(saga.Length>0)ImGui.TextWrapped("Saga: "+string.Join(", ",saga));ImGui.EndTooltip();
                }
                ImGui.TextWrapped("    Giver area: "+Navigation.GiverAreaLabel(r.Quest));
                if(Engine.EntranceAreaFor(r.Quest) is { Length: >0 } exterior&&!Engine.SameArea(exterior,r.Quest.Location))ImGui.TextWrapped("    Entrance area: "+exterior);
                ImGui.TextWrapped($"    {XpLabel(r,s)} | {Rate(r,s)} | {TimeLabel(r,s)}");
                ImGui.PopID();
            }
        }ImGui.EndChild();
        if(rows.FirstOrDefault(r=>r.Quest.Key==selected) is not {} item)return;
        Detail(item,s);
        if(ImGui.Button("Start 2D guidance"))StartGuidance(item.Quest);
        if(ImGui.Button("Stop guidance")){nav.Stop();reader.SetWorldTarget(null);confirmSpot=false;}
        if(nav.Active)ImGui.TextWrapped(nav.Status(snap.World,destinations));
        if(ImGui.TreeNode("Other recommended quests in this area")){
            foreach(var r in rows.Where(r=>r.Quest.Key!=item.Quest.Key&&r.Quest.Location==item.Quest.Location).Take(15))
                ImGui.TextUnformatted($"{QuestTitle(r.Quest)} · {Rate(r,s)}");
            ImGui.TreePop();
        }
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
            nav.StartArea(areaInput);reader.SetWorldTarget(nav.Request);markKind=DestinationKind.AreaEntrance;confirmSpot=false;
        }
        if(nav.Request is not {} req){ImGui.TextWrapped("Select a quest in Recommended or type a destination, e.g. Cerulean Hills.");return;}
        ImGui.TextUnformatted(req.Name);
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
        ImGui.TextWrapped("If a destination isn't loaded, stand at its entrance and save your position. Saved area portals are shared across quests.");
        if(req.AreaOnly)markKind=DestinationKind.AreaEntrance;else if(Choose("Save destination type",ref markKind))confirmSpot=false;
        ImGui.Checkbox("I am standing at the correct destination",ref confirmSpot);
        bool allowSave=markKind!=DestinationKind.AreaEntrance||!string.IsNullOrWhiteSpace(w.AreaDestination);
        if(destinationsWritable&&confirmSpot&&allowSave&&Engine.Fresh(w,DateTime.UtcNow)&&nav.MatchesWorld(w)&&ImGui.Button("Save this position")){
            SaveDestination(w,req,markKind);confirmSpot=false;
        }
        string areaKey=Engine.AreaRouteKey(w.AreaDestination);
        foreach(var d in destinations.Where(d=>d.QuestKey==req.QuestKey||d.QuestKey==areaKey).ToArray()){
            ImGui.PushID(d.Kind+"-"+d.Area+"-"+d.Region);
            ImGui.TextUnformatted($"{d.Kind} · {Navigation.DisplayArea(d.AreaName)} · map 0x{d.Area:X8}");
            ImGui.SameLine();
            if(destinationsWritable&&ImGui.SmallButton("Delete saved point")){
                var updated=destinations.Where(x=>x!=d).ToList();
                try{store.SaveDestinations(updated);destinations=updated;profile.Settings.RememberVerifiedDestinations=false;Changed();message="Point removed. Automatic remembering paused; re-enable in Settings if desired.";}catch(Exception ex){message=ex.Message;}
            }
            ImGui.PopID();
        }
    }
    void SaveDestination(World w,NavigationTarget req,DestinationKind kind){
        if(!destinationsWritable||!Engine.Fresh(w,DateTime.UtcNow)||!nav.MatchesWorld(w))return;
        if(kind==DestinationKind.AreaEntrance&&string.IsNullOrWhiteSpace(w.AreaDestination))return;
        if(kind==DestinationKind.Entrance&&req.EntranceArea.Length>0&&!Engine.SameArea(w.AreaName,req.EntranceArea)){
            message="This is not the verified exterior entrance area. Travel to "+req.EntranceArea+" before saving.";return;
        }
        string label=kind switch{DestinationKind.AreaEntrance=>w.AreaDestination,DestinationKind.QuestGiver=>req.Npc.Length>0?req.Npc:req.Name+" - quest giver",_=>req.CatalogEntrance.Length>0?req.CatalogEntrance:req.Entrance.Length>0?req.Entrance:req.Name+" - entrance"};
        string key=kind==DestinationKind.AreaEntrance?Engine.AreaRouteKey(w.AreaDestination):req.QuestKey;
        var record=new SavedDestination(key,kind,w.Area,w.Region,w.Player,w.AreaName,label,false,w.LandblockRaw,w.OutdoorGrid,w.CellId,kind is DestinationKind.Entrance or DestinationKind.AreaEntrance,kind==DestinationKind.AreaEntrance);
        var updated=destinations.Where(d=>!(d.QuestKey==record.QuestKey&&d.Kind==record.Kind&&d.Area==record.Area&&d.Region==record.Region)).Append(record).ToList();
        try{store.SaveDestinations(updated);destinations=updated;nav.UpdateSaved(destinations);message="Destination saved for future visits.";}catch(Exception ex){message="Destination save failed: "+ex.Message;}
    }
    void History(Snapshot snap){
        ImGui.TextWrapped("Completed XP reports on this life. The party mode is the mode selected when the report arrived. Refresh the journal after turn-in to update completion status.");
        foreach(var r in profile.Runs.OrderByDescending(r=>r.At).Take(150)){
            string n=snap.Quests.FirstOrDefault(q=>q.Key==r.Key)?.Name??r.Key.ToString();
            ImGui.TextUnformatted($"{r.At.ToLocalTime():g} · {n} · {r.Difficulty} {(r.Difficulty==Difficulty.Reaper?r.Skull:0)}");
            ImGui.TextUnformatted($"XP {r.TotalXp?.ToString("N0")??"?"} | RXP {r.ReaperXp?.ToString("N0")??"?"} | {r.Minutes:0.0}m | {r.Party}");
        }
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
        if(ImGui.Button("Refresh session history"))Reload();
        ImGui.SameLine();
        if(ImGui.Button("Start new XP session"))confirmSessionReset=true;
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
        if(ImGui.BeginTable("##SessionQuestRows",4)){
            ImGui.TableSetupColumn("Quest");ImGui.TableSetupColumn("Total XP");ImGui.TableSetupColumn("Time (min)");ImGui.TableSetupColumn("XP/min");
            ImGui.TableHeadersRow();
            foreach(var q in value.Quests.Reverse()){
                ImGui.TableNextRow();ImGui.TableNextColumn();
                ImGui.TextWrapped(q.Name);ImGui.TextDisabled($"{(q.Level.HasValue?$"L{q.Level} ":"")}{q.Difficulty}");
                ImGui.TableNextColumn();ImGui.TextUnformatted(q.TotalXp?.ToString("N0")??"Unknown");
                ImGui.TableNextColumn();ImGui.TextUnformatted(q.Minutes?.ToString("0.0")??"Unknown");
                ImGui.TableNextColumn();ImGui.TextUnformatted(q.XpPerMinute?.ToString("N0")??"Unknown");
            }
            ImGui.EndTable();
        }
    }
    void Settings(){
        ImGui.TextUnformatted($"{SeedData.Count} quest XP entries; {SagaCatalog.Count} saga quest-level entries; {SeedData.FreeToPlayCount} free-to-play entries.");
        if(ImGui.Button("Reload local quest XP file"))message=SeedData.LoadLocal(Path.Combine(store.Root,"quest-xp.tsv"));
        var s=profile.Settings;
        if(ImGui.Checkbox("Include all tiers in level range",ref s.AutoTier))Changed();
        if(!s.AutoTier&&Choose("Tier",ref s.Tier))Changed();
        if(ImGui.SliderInt("Quest levels below (max 2)",ref s.LevelBelow,0,2))Changed();
        if(ImGui.SliderInt("Quest levels above (max 6)",ref s.LevelAbove,0,6))Changed();
        if(ImGui.InputInt("XP still needed (manual goal; 0 = off)",ref s.XpGoal)){s.XpGoal=Math.Clamp(s.XpGoal,0,100000000);Changed();}
        if(Choose("Party mode",ref s.Party))Changed();
        if(ImGui.SliderFloat("Estimated XP bonus (%)",ref s.BonusPercent,0,300))Changed();
        if(ImGui.SliderFloat("Repeat award multiplier",ref s.RepeatFactor,0,1))Changed();
        if(ImGui.SliderFloat("Travel minutes",ref s.TravelMinutes,0,20))Changed();
        if(ImGui.SliderFloat("Solo time multiplier",ref s.SoloTimeFactor,.2f,3))Changed();
        if(ImGui.SliderFloat("Group time multiplier",ref s.GroupTimeFactor,.2f,3))Changed();
        ImGui.TextWrapped("Level window and first/repeat bonuses are user-set estimates, not the exact server XP formula. Personal recorded totals are not multiplied again.");
        if(ImGui.Checkbox("Show mini overlay",ref s.ShowMini))Changed();
        if(ImGui.SliderFloat("Window/font scale",ref s.FontScale,.7f,1.8f))Changed();
        if(ImGui.SliderFloat("Window opacity",ref s.WindowOpacity,.2f,1))Changed();
        if(ImGui.ColorEdit4("Text color",ref s.TextColor))Changed();
        if(ImGui.Checkbox("Scale contents when dragging window corners",ref s.AutoWindowScale))Changed();
        if(ImGui.Checkbox("Automatically guide to selected quest",ref s.AutoNavigateSelection))Changed();
        if(ImGui.Checkbox("Remember verified NPC and portal positions",ref s.RememberVerifiedDestinations))Changed();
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
