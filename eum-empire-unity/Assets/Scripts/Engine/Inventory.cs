// 재고: 수량 + 총원가(이동평균) + 평균 품질. 전량 출고 시 남은 원가를 모두 가져가 원가가 보존됩니다.
using System;

namespace Eum.Engine
{
    public static class Inventory
    {
        public static int Qty(Building b, ProductId p) => b.Inv[(int)p]?.Qty ?? 0;

        public static int Total(Building b)
        {
            int s = 0;
            foreach (var l in b.Inv) if (l != null) s += l.Qty;
            return s;
        }

        public static int FreeSpace(Building b) => Math.Max(0, b.Def.Storage - Total(b));

        public static void Add(Building b, ProductId p, int qty, long cost, double quality)
        {
            if (qty <= 0) return;
            var lot = b.Inv[(int)p] ?? (b.Inv[(int)p] = new Lot());
            int newQty = lot.Qty + qty;
            lot.Quality = (lot.Quality * lot.Qty + quality * qty) / newQty;
            lot.Qty = newQty;
            lot.Cost += cost;
        }

        /// <summary>qty만큼 출고하고 출고분 원가·품질을 반환. 보유량 초과 요청은 예외.</summary>
        public static (long cost, double quality) Remove(Building b, ProductId p, int qty)
        {
            var lot = b.Inv[(int)p];
            if (qty <= 0) return (0, lot?.Quality ?? 0);
            if (lot == null || lot.Qty < qty) throw new InvalidOperationException($"재고 부족 출고 시도: {b.Name} {p} {qty}");
            long cost = qty == lot.Qty ? lot.Cost : Money.Round((double)lot.Cost * qty / lot.Qty);
            lot.Qty -= qty;
            lot.Cost -= cost;
            if (lot.Qty == 0) lot.Cost = 0;
            return (cost, lot.Quality);
        }

        public static double UnitCost(Building b, ProductId p)
        {
            var l = b.Inv[(int)p];
            return l != null && l.Qty > 0 ? (double)l.Cost / l.Qty : 0;
        }
    }
}
