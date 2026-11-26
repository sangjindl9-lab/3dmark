// 생산: 원재료를 실제로 차감하고 완제품을 실제로 입고합니다.
// 원가: 투입 재료 원가 + 그날의 가공비(생산 인건비·전력비)를 제품 원가로 자본화. 생산이 0이면 가공비는 당기 비용.
using System;
using static Eum.Engine.Ledger;

namespace Eum.Engine
{
    public struct ProductionPlan
    {
        public int Batches, MaxBatches;
        public ProductionLimit Limit;
        public long Wages, Power;
    }

    public static class Production
    {
        public static double TechQuality(Company c, ProductId p, bool farm)
        {
            int lvl = c.ResearchLevel[(int)Products.Get(p).Category];
            return Math.Min(100, (farm ? Balance.FarmBase : Balance.BaseTech) + lvl * Balance.QualityPerLevel);
        }

        public static ProductionPlan Plan(Building b)
        {
            var def = b.Def;
            var r = def.Recipe;
            int max = r.BatchesPerDay;
            int utilCap = max * b.Utilization / 100;
            int inputCap = int.MaxValue;
            int net = r.OutputQty;
            foreach (var (p, need) in r.Inputs)
            {
                inputCap = Math.Min(inputCap, Inventory.Qty(b, p) / need);
                net -= need;
            }
            int spaceCap = net > 0 ? Inventory.FreeSpace(b) / net : int.MaxValue;
            int batches = Math.Max(0, Math.Min(utilCap, Math.Min(inputCap, spaceCap)));
            var limit = ProductionLimit.None;
            if (batches < max)
            {
                if (batches == inputCap && inputCap < utilCap) limit = ProductionLimit.Input;
                else if (batches == spaceCap && spaceCap < utilCap) limit = ProductionLimit.Space;
                else if (b.Utilization < 100) limit = ProductionLimit.Utilization;
            }
            return new ProductionPlan
            {
                Batches = batches, MaxBatches = max, Limit = limit,
                Wages = Money.Round(def.Workers * Balance.FactoryWage * (0.4 + 0.6 * b.Utilization / 100.0)),
                Power = Money.Round(def.PowerPerDay * (0.2 + 0.8 * batches / (double)max)),
            };
        }

        /// <summary>하루 처리 4단계</summary>
        public static void Process(GameState s)
        {
            foreach (var b in s.Buildings)
            {
                var def = b.Def;
                if (def.Recipe == null || b.Status != BuildingStatus.Active) continue;
                var c = StateUtil.GetCompany(s, b.Owner);
                if (c.Bankrupt) continue;
                var plan = Plan(b);
                var stat = StateUtil.TodayStat(s, b);
                stat.Limit = plan.Limit;
                long conversion = plan.Wages + plan.Power;
                if (plan.Batches <= 0)
                {
                    Post(s, c, $"{b.Name} 유휴 가동비", CashFlow.Operating, b.Id, L(Account.Wages, plan.Wages), L(Account.Utilities, plan.Power), L(Account.Cash, -conversion));
                    continue;
                }
                long material = 0;
                double qSum = 0, qW = 0;
                foreach (var (p, need) in def.Recipe.Inputs)
                {
                    var (cost, quality) = Inventory.Remove(b, p, need * plan.Batches);
                    material += cost;
                    qSum += quality * need;
                    qW += need;
                }
                int outQty = def.Recipe.OutputQty * plan.Batches;
                double tech = TechQuality(c, def.Recipe.Output, def.Kind == BuildingKind.Farm);
                double q = qW > 0 ? qSum / qW * Balance.InputQualityWeight + tech * (1 - Balance.InputQualityWeight) : tech;
                Inventory.Add(b, def.Recipe.Output, outQty, material + conversion, q);
                // 재료 원가는 재고 내부 이동(순증 0), 가공비만 현금 → 재고
                Post(s, c, $"{b.Name} 생산 {Products.Get(def.Recipe.Output).Name} {outQty} (가공비 자본화)", CashFlow.Operating, b.Id,
                    L(Account.Inventory, conversion), L(Account.Cash, -conversion));
                stat.Produced = outQty;
            }
        }
    }
}
