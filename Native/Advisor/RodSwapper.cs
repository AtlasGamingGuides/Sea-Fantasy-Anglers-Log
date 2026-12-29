using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace SeaFantasySellAdvisor {
    public sealed partial class SellAdvisorPlugin {
        enum RodMode { Off, Suggest, Auto, Crown }
        ConfigEntry<RodMode> rodMode;
        ConfigEntry<int> rodKey,rodOverrideKey,rodCrit;
        ConfigEntry<bool> restoreRod,allowHpClamp;
        bool rodReady,rodKeyWas,rodOverrideWas,rodPaused,rodApplying;
        Harmony rodHarmony;
        MethodInfo rodEquip,rodGimmick;
        Type rodPlayerType;
        static SellAdvisorPlugin rodOwner;
        readonly RodSwapSession swap=new RodSwapSession();
        Component swapMain;
        int swapSlot=-1;
        float swapAt,swapIdle=-1,nextRodScan,nextRodError,rodNoticeUntil;
        string rodNotice="";
        GUIStyle rodStatusStyle;
        readonly Dictionary<int,string> rodTips=new Dictionary<int,string>();
        static readonly string[] StatSuffix={"Hp","Atk","Vit","Tec","Eye","Luc"};
        static readonly string[] RodFields={"hp","power","guts","tec","eye","luc"};
        void InitRod(Assembly asm) {
            if(!fishReady)throw new InvalidOperationException("Fish binding unavailable");
            rodMode=Config.Bind("Smart rod","Mode",RodMode.Suggest,"Off / Suggest / Auto / Crown; F4 cycles. Auto and Crown require explicit opt-in.");
            rodKey=Config.Bind("Smart rod","ModeHotkey",0x73,"Windows virtual key; 115 = F4.");
            rodOverrideKey=Config.Bind("Smart rod","ManualOverrideHotkey",0x74,"Windows virtual key; 116 = F5. Pause/resume automatic swaps.");
            restoreRod=Config.Bind("Smart rod","RestorePreferredRod",true,"Restore the pre-cast rod when fishing has completely ended.");
            allowHpClamp=Config.Bind("Smart rod","AllowHpClamp",false,"Permit a switch that lowers maximum HP below current HP; the game will clamp HP normally.");
            rodCrit=Config.Bind("Smart rod","EstimatedCritPercent",70,"Estimated critical hits among successful hits; used for ranking.");
            rodPlayerType=asm.GetType("MainPlayerController",true);
            var tool=asm.GetType("ToolListWindow",true);
            rodEquip=tool.GetMethods(Fields).Single(m=>m.Name=="PUB_Epiq"&&m.ReturnType==typeof(bool)&&m.GetParameters().Length==3&&m.GetParameters()[0].ParameterType.Name=="ST_PLAYER_DATA"&&m.GetParameters()[1].ParameterType.IsEnum&&m.GetParameters()[2].ParameterType==typeof(int));
            rodGimmick=mainType.GetMethod("Check_Gimmick",Fields,null,new[]{typeof(int)},null);
            if(rodGimmick==null||rodGimmick.ReturnType!=typeof(bool))throw new InvalidOperationException("Gimmick check unavailable");
            var input=rodPlayerType.GetMethod("PUB_FS_Fishing",Fields,null,new[]{typeof(bool)},null);
            var cast=rodPlayerType.GetMethod("ANM_FishingOn",Fields,null,Type.EmptyTypes,null);
            var battle=mainType.GetMethods(Fields).Single(m=>m.Name=="PUB_FishHit_OnTriggerEnter2D"&&m.GetParameters().Length==4&&m.GetParameters()[1].ParameterType==shadowType&&m.GetParameters()[3].ParameterType==typeof(bool));
            var hit=shadowType.GetMethod("PUB_UkiHit_OnTriggerEnter2D",Fields,null,new[]{typeof(bool).MakeByRefType()},null);
            if(input==null||cast==null||hit==null||battle==null)throw new InvalidOperationException("Cast hooks unavailable");
            rodHarmony=new Harmony("local.seafantasy.selladvisor.smartrod");
            rodOwner=this;
            try {
                rodHarmony.Patch(input,prefix:new HarmonyMethod(typeof(SellAdvisorPlugin).GetMethod("RodInputPrefix",Fields)));
                rodHarmony.Patch(battle,prefix:new HarmonyMethod(typeof(SellAdvisorPlugin).GetMethod("RodBattlePrefix",Fields)));
                rodHarmony.Patch(cast,prefix:new HarmonyMethod(typeof(SellAdvisorPlugin).GetMethod("RodCastPrefix",Fields)));
                rodHarmony.Patch(hit,prefix:new HarmonyMethod(typeof(SellAdvisorPlugin).GetMethod("RodHitPrefix",Fields)));
                rodReady=true;
            } catch { rodHarmony.UnpatchSelf();rodOwner=null;throw; }
        }
        static void RodInputPrefix(object __instance) {
            var p=rodOwner;if(p!=null&&p.rodReady)try{p.OnRodInput(__instance as Component);}catch(Exception ex){p.RodError(ex);}
        }
        // The game's real hit handler runs before PUB_GageOpen and Set_ItemEffect.
        // Harmony's positional __1/__3 bindings avoid reliance on stripped parameter names.
        static void RodBattlePrefix(object __instance, object __1, bool __3) {
            var p=rodOwner;if(p!=null&&p.rodReady)try{p.OnRodBattle(__instance as Component,__1 as Component,__3);}catch(Exception ex){p.RodError(ex);}
        }
        static void RodCastPrefix(object __instance) {
            var p=rodOwner;if(p!=null&&p.rodReady)try{p.OnRodCast(__instance as Component);}catch(Exception ex){p.RodError(ex);}
        }
        static void RodHitPrefix(object __instance) {
            var p=rodOwner;if(p!=null&&p.rodReady)try{p.OnRodHit(__instance as Component);}catch(Exception ex){p.RodError(ex);}
        }
        void OnDestroy(){if(rodHarmony!=null)rodHarmony.UnpatchSelf();if(rodOwner==this)rodOwner=null;}
        int RodSlot(){return Int(Field(globalsType,"SaveFileIdx").GetValue(null));}
        object RodPlayerData(Component main){return Read(Read(main,"m_ST_SAVEDATA"),"sT_PLAYER_DATA");}
        int CurrentRod(Component main){return Int(Read(RodPlayerData(main),"rod_id"));}
        object RodTool(Component main){return Read(Read(main,"m_UIManager"),"m_ToolListWindow");}
        bool RodWorld(Component main,Component player) {
            if(!Application.isFocused||!main||!player||!main.gameObject.activeInHierarchy||!player.gameObject.activeInHierarchy)return false;
            return Bool(Read(main,"m_Flag_MaingamemangerStartFin"))&&!Bool(Read(main,"m_FishBattleMode"))&&!Bool(Read(main,"m_NowGameOver"))&&
                !Bool(Read(main,"m_Flag_AtherMapWarp"))&&!Bool(Read(player,"m_Flag_MainPlayerUpdate_None"))&&!Bool(Read(player,"m_StopFishing_TalkNone"))&&
                !Bool(Read(player,"m_Flag_AxelWarpMove"))&&!(bool)menuStatusMethod.Invoke(Read(main,"m_UIManager"),null);
        }
        bool RodBusy(Component main,Component player) {
            return Bool(Read(main,"m_FishBattleMode"))||Bool(Read(player,"m_FishWaite"))||Bool(Read(player,"m_FishHit"))||
               Bool(Read(player,"m_Throw"))||Bool(Read(player,"m_DoWaite_Fishing"))||Bool(Read(player,"m_DoWaite"));
        }
        bool RodEligibleShadow(Component shadow,Component main) {
            return shadow&&shadow.gameObject.activeInHierarchy&&(Read(shadow,"m_MainGameManager") as Component)==main&&
                !Bool(Read(shadow,"m_Hit"))&&!Bool(Read(shadow,"m_FlagHitNone"))&&!Bool(Read(shadow,"m_FlagTutorial_NOW"))&&!Bool(Read(shadow,"m_FlagTutorial"));
        }
        int RodFishId(Component shadow){return Int(Read(Read(shadow,"m_fishpara"),"m_KindFish"));}
        sealed class RodSnapshot {
            public int Current,Hp;public int[] Other;public List<RodCandidate> Owned;
        }
        RodSnapshot SnapshotRods(Component main) {
            var p=RodPlayerData(main);var tool=RodTool(main);
            var owned=(IList)Read(tool,"m_GetRodData");var data=(IList)Read(tool,"m_RodData");
            var r=new RodSnapshot{Current=Int(Read(p,"rod_id")),Hp=Int(Read(p,"hp")),Other=StatSuffix.Select(s=>Int(Read(p,"Total"+s))-Int(Read(p,"Rod"+s))).ToArray(),Owned=new List<RodCandidate>()};
            for(int i=0;i<Math.Min(owned.Count,Math.Min(data.Count,FarmCatalog.Rods.Length));i++)
                if(Int(Read(owned[i],"id"))==i&&Int(Read(owned[i],"num"))>0)
                    r.Owned.Add(new RodCandidate{Id=i,Stats=RodFields.Select(s=>Int(Read(data[i],s))).ToArray()});
            return r;
        }
        bool CrownMode {get{return rodReady&&rodMode.Value==RodMode.Crown;}}
        bool AutomaticRodMode {get{return rodMode.Value==RodMode.Auto||rodMode.Value==RodMode.Crown;}}
        int CrownStory(Component main){return Int(Read(Read(main,"m_ST_SAVEDATA"),"FinEvCPNum"));}
        // Direct read of live collection, not the browser or cached shadow marks.
        bool CrownMissing(Component main,int id) {
            if(!CrownPolicy.AchievementFish(id))return false;
            try {
                var caught=(IList)Read(Read(main,"m_UIManager"),"m_HitFishData");
                var fish=(IList)Read(main,"m_MonsterFishData");
                if(id>=caught.Count||id>=fish.Count)return false;
                int n=Int(Read(caught[id],"hit_num")),size=Int(Read(fish[id],"fishShadowSize"));
                if(n<0||size<0||size>2)return false;
                if(n==0)return true;
                float max=(float)ConvertObscured(Read(caught[id],"max_size"),typeof(float));
                return !Single.IsNaN(max)&&!Single.IsInfinity(max)&&max>=0&&!CrownPolicy.Caught(n,size,max);
            } catch(Exception){return false;} // Unknown record: leave ordinary ranking intact.
        }
        RodPick ChooseRod(Component main,RodSnapshot s,int id) {
            var data=(IList)Read(main,"m_MonsterFishData");if(id<0||id>=data.Count||id>=FarmCatalog.Fish.Length)return null;
            var d=data[id];
            var target=new RodTarget{Id=id,Hp=Int(Read(d,"hp")),Defense=Int(Read(d,"vit")),Attack=Int(Read(d,"atk")),
                Width=Convert.ToDouble(Read(d,"size")),Timer=Int(Read(d,"monsterAttackTime")),Gimmick=(bool)rodGimmick.Invoke(main,new object[]{id})};
            double crit=Mathf.Clamp(rodCrit.Value,0,100)/100.0;
            if(CrownMode)return RodSwapPolicy.BestForCrown(s.Owned,target,s.Other,s.Hp,s.Current,crit,allowHpClamp.Value,CrownMissing(main,id),CrownStory(main));
            return RodSwapPolicy.Best(s.Owned,target,s.Other,s.Hp,s.Current,crit,allowHpClamp.Value);
        }
        void RodMessage(string text){rodNotice=text;rodNoticeUntil=Time.realtimeSinceStartup+5;Logger.LogInfo("Smart rod: "+text);}
        void RodError(Exception ex) {
            rodPaused=true;swap.Reset();swapMain=null;rodTips.Clear();
            if(Time.realtimeSinceStartup>=nextRodError){nextRodError=Time.realtimeSinceStartup+10;RodMessage("Paused: "+ex.GetBaseException().Message);Logger.LogWarning(ex);}
        }
        bool EquipRod(Component main,int id) {
            if(rodApplying)return false;
            var s=SnapshotRods(main);var candidate=s.Owned.FirstOrDefault(r=>r.Id==id);
            if(candidate==null||(!allowHpClamp.Value&&s.Other[0]+candidate.Stats[0]<s.Hp))return false;
            if(s.Current==id)return true;
            rodApplying=true;
            try{
                var tool=RodTool(main);
                bool ok=(bool)rodEquip.Invoke(tool,new[]{RodPlayerData(main),Enum.ToObject(rodEquip.GetParameters()[1].ParameterType,0),(object)id});
                if(CurrentRod(main)!=id) return false;
                if(!ok)Logger.LogWarning("Native equip reported false but live rod changed");
                nextRodScan=0;return true;
            } finally {rodApplying=false;}
        }
        void TrackRod(Component main) {
            if(swapMain!=main||swapSlot!=RodSlot()){swap.Reset();swapMain=main;swapSlot=RodSlot();swapIdle=-1;}
            if(swap.ManualChanged(CurrentRod(main))){swap.Reset();rodPaused=true;RodMessage("Manual change detected — F5 to resume");}
        }
        void SwapForFish(Component main,int id,string phase) {
            var s=SnapshotRods(main);var pick=ChooseRod(main,s,id);
            if(pick==null||pick.Id==s.Current)return;
            if(rodMode.Value==RodMode.Suggest||rodPaused){RodMessage("Suggested: "+FarmCatalog.Rods[pick.Id].Name+" · "+pick.Reason);return;}
            if(!AutomaticRodMode)return;
            if(EquipRod(main,pick.Id)){swap.AppliedRod(s.Current,pick.Id);swapAt=Time.realtimeSinceStartup;swapIdle=-1;RodMessage(phase+": "+FarmCatalog.Rods[pick.Id].Name+" · "+pick.Reason);}
        }
        bool TryAimedFish(Component player,Component main) {
            var marker=Read(player,"m_Maker") as GameObject;
            if(!marker||!marker.activeInHierarchy)return false;
            Vector2 aim=marker.transform.position;
            var eligible=UnityEngine.Object.FindObjectsOfType(shadowType).OfType<Component>().Where(c=>RodEligibleShadow(c,main)).ToArray();
            var exact=eligible.Where(c=>c.GetComponentsInChildren<Collider2D>().Any(col=>col.enabled&&col.gameObject.activeInHierarchy&&col.OverlapPoint(aim))).Take(2).ToArray();
            if(exact.Length>1)return false;
            if(exact.Length==0){
                // Some large shadows have a smaller trigger collider than their visible sprite.
                // Only use the visible shadow as a fallback if a single candidate covers the aim.
                exact=eligible.Where(c=>{
                    var sprite=Read(c,"m_SpriteRenderer") as SpriteRenderer;
                    if(!sprite||!sprite.enabled||!sprite.isVisible)return false;
                    var bb=sprite.bounds;return aim.x>=bb.min.x&&aim.x<=bb.max.x&&aim.y>=bb.min.y&&aim.y<=bb.max.y;
                }).Take(2).ToArray();
            }
            if(exact.Length!=1)return false;
            SwapForFish(main,RodFishId(exact[0]),"Pre-cast");
            return true;
        }
        void OnRodInput(Component player) {
            if(!AutomaticRodMode||rodPaused||!player)return;
            var main=Read(player,"m_MainGameManager") as Component;
            // Mirrors the native PUB_FS_Fishing's actual cast branch, before it sets m_FishWaite.
            // Do not intercept the same input when it is used for the fishing gauge or cancellation.
            if(!RodWorld(main,player))return;
            var maker=Read(player,"m_MakCon");
            if(!RodCastGate.Input(Bool(Read(player,"m_FishWaite")),Bool(Read(player,"m_FishHit")),Bool(Read(player,"m_Throw")),
                Bool(Read(player,"m_DoWaite")),Bool(Read(player,"m_DoWaite_Fishing")),maker!=null&&Bool(Read(maker,"m_Hit"))))return;
            TrackRod(main);if(rodPaused)return;
            // A rapid next cast can precede the idle restore debounce. Keep the original rod
            // but begin a fresh target check for the new encounter.
            swap.CastChecked=false;swap.HitChecked=false;swapAt=Time.realtimeSinceStartup;swapIdle=-1;
            swap.CastChecked=TryAimedFish(player,main);
        }
        void OnRodCast(Component player) {
            if(!AutomaticRodMode||rodPaused||!player)return;
            var main=Read(player,"m_MainGameManager") as Component;
            // By this animation event the actual native cast has already set m_FishWaite=true.
            // The old guard rejected every ordinary animation callback.
            if(!RodWorld(main,player)||!RodCastGate.Animation(Bool(Read(player,"m_FishWaite")),Bool(Read(player,"m_FishHit")),
               Bool(Read(player,"m_Throw")),Bool(Read(player,"m_FishOn"))))return;
            TrackRod(main);if(rodPaused||swap.CastChecked)return;
            swapAt=Time.realtimeSinceStartup;swapIdle=-1;
            swap.CastChecked=TryAimedFish(player,main);
        }
        void OnRodBattle(Component main,Component shadow,bool forced) {
            if(!AutomaticRodMode||rodPaused||forced||!main||!shadow)return;
            var player=Read(main,"m_MainPlayerController") as Component;
            if(!RodWorld(main,player)||!RodCastGate.BeforeBite(Bool(Read(player,"m_FishWaite")),Bool(Read(player,"m_FishHit")),forced))return;
            // FishShadowController already marks m_Hit by this point; do not reject that flag.
            if(!shadow.gameObject.activeInHierarchy||(Read(shadow,"m_MainGameManager") as Component)!=main||
               Bool(Read(shadow,"m_FlagHitNone"))||Bool(Read(shadow,"m_FlagTutorial_NOW"))||Bool(Read(shadow,"m_FlagTutorial")))return;
            TrackRod(main);if(rodPaused)return;
            swapAt=Time.realtimeSinceStartup;swapIdle=-1;swap.HitChecked=true;
            // Last synchronous verification before the native opening rod effect is captured.
            // No action when the preferred rod is already equipped.
            SwapForFish(main,RodFishId(shadow),"Before bite");
        }
        void OnRodHit(Component shadow) {
            if(rodMode.Value==RodMode.Off||rodPaused||!shadow)return;
            var main=Read(shadow,"m_MainGameManager") as Component;
            if(!main||!RodEligibleShadow(shadow,main))return;
            var player=Read(main,"m_MainPlayerController") as Component;
            if(!RodWorld(main,player)||!Bool(Read(player,"m_FishWaite"))||Bool(Read(player,"m_FishHit")))return;
            TrackRod(main);if(rodPaused||swap.HitChecked)return;
            // One exact contact check, even if the predicted fish moved. Never after battle begins.
            int id=RodFishId(shadow);
            swap.HitChecked=true;swapAt=Time.realtimeSinceStartup;swapIdle=-1;
            SwapForFish(main,id,"Before bite");
            if(id==26&&CurrentRod(main)!=15)swap.HitChecked=false;
        }
        void UpdateRodSafely(float now) {
            if(!rodReady)return;
            try {
                if(KeyPressed(rodKey,ref rodKeyWas)){rodMode.Value=(RodMode)(((int)rodMode.Value+1)%4);rodPaused=false;nextRodScan=0;rodTips.Clear();RodMessage("Mode: "+rodMode.Value);}
                if(KeyPressed(rodOverrideKey,ref rodOverrideWas)){rodPaused=!rodPaused;if(rodPaused){swap.Reset();swapMain=null;}RodMessage(rodPaused?"Manual override — no automatic changes":"Manual override released");}
                if(swapMain) {
                    if(swapSlot!=RodSlot()||!swapMain.gameObject.activeInHierarchy){swap.Reset();swapMain=null;}
                    else {
                        TrackRod(swapMain);
                        var p=Read(swapMain,"m_MainPlayerController") as Component;
                        if(!p||RodBusy(swapMain,p)||!RodWorld(swapMain,p))swapIdle=-1;
                        else {
                            if(swapIdle<0)swapIdle=now;
                            if(now-swapIdle>.6f&&now-swapAt>1.5f){
                                if(swap.Active&&restoreRod.Value&&!rodPaused){
                                    if(EquipRod(swapMain,swap.Original))RodMessage("Restored "+FarmCatalog.Rods[swap.Original].Name);
                                    else RodMessage("Preferred rod not restored (ownership or HP guard)");
                                }
                                swap.Reset();swapMain=null;swapIdle=-1;
                            }
                        }
                    }
                }
                if(now<nextRodScan)return;nextRodScan=now+.45f;rodTips.Clear();
                if(rodMode.Value==RodMode.Off||!fishVisible||!fishMain)return;
                var snap=SnapshotRods(fishMain);
                foreach(int id in fishMarks.Select(m=>m.Id).Distinct()){
                    var best=ChooseRod(fishMain,snap,id);
                    if(best!=null) {
                        bool crown=CrownMode&&CrownMissing(fishMain,id)&&CrownPolicy.CanBoost(id,CrownStory(fishMain));
                        int bonus=CrownPolicy.RodBonus(best.Id);
                        if(crown&&bonus>0)rodTips[id]="Crown +"+bonus+"%: "+FarmCatalog.Rods[best.Id].Name+(best.Id==snap.Current?" (equipped)":"");
                        else if(crown)rodTips[id]="Crown: no eligible boost rod"+(best.Id!=snap.Current?" / "+FarmCatalog.Rods[best.Id].Name:"");
                        else if(best.Id!=snap.Current)rodTips[id]="Rod: "+FarmCatalog.Rods[best.Id].Name;
                    }
                }
            }catch(Exception ex){RodError(ex);}
        }
        void DrawRodStatus(){
            if(!rodReady||menuOpen||Event.current.type!=EventType.Repaint||(!fishVisible&&Time.realtimeSinceStartup>rodNoticeUntil))return;
            int depth=GUI.depth;Color c=GUI.color;
            try{
                GUI.depth=-901;float s=Mathf.Clamp(Screen.height/1080f,.75f,1.6f);
                if(rodStatusStyle==null)rodStatusStyle=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip,normal={textColor=Color.white}};
                rodStatusStyle.fontSize=(int)(13*s);
                string t="Rod: "+(CrownMode?"Crown farming":rodMode.Value.ToString())+(rodPaused?" (manual override)":"")+"  ·  F4 / F5";
                if(Time.realtimeSinceStartup<rodNoticeUntil)t+="  |  "+rodNotice;
                float w=Mathf.Min(Screen.width*.75f,rodStatusStyle.CalcSize(new GUIContent(t)).x+18*s);
                var r=new Rect(8*s,Screen.height*.77f,w,25*s);
                Draw(r,new Color(.02f,.07f,.09f,.88f));GUI.color=Color.white;GUI.Label(new Rect(r.x+6*s,r.y,r.width-12*s,r.height),t,rodStatusStyle);
            }finally{GUI.depth=depth;GUI.color=c;}
        }
    }
}
