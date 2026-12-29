using System;
using System.Collections.Generic;
using System.Linq;
namespace SeaFantasySellAdvisor {
    public sealed class HookMaterial {
        public int Fish, Mat, Qty; public int[] Stats;
        public string Key {get{return Fish+":"+Mat;}}
    }
    public sealed class HookRoll {public int Min,Max;public double Avg;}
    public sealed class HookPlan {public HookMaterial[] Items;public int Gold;public double Score;public HookRoll[] Rolls;public string Key;public bool Limited;}
    public static class HookPolicy {
        public static readonly Dictionary<string,double[]> Weights=new Dictionary<string,double[]> {
            {"progress",new[]{.04,1,.16,.62,.05,.15}},{"damage",new[]{0d,1,0,.12,0,0}},
            {"precision",new[]{.015,.4,.08,1,.03,.04}},{"farm",new[]{.02,.25,.06,.35,.05,1}},
            {"defense",new[]{.17,.35,1,.25,.16,.05}}
        };
        static readonly int[] Caps={120,100,100,100,100,100};
        static readonly HookRoll[,] Cache=BuildCache();
        static HookRoll[,] BuildCache(){var a=new HookRoll[6,301];for(int i=0;i<6;i++)for(int j=0;j<=300;j++)a[i,j]=Roll(j,i);return a;}
        static int Clamp(int n,int cap){return Math.Min(cap,Math.Max(0,n));}
        public static HookRoll Roll(int v,int i){
            if(v<=0)return new HookRoll();
            int d=v<=(i==0?10:6)?2:v<=(i==0?20:12)?4:6;double total=0;
            for(int x=-d;x<d;x++)total+=Clamp(v+x,Caps[i]);
            return new HookRoll{Min=Clamp(v-d,Caps[i]),Max=Clamp(v+d-1,Caps[i]),Avg=total/(d*2)};
        }
        public static double Current(int[] v,double[] w){double n=0;for(int i=0;i<6;i++)n+=v[i]*w[i];return n;}
        static double Expected(int[] v,double[] w){double n=0;for(int i=0;i<6;i++)n+=w[i]*(v[i]<=300?Cache[i,v[i]].Avg:Roll(v[i],i).Avg);return n;}
        static int Cost(int[] v,int[] tiers,int[] gold){int n=v[0]/10;for(int i=1;i<6;i++)n+=v[i];int k=0;foreach(int t in tiers)if(n>=t)k++;return gold[k];}
        static int[] Add(int[] a,int[] b){var n=new int[6];for(int i=0;i<6;i++)n[i]=a[i]+b[i];return n;}
        public static HookPlan Best(IEnumerable<HookMaterial> all, HookConfig cfg,int slots,int gold,int[] tiers,int[] costs){
            if(cfg==null || cfg.reserves==null || !Weights.ContainsKey(cfg.focus) || slots<1||slots>6||gold<0||tiers.Length+1!=costs.Length||costs.Length==0)return null;
            int budget=Math.Max(0,gold-cfg.goldReserve);if(budget<costs[0])return null;
            var w=Weights[cfg.focus];var reserves=cfg.reserves.ToDictionary(r=>r.key,r=>r.qty);
            var groups=all.Where(m=>m.Qty>0&&m.Stats!=null&&m.Stats.Length==6&&m.Stats.All(x=>x>=0)&&m.Stats.Any(x=>x>0)&&m.Qty>(reserves.ContainsKey(m.Key)?reserves[m.Key]:0))
                .OrderBy(m=>m.Fish).ThenBy(m=>m.Mat).GroupBy(m=>m.Fish)
                .Select(g=>g.OrderByDescending(m=>Expected(m.Stats,w)).ToArray())
                .OrderByDescending(g=>Expected(g[0].Stats,w)).ToArray();
            int count=groups.Length;if(count==0)return null;
            var max=new int[count+1,slots+1,6];
            for(int i=count-1;i>=0;i--)for(int k=1;k<=slots;k++)for(int j=0;j<6;j++)
                max[i,k,j]=Math.Max(max[i+1,k,j],max[i+1,k-1,j]+groups[i].Max(m=>m.Stats[j]));
            HookPlan best=null;var chosen=new List<HookMaterial>();int visits=0;bool limited=false;
            Func<int,int,int[],double> bound=(start,rem,v)=>{
                var n=new int[6];for(int j=0;j<6;j++)n[j]=v[j]+max[start,rem,j];return Expected(n,w);
            };
            Action<int,int[]> search=null;
            search=(start,v)=>{
                if(++visits>120000){limited=true;return;}
                int price=Cost(v,tiers,costs);if(price>budget)return;
                if(chosen.Count>0){
                    double score=Expected(v,w);string key=String.Join(",",chosen.Select(m=>m.Key).OrderBy(x=>x,StringComparer.Ordinal));
                    if(best==null||score>best.Score||score==best.Score&&(price<best.Gold||price==best.Gold&&(chosen.Count<best.Items.Length||chosen.Count==best.Items.Length&&StringComparer.Ordinal.Compare(key,best.Key)<0)))
                        best=new HookPlan{Items=chosen.ToArray(),Gold=price,Score=score,Key=key,Rolls=v.Select((x,j)=>Roll(x,j)).ToArray()};
                }
                int rem=slots-chosen.Count;if(rem==0||start==count)return;
                if(best!=null&&bound(start,rem,v)<best.Score-1e-9)return;
                for(int i=start;i<count&&!limited;i++){
                    if(best!=null&&bound(i,rem,v)<best.Score-1e-9)break;
                    foreach(var m in groups[i]){chosen.Add(m);search(i+1,Add(v,m.Stats));chosen.RemoveAt(chosen.Count-1);if(limited)break;}
                }
            };
            search(0,new int[6]);if(best!=null)best.Limited=limited;return best;
        }
    }
}
