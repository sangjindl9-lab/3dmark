// 경쟁사 AI. 모든 행동은 Commands.Apply(플레이어와 동일한 검증)로만 수행합니다. 무한 자금·무료 재고 없음.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Eum.Engine
{
    public sealed class StrategyProfile
    {
        public string Label;
        public double Markup;
        public int Staff;
        public int MaxStores;
        public double MarketingRate;
        public ProductId[] Products;
        public bool PrefersQuality;
        public BuildingType[] Plan;
        public Tenure Tenure;
    }

    public static class Ai
    {
        public static readonly StrategyProfile[] Profiles =
        {
            new StrategyProfile { Label = "저가·대량 판매형", Markup = 1.3, Staff = 1, MaxStores = 7, MarketingRate = 0.01, Products = Engine.Products.Consumer, PrefersQuality = false, Tenure = Tenure.Lease,
                Plan = new[] { BuildingType.Store, BuildingType.Store, BuildingType.Store, BuildingType.Warehouse, BuildingType.Store, BuildingType.Store, BuildingType.Store, BuildingType.Store } },
            new StrategyProfile { Label = "고품질·고마진형", Markup = 1.65, Staff = 3, MaxStores = 5, MarketingRate = 0.035, Products = Engine.Products.Consumer, PrefersQuality = true, Tenure = Tenure.Lease,
                Plan = new[] { BuildingType.Store, BuildingType.Store, BuildingType.Store, BuildingType.Store, BuildingType.Store } },
            new StrategyProfile { Label = "수직계열화형", Markup = 1.42, Staff = 2, MaxStores = 6, MarketingRate = 0.02, Products = Engine.Products.Consumer, PrefersQuality = false, Tenure = Tenure.Own,
                Plan = new[] { BuildingType.Store, BuildingType.Store, BuildingType.Store, BuildingType.Bakery, BuildingType.Store, BuildingType.Store, BuildingType.Mill, BuildingType.WheatFarm, BuildingType.Sewing, BuildingType.Store, BuildingType.Spinning, BuildingType.CottonFarm } },
        };

        public static StrategyProfile Profile(Strategy s) => Profiles[(int)s];

        static Result Do(GameState s, Company c, Command cmd) => Commands.Apply(s, c.Id, cmd);

        static List<Building> Mine(GameState s, Company c, BuildingType? t = null) => StateUtil.CompanyBuildings(s, c.Id, t);

        static double DailyBurn(GameState s, Company c)
        {
            double sum = 0;
            foreach (var b in Mine(s, c))
            {
                sum += Finance.DailyFixed(b).Total;
                if (b.Def.Recipe != null) sum += b.Def.Workers * Balance.FactoryWage + b.Def.PowerPerDay * 0.5;
            }
            foreach (var p in Engine.Products.Consumer) sum += c.Marketing[(int)p] / 30.0;
            return sum;
        }

        static double Reserve(GameState s, Company c) => Math.Max(60_000_000, DailyBurn(s, c) * 40);

        static int Sum(Building b, Func<DayStat, int[]> sel, ProductId p, int days = 7) => StateUtil.SumHist(b, sel, p, days);

        static double AvgSold(Building b, ProductId p)
        {
            int n = Math.Min(7, b.Hist.Count);
            return n == 0 ? 0 : Sum(b, d => d.Sold, p) / (double)n;
        }

        static double StoreSpotScore(GameState s, Company c, StrategyProfile prof, int x, int y, long leasePerDay)
        {
            double cx = x + 1, cy = y + 1;
            double revenue = 0;
            foreach (var p in prof.Products) revenue += Demand.CatchmentAt(s, p, cx, cy) * Engine.Products.Get(p).RefPrice * 0.25;
            double comp = 0;
            foreach (var b in s.Buildings)
            {
                if (b.Type != BuildingType.Store) continue;
                var (bx, by) = Placement.Center(b);
                double d = Math.Abs(bx - cx) + Math.Abs(by - cy);
                comp += Math.Exp(-d / 6) * (b.Owner == c.Id ? 1.6 : 1);
            }
            double incomeBias = 1;
            if (prof.PrefersQuality)
            {
                int di = s.Map.District[(int)cy * s.Map.Size + (int)cx];
                incomeBias = Math.Pow(s.Districts[di].Income, 2);
            }
            return revenue * incomeBias / (1 + 0.9 * comp) - leasePerDay * (prof.Tenure == Tenure.Lease ? 1.6 : 0.6);
        }

        static (int x, int y, long cost)? FindSpot(GameState s, Company c, StrategyProfile prof, BuildingType type)
        {
            var def = Buildings.Get(type);
            int n = s.Map.Size;
            var tenure = type == BuildingType.Store ? prof.Tenure : Tenure.Own;
            (int x, int y, long cost)? best = null;
            double bestScore = double.NegativeInfinity;
            for (int y = 0; y <= n - def.H; y++)
                for (int x = 0; x <= n - def.W; x++)
                {
                    var chk = Placement.Check(s, type, x, y, tenure);
                    if (!chk.Ok) continue;
                    double score;
                    if (type == BuildingType.Store) score = StoreSpotScore(s, c, prof, x, y, chk.LeasePerDay);
                    else
                    {
                        // 공장·농장·물류센터: 땅값이 싸고 도심과 가까운 곳
                        double dc = Math.Abs(x + def.W / 2.0 - n / 2.0) + Math.Abs(y + def.H / 2.0 - n / 2.0);
                        score = -chk.LandCost / 1_000_000.0 - dc * 2;
                    }
                    score += Rng.Next(s) * 0.001; // 동점 해소(시드 고정)
                    if (best == null || score > bestScore) { best = (x, y, chk.ConstructionCost); bestScore = score; }
                }
            return best;
        }

        static List<Contract> Supply(GameState s, Building to, ProductId p) =>
            s.Contracts.Where(k => k.Active && k.Buyer.IsBuilding && k.Buyer.Id == to.Id && k.Product == p).ToList();

        /// <summary>자사 조달처: 해당 상품을 만드는 공장, 또는 충분한 재고가 있는 물류센터</summary>
        static Building OwnSource(GameState s, Company c, Building to, ProductId p)
        {
            var mine = Mine(s, c).Where(b => b.Status == BuildingStatus.Active && b.Id != to.Id).ToList();
            var producer = mine.FirstOrDefault(b => b.Def.Recipe != null && b.Def.Recipe.Output == p);
            if (producer != null) return producer;
            if (to.Type == BuildingType.Warehouse) return null;
            double need3 = Math.Max(1, Sum(to, d => d.Demand, p) / (double)Math.Max(1, Math.Min(7, to.Hist.Count))) * 3;
            var wh = mine.FirstOrDefault(b => b.Type == BuildingType.Warehouse && Supply(s, b, p).Count > 0 && Inventory.Qty(b, p) >= need3);
            var current = Supply(s, to, p).FirstOrDefault();
            if (wh == null && current != null && current.Seller.IsBuilding) return StateUtil.GetBuilding(s, current.Seller.Id);
            return wh;
        }

        static PartyRef? ExternalSource(GameState s, StrategyProfile prof, Building to, ProductId p)
        {
            ExternalParty best = null;
            double bestScore = double.NegativeInfinity;
            foreach (var e in s.Externals)
            {
                if (e.Role != ExternalRole.Seller || e.Product != p) continue;
                var q = Contracts.Quote(s, new ContractInput { Seller = PartyRef.E(e.Id), Buyer = PartyRef.B(to.Id), Product = p, Qty = 200, IntervalDays = 3 });
                double landed = Market.SellerPrice(e) + q.FreightPerUnit;
                double avail = (double)e.Stock / e.MaxStock;
                double score = prof.PrefersQuality ? e.Quality * 100 - landed * 0.01 + avail * 500 : -landed * (1.2 - avail * 0.4) + e.Quality * 0.5;
                if (score > bestScore) { bestScore = score; best = e; }
            }
            return best == null ? (PartyRef?)null : PartyRef.E(best.Id);
        }

        /// <summary>조달 계약 유지: 자사 조달처가 생기면 외부 계약을 대체하고, 필요량에 맞춰 수량 조정</summary>
        static void EnsureSupply(GameState s, Company c, StrategyProfile prof, Building to, ProductId p, double dailyNeed, int interval, int maxQty)
        {
            var ks = Supply(s, to, p);
            var own = OwnSource(s, c, to, p);
            PartyRef? desired = own != null ? PartyRef.B(own.Id) : ExternalSource(s, prof, to, p);
            if (desired == null) return;
            int qty = Math.Max(1, Math.Min(maxQty, (int)Math.Ceiling(dailyNeed * interval)));
            var current = ks.FirstOrDefault();
            if (current != null && own != null && !current.Seller.IsBuilding)
            {
                Do(s, c, Command.CancelContract(current.Id)); // 자사 조달처로 전환(위약금이 있으면 감수)
            }
            else if (current != null)
            {
                foreach (var extra in ks.Skip(1)) Do(s, c, Command.CancelContract(extra.Id));
                if (Math.Abs(current.Qty - qty) / (double)Math.Max(1, current.Qty) > 0.12 || current.IntervalDays != interval)
                    Do(s, c, Command.UpdateContract(current.Id, qty, interval, ShortagePolicy.Partial));
                return;
            }
            Do(s, c, Command.CreateContract(new ContractInput
            {
                Seller = desired.Value, Buyer = PartyRef.B(to.Id), Product = p, Qty = qty, IntervalDays = interval,
                Payment = !desired.Value.IsBuilding && prof.Tenure == Tenure.Own ? Payment.OnArrival : Payment.OnShip, Shortage = ShortagePolicy.Partial,
            }));
        }

        static long RoundPrice(ProductId p, double x)
        {
            long step = Engine.Products.Get(p).RefPrice >= 10000 ? 100 : 10;
            return Math.Max(step, (long)Math.Round(x / step, MidpointRounding.AwayFromZero) * step);
        }

        static double LandedCost(GameState s, Building store, ProductId p)
        {
            double uc = Inventory.UnitCost(store, p);
            if (uc > 0) return uc;
            var k = Supply(s, store, p).FirstOrDefault();
            if (k != null && !k.Seller.IsBuilding)
            {
                var e = StateUtil.GetExternal(s, k.Seller.Id);
                if (e != null) return Market.SellerPrice(e) + Contracts.Quote(s, Contracts.ToInput(k)).FreightPerUnit;
            }
            return Engine.Products.Get(p).RefPrice * 0.6;
        }

        static List<string> ManageStores(GameState s, Company c, StrategyProfile prof)
        {
            var notes = new List<string>();
            int cuts = 0, raises = 0;
            foreach (var st in Mine(s, c, BuildingType.Store))
            {
                if (st.StaffLevel != prof.Staff) Do(s, c, Command.SetStaff(st.Id, prof.Staff));
                var needs = new double[Engine.Products.Count];
                double needSum = 0;
                foreach (var p in prof.Products)
                {
                    double est = st.Hist.Count >= 3 ? Sum(st, d => d.Demand, p) / (double)Math.Min(7, st.Hist.Count) : Demand.CatchmentAt(s, p, st.X + 1, st.Y + 1) * 0.3;
                    needs[(int)p] = Math.Max(p == ProductId.Bread ? 15 : 2, est * 1.15);
                    needSum += needs[(int)p];
                }
                if (needSum <= 0) needSum = 1;
                foreach (var p in prof.Products)
                {
                    var l = st.Listings[(int)p];
                    if (l == null) continue;
                    if (!l.Enabled) Do(s, c, Command.SetListing(st.Id, p, true));
                    // 조달: 판매량이 아니라 수요(판매+품절 손실) 기준. 진열 공간은 수요 비율로, 재고+운송 중 물량을 감안해 절반만 배정
                    double avg = AvgSold(st, p);
                    int lost = Sum(st, d => d.Lost, p), dem = Sum(st, d => d.Demand, p);
                    double need = needs[(int)p];
                    int cap = Math.Max(20, (int)Math.Floor(st.Def.Storage * 0.45 * need / needSum));
                    int interval = Math.Max(1, Math.Min(5, (int)Math.Floor(cap / Math.Max(1, need))));
                    EnsureSupply(s, c, prof, st, p, need, interval, cap);
                    if (st.Status != BuildingStatus.Active) continue;
                    // 가격: 지난 평가 기간의 실제 일평균 이익을 이전 가격과 비교해 방향 결정(4%씩 탐색)
                    double cost = LandedCost(s, st, p);
                    int days = Math.Max(1, Math.Min(Balance.Diff(s.Difficulty).AiEvalDays, st.Hist.Count));
                    double sold = Sum(st, d => d.Sold, p, days) / (double)days;
                    double bias = c.Ai.Strategy == Strategy.LowCost ? 0.12 : c.Ai.Strategy == Strategy.Vertical ? 0.05 : 0;
                    double profit = sold * (l.Price - cost) + bias * sold * l.Price;
                    string key = st.Id + ":" + (int)p;
                    c.Ai.PriceMemo.TryGetValue(key, out var memo);
                    double price;
                    int dir = 1;
                    if (memo == null || st.Hist.Count < 3) price = l.UserSet ? l.Price : cost * prof.Markup;
                    else
                    {
                        dir = profit >= memo.Profit ? memo.Dir : -memo.Dir;
                        if (dem > 0 && (double)lost / dem > 0.25) dir = 1;             // 품절이면 인하해도 판매가 늘지 않음
                        if (avg > 0 && Inventory.Qty(st, p) / avg > 10) dir = -1;       // 재고 과다
                        price = l.Price * (1 + dir * 0.04);
                    }
                    double floor = cost * (c.Ai.Strategy == Strategy.LowCost ? 1.12 : 1.15);
                    price = Math.Max(floor, Math.Min(Engine.Products.Get(p).RefPrice * 2.5, price));
                    long np = RoundPrice(p, price);
                    c.Ai.PriceMemo[key] = new PriceMemo { Price = np, Profit = profit, Dir = dir };
                    if (np < l.Price * 0.95) cuts++;
                    if (np > l.Price * 1.05) raises++;
                    if (np != l.Price) Do(s, c, Command.SetPrice(st.Id, p, np));
                }
            }
            if (cuts > 0) notes.Add($"{cuts}개 품목 가격 인하");
            if (raises > 0) notes.Add($"{raises}개 품목 가격 인상");
            return notes;
        }

        static void ManageProduction(GameState s, Company c, StrategyProfile prof)
        {
            foreach (var b in Mine(s, c))
            {
                var def = b.Def;
                if (b.Status != BuildingStatus.Active) continue;
                if (b.Type == BuildingType.Warehouse)
                {
                    foreach (var p in Engine.Products.Consumer)
                    {
                        // 매입량: 자사 매장 전체의 최근 수요 합계
                        double storeDemand = 0;
                        foreach (var st in Mine(s, c, BuildingType.Store)) storeDemand += Sum(st, d => d.Demand, p) / (double)Math.Max(1, Math.Min(7, st.Hist.Count));
                        double need = Math.Max(storeDemand, p == ProductId.Bread ? 150 : 20);
                        EnsureSupply(s, c, prof, b, p, need * 1.1, 6, def.Storage / 2);
                    }
                    continue;
                }
                if (def.Recipe == null) continue;
                foreach (var (p, need) in def.Recipe.Inputs)
                    EnsureSupply(s, c, prof, b, p, need * def.Recipe.BatchesPerDay * Math.Max(30, b.Utilization) / 100.0, 2, (int)(def.Storage * 0.4));
                // 잉여 생산품은 외부 매입처에 판매, 재고가 줄면 중단
                var output = def.Recipe.Output;
                int outStock = Inventory.Qty(b, output);
                var extSale = s.Contracts.FirstOrDefault(k => k.Active && k.Seller.IsBuilding && k.Seller.Id == b.Id && !k.Buyer.IsBuilding);
                if (outStock > def.Storage * 0.6 && extSale == null)
                {
                    var buyer = s.Externals.FirstOrDefault(e => e.Role == ExternalRole.Buyer && e.Product == output);
                    if (buyer != null)
                        Do(s, c, Command.CreateContract(new ContractInput { Seller = PartyRef.B(b.Id), Buyer = PartyRef.E(buyer.Id), Product = output, Qty = (int)(def.Storage * 0.15), IntervalDays = 3 }));
                }
                else if (extSale != null && outStock < def.Storage * 0.25 && s.Day - extSale.StartDay >= Balance.MinContractDays)
                    Do(s, c, Command.CancelContract(extSale.Id));
                int u = b.Utilization;
                if (outStock > def.Storage * 0.5) u -= 20; else if (outStock < def.Storage * 0.2) u += 20;
                u = Math.Max(20, Math.Min(100, u));
                if (u != b.Utilization) Do(s, c, Command.SetUtilization(b.Id, u));
            }
        }

        static string ManageFinance(GameState s, Company c)
        {
            double reserve = Reserve(s, c);
            long limit = Finance.CreditLimit(c);
            if (c.Cash < reserve && limit >= 10_000_000)
            {
                long amt = Math.Min(limit, (long)Math.Ceiling((reserve * 1.5 - c.Cash) / 10_000_000) * 10_000_000);
                if (amt >= 10_000_000 && Do(s, c, Command.TakeLoan(amt, 36)).Ok) return $"운영자금 {amt / 1e8:0.0}억원 차입";
            }
            if (c.Cash > reserve * 4 && c.Loans.Count > 0)
            {
                var loan = c.Loans[0];
                long pay = Math.Min(loan.Remaining, (long)Math.Floor((c.Cash - reserve * 3) / 1_000_000) * 1_000_000);
                if (pay > 0) Do(s, c, Command.RepayLoan(loan.Id, pay));
            }
            return null;
        }

        static string ManageExpansion(GameState s, Company c, StrategyProfile prof)
        {
            var ai = c.Ai;
            if (s.Day - ai.LastBuildDay < 15) return null;
            var mine = Mine(s, c).Where(b => b.Type != BuildingType.Hq).ToList();
            var counts = new Dictionary<BuildingType, int>();
            BuildingType? next = null;
            foreach (var t in prof.Plan)
            {
                counts.TryGetValue(t, out int n);
                counts[t] = n + 1;
                if (mine.Count(b => b.Type == t) < counts[t]) { next = t; break; }
            }
            if (next == null) return null;
            if (mine.Any(b => b.Status == BuildingStatus.Construction)) return null;
            // 직전 달 회사 전체가 영업적자면 확장 보류(초기 2개 매장 제외)
            int storeCount = Mine(s, c, BuildingType.Store).Count;
            var lastMonth = c.History.LastOrDefault();
            if (storeCount >= 2 && lastMonth != null && Ledger.Income(lastMonth.Delta).Operating <= 0) return null;
            if (storeCount >= prof.MaxStores && next == BuildingType.Store) return null;
            var spot = FindSpot(s, c, prof, next.Value);
            if (spot == null) return null;
            double reserve = Reserve(s, c) + Balance.Diff(s.Difficulty).AiExpansionCash * 0.25;
            if (c.Cash - spot.Value.cost < reserve)
            {
                // 수직계열화형은 설비 투자에 차입 활용
                if (ai.Strategy == Strategy.Vertical && next != BuildingType.Store)
                {
                    long need = (long)Math.Ceiling((spot.Value.cost + reserve - c.Cash) / 10_000_000) * 10_000_000;
                    if (need <= Finance.CreditLimit(c) && -c.Get(Account.Loans) < c.Cash + c.Get(Account.Land) + c.Get(Account.Buildings))
                        Do(s, c, Command.TakeLoan(need, 60));
                }
                if (c.Cash - spot.Value.cost < Reserve(s, c)) return null;
            }
            var tenure = next == BuildingType.Store ? prof.Tenure : Tenure.Own;
            if (!Do(s, c, Command.Build(next.Value, spot.Value.x, spot.Value.y, tenure)).Ok) return null;
            ai.LastBuildDay = s.Day;
            var district = s.Districts[s.Map.District[spot.Value.y * s.Map.Size + spot.Value.x]];
            return $"{district.Name}에 {Buildings.Get(next.Value).Name} 건설 착수";
        }

        static string ManageDownsizing(GameState s, Company c)
        {
            var stores = Mine(s, c, BuildingType.Store);
            foreach (var st in stores)
                if (st.LossMonths >= 3 && stores.Count > 1)
                {
                    string name = st.Name;
                    if (Do(s, c, Command.Sell(st.Id)).Ok) return $"적자 매장 {name} 폐점";
                }
            foreach (var b in Mine(s, c))
                if (b.Def.Recipe != null && b.LossMonths >= 5 && c.Cash < Reserve(s, c))
                {
                    string name = b.Name;
                    if (Do(s, c, Command.Sell(b.Id)).Ok) return $"적자 시설 {name} 매각";
                }
            return null;
        }

        static void ManageMarketing(GameState s, Company c, StrategyProfile prof)
        {
            var last = c.History.LastOrDefault();
            if (last == null) return;
            double rev = -last.Delta[(int)Account.Revenue];
            foreach (var p in prof.Products)
            {
                long budget = Math.Min(60_000_000, Math.Max(0, (long)Math.Round(rev * prof.MarketingRate / prof.Products.Length / 100_000) * 100_000));
                long affordable = c.Cash > Reserve(s, c) ? budget : (long)Math.Round(budget / 3.0 / 100_000) * 100_000;
                if (c.Marketing[(int)p] != affordable) Do(s, c, Command.SetMarketing(p, affordable));
            }
        }

        /// <summary>하루 처리 9단계: 평가 주기가 된 AI 의사결정</summary>
        public static void Run(GameState s)
        {
            foreach (var c in s.Companies)
            {
                if (c.Ai == null || c.Bankrupt || s.Day < c.Ai.NextEvalDay) continue;
                var prof = Profile(c.Ai.Strategy);
                c.Ai.NextEvalDay = s.Day + Balance.Diff(s.Difficulty).AiEvalDays;
                var notes = new List<string>();
                var fin = ManageFinance(s, c);
                if (fin != null) notes.Add(fin);
                var down = ManageDownsizing(s, c);
                if (down != null) notes.Add(down);
                ManageProduction(s, c, prof);
                notes.AddRange(ManageStores(s, c, prof));
                var exp = ManageExpansion(s, c, prof);
                if (exp != null) notes.Add(exp);
                ManageMarketing(s, c, prof);
                var important = notes.Where(n => !n.Contains("품목 가격 인상") || notes.Count == 1).ToList();
                if (important.Count > 0) StateUtil.AddNews(s, NewsKind.Competitor, $"{c.Name}: {string.Join(", ", important)}", c.Id, new NavTarget(Panel.Competitors));
                c.Ai.Plan = string.Join(" / ", notes);
            }
        }
    }
}
