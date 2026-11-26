// 수요와 판매.
// 1) 지역 총수요 = 인구 × 1인당 수요 × 소득지수^소득탄력성 → 소수점 이월로 정수화
// 2) 매장 매력도 = 접근성 × 가격 × 품질 × 브랜드 × 서비스. 외부 선택지(시외 구매·구매 포기)와 함께 로짓 배분
// 3) 최대 잔여법 정수 배분. 판매량 = min(배분 수요, 재고)
// 4) 품절 미충족 수요의 일부(SpillFraction)는 재고가 남은 다른 매장으로 이동, 나머지는 소멸
// 보장: 판매량 ≤ 재고, 총판매량 ≤ 지역 총수요 합
using System;
using System.Collections.Generic;
using static Eum.Engine.Ledger;

namespace Eum.Engine
{
    public sealed class StoreOffer
    {
        public Building B;
        public long Price;
        public double Quality, Brand, Service, X, Y;
        public int Stock;
    }

    public struct ShareSummary
    {
        public int Potential, Sold;
        public Dictionary<string, int> ByCompany;
        public double ShareOf(string id) => Sold > 0 && ByCompany.TryGetValue(id, out var v) ? (double)v / Sold : 0;
    }

    public static class Demand
    {
        public static double DistrictDemand(District d, ProductId p)
        {
            var def = Products.Get(p);
            return d.Population * def.PerCapitaDaily * Math.Pow(d.Income, def.IncomeElasticity);
        }

        public static double PriceFactor(ProductId p, long price, double sensitivity)
        {
            var def = Products.Get(p);
            return Math.Pow((double)def.RefPrice / Math.Max(1, price), def.PriceElasticity * sensitivity);
        }

        public static double QualityFactor(ProductId p, double quality, double pref) =>
            Math.Exp(Products.Get(p).QualityWeight * pref * (quality - Balance.QualityPivot) / 50);

        public static double Attraction(StoreOffer o, District d, ProductId p)
        {
            double dist = Math.Abs(o.X - d.Cx) + Math.Abs(o.Y - d.Cy);
            return Math.Exp(-dist / Balance.DistanceDecay)
                   * PriceFactor(p, o.Price, d.PriceSensitivity)
                   * QualityFactor(p, o.Quality, d.QualityPref)
                   * (1 + Balance.BrandMaxBonus * d.BrandPref * o.Brand / 100)
                   * o.Service;
        }

        /// <summary>최대 잔여법 정수 배분</summary>
        public static int[] Apportion(int total, double[] w)
        {
            var o = new int[w.Length];
            double sum = 0;
            foreach (var x in w) sum += x;
            if (total <= 0 || sum <= 0) return o;
            var fr = new List<(int i, double f)>();
            int used = 0;
            for (int i = 0; i < w.Length; i++)
            {
                double x = total * w[i] / sum;
                o[i] = (int)Math.Floor(x);
                used += o[i];
                fr.Add((i, x - o[i]));
            }
            fr.Sort((a, b) => b.f != a.f ? b.f.CompareTo(a.f) : a.i.CompareTo(b.i));
            for (int k = 0; k < total - used; k++) o[fr[k % fr.Count].i]++;
            return o;
        }

        public static List<StoreOffer> Offers(GameState s, ProductId p)
        {
            var list = new List<StoreOffer>();
            foreach (var b in s.Buildings)
            {
                if (b.Type != BuildingType.Store || b.Status != BuildingStatus.Active) continue;
                var l = b.Listings[(int)p];
                if (l == null || !l.Enabled) continue;
                var c = StateUtil.GetCompany(s, b.Owner);
                if (c.Bankrupt) continue;
                var lot = b.Inv[(int)p];
                var (x, y) = Placement.Center(b);
                list.Add(new StoreOffer
                {
                    B = b, Price = l.Price, Quality = lot != null && lot.Quality > 0 ? lot.Quality : 40, Brand = c.Brand[(int)p],
                    Service = Balance.ServiceFactor[b.StaffLevel - 1], Stock = lot?.Qty ?? 0, X = x, Y = y,
                });
            }
            return list;
        }

        /// <summary>하루 처리 6단계: 소매 판매</summary>
        public static void ProcessSales(GameState s)
        {
            foreach (var p in Products.Consumer)
            {
                var def = Products.Get(p);
                var offers = Offers(s, p);
                int n = offers.Count;
                var demand = new int[n];
                int potential = 0;
                foreach (var d in s.Districts)
                {
                    string key = d.Id + ":" + (int)p;
                    s.DemandCarry.TryGetValue(key, out double carry);
                    double raw = DistrictDemand(d, p) + carry;
                    int units = (int)Math.Floor(raw);
                    s.DemandCarry[key] = raw - units;
                    potential += units;
                    if (n == 0 || units == 0) continue;
                    var w = new double[n + 1];
                    for (int i = 0; i < n; i++) w[i] = Attraction(offers[i], d, p);
                    w[n] = def.OutsideAttraction;
                    var alloc = Apportion(units, w);
                    for (int i = 0; i < n; i++) demand[i] += alloc[i];
                }
                var sold = new int[n];
                var received = new int[n];
                for (int i = 0; i < n; i++) sold[i] = Math.Min(offers[i].Stock, demand[i]);
                // 품절 수요 이동
                for (int i = 0; i < n; i++)
                {
                    int unmet = demand[i] - sold[i];
                    if (unmet <= 0) continue;
                    int spill = (int)Math.Floor(unmet * Balance.SpillFraction);
                    if (spill <= 0) continue;
                    var home = offers[i];
                    int di = s.Map.District[(int)Math.Floor(home.Y) * s.Map.Size + (int)Math.Floor(home.X)];
                    var district = s.Districts[di];
                    var w = new double[n + 1];
                    for (int j = 0; j < n; j++)
                    {
                        var o = offers[j];
                        if (j == i || o.Stock - sold[j] <= 0) continue;
                        double dist = Math.Abs(o.X - home.X) + Math.Abs(o.Y - home.Y);
                        w[j] = Math.Exp(-dist / Balance.SpillDecay) * PriceFactor(p, o.Price, district.PriceSensitivity) * QualityFactor(p, o.Quality, district.QualityPref) * o.Service;
                    }
                    w[n] = def.OutsideAttraction;
                    var alloc = Apportion(spill, w);
                    for (int j = 0; j < n; j++)
                    {
                        if (alloc[j] <= 0) continue;
                        sold[j] += Math.Min(alloc[j], offers[j].Stock - sold[j]);
                        received[j] += alloc[j];
                    }
                }
                var md = new MarketDay { Day = s.Day, Potential = potential };
                int demandSum = 0;
                for (int i = 0; i < n; i++)
                {
                    var o = offers[i];
                    demandSum += demand[i];
                    var stat = StateUtil.TodayStat(s, o.B);
                    int want = demand[i] + received[i];
                    stat.Demand[(int)p] = want;
                    stat.Sold[(int)p] = sold[i];
                    stat.Lost[(int)p] = want - sold[i];
                    if (sold[i] <= 0) continue;
                    long revenue = sold[i] * o.Price;
                    var (cost, _) = Inventory.Remove(o.B, p, sold[i]);
                    var c = StateUtil.GetCompany(s, o.B.Owner);
                    Post(s, c, $"{o.B.Name} {def.Name} {sold[i]}{def.Unit} 판매", CashFlow.Operating, o.B.Id,
                        L(Account.Cash, revenue), L(Account.Revenue, -revenue), L(Account.Cogs, cost), L(Account.Inventory, -cost));
                    stat.Revenue += revenue;
                    md.Sold += sold[i];
                    md.ByCompany.TryGetValue(c.Id, out int bc);
                    md.ByCompany[c.Id] = bc + sold[i];
                    md.RevenueByCompany.TryGetValue(c.Id, out long rc);
                    md.RevenueByCompany[c.Id] = rc + revenue;
                }
                md.Lost = demandSum - md.Sold;
                var arr = s.Market[(int)p] ?? (s.Market[(int)p] = new List<MarketDay>());
                arr.Add(md);
                if (arr.Count > 60) arr.RemoveAt(0);
            }
        }

        /// <summary>특정 위치에 기준 매장이 있을 때 하루 기대 고객 수(지도 표시·입지 평가)</summary>
        public static double CatchmentAt(GameState s, ProductId p, double x, double y)
        {
            double sum = 0;
            foreach (var d in s.Districts)
            {
                double dist = Math.Abs(x - d.Cx) + Math.Abs(y - d.Cy);
                sum += DistrictDemand(d, p) * Math.Exp(-dist / Balance.DistanceDecay);
            }
            return sum;
        }

        public static ShareSummary Share(GameState s, ProductId p, int days = 30)
        {
            var r = new ShareSummary { ByCompany = new Dictionary<string, int>() };
            var arr = s.Market[(int)p];
            if (arr == null) return r;
            for (int i = Math.Max(0, arr.Count - days); i < arr.Count; i++)
            {
                r.Potential += arr[i].Potential;
                r.Sold += arr[i].Sold;
                foreach (var kv in arr[i].ByCompany)
                {
                    r.ByCompany.TryGetValue(kv.Key, out int v);
                    r.ByCompany[kv.Key] = v + kv.Value;
                }
            }
            return r;
        }
    }
}
