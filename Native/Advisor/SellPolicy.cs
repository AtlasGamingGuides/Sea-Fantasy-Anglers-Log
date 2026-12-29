using System;
using System.Collections.Generic;
using System.Linq;

namespace SeaFantasySellAdvisor {
    [Serializable] public class AdviceRow {
        public string key, name;
        public int owned, keep, sell, gain, unitPrice;
    }
    [Serializable] public class RodCount { public int id, num; }
    [Serializable] public class SaveContext {
        public int rod, quest, craft;
        public int[] sub, hook;
        public RodCount[] rods;
    }
    [Serializable] public class HookReserve { public string key; public int qty; }
    [Serializable] public class HookConfig { public string focus; public int goldReserve; public HookReserve[] reserves; }
    [Serializable] public class Advice {
        public bool valid;
        public int version, slot;
        public string mode, signature;
        public AdviceRow[] rows;
        public SaveContext context;
        public HookConfig hook;
    }
    public class Stack {
        public string Key;
        public int Quantity;
        public Stack(string key, int quantity) { Key = key; Quantity = quantity; }
    }
    public static class SellPolicy {
        // Returns per-list-index allocations. Multiple stacks share ONE reserve.
        // Only decreases since save are accepted; new stock requires recomputation.
        public static bool Calculate(Advice advice, IList<Stack> stacks, int top, out Dictionary<int,int> allocations) {
            allocations = new Dictionary<int,int>();
            if (advice == null || !advice.valid || advice.version != 1 || advice.rows == null ||
                (advice.mode != "conservative" && advice.mode != "aggressive")) return false;
            var rows = new Dictionary<string,AdviceRow>();
            foreach (var row in advice.rows) {
                if (row == null || String.IsNullOrEmpty(row.key) || rows.ContainsKey(row.key) ||
                    row.owned < 0 || row.keep < 0 || row.sell < 0 || row.unitPrice < 0 ||
                    (long)row.keep + row.sell != row.owned || (long)row.unitPrice * row.sell != row.gain) return false;
                rows.Add(row.key,row);
            }
            var totals = new Dictionary<string,int>();
            foreach (var st in stacks) {
                if (st == null || st.Quantity < 0) return false;
                if (st.Quantity == 0) continue;
                AdviceRow r;
                if (!rows.TryGetValue(st.Key, out r)) return false;
                int amount;
                totals.TryGetValue(st.Key, out amount);
                if ((long)amount + st.Quantity > r.owned) return false;
                totals[st.Key] = amount + st.Quantity;
            }
            var candidates = advice.rows.Select((r,index) => {
                int total; totals.TryGetValue(r.key,out total);
                int sale = Math.Min(r.sell, Math.Max(0,total-r.keep));
                return new { Row=r, Quantity=sale, Order=index, Gold=(long)sale*r.unitPrice };
            }).Where(x=>x.Quantity>0 && x.Gold>0)
                .OrderByDescending(x=>x.Gold).ThenByDescending(x=>x.Quantity).ThenBy(x=>x.Order);
            var remaining = (top==0 ? candidates.AsEnumerable() : candidates.Take(top))
                .ToDictionary(x=>x.Row.key,x=>x.Quantity);
            for (int i=0;i<stacks.Count;i++) {
                int n;
                if (stacks[i].Quantity>0 && remaining.TryGetValue(stacks[i].Key,out n) && n>0) {
                    int sale=Math.Min(n,stacks[i].Quantity);
                    allocations[i]=sale;
                    remaining[stacks[i].Key]=n-sale;
                }
            }
            return true;
        }
    }
}
