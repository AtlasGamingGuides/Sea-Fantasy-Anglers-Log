using System;
namespace SeaFantasySellAdvisor {
    public static class CrownPolicy {
        // PUB_GetFishView rerolls size after story flag 21; these fixed-result
        // species bypass that branch. The non-achievement Mitna (#105) is excluded.
        public static bool AchievementFish(int id) {
            return (id>=0&&id<=103)||(id>=105&&id<=143);
        }
        public static bool CanBoost(int id,int story) {
            return AchievementFish(id)&&story>=21&&id!=102&&id!=103&&id!=141&&id!=142&&id!=143;
        }
        public static int RodBonus(int id) { return id==60?15:id==44?3:0; }
        // Matches MonsterFishListWindow.DetailUpdate / PUB_GetCrown / PUB_GetCrownMakai.
        public static float Threshold(int shadowSize) {
            return shadowSize==0?69f:shadowSize==1?221f:681f;
        }
        public static bool Caught(int catches,int shadowSize,float recordedMaxSize) {
            return catches>0&&!Single.IsNaN(recordedMaxSize)&&!Single.IsInfinity(recordedMaxSize)
                &&recordedMaxSize>=Threshold(shadowSize);
        }
    }
}
