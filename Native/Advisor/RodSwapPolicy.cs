using System;
using System.Collections.Generic;
using System.Linq;

namespace SeaFantasySellAdvisor {
    public sealed class RodCandidate {
        public int Id; public int[] Stats;
    }
    public sealed class RodTarget {
        public int Id,Hp,Defense,Attack; public double Width,Timer;
        public bool Gimmick;
    }
    public sealed class RodPick {
        public int Id; public double Score,Seconds; public string Reason;
    }
    // Policy estimates relative catch effort; no game state or Unity dependency.
    public static class RodSwapPolicy {
        static double Clamp(double n,double lo,double hi){return Math.Max(lo,Math.Min(hi,n));}
        static double Damage(double attack,double defense){return Math.Max(1,attack*attack/Math.Max(1,attack+defense));}
        public static RodPick Evaluate(RodCandidate r,RodTarget fish,int[] other,int hp,double crit,bool allowClamp) {
            int id=r.Id;
            if(id<0||id>=FarmCatalog.Rods.Length||r.Stats==null||r.Stats.Length!=6||other.Length!=6)return null;
            // Frog Rod is a hard requirement for fish 26; Kong's downside is deliberately not auto-selected.
            if((fish.Id==26)!=(id==15)||id==65||id==63)return null;
            var s=r.Stats.Select((v,i)=>Math.Max(0,v+other[i])).ToArray();
            if(!allowClamp&&s[0]<hp)return null;
            double attack=Math.Max(1,s[1]),def=Math.Max(0,fish.Defense);
            double critScale=id==33?1.2:id==48?1.5:id==58?(fish.Id==142?1.6:1.4):1;
            double normalScale=id==49?1.5:1, gimmick=fish.Gimmick?(id==62?2:(id==36||id==45||id==46)?1.2:1):1;
            if(id==64)def*=.75;
            // Verified game's A²/(A+VIT), with mean critical multiplier 2.5.
            double dmg=(1-crit)*Damage(attack*normalScale*gimmick,def)+crit*Damage(attack*2.5*critScale*gimmick,def);
            double opening=id==47?Math.Floor(attack/2):id==61?attack:0;
            if(fish.Id==102){dmg=1;opening=opening>0?1:0;}
            double poison=fish.Id==102||fish.Id==26?0:id==42?6:id==55?60:0;
            double remaining=Math.Max(0,fish.Hp-opening);
            double tech=Clamp((.55+fish.Width*.35)+s[3]*.002, .20,.98);
            if(id==16||id==24||id==43||id==57)tech=Clamp(tech+.06,.20,.98);
            if(id==54||id==51||id==58)tech=Clamp(tech+.035,.20,.98);
            double hits=Math.Max(1,Math.Ceiling(remaining/Math.Max(1,dmg)));
            double insta=!fish.Gimmick?(id==53?.15:id==59?.30:0):0;
            if(insta>0)hits=(1-Math.Pow(1-insta,hits))/insta;
            double seconds=remaining<=0?.15:Math.Max(.5,Math.Min(hits/tech,remaining/(Math.Max(1,dmg)*tech+poison)));
            // All six stats: attack/tech in catch estimate; HP, guts, eyesight and luck in tradeoff terms.
            double danger=Clamp(fish.Attack/Math.Max(20.0,hp),0,3);
            double score=-Math.Log(.5+seconds)*45+8*Math.Log(1+s[0]/40.0)+
                (6+3*danger)*Math.Log(1+s[2]/10.0)+5*Math.Log(1+s[4]/10.0)+
                6*Math.Log(1+s[5]/20.0)+5*Math.Log(1+s[3]/15.0);
            if(fish.Timer>0&&seconds>fish.Timer)score-=Math.Min(12,seconds/fish.Timer*2*danger);
            if(id==18||id==19||id==23)score+=danger*2;
            if(id==21||id==32||id==50||id==56)score+=2.5;
            if(id==41)score+=1.5*danger;
            string reason=fish.Id==26?"Required Frog Rod":remaining<=0?"Opening damage":poison>0&&fish.Defense>=10000?"Metal: periodic damage":
                fish.Gimmick&&gimmick>1?"Gimmick damage x"+gimmick.ToString("0.#",System.Globalization.CultureInfo.InvariantCulture):
                fish.Id==102?"Godfrog: 1 damage per hit":insta>0?"Normal fish: instant-kill chance":"Damage, timing and survival";
            return new RodPick{Id=id,Score=score,Seconds=seconds,Reason=reason};
        }
        public static RodPick BestForCrown(IEnumerable<RodCandidate> rods,RodTarget fish,int[] other,int hp,int current,double crit,bool allowClamp,bool missing,int story) {
            var owned=rods.ToList();
            if(missing&&CrownPolicy.CanBoost(fish.Id,story)) {
                // Rank only compatible owned rods passing the ordinary HP guard.
                // Crown bonus takes precedence over general catch effort; never
                // bypass the mandatory Frog Rod or invent an unowned option.
                var boosted=owned.Where(r=>CrownPolicy.RodBonus(r.Id)>0)
                    .Select(r=>Evaluate(r,fish,other,hp,crit,allowClamp)).Where(p=>p!=null)
                    .OrderByDescending(p=>CrownPolicy.RodBonus(p.Id)).ThenByDescending(p=>p.Score).FirstOrDefault();
                if(boosted!=null) {
                    boosted.Reason="Crown chance +"+CrownPolicy.RodBonus(boosted.Id)+"%";
                    return boosted;
                }
            }
            return Best(owned,fish,other,hp,current,crit,allowClamp);
        }
        public static RodPick Best(IEnumerable<RodCandidate> rods,RodTarget fish,int[] other,int hp,int current,double crit,bool allowClamp){
            var list=rods.Select(r=>Evaluate(r,fish,other,hp,crit,allowClamp)).Where(p=>p!=null).OrderByDescending(p=>p.Score).ThenBy(p=>p.Id==current?0:1).ThenBy(p=>p.Id).ToList();
            if(list.Count==0)return null;
            // Rockarmy has 10,000 defense but only 85 HP. An owned, HP-safe
            // Sword specialist that can finish it on the opening hit beats normal tackle.
            if(fish.Id==114){
                var kill=list.Where(p=>(p.Id==47||p.Id==61)&&p.Seconds<=.15).OrderByDescending(p=>p.Id==current).ThenByDescending(p=>p.Score).FirstOrDefault();
                if(kill!=null)return kill;
            }
            var equipped=list.FirstOrDefault(p=>p.Id==current);
            // Avoid marginal swaps. A hard-required rod or unscored current has no stay bonus.
            return equipped!=null&&list[0].Score-equipped.Score<2.0?equipped:list[0];
        }
    }
    public static class RodCastGate {
        public static bool Input(bool waiting,bool hooked,bool throwing,bool busy,bool busyFishing,bool validMarker) {
            return !waiting&&!hooked&&!throwing&&!busy&&!busyFishing&&validMarker;
        }
        public static bool Animation(bool waiting,bool hooked,bool throwing,bool fishOn) {
            return waiting&&!hooked&&!throwing&&!fishOn;
        }
        public static bool BeforeBite(bool waiting,bool hooked,bool forced) {
            return waiting&&!hooked&&!forced;
        }
    }
    public sealed class RodSwapSession {
        public int Original=-1,Applied=-1; public bool HitChecked,CastChecked;
        public bool Active {get{return Original>=0;}}
        public void AppliedRod(int before,int after){if(!Active)Original=before;Applied=after;}
        public bool ManualChanged(int current){return Active&&current!=Applied;}
        public void Reset(){Original=Applied=-1;HitChecked=CastChecked=false;}
    }
}
