using System;
using SeaFantasySellAdvisor;
class TestCrownMode {
 static void Check(bool b,string msg){if(!b)throw new Exception(msg);Console.WriteLine("PASS "+msg);}
 static RodCandidate C(int id,int hp,int power){return new RodCandidate{Id=id,Stats=new[]{hp,power,30,40,40,60}};}
 static void Main(){
  var stats=new[]{600,100,30,100,30,30};
  var normal=C(61,100,150);var white=C(44,52,12);var unicorn=C(60,70,20);var frog=C(15,80,15);
  var fish=new RodTarget{Id=4,Hp=36,Defense=5,Attack=3,Width=.65,Timer=5};
  var all=new[]{normal,white,unicorn,frog};
  Func<RodCandidate[],bool,int,int,bool,RodPick> best=(owned,missing,story,hp,clamp)=>RodSwapPolicy.BestForCrown(owned,fish,stats,hp,61,.7,clamp,missing,story);
  Check(FarmCatalog.Rods[44].Name=="White Gold Rod"&&FarmCatalog.Rods[60].Name=="Unicorn Rod","verified rod IDs");
  Check(best(all,true,21,650,false).Id==60,"missing crown: Unicorn first");
  Check(best(new[]{normal,white},true,21,650,false).Id==44,"White Gold fallback");
  Check(best(new[]{normal},true,21,650,false).Id==61,"no unowned rod suggestion");
  Check(best(all,true,21,690,false).Id==61,"no HP clamp by default");
  Check(best(all,true,21,690,true).Id==60,"explicit HP clamp setting honored");
  Check(best(all,false,21,650,false).Id==RodSwapPolicy.Best(all,fish,stats,650,61,.7,false).Id,"completed crown: ordinary ranking");
  Check(best(all,true,20,650,false).Id==RodSwapPolicy.Best(all,fish,stats,650,61,.7,false).Id,"story lock: ordinary ranking");
  fish.Id=26;Check(best(all,true,21,650,false).Id==15,"required Frog Rod");
  fish.Id=103;Check(best(all,true,21,650,false).Id==RodSwapPolicy.Best(all,fish,stats,650,61,.7,false).Id,"fixed size result: ordinary ranking");
  Check(!CrownPolicy.CanBoost(102,21)&&!CrownPolicy.CanBoost(141,21)&&!CrownPolicy.CanBoost(142,21)&&!CrownPolicy.CanBoost(143,21),"fixed-result species excluded");
  Check(!CrownPolicy.AchievementFish(104)&&!CrownPolicy.AchievementFish(-1)&&!CrownPolicy.AchievementFish(144),"achievement species range");
  Check(CrownPolicy.Caught(1,0,69)&&!CrownPolicy.Caught(1,0,68)&&!CrownPolicy.Caught(0,0,70),"crown state thresholds");
  Check(!RodCastGate.Input(true,false,false,false,false,true)&&!RodCastGate.BeforeBite(true,true,false),"cast and hooked guards");
  var swap=new RodSwapSession();swap.AppliedRod(61,60);swap.AppliedRod(60,44);
  Check(swap.Original==61&&swap.Applied==44&&swap.ManualChanged(15),"restore original and manual override");
 }
}
