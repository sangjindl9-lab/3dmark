// 문제 진단: 판매 부진·생산 차질의 원인을 실제 시뮬레이션 기록에서 찾아 설명합니다.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Eum.Engine
{
    public enum Severity { High, Mid, Low }

    public sealed class Issue
    {
        public Severity Severity;
        public string Code;
        public string Text;
        public NavTarget Nav;
    }

    public sealed class RivalStats
    {
        public int Count;
        public double AvgPrice, AvgQuality;
    }

    public static class Diagnostics
    {
        public static RivalStats Rivals(GameState s, Building b, ProductId p, double radius = 16)
        {
            var (cx, cy) = Placement.Center(b);
            double wSum = 0, priceSum = 0, qSum = 0;
            int n = 0;
            foreach (var o in s.Buildings)
            {
                var l = o.Listings[(int)p];
                if (o.Type != BuildingType.Store || o.Owner == b.Owner || o.Status != BuildingStatus.Active || l == null || !l.Enabled) continue;
                var (ox, oy) = Placement.Center(o);
                double d = Math.Abs(ox - cx) + Math.Abs(oy - cy);
                if (d > radius) continue;
                double w = Math.Exp(-d / 8);
                wSum += w;
                priceSum += w * l.Price;
                double q = o.Inv[(int)p]?.Quality ?? 0;
                qSum += w * (q > 0 ? q : 40);
                n++;
            }
            return n == 0 ? null : new RivalStats { Count = n, AvgPrice = priceSum / wSum, AvgQuality = qSum / wSum };
        }

        public static double AverageStoreCatchment(GameState s, ProductId p)
        {
            var stores = s.Buildings.Where(b => b.Type == BuildingType.Store).ToList();
            return stores.Count == 0 ? 0 : stores.Average(b => Demand.CatchmentAt(s, p, b.X + 1, b.Y + 1));
        }

        static Issue I(Severity sev, string code, string text, NavTarget nav = null) => new Issue { Severity = sev, Code = code, Text = text, Nav = nav };

        public static List<Issue> StoreProduct(GameState s, Building b, ProductId p)
        {
            var o = new List<Issue>();
            var def = Products.Get(p);
            string name = def.Name;
            var l = b.Listings[(int)p];
            var toPrice = new NavTarget(Panel.Building, b.Id, (int)p);
            var toSupply = new NavTarget(Panel.Supply, b.Id, (int)p);
            if (l == null || !l.Enabled) { o.Add(I(Severity.Low, "notListed", $"{name}을(를) 판매하지 않도록 설정되어 있습니다", toPrice)); return o; }
            if (b.Status != BuildingStatus.Active) { o.Add(I(Severity.Low, "construction", "건설 중입니다")); return o; }
            var contracts = s.Contracts.Where(k => k.Active && k.Buyer.IsBuilding && k.Buyer.Id == b.Id && k.Product == p).ToList();
            int stock = Inventory.Qty(b, p);
            int inbound = s.Shipments.Where(x => x.To.IsBuilding && x.To.Id == b.Id && x.Product == p).Sum(x => x.Qty);
            if (contracts.Count == 0 && stock == 0 && inbound == 0)
                o.Add(I(Severity.High, "noSupply", $"{name} 공급 계약이 없어 팔 물건이 없습니다", toSupply));
            int dem = StateUtil.SumHist(b, d => d.Demand, p), lost = StateUtil.SumHist(b, d => d.Lost, p), sold = StateUtil.SumHist(b, d => d.Sold, p);
            if (dem > 0 && (double)lost / dem > 0.1)
                o.Add(I((double)lost / dem > 0.3 ? Severity.High : Severity.Mid, "stockout",
                    $"품절로 최근 7일 {lost:#,0}{def.Unit}의 판매 기회를 놓쳤습니다(수요의 {100.0 * lost / dem:0}%). 계약 수량을 늘리거나 주기를 줄이세요", toSupply));
            if (contracts.Any(k => s.Day - k.LastShortageDay <= 7))
                o.Add(I(Severity.Mid, "supplierShort", "원재료(상품) 부족: 공급자 재고가 계약량보다 적어 일부만 출하되고 있습니다. 다른 공급자를 추가하세요", toSupply));
            var r = Rivals(s, b, p);
            if (r != null && l.Price > r.AvgPrice * 1.08)
                o.Add(I(l.Price > r.AvgPrice * 1.25 ? Severity.High : Severity.Mid, "priceHigh",
                    $"경쟁사보다 높은 가격: 주변 경쟁 매장 평균 {r.AvgPrice:#,0}원보다 {(l.Price / r.AvgPrice - 1) * 100:0}% 비쌉니다", toPrice));
            double myQ = b.Inv[(int)p]?.Quality ?? 40;
            if (r != null && myQ < r.AvgQuality - 10)
                o.Add(I(Severity.Mid, "qualityLow", $"품질 열세: 내 상품 품질 {myQ:0} vs 경쟁 {r.AvgQuality:0}. 고품질 공급자나 연구개발을 검토하세요", toSupply));
            double uc = Inventory.UnitCost(b, p);
            if (uc > 0 && l.Price < uc)
                o.Add(I(Severity.High, "belowCost", $"판매가({l.Price:#,0}원)가 단위 원가({uc:#,0}원)보다 낮아 팔수록 손해입니다", toPrice));
            double avgC = AverageStoreCatchment(s, p), myC = Demand.CatchmentAt(s, p, b.X + 1, b.Y + 1);
            if (avgC > 0 && myC < avgC * 0.6)
                o.Add(I(Severity.Mid, "lowTraffic", $"낮은 상권 수요: 이 입지의 잠재 고객은 도시 매장 평균의 {100 * myC / avgC:0}%입니다", new NavTarget(Panel.Market, -1, (int)p)));
            var pl = b.PlLast ?? b.PlMonth;
            long rev = -pl[(int)Account.Revenue];
            if (rev > 0 && (double)pl[(int)Account.Transport] / rev > 0.12)
                o.Add(I(Severity.Mid, "freightHigh", $"과도한 운송비: 운송비가 매출의 {100.0 * pl[(int)Account.Transport] / rev:0}%입니다. 가까운 공급자·물류센터·대량 주문(트럭 적재율)을 검토하세요", toSupply));
            if (rev > 0 && (double)pl[(int)Account.Rent] / rev > 0.25)
                o.Add(I(Severity.Low, "rentHigh", $"임대료 부담: 임대료가 매출의 {100.0 * pl[(int)Account.Rent] / rev:0}%입니다", new NavTarget(Panel.Building, b.Id)));
            double avg = sold / 7.0;
            if (avg > 0 && stock / avg > 12)
                o.Add(I(Severity.Low, "overstock", $"재고 과다: 현재 재고는 약 {stock / avg:0}일 판매분입니다. 주문량을 줄이거나 가격을 낮추세요", toSupply));
            if (dem > 0 && sold == 0 && stock > 0)
                o.Add(I(Severity.High, "noSales", "재고가 있는데도 팔리지 않습니다. 가격·품질을 경쟁사와 비교하세요", toPrice));
            return o;
        }

        public static List<Issue> ForBuilding(GameState s, Building b)
        {
            var o = new List<Issue>();
            if (b.Type == BuildingType.Store)
            {
                foreach (var p in Products.Consumer)
                    if (b.Listings[(int)p] != null)
                        foreach (var i in StoreProduct(s, b, p)) { i.Text = $"[{Products.Get(p).Name}] {i.Text}"; o.Add(i); }
                return o;
            }
            if (b.Status != BuildingStatus.Active || b.Def.Recipe == null) return o;
            var recent = b.Hist.Skip(Math.Max(0, b.Hist.Count - 7)).ToList();
            int inputDays = recent.Count(h => h.Limit == ProductionLimit.Input);
            int spaceDays = recent.Count(h => h.Limit == ProductionLimit.Space);
            var nav = new NavTarget(Panel.Supply, b.Id);
            if (inputDays >= 2) o.Add(I(Severity.High, "inputShort", $"원재료 부족: 최근 7일 중 {inputDays}일 원재료가 모자라 생산이 줄었습니다", nav));
            if (spaceDays >= 2) o.Add(I(Severity.High, "full", "보관 공간 부족: 완제품이 쌓여 생산이 멈췄습니다. 출하 계약을 추가하거나 가동률을 낮추세요", nav));
            if (!s.Contracts.Any(k => k.Seller.IsBuilding && k.Seller.Id == b.Id))
                o.Add(I(Severity.Mid, "noOutlet", "출하 계약이 없습니다. 생산품을 보낼 곳(자사 공장·매장·외부 매입처)을 지정하세요", nav));
            return o;
        }
    }
}
