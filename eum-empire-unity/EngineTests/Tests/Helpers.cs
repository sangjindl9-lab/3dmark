using System.Collections.Generic;
using System.Linq;
using Eum.Engine;

namespace Eum.Engine.Tests
{
    public static class H
    {
        public static GameState Game(int seed = 42, GameMode mode = GameMode.Free, long capital = 0) =>
            Sim.NewGame(new NewGameOptions { Seed = seed, Mode = mode, Difficulty = Difficulty.Normal, CompanyName = "테스트상사", Capital = capital });

        public static GameState Tutorial(int seed = 3) => Game(seed, GameMode.Tutorial);

        /// <summary>수요가 가장 큰(매장) 또는 땅값이 가장 싼(그 외) 유효 부지</summary>
        public static (int x, int y) BestSpot(GameState s, BuildingType t, Tenure tenure = Tenure.Lease)
        {
            (int x, int y) best = (-1, -1);
            double bestScore = double.NegativeInfinity;
            for (int y = 0; y < s.Map.Size; y++)
                for (int x = 0; x < s.Map.Size; x++)
                {
                    var c = Placement.Check(s, t, x, y, tenure);
                    if (!c.Ok) continue;
                    double score = t == BuildingType.Store ? Demand.CatchmentAt(s, ProductId.Bread, x + 1, y + 1) : -c.LandCost;
                    if (score > bestScore) { bestScore = score; best = (x, y); }
                }
            return best;
        }

        public static int Build(GameState s, BuildingType t, Tenure tenure = Tenure.Lease, string company = "player")
        {
            var (x, y) = BestSpot(s, t, tenure);
            var r = Commands.Apply(s, company, Command.Build(t, x, y, tenure));
            Xunit.Assert.True(r.Ok, r.Error);
            return r.Id;
        }

        public static ExternalParty Seller(GameState s, ProductId p, int idx = 0) =>
            s.Externals.Where(e => e.Role == ExternalRole.Seller && e.Product == p).ElementAt(idx);

        public static Result Contract(GameState s, PartyRef seller, PartyRef buyer, ProductId p, int qty, int interval, string company = "player", Payment pay = Payment.OnShip) =>
            Commands.Apply(s, company, Command.CreateContract(new ContractInput { Seller = seller, Buyer = buyer, Product = p, Qty = qty, IntervalDays = interval, Payment = pay }));

        /// <summary>원장 불변식: 대차 0, 재고·운송중·외상·건물·감가·토지·차입금 계정 = 실물</summary>
        public static List<string> Invariants(GameState s)
        {
            var errors = new List<string>();
            foreach (var c in s.Companies)
            {
                if (Ledger.TrialBalance(c) != 0) errors.Add($"{c.Name} 대차합 {Ledger.TrialBalance(c)}");
                long inv = 0, capex = 0, dep = 0, land = 0;
                foreach (var b in s.Buildings.Where(q => q.Owner == c.Id))
                {
                    foreach (var lot in b.Inv)
                    {
                        if (lot == null) continue;
                        inv += lot.Cost;
                        if (lot.Qty < 0) errors.Add($"{b.Name} 재고 수량 {lot.Qty}");
                        if (lot.Qty == 0 && lot.Cost != 0) errors.Add($"{b.Name} 수량0 원가 {lot.Cost}");
                    }
                    capex += b.Capex; dep += b.AccumDep; if (b.Tenure == Tenure.Own) land += b.LandValue;
                }
                long transit = s.Shipments.Where(x => x.Holder == c.Id).Sum(x => x.Cost);
                long payable = s.Shipments.Where(x => x.Holder == c.Id).Sum(x => x.Payable);
                if (c.Get(Account.Inventory) != inv) errors.Add($"{c.Name} 재고계정 {c.Get(Account.Inventory)} ≠ 실물 {inv}");
                if (c.Get(Account.InTransit) != transit) errors.Add($"{c.Name} 운송중 {c.Get(Account.InTransit)} ≠ {transit}");
                if (-c.Get(Account.Payables) != payable) errors.Add($"{c.Name} 외상 {-c.Get(Account.Payables)} ≠ {payable}");
                if (c.Get(Account.Buildings) != capex) errors.Add($"{c.Name} 건물 {c.Get(Account.Buildings)} ≠ {capex}");
                if (-c.Get(Account.AccumDep) != dep) errors.Add($"{c.Name} 감가누계 ≠");
                if (c.Get(Account.Land) != land) errors.Add($"{c.Name} 토지 ≠");
                if (-c.Get(Account.Loans) != c.Loans.Sum(l => l.Remaining)) errors.Add($"{c.Name} 차입금 ≠");
            }
            return errors;
        }

        public static string Json(GameState s) => SaveFormat.StateJson(s);

        public static int Sold(Building b, ProductId p, int days = 10) => StateUtil.SumHist(b, d => d.Sold, p, days);
    }
}
