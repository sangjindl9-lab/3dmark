// 명령 API. 플레이어 UI와 경쟁사 AI가 같은 함수를 호출하며, 같은 현금·배치·재고 검증을 받습니다.
using System;
using static Eum.Engine.Ledger;

namespace Eum.Engine
{
    public enum CommandType
    {
        Build, Sell, SetPrice, SetListing, SetStaff, SetUtilization, CreateContract, UpdateContract, CancelContract,
        TakeLoan, RepayLoan, SetMarketing, StartResearch, Rename,
    }

    public sealed class Command
    {
        public CommandType Type;
        public BuildingType Building;
        public int X, Y;
        public Tenure Tenure;
        public int BuildingId = -1;
        public ProductId Product;
        public long Amount;   // 가격, 대출 금액, 마케팅 월 예산
        public int Value;     // 직원 단계, 가동률, 상환 기간
        public bool Flag;     // 판매 여부
        public int ContractId = -1;
        public int LoanId = -1;
        public ContractInput Contract;
        public int Qty, IntervalDays;
        public ShortagePolicy Shortage;
        public ProductCategory Category;
        public string Name;

        public static Command Build(BuildingType t, int x, int y, Tenure tenure) => new Command { Type = CommandType.Build, Building = t, X = x, Y = y, Tenure = tenure };
        public static Command Sell(int id) => new Command { Type = CommandType.Sell, BuildingId = id };
        public static Command SetPrice(int id, ProductId p, long price) => new Command { Type = CommandType.SetPrice, BuildingId = id, Product = p, Amount = price };
        public static Command SetListing(int id, ProductId p, bool on) => new Command { Type = CommandType.SetListing, BuildingId = id, Product = p, Flag = on };
        public static Command SetStaff(int id, int level) => new Command { Type = CommandType.SetStaff, BuildingId = id, Value = level };
        public static Command SetUtilization(int id, int v) => new Command { Type = CommandType.SetUtilization, BuildingId = id, Value = v };
        public static Command CreateContract(ContractInput c) => new Command { Type = CommandType.CreateContract, Contract = c };
        public static Command UpdateContract(int id, int qty, int interval, ShortagePolicy sp) => new Command { Type = CommandType.UpdateContract, ContractId = id, Qty = qty, IntervalDays = interval, Shortage = sp };
        public static Command CancelContract(int id) => new Command { Type = CommandType.CancelContract, ContractId = id };
        public static Command TakeLoan(long amount, int term) => new Command { Type = CommandType.TakeLoan, Amount = amount, Value = term };
        public static Command RepayLoan(int id, long amount) => new Command { Type = CommandType.RepayLoan, LoanId = id, Amount = amount };
        public static Command SetMarketing(ProductId p, long monthly) => new Command { Type = CommandType.SetMarketing, Product = p, Amount = monthly };
        public static Command StartResearch(ProductCategory cat) => new Command { Type = CommandType.StartResearch, Category = cat };
        public static Command Rename(int id, string name) => new Command { Type = CommandType.Rename, BuildingId = id, Name = name };
    }

    public static class Commands
    {
        static string NextName(GameState s, Company c, BuildingType t)
        {
            int n = 1;
            foreach (var b in s.Buildings) if (b.Owner == c.Id && b.Type == t) n++;
            while (s.Buildings.Exists(b => b.Name == $"{c.Name} {Buildings.Get(t).Name} {n}호")) n++;
            return $"{c.Name} {Buildings.Get(t).Name} {n}호";
        }

        public static Building MakeBuilding(GameState s, Company c, BuildingType t, int x, int y, Tenure tenure, long landValue, long leasePerDay)
        {
            var def = Buildings.Get(t);
            var b = new Building
            {
                Id = s.NextId++,
                Type = t,
                Owner = c.Id,
                Name = t == BuildingType.Hq ? $"{c.Name} 본사" : NextName(s, c, t),
                X = x, Y = y, W = def.W, H = def.H,
                Tenure = tenure,
                LandValue = landValue,
                LeasePerDay = tenure == Tenure.Lease ? leasePerDay : 0,
                Status = def.ConstructionDays > 0 ? BuildingStatus.Construction : BuildingStatus.Active,
                StartDay = s.Day,
                CompleteDay = s.Day + def.ConstructionDays,
                Capex = def.ConstructionCost,
            };
            if (t == BuildingType.Store)
                foreach (var p in Products.Consumer) b.Listings[(int)p] = new Listing { Price = Products.Get(p).RefPrice, Enabled = true };
            return b;
        }

        public static long ResearchCost(Company c, ProductCategory cat) =>
            (long)Math.Round(Balance.ResearchBaseCost * Math.Pow(Balance.ResearchCostGrowth, c.ResearchLevel[(int)cat]) / 1_000_000) * 1_000_000;

        public static Result Apply(GameState s, string companyId, Command cmd)
        {
            var c = StateUtil.GetCompany(s, companyId);
            if (c.IsPlayer && s.GameOver != null && !s.GameOver.Won) return Result.Fail("게임이 종료되었습니다");
            if (c.Bankrupt) return Result.Fail("파산한 회사입니다");
            var r = Dispatch(s, c, cmd);
            if (r.Ok && c.IsPlayer && s.Tutorial != null)
            {
                if (cmd.Type == CommandType.SetPrice) s.Tutorial.Flags.Add("priceSet");
                if (cmd.Type == CommandType.CreateContract) s.Tutorial.Flags.Add("contract");
            }
            return r;
        }

        static Building Own(GameState s, Company c, int id)
        {
            var b = StateUtil.GetBuilding(s, id);
            return b != null && b.Owner == c.Id ? b : null;
        }

        static Result Dispatch(GameState s, Company c, Command cmd)
        {
            const string notMine = "자사 건물이 아닙니다";
            switch (cmd.Type)
            {
                case CommandType.Build:
                {
                    if (cmd.Building == BuildingType.Hq) return Result.Fail("지을 수 없는 건물입니다");
                    var chk = Placement.Check(s, cmd.Building, cmd.X, cmd.Y, cmd.Tenure);
                    if (!chk.Ok) return Result.Fail(string.Join(", ", chk.Reasons));
                    if (c.Cash < chk.ConstructionCost) return Result.Fail($"현금 부족: 필요 {Money.Won(chk.ConstructionCost)}, 보유 {Money.Won(c.Cash)}");
                    var b = MakeBuilding(s, c, cmd.Building, cmd.X, cmd.Y, cmd.Tenure, chk.LandCost, chk.LeasePerDay);
                    s.Buildings.Add(b);
                    // 건설비는 비용이 아니라 건물 자산, 토지 매입은 토지 자산
                    Post(s, c, $"{b.Name} 건설비", CashFlow.Investing, b.Id, L(Account.Buildings, b.Capex), L(Account.Cash, -b.Capex));
                    if (cmd.Tenure == Tenure.Own)
                        Post(s, c, $"{b.Name} 부지 매입", CashFlow.Investing, b.Id, L(Account.Land, chk.LandCost), L(Account.Cash, -chk.LandCost));
                    return Result.Success(b.Id);
                }
                case CommandType.Sell:
                {
                    var b = Own(s, c, cmd.BuildingId);
                    if (b == null) return Result.Fail(notMine);
                    string name = b.Name;
                    var r = Finance.SellBuilding(s, c, b.Id);
                    if (r.Ok && !c.IsPlayer) StateUtil.AddNews(s, NewsKind.Competitor, $"{c.Name}이(가) {name}을(를) 정리했습니다.", c.Id);
                    return r;
                }
                case CommandType.SetPrice:
                {
                    var b = Own(s, c, cmd.BuildingId);
                    if (b == null) return Result.Fail(notMine);
                    var l = b.Listings[(int)cmd.Product];
                    if (l == null) return Result.Fail("이 매장에서 취급하지 않는 상품입니다");
                    if (cmd.Amount < 10 || cmd.Amount > Products.Get(cmd.Product).RefPrice * 10) return Result.Fail("가격 범위를 벗어났습니다");
                    l.Price = cmd.Amount;
                    l.UserSet = true;
                    return Result.Success();
                }
                case CommandType.SetListing:
                {
                    var b = Own(s, c, cmd.BuildingId);
                    if (b == null) return Result.Fail(notMine);
                    var l = b.Listings[(int)cmd.Product];
                    if (l == null) return Result.Fail("취급 불가 상품");
                    l.Enabled = cmd.Flag;
                    return Result.Success();
                }
                case CommandType.SetStaff:
                {
                    var b = Own(s, c, cmd.BuildingId);
                    if (b == null) return Result.Fail(notMine);
                    if (b.Type != BuildingType.Store) return Result.Fail("매장만 서비스 수준을 바꿀 수 있습니다");
                    if (cmd.Value < 1 || cmd.Value > 3) return Result.Fail("1~3단계");
                    b.StaffLevel = cmd.Value;
                    return Result.Success();
                }
                case CommandType.SetUtilization:
                {
                    var b = Own(s, c, cmd.BuildingId);
                    if (b == null) return Result.Fail(notMine);
                    if (b.Def.Recipe == null) return Result.Fail("생산시설이 아닙니다");
                    b.Utilization = Math.Max(0, Math.Min(100, cmd.Value));
                    return Result.Success();
                }
                case CommandType.CreateContract:
                    return Contracts.Create(s, c.Id, cmd.Contract);
                case CommandType.UpdateContract:
                {
                    var k = s.Contracts.Find(q => q.Id == cmd.ContractId && q.Owner == c.Id);
                    if (k == null) return Result.Fail("계약 없음");
                    if (cmd.Qty < 1 || cmd.Qty > 20000) return Result.Fail("수량 1~20,000");
                    if (cmd.IntervalDays < 1 || cmd.IntervalDays > 30) return Result.Fail("주기 1~30일");
                    k.Qty = cmd.Qty;
                    if (k.IntervalDays != cmd.IntervalDays)
                    {
                        k.NextShipDay = Math.Min(k.NextShipDay, s.Day + cmd.IntervalDays);
                        k.IntervalDays = cmd.IntervalDays;
                    }
                    k.Shortage = cmd.Shortage;
                    return Result.Success();
                }
                case CommandType.CancelContract:
                    return Contracts.Cancel(s, c.Id, cmd.ContractId);
                case CommandType.TakeLoan:
                    return Finance.TakeLoan(s, c, cmd.Amount, cmd.Value);
                case CommandType.RepayLoan:
                    return Finance.RepayLoan(s, c, cmd.LoanId, cmd.Amount);
                case CommandType.SetMarketing:
                    if (Products.Get(cmd.Product).Tier != ProductTier.Consumer) return Result.Fail("소비재만 마케팅할 수 있습니다");
                    if (cmd.Amount < 0 || cmd.Amount > 2_000_000_000) return Result.Fail("예산 범위 오류");
                    c.Marketing[(int)cmd.Product] = cmd.Amount;
                    return Result.Success();
                case CommandType.StartResearch:
                {
                    if (c.Research != null) return Result.Fail("이미 진행 중인 연구가 있습니다");
                    if (c.ResearchLevel[(int)cmd.Category] >= Balance.ResearchMaxLevel) return Result.Fail("최고 단계입니다");
                    long cost = ResearchCost(c, cmd.Category);
                    if (c.Cash < cost) return Result.Fail($"현금 부족(필요 {Money.Won(cost)})");
                    Post(s, c, $"{(cmd.Category == ProductCategory.Food ? "식품" : "의류")} 품질 연구 착수", CashFlow.Operating, -1, L(Account.Research, cost), L(Account.Cash, -cost));
                    c.Research = new ResearchProject { Category = cmd.Category, EndDay = s.Day + Balance.ResearchDays, Cost = cost };
                    return Result.Success();
                }
                case CommandType.Rename:
                {
                    var b = Own(s, c, cmd.BuildingId);
                    if (b == null) return Result.Fail(notMine);
                    string name = (cmd.Name ?? "").Trim();
                    if (name.Length == 0) return Result.Fail("이름을 입력하세요");
                    b.Name = name.Length > 30 ? name.Substring(0, 30) : name;
                    return Result.Success();
                }
            }
            return Result.Fail("알 수 없는 명령");
        }
    }
}
