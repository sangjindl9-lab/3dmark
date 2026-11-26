// 게임 생성과 하루 처리.
//
// ■ 하루 처리 순서(고정, AdvanceDay)
//  1. 건설 진행·완공
//  2. 외부 시장 재고 보충/소비
//  3. 배송 도착(운송 중 → 구매자 재고, 외상 지급, 외부 판매 매출 인식)
//  4. 생산(원재료 차감 → 완제품 입고, 가공비 자본화)
//  5. 계약 출하(공급자 재고 → 운송 중, 매입 대금·운송비 지급)
//  6. 소매 판매(수요 배분 → 재고 차감 → 매출·매출원가)
//  7. 일일 고정비·마케팅·당좌대월 이자
//  8. 브랜드 인지도·연구 완료
//  9. 경쟁사 AI 의사결정(다음 날부터 효과)
// 10. 지급능력 검사·파산 판정
// 11. 월말이면 감가상각·대출 상환·월 결산
// 12. 목표·튜토리얼 판정, 날짜 +1
// 플레이어 명령은 날짜 사이(처리 전)에만 적용되므로 배속과 무관하게 같은 입력이면 같은 결과가 나옵니다.
using System;
using System.Collections.Generic;
using System.Linq;
using static Eum.Engine.Ledger;

namespace Eum.Engine
{
    public sealed class NewGameOptions
    {
        public int Seed;
        public GameMode Mode;
        public Difficulty Difficulty = Difficulty.Normal;
        public string CompanyName = "이음상사";
        /// <summary>0이면 난이도 기본값</summary>
        public long Capital;
    }

    public static class Sim
    {
        public const int SaveVersion = 1;

        public static readonly (string title, string text)[] TutorialSteps =
        {
            ("부지 선택과 소매점 건설", "왼쪽 [건설] 메뉴에서 소매점을 고르고, 지도의 상업·주거지역 중 도로에 맞닿은 초록색 자리를 클릭하세요. [지도 표시 → 빵 수요]로 사람이 많은 곳을 확인할 수 있습니다."),
            ("건설 완료 기다리기", "건설에는 12일이 걸립니다. 상단의 ▶ 버튼으로 시간을 진행하세요. 기다리는 동안 다음 단계(공급 계약)를 미리 해도 됩니다."),
            ("빵 구매 계약", "왼쪽 [공급망] → [새 계약]에서 입고지로 내 소매점을, 공급자로 빵 도매상을 선택해 계약하세요. 출하 시 대금과 운송비가 현금에서 빠집니다."),
            ("판매가격 설정", "내 소매점을 클릭하고 오른쪽 상세창의 [가격·판매] 탭에서 빵 가격을 정한 뒤 [적용]을 누르세요. 매입가보다 높되 경쟁 매장보다 지나치게 비싸지 않게!"),
            ("첫 매출", "빵이 도착하면 주변 주민이 구매합니다. 시간을 진행해 첫 매출을 기다리세요."),
            ("월말 결산", "매달 30일이 지나면 결산이 이루어집니다. 월말까지 진행한 뒤 [재무] 화면에서 손익계산서를 확인하세요."),
            ("튜토리얼 완료", "축하합니다! 이제 매장을 늘리거나, 공장을 지어 직접 생산해 보세요. 자유 경영 모드에서는 3개 경쟁사가 함께 경쟁합니다."),
        };

        static readonly (string id, string name, string color, Strategy strategy)[] AiDefs =
        {
            ("ai1", "알뜰유통", "#e3a21a", Strategy.LowCost),
            ("ai2", "프레스티지", "#9b59b6", Strategy.Premium),
            ("ai3", "한결산업", "#d64541", Strategy.Vertical),
        };

        static Company MakeCompany(string id, string name, string color, bool isPlayer, Strategy? strategy, int firstEval) => new Company
        {
            Id = id, Name = name, Color = color, IsPlayer = isPlayer,
            Ai = strategy == null ? null : new AiState { Strategy = strategy.Value, NextEvalDay = firstEval },
        };

        static void PlaceHq(GameState s, Company c, int index)
        {
            // 상업지역 중 도로에 닿는 자리를 중심에서 가까운 순으로 결정적 탐색
            int n = s.Map.Size;
            var cand = new List<(int x, int y, double d)>();
            for (int y = 0; y < n - 1; y++)
                for (int x = 0; x < n - 1; x++)
                    if (Placement.Check(s, BuildingType.Hq, x, y, Tenure.Lease).Ok)
                        cand.Add((x, y, Math.Abs(x - n / 2.0) + Math.Abs(y - n / 2.0)));
            cand.Sort((a, b) => a.d != b.d ? a.d.CompareTo(b.d) : a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            var pick = cand[Math.Min(cand.Count - 1, index * 7)];
            var chk = Placement.Check(s, BuildingType.Hq, pick.x, pick.y, Tenure.Lease);
            s.Buildings.Add(Commands.MakeBuilding(s, c, BuildingType.Hq, pick.x, pick.y, Tenure.Lease, chk.LandCost, Money.Round(chk.LeasePerDay * Balance.HqLeaseShare)));
        }

        public static List<Objective> DefaultObjectives() => new List<Objective>
        {
            new Objective { Id = "profit3", Kind = ObjectiveKind.ProfitStreak, Label = "3개월 연속 순이익 흑자", Target = 3 },
            new Objective { Id = "share", Kind = ObjectiveKind.MarketShare, Label = "빵 시장점유율 30% 달성(최근 30일, 도시 수요의 30% 이상이 거래되는 시장)", Target = 0.3, Product = ProductId.Bread },
            new Objective { Id = "chain", Kind = ObjectiveKind.FullChain, Label = "밀 농장 → 제분소 → 제빵공장 → 소매점 자체 공급망 완성", Target = 1 },
            new Objective { Id = "value", Kind = ObjectiveKind.CompanyValue, Label = "기업가치 20억원 달성", Target = 2_000_000_000 },
        };

        public static GameState NewGame(NewGameOptions o)
        {
            var (map, districts) = CityGen.Generate(o.Seed);
            var diff = Balance.Diff(o.Difficulty);
            var s = new GameState
            {
                SaveVersion = SaveVersion,
                Seed = o.Seed,
                Rng = unchecked((uint)o.Seed * 2654435761u),
                Mode = o.Mode,
                Difficulty = o.Difficulty,
                Map = map,
                Districts = districts,
                Objectives = o.Mode == GameMode.Free ? DefaultObjectives() : new List<Objective>(),
                Tutorial = o.Mode == GameMode.Tutorial ? new TutorialState() : null,
            };
            s.Externals = Market.Create(s);
            var me = MakeCompany("player", string.IsNullOrWhiteSpace(o.CompanyName) ? "이음상사" : o.CompanyName.Trim(), "#2f80ed", true, null, 0);
            s.Companies.Add(me);
            var ais = o.Mode == GameMode.Tutorial ? AiDefs.Take(1) : AiDefs;
            int i = 0;
            foreach (var a in ais) s.Companies.Add(MakeCompany(a.id, a.name, a.color, false, a.strategy, o.Mode == GameMode.Tutorial ? 20 : i++));
            i = 0;
            foreach (var c in s.Companies)
            {
                long capital = c.IsPlayer ? (o.Capital > 0 ? o.Capital : diff.Capital) : diff.AiCapital;
                Post(s, c, "설립 자본금 납입", CashFlow.Financing, -1, L(Account.Cash, capital), L(Account.Capital, -capital));
                PlaceHq(s, c, i++);
            }
            StateUtil.AddNews(s, NewsKind.Info, $"{me.Name} 설립. 초기 자본금으로 사업을 시작하세요.", me.Id);
            foreach (var c in s.Companies)
                if (c.Ai != null) StateUtil.AddNews(s, NewsKind.Competitor, $"경쟁사 {c.Name}({Ai.Profile(c.Ai.Strategy).Label})이(가) 시장에 진입했습니다.", c.Id, new NavTarget(Panel.Competitors));
            return s;
        }

        static void ProcessConstruction(GameState s)
        {
            foreach (var b in s.Buildings)
            {
                if (b.Status != BuildingStatus.Construction || s.Day < b.CompleteDay) continue;
                b.Status = BuildingStatus.Active;
                var owner = StateUtil.GetCompany(s, b.Owner);
                if (owner.IsPlayer)
                    StateUtil.AddNews(s, NewsKind.Construction, $"{b.Name} 완공!" + (b.Type == BuildingType.Store ? " 공급 계약을 맺고 가격을 정하세요." : ""), owner.Id, new NavTarget(Panel.Building, b.Id));
                else
                    StateUtil.AddNews(s, NewsKind.Competitor, $"{owner.Name}의 {b.Def.Name}이(가) 문을 열었습니다.", owner.Id);
            }
        }

        static void ProcessResearch(GameState s)
        {
            foreach (var c in s.Companies)
            {
                var p = c.Research;
                if (p == null || s.Day < p.EndDay) continue;
                c.ResearchLevel[(int)p.Category]++;
                c.Research = null;
                if (c.IsPlayer)
                    StateUtil.AddNews(s, NewsKind.Info, $"{(p.Category == ProductCategory.Food ? "식품" : "의류")} 품질 연구 {c.ResearchLevel[(int)p.Category]}단계 완료: 자사 생산 품질 +{Balance.QualityPerLevel}", c.Id, new NavTarget(Panel.Research));
            }
        }

        public static int ProfitStreak(Company c)
        {
            int n = 0;
            for (int i = c.History.Count - 1; i >= 0; i--)
            {
                if (Income(c.History[i].Delta).Net > 0) n++;
                else break;
            }
            return n;
        }

        public static bool HasFullBreadChain(GameState s, string companyId)
        {
            BuildingType? TypeOf(int id)
            {
                var b = StateUtil.GetBuilding(s, id);
                return b != null && b.Owner == companyId && b.Status == BuildingStatus.Active ? b.Type : (BuildingType?)null;
            }
            var links = s.Contracts.Where(k => k.Active && k.Owner == companyId && k.Seller.IsBuilding && k.Buyer.IsBuilding)
                .Select(k => (f: TypeOf(k.Seller.Id), t: TypeOf(k.Buyer.Id), p: k.Product)).ToList();
            bool Has(BuildingType f, BuildingType t, ProductId p) => links.Any(l => l.f == f && l.t == t && l.p == p);
            bool bakeryToStore = Has(BuildingType.Bakery, BuildingType.Store, ProductId.Bread)
                                 || (Has(BuildingType.Bakery, BuildingType.Warehouse, ProductId.Bread) && Has(BuildingType.Warehouse, BuildingType.Store, ProductId.Bread));
            bool produced = s.Buildings.Any(b => b.Owner == companyId && b.Type == BuildingType.Bakery && b.Hist.Skip(Math.Max(0, b.Hist.Count - 7)).Any(h => h.Produced > 0));
            return Has(BuildingType.WheatFarm, BuildingType.Mill, ProductId.Wheat) && Has(BuildingType.Mill, BuildingType.Bakery, ProductId.Flour) && bakeryToStore && produced;
        }

        public static double ObjectiveProgress(GameState s, Objective o)
        {
            var me = StateUtil.Player(s);
            switch (o.Kind)
            {
                case ObjectiveKind.ProfitStreak: return ProfitStreak(me) / o.Target;
                case ObjectiveKind.MarketShare:
                {
                    // 30일치 기록이 있고 시장 판매가 잠재 수요의 30% 이상일 때만 인정(독점 초기 시장 제외)
                    var ms = Demand.Share(s, o.Product, 30);
                    double prog = ms.ShareOf(me.Id) / o.Target;
                    int days = s.Market[(int)o.Product]?.Count ?? 0;
                    if (days < 30 || ms.Sold < ms.Potential * 0.3) return Math.Min(0.99, prog);
                    return prog;
                }
                case ObjectiveKind.FullChain: return HasFullBreadChain(s, me.Id) ? 1 : 0;
                case ObjectiveKind.CompanyValue: return CompanyValue(me) / o.Target;
            }
            return 0;
        }

        static void CheckObjectives(GameState s)
        {
            foreach (var o in s.Objectives)
            {
                if (o.Done || ObjectiveProgress(s, o) < 1) continue;
                o.Done = true;
                o.DoneDay = s.Day;
                StateUtil.AddNews(s, NewsKind.Info, $"목표 달성: {o.Label}", "player", new NavTarget(Panel.Company));
            }
            if (s.Objectives.Count > 0 && s.Objectives.All(o => o.Done) && s.GameOver == null)
                s.GameOver = new GameOver { Day = s.Day, Won = true, Reason = "모든 경영 목표를 달성했습니다! 계속 플레이할 수 있습니다." };
        }

        public static void CheckTutorial(GameState s)
        {
            var t = s.Tutorial;
            if (t == null) return;
            var me = StateUtil.Player(s);
            var stores = StateUtil.CompanyBuildings(s, me.Id, BuildingType.Store);
            int before = t.Step;
            if (t.Step == 0 && stores.Count > 0) t.Step = 1;
            if (t.Step == 1 && stores.Any(b => b.Status == BuildingStatus.Active)) t.Step = 2;
            if (t.Step == 2 && s.Contracts.Any(k => k.Owner == me.Id && k.Product == ProductId.Bread && k.Buyer.IsBuilding && stores.Any(b => b.Id == k.Buyer.Id))) t.Step = 3;
            if (t.Step == 3 && t.Flags.Contains("priceSet")) t.Step = 4;
            if (t.Step == 4 && stores.Any(b => b.Hist.Any(h => h.Sold[(int)ProductId.Bread] > 0))) t.Step = 5;
            if (t.Step == 5 && me.History.Any(m => Income(m.Delta).Revenue > 0)) t.Flags.Add("monthClosedAfterSale");
            if (t.Step == 5 && t.Flags.Contains("monthClosedAfterSale") && t.Flags.Contains("financeViewed")) t.Step = 6;
            if (t.Step != before) StateUtil.AddNews(s, NewsKind.Info, $"튜토리얼: {TutorialSteps[t.Step].title}", me.Id);
        }

        /// <summary>화면 열람 같은 비시뮬레이션 행동을 튜토리얼에 알림</summary>
        public static void TutorialFlag(GameState s, string flag)
        {
            if (s.Tutorial == null) return;
            // 재무 화면 확인은 첫 매출 후 월말 결산이 끝난 다음에만 인정
            if (flag == "financeViewed" && !s.Tutorial.Flags.Contains("monthClosedAfterSale")) return;
            s.Tutorial.Flags.Add(flag);
            CheckTutorial(s);
        }

        public static void AdvanceDay(GameState s)
        {
            if (s.GameOver != null && !s.GameOver.Won) return;
            ProcessConstruction(s);
            Market.Update(s);
            Contracts.ProcessArrivals(s);
            Production.Process(s);
            Contracts.ProcessShipments(s);
            Demand.ProcessSales(s);
            Finance.ProcessDailyCosts(s);
            Finance.UpdateBrands(s);
            ProcessResearch(s);
            Ai.Run(s);
            Finance.CheckSolvency(s);
            if (Calendar.IsMonthEnd(s.Day)) Finance.ProcessMonthEnd(s);
            CheckObjectives(s);
            CheckTutorial(s);
            s.Day++;
        }

        public static void RunDays(GameState s, int n)
        {
            for (int i = 0; i < n; i++) AdvanceDay(s);
        }
    }
}
