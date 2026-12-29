using System;
using System.Linq;
using System.Collections.Generic;

namespace SeaFantasySellAdvisor {
    public sealed class FarmDrop {
        public readonly int Slot; public readonly string Name; public readonly double Rate;
        public FarmDrop(int slot,string name,double rate){Slot=slot;Name=name;Rate=rate;}
    }
    public sealed class FishInfo {
        public readonly string Name; public readonly int Hp,Xp; public readonly FarmDrop[] Drops;
        public FishInfo(string name,int hp,int xp,FarmDrop[] drops){Name=name;Hp=hp;Xp=xp;Drops=drops;}
    }
    public sealed class FarmNeed {
        public readonly int Fish,Slot,Qty;
        public FarmNeed(int fish,int slot,int qty){Fish=fish;Slot=slot;Qty=qty;}
        public string Key{get{return Fish+":"+Slot;}}
        public string Name{get{return FarmCatalog.Fish[Fish].Drops.First(d=>d.Slot==Slot).Name;}}
    }
    public sealed class FarmRod {
        public readonly string Name; public readonly int Prev,Cost; public readonly FarmNeed[] Recipe;
        public FarmRod(string name,int prev,int cost,FarmNeed[] recipe){Name=name;Prev=prev;Cost=cost;Recipe=recipe;}
    }
    public sealed class FarmPin { public int Slot,Rod; public Dictionary<string,int> KeepTargets; }
    public sealed class FarmLine {
        public FarmNeed Need; public int Have;
        public int Missing{get{return Math.Max(0,Need.Qty-Have);}}
    }
    public sealed class FarmPlan {
        public int Rod; public bool Owned,Blocked; public int Gold; public string Next,BlockName;
        public FarmLine[] Lines;
        public bool Needs(int fish){return Lines.Any(l=>l.Need.Fish==fish&&l.Missing>0);}
    }
    public static class FarmPolicy {
        public static int? KeepTarget(string key,Dictionary<string,int> targets,FarmPlan plan) {
            int target;
            int? actual=targets!=null&&targets.TryGetValue(key,out target)?(int?)target:null;
            var pinned=plan==null?null:plan.Lines.FirstOrDefault(l=>l.Need.Key==key);
            // A live prerequisite can require more than the saved recommendation.
            if(actual.HasValue&&pinned!=null)actual=Math.Max(actual.Value,pinned.Need.Qty);
            return actual;
        }
        public static string CountText(int have,int? target){ return have+" ("+(target.HasValue?target.Value.ToString():"?")+")"; }

        public static FarmPlan Build(int rod,HashSet<int> owned,Dictionary<string,int> inventory) {
            if(rod<0||rod>=FarmCatalog.Rods.Length||FarmCatalog.Rods[rod].Cost<0)return null;
            var p=new FarmPlan{Rod=rod,Owned=owned.Contains(rod),Lines=new FarmLine[0]};
            if(p.Owned)return p;
            var path=new List<FarmRod>();var seen=new HashSet<int>();
            int current=rod;
            while(current>=0&&!owned.Contains(current)){
                if(current>=FarmCatalog.Rods.Length||!seen.Add(current)){p.Blocked=true;p.BlockName="Unknown prerequisite";break;}
                var r=FarmCatalog.Rods[current];
                if(r.Cost<0){p.Blocked=true;p.BlockName=r.Name;break;}
                path.Add(r);p.Gold+=r.Cost;current=r.Prev;
            }
            path.Reverse();p.Next=path.Count>0?path[0].Name:null;
            var needs=new Dictionary<string,FarmNeed>();
            foreach(var step in path)foreach(var n in step.Recipe){
                FarmNeed old;needs.TryGetValue(n.Key,out old);
                needs[n.Key]=new FarmNeed(n.Fish,n.Slot,n.Qty+(old==null?0:old.Qty));
            }
            p.Lines=needs.Values.Select(n=>{int have;inventory.TryGetValue(n.Key,out have);return new FarmLine{Need=n,Have=have};}).OrderByDescending(l=>l.Missing>0).ThenBy(l=>l.Need.Name).ToArray();
            return p;
        }
    }
}
