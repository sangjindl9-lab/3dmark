// 경제 엔진 검증(웹 버전 테스트를 C#으로 이식). Unity 에디터 없이 dotnet test로 실행합니다.
using System;
using System.Collections.Generic;
using System.Linq;
using Eum.Engine;
using Newtonsoft.Json.Linq;
using Xunit;

namespace Eum.Engine.Tests
{
    public class 재고_보존
    {
        [Fact]
        public void 구매_배송_판매에서_수량이_보존된다()
        {
            var s = H.Tutorial();
            int store = H.Build(s, BuildingType.Store);
            Assert.True(H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(store), ProductId.Bread, 150, 1).Ok);
            int shipped = 0, sold = 0;
            for (int d = 0; d < 60; d++)
            {
                var before = new HashSet<int>(s.Shipments.Select(x => x.Id));
                Sim.AdvanceDay(s);
                foreach (var sh in s.Shipments)
                    if (!before.Contains(sh.Id) && sh.To.IsBuilding && sh.To.Id == store && sh.Product == ProductId.Bread) shipped += sh.Qty;
                var b = StateUtil.GetBuilding(s, store);
                var h = b.Hist.LastOrDefault();
                if (h != null && h.Day == s.Day - 1) sold += h.Sold[(int)ProductId.Bread];
                Assert.Empty(H.Invariants(s));
            }
            var st = StateUtil.GetBuilding(s, store);
            int transit = s.Shipments.Where(x => x.To.IsBuilding && x.To.Id == store).Sum(x => x.Qty);
            Assert.True(shipped > 0 && sold > 0);
            Assert.Equal(shipped, Inventory.Qty(st, ProductId.Bread) + sold + transit);
        }

        [Fact]
        public void 생산은_레시피대로_차감하고_입고한다()
        {
            var s = H.Tutorial();
            int farm = H.Build(s, BuildingType.WheatFarm, Tenure.Own);
            int mill = H.Build(s, BuildingType.Mill, Tenure.Own);
            Assert.True(H.Contract(s, PartyRef.B(farm), PartyRef.B(mill), ProductId.Wheat, 600, 1).Ok);
            int produced = 0, wheatIn = 0;
            for (int d = 0; d < 70; d++)
            {
                var m = StateUtil.GetBuilding(s, mill);
                int wheatBefore = Inventory.Qty(m, ProductId.Wheat), flourBefore = Inventory.Qty(m, ProductId.Flour);
                int arriving = s.Shipments.Where(x => x.ArriveDay == s.Day && x.To.IsBuilding && x.To.Id == mill).Sum(x => x.Qty);
                Sim.AdvanceDay(s);
                int consumed = wheatBefore + arriving - Inventory.Qty(m, ProductId.Wheat);
                int made = Inventory.Qty(m, ProductId.Flour) - flourBefore;
                Assert.Equal(consumed * 2, made * 3); // 밀 3 → 밀가루 2
                Assert.True(made <= Buildings.Get(BuildingType.Mill).Recipe.BatchesPerDay * 2);
                produced += made;
                wheatIn += arriving;
                Assert.Empty(H.Invariants(s));
            }
            Assert.True(wheatIn > 0 && produced > 0);
        }

        [Fact]
        public void 원재료가_없으면_생산되지_않는다()
        {
            var s = H.Tutorial();
            int bakery = H.Build(s, BuildingType.Bakery, Tenure.Own);
            Sim.RunDays(s, 40);
            var b = StateUtil.GetBuilding(s, bakery);
            Assert.Equal(0, Inventory.Qty(b, ProductId.Bread));
            Assert.All(b.Hist.Skip(b.Hist.Count - 5), h => Assert.Equal(ProductionLimit.Input, h.Limit));
        }
    }

    public class 회계
    {
        [Fact]
        public void 매입은_현금만_줄고_매출원가는_판매_시에만()
        {
            var s = H.Tutorial();
            int store = H.Build(s, BuildingType.Store);
            Sim.RunDays(s, 12);
            var me = s.Companies[0];
            long cogs0 = me.Get(Account.Cogs), cash0 = me.Cash;
            Commands.Apply(s, "player", Command.SetListing(store, ProductId.Bread, false));
            H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(store), ProductId.Bread, 300, 30);
            Sim.AdvanceDay(s);
            Assert.True(me.Cash < cash0);
            Assert.Equal(cogs0, me.Get(Account.Cogs));
            Assert.True(me.Get(Account.InTransit) > 0);
            Sim.RunDays(s, 3);
            Assert.True(me.Get(Account.Inventory) > 0);
            Assert.Equal(cogs0, me.Get(Account.Cogs));
            Commands.Apply(s, "player", Command.SetListing(store, ProductId.Bread, true));
            Sim.RunDays(s, 3);
            Assert.True(me.Get(Account.Cogs) > cogs0);
            Assert.Empty(H.Invariants(s));
        }

        [Fact]
        public void 대출_실행과_상환은_수익_비용이_아니다()
        {
            var s = H.Tutorial();
            var me = s.Companies[0];
            long cash0 = me.Cash;
            Assert.True(Commands.Apply(s, "player", Command.TakeLoan(100_000_000, 12)).Ok);
            Assert.Equal(cash0 + 100_000_000, me.Cash);
            Assert.Equal(0, me.Get(Account.Revenue));
            Assert.Equal(0, me.Get(Account.OtherIncome));
            Assert.Equal(100_000_000, -me.Get(Account.Loans));
            Assert.Equal(0, Ledger.Income(me.Month.Delta).Net);
            Assert.True(Commands.Apply(s, "player", Command.RepayLoan(me.Loans[0].Id, 40_000_000)).Ok);
            Assert.Equal(60_000_000, -me.Get(Account.Loans));
            Assert.Equal(0, Ledger.Income(me.Month.Delta).Net);
            Assert.Equal(0, me.Month.Cf[(int)CashFlow.Operating]);
            Sim.RunDays(s, 30);
            Assert.True(me.History.Last().Delta[(int)Account.Interest] > 0);
            Assert.Empty(H.Invariants(s));
        }

        [Fact]
        public void 건설은_자산이며_한도_초과_대출은_거절()
        {
            var s = H.Tutorial();
            var me = s.Companies[0];
            H.Build(s, BuildingType.Store, Tenure.Own);
            Assert.Equal(Buildings.Get(BuildingType.Store).ConstructionCost, me.Get(Account.Buildings));
            Assert.True(me.Get(Account.Land) > 0);
            Assert.Equal(0, Ledger.Income(me.Month.Delta).Opex);
            Assert.False(Commands.Apply(s, "player", Command.TakeLoan(50_000_000_000, 12)).Ok);
        }
    }

    public class 수요와_판매
    {
        [Fact]
        public void 재고가_없으면_판매할_수_없다()
        {
            var s = H.Tutorial();
            int store = H.Build(s, BuildingType.Store);
            Sim.RunDays(s, 30);
            var b = StateUtil.GetBuilding(s, store);
            Assert.All(b.Hist, h => Assert.True(h.Sold.All(x => x == 0)));
            Assert.Equal(0, s.Companies[0].Get(Account.Revenue));
        }

        [Fact]
        public void 판매량은_재고_이하_총판매는_총수요_이하()
        {
            var s = H.Game(11);
            int store = H.Build(s, BuildingType.Store);
            H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(store), ProductId.Bread, 400, 1);
            for (int d = 0; d < 200; d++)
            {
                var stocks = s.Buildings.Where(b => b.Type == BuildingType.Store).ToDictionary(b => b.Id, b => Inventory.Qty(b, ProductId.Bread));
                var arrivals = new Dictionary<int, int>();
                foreach (var sh in s.Shipments)
                    if (sh.ArriveDay == s.Day && sh.To.IsBuilding && sh.Product == ProductId.Bread)
                        arrivals[sh.To.Id] = (arrivals.TryGetValue(sh.To.Id, out var v) ? v : 0) + sh.Qty;
                Sim.AdvanceDay(s);
                var md = s.Market[(int)ProductId.Bread].Last();
                Assert.True(md.Sold <= md.Potential);
                foreach (var b in s.Buildings.Where(q => q.Type == BuildingType.Store))
                {
                    var h = b.Hist.LastOrDefault();
                    if (h == null || h.Day != s.Day - 1 || !stocks.ContainsKey(b.Id)) continue;
                    Assert.True(h.Sold[(int)ProductId.Bread] <= stocks[b.Id] + (arrivals.TryGetValue(b.Id, out var a) ? a : 0));
                }
            }
        }

        [Fact]
        public void 가격만_올리면_판매량이_줄어든다()
        {
            var results = new List<int>();
            foreach (long price in new long[] { 2500, 3000, 3600, 4500 })
            {
                var s = H.Tutorial(5);
                int store = H.Build(s, BuildingType.Store);
                H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(store), ProductId.Bread, 1000, 1);
                Sim.RunDays(s, 14);
                Commands.Apply(s, "player", Command.SetPrice(store, ProductId.Bread, price));
                Sim.RunDays(s, 14);
                results.Add(H.Sold(StateUtil.GetBuilding(s, store), ProductId.Bread));
            }
            for (int i = 1; i < results.Count; i++) Assert.True(results[i] < results[i - 1], string.Join(",", results));
        }

        static int RunWithRival(bool rivalStocked, long rivalPrice)
        {
            var s = H.Tutorial(9);
            int store = H.Build(s, BuildingType.Store);
            H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(store), ProductId.Bread, 1000, 1);
            var rival = s.Companies[1];
            rival.Ai = null; // 자동 판단 끔(조건 고정 실험)
            var (x, y) = H.BestSpot(s, BuildingType.Store);
            var r = Commands.Apply(s, rival.Id, Command.Build(BuildingType.Store, x, y, Tenure.Lease));
            Assert.True(r.Ok);
            if (rivalStocked) H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(r.Id), ProductId.Bread, 1000, 1, rival.Id);
            Commands.Apply(s, rival.Id, Command.SetPrice(r.Id, ProductId.Bread, rivalPrice));
            Sim.RunDays(s, 30);
            return H.Sold(StateUtil.GetBuilding(s, store), ProductId.Bread);
        }

        [Fact]
        public void 경쟁사_가격_인하는_내_판매를_줄인다() => Assert.True(RunWithRival(true, 2200) < RunWithRival(true, 3400));

        [Fact]
        public void 품절_매장의_수요_일부가_다른_매장으로_이동한다() => Assert.True(RunWithRival(false, 3000) > RunWithRival(true, 3000));
    }

    public class 재현성_저장
    {
        static void Script(GameState s)
        {
            if (s.Day == 0)
            {
                int store = H.Build(s, BuildingType.Store);
                H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(store), ProductId.Bread, 300, 2);
            }
            if (s.Day == 40)
            {
                var st = s.Buildings.First(b => b.Owner == "player" && b.Type == BuildingType.Store);
                Commands.Apply(s, "player", Command.SetPrice(st.Id, ProductId.Bread, 3300));
            }
            if (s.Day == 70) Commands.Apply(s, "player", Command.TakeLoan(50_000_000, 24));
        }

        [Fact]
        public void 같은_시드와_입력은_같은_결과()
        {
            var a = H.Game(77);
            var b = H.Game(77);
            for (int d = 0; d < 150; d++) { Script(a); Sim.AdvanceDay(a); Script(b); Sim.AdvanceDay(b); }
            Assert.Equal(H.Json(a), H.Json(b));
        }

        static string RunWithSpeeds(int[] pattern)
        {
            var s = H.Game(77);
            var clock = new GameClock { Speed = 1 };
            int frame = 0;
            Script(s);
            while (s.Day < 150)
            {
                clock.Speed = pattern[frame % pattern.Length];
                int days = clock.Tick(1 / 60.0);
                for (int i = 0; i < days && s.Day < 150; i++) { Sim.AdvanceDay(s); Script(s); }
                frame++;
            }
            return H.Json(s);
        }

        [Fact]
        public void 배속에_따라_결과가_달라지지_않는다()
        {
            string r1 = RunWithSpeeds(new[] { 1 });
            Assert.Equal(r1, RunWithSpeeds(new[] { 4 }));
            Assert.Equal(r1, RunWithSpeeds(new[] { 2, 0, 4, 1, 4, 4, 0, 2 }));
        }

        [Fact]
        public void 저장_불러오기_전후_상태와_이후_진행이_같다()
        {
            var a = H.Game(5);
            for (int d = 0; d < 120; d++) { Script(a); Sim.AdvanceDay(a); }
            Assert.True(a.Shipments.Count + a.Contracts.Count > 0);
            string text = SaveFormat.Serialize(a, "slot1", 1);
            var loaded = SaveFormat.Deserialize(text);
            Assert.True(loaded.Ok, loaded.Error);
            Assert.Null(loaded.Warning);
            var b = loaded.State;
            Assert.Equal(a.Companies[0].Cash, b.Companies[0].Cash);
            Assert.Equal(a.Rng, b.Rng);
            Assert.Equal(H.Json(a), H.Json(b));
            for (int d = 0; d < 120; d++) { Sim.AdvanceDay(a); Sim.AdvanceDay(b); }
            Assert.Equal(H.Json(a), H.Json(b));
        }

        [Fact]
        public void 잘못된_파일과_미래_버전은_거부_이전_버전은_변환()
        {
            Assert.False(SaveFormat.Deserialize("not json").Ok);
            Assert.False(SaveFormat.Deserialize("{\"hello\":1}").Ok);
            var a = H.Game(5);
            var file = JObject.Parse(SaveFormat.Serialize(a, "s", 1));
            var future = (JObject)file.DeepClone();
            future["saveVersion"] = 99;
            Assert.False(SaveFormat.Deserialize(future.ToString()).Ok);
            var old = (JObject)file.DeepClone();
            old["saveVersion"] = 0;
            old.Remove("checksum");
            ((JObject)old["state"]).Remove("DemandCarry");
            var r = SaveFormat.Deserialize(old.ToString());
            Assert.True(r.Ok, r.Error);
            Assert.Equal(0, r.MigratedFrom);
            Assert.NotNull(r.State.DemandCarry);
            var broken = (JObject)file.DeepClone();
            var ledger = (JArray)broken["state"]["Companies"][0]["Ledger"];
            ledger[0] = (long)ledger[0] + 1;
            Assert.False(SaveFormat.Deserialize(broken.ToString()).Ok);
        }
    }

    public class 경쟁사_제약
    {
        [Fact]
        public void 경쟁사도_현금이_없으면_건설할_수_없다()
        {
            var s = H.Game(3);
            var ai = s.Companies[1];
            ai.Ledger[(int)Account.Capital] += ai.Cash; // 대차를 유지한 채 현금 0으로
            ai.Ledger[(int)Account.Cash] = 0;
            var (x, y) = H.BestSpot(s, BuildingType.Store);
            Assert.False(Commands.Apply(s, ai.Id, Command.Build(BuildingType.Store, x, y, Tenure.Lease)).Ok);
        }

        [Fact]
        public void 일년_동안_모든_회사가_원장_생산능력_배치_규칙을_지킨다()
        {
            var s = H.Game(21);
            for (int d = 0; d < 360; d++)
            {
                Sim.AdvanceDay(s);
                Assert.Empty(H.Invariants(s));
                foreach (var b in s.Buildings)
                {
                    var h = b.Hist.LastOrDefault();
                    if (b.Def.Recipe != null && h != null && h.Day == s.Day - 1)
                        Assert.True(h.Produced <= b.Def.Recipe.BatchesPerDay * b.Def.Recipe.OutputQty);
                }
            }
            foreach (var a in s.Buildings)
                foreach (var b in s.Buildings)
                    if (a.Id < b.Id) Assert.False(Placement.Overlaps(a.X, a.Y, a.W, a.H, b.X, b.Y, b.W, b.H));
            Assert.True(s.Buildings.Count(b => b.Owner != "player" && b.Type != BuildingType.Hq) > 3);
        }

        [Fact]
        public void 배치_검사_도로_구역_중복은_거절()
        {
            var s = H.Game(3);
            Assert.False(Placement.Check(s, BuildingType.Store, 0, 0, Tenure.Lease).Ok);
            var hq = s.Buildings[0];
            Assert.False(Placement.Check(s, BuildingType.Store, hq.X, hq.Y, Tenure.Lease).Ok);
            var (x, y) = H.BestSpot(s, BuildingType.Mill, Tenure.Own);
            Assert.False(Placement.Check(s, BuildingType.Store, x, y, Tenure.Lease).Ok);
        }
    }

    public class 파산
    {
        [Fact]
        public void 현금_부족이_30일_이어지면_파산한다()
        {
            var s = H.Tutorial();
            var me = s.Companies[0];
            Commands.Apply(s, "player", Command.SetMarketing(ProductId.Bread, 1_500_000_000));
            bool warned = false;
            for (int d = 0; d < 120 && s.GameOver == null; d++)
            {
                Sim.AdvanceDay(s);
                if (s.News.Any(n => n.Text.StartsWith("자금 부족"))) warned = true;
            }
            Assert.True(warned);
            Assert.True(me.Bankrupt);
            Assert.False(s.GameOver.Won);
            Assert.Empty(H.Invariants(s));
        }
    }

    public class 튜토리얼
    {
        [Fact]
        public void 실제_행동으로_단계가_진행된다()
        {
            var s = H.Tutorial();
            Assert.Equal(0, s.Tutorial.Step);
            int store = H.Build(s, BuildingType.Store);
            Sim.CheckTutorial(s);
            Assert.Equal(1, s.Tutorial.Step);
            H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(store), ProductId.Bread, 300, 1);
            Sim.RunDays(s, 13);
            Assert.Equal(3, s.Tutorial.Step);
            Commands.Apply(s, "player", Command.SetPrice(store, ProductId.Bread, 2900));
            Sim.CheckTutorial(s);
            Assert.Equal(4, s.Tutorial.Step);
            Sim.RunDays(s, 4);
            Assert.Equal(5, s.Tutorial.Step);
            Sim.TutorialFlag(s, "financeViewed"); // 월말 전에는 인정 안 됨
            Assert.Equal(5, s.Tutorial.Step);
            while (s.Day < 31) Sim.AdvanceDay(s);
            Sim.TutorialFlag(s, "financeViewed");
            Assert.Equal(6, s.Tutorial.Step);
        }
    }

    public class 성능
    {
        [Fact]
        public void 경제_엔진_1년_처리_시간()
        {
            var s = H.Game(99, GameMode.Free, 2_000_000_000);
            int stores = 0;
            for (int y = 0; y < 48 && stores < 12; y++)
                for (int x = 0; x < 48 && stores < 12; x++)
                {
                    if (!Placement.Check(s, BuildingType.Store, x, y, Tenure.Lease).Ok) continue;
                    var r = Commands.Apply(s, "player", Command.Build(BuildingType.Store, x, y, Tenure.Lease));
                    if (!r.Ok) continue;
                    stores++;
                    H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Bread).Id), PartyRef.B(r.Id), ProductId.Bread, 200, 1);
                    H.Contract(s, PartyRef.E(H.Seller(s, ProductId.Clothing).Id), PartyRef.B(r.Id), ProductId.Clothing, 20, 1);
                }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double worst = 0;
            for (int d = 0; d < 360; d++)
            {
                var t0 = sw.Elapsed.TotalMilliseconds;
                Sim.AdvanceDay(s);
                worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds - t0);
            }
            double ms = sw.Elapsed.TotalMilliseconds;
            Console.WriteLine($"[성능] 건물 {s.Buildings.Count}개, 계약 {s.Contracts.Count}건, 1년 {ms:0}ms, 평균 {ms / 360:0.00}ms/일, 최악 {worst:0.0}ms/일");
            Assert.Equal(12, stores);
            Assert.True(ms / 360 < 16);
        }
    }
}
