// 도시 생성(시드 기반 결정적), 배치 검사, 거리 계산
using System;
using System.Collections.Generic;

namespace Eum.Engine
{
    public sealed class PlacementCheck
    {
        public bool Ok;
        public List<string> Reasons = new List<string>();
        public long LandCost;
        public long LeasePerDay;
        public long ConstructionCost;
        public bool RoadAccess;
    }

    public static class CityGen
    {
        public const int DistrictGrid = 4;
        public const int TargetPopulation = 150_000;

        static readonly string[] DistrictNames =
        {
            "은하동", "솔빛동", "한결동", "미르동", "가람동", "다온동", "누리동", "하늘동",
            "새봄동", "바름동", "단비동", "온새동", "별빛동", "푸른동", "이음동", "라온동",
        };

        public static readonly string[] ZoneLabel = { "도로", "상업지역", "주거지역", "공업지역", "농업지역" };

        public static bool IsRoadIndex(int i) => i % Balance.RoadEvery == 0 && i < Balance.MapSize - 1;

        public static (CityMap map, List<District> districts) Generate(int seed)
        {
            int n = Balance.MapSize;
            var rnd = Rng.Local(seed ^ 0x5eed);
            int blocks = (n + Balance.RoadEvery - 1) / Balance.RoadEvery;
            double center = (blocks - 1) / 2.0;
            var blockZone = new Zone[blocks, blocks];
            for (int by = 0; by < blocks; by++)
                for (int bx = 0; bx < blocks; bx++)
                {
                    double d = Math.Max(Math.Abs(bx - center), Math.Abs(by - center));
                    Zone z;
                    if (d <= 0.5) z = Zone.Commercial;
                    else if (d <= 1.5) z = rnd() < 0.45 ? Zone.Commercial : Zone.Residential;
                    else if (d <= 2.5) z = rnd() < 0.12 ? Zone.Commercial : Zone.Residential;
                    else
                    {
                        // 외곽: 동·남쪽은 공업, 서·북쪽은 농업
                        bool east = bx > center, south = by > center;
                        if (east && south) z = Zone.Industrial;
                        else if (!east && !south) z = Zone.Rural;
                        else if (east) z = by < 1 ? Zone.Rural : Zone.Industrial;
                        else z = bx < 1 ? Zone.Rural : Zone.Industrial;
                        if (rnd() < 0.15) z = z == Zone.Industrial ? Zone.Rural : Zone.Industrial;
                    }
                    blockZone[by, bx] = z;
                }
            var tiles = new int[n * n];
            var land = new long[n * n];
            var dist = new int[n * n];
            double[] zoneMult = { 0, 1, 0.7, 0.32, 0.12 };
            double maxR = Math.Sqrt(n / 2.0 * (n / 2.0) * 2);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    bool road = IsRoadIndex(x) || IsRoadIndex(y);
                    Zone bz = blockZone[y / Balance.RoadEvery, x / Balance.RoadEvery];
                    tiles[i] = road ? 0 : (int)bz;
                    double dx = x + 0.5 - n / 2.0, dy = y + 0.5 - n / 2.0;
                    double r = Math.Sqrt(dx * dx + dy * dy) / maxR;
                    double basePrice = Balance.LandPriceEdge + (Balance.LandPriceCenter - Balance.LandPriceEdge) * Math.Pow(1 - r, 1.6);
                    double noise = 0.92 + rnd() * 0.16;
                    land[i] = road ? 0 : Math.Max(500_000, Money.Round(basePrice * zoneMult[(int)bz] * noise / 10_000) * 10_000);
                    dist[i] = Math.Min(DistrictGrid - 1, (int)Math.Floor((double)y / n * DistrictGrid)) * DistrictGrid
                              + Math.Min(DistrictGrid - 1, (int)Math.Floor((double)x / n * DistrictGrid));
                }
            int dc = DistrictGrid * DistrictGrid;
            var w = new double[dc];
            var sx = new double[dc];
            var sy = new double[dc];
            for (int i = 0; i < n * n; i++)
            {
                double ww = tiles[i] == 2 ? 1 : tiles[i] == 1 ? 0.3 : tiles[i] == 3 ? 0.03 : tiles[i] == 4 ? 0.02 : 0;
                int d = dist[i];
                w[d] += ww;
                sx[d] += ww * (i % n + 0.5);
                sy[d] += ww * (i / n + 0.5);
            }
            double totalW = 0;
            foreach (var v in w) totalW += v;
            var districts = new List<District>();
            for (int id = 0; id < dc; id++)
            {
                int gx = id % DistrictGrid, gy = id / DistrictGrid;
                double centrality = 1 - Math.Max(Math.Abs(gx - 1.5), Math.Abs(gy - 1.5)) / 1.5;
                double income = R2(0.75 + centrality * 0.35 + rnd() * 0.35);
                districts.Add(new District
                {
                    Id = id,
                    Name = DistrictNames[id],
                    Cx = w[id] > 0 ? sx[id] / w[id] : (gx + 0.5) * ((double)n / DistrictGrid),
                    Cy = w[id] > 0 ? sy[id] / w[id] : (gy + 0.5) * ((double)n / DistrictGrid),
                    Population = (int)Math.Round(TargetPopulation * w[id] / totalW),
                    Income = income,
                    PriceSensitivity = R2(1.35 - (income - 0.75) * 0.7),
                    QualityPref = R2(0.6 + (income - 0.75) * 1.1),
                    BrandPref = R2(0.7 + rnd() * 0.6),
                });
            }
            return (new CityMap { Size = n, Tiles = tiles, LandPrice = land, District = dist }, districts);
        }

        static double R2(double x) => Math.Round(x * 100) / 100;
    }

    public static class Placement
    {
        public static Zone? ZoneAt(CityMap m, int x, int y) => m.InBounds(x, y) ? (Zone?)m.ZoneAt(x, y) : null;

        public static long FootprintLandCost(CityMap m, int x, int y, int w, int h)
        {
            long sum = 0;
            for (int j = y; j < y + h; j++)
                for (int i = x; i < x + w; i++)
                    if (m.InBounds(i, j)) sum += m.LandPrice[j * m.Size + i];
            return sum;
        }

        public static long LeasePerDay(long landCost) => Money.Round(landCost * Balance.MonthlyLeaseRate / Balance.DaysPerMonth);

        public static bool Overlaps(int ax, int ay, int aw, int ah, int bx, int by, int bw, int bh) =>
            ax < bx + bw && bx < ax + aw && ay < by + bh && by < ay + ah;

        public static bool HasRoadAccess(CityMap m, int x, int y, int w, int h)
        {
            for (int i = x; i < x + w; i++)
                if (ZoneAt(m, i, y - 1) == Zone.Road || ZoneAt(m, i, y + h) == Zone.Road) return true;
            for (int j = y; j < y + h; j++)
                if (ZoneAt(m, x - 1, j) == Zone.Road || ZoneAt(m, x + w, j) == Zone.Road) return true;
            return false;
        }

        public static PlacementCheck Check(GameState s, BuildingType type, int x, int y, Tenure tenure)
        {
            var def = Buildings.Get(type);
            var r = new PlacementCheck();
            bool zoneOk = true, inBounds = true;
            for (int j = y; j < y + def.H; j++)
                for (int i = x; i < x + def.W; i++)
                {
                    var z = ZoneAt(s.Map, i, j);
                    if (z == null) inBounds = false;
                    else if (z == Zone.Road) zoneOk = false;
                    else if (Array.IndexOf(def.Zones, z.Value) < 0) zoneOk = false;
                }
            if (!inBounds) r.Reasons.Add("지도 범위를 벗어났습니다");
            if (!zoneOk)
            {
                var names = new List<string>();
                foreach (var z in def.Zones) names.Add(CityGen.ZoneLabel[(int)z]);
                r.Reasons.Add($"{string.Join("·", names)}에만 지을 수 있습니다(도로 위 불가)");
            }
            foreach (var b in s.Buildings)
                if (Overlaps(b.X, b.Y, b.W, b.H, x, y, def.W, def.H)) { r.Reasons.Add($"다른 건물({b.Name})과 겹칩니다"); break; }
            r.RoadAccess = inBounds && HasRoadAccess(s.Map, x, y, def.W, def.H);
            if (inBounds && !r.RoadAccess) r.Reasons.Add("도로와 맞닿아 있어야 합니다");
            r.LandCost = inBounds ? FootprintLandCost(s.Map, x, y, def.W, def.H) : 0;
            r.LeasePerDay = LeasePerDay(r.LandCost);
            r.ConstructionCost = def.ConstructionCost + (tenure == Tenure.Own ? r.LandCost : 0);
            r.Ok = r.Reasons.Count == 0;
            return r;
        }

        public static (double x, double y) Center(Building b) => (b.X + b.W / 2.0, b.Y + b.H / 2.0);

        public static (double x, double y)? PartyPos(GameState s, PartyRef p)
        {
            if (p.Kind == PartyKind.Building)
            {
                var b = StateUtil.GetBuilding(s, p.Id);
                return b == null ? null : ((double, double)?)Center(b);
            }
            var e = StateUtil.GetExternal(s, p.Id);
            return e == null ? null : ((double, double)?)(e.X, e.Y);
        }

        /// <summary>맨해튼 거리(칸)</summary>
        public static int Distance(GameState s, PartyRef a, PartyRef b)
        {
            var pa = PartyPos(s, a);
            var pb = PartyPos(s, b);
            if (pa == null || pb == null) return 0;
            return (int)Math.Round(Math.Abs(pa.Value.x - pb.Value.x) + Math.Abs(pa.Value.y - pb.Value.y), MidpointRounding.AwayFromZero);
        }
    }
}
