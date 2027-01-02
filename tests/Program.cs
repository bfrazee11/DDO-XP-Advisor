using System.Numerics;
using DDO.XPAdvisor;
int tests=0;
void Check(bool b,string message){if(!b)throw new Exception("FAIL: "+message);tests++;Console.WriteLine("PASS: "+message);}
Quest Make(uint did,int level=10,Completion status=Completion.NotCompleted,bool meta=true)=>
    new(new(did,level),"Quest "+did,"Arc","NPC","Town","Entrance",status,status.ToString(),meta,1000,10,false,[]);
var c=new Character("Test",123,"Test",12,0);
var p=new Profile();
p.Settings.Difficulty=Difficulty.Normal;p.Settings.TravelMinutes=2;
var first=Make(100001);var second=Make(100002,11);var third=Make(100003,12);
Quest[] chain=[first,second,third];
Snapshot Snap(Quest[] q,bool fresh=true)=>new(c,q,fresh,"Test",World.Empty,DateTime.UtcNow);
// Previous versions gated quest chains, account ownership, metadata, and stale journals.
// The simplified list explicitly includes all reported normal quests regardless of these statuses.
Check(Engine.Rank(Snap(chain),p).Length==3,"All reported chain quests rank without prerequisite checks");
Check(Engine.Rank(Snap([second,third]),p).Length==2,"Missing previous quest does not block later quest");
Check(Engine.Rank(Snap(chain,false),p).Length==3,"Stale journal does not hide XP rankings");
var unknown=Make(100005,meta:false,status:Completion.Unknown);
var paid=Make(100006,12) with{Name="Death House",JournalStatus="Adventure Pack Required"};
Check(Engine.Rank(Snap([paid,unknown]),p).Length==2,"Unavailable journal status and absent metadata do not block ranking");
first=first with{Status=Completion.Completed};chain=[first,second,third];
p.Settings.HideCompleted=true;
Check(Engine.Rank(Snap(chain),p).Length==2,"Optional hide-completed filter only hides the completed quest");
p.Settings.HideCompleted=false;
Check(Engine.Rank(Snap(chain),p).Length==3,"Disabling hide-completed shows completed quests");
p.Runs.Add(new(DateTime.UtcNow,second.Key,Difficulty.Normal,0,PartyMode.Solo,1000,2400,0,6,true));
// Regression: default/ambiguous Solo (0) must never hide unfinished rows.
Check(Engine.ClassifyJournalCompletion("Invalid","Not Completed","Solo",0)==Completion.NotCompleted,"SDK zero/Solo plus incomplete status is not completed");
Check(Engine.ClassifyJournalCompletion("Invalid","Available","Solo",null)==Completion.NotCompleted,"Zero/Solo and missing favor do not hide available quests");
Check(Engine.ClassifyJournalCompletion(null,null,"Solo",null)==Completion.Unknown,"Ambiguous zero/Solo without journal or favor stays unknown");
Check(Engine.ClassifyJournalCompletion("Underway","Accepted","Solo",0)==Completion.Active,"Accepted but never completed quest remains active");
Check(Engine.ClassifyJournalCompletion("Completed","Completed","Solo",0)==Completion.Completed,"Explicit solo completion still counts");
Check(Engine.ClassifyJournalCompletion("Invalid","Available","Solo",2)==Completion.Completed,"Positive earned favor independently establishes solo completion");
Check(Engine.ClassifyJournalCompletion("Invalid","Available","Normal",0)==Completion.Completed,"Nonzero known completed difficulty independently establishes completion");
Check(Engine.ClassifyJournalCompletion("Underway","Accepted","Elite",6)==Completion.Completed&&Engine.JournalAcceptance("Underway","Accepted")==true,"Prior completion and active reacceptance remain independent");
Check(Engine.ClassifyJournalCompletion("Invalid","Available","Invalid",0)==Completion.NotCompleted,"Invalid difficulty sentinel is not a completion");
Check(Engine.IsComplete(second,p),"Recorded completion report counts even before latest journal refresh");
var unfinished=Make(100007,12) with{Status=Engine.ClassifyJournalCompletion("Invalid","Not Completed","Solo",0),JournalAccepted=false};
var finished=Make(100008,12) with{Status=Engine.ClassifyJournalCompletion("Completed","Completed","Normal",0),JournalAccepted=false};
var reaccepted=Make(100009,12) with{Status=Engine.ClassifyJournalCompletion("Underway","Accepted","Normal",0),JournalAccepted=true};
var acceptedFirst=Make(100010,12) with{Status=Engine.ClassifyJournalCompletion("Underway","Accepted","Solo",0),JournalAccepted=true};
var filterRegression=new Profile{Settings=new Options{HideCompleted=true}};
var completionRows=Engine.Rank(Snap([unfinished,finished,reaccepted,acceptedFirst,unknown]),filterRegression);
Check(completionRows.Select(x=>x.Quest.Key).ToHashSet().SetEquals(new[]{unfinished.Key,reaccepted.Key,acceptedFirst.Key,unknown.Key}),"Hide completed preserves unfinished, unknown, accepted-first and reaccepted quests only");
filterRegression.Settings.HideCompleted=false;
Check(Engine.Rank(Snap([unfinished,finished,reaccepted,acceptedFirst,unknown]),filterRegression).Length==5,"Turning off hide completed restores all completion states");
var scored=Engine.Score(second,p,12);
Check(Math.Abs(scored.XpPerMinute!.Value-300)<.001,"Actual award / (run + travel) ranked correctly");
p.Settings.BonusPercent=100;
Check(Engine.Score(second,p,12).XP==2400,"Do not reapply bonuses to observed total");
p.ConfirmedCompletion.Add(second.Key);p.ResetLife();
Check(!p.ConfirmedCompletion.Contains(second.Key)&&p.Runs.Count==0&&p.PastRuns.Count==1,"New life clears current-life completion and retains timing samples");
Check(Engine.Score(second,p,12).Minutes==6,"Past life timing retained");
Check(!Engine.IsComplete(second,p),"Prior-life run does not count as current completion");
Check(Engine.Score(second,p,12).XP==2000,"Past life award not reused");
var raid=Make(110000) with{IsRaid=true};
var slayer=Make(110001) with{IsSlayer=true};
p.Settings.Party=PartyMode.Group;
Check(Engine.Rank(Snap([raid,slayer]),p,true).Length==0,"Raids and slayers stay excluded from normal rankings");
p.Settings.Party=PartyMode.Solo;
var rankProfile=new Profile();rankProfile.Settings.Difficulty=Difficulty.Normal;
var quick=Make(120005,12) with{BaseXp=1000,Minutes=2};
var high=Make(120006,12) with{BaseXp=3000,Minutes=20};
Check(Engine.Rank(Snap([high,quick]),rankProfile)[0].Quest.Key==quick.Key,"XP per minute sort prioritizes efficient quest");
rankProfile.Settings.Sort=QuestSort.TotalXP;
Check(Engine.Rank(Snap([high,quick]),rankProfile)[0].Quest.Key==high.Key,"Total XP sort prioritizes highest award");
Check(SeedData.Count==808,"Catalog includes 808 non-raid quest-level entries");
Check(SeedData.IsRaid("Caught in the Web",24),"Catalog raid fallback matches exact name and level");
var death=SeedData.Find("Death House",10);
Check(death is not null&&death.Casual==1564&&death.Normal==2608&&death.Hard==2740&&death.Elite==2872&&death.Reaper==null,"Nexus difficulty facts are not fabricated Reaper XP");
Check(Engine.PortalAreaName("Entrance to the Cerulean Hills","Cerulean Hills")&&!Engine.PortalAreaName("Cerulean Hills Merchant","Cerulean Hills"),"Direct named area portal matched without substring guesses");
var now=DateTime.UtcNow;
var npc=new Pin(1,2,8,new(0,10,0),"NPC",DestinationKind.QuestGiver,"Live");
var entrance=new Pin(1,2,8,new(10,0,0),"Door",DestinationKind.Entrance,"Live");
var w=new World(1,2,8,true,Vector3.Zero,Vector2.UnitY,"Town",second.Key.ToString(),npc,entrance,now);
var saved=new SavedDestination(second.Key.ToString(),DestinationKind.Entrance,1,2,new(5,6,0),"Town","Saved entrance");
Check(Engine.SameArea("The Harbor","harbor")&&!Engine.SameArea("Harbor","Marketplace"),"Area match is normalized exact, not a substring");
Check(Engine.ResolvePin(w,w.QuestKey,DestinationKind.QuestGiver,[],now)==npc,"Live same-map NPC found");
Check(Engine.ResolvePin(w,w.QuestKey,DestinationKind.Entrance,[saved],now)==entrance,"Live entrance preferred over saved position");
Check(Engine.ResolvePin(w with{Entrance=null},w.QuestKey,DestinationKind.Entrance,[saved],now)?.Position==saved.Position,"Saved entrance works on matching map");
Check(Engine.ResolvePin(w with{Area=99},w.QuestKey,DestinationKind.Entrance,[saved],now)==null,"Wrong map hides live and saved entrance");
Check(Engine.ResolvePin(w with{Region=99},w.QuestKey,DestinationKind.Entrance,[saved],now)==null,"Wrong region hides destination");
Check(Engine.ResolvePin(w with{Instance=99},w.QuestKey,DestinationKind.QuestGiver,[],now)==null,"Wrong instance hides live NPC");
Check(Engine.ResolvePin(w,w.QuestKey+"other",DestinationKind.QuestGiver,[],now)==null,"Wrong quest hides stale selection");
Check(Engine.ResolvePin(w with{At=now.AddSeconds(-3)},w.QuestKey,DestinationKind.QuestGiver,[],now)==null,"Stale world hides arrow");
Check(Engine.ResolvePin(w with{Entrance=null},w.QuestKey,DestinationKind.QuestGiver,[saved],now)==npc,"NPC and entrance independently resolved");
Check(Engine.ResolvePin(w with{Entrance=null},w.QuestKey,DestinationKind.Entrance,[saved,saved],now)==null,"Ambiguous saved destinations hidden");
Check(Engine.Bearing(w,npc,0,false)!.Direction.Y<-.99f,"NPC ahead displays up");
Check(Engine.Bearing(w,entrance,0,false)!.Direction.X>.99f,"Entrance to right displays right");
Check(Engine.Bearing(w,entrance,0,true)!.Direction.X<-.99f,"Mirror calibration reverses left/right");
Check(Engine.Bearing(w,npc,180,false)!.Direction.Y>.99f,"180 degree offset reverses direction");
Check(Engine.Bearing(w with{Forward=null},npc,0,false)==null,"Missing heading hides arrow");
Check(Engine.Bearing(w,npc with{Position=new(0,1,0)},0,false)!.Arrived,"Arrival threshold works");
Check(Engine.Bearing(w,npc with{Position=new(0,0,8)},0,false)!.HeightDifference==8,"Vertical separation is reported");
Check(Engine.ForwardFromRotation(Quaternion.Identity)==-Vector2.UnitY,"Corrected SDK identity rotation faces -Y");
Check(Engine.ForwardFromRotation(default)==null,"Invalid rotation is rejected");
// 0.1.12: camera orientation can differ from the facing of the player.
var cameraWorld=w with{CameraForward=Engine.CameraDirection(new(-10,0,6),new(10,0,0))};
var cameraOptions=new Options();
Check(cameraOptions.CameraRelativeArrows&&Engine.GuidanceBearing(cameraWorld,entrance,cameraOptions)!.Direction.Y<-.99f,"Camera faces east: east entrance points up instead of right");
Check(Engine.GuidanceBearing(cameraWorld,npc,cameraOptions)!.Direction.X<-.99f,"Camera faces east: north NPC points left");
cameraOptions.ArrowHeadingOffset=180;cameraOptions.MirrorArrow=true;
Check(Engine.GuidanceBearing(cameraWorld,entrance,cameraOptions)!.Direction.Y<-.99f,"Character calibration does not affect camera mode");
cameraOptions.CameraHeadingOffset=180;
Check(Engine.GuidanceBearing(cameraWorld,entrance,cameraOptions)!.Direction.Y>.99f,"Camera calibration independently rotates arrow");
cameraOptions.CameraRelativeArrows=false;cameraOptions.ArrowHeadingOffset=0;cameraOptions.MirrorArrow=false;
Check(Engine.GuidanceBearing(cameraWorld,entrance,cameraOptions)!.Direction.X>.99f,"Character-relative option preserves original bearing");
cameraOptions.CameraRelativeArrows=true;
Check(Engine.GuidanceBearing(cameraWorld with{CameraForward=null},entrance,cameraOptions)!.Direction.X>.99f,"Invalid camera falls back to character heading and calibration");
Check(Engine.GuidanceBearing(cameraWorld with{Forward=null},entrance,new Options())!.Direction.Y<-.99f,"Camera bearing works without character heading");
Check(Engine.CameraDirection(Vector3.Zero,new(0,0,10))==null&&Engine.CameraDirection(new(float.NaN,0,0),Vector3.One)==null,"Vertical or invalid camera does not generate a false heading");
Check(Engine.Bearing(w,entrance with{Position=new(0,2,8)},0,false) is {Distance:2,Arrived:false},"Horizontal range independent of height; vertically separated door does not report arrival");
Check(Engine.Bearing(w,entrance with{Position=new(0,2,8),Source="Live entrance marker estimate"},0,false) is {Estimated:true,Arrived:true},"Estimated marker reached is distinct from verified doorway arrival");
Check(!Engine.PhysicalEntranceEvidence(true,true,true)&&Engine.PhysicalEntranceEvidence(false,true,false)&&Engine.PhysicalEntranceEvidence(false,false,true)&&!Engine.PhysicalEntranceEvidence(false,false,false),"Quest note never masquerades as a physical entrance");

// 0.1.10 -- render-only, shortest-arc bearings and close doorway correction.
Vector2 Direction(float degrees)=>new(MathF.Cos(degrees*MathF.PI/180),MathF.Sin(degrees*MathF.PI/180));
float Deg(Vector2 direction)=>MathF.Atan2(direction.Y,direction.X)*180/MathF.PI;
ArrowBearing B(float degrees)=>new(Direction(degrees),10,false,0,"Door","Test");
var smoothing=new ArrowSmoother();
Check(Math.Abs(Deg(smoothing.Update(B(0),"one",0,120)!.Direction))<.01,"Initial bearing appears immediately");
smoothing.Update(B(25),"one",.01,120);
Check(Math.Abs(Deg(smoothing.Update(B(25),"one",.07,120)!.Direction)-12.5)<.05,"25-degree change passes through intermediate angles");
Check(Math.Abs(Deg(smoothing.Update(B(25),"one",.14,120)!.Direction)-25)<.05,"Smoothed arrow converges to exact target without overshoot");
smoothing.Reset();smoothing.Update(B(179),"wrap",1,120);smoothing.Update(B(-179),"wrap",1.01,120);
Check(Math.Abs(Math.Abs(Deg(smoothing.Update(B(-179),"wrap",1.07,120)!.Direction))-180)<.05,"Smoothing crosses 180-degree boundary by shortest arc");
Check(Math.Abs(Deg(smoothing.Update(B(70),"changed quest",1.08,120)!.Direction)-70)<.05,"Target change does not inherit old bearing");
Check(smoothing.Update(null,"changed quest",1.09,120)==null,"Missing bearing immediately clears smoothed state");
Check(Math.Abs(Deg(smoothing.Update(B(-40),"changed quest",1.10,120)!.Direction)+40)<.05,"Reacquired bearing snaps correctly");
Check(Math.Abs(Deg(smoothing.Update(B(0),"changed quest",1.11,120,false)!.Direction))<.05,"Disabling smoothing uses raw bearing");
Check(smoothing.Update(B(75) with{Arrived=true},"arrived",1.12,120)!.Arrived,"Arrival is never delayed by smoothing");
var up=new Vector2(0,-1);
Check(Engine.TrimEntranceDirection(up,5,10).X>.17f&&Engine.TrimEntranceDirection(up,5,-10).X<-.17f,"Positive entrance trim rotates clockwise on screen");
Check(Engine.TrimEntranceDirection(up,30,10)==up&&Engine.TrimEntranceDirection(up,5,0)==up,"Far navigation and default trim retain exact heading");
Check(Engine.TrimEntranceDirection(up,17.5,10).X>0&&Engine.TrimEntranceDirection(up,17.5,10).X<.10f,"Close trim fades in gradually");
var corrected=saved with{PreferManual=true};
Check(Engine.ResolvePin(w,w.QuestKey,DestinationKind.Entrance,[corrected],now)?.Source=="Manually corrected entrance","Explicit manual doorway correction outranks loaded portal");
Check(Engine.ResolvePin(w with{Area=20},w.QuestKey,DestinationKind.Entrance,[corrected],now)==null,"Manual correction stays on exact map");
var marker=entrance with{Source="Live entrance marker estimate"};
Check(Engine.IsEstimatedPin(marker)&&Engine.ShouldRefineEntrance(marker,Vector3.Zero,false,null),"Nearby map-note estimate triggers physical portal refinement");
Check(!Engine.ShouldRefineEntrance(marker with{Position=new(100,0,0)},Vector3.Zero,false,null),"Distant marker does not trigger expensive refinement");
Check(Engine.ShouldRefineEntrance(null,Vector3.Zero,true,new Vector3(10,0,0))&&!Engine.ShouldRefineEntrance(null,Vector3.Zero,true,new Vector3(100,0,0)),"Static map entrance is refined only near doorway");
Check(Engine.PhysicalEntranceConfidence(80,true)>Engine.PhysicalEntranceConfidence(100,false),"Verified physical portal outranks map marker");
var areaPin=new Pin(1,2,8,new(5,10,0),"Cerulean Hills",DestinationKind.AreaEntrance,"Loaded area portal");
var areaWorld=w with{AreaEntrance=areaPin,AreaDestination="Cerulean Hills",AreaName="Harbor"};
var areaSaved=new SavedDestination(Engine.AreaRouteKey("Cerulean Hills"),DestinationKind.AreaEntrance,1,2,new(5,10,0),"Harbor","Cerulean Hills");
Check(Engine.ResolvePin(areaWorld,w.QuestKey,DestinationKind.AreaEntrance,[],now)==areaPin,"Live Harbor connection to Cerulean Hills selected");
Check(Engine.ResolvePin(areaWorld with{AreaEntrance=null},w.QuestKey,DestinationKind.AreaEntrance,[areaSaved],now)?.Name=="Cerulean Hills","Saved area portal reused across quests");
Check(Engine.ResolvePin(areaWorld with{AreaName="The Cerulean Hills"},w.QuestKey,DestinationKind.AreaEntrance,[areaSaved],now)==null,"Area arrow stops at destination");
Check(Engine.ResolvePin(areaWorld with{Area=99},w.QuestKey,DestinationKind.AreaEntrance,[areaSaved],now)==null,"Area portal never used on different map");
// 0.1.4: journal-aware navigation, measured efficiency, level range and wilderness separation.
var navigation=new Navigation();var auto=new Options();
var before=Make(130001,4) with{Location="Gatekeepers' Grove",Entrance="Cerulean Hills",JournalAccepted=false};
var after=before with{Status=Completion.Completed,JournalAccepted=true};
Check(Engine.JournalAcceptance("Underway","Completed")==true,"Underway indicates accepted even with historical completion text");
Check(Engine.JournalAcceptance("Completed","Completed")==false&&Engine.JournalAcceptance(null,"Available")==false,"Historical completion and availability do not establish active acceptance");
Check(Engine.JournalAcceptance(null,"Accepted")==true&&Engine.JournalAcceptance(null,"Unfamiliar")==null,"Recognized journal text accepted; unknown text not guessed");
Check(Engine.IsAccepted(after)&&!Engine.IsAccepted(before),"Repeat quest accepted state independent of historical completion");
Check(!Engine.HideAsCompleted(after,new Profile{Settings=new Options{HideCompleted=true}}),"Currently accepted repeat remains visible when completed quests hidden");
navigation.Start(before,auto);
Check(navigation.WantsNpc&&!navigation.WantsEntrance,"Automatic pre-acceptance guidance targets quest giver only");
var now2=DateTime.UtcNow;
var stageWorld=new World(1,2,8,true,Vector3.Zero,-Vector2.UnitY,"Town",before.Key.ToString(),npc,entrance,now2);
Check(navigation.PinFor(stageWorld,DestinationKind.QuestGiver,[])==npc,"Unaccepted quest permits verified NPC pin");
navigation.Refresh(after,auto);
Check(!navigation.WantsNpc&&navigation.WantsEntrance&&navigation.Request?.Accepted==true,"Journal acceptance switches target without reselecting the quest");
Check(navigation.PinFor(stageWorld,DestinationKind.QuestGiver,[])==null&&navigation.PinFor(stageWorld,DestinationKind.Entrance,[])==null,"Old pre-acceptance world cannot produce stale arrows");
var refreshed=stageWorld with{Accepted=true,SeekNpc=false};
Check(navigation.PinFor(refreshed,DestinationKind.QuestGiver,[])==null&&navigation.PinFor(refreshed,DestinationKind.Entrance,[])==entrance,"Accepted quest excludes NPC and permits verified entrance");
auto.AutoQuestStage=false;auto.ArrowMode=ArrowMode.QuestGiver;navigation.Refresh(after,auto);
Check(!navigation.WantsNpc&&navigation.WantsEntrance,"Manual NPC mode cannot point to giver of an accepted quest");
navigation.Refresh(before,auto);
Check(navigation.WantsNpc&&!navigation.WantsEntrance,"Abandoned quest returns to giver guidance");
var routeReq=new NavigationTarget(before.Key.ToString(),before.Name,before.Npc,before.Location,before.Entrance,[before.Key.Did],false,true,false);
Check(Engine.AreaDestinations(routeReq,"Harbor","Harbor").First()=="Cerulean Hills","Accepted route never falls back to unrelated giver area");
Check(Engine.AreaDestinations(routeReq,"Cerulean Hills","Cerulean Hills").Length==0,"Already in entrance area never routes back to giver area");
Check(Engine.AreaDestinations(routeReq with{Accepted=false,SeekNpc=true},"Harbor","Harbor").First()=="Gatekeepers' Grove","Before acceptance area guidance leads to giver's area");
var headingWorld=stageWorld with{Forward=Engine.ForwardFromRotation(Quaternion.Identity)};
var front=entrance with{Position=new(0,-10,0)};
Check(Engine.Bearing(headingWorld,front,0,false)!.Direction.Y<-.99f,"Default reversed SDK heading points up for actual forward target");
var filterProfile=new Profile();filterProfile.Settings.Difficulty=Difficulty.Normal;filterProfile.Settings.Sort=QuestSort.AverageXpPerMinute;
var level4=c with{Level=4,Area="Harbor"};
var lv1=Make(140001,1);var lv2=Make(140002,2);var lv4=Make(140004,4) with{Location="Harbor",JournalAccepted=true};var lv10=Make(140010,10);var lv11=Make(140011,11);
Snapshot LevelSnap(Quest[] quests)=>new(level4,quests,true,"Test",World.Empty,DateTime.UtcNow);
Quest[] levels=[lv1,lv2,lv4,lv10,lv11];
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).Select(x=>x.Quest.Key.Level).Order().SequenceEqual(new[]{2,4,10}),"Level 4 displays levels 2 through 10, excludes 1 and 11");
filterProfile.Settings.LevelBelow=20;filterProfile.Settings.LevelAbove=20;
Check(Engine.LevelRange(level4,filterProfile.Settings)==(1,24),"Expanded level range supports twenty below and above");
filterProfile.Settings.ExactQuestLevel=10;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).Single().Quest.Key==lv10.Key,"Exact level filter narrows allowed range");
filterProfile.Settings.ExactQuestLevel=0;filterProfile.Settings.Sort=QuestSort.LevelAscending;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).First().Quest.Key==lv1.Key,"Ascending level sort across expanded range");
filterProfile.Settings.Sort=QuestSort.LevelDescending;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).First().Quest.Key==lv11.Key,"Descending level sort across expanded range");
filterProfile.Settings.AllQuestLevels=true;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).Length==5,"All quest levels exposes every reported level regardless of character level");
filterProfile.Settings.AllQuestLevels=false;filterProfile.Settings.LevelBelow=2;filterProfile.Settings.LevelAbove=6;
filterProfile.Settings.OnlyCurrentArea=true;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).Single().Quest.Key==lv4.Key,"Current area filter compares exact reported area");
filterProfile.Settings.OnlyCurrentArea=false;filterProfile.Settings.OnlyAccepted=true;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).Single().Quest.Key==lv4.Key,"Accepted quest filter");
filterProfile.Settings.OnlyAccepted=false;
filterProfile.Settings.Sort=QuestSort.AverageXpPerMinute;
filterProfile.Settings.TravelMinutes=2;
filterProfile.Runs.Add(new(DateTime.UtcNow,lv4.Key,Difficulty.Normal,0,PartyMode.Solo,1000,1000,0,3,true));
filterProfile.Runs.Add(new(DateTime.UtcNow,lv4.Key,Difficulty.Normal,0,PartyMode.Solo,1000,5000,0,13,true));
filterProfile.Runs.Add(new(DateTime.UtcNow,lv4.Key,Difficulty.Hard,0,PartyMode.Solo,1000,99999,0,1,true));
var avg=Engine.Score(lv4,filterProfile,4);
Check(avg.RateSamples==2&&Math.Abs(avg.AverageXpPerMinute!.Value-300)<.001,"Average XP/min is sum of matching rewards divided by total run + travel minutes");
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).First().Quest.Key==lv4.Key,"Observed average XP/min ranking uses matching runs");
filterProfile.Settings.MinimumXpPerMinute=200;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).Single().Quest.Key==lv4.Key,"Minimum efficiency filter");
filterProfile.Settings.MaximumTripMinutes=5;
Check(Engine.Rank(LevelSnap(levels),filterProfile,true).Length==0,"Maximum quest plus travel time filters long runs");
var explorer=Make(140020,4) with{Name="Exploration: Harbor",Wilderness=WildernessKind.Explorer,Location="Harbor",ObjectiveProgress=3,ObjectiveGoal=10};
var rare=Make(140021,4) with{Name="Rare Encounters: Harbor",Wilderness=WildernessKind.Rare,Location="Harbor",ObjectiveProgress=1,ObjectiveGoal=5};
var kill=Make(140022,4) with{Name="Slayer: Harbor",Wilderness=WildernessKind.Slayer,Location="Harbor",ObjectiveProgress=10,ObjectiveGoal=25};
var wildSnap=LevelSnap([explorer,rare,kill,lv4,raid]);
Check(Engine.WildernessRows(wildSnap,WildernessFilter.All,"").Length==3,"Separate wilderness list contains slayers, explorers, rares only");
Check(Engine.WildernessRows(wildSnap,WildernessFilter.Explorers,"Harbor",true).Single().ObjectiveProgress==3,"Wilderness category and current-area filters preserve progress");
filterProfile.Settings.MinimumXpPerMinute=filterProfile.Settings.MaximumTripMinutes=0;
Check(Engine.Rank(wildSnap,filterProfile,true).All(r=>!Engine.ExcludedType(r.Quest)),"Wilderness activities stay out of normal quest recommendations");

// 0.1.5: known exterior versus named door, map note and portal evidence, safe fallback.
var heart=Make(150001,3) with{Name="Heart of the Problem",Npc="Capstone",Location="The Gatekeepers' Grove",Entrance="Abandoned Mine Shaft",JournalAccepted=true};
var mine=EntranceCatalog.Find(heart.Name,heart.Entrance);
Check(EntranceCatalog.Count==154&&mine is { Area:"The Cerulean Hills",Door:"Abandoned Mine Shaft" },"Entrance catalog resolves Heart of the Problem in Cerulean Hills");
var heartNav=new Navigation();heartNav.Start(heart,new Options());var heartReq=heartNav.Request!;
Check(heartReq.EntranceArea=="The Cerulean Hills"&&heartReq.CatalogEntrance=="Abandoned Mine Shaft"&&!heartReq.SeekNpc,"Accepted Heart uses catalog exterior and suppresses Capstone");
Check(Engine.AreaDestinations(heartReq,"The Harbor","The Harbor").First()=="The Cerulean Hills","Harbor guides to Cerulean Hills, not Gatekeepers Grove, after acceptance");
Check(Engine.AreaDestinations(heartReq,"The Cerulean Hills","The Cerulean Hills").Length==0,"Already inside Cerulean Hills no spurious return portal");
// 0.1.15: exact quest-level exterior must win even if journal labels differ.
foreach(int houseLevel in new[]{3,32}){
    var house=Make(150003,houseLevel) with{Name="Housekeeping",Npc="Millik Dar",Location="The Gatekeepers' Grove",Entrance="The Gatekeepers' Grove",JournalAccepted=true};
    var houseNav=new Navigation();houseNav.Start(house,new Options());
    var houseReq=houseNav.Request!;
    Check(houseReq.EntranceArea=="The Harbor"&&houseReq.CatalogEntrance=="The Hut from Beyond"&&houseReq.Entrance=="The Hut from Beyond"&&!houseReq.SeekNpc,$"Housekeeping L{houseLevel}: independent Harbor exterior and canonical door override mismatched journal label");
    Check(Engine.AreaDestinations(houseReq,"The Gatekeepers' Grove","The Gatekeepers' Grove").First()=="The Harbor",$"Housekeeping L{houseLevel}: Grove first hop is Harbor");
    Check(Engine.AreaDestinations(houseReq,"The Harbor","The Harbor").Length==0,$"Housekeeping L{houseLevel}: in Harbor guide to entrance not another area");
    var oldGrove=new SavedDestination(house.Key.ToString(),DestinationKind.Entrance,w.Area,w.Region,new(1,2,3),"The Gatekeepers' Grove","Old Grove point",true);
    houseNav.UpdateSaved([oldGrove]);
    Check(houseNav.Request!.EntranceArea=="The Harbor",$"Housekeeping L{houseLevel}: stale saved Grove point cannot replace verified exterior");
    var wrongPin=new Pin(w.Area,w.Region,w.Instance,new(1,2,3),"The Hut from Beyond",DestinationKind.Entrance,"Live");
    var wrongWorld=w with{QuestKey=houseReq.QuestKey,Accepted=true,SeekNpc=false,AreaName="The Gatekeepers' Grove",TargetEntranceArea="The Harbor",Entrance=wrongPin,At=DateTime.UtcNow};
    Check(houseNav.PinFor(wrongWorld,DestinationKind.Entrance,[oldGrove])==null,$"Housekeeping L{houseLevel}: wrong-map live and saved door rejected");
    Check(Engine.EntranceConfidence(houseReq,["House from Beyond"],false,false,false,true)==50,$"Housekeeping L{houseLevel}: exact alternate official landmark label supported");
    Check(RouteCatalog.LiveAudit([house with{RawNpc="Millik Dar",RawEntrance="The Gatekeepers' Grove",MetadataNpc="Millik Dar"}],[]).Contains("Raw journal entrance"),"Audit preserves raw journal fields separately");
}
var feyDoor=NexusCatalog.ResolveEntrance(Make(150004,6) with{Name="Immortality Lessons",Entrance="Wynwood Hall"});
Check(feyDoor is {Area:"The Feywild",Door:"Duskfall Overlook"},"Unique unlinked yellow exterior marker resolves from exact quest reference");
var unknownFey=Make(150005,32) with{Name="No published reference",Entrance="Duskfall Overlook",Location="Wynwood Hall"};
Check(NexusCatalog.EntranceArea(unknownFey)=="The Feywild","Exact live journal door can identify unique yellow map marker without a catalog quest reference");
Check(NexusCatalog.EntranceArea(unknownFey with{Entrance="Wynwood Hall"})=="","Giver area never masquerades as an independently verified entrance");
Check(NexusCatalog.Find("Down You Go",3) is {Npc:"Hole in the Ground",Exterior:"Saltmarsh"}&&NexusCatalog.Find("Rest for the Night",3) is {Npc:"Campsite",Exterior:"Saltmarsh"},"Saltmarsh pickup-at-entrance metadata");
// 0.1.13: verified public-area travel triangle; direct exit first, Harbor if unresolved.
var rosemary=Make(150002,3) with{Name="Rosemary's Ballad",Npc="Lily Hargrove",Location="The Gatekeepers' Grove",Entrance="Hargrove Family Farm",JournalAccepted=true};
var rosemaryNav=new Navigation();rosemaryNav.Start(rosemary,new Options());var roseRequest=rosemaryNav.Request!;
Check(roseRequest.EntranceArea=="The Cerulean Hills"&&roseRequest.CatalogEntrance=="Hargrove Family Farm"&&!roseRequest.SeekNpc,"Rosemary accepted in Grove targets Hargrove Family Farm exterior instead of Lily");
var legs=Engine.AreaDestinations(roseRequest,"The Gatekeeper's Grove","The Gatekeeper's Grove");
Check(legs.SequenceEqual(new[]{"The Cerulean Hills","The Harbor"}),"Grove offers direct Cerulean exit with Harbor fallback");
Check(Engine.AreaDestinations(roseRequest with{AvoidAreas=["The Gatekeepers' Grove"]},"The Harbor","The Harbor").SequenceEqual(new[]{"The Cerulean Hills"}),"After entering Harbor route automatically advances to Cerulean Hills");
Check(Engine.AreaDestinations(roseRequest,"The Cerulean Hills","The Cerulean Hills").Length==0,"After arrival in Cerulean Hills route advances to Hargrove entrance");
var feyRoute=RouteCatalog.Paths("Hall of Heroes - Eberron","The Feywild");
Check(feyRoute.Length>0&&feyRoute[0].Length==4&&feyRoute[0][^2]=="The Hut from Beyond"&&feyRoute[0][^1]=="The Feywild","Four-transition documented route reaches Feywild via Harbor and Hut");
var wheloonRoute=RouteCatalog.Paths("Wheloon Docks","The Cerulean Hills");
Check(wheloonRoute.Length>0&&wheloonRoute[0].Length==4,"Four-transition route via Eveningstar and Grove");
Check(RouteCatalog.Paths("The Harbor","The Cerulean Hills",avoid:["The Gatekeepers' Grove"]).Single().SequenceEqual(new[]{"The Cerulean Hills"}),"Visited route area removed to avoid immediate return");
Check(!RouteCatalog.KnownLink("The Borderlands","Korthos Island")&&!RouteCatalog.KnownLink("The Keep on the Borderlands","Korthos Village"),"One-way transport is not implicitly reversed");
Check(RouteCatalog.LabelMatches("The Gatekeepers' Grove","The Keep on the Borderlands","Kregan the Gatekeeper")&&!RouteCatalog.LabelMatches("The Harbor","The Keep on the Borderlands","Kregan the Gatekeeper"),"Travel NPC name scoped to exact origin and destination");
TravelLink[] extraLinks=[new("Example A","Example B",[],"Local"),new("Example B","Example C",[],"Local"),new("Example C","Example D",[],"Local"),new("Example D","Example E",[],"Local"),new("Example E","Example F",[],"Local"),new("Example C","Example A",[],"Local")];
Check(RouteCatalog.Paths("Example A","Example F",extraLinks).Single().Length==5,"Five-transition saved route works and cycle cannot loop");
Check(RouteCatalog.Paths("Example F","Example A",extraLinks).Length==0,"Saved links are directional");
Check(RouteCatalog.LiveAudit([rosemary with{Location="Wheloon Docks"}],[]).Contains("3+ transitions"),"Live journal audit checks long route using current giver and exterior");


Check(Engine.AreaDestinations(roseRequest,"Saltmarsh","Saltmarsh").FirstOrDefault()=="The Snapping Line Inn","Saltmarsh routes through documented public inn exit");
Check(Engine.PortalAreaName("Back to the Harbor","The Harbor")&&Engine.PortalAreaName("Return to the Cerulean Hills","Cerulean Hills")&&!Engine.ExplicitAreaPortalLabel("Cerulean Hills Merchant","Cerulean Hills"),"Travel labels matched exactly, including return exits");
var directExit=areaPin with{Name="The Cerulean Hills",Position=new(1,15,0)};
var harborExit=areaPin with{Name="The Harbor",Position=new(15,1,0)};
Check(Engine.BestAreaPortal(legs,[new(harborExit,120),new(directExit,85)])==directExit,"Located direct route preferred over fallback");
Check(Engine.BestAreaPortal(legs,[new(harborExit,120)])==harborExit,"Missing direct portal uses verified Harbor exit");
Check(Engine.BestAreaPortal(legs,[new(directExit,120),new(directExit with{Position=new(70,0,0)},120),new(harborExit,85)])==harborExit,"Ambiguous direct exits use an unambiguous alternate");
var groveWorld=w with{QuestKey=roseRequest.QuestKey,Accepted=true,SeekNpc=false,AreaName="The Gatekeepers' Grove",TargetEntranceArea=roseRequest.EntranceArea,AreaDestination=legs[0],AreaCandidates=legs,AreaEntrance=null,Entrance=null,Npc=null,At=DateTime.UtcNow};
var harborSaved=new SavedDestination(Engine.AreaRouteKey("The Harbor"),DestinationKind.AreaEntrance,groveWorld.Area,groveWorld.Region,harborExit.Position,groveWorld.AreaName,"The Harbor",false,null,false,null,true);
Check(rosemaryNav.PinFor(groveWorld,DestinationKind.AreaEntrance,[harborSaved])?.Name=="The Harbor","Saved alternate exit resolves when direct portal is not loaded");
Check(rosemaryNav.PinFor(groveWorld with{Area=99},DestinationKind.AreaEntrance,[harborSaved])==null,"Saved alternate cannot point to the wrong map");

Check(Engine.EntranceConfidence(heartReq,["Abandoned Mineshaft"],false,false,false,true)==50,"Exact normalized named entrance in verified exterior resolves even without portal property");
Check(Engine.EntranceConfidence(heartReq,["Abandoned Mine Shaft"],false,true,false,false)==0,"Matching name in wrong exterior is rejected");
Check(Engine.EntranceConfidence(heartReq,["Heart of the Problem"],false,false,true,true)==90,"Quest location map-note text can verify entrance");
Check(Engine.EntranceConfidence(heartReq,["Capstone"],false,false,false,true)==0&&Engine.EntranceConfidence(heartReq,["Mine Shaft Merchant"],false,true,true,true)==0,"NPC or similar substring is never matched");
Check(Engine.EntranceConfidence(heartReq,["Back to Abandoned Mine Shaft"],false,true,false,true)==0,"Return portal text not matched as entrance");
Check(Engine.EntranceConfidence(heartReq,[],true,true,false,true)==100,"Quest-DID verified portal remains strongest");
var multipleDoors=EntranceCatalog.Find("The Sanctum: Church of the Fury");
Check(multipleDoors is {Area:"Sorrowdusk Isle",Door:""}&&EntranceCatalog.Find("The Sanctum: Church of the Fury","Temple Side Entrance")?.Door=="Temple Side Entrance","Multiple published doors use journal disambiguation or a shared exterior only");
var uncatalogued=heartReq with{Name="Unlisted Example Quest",Entrance="A Named Door",EntranceArea="",CatalogEntrance=""};
Check(Engine.EntranceConfidence(uncatalogued,["A Named Door"],false,true,false,false)==80,"Every uncatalogued quest uses live named-portal matching");
Check(Engine.EntranceConfidence(uncatalogued,[],true,true,false,false)==100&&Engine.EntranceConfidence(uncatalogued,[],false,true,false,false,true)==95,"Every uncatalogued quest can match live quest or destination DID");
var minePin=entrance with{Name="Abandoned Mine Shaft"};
var copyPin=minePin with{Position=minePin.Position+new Vector3(1,0,0)};
var otherPin=minePin with{Position=minePin.Position+new Vector3(30,0,0)};
Check(Engine.BestEntrance([new(minePin,90),new(copyPin,90)])==minePin,"Nearby duplicate map note and door are treated as one entrance");
Check(Engine.BestEntrance([new(minePin,90),new(otherPin,90)])==null,"Equally strong distant entrances remain ambiguous");
Check(Engine.BestEntrance([new(minePin,100),new(otherPin,50)])==minePin,"Quest ID match beats weaker named entrance");
Check(Engine.EntranceAreaFor(heart with{Key=new(150002,32)})=="The Cerulean Hills","Heroic and legendary name share exterior label, never coordinates");
var outside=stageWorld with{QuestKey=heart.Key.ToString(),Accepted=true,SeekNpc=false,TargetEntranceArea="The Cerulean Hills",AreaName="The Cerulean Hills",Entrance=minePin};
Check(heartNav.PinFor(outside,DestinationKind.Entrance,[])==minePin&&heartNav.PinFor(outside,DestinationKind.QuestGiver,[])==null,"Accepted screenshot case points at mine not NPC");
Check(heartNav.PinFor(outside with{TargetEntranceArea="Gatekeepers' Grove"},DestinationKind.Entrance,[])==null,"Previous wrong exterior scan is not reused");
var staleMine=new SavedDestination(heart.Key.ToString(),DestinationKind.Entrance,outside.Area,outside.Region,new(1,2,3),"Gatekeepers' Grove","Old wrong location",true);
Check(heartNav.PinFor(outside with{Entrance=null},DestinationKind.Entrance,[staleMine])==null,"Stored entrance in wrong named area rejected after exterior catalog update");
var unknownDoor=Make(150003,4) with{JournalAccepted=true,Entrance="A Named Door",Location="Harbor"};
heartNav.Start(unknownDoor,new Options());
heartNav.UpdateSaved([new(unknownDoor.Key.ToString(),DestinationKind.Entrance,123,2,new(1,2,3),"Different Exterior","A Named Door",true)]);
Check(heartNav.Request!.EntranceArea=="Different Exterior","Previously saved entrance learns exterior area");
// 0.1.6: local cache parsing, coordinate frames, journal-first Nexus cross-reference.
// 0.1.16: exact Bestowed By, Found In, and Destination Area remain independent.
foreach(int wizardLevel in new[]{4,34}){
    var wizard=NexusCatalog.Find("The Wizard's Labyrinth",wizardLevel);
    Check(wizard is {Npc:"Wyshbryn Saldar",Destination:"Darstil's Tower"}&&wizard.GiverAreas.SequenceEqual(new[]{"Wheloon Docks","Temple of Shar"}),$"Wizard's Labyrinth L{wizardLevel}: both pickup areas and door are separate");
}
Check(NexusCatalog.Count==602&&NexusCatalog.Find("Thwarting the Threat",1) is {Npc:"",Destination:"The Wavecrest Tavern"},"Door-only record never invents a giver");
Check(NexusCatalog.Find("The Knight Who Cried Windmill",6) is {Npc:"Sir Pifflegust",Destination:""} sagaGiver&&sagaGiver.Source.StartsWith("https://ddonexus.com/Sagas/"),"Exact-tier saga Given by supplies missing NPC without fabricating a door");
var multiPickup=Make(150006,1) with{Name="Treasure Hunt",Npc="Trom Hillcrest",Location="The Keep on the Borderlands",Entrance="The Treasury",JournalAccepted=false};
var multiNav=new Navigation();multiNav.Start(multiPickup,new Options());var multiReq=multiNav.Request!;
Check(multiReq.GiverAreas?.Length==2&&Engine.AreaDestinations(multiReq,"The Gatekeepers' Grove","The Gatekeepers' Grove").Length==0,"Alternative listed pickup area stays local even with primary journal location");
Check(Engine.AreaDestinations(multiReq with{Area=""},"The Harbor","The Harbor").Length>0,"Missing primary pickup area can route to documented alternatives");
multiNav.Refresh(multiPickup with{JournalAccepted=true},new Options());
Check(!multiNav.Request!.SeekNpc&&multiNav.Request.EntranceArea=="The Borderlands","Acceptance switches from pickup alternatives to independently documented entrance");
// 0.1.17: Saltmarsh inn identity, Korthos village entrances and safe indoor map estimates.
Check(StaticMapCatalog.KnownAreaName(0x700357A5)=="Saltmarsh"&&StaticMapCatalog.CurrentArea(0x700357AB,0x41053E81,"Saltmarsh","Saltmarsh")=="The Snapping Line Inn","Exact independent Saltmarsh and inn area identities override stale area labels");
var swimQuest=Make(150007,3) with{Name="Swim at Your Own Risk",Npc="Sauriv",Location="Saltmarsh",Entrance="Thousand Teeth's Lair",JournalAccepted=false};
var swimNav=new Navigation();swimNav.Start(swimQuest,new Options());var swimReq=swimNav.Request!;
Check(Engine.AreaDestinations(swimReq,"The Snapping Line Inn","The Snapping Line Inn").First()=="Saltmarsh","Swim quest uses one documented inn-to-wilderness transition");
Check(Engine.AreaDestinations(swimReq,"Saltmarsh","Saltmarsh").Length==0,"After inn exit, no spurious return to inn");
swimNav.Refresh(swimQuest with{JournalAccepted=true},new Options());
Check(swimNav.Request!.EntranceArea=="Saltmarsh"&&!swimNav.Request.SeekNpc,"Accepted swim quest routes to wilderness entrance rather than Sauriv");
Check(RouteCatalog.KnownLink("Korthos Island","Korthos Village")&&RouteCatalog.KnownLink("Saltmarsh","The Snapping Line Inn"),"Documented reverse public transitions");
foreach(var name in new[]{"Heyton's Rest","The Cannith Crystal","The Storehouse's Secret"}){
    var starter=Make(150008,1) with{Name=name,Location="Korthos Village",JournalAccepted=true};
    var starterNav=new Navigation();starterNav.Start(starter,new Options());var starterReq=starterNav.Request!;
    Check(starterReq.EntranceArea=="Korthos Village"&&Engine.AreaDestinations(starterReq,"Korthos Village","Korthos Village").Length==0,$"{name}: local village doorway, not a separate travel area");
}
Check(Engine.AreaGoal(new NavigationTarget("unknown","Unknown","NPC","Town","A Named Door",[],Accepted:true,SeekNpc:false))=="","Door label without independent exterior is not a travel area");
var indoorNow=DateTime.UtcNow;
var innWorld=new World(StaticMapCatalog.SnappingLineInnArea,3,1,true,Vector3.Zero,Vector2.UnitY,"The Snapping Line Inn","inn",null,null,indoorNow,AreaDestination:"Saltmarsh",LandblockRaw:123,CellId:5,MapPoint:new(StaticMapCatalog.SnappingLineInnImage,2,100,100));
var manualInnExit=new SavedDestination(Engine.AreaRouteKey("Saltmarsh"),DestinationKind.AreaEntrance,innWorld.Area,innWorld.Region,new(1,2,3),innWorld.AreaName,"Saltmarsh",LandblockRaw:456,CellId:6,PreferManual:true,TravelVerified:true,MapPoint:new(StaticMapCatalog.SnappingLineInnImage,2,140,80));
var innEstimate=Engine.ResolvePin(innWorld,"inn",DestinationKind.AreaEntrance,[manualInnExit],indoorNow);
Check(innEstimate is {} estimate&&Engine.IsEstimatedPin(estimate)&&estimate.Position==new Vector3(20,10,0),"Manually confirmed inn exit usable across interior cells on identical map image");
Check(Engine.ResolvePin(innWorld with{MapPoint=new(1,2,100,100)},"inn",DestinationKind.AreaEntrance,[manualInnExit],indoorNow)==null,"No projection across different indoor map images");
Check(Engine.ResolvePin(innWorld,"inn",DestinationKind.AreaEntrance,[manualInnExit with{Observed=true}],indoorNow)==null,"Only manually confirmed points project across cells");
Check(Engine.GenericDoorLabel("Door")&&!Engine.GenericDoorLabel("Door Guard"),"Generic door selection can request metadata without matching arbitrary NPC names");
var nexusHeart=NexusCatalog.Find("Heart of the Problem",3);
Check(NexusCatalog.Count>=150&&nexusHeart is {Npc:"Capstone",Destination:"Abandoned Mine Shaft",Exterior:"The Cerulean Hills"},"DDO Nexus exact quest and level reference resolves reported quest");
Check(NexusCatalog.Find("Home Sweet Sewer",3) is {Npc:"Scrag",Destination:"Scrag's Sewer"}&&NexusCatalog.Find("Missing in Action",3) is {Npc:"Ulcana Braddock"},"Public hub quests included in cross-reference");
Check(NexusCatalog.PreferJournal("Current journal name","Old external name")=="Current journal name"&&NexusCatalog.PreferJournal("","External fallback")=="External fallback","Live journal always takes precedence; reference fills missing labels");
Check(NexusCatalog.Find("Heart of the Problem",4)==null,"No wrong-level external record");
using(var cacheDoc=System.Text.Json.JsonDocument.Parse("""
{"AreaDid":123,"Scope":"live","Version":"123456789012abcd","Spawns":[
 {"Type":"Npc","Name":"Example NPC","WeenieId":77,"QuestDid":999,"Region":1,"Locations":[{"LandblockRaw":258,"CellId":0,"PosX":159,"PosY":10,"PosZ":1}]},
 {"Type":"Arrival","Name":"Example quest","WeenieId":0,"QuestDid":111,"Region":1,"LandblockRaw":258,"CellId":0,"PosX":10,"PosY":20,"PosZ":1},
 {"Type":"Waypoint","Name":"Example portal","WeenieId":78,"QuestDid":999,"Region":1,"LandblockRaw":514,"CellId":0,"PosX":1,"PosY":10,"PosZ":1}
]}
""")){
    var cacheArea=MapsterCache.Parse(cacheDoc.RootElement,123,"123456789012abcd",false);
    Check(cacheArea.Points.Length==2&&cacheArea.Status.Contains("older")&&!cacheArea.Points.Any(x=>x.Type=="Arrival"),"Local cache uses named NPCs/waypoints, never arrival locations; stale cache labelled");
    var cachedNpc=cacheArea.Points.Single(x=>x.Type=="Npc");
    var cachedDoor=cacheArea.Points.Single(x=>x.Type=="Waypoint");
    var playerGlobal=MapCoordinates.Outdoor(new(159,10,1),1,2);
    Check(MapCoordinates.XInHighByte(258,1,2)==true&&MapCoordinates.XInHighByte(258,2,1)==false,"Cache block byte order inferred from actual SDK block coordinates");
    Check(MapCoordinates.Convert(cachedDoor,258,0,1,2,true,true) is Vector3 nextBlock&&Engine.Distance(nextBlock,playerGlobal)==2,"Outdoor arrow remains accurate across adjacent tiles");
    Check(MapCoordinates.Convert(cachedNpc,258,0,1,2,true,null)==playerGlobal&&MapCoordinates.Convert(cachedDoor,258,0,1,2,true,null)==null,"Ambiguous cross-block conversion pauses, same block still works");
    Check(MapCoordinates.Convert(cachedDoor,258,0,1,2,false,true)==null,"Indoor cross-block cache does not guess geometry");
    bool rejected=false;try{MapsterCache.Parse(cacheDoc.RootElement,124,"123456789012abcd",true);}catch(InvalidDataException){rejected=true;}
    Check(rejected,"Cache for wrong map ID rejected");
}
var frameWorld=stageWorld with{LandblockRaw=258,OutdoorGrid=true,CellId=0};
var oldPoint=saved with{LandblockRaw=null};
var framePoint=saved with{LandblockRaw=514,OutdoorGrid=true,CellId=0};
Check(!Engine.SameCoordinateFrame(frameWorld,oldPoint)&&Engine.SameCoordinateFrame(frameWorld,framePoint),"Legacy offsets are preserved but never used as global coordinates");
Check(!Engine.SameCoordinateFrame(frameWorld with{OutdoorGrid=false,CellId=1},framePoint with{OutdoorGrid=false,LandblockRaw=258}),"Indoor saved point from different cell rejected");
// 0.1.7: exact map identity, static entrances beyond loaded objects and safe stage fallback.
var cerulean=StaticMapCatalog.FindImage(StaticMapCatalog.CeruleanImage)!;
Check(StaticMapCatalog.SheetCount==79&&StaticMapCatalog.DoorCount==351&&cerulean.Markers.Count(m=>m.Door)==6,"Static map resource: 79 area/map sheets, 351 entrance/interaction markers including all six Cerulean doors");
Check(StaticMapCatalog.CurrentArea(0x70007434,0,"The Harbor","The Harbor")=="The Cerulean Hills"&&
      StaticMapCatalog.CurrentArea(999,cerulean.Image,"The Harbor","The Harbor")=="The Cerulean Hills","Known live map image/area takes precedence over stale social area");
Check(Engine.AreaDestinations(heartReq,"The Cerulean Hills","The Harbor").First()=="The Cerulean Hills"&&Engine.AreaDestinations(heartReq,"The Harbor","The Cerulean Hills").Length==0,"Map identity overrides stale social location in route decisions");
var staticMine=StaticMapCatalog.Entrance(cerulean,heartReq)!;
var harborSheet=StaticMapCatalog.FindImage(0x41009FE2,0x700029A2)!;
var inspiredSheet=StaticMapCatalog.FindImage(0x41009FE2,0x7000D609)!;
Check(harborSheet.Area=="The Harbor"&&inspiredSheet.Area=="The Inspired Quarter"&&StaticMapCatalog.FindImage(0x41009FE2,0x700357AB)==null&&StaticMapCatalog.FindImage(0x41009FE2)==null,"Shared map image is scoped to exact public area ID");
Check(StaticMapCatalog.QuestEntrance("Heyton's Rest","Heyton Family Crypt") is {Area:"Korthos Village",Door:"Heyton Family Crypt"},"Korthos village crypt has a sourced public map marker");
Check(StaticMapCatalog.QuestEntrance("Housekeeping","The Hut from Beyond") is {Area:"The Harbor",Door:"Hut from Beyond"},"Housekeeping has a sourced Harbor doorway");
Check(StaticMapCatalog.QuestEntrance("A Raven at the Door","Castle Ravenloft") is {Area:"The Land of Barovia",Door:"Castle Ravenloft, Servant's Door"},"Barovia quest-specific association selects servant door rather than main castle");
var publicDoor=StaticMapCatalog.Entrance(harborSheet,heartReq with{Name="Housekeeping",Entrance="The Hut from Beyond",CatalogEntrance="Hut from Beyond",EntranceArea="The Harbor"})!;
Check(publicDoor!=null&&StaticMapCatalog.Project(harborSheet,publicDoor,harborSheet.Image,harborSheet.Scale,100,100,Vector3.Zero,0x7000D609)==null&&StaticMapCatalog.Project(harborSheet,publicDoor,harborSheet.Image,harborSheet.Scale,100,100,Vector3.Zero,0x700029A2)!=null,"Public map projection rejects wrong area even when the image matches");
Check(StaticMapCatalog.FindImage(0x41053C06)!.Markers.Any(m=>m.Interaction&&m.Name=="Hole in the Ground"),"Saltmarsh interaction estimate is separately identified");

Check(staticMine is {Name:"Abandoned Mine Shaft",Did:0x70033C1D},"Exact quest association selects Abandoned Mine Shaft");
var rosemaryReq=heartReq with{Name="Rosemary's Ballad",Entrance="Hargrove Family Farm",CatalogEntrance="Hargrove Family Farm"};
var rosemaryDoor=StaticMapCatalog.Entrance(cerulean,rosemaryReq);
Check(rosemaryDoor is {Name:"Hargrove Family Farm",Did:0x70033C1C}&&Engine.CatalogDestination(rosemaryDoor,rosemaryReq,true)==0x70033C1C,"Rosemary exact map marker ID supports portal destination lookup");
Check(Engine.CatalogDestination(rosemaryDoor,heartReq,true)==null&&Engine.CatalogDestination(rosemaryDoor,rosemaryReq,false)==null,"Catalog destination evidence cannot cross quests or exteriors");

Check(StaticMapCatalog.Entrance(cerulean,heartReq with{EntranceArea="The Harbor"})==null,"Wrong exterior cannot reuse a static marker");
Check(StaticMapCatalog.AreaPortal(cerulean,"The Harbor")?.Name=="The Harbor"&&StaticMapCatalog.AreaPortal(cerulean,"The Gatekeepers' Grove")!=null,"Known static travel exits on Cerulean map");
var rawBlock=(uint)((175<<8)|163);
var localPlayer=new Vector3(50,100,7);
var globalPlayer=MapCoordinates.Outdoor(localPlayer,163,175);
var realDoor=StaticMapCatalog.CeruleanPosition(cerulean,staticMine,rawBlock,localPlayer,globalPlayer);
Check(realDoor!=null&&Math.Abs(realDoor.Value.X-(25964.8+752*.33826/1.25))<.02&&Math.Abs(realDoor.Value.Y-(28475.2-875*.58668/1.25))<.02&&realDoor.Value.Z==7,"Calibrated entrance projection uses the verified grid, not loaded door proximity");
Check(StaticMapCatalog.CeruleanPosition(cerulean,staticMine,0,localPlayer,globalPlayer)==null,"Calibration rejects player outside map bounds");
var generic=StaticMapCatalog.Project(cerulean,staticMine,cerulean.Image,1.25f,250,500,globalPlayer);
Check(generic.HasValue&&generic.Value.X>globalPlayer.X&&generic.Value.Y<globalPlayer.Y,"Generic map-relative marker bearing has east/right and north/up signs");
Check(StaticMapCatalog.Project(cerulean,staticMine,1,1.25f,250,500,globalPlayer)==null&&StaticMapCatalog.Project(cerulean,staticMine,cerulean.Image,2.5f,250,500,globalPlayer)==null&&StaticMapCatalog.Project(cerulean,staticMine,cerulean.Image,1.25f,-1,500,globalPlayer)==null,"Projection rejects wrong image, scale and out-of-map pixel");
Check(!StaticMapCatalog.PickupHere(heartReq,"The Cerulean Hills")&&!StaticMapCatalog.PickupHere(heartReq with{Accepted=false,SeekNpc=true},"The Cerulean Hills")&&StaticMapCatalog.PickupHere(heartReq with{Accepted=false,SeekNpc=true,Area="The Cerulean Hills"},"The Cerulean Hills"),"Pickup at entrance only before acceptance and in actual giver area");
var estimatedPin=minePin with{Source="DDO Nexus static calibrated map"};
Check(Engine.IsEstimatedPin(estimatedPin)&&!Engine.IsEstimatedPin(minePin),"Static map coordinates are never automatically saved as verified live data");
Check(StaticMapCatalog.QuestEntrance("The Body Snatchers","Crumbling Tenements") is {Area:"Lamordia",Door:"Crumbling Tenements"},"Duplicate marker on submap retains unique exterior and door label");
// 0.1.8 — source labels, exact saga membership and current-level Reaper character-XP rankings.
Check(SeedData.PackLabel("Rest for the Night",3)=="Sinister Secrets of Saltmarsh"&&SeedData.IsFreeToPlay("Home Sweet Sewer",3),"Named adventure pack and catalog free-to-play labeling");
Check(SeedData.PackLabel("A Stay at the Inn",18)=="The High Road of Shadows"&&SeedData.PackLabel("Toil and Trouble",5)=="Tavern Tales","Correct known missing pack labels instead of treating them as F2P");
Check(SeedData.FreeToPlayCount==129&&SeedData.PackLabel("Hiding in Plain Sight",10)=="Restless Isles (Free to play)"&&SeedData.IsFreeToPlay("Body and Mind",36)&&SeedData.PackLabel("The Old Archives",3)=="The Catacombs","Confirmed F2P and pack corrections; explicit free label for quest with pack association");
Check(SeedData.PackLabel("Unknown example",4)=="Pack unknown"&&!SeedData.IsFreeToPlay("Unknown example",4),"Unknown pack is not incorrectly called free-to-play");
Check(SagaCatalog.Count==332&&SagaCatalog.Names.Length==31,"332 exact quest-level saga records across 31 distinct tier sagas");
Check(SagaCatalog.For("Rest for the Night",3).Contains("Sinister Secret of Saltmarsh")&&SagaCatalog.For("Rest for the Night",32).Contains("Sinister Secret of Saltmarsh (Legendary)")&&!SagaCatalog.Contains("Rest for the Night",4),"Saga membership distinguishes exact levels and tiers");
Check(SagaCatalog.For("Old Grey Garl",25).Contains("The Pirates of the Thunder Sea (Epic)")&&SagaCatalog.For("The Troglodytes' Get",6).Contains("The Pirates of the Thunder Sea"),"Saga aliases resolve to actual quest names");
var sagaProfile=new Profile();var saltQuest=Make(160001,3) with{Name="Rest for the Night"};var freeQuest=Make(160002,3) with{Name="Home Sweet Sewer"};
var saltSnap=LevelSnap([saltQuest,freeQuest,raid,slayer]);
sagaProfile.Settings.SagaOnly=true;
Check(Engine.Rank(saltSnap,sagaProfile).Single().Quest.Key==saltQuest.Key,"Saga-only filter uses membership, not access or completed chains");
sagaProfile.Settings.SelectedSaga="Mists of Ravenloft";
Check(Engine.Rank(saltSnap,sagaProfile).Length==0,"Selected saga filter restricts membership");
sagaProfile.Settings.SagaOnly=false;sagaProfile.Settings.FreeToPlayOnly=true;
Check(Engine.Rank(saltSnap,sagaProfile).Single().Quest.Key==freeQuest.Key,"Free-to-play toggle acts only when chosen");
sagaProfile.Settings.FreeToPlayOnly=false;
Check(Engine.Rank(saltSnap,sagaProfile,false,"Saltmarsh").Single().Quest.Key==saltQuest.Key,"Search matches pack labels and saga names");

var reaperProfile=new Profile();reaperProfile.Settings.Difficulty=Difficulty.Normal;reaperProfile.Settings.Goal=Goal.ReaperXP;reaperProfile.Settings.Skull=2;
reaperProfile.Settings.BestReaperAtLevel=true;
var low=Make(160003,4) with{Name="Proof is in the Poison"};
var highXp=Make(160004,4) with{Name="Irestone Inlet"};
var unknownDifficulty=Make(160005,4,meta:false);
reaperProfile.Edit(low).Favourite=true;
reaperProfile.Runs.Add(new(now,low.Key,Difficulty.Reaper,2,PartyMode.Solo,1000,2300,100,3,true));
reaperProfile.Runs.Add(new(now,highXp.Key,Difficulty.Reaper,2,PartyMode.Solo,1000,9000,1,25,true));
reaperProfile.Runs.Add(new(now,low.Key,Difficulty.Reaper,1,PartyMode.Solo,1000,99999,100,1,true));
var reaperRows=Engine.Rank(LevelSnap([lv2,lv10,low,highXp,unknownDifficulty]),reaperProfile);
Check(reaperRows.Length==3&&reaperRows[0].Quest.Key==highXp.Key&&reaperRows[0].XP==9000&&reaperRows[1].XP==2300,"At-level Reaper preset sorts actual character XP at selected skull, ignores favorite and wrong-skull records, keeps quests with unknown difficulty access");
Check(Engine.EffectiveDifficulty(reaperProfile.Settings)==Difficulty.Reaper&&Engine.EffectiveGoal(reaperProfile.Settings)==Goal.LevelXP&&Engine.EffectiveSort(reaperProfile.Settings)==QuestSort.TotalXP,"Reaper XP preset overrides scoring but preserves normal options");
reaperProfile.Settings.ReaperAdjustedLevel=true;
Check(Engine.Rank(LevelSnap([lv2,lv4,lv10]),reaperProfile).Single().Quest.Key==lv2.Key,"Optional Reaper +2 level basis targets two below current character level");
reaperProfile.Settings.BestReaperAtLevel=false;
Check(Engine.EffectiveGoal(reaperProfile.Settings)==Goal.ReaperXP&&Engine.EffectiveDifficulty(reaperProfile.Settings)==Difficulty.Reaper,"Disabling preset restores previous RXP objective");
// Wilderness XP: fixed milestone awards, not pro-rated kills.
Check(WildernessXpCatalog.Count==143,"143 sourced wilderness objective tracks load");
var ceruleanSlayer=kill with{Key=new(170001,3),Name="Slayer: The Cerulean Hills",Location="Harbor",ObjectiveProgress=20,ObjectiveGoal=25};
var remainingSlayer=WildernessXpCatalog.Estimate(ceruleanSlayer);
Check(remainingSlayer is {RemainingXp:4284,NextGoal:25,Needed:5,NextXp:234},"Cerulean slayer sums only unfinished milestones and shows next award");
var ceruleanExplorer=explorer with{Key=new(170002,3),Name="Explorer: The Cerulean Hills",Location="Harbor",ObjectiveProgress=10,ObjectiveGoal=14};
Check(WildernessXpCatalog.Estimate(ceruleanExplorer) is {RemainingXp:1125,Needed:4},"Explorer remaining XP includes remaining discoveries and completion bonus");
var ceruleanRare=rare with{Key=new(170003,3),Name="Rare Encounters: The Cerulean Hills",Location="Harbor",ObjectiveProgress=6,ObjectiveGoal=7};
Check(WildernessXpCatalog.Estimate(ceruleanRare) is {RemainingXp:1350,Needed:1,NextXp:1350},"Rare final discovery includes completion bonus, not repeats");
Check(WildernessXpCatalog.Estimate(ceruleanRare with{ObjectiveProgress=7}) is {RemainingXp:0},"Completed objective has no remaining first-clear XP");
Check(WildernessXpCatalog.Estimate(ceruleanSlayer with{ObjectiveGoal=99})==null&&WildernessXpCatalog.Estimate(ceruleanSlayer with{ObjectiveProgress=null})==null,"Unknown progress or mismatched milestone does not guess XP");
// 0.1.11: measured session deltas, independent report totals, archive isolation.
var sessionTracker=new SessionTracker();
var start=DateTime.UtcNow;
var atStart=c with{Experience=new ExperienceTotals(10000,0,0)};
sessionTracker.Observe(atStart,start);
Check(sessionTracker.Summary!.CharacterXp==0,"Session starts from current XP baseline");
sessionTracker.Observe(atStart with{Experience=new ExperienceTotals(15000,0,0)},start.AddMinutes(5));
var sessionRow=new SessionQuest(start.AddMinutes(5),"Completed quest",12,"Reaper",5000,200,4);
Check(sessionTracker.AddReport(sessionRow)&&!sessionTracker.AddReport(sessionRow),"Identical quest report is recorded once");
Check(sessionTracker.Summary!.CharacterXp==5000&&sessionTracker.Summary.QuestXp==5000&&sessionTracker.Summary.ReaperXp==200,"Character and report XP are independent; RXP separate");
Check(sessionRow.XpPerMinute==1250&&sessionTracker.Summary.XpPerMinute(start.AddMinutes(5))==1000,"Quest XP/min uses quest time; session XP/min uses elapsed session");
Check(sessionTracker.AddReport(sessionRow with{At=start.AddMinutes(10)})&&sessionTracker.Summary!.Reports==2,"Separate repeat completion remains in history");
Check((sessionRow with{Minutes=null}).XpPerMinute==null,"Unknown quest duration does not create fabricated XP/min");
sessionTracker.Observe(atStart with{Experience=null},start.AddMinutes(10));
Check(!sessionTracker.Summary!.CounterAvailable&&sessionTracker.Summary.CharacterXp==5000,"Missing XP counter preserves prior total");
sessionTracker.Observe(atStart with{Experience=new ExperienceTotals(16000,0,0)},start.AddMinutes(11));
Check(sessionTracker.Summary!.CharacterXp==6000,"XP recovery catches up to last read");
sessionTracker.Observe(atStart with{Level=20,Experience=new ExperienceTotals(17000,400000,0)},start.AddMinutes(12));
Check(sessionTracker.Summary!.CharacterXp==7000,"Tier transition counts old tier gain but not unrelated new tier baseline");
sessionTracker.Observe(atStart with{Level=20,Experience=new ExperienceTotals(17000,402000,0)},start.AddMinutes(13));
Check(sessionTracker.Summary!.CharacterXp==9000,"New tier gains count normally");
var archivedSummary=sessionTracker.Summary!;
sessionTracker.Reset();sessionTracker.Observe(atStart,start.AddMinutes(14));
Check(sessionTracker.Summary!.Id!=archivedSummary.Id&&sessionTracker.Summary.CharacterXp==0&&sessionTracker.Summary.Reports==0,"Manual reset creates a separate empty session");
var dir=Path.Combine(Path.GetTempPath(),"XPAdvisorTest-"+Guid.NewGuid().ToString("N"));
try{var store=new Store(dir);store.Save(c,p);var loaded=store.Load(c);
    Check(loaded.PastRuns.Count==1&&loaded.Settings.BonusPercent==100,"Profile roundtrip");
    p.Settings.NpcArrowColor=new(.1f,.2f,.3f,1);p.Settings.EntranceArrowColor=new(.7f,.6f,.5f,1);p.Settings.SmoothArrowRotation=false;p.Settings.ArrowSmoothingMs=85;p.Settings.NearEntranceTrimDegrees=6;p.Settings.CameraRelativeArrows=false;p.Settings.CameraHeadingOffset=12;p.Settings.MirrorCameraArrow=true;
    p.Settings.Sort=QuestSort.TotalXP;p.Settings.BestReaperAtLevel=true;p.Settings.ReaperAdjustedLevel=true;p.Settings.SagaOnly=true;p.Settings.SelectedSaga="Mists of Ravenloft";p.Settings.FreeToPlayOnly=true;p.Settings.ExactQuestLevel=12;p.Settings.MaximumTripMinutes=25;p.Settings.MinimumXpPerMinute=100;p.Settings.OnlyCurrentArea=true;p.Settings.ShowWildernessTab=false;p.Edit(second).Favourite=true;
    store.Save(c,p);loaded=store.Load(c);
    Check(loaded.Settings.Sort==QuestSort.TotalXP&&loaded.Settings.BestReaperAtLevel&&loaded.Settings.ReaperAdjustedLevel&&loaded.Settings.SagaOnly&&loaded.Settings.SelectedSaga=="Mists of Ravenloft"&&loaded.Settings.FreeToPlayOnly&&loaded.Find(second.Key)?.Favourite==true,"Reaper preset, saga, F2P and favorite settings persist");
    Check(loaded.Settings.ExactQuestLevel==12&&loaded.Settings.MaximumTripMinutes==25&&loaded.Settings.MinimumXpPerMinute==100&&loaded.Settings.OnlyCurrentArea&&!loaded.Settings.ShowWildernessTab,"New filters and wilderness visibility persist");
    Check(loaded.Settings.NpcArrowColor==p.Settings.NpcArrowColor&&loaded.Settings.EntranceArrowColor==p.Settings.EntranceArrowColor,"Separate arrow colors persist");
    Check(!loaded.Settings.SmoothArrowRotation&&loaded.Settings.ArrowSmoothingMs==85&&loaded.Settings.NearEntranceTrimDegrees==6,"Arrow smoothing and entrance trim persist");
    Check(!loaded.Settings.CameraRelativeArrows&&loaded.Settings.CameraHeadingOffset==12&&loaded.Settings.MirrorCameraArrow,"Camera preferences persist independently");
    store.SaveDestinations([saved]);Check(store.LoadDestinations().Single()==saved,"Destination roundtrip");
    Check(store.Load(c with{Id=124}).PastRuns.Count==0,"Different character gets separate profile");
    var archives=new SessionArchiveStore(dir);
    archives.Save(c,archivedSummary);archives.Save(c,archivedSummary with{EndedAt=start.AddMinutes(14)});
    archives.Save(c,archivedSummary);archives.Save(c,sessionTracker.Summary!);
    var savedSessions=new SessionArchiveStore(dir).Load(c);
    Check(savedSessions.Sessions.Length==2&&savedSessions.Sessions[1].CharacterXp==9000&&savedSessions.Sessions[1].Quests.Length==2&&savedSessions.Sessions[1].EndedAt.HasValue,"Archive persists across reload and cannot reopen finalized session");
    Check(archives.Load(c with{Id=124}).Sessions.Length==0,"Session histories are isolated by character");
}finally{Directory.Delete(dir,true);}
// v0.2.0: guide state, favor and wilderness map boundaries.
var guide=new LevelGuide{Name="Test route",Steps=[new(){Name="One",Quest=first.Key,Repeat=2},new(){Name="Optional",Kind=GuideKind.Wilderness,Optional=true},new(){Name="Train",Kind=GuideKind.Training}]};
var gp=new GuideProgress();gp.Complete(guide);
Check(gp.Index==0&&gp.Repeats==1,"Repeated quest stays on step until repeat count met");
gp.Complete(guide);Check(gp.Index==1&&gp.Done.Contains(guide.Steps[0].Id),"Guide advances and checks repeated step");
gp.Move(guide,0);Check(gp.Index==0,"Manual backtracking always allowed");
gp.Move(guide,2);Check(gp.Index==2,"Manual skipping optional wilderness step");
var imported=GuideFiles.Import(GuideFiles.Export(guide));
Check(imported.Id!=guide.Id&&imported.Steps.Count==3&&imported.Steps[0].Quest==first.Key&&imported.Steps[1].Optional,"Guide import/export preserves steps and new identity");
var profiles=new Profile{Guides=[guide],ActiveGuide=guide.Id};profiles.Progress(guide).Move(guide,2);
var restored=Store.ImportProfile(Store.ExportProfile(profiles));
Check(restored.Progress(restored.Guides[0]).Index==2,"Guide progress and profile backup round-trip");
var favorQuest=Make(100,22) with{Name="Don't Drink the Water",CurrentFavor=8};
Check(FavorCatalog.Gain(favorQuest,Difficulty.Elite)==16,"Favor gain subtracts earned favor");
Check(FavorCatalog.Gain(favorQuest with{CurrentFavor=null},Difficulty.Elite)==null,"Unknown favor is not assumed zero");
Check(WildernessNavigation.Points.Length>1000&&!WildernessNavigation.Points.Any(p=>p.Type=="explorer"&&p.AreaTier.Contains("Barovia")),"Wilderness navigation excludes Barovia explorers");
Check(WildernessNavigation.Points.Any(p=>p.Type=="rares"&&p.AreaTier.Contains("Barovia")),"Barovia rare destinations remain available");
var book=WildernessNavigation.Points.First(x=>x.Image==0x4103D588);
var outsideBook=w with{Area=0x7001E89D,MapPoint=new(0x4103C04D,1.5f,150,250)};
Check(WildernessNavigation.Pin(outsideBook,book) is {Name:"Bookstore",Kind:DestinationKind.Entrance},"Interior objective routes to named exterior doorway");
var insideBook=outsideBook with{MapPoint=new(0x4103D588,1.5f,10,20)};
Check(WildernessNavigation.SmallRoomMap(insideBook,book)&&WildernessNavigation.Pin(insideBook,book)==null,"Small interior arrival hides arrow");
Check(WildernessNavigation.Pin(outsideBook with{MapPoint=new(0x4103D587,1.5f,10,20)},book)==null,"Unrelated interior never projects a foreign doorway");
var guideNav=new Navigation();guideNav.StartTurnIn(first with{JournalAccepted=true},new Options());
Check(guideNav.WantsNpc&&!guideNav.WantsEntrance&&guideNav.Request is {Accepted:false,SeekNpc:true},"Turn-in navigation overrides accepted entrance stage");
var tracker2=new SessionTracker();tracker2.Observe(c,DateTime.UtcNow);
tracker2.ObserveJournal([first with{JournalAccepted=true}]);
tracker2.ObserveJournal([first with{JournalAccepted=false,JournalCode="Completed"}]);
tracker2.ObserveJournal([first with{JournalAccepted=false,JournalCode="Completed"}]);
Check(tracker2.Summary!.TurnedIn==1,"Observed journal transition counts once");
tracker2.ObserveJournal([second with{JournalAccepted=true}]);tracker2.ObserveJournal([second with{JournalAccepted=false,JournalCode="Failed"}]);
Check(tracker2.Summary!.TurnedIn==1,"Abandonment/failure not counted as turn-in");
// 0.2.1: builtin quest guides and named transport legs.
var speedGuide=BuiltInGuides.Create("Heroic XP speed route");
var favorGuide=BuiltInGuides.Create("Heroic & Epic favor route");
Check(speedGuide.Steps.Count>100&&favorGuide.Steps.Count>270,"Both complete built-in guides loaded");
Check(speedGuide.Steps.Any(s=>s.Name=="The Shadow Crypt"&&s.Repeat==8),"Speed guide preserves Shadow Crypt repeats");
Check(speedGuide.Steps.Any(s=>s.Name.Contains("Vault of Night 5")&&s.Kind==GuideKind.Note&&s.Optional),"Group-only raid is an optional manual step");
Check(favorGuide.Steps.Any(s=>s.Band=="28"&&s.Note.Contains("3,489"))&&!favorGuide.Steps.Any(s=>s.Band=="19"),"Supplied favor target and omitted level 19 preserved");
var favorTobias=favorGuide.Steps.Single(s=>s.Band=="25"&&s.Name=="The Legend of Two-Toed Tobias");
Check(BuiltInGuides.Resolve(favorTobias,[Make(1001,5) with{Name=favorTobias.Name},Make(1002,25) with{Name=favorTobias.Name}])?.Key.Did==1002,"Guide resolves exact epic quest tier");
Check(BuiltInGuides.Resolve(favorTobias,[Make(1001,5) with{Name=favorTobias.Name}])==null,"Guide refuses wrong tier");
Check(RouteCatalog.LiveOnly("Wynwood Hall","The Harbor")&&RouteCatalog.Step("Wynwood Hall","The Harbor").Contains("Aqal the Wanderer"),"Named transport NPC has explicit instruction and live-only coordinate policy");
Check(RouteCatalog.Step("Guild Airship","Reaver's Refuge").Contains("Siber Atoll")&&RouteCatalog.Conditions("Guild Airship",["Reaver's Refuge"]).Contains("prior visit"),"Airship shortcuts display destination and condition");
Check(WildernessNavigation.Points.Any(p=>p.Confidence.Contains("User map aligned estimate")&&p.DoorLabel.Length>0),"Registered map estimates retain exterior doorway labels");
// 0.2.2: in-game capture identifies a different Wynwood Hall map than the reference.
var wynwoodMap=new MapPosition(StaticMapCatalog.WynwoodImage,1.25f,396,301);
var confirmedGate=StaticMapCatalog.ConfirmedAreaPortal(StaticMapCatalog.WynwoodArea,4,42,true,wynwoodMap,"Wynwood Hall","The Feywild");
Check(confirmedGate is {Kind:DestinationKind.AreaEntrance,Name:"The Feywild",Instance:42}&&confirmedGate.Position==new Vector3(9757.339f,33518.65f,805.1129f),"Wynwood exit uses the exact captured outdoor gate coordinates");
Check(StaticMapCatalog.CurrentArea(StaticMapCatalog.WynwoodArea,StaticMapCatalog.WynwoodImage,"","")=="Wynwood Hall","Live Wynwood map identity recognized");
Check(StaticMapCatalog.ConfirmedAreaPortal(StaticMapCatalog.WynwoodArea,4,42,true,wynwoodMap with{Image=0x41050F17},"Wynwood Hall","The Feywild")==null,"Old Wynwood map cannot use the captured gate");
Check(StaticMapCatalog.ConfirmedAreaPortal(0x70033B86,4,42,true,wynwoodMap,"Wynwood Hall","The Feywild")==null,"Wrong area ID cannot use the captured gate");
Check(StaticMapCatalog.ConfirmedAreaPortal(StaticMapCatalog.WynwoodArea,1,42,true,wynwoodMap,"Wynwood Hall","The Feywild")==null&&StaticMapCatalog.ConfirmedAreaPortal(StaticMapCatalog.WynwoodArea,4,42,false,wynwoodMap,"Wynwood Hall","The Feywild")==null,"Wrong region and indoor frames rejected");
Check(StaticMapCatalog.ConfirmedAreaPortal(StaticMapCatalog.WynwoodArea,4,42,true,wynwoodMap with{Scale=1.5f},"Wynwood Hall","The Feywild")==null&&StaticMapCatalog.ConfirmedAreaPortal(StaticMapCatalog.WynwoodArea,4,42,true,wynwoodMap,"Wynwood Hall","The Harbor")==null,"Wrong scale or destination rejected");
var revels=Make(150006,5) with{Name="The Endless Revels",Npc="Windsor Gruff",Location="Wynwood Hall",Entrance="Cascading Springs Cottage",JournalAccepted=true};
var revelsNav=new Navigation();revelsNav.Start(revels,new Options());var revelsReq=revelsNav.Request!;
Check(Engine.AreaDestinations(revelsReq,"Wynwood Hall","Wynwood Hall").FirstOrDefault()=="The Feywild"&&Engine.AreaDestinations(revelsReq,"The Feywild","The Feywild").Length==0,"Revels advances from Wynwood gate to wilderness entrance stage");
var feySheet=StaticMapCatalog.FindImage(StaticMapCatalog.FeywildImage,StaticMapCatalog.FeywildArea)!;
Check(StaticMapCatalog.Entrance(feySheet,revelsReq)?.Name=="Cascading Springs Cottage","After zone transition Revels resolves its own exterior quest door");
Check(Engine.BestAreaPortal(["The Feywild"],[new(confirmedGate!,115)])==confirmedGate,"Captured gate is a usable area arrow candidate");
// 0.2.3: shared Three-Barrel image must be scoped to the town or wilderness area ID.
var barrelTown=StaticMapCatalog.FindImage(StaticMapCatalog.ThreeBarrelImage,StaticMapCatalog.BarrelsBottomArea)!;
var barrelWild=StaticMapCatalog.FindImage(StaticMapCatalog.ThreeBarrelImage,StaticMapCatalog.ThreeBarrelArea)!;
Check(barrelTown.Area=="Barrel's Bottom"&&barrelWild.Area=="Three-Barrel Cove"&&StaticMapCatalog.FindImage(StaticMapCatalog.ThreeBarrelImage)==null,"Same map image resolves to distinct town and wilderness IDs, never without scope");
Check(StaticMapCatalog.CurrentArea(StaticMapCatalog.BarrelsBottomArea,StaticMapCatalog.ThreeBarrelImage,"Three-Barrel Cove","")=="Barrel's Bottom","Town identity no longer masquerades as the wilderness");
Check(StaticMapCatalog.AreaPortal(barrelTown,"Three-Barrel Cove") is {Name:"Three-Barrel Cove"}&&StaticMapCatalog.AreaPortal(barrelWild,"Barrel's Bottom") is {Name:"Barrel's Bottom"},"Town/wilderness travel markers are separated");
Check(StaticMapCatalog.AreaPortal(barrelTown,"Idas")==null,"Named mapped NPC is never a travel portal");
foreach(var pair in new[]{(Name:"The Stones Run Red",Npc:"Idas"),(Name:"Brood of Flame",Npc:"Bloodeye")}){
    var fireQuest=Make(500001,5) with{Name=pair.Name,Npc=pair.Npc,Location="Three-Barrel Cove",Entrance="The Fire Caves",JournalAccepted=false};
    var fireNav=new Navigation();fireNav.Start(fireQuest,new Options());var fireReq=fireNav.Request!;
    Check(fireReq.Area=="Barrel's Bottom"&&fireReq.EntranceArea=="Three-Barrel Cove",pair.Name+": town giver is independent of wilderness door");
    Check(Engine.AreaDestinations(fireReq,"The Harbor","The Harbor").FirstOrDefault()=="Barrel's Bottom",pair.Name+": Harbor travel leads to the town first");
    Check(Engine.AreaDestinations(fireReq,"Three-Barrel Cove","Three-Barrel Cove").FirstOrDefault()=="Barrel's Bottom",pair.Name+": unaccepted wilderness quest routes back to its giver");
    var fireNpc=StaticMapCatalog.QuestGiver(barrelTown,fireReq);
    Check(fireNpc is {Npc:true}&&fireNpc.Name==pair.Npc&&StaticMapCatalog.QuestGiver(barrelWild,fireReq)==null,pair.Name+": static giver marker scoped to town");
    var giverPin=StaticMapCatalog.Project(barrelTown,fireNpc!,StaticMapCatalog.ThreeBarrelImage,1.5f,1500,1450,new Vector3(100,200,300),StaticMapCatalog.BarrelsBottomArea);
    Check(giverPin!=null&&!StaticMapCatalog.Project(barrelTown,fireNpc!,StaticMapCatalog.ThreeBarrelImage,1.5f,1500,1450,new Vector3(100,200,300),StaticMapCatalog.ThreeBarrelArea).HasValue,pair.Name+": giver arrow projection rejects same-image wrong area");
    fireNav.Refresh(fireQuest with{JournalAccepted=true},new Options());fireReq=fireNav.Request!;
    Check(Engine.AreaDestinations(fireReq,"Barrel's Bottom","Barrel's Bottom").FirstOrDefault()=="Three-Barrel Cove"&&Engine.AreaDestinations(fireReq,"Three-Barrel Cove","Three-Barrel Cove").Length==0,pair.Name+": accepted quest routes to wilderness then door");
    Check(StaticMapCatalog.Entrance(barrelWild,fireReq) is {Name:"Fire Caves",Did:0x700028CE}&&StaticMapCatalog.Entrance(barrelTown,fireReq)==null&&StaticMapCatalog.QuestGiver(barrelTown,fireReq)==null,pair.Name+": shared Fire Caves door only on wilderness sheet after acceptance");
}
// 0.2.4: reference pixels are cropped relative to the player's actual map offsets.
// Check all five in-game positions, including offsets beyond the old crop bounds.
var feyCaptures=new[]{
    (Door:"Viscount Xavier's Tower",X:1517,Y:1726,World:new Vector3(10013.876f,33819.277f,843.92993f)),
    (Door:"Cascading Springs Cottage",X:1711,Y:1748,World:new Vector3(10168.887f,33801.113f,840.4639f)),
    (Door:"Icemount Lodge",X:2397,Y:1031,World:new Vector3(10717.688f,34374.707f,907.6825f)),
    (Door:"The Thornwright's Workshop",X:2056,Y:2246,World:new Vector3(10444.819f,33402.41f,800.76385f)),
    (Door:"Fallmire Woods",X:2796,Y:2386,World:new Vector3(11037.291f,33290.94f,651.4772f))
};
Check(StaticMapCatalog.FindImage(StaticMapCatalog.FeywildImage)==null&&StaticMapCatalog.FindImage(StaticMapCatalog.FeywildImage,StaticMapCatalog.WynwoodArea)==null,"Feywild calibration is restricted to its exact area and map");
foreach(var capture in feyCaptures){
    var captureMarker=feySheet.Markers.Single(m=>m.Door&&m.Name==capture.Door);
    var pin=StaticMapCatalog.Project(feySheet,captureMarker,feySheet.Image,1.25f,capture.X,capture.Y,capture.World,feySheet.AreaDid);
    Check(pin.HasValue&&Engine.Distance(pin.Value,capture.World)<8,capture.Door+": calibrated static marker within 8 units of player capture");
}
var feyStart=feyCaptures[0];
var distant=feyCaptures[4];
var distantFeyDoor=feySheet.Markers.Single(m=>m.Name==distant.Door);
var distantPin=StaticMapCatalog.Project(feySheet,distantFeyDoor,feySheet.Image,1.25f,feyStart.X,feyStart.Y,feyStart.World,feySheet.AreaDid);
Check(distantPin.HasValue&&Vector2.Distance(new Vector2(distantPin.Value.X,distantPin.Value.Y),new Vector2(distant.World.X,distant.World.Y))<8,"Feywild distant door projects accurately from a different landblock");
Check(StaticMapCatalog.Project(feySheet,distantFeyDoor,feySheet.Image,1.25f,10,10,feyStart.World,feySheet.AreaDid)==null&&StaticMapCatalog.Project(feySheet,distantFeyDoor,feySheet.Image,1.5f,feyStart.X,feyStart.Y,feyStart.World,feySheet.AreaDid)==null,"Feywild rejects incompatible map frame and scale");
var feyWorld=stageWorld with{Area=feySheet.AreaDid,Region=4,OutdoorGrid=true,Player=distant.World,MapPoint=new MapPosition(feySheet.Image,1.25f,distant.X,distant.Y)};
var feyExplorer=WildernessNavigation.Points.First(p=>p.Area==feySheet.AreaDid&&p.Image==feySheet.Image&&p.Type=="explorer");
var expected=StaticMapCatalog.FeywildProject(new Vector2(feyExplorer.Width*feyExplorer.X/100,feyExplorer.Height*feyExplorer.Y/100),feySheet.Image,1.25f,distant.X,distant.Y,distant.World,feySheet.AreaDid);
Check(expected.HasValue&&WildernessNavigation.Pin(feyWorld,feyExplorer)?.Position==expected,"Wilderness explorer navigation uses the same Feywild calibration");
Check(WildernessNavigation.Pin(feyWorld with{OutdoorGrid=false},feyExplorer)==null&&WildernessNavigation.Pin(feyWorld with{Region=1},feyExplorer)==null,"Feywild explorer map cannot project from wrong region or indoor frame");
// Anvilfire Inn shares the enclave AreaDid but is a distinct indoor location.
var deneithSheet=StaticMapCatalog.FindImage(0x41009FE4,StaticMapCatalog.DeneithArea)!;
Check(StaticMapCatalog.AreaPortal(deneithSheet,"Anvilfire Inn") is {Name:"Anvilfire Inn"},"Anvilfire exterior tavern marker is a travel target, not a dungeon");
Check(StaticMapCatalog.CurrentArea(StaticMapCatalog.DeneithArea,0x41009FE4,"House Deneith Enclave","House Deneith Enclave",1,true,0x5063E,5)=="Anvilfire Inn","Anvilfire interior identified even with shared area and map IDs");
Check(!StaticMapCatalog.InAnvilfire(StaticMapCatalog.DeneithArea,1,true,0xE0628,14)&&!StaticMapCatalog.InAnvilfire(StaticMapCatalog.DeneithArea,1,false,0x5063E,5)&&!StaticMapCatalog.InAnvilfire(StaticMapCatalog.DeneithArea,4,true,0x5063E,5),"Other taverns, outdoor and wrong region never match Anvilfire");
foreach(var innCase in new[]{(Name:"Stormcleave Outpost",Level:8,Npc:"Alciana d'Deneith"),(Name:"Stromvauld's Mine",Level:8,Npc:"Laird Stromvauld"),(Name:"The Bounty Hunter",Level:6,Npc:"Kirstana of Fairhaven")}){
    var innQuest=Make(500125,innCase.Level) with{Name=innCase.Name,Npc=innCase.Npc,Location="House Deneith Enclave",JournalAccepted=false};
    var innNav=new Navigation();innNav.Start(innQuest,new Options());var innReq=innNav.Request!;
    Check(innReq.Area=="Anvilfire Inn"&&innReq.EntranceArea=="Anvilfire Inn",innCase.Name+": precise giver and entry area");
    Check(Engine.AreaDestinations(innReq,"House Deneith Enclave","House Deneith Enclave").FirstOrDefault()=="Anvilfire Inn",innCase.Name+": route to inn before accepting");
    var innPin=StaticMapCatalog.AnvilfireContactEstimate(innReq,StaticMapCatalog.DeneithArea,1,42,true,0x5063E,5,new Vector3(-94,231,-98));
    Check(innPin is {Kind:DestinationKind.QuestGiver}&&innPin.Name==innCase.Npc&&Engine.IsEstimatedPin(innPin),innCase.Name+": named indoor contact estimate");
    Check(StaticMapCatalog.AnvilfireContactEstimate(innReq,StaticMapCatalog.DeneithArea,1,42,true,0xE0628,14,new Vector3(-94,231,-98))==null,innCase.Name+": no wrong tavern projection");
    innNav.Refresh(innQuest with{JournalAccepted=true},new Options());innReq=innNav.Request!;
    Check(Engine.AreaDestinations(innReq,"House Deneith Enclave","House Deneith Enclave").FirstOrDefault()=="Anvilfire Inn"&&Engine.AreaDestinations(innReq,"Anvilfire Inn","Anvilfire Inn").Length==0,innCase.Name+": accepted quest still routes to inn");
}
Check(RouteCatalog.Paths("Anvilfire Inn","The Marketplace").FirstOrDefault() is {Length:2} exitRoute&&exitRoute[0]=="House Deneith Enclave","Exit from inn through House Deneith");
// v0.2.6: named ship aliases, indoor identities and staged quest routes.
foreach(var ship in new[]{"Windspyre Sparrow","Windspyre Falcon","Windspyre Gryphon","Volant Signet","Volant Manifest","Volant Alcazar","Stormglory Bolt","Stormglory Tempest","Stormglory Typhoon","Daedalean Glaive","Daedalean Trefoil","Daedalean Kraken"}){
    Check(Engine.SameArea(ship,"Guild Airship")&&RouteCatalog.Paths(ship,"The Harbor").FirstOrDefault() is {Length:1},ship+": direct Harbor route");
    Check(RouteCatalog.LiveOnly(ship,"The Harbor")&&RouteCatalog.Step(ship,"The Harbor").Contains("Anceia"),ship+": exact transport NPC");
    Check(StaticMapCatalog.CurrentArea(0,0,ship,"")=="Guild Airship",ship+": SDK area alias");
}
Check(!Engine.SameArea("Falcon","Guild Airship"),"Ship aliases do not match arbitrary partial names");
Check(StaticMapCatalog.CurrentArea(0x70003543,0,"House Deneith Enclave","",1,true,0xE0628,14)=="Hammersmith's Inn","Hammersmith indoor identity");
Check(StaticMapCatalog.CurrentArea(0x7000354B,0,"House Kundarak Enclave","",1,true,0x3062A,3)=="The Ever Full Flagon","Flagon indoor identity");
Check(StaticMapCatalog.CurrentArea(0x7002ECE3,0,"","",2,true,0xA014C,10)=="Blood on the Vine Tavern","Barovia tavern identity");
Check(NexusCatalog.ConfirmedGiverArea("Information is Key",2,"Shir Clowenks d'Phiarlan")=="The Leaky Dinghy","Information is Key giver inside tavern");
Check(NexusCatalog.Find("Information is Key",2)?.Exterior=="The Harbor","Information is Key physical entrance outside tavern");
Check(NexusCatalog.ConfirmedGiverArea("Caged Trolls",6,"Eratrix d'Phiarlan")=="Bogwater Tavern","Caged Trolls alternate spelling");
Check(NexusCatalog.Find("Dread Sea Scrolls",6)?.Exterior=="The Hut from Beyond"&&NexusCatalog.Find("Dread Sea Scrolls",32)?.Exterior=="The Hut from Beyond","Both Dread Sea Scrolls tiers route via Hut");
Check(RouteCatalog.Step("The Harbor","Isle of Dread - Village of Tanaroa").Contains("completion not required"),"First-time Isle of Dread access instructions");
Check(RouteCatalog.Paths("Isle of Dread - Village of Tanaroa","Isle of Dread").FirstOrDefault() is {Length:1},"Village to wilderness route");
var barovia026=new NavigationTarget("test","Sunrise","Ireena Kolyana","Blood on the Vine Tavern","The Abbey of Saint Markovia",[],Accepted:true,SeekNpc:false,EntranceArea:"The Land of Barovia");
Check(Engine.AreaRoutes(barovia026,"Blue Water Inn").FirstOrDefault() is {Length:2} route026&&route026[0]=="van Richten's Tower","Barovia routes via correct guide hub");
Check(RouteCatalog.Step("van Richten's Tower","The Land of Barovia",barovia026).Contains("Abbey of Saint Markovia"),"Barovia correct menu destination");
Check(RouteCatalog.Step("Blood on the Vine Tavern","Blue Water Inn").Contains("Yevgeni Krushkin"),"Barovia direct hub teleport");
Console.WriteLine($"{tests} tests passed.");
