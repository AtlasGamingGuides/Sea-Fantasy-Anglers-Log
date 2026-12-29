using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx;
using UnityEngine;
using System.Threading;

namespace SeaFantasySellAdvisor {
    [BepInPlugin("local.seafantasy.selladvisor", "Sea Fantasy Sell Advisor", "1.3.6")]
    public sealed partial class SellAdvisorPlugin : BaseUnityPlugin {
        const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        readonly Dictionary<Type,Dictionary<string,FieldInfo>> fieldCache = new Dictionary<Type,Dictionary<string,FieldInfo>>();
        readonly Dictionary<Type,MethodInfo> convertCache = new Dictionary<Type,MethodInfo>();
        readonly Vector3[] corners = new Vector3[4];
        Type itemWindowType, craftWindowType, globalsType;
        Component window, sellWindow, craftWindow;
        int menuKind; // 0 closed, 1 sell, 2 craft hook
        float lastCraftFind=-1f;
        string hookFingerprint, hookSummary="";
        HookPlan hookPlan;
        bool hookInventoryFull;
        sealed class HookMark { public RectTransform Rect; public int Number; public bool Selected; }
        readonly List<HookMark> hookMarks=new List<HookMark>();
        CanvasGroup windowGroup;
        RectTransform[] slots;
        Advice advice;
        float adviceTime, lastFind, nextPoll, nextModel, nextError;
        bool enabledOverlay = true, fetching, f8Was, f9Was, menuOpen;
        int topIndex, modelPage=-1;
        readonly int[] limits = {5,10,0};
        string status = "Waiting for tracker", lastStatus, connectionStatus="Connecting to tracker";
        readonly object resultLock=new object();
        sealed class FetchResult { public int Generation; public string Body, Error; }
        FetchResult completed;
        int generation;
        Dictionary<int,int> marks = new Dictionary<int,int>();
        GUIStyle labelStyle, statusStyle;
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

        void Awake() {
            try {
                using(var sha=SHA256.Create()) using(var dll=File.OpenRead(Path.Combine(Application.dataPath,"Managed","Assembly-CSharp.dll"))) {
                    string hash=BitConverter.ToString(sha.ComputeHash(dll)).Replace("-","").ToLowerInvariant();
                    if(hash!="b33dd202663f05141738b400e062614aba0defd908a47311b5b76a5d167a80df") throw new InvalidOperationException("Game build changed; native overlay disabled until verified.");
                }
                var assembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a=>a.GetName().Name=="Assembly-CSharp");
                if (assembly == null) throw new InvalidOperationException("Assembly-CSharp not loaded");
                itemWindowType = assembly.GetType("ItemListWindow",true);
                craftWindowType = assembly.GetType("CraftWindow",true);
                globalsType = assembly.GetType("CommonLib.GlobalVariables",true);
                try { InitFish(assembly); } catch(Exception ex) { Logger.LogWarning("Fish advisor disabled: "+ex.Message); }
                try { InitRod(assembly); } catch(Exception ex) { Logger.LogWarning("Smart rod disabled: "+ex); }
                Logger.LogInfo("Native Advisor 1.3.6 loaded; existing hotkeys unchanged.");
            } catch(Exception ex) { Logger.LogError(ex.Message); enabled=false; }
        }

        FieldInfo Field(Type t, string key) {
            Dictionary<string,FieldInfo> fields;
            if (!fieldCache.TryGetValue(t,out fields)) { fields=new Dictionary<string,FieldInfo>(); fieldCache.Add(t,fields); }
            FieldInfo f;
            if (!fields.TryGetValue(key,out f)) {
                f=t.GetField(key,Fields);
                if (f==null) throw new MissingFieldException(t.FullName,key);
                fields.Add(key,f);
            }
            return f;
        }
        object Read(object instance,string key) { if(instance==null)throw new InvalidOperationException(key+" unavailable"); return Field(instance.GetType(),key).GetValue(instance); }
        int Int(object value) { return (int)ConvertObscured(value,typeof(int)); }
        bool Bool(object value) { return (bool)ConvertObscured(value,typeof(bool)); }
        object ConvertObscured(object value,Type target) {
            if(value==null)throw new InvalidOperationException("Missing value");
            Type type=value.GetType();
            if (type==target) return value;
            if (type.IsEnum && target==typeof(int)) return Convert.ToInt32(value,CultureInfo.InvariantCulture);
            MethodInfo method;
            if (!convertCache.TryGetValue(type,out method)) {
                method=type.GetMethods(BindingFlags.Static|BindingFlags.Public).FirstOrDefault(m=>m.Name=="op_Implicit" && m.ReturnType==target &&
                    m.GetParameters().Length==1 && m.GetParameters()[0].ParameterType==type);
                if(method==null)throw new InvalidOperationException("Cannot read "+type.FullName);
                convertCache.Add(type,method);
            }
            // The game's own public value accessor, invoked on the boxed copy.
            return method.Invoke(null,new object[]{value});
        }
        void State(string text) {
            status=text;
            if(lastStatus!=text) { lastStatus=text; Logger.LogInfo(text); }
        }
        void Clear() { marks.Clear(); hookMarks.Clear(); hookSummary=""; modelPage=-1; }
        bool FindMenu(float now) {
            if (!sellWindow || !sellWindow.gameObject.activeInHierarchy) {
                if (now-lastFind<0.5f) return false;
                lastFind=now;
                sellWindow=UnityEngine.Object.FindObjectsOfType(itemWindowType).OfType<Component>().FirstOrDefault(c=>c.gameObject.activeInHierarchy);
            }
            if (!sellWindow || !sellWindow.gameObject.activeInHierarchy) return false;
            if (Int(Read(sellWindow,"m_OpenMode"))!=1 || Int(Read(sellWindow,"m_ItemMode"))!=0) return false;
            var ui=Read(sellWindow,"m_UIManager");
            if(!Bool(Read(ui,"m_WinItemListOpen"))) return false;
            var panel=Read(sellWindow,"m_ItemPanel") as GameObject;
            var group=sellWindow.GetComponent<CanvasGroup>();
            if(!panel || !panel.activeInHierarchy || (group && group.alpha<0.98f))return false;
            slots=Read(sellWindow,"m_BtnRects") as RectTransform[];
            var images=Read(sellWindow,"m_BtnImgs") as Array;
            if(slots==null || images==null || slots.Length!=images.Length)throw new InvalidOperationException("Slot layout mismatch");
            window=sellWindow; windowGroup=group;
            return slots.Length>0;
        }
        bool FindCraftMenu(float now) {
            if(!craftWindow||!craftWindow.gameObject.activeInHierarchy){
                if(now-lastCraftFind<0.5f)return false;
                lastCraftFind=now;
                craftWindow=UnityEngine.Object.FindObjectsOfType(craftWindowType).OfType<Component>().FirstOrDefault(c=>c.gameObject.activeInHierarchy);
            }
            if(!craftWindow||!craftWindow.gameObject.activeInHierarchy)return false;
            if(Int(Read(craftWindow,"m_Tab"))!=1||Int(Read(craftWindow,"m_Mode"))!=0||Bool(Read(craftWindow,"m_GetMode")))return false;
            var ui=Read(craftWindow,"m_UIManager");
            if(!Bool(Read(ui,"m_WinCraftOpen")))return false;
            var panel=Read(craftWindow,"m_HookList") as GameObject;
            var sort=Read(craftWindow,"m_SortPanel") as GameObject;
            var group=craftWindow.GetComponent<CanvasGroup>();
            if(!panel||!panel.activeInHierarchy||(sort&&sort.activeInHierarchy)||(group&&group.alpha<.98f))return false;
            slots=Read(craftWindow,"m_HookBtnRects") as RectTransform[];
            var images=Read(craftWindow,"m_HookBtnImgs") as Array;
            if(slots==null||images==null||slots.Length!=images.Length)throw new InvalidOperationException("Hook slot layout mismatch");
            window=craftWindow;windowGroup=group;return slots.Length>0;
        }
        void LateUpdate() {
            try {
                // Read keys only, while Sea Fantasy is focused. No synthetic input is sent.
                bool f8=(GetAsyncKeyState(0x77)&0x8000)!=0, f9=(GetAsyncKeyState(0x78)&0x8000)!=0;
                if(Application.isFocused && f8 && !f8Was) { enabledOverlay=!enabledOverlay; Clear(); nextModel=0; State(enabledOverlay?"Overlay enabled":"Overlay disabled"); }
                if(Application.isFocused && f9 && !f9Was) { topIndex=(topIndex+1)%limits.Length; Clear(); nextModel=0; }
                f8Was=f8; f9Was=f9;
                float now=Time.realtimeSinceStartup;
                int wasKind=menuKind;
                menuKind=enabledOverlay?(FindMenu(now)?1:FindCraftMenu(now)?2:0):0;
                menuOpen=menuKind!=0;
                UpdateFishSafely(now);
                UpdateRodSafely(now);
                if(menuKind!=wasKind) { generation++; advice=null; nextPoll=0; nextModel=0; Clear(); hookFingerprint=null; hookPlan=null; connectionStatus="Connecting to tracker"; }
                ConsumeResult(now);
                if(!menuOpen) { Clear(); return; }
                if(!fetching && now>=nextPoll) { nextPoll=now+1.5f; BeginPoll(); }
                int page=Int(Read(window,menuKind==2?"m_SelectHookPage":"m_SellSelectPage"));
                if(page!=modelPage) { marks.Clear(); hookMarks.Clear(); nextModel=0; }
                if(advice==null || now-adviceTime>4.5f) { Clear(); State(connectionStatus); return; }
                if(now<nextModel) return;
                nextModel=now+0.10f;
                marks.Clear(); hookMarks.Clear(); hookSummary=""; modelPage=page;
                string mismatch=ContextMismatch(advice,menuKind==2); if(mismatch!=null) { State(mismatch+" — save and sync"); return; }
                if(menuKind==2){UpdateHook(page);return;}
                var list=(IList)Read(window,"m_ItemMatData");
                var stacks=new List<Stack>(list.Count);
                foreach(var mat in list) {
                    int n=Int(Read(mat,"num"));
                    string key=n==0 ? "" : Int(Read(mat,"fish_id"))+":"+Int(Read(mat,"mat_id"));
                    stacks.Add(new Stack(key,n));
                }
                Dictionary<int,int> allocations;
                if(!SellPolicy.Calculate(advice,stacks,limits[topIndex],out allocations)) {
                    State("Inventory changed — save and sync"); return;
                }
                if(page<0 || (long)page*slots.Length>=stacks.Count) { State("Page unavailable"); return; }
                int offset=page*slots.Length;
                foreach(var pair in allocations) if(pair.Key>=offset && pair.Key<offset+slots.Length) marks[pair.Key-offset]=pair.Value;
                State(advice.mode+" | Top "+(limits[topIndex]==0?"all":limits[topIndex].ToString())+
                      " | "+allocations.Count+" marked stacks");
            } catch(Exception ex) {
                Clear();
                State("Overlay paused: "+ex.GetType().Name+" (see log)");
                if(Time.realtimeSinceStartup>=nextError) { nextError=Time.realtimeSinceStartup+10f; Logger.LogWarning(ex.ToString()); }
            }
        }
        string ContextMismatch(Advice a,bool hookMenu) {
            var c=a.context;
            if(c==null || c.hook==null || c.hook.Length!=6 || c.sub==null || c.rods==null || a.slot<1 || a.slot>3)return "Invalid tracker context";
            if(Int(Field(globalsType,"SaveFileIdx").GetValue(null))+1!=a.slot)return "Save slot differs";
            var player=Read(window,"m_PlayerData");
            if(Int(Read(player,"rod_id"))!=c.rod)return "Equipped rod differs";
            string[] hookFields={"CharmHp","CharmAtk","CharmVit","CharmTec","CharmEye","CharmLuc"};
            if(!hookMenu)for(int i=0;i<6;i++) if(Int(Read(player,hookFields[i]))!=c.hook[i])return "Equipped hook differs";
            var ui=Read(window,"m_UIManager");
            var main=Read(ui,"m_MainGameManager");
            var saved=Read(main,"m_ST_SAVEDATA");
            if(Int(Read(saved,"FinEvCPNum"))!=c.quest)return "Quest checkpoint differs";
            var sub=(IList)Read(saved,"SubStorySts");
            if(sub.Count!=c.sub.Length)return "Substory count differs";
            for(int i=0;i<sub.Count;i++)if(Int(sub[i])!=c.sub[i])return "Substory progress differs";
            var crafting=Read(ui,"m_CraftWindow");
            if(!hookMenu&&Int(Read(crafting,"m_LV"))!=c.craft)return "Crafting level differs";
            var rodList=(IList)Read(Read(ui,"m_ToolListWindow"),"m_GetRodData");
            if(rodList.Count!=c.rods.Length)return "Rod list count differs";
            var expected=c.rods.ToDictionary(r=>r.id,r=>r.num);
            foreach(var rod in rodList) {
                int n;
                if(!expected.TryGetValue(Int(Read(rod,"id")),out n)||Int(Read(rod,"num"))!=n)return "Owned rods differ";
            }
            return null;
        }
        string MaterialKey(object mat){return Int(Read(mat,"fish_id"))+":"+Int(Read(mat,"mat_id"));}
        int[] ReadIntArray(object data,string field){
            var list=(IList)Read(data,field);var result=new int[list.Count];
            for(int i=0;i<result.Length;i++)result[i]=Int(list[i]);return result;
        }
        void UpdateHook(int page) {
            var cfg=advice.hook;
            if(cfg==null){State("Update tracker HTML + sync helper for hooks");return;}
            var data=(IList)Read(window,"m_MatData");
            var view=(IList)Read(window,"m_RefData");
            var use=(IList)Read(window,"m_UseData");
            var guards=(Array)Read(window,"m_HookUseGards");
            var player=Read(window,"m_PlayerData");
            int level=Int(Read(window,"m_LV")),gold=Int(Read(player,"gold"));
            int capacity=Math.Min(6,level/2+1);
            if(level<0||level>14||capacity<1||capacity>use.Count||guards.Length!=slots.Length){State("Hook layout unavailable");return;}
            var totals=new Dictionary<string,int>();
            foreach(var mat in data){
                int n=Int(Read(mat,"num")); if(n<=0)continue;
                string k=MaterialKey(mat); int old;totals.TryGetValue(k,out old);totals[k]=old+n;
            }
            var selected=new Dictionary<string,int>();
            for(int i=0;i<use.Count;i++){var m=use[i];if(Int(Read(m,"fish_id"))>=0){string k=MaterialKey(m);if(!selected.ContainsKey(k))selected[k]=i;}}
            var current=new int[6];
            string[] fields={"CharmHp","CharmAtk","CharmVit","CharmTec","CharmEye","CharmLuc"};
            for(int i=0;i<6;i++)current[i]=Int(Read(player,fields[i]));
            string id=level+"|"+gold+"|"+cfg.focus+"|"+cfg.goldReserve+"|"+String.Join(",",cfg.reserves.OrderBy(r=>r.key).Select(r=>r.key+"="+r.qty))+"|"+String.Join(",",totals.OrderBy(r=>r.Key).Select(r=>r.Key+"="+r.Value));
            if(hookFingerprint!=id){
                var fishData=(IList)Read(window,"m_fish_data");
                var candidates=new List<HookMaterial>();
                string[] stats={"charm_hp","charm_power","charm_guts","charm_tec","charm_eye","charm_luc"};
                foreach(var pair in totals){
                    var key=pair.Key.Split(':');int fish=int.Parse(key[0]),mat=int.Parse(key[1]);
                    if(fish<0||fish>=fishData.Count||mat<0)continue;
                    var v=new int[6];bool valid=true;
                    for(int j=0;j<6;j++){var a=(int[])Read(fishData[fish],stats[j]);if(mat>=a.Length){valid=false;break;}v[j]=a[mat];}
                    if(valid)candidates.Add(new HookMaterial{Fish=fish,Mat=mat,Qty=pair.Value,Stats=v});
                }
                hookPlan=HookPolicy.Best(candidates,cfg,capacity,gold,ReadIntArray(window,"m_HookLV"),ReadIntArray(window,"m_HookGold"));
                // The game rejects crafting when the hook collection is full.
                var charmList=(IList)Read(Read(window,"m_ToolListWindow"),"m_GetCharmData");
                int charmCount=0;foreach(var charm in charmList)if(Bool(Read(charm,"get")))charmCount++;
                hookInventoryFull=charmCount>=630;
                hookFingerprint=id;
            }
            if(hookInventoryFull){State("Hook inventory full");return;}
            if(hookPlan==null){State("No affordable unreserved hook materials");return;}
            var plan=hookPlan;
            var order=plan.Items.Select((m,i)=>new{m.Key,Number=i+1}).ToDictionary(x=>x.Key,x=>x.Number);
            bool wrong=selected.Keys.Any(k=>!order.ContainsKey(k));
            var locations=new Dictionary<string,int>();
            for(int i=0;i<view.Count;i++){
                var mat=view[i];string k=MaterialKey(mat);
                if(!order.ContainsKey(k)||locations.ContainsKey(k))continue;
                if(Int(Read(mat,"num"))>0||selected.ContainsKey(k))locations[k]=i;
            }
            int offset=page*slots.Length;
            var drawn=new HashSet<string>();
            var icons=(Array)Read(window,"m_HookBtnIcons");
            if(page>=0)for(int i=0;i<slots.Length&&offset+i<view.Count;i++){
                var mat=view[offset+i];string k=MaterialKey(mat);int number;
                var icon=icons.GetValue(i) as Behaviour;if(!icon||!icon.enabled)continue;
                if(!order.TryGetValue(k,out number)||drawn.Contains(k))continue;
                bool chosen=selected.ContainsKey(k);
                if(!chosen&&(Int(Read(mat,"num"))<=0||((GameObject)guards.GetValue(i)).activeSelf))continue;
                if(chosen||(!wrong&&selected.Count<capacity)){hookMarks.Add(new HookMark{Rect=slots[i],Number=number,Selected=chosen});drawn.Add(k);}
            }
            var images=(Array)Read(window,"m_MatImages");
            foreach(var kv in selected){int number;if(order.TryGetValue(kv.Key,out number)&&kv.Value<images.Length){
                var image=images.GetValue(kv.Value) as Component;
                if(image)hookMarks.Add(new HookMark{Rect=image.transform as RectTransform,Number=number,Selected=true});
            }}
            double delta=plan.Score-HookPolicy.Current(current,HookPolicy.Weights[cfg.focus]);
            string[] names={"HP","PWR","GUT","TEC","EYE","LCK"};
            string ranges=String.Join("   ",plan.Rolls.Select((r,i)=>names[i]+" "+r.Min+"–"+r.Max+" (now "+current[i]+")"));
            string pages=String.Join("  ",order.OrderBy(x=>x.Value).Select(x=>"#"+x.Value+(selected.ContainsKey(x.Key)?" OK":locations.ContainsKey(x.Key)?" p"+(locations[x.Key]/slots.Length+1):" ?")));
            hookSummary=ranges+"  |  "+pages;
            State((wrong?"Reset incorrect materials | ":selected.Count==plan.Items.Length?"Recipe ready | ":"Select numbered materials | ")+plan.Gold+" G · "+(delta>=0?"+":"")+delta.ToString("0.0",CultureInfo.InvariantCulture)+" score · "+cfg.focus+(plan.Limited?" · search capped":""));
        }
        void BeginPoll() {
            fetching=true;
            int id=generation;
            ThreadPool.QueueUserWorkItem(_=>{
                var result=new FetchResult{Generation=id};
                try { result.Body=LoopbackTransport.Get(); }
                catch(Exception ex) { result.Error=ex.GetType().Name+": "+ex.Message; }
                lock(resultLock) completed=result;
            });
        }
        // Apply the worker's response only on the main Unity thread.
        void ConsumeResult(float now) {
            FetchResult result;
            lock(resultLock) { result=completed; completed=null; }
            if(result==null)return;
            fetching=false;
            if(!menuOpen || result.Generation!=generation)return;
            if(result.Error!=null) {
                advice=null; Clear();
                connectionStatus="Connection failed (see BepInEx log)";
                if(now>=nextError) { nextError=now+10f; Logger.LogWarning("Tracker connection: "+result.Error); }
                return;
            }
            Advice parsed=null;
            try { parsed=AdviceJson.Parse(result.Body); }
            catch(Exception ex) { Logger.LogWarning("Advisor JSON: "+ex.Message); advice=null; Clear(); connectionStatus="Tracker JSON: "+ex.Message; return; }
            if(parsed==null) { advice=null; Clear(); connectionStatus="Tracker JSON unreadable"; return; }
            if(!parsed.valid) { advice=null; Clear(); connectionStatus="Tracker reports no valid advice — save/sync"; return; }
            if(parsed.context==null || parsed.rows==null || parsed.version!=1) {
                advice=null; Clear(); connectionStatus="Tracker response missing context"; return;
            }
            advice=parsed; adviceTime=now; nextModel=0;
            connectionStatus="Tracker response expired — waiting";
        }
        // Native Unity IMGUI: no window capture, no game UI writes, no raycastable objects.
        void OnGUI() {
            DrawFishSafely();
            DrawRodStatus();
            if(!menuOpen || !enabledOverlay || !window || !window.gameObject.activeInHierarchy ||
               (windowGroup && windowGroup.alpha<0.98f) || Event.current.type!=EventType.Repaint) return;
            int previousDepth=GUI.depth; Color previousColor=GUI.color;
            try {
                GUI.depth=-1000;
                if(labelStyle==null) {
                    labelStyle=new GUIStyle(GUI.skin.label); labelStyle.alignment=TextAnchor.MiddleCenter; labelStyle.fontStyle=FontStyle.Bold; labelStyle.normal.textColor=Color.white;
                    statusStyle=new GUIStyle(labelStyle); statusStyle.alignment=TextAnchor.MiddleCenter;
                }
                if(menuKind==1&&slots!=null) foreach(var pair in marks) {
                    if(pair.Key<0 || pair.Key>=slots.Length)continue;
                    var s=slots[pair.Key];
                    if(!s || !s.gameObject.activeInHierarchy)continue;
                    Rect rect;
                    if(!ScreenRect(s,out rect))continue;
                    float line=Mathf.Clamp(rect.width*0.045f,2f,5f);
                    Color green=new Color(0.23f,1f,0.35f,1f);
                    Draw(new Rect(rect.x,rect.y,rect.width,line),green);
                    Draw(new Rect(rect.x,rect.yMax-line,rect.width,line),green);
                    Draw(new Rect(rect.x,rect.y,line,rect.height),green);
                    Draw(new Rect(rect.xMax-line,rect.y,line,rect.height),green);
                    float h=Mathf.Clamp(rect.height*0.23f,14f,32f);
                    Rect caption=new Rect(rect.x+line,rect.y+line,rect.width-2*line,h);
                    Draw(caption,new Color(0.02f,0.16f,0.06f,0.94f));
                    labelStyle.fontSize=Mathf.Clamp((int)(h*0.69f),9,21);
                    GUI.color=Color.white;
                    GUI.Label(caption,"SELL "+pair.Value,labelStyle);
                }
                if(menuKind==2)foreach(var mark in hookMarks){
                    if(!mark.Rect||!mark.Rect.gameObject.activeInHierarchy)continue;
                    Rect rect;if(!ScreenRect(mark.Rect,out rect))continue;
                    float line=Mathf.Clamp(rect.width*.045f,2f,5f);
                    Color color=mark.Selected?new Color(1f,.79f,.25f,1f):new Color(.23f,1f,.35f,1f);
                    Draw(new Rect(rect.x,rect.y,rect.width,line),color);
                    Draw(new Rect(rect.x,rect.yMax-line,rect.width,line),color);
                    Draw(new Rect(rect.x,rect.y,line,rect.height),color);
                    Draw(new Rect(rect.xMax-line,rect.y,line,rect.height),color);
                    float h=Mathf.Clamp(rect.height*.23f,14f,32f);
                    Rect caption=new Rect(rect.x+line,rect.y+line,rect.width-2*line,h);
                    Draw(caption,new Color(.02f,.13f,.06f,.94f));GUI.color=Color.white;
                    labelStyle.fontSize=Mathf.Clamp((int)(h*.69f),9,21);
                    GUI.Label(caption,(mark.Selected?"OK ":"#")+mark.Number,labelStyle);
                }
                float sh=Mathf.Clamp(Screen.height*0.032f,20f,36f);
                Rect info=menuKind==2?new Rect(Screen.width*.08f,4,Screen.width*.84f,sh):new Rect(Screen.width*.25f,4,Screen.width*.50f,sh);
                Draw(info,new Color(0.01f,0.07f,0.08f,0.84f));
                GUI.color=Color.white;
                statusStyle.fontSize=Mathf.Clamp((int)(sh*0.47f),11,18);
                GUI.Label(info,(menuKind==2?"Hook Advisor · ":"Sell Advisor · ")+status+(menuKind==2?" · F8":" · F8/F9"),statusStyle);
                if(menuKind==2&&!String.IsNullOrEmpty(hookSummary)){
                    Rect detail=new Rect(info.x,info.yMax,info.width,sh);
                    Draw(detail,new Color(.01f,.07f,.08f,.90f));GUI.color=Color.white;
                    statusStyle.fontSize=Mathf.Clamp((int)(sh*.38f),9,15);
                    GUI.Label(detail,hookSummary,statusStyle);
                }
            } catch(Exception) { /* A closing/rebuilding canvas can disappear during repaint. */ }
            finally { GUI.color=previousColor; GUI.depth=previousDepth; }
        }
        bool ScreenRect(RectTransform slot,out Rect result) {
            result=new Rect();
            var canvas=slot.GetComponentInParent<Canvas>();
            if(!canvas)return false;
            canvas=canvas.rootCanvas;
            Camera cam=canvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if(canvas.renderMode!=RenderMode.ScreenSpaceOverlay && !cam)return false;
            slot.GetWorldCorners(corners);
            float minX=float.PositiveInfinity,minY=float.PositiveInfinity,maxX=float.NegativeInfinity,maxY=float.NegativeInfinity;
            foreach(var v in corners) {
                Vector2 p=RectTransformUtility.WorldToScreenPoint(cam,v);
                float y=Screen.height-p.y;
                minX=Mathf.Min(minX,p.x); maxX=Mathf.Max(maxX,p.x); minY=Mathf.Min(minY,y); maxY=Mathf.Max(maxY,y);
            }
            if(minX<0 || minY<0 || maxX>Screen.width+1 || maxY>Screen.height+1 || maxX-minX<12 || maxY-minY<12)return false;
            result=Rect.MinMaxRect(minX,minY,maxX,maxY); return true;
        }
        static void Draw(Rect r,Color color) { GUI.color=color; GUI.DrawTexture(r,Texture2D.whiteTexture); }
        void OnDisable() { fishReady=false; menuOpen=false; generation++; Clear(); advice=null; }
    }
}
