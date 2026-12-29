using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx.Configuration;
using UnityEngine;

namespace SeaFantasySellAdvisor {
    public sealed partial class SellAdvisorPlugin {
        Type shadowType,mainType;
        MethodInfo menuStatusMethod;
        Component fishMain;
        Camera fishCamera;
        bool fishReady,fishVisible,fishKeyWas,farmKeyWas,detailKeyWas,fishFetching;
        float nextFishFind,nextFarmPoll,nextFishError;
        ConfigEntry<bool> fishLabels,farmEnabled,fishDetails;
        ConfigEntry<int> fishKey,farmKey,detailKey,maxLabels;
        readonly object farmLock=new object();
        FarmPin farmPin,receivedPin;
        bool farmReceived;
        float lastFarmResponse=-100;
        string farmLiveJson;
        FarmPlan farmPlan;
        GUIStyle fishTitleStyle,fishBodyStyle,farmTextStyle,dropNameStyle,dropRateStyle,dropCountStyle,farmCountStyle,farmSubStyle;
        Dictionary<string,int> liveInventory=new Dictionary<string,int>();
        Dictionary<string,int> liveTargets;
        static readonly Color ShortRed=new Color(1f,.41f,.41f,1f);
        sealed class DropRow {
            public string Name,Count,Rate;
            public Color CountColor;
        }
        sealed class FishMark {
            public Component Shadow; public SpriteRenderer Sprite; public int Id,Caught,Hp,Xp; public bool Crown,CrownMissing;
        }
        readonly List<FishMark> fishMarks=new List<FishMark>();
        static readonly Color FarmGreen=new Color(.36f,1f,.48f,1f), NewGold=new Color(1f,.82f,.35f,1f);
        void InitFish(Assembly asm) {
            shadowType=asm.GetType("FishShadowController",true);
            mainType=asm.GetType("MainGameManager",true);
            menuStatusMethod=asm.GetType("UIManager",true).GetMethod("PUB_GetWindowStatuswindow",Fields);
            if(menuStatusMethod==null||menuStatusMethod.ReturnType!=typeof(bool)||menuStatusMethod.GetParameters().Length!=0)
                throw new InvalidOperationException("Menu status accessor changed");
            Field(shadowType,"m_fishpara");Field(shadowType,"m_SpriteRenderer");Field(shadowType,"m_FlagHitNone");
            fishLabels=Config.Bind("Fish and farming","ShowFishLabels",true,"Show live identified fish. F6 toggles by default.");
            farmEnabled=Config.Bind("Fish and farming","ShowFarmTracker",true,"Show pinned rod material progress and needed fish. F7 toggles.");
            fishDetails=Config.Bind("Fish and farming","ShowDrops",true,"Show base material drops and rates. F10 toggles.");
            fishKey=Config.Bind("Fish and farming","FishHotkey",0x75,"Windows virtual key code (117 = F6). Do not reuse F8/F9.");
            farmKey=Config.Bind("Fish and farming","FarmHotkey",0x76,"Windows virtual key code (118 = F7).");
            detailKey=Config.Bind("Fish and farming","DetailHotkey",0x79,"Windows virtual key code (121 = F10).");
            maxLabels=Config.Bind("Fish and farming","MaxFishLabels",16,"Maximum fish labels drawn at once (1–40); needed and undiscovered fish first.");
            fishReady=true;
        }
        bool KeyPressed(ConfigEntry<int> key,ref bool was) {
            int k=key.Value;bool down=k>0&&k<255&&(GetAsyncKeyState(k)&0x8000)!=0;
            bool result=Application.isFocused&&down&&!was;was=down;return result;
        }
        void UpdateFishSafely(float now) {
            if(!fishReady)return;
            try { UpdateFish(now); }
            catch(Exception ex) {
                fishVisible=false;fishMarks.Clear();farmPlan=null;farmLiveJson=null;
                if(now>=nextFishError){nextFishError=now+10;Logger.LogWarning("Fish/farm advisor: "+ex);}
            }
        }
        void PollFarm(float now) {
            lock(farmLock) {
                if(farmReceived) { farmPin=receivedPin; if(farmPin!=null)lastFarmResponse=now; farmReceived=false; }
                if(fishFetching||now<nextFarmPoll)return;
                fishFetching=true;nextFarmPoll=now+1.5f;
            }
            string payload=fishVisible?farmLiveJson:null;
            int slot=farmPin==null?-1:farmPin.Slot,rod=farmPlan==null?-1:farmPlan.Rod;
            ThreadPool.QueueUserWorkItem(_=>{
                FarmPin p=null;try{p=AdviceJson.ParseFarm(LoopbackTransport.GetFarm());}catch(Exception){}
                if(p!=null&&p.Slot==slot&&p.Rod==rod&&payload!=null)try{LoopbackTransport.SendFarmLive(payload);}catch(Exception){}
                lock(farmLock){receivedPin=p;farmReceived=true;fishFetching=false;}
            });
        }
        bool WorldOpen(object ui) {
            return fishMain&&fishMain.gameObject.activeInHierarchy&&
                Bool(Read(fishMain,"m_Flag_MaingamemangerStartFin"))&&
                !Bool(Read(fishMain,"m_FishBattleMode"))&&!Bool(Read(fishMain,"m_NowGameOver"))&&
                !menuOpen&&!(bool)menuStatusMethod.Invoke(ui,null);
        }
        void UpdateFish(float now) {
            if(KeyPressed(fishKey,ref fishKeyWas))fishLabels.Value=!fishLabels.Value;
            if(KeyPressed(farmKey,ref farmKeyWas))farmEnabled.Value=!farmEnabled.Value;
            if(KeyPressed(detailKey,ref detailKeyWas))fishDetails.Value=!fishDetails.Value;
            if(farmEnabled.Value||fishLabels.Value)PollFarm(now);
            if(!fishLabels.Value&&!farmEnabled.Value){fishVisible=false;return;}
            if(!fishMain||!fishMain.gameObject.activeInHierarchy) {
                fishVisible=false;
                if(now<nextFishFind)return;
                fishMain=UnityEngine.Object.FindObjectsOfType(mainType).OfType<Component>().FirstOrDefault(c=>c.gameObject.activeInHierarchy);
                if(!fishMain){nextFishFind=now+0.5f;return;}
            }
            var ui=Read(fishMain,"m_UIManager");
            if(ui==null||!WorldOpen(ui)){fishVisible=false;farmPlan=null;farmLiveJson=null;fishMarks.Clear();nextFishFind=0;return;}
            fishVisible=true;
            if(now<nextFishFind)return;
            nextFishFind=now+.35f;
            var camObj=Read(fishMain,"m_MainCamera") as GameObject;
            fishCamera=camObj?camObj.GetComponent<Camera>():null;
            if(!fishCamera)fishCamera=Camera.main;
            var caught=(IList)Read(ui,"m_HitFishData");
            var gameFish=(IList)Read(fishMain,"m_MonsterFishData");
            int liveSlot=Int(Field(globalsType,"SaveFileIdx").GetValue(null))+1;
            farmPlan=null;farmLiveJson=null;
            // Live counts are independent of the browser snapshot and available even with no recipe pinned.
            var inventory=new Dictionary<string,int>();
            foreach(var mat in (IList)Read(Read(ui,"m_ItemListWindow"),"m_ItemMatData")){
                int n=Int(Read(mat,"num"));if(n<=0)continue;
                string k=MaterialKey(mat);int old;inventory.TryGetValue(k,out old);inventory[k]=old+n;
            }
            liveInventory=inventory;
            liveTargets=farmPin!=null&&farmPin.Slot==liveSlot&&now-lastFarmResponse<6f?farmPin.KeepTargets:null;
            if(farmEnabled.Value&&farmPin!=null&&now-lastFarmResponse<6f&&farmPin.Slot==liveSlot&&farmPin.Rod>=0) {
                var owned=new HashSet<int>();
                foreach(var r in (IList)Read(Read(ui,"m_ToolListWindow"),"m_GetRodData"))
                    if(Int(Read(r,"num"))>0)owned.Add(Int(Read(r,"id")));
                farmPlan=FarmPolicy.Build(farmPin.Rod,owned,inventory);
                if(farmPlan!=null)farmLiveJson="{\"version\":1,\"slot\":"+liveSlot+",\"rod\":"+farmPlan.Rod+
                    ",\"owned\":"+(farmPlan.Owned?"true":"false")+",\"rows\":["+String.Join(",",farmPlan.Lines.Select(l=>
                    "{\"key\":\""+l.Need.Key+"\",\"have\":"+l.Have+",\"qty\":"+l.Need.Qty+"}"))+"]}";
            }
            fishMarks.Clear();
            if(!fishCamera||(!fishLabels.Value&&farmPlan==null))return;
            foreach(var c in UnityEngine.Object.FindObjectsOfType(shadowType).OfType<Component>()){
                if(!c||!c.gameObject.activeInHierarchy||(Read(c,"m_MainGameManager") as Component)!=fishMain||
                   Bool(Read(c,"m_Hit"))||Bool(Read(c,"m_FlagHitNone")))continue;
                var sprite=Read(c,"m_SpriteRenderer") as SpriteRenderer;
                if(!sprite||!sprite.enabled||!sprite.gameObject.activeInHierarchy)continue;
                int id=Int(Read(Read(c,"m_fishpara"),"m_KindFish"));
                if(id<0||id>=FarmCatalog.Fish.Length||id>=caught.Count||id>=gameFish.Count)continue;
                var data=gameFish[id];
                int catches=Int(Read(caught[id],"hit_num"));
                bool crown=false;
                try {
                    crown=CrownPolicy.Caught(catches,Int(Read(data,"fishShadowSize")),
                        (float)ConvertObscured(Read(caught[id],"max_size"),typeof(float)));
                } catch(Exception) { /* Unknown crown value must not hide existing labels. */ }
                fishMarks.Add(new FishMark{Shadow=c,Sprite=sprite,Id=id,Caught=catches,Hp=Int(Read(data,"hp")),Xp=Int(Read(data,"exp")),Crown=crown,CrownMissing=CrownMode&&CrownMissing(fishMain,id)});
            }
        }
        DropRow[] DropRows(FishMark m,FarmPlan p) {
            return FarmCatalog.Fish[m.Id].Drops.Select(d=>{
                string key=m.Id+":"+d.Slot;
                int have;liveInventory.TryGetValue(key,out have);
                int? target=FarmPolicy.KeepTarget(key,liveTargets,p);
                return new DropRow{Name=d.Name,Rate=d.Rate.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"%",
                    Count=FarmPolicy.CountText(have,target),CountColor=!target.HasValue?Color.white:have<target.Value?ShortRed:FarmGreen};
            }).ToArray();
        }
        void DrawFishSafely() {
            if(!fishReady||!fishVisible||menuOpen||!fishMain||Event.current.type!=EventType.Repaint)return;
            int depth=GUI.depth;Color color=GUI.color;
            try{DrawFish();}
            catch(Exception){ /* Scene changes may destroy a shadow between scan and repaint. */ }
            finally{GUI.depth=depth;GUI.color=color;}
        }
        static void DrawCrown(float x,float y,float scale) {
            Color gold=new Color(1f,.79f,.20f,1f);
            Color light=new Color(1f,.93f,.60f,1f);
            // 15 x 12 pixel crown, with three points and a contrasting band.
            Draw(new Rect(x,y+3*scale,3*scale,9*scale),gold);
            Draw(new Rect(x+6*scale,y,3*scale,12*scale),gold);
            Draw(new Rect(x+12*scale,y+3*scale,3*scale,9*scale),gold);
            Draw(new Rect(x+3*scale,y+6*scale,9*scale,6*scale),gold);
            Draw(new Rect(x,y+9*scale,15*scale,2*scale),light);
        }
        void DrawFish() {
            GUI.depth=-900;
            float scale=Mathf.Clamp(Screen.height/1080f,.75f,1.6f);
            float margin=8*scale;
            if(fishTitleStyle==null){
                fishTitleStyle=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,clipping=TextClipping.Clip};
                fishBodyStyle=new GUIStyle(fishTitleStyle){fontStyle=FontStyle.Normal};
                farmTextStyle=new GUIStyle(fishTitleStyle){alignment=TextAnchor.MiddleLeft,fontStyle=FontStyle.Normal};
                fishTitleStyle.normal.textColor=fishBodyStyle.normal.textColor=farmTextStyle.normal.textColor=Color.white;
                dropNameStyle=new GUIStyle(fishBodyStyle){alignment=TextAnchor.MiddleLeft};
                dropRateStyle=new GUIStyle(fishBodyStyle){alignment=TextAnchor.MiddleRight};
                dropCountStyle=new GUIStyle(fishBodyStyle){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
                farmCountStyle=new GUIStyle(farmTextStyle){alignment=TextAnchor.MiddleRight,fontStyle=FontStyle.Bold};
                farmSubStyle=new GUIStyle(farmTextStyle){wordWrap=true,alignment=TextAnchor.UpperLeft};
            }
            fishTitleStyle.fontSize=(int)(15*scale);fishBodyStyle.fontSize=(int)(12*scale);farmTextStyle.fontSize=(int)(14*scale);
            dropNameStyle.fontSize=dropCountStyle.fontSize=dropRateStyle.fontSize=fishBodyStyle.fontSize;farmCountStyle.fontSize=farmTextStyle.fontSize;
            farmSubStyle.fontSize=(int)(11*scale);
            var placed=new List<Rect>();var plan=farmEnabled.Value?farmPlan:null;
            if(plan!=null) {
                float width=Mathf.Min(Screen.width*.40f,405*scale),line=23*scale,sub=30*scale;
                var missing=plan.Lines.Where(l=>l.Missing>0).ToArray();
                int rows=Mathf.Min(missing.Length,Mathf.Max(1,(int)((Screen.height*.52f-line*5)/(line+sub))));
                int extra=(plan.Blocked?1:0)+(missing.Length>rows?1:0);
                float height=line*(3+extra)+(line+sub)*rows+margin;
                Rect panel=new Rect(Screen.width-width-margin,Screen.height*.305f,width,height);
                placed.Add(panel);Draw(panel,new Color(.02f,.07f,.09f,.91f));Draw(new Rect(panel.x,panel.y,3*scale,height),FarmGreen);
                float y=panel.y+margin*.5f;
                Action<string,Color> row=(t,c)=>{GUI.color=c;GUI.Label(new Rect(panel.x+margin,y,width-2*margin,line),t,farmTextStyle);y+=line;};
                row("FARM  /  "+FarmCatalog.Rods[plan.Rod].Name,FarmGreen);
                row(plan.Owned?"Target rod already owned":plan.Lines.All(l=>l.Missing==0)?"Materials ready · check craft requirements":plan.Lines.Sum(l=>l.Missing)+" material units remaining",Color.white);
                row(plan.Owned?"Clear pin in Rod upgrades":"Next: "+(plan.Next??"—")+"  |  "+plan.Gold+" G chain",Color.white);
                if(plan.Blocked)row("Obtain "+plan.BlockName+" separately",NewGold);
                foreach(var l in missing.Take(rows)){
                    string count=FarmPolicy.CountText(l.Have,l.Need.Qty);
                    float cw=farmCountStyle.CalcSize(new GUIContent(count)).x+margin;
                    GUI.color=Color.white;GUI.Label(new Rect(panel.x+margin,y,width-2*margin-cw,line),l.Need.Name,farmTextStyle);
                    GUI.color=l.Missing>0?ShortRed:FarmGreen;GUI.Label(new Rect(panel.x+width-margin-cw,y,cw,line),count,farmCountStyle);y+=line;
                    GUI.color=new Color(.68f,.80f,.83f);GUI.Label(new Rect(panel.x+margin,y,width-2*margin,sub),FarmHabitats.Hint[l.Need.Fish],farmSubStyle);y+=sub;
                }
                if(missing.Length>rows)row("+"+(missing.Length-rows)+" more in tracker",Color.white);
            }
            if(!fishCamera)return;
            int drawn=0;
            foreach(var m in fishMarks.OrderByDescending(m=>plan!=null&&plan.Needs(m.Id)).ThenByDescending(m=>CrownMode&&m.CrownMissing).ThenBy(m=>m.Caught>0)) {
                if(drawn>=Mathf.Clamp(maxLabels.Value,1,40))break;
                bool needed=plan!=null&&plan.Needs(m.Id);
                if(!needed&&!fishLabels.Value)continue;
                if(!m.Shadow||!m.Shadow.gameObject.activeInHierarchy||!m.Sprite||!m.Sprite.enabled||!m.Sprite.isVisible)continue;
                // A pooled shadow may have been recycled since the last scan.
                if(Int(Read(Read(m.Shadow,"m_fishpara"),"m_KindFish"))!=m.Id||Bool(Read(m.Shadow,"m_FlagHitNone"))||Bool(Read(m.Shadow,"m_Hit")))continue;
                Vector3 center=fishCamera.WorldToScreenPoint(m.Sprite.bounds.center);
                Vector3 top=fishCamera.WorldToScreenPoint(m.Sprite.bounds.center+Vector3.up*m.Sprite.bounds.extents.y);
                if(center.z<=0||top.z<=0||!fishCamera.pixelRect.Contains(new Vector2(center.x,center.y)))continue;
                bool crownNeeded=CrownMode&&m.CrownMissing;
                string title=(needed?"NEEDED · ":crownNeeded?"CROWN NEEDED · ":"")+FarmCatalog.Fish[m.Id].Name+(m.Caught>0?"  ✓":"  NEW");
                string basics="Base HP "+m.Hp+"  ·  XP "+m.Xp+(m.Caught>0?"  ·  "+m.Caught+" caught":"");
                var drops=(fishDetails.Value||needed)?DropRows(m,plan):new DropRow[0];
                float nameW=drops.Select(d=>dropNameStyle.CalcSize(new GUIContent(d.Name)).x).DefaultIfEmpty(0f).Max();
                float countW=drops.Select(d=>dropCountStyle.CalcSize(new GUIContent(d.Count)).x).DefaultIfEmpty(0f).Max()+12*scale;
                float rateW=drops.Select(d=>dropRateStyle.CalcSize(new GUIContent(d.Rate)).x).DefaultIfEmpty(0f).Max()+6*scale;
                float w=Mathf.Min(Screen.width*.48f,Mathf.Max(140*scale,Mathf.Max(fishTitleStyle.CalcSize(new GUIContent(title)).x+(m.Crown?24*scale:0),Mathf.Max(fishBodyStyle.CalcSize(new GUIContent(basics)).x,drops.Length==0?0f:nameW+countW+rateW+10*scale))+16*scale));
                string rodTip;rodTips.TryGetValue(m.Id,out rodTip);
                if(!String.IsNullOrEmpty(rodTip))w=Mathf.Min(Screen.width*.48f,Mathf.Max(w,fishBodyStyle.CalcSize(new GUIContent(rodTip)).x+16*scale));
                float h=(39+16*drops.Length+(String.IsNullOrEmpty(rodTip)?0:17))*scale;
                var rect=new Rect(Mathf.Clamp(center.x-w*.5f,margin,Screen.width-w-margin),Mathf.Clamp(Screen.height-top.y-h-margin,margin,Screen.height-h-margin),w,h);
                // Draw an explicit marker on needed fish even when nearby labels overlap.
                if(needed){
                    var b=m.Sprite.bounds;
                    var l=fishCamera.WorldToScreenPoint(b.min);var r=fishCamera.WorldToScreenPoint(b.max);
                    float x0=Mathf.Min(l.x,r.x)-3*scale,x1=Mathf.Max(l.x,r.x)+3*scale,y0=Screen.height-Mathf.Max(l.y,r.y)-3*scale,y1=Screen.height-Mathf.Min(l.y,r.y)+3*scale;
                    float z=Mathf.Max(2,2*scale);
                    Draw(new Rect(x0,y0,x1-x0,z),FarmGreen);Draw(new Rect(x0,y1-z,x1-x0,z),FarmGreen);
                    Draw(new Rect(x0,y0,z,y1-y0),FarmGreen);Draw(new Rect(x1-z,y0,z,y1-y0),FarmGreen);
                }
                int tries=0;while(placed.Any(r=>r.Overlaps(rect))&&tries++<3)rect.y-=h+3*scale;
                if(rect.y<margin||placed.Any(r=>r.Overlaps(rect)))continue;
                placed.Add(rect);drawn++;
                Color accent=needed?FarmGreen:crownNeeded||m.Caught==0?NewGold:Color.white;
                Draw(rect,new Color(.01f,.05f,.08f,.88f));Draw(new Rect(rect.x,rect.y,rect.width,2*scale),accent);
                float crownSpace=m.Crown?24*scale:0;
                GUI.color=accent;GUI.Label(new Rect(rect.x,rect.y+2*scale,rect.width-crownSpace,19*scale),title,fishTitleStyle);
                if(m.Crown)DrawCrown(rect.xMax-20*scale,rect.y+5*scale,scale);
                GUI.color=Color.white;GUI.Label(new Rect(rect.x,rect.y+20*scale,rect.width,18*scale),basics,fishBodyStyle);
                float pad=7*scale;
                float rateX=rect.xMax-pad-rateW;
                float countX=rateX-countW;
                for(int i=0;i<drops.Length;i++){
                    var d=drops[i];float y=rect.y+(37+16*i)*scale;
                    GUI.color=Color.white;GUI.Label(new Rect(rect.x+pad,y,Mathf.Max(0,countX-rect.x-pad),17*scale),d.Name,dropNameStyle);
                    GUI.color=d.CountColor;GUI.Label(new Rect(countX,y,countW,17*scale),d.Count,dropCountStyle);
                    GUI.color=Color.white;GUI.Label(new Rect(rateX,y,rateW,17*scale),d.Rate,dropRateStyle);
                }
                if(!String.IsNullOrEmpty(rodTip)){GUI.color=new Color(.56f,.88f,1f);GUI.Label(new Rect(rect.x,rect.y+(37+16*drops.Length)*scale,rect.width,17*scale),rodTip,fishBodyStyle);}
            }
        }
    }
}
