// 재무: 일일 운영비, 마케팅, 당좌대월 이자, 대출, 감가상각, 월말 결산, 자산 매각, 파산
using System;
using static Eum.Engine.Ledger;

namespace Eum.Engine
{
    public struct FixedCosts
    {
        public long Wages, Rent, Maintenance, Utilities;
        public long Total => Wages + Rent + Maintenance + Utilities;
    }

    public static class Finance
    {
        public static int StoreStaff(Building b) => Engine.Balance.StaffByLevel[b.StaffLevel - 1];

        /// <summary>생산시설 외 고정비(공장·농장 인건비·전력비는 생산 단계에서 계산)</summary>
        public static FixedCosts DailyFixed(Building b)
        {
            var def = b.Def;
            bool active = b.Status == BuildingStatus.Active;
            long wages = 0;
            if (active)
            {
                if (b.Type == BuildingType.Store) wages = StoreStaff(b) * Engine.Balance.RetailWage;
                else if (b.Type == BuildingType.Hq) wages = def.Workers * Engine.Balance.OfficeWage;
                else if (b.Type == BuildingType.Warehouse) wages = def.Workers * Engine.Balance.FactoryWage;
            }
            return new FixedCosts
            {
                Wages = wages,
                Rent = b.Tenure == Tenure.Lease ? b.LeasePerDay : 0,
                Maintenance = active ? def.MaintenancePerDay : 0,
                Utilities = active && def.Recipe == null ? def.PowerPerDay : 0,
            };
        }

        /// <summary>하루 처리 7단계</summary>
        public static void ProcessDailyCosts(GameState s)
        {
            foreach (var b in s.Buildings.ToArray())
            {
                var c = StateUtil.GetCompany(s, b.Owner);
                if (c.Bankrupt) continue;
                var f = DailyFixed(b);
                if (f.Total == 0) continue;
                Post(s, c, $"{b.Name} 일일 운영비", CashFlow.Operating, b.Id,
                    L(Account.Wages, f.Wages), L(Account.Rent, f.Rent), L(Account.Maintenance, f.Maintenance), L(Account.Utilities, f.Utilities), L(Account.Cash, -f.Total));
            }
            foreach (var c in s.Companies)
            {
                if (c.Bankrupt) continue;
                foreach (var p in Products.Consumer)
                {
                    long monthly = c.Marketing[(int)p];
                    if (monthly <= 0) continue;
                    long daily = Money.Round(monthly / (double)Engine.Balance.DaysPerMonth);
                    Post(s, c, $"{Products.Get(p).Name} 마케팅", CashFlow.Operating, -1, L(Account.Marketing, daily), L(Account.Cash, -daily));
                }
                if (c.Cash < 0)
                {
                    long interest = Money.Round(-c.Cash * Engine.Balance.OverdraftRate / 360);
                    Post(s, c, "당좌대월 이자", CashFlow.Operating, -1, L(Account.Interest, interest), L(Account.Cash, -interest));
                }
            }
        }

        /// <summary>하루 처리 8단계: 브랜드 인지도</summary>
        public static void UpdateBrands(GameState s)
        {
            long pop = 0;
            foreach (var d in s.Districts) pop += d.Population;
            double scale = 100_000.0 / Math.Max(1, pop);
            foreach (var c in s.Companies)
                foreach (var p in Products.Consumer)
                {
                    double a = c.Brand[(int)p];
                    double spend = c.Bankrupt ? 0 : c.Marketing[(int)p] / (double)Engine.Balance.DaysPerMonth;
                    int stores = 0;
                    foreach (var b in s.Buildings)
                        if (b.Owner == c.Id && b.Type == BuildingType.Store && b.Status == BuildingStatus.Active && b.Listings[(int)p] != null && b.Listings[(int)p].Enabled) stores++;
                    double gain = (Engine.Balance.MarketingGainPerWon * spend * scale + 0.02 * stores) * (1 - a / 100);
                    c.Brand[(int)p] = Math.Max(0, Math.Min(100, a + gain - Engine.Balance.BrandDecay * a));
                }
        }

        public static double LoanRate(GameState s, Company c)
        {
            var bs = Ledger.Balance(c);
            double debt = -c.Get(Account.Loans);
            double lev = bs.Assets > 0 ? debt / bs.Assets : 1;
            return Math.Max(0.02, Engine.Balance.BaseRate + Engine.Balance.LeveragePremium * lev + Engine.Balance.Diff(s.Difficulty).LoanRateAdj);
        }

        public static long CreditLimit(Company c)
        {
            var bs = Ledger.Balance(c);
            long collateral = c.Get(Account.Land) + c.Get(Account.Buildings) + c.Get(Account.AccumDep);
            double raw = Math.Max(0, bs.Equity) * Engine.Balance.EquityMultiple + collateral * Engine.Balance.CollateralRate + c.Get(Account.Loans);
            return Math.Max(0, (long)Math.Floor(raw / 1_000_000) * 1_000_000);
        }

        public static Result TakeLoan(GameState s, Company c, long amount, int termMonths)
        {
            if (amount < 10_000_000) return Result.Fail("대출은 1,000만원 이상이어야 합니다");
            if (termMonths != 12 && termMonths != 24 && termMonths != 36 && termMonths != 60) return Result.Fail("상환 기간은 12·24·36·60개월 중 선택합니다");
            long limit = CreditLimit(c);
            if (amount > limit) return Result.Fail($"대출 한도 초과(한도 {Money.Won(limit)})");
            double rate = LoanRate(s, c);
            int id = s.NextId++;
            c.Loans.Add(new Loan { Id = id, Principal = amount, Remaining = amount, AnnualRate = rate, TermMonths = termMonths, StartDay = s.Day });
            // 대출 실행: 현금↑ 차입금(부채)↑. 수익이 아닙니다.
            Post(s, c, $"대출 실행 {Money.Won(amount)} (연 {rate * 100:0.0}%, {termMonths}개월)", CashFlow.Financing, -1, L(Account.Cash, amount), L(Account.Loans, -amount));
            return Result.Success(id);
        }

        public static Result RepayLoan(GameState s, Company c, int loanId, long amount)
        {
            var loan = c.Loans.Find(l => l.Id == loanId);
            if (loan == null) return Result.Fail("대출을 찾을 수 없습니다");
            long pay = Math.Min(amount, loan.Remaining);
            if (pay <= 0) return Result.Fail("상환 금액이 올바르지 않습니다");
            if (c.Cash < pay) return Result.Fail("현금이 부족합니다");
            // 원금 상환: 부채↓ 현금↓. 비용이 아닙니다.
            Post(s, c, $"대출 원금 조기상환 {Money.Won(pay)}", CashFlow.Financing, -1, L(Account.Loans, pay), L(Account.Cash, -pay));
            loan.Remaining -= pay;
            if (loan.Remaining <= 0) c.Loans.Remove(loan);
            return Result.Success();
        }

        public static long SaleProceeds(Building b) =>
            Money.Round((b.Capex - b.AccumDep) * Engine.Balance.BuildingSaleRecovery) + (b.Tenure == Tenure.Own ? Money.Round(b.LandValue * Engine.Balance.LandSaleRecovery) : 0);

        /// <summary>건물 매각: 장부가 × 회수율, 보유 토지 × 회수율, 재고는 원가 50%로 처분</summary>
        public static Result SellBuilding(GameState s, Company c, int buildingId)
        {
            var b = StateUtil.GetBuilding(s, buildingId);
            if (b == null || b.Owner != c.Id) return Result.Fail("자사 건물이 아닙니다");
            if (b.Type == BuildingType.Hq) return Result.Fail("본사는 매각할 수 없습니다");
            long netBook = b.Capex - b.AccumDep;
            long landBook = b.Tenure == Tenure.Own ? b.LandValue : 0;
            long proceeds = SaleProceeds(b);
            long gainLoss = proceeds - (netBook + landBook);
            Post(s, c, $"{b.Name} 매각(건물·토지)", CashFlow.Investing, b.Id,
                L(Account.Cash, proceeds), L(Account.AccumDep, b.AccumDep), L(Account.Buildings, -b.Capex), L(Account.Land, -landBook),
                gainLoss >= 0 ? L(Account.OtherIncome, -gainLoss) : L(Account.OtherLoss, -gainLoss));
            long invCost = 0;
            foreach (var lot in b.Inv) if (lot != null) invCost += lot.Cost;
            if (invCost > 0)
            {
                long invProceeds = Money.Round(invCost * 0.5);
                Post(s, c, $"{b.Name} 재고 처분", CashFlow.Operating, b.Id, L(Account.Cash, invProceeds), L(Account.OtherLoss, invCost - invProceeds), L(Account.Inventory, -invCost));
            }
            Contracts.DropForBuilding(s, b.Id);
            s.Buildings.Remove(b);
            return Result.Success();
        }

        /// <summary>월말: 감가상각, 대출 이자·원금 상환, 결산</summary>
        public static void ProcessMonthEnd(GameState s)
        {
            foreach (var c in s.Companies)
            {
                if (c.Bankrupt) continue;
                foreach (var b in s.Buildings)
                {
                    if (b.Owner != c.Id || b.Status != BuildingStatus.Active || b.Capex <= 0) continue;
                    long monthly = Math.Min(Money.Round(b.Capex / (double)b.Def.LifeMonths), b.Capex - b.AccumDep);
                    if (monthly <= 0) continue;
                    b.AccumDep += monthly;
                    Post(s, c, $"{b.Name} 감가상각", CashFlow.None, b.Id, L(Account.Depreciation, monthly), L(Account.AccumDep, -monthly));
                }
                foreach (var loan in c.Loans.ToArray())
                {
                    long interest = Money.Round(loan.Remaining * loan.AnnualRate / 12);
                    int left = loan.TermMonths - loan.MonthsPaid;
                    long principal = left <= 1 ? loan.Remaining : Math.Min(loan.Remaining, Money.Round(loan.Principal / (double)loan.TermMonths));
                    Post(s, c, $"대출 이자(연 {loan.AnnualRate * 100:0.0}%)", CashFlow.Operating, -1, L(Account.Interest, interest), L(Account.Cash, -interest));
                    Post(s, c, "대출 원금 정기상환", CashFlow.Financing, -1, L(Account.Loans, principal), L(Account.Cash, -principal));
                    loan.Remaining -= principal;
                    loan.MonthsPaid++;
                    if (loan.Remaining <= 0) c.Loans.Remove(loan);
                }
            }
            int next = Calendar.MonthIndex(s.Day) + 1;
            foreach (var c in s.Companies)
            {
                var inc = Income(c.Month.Delta);
                StartNextMonth(s, c, next);
                if (c.IsPlayer)
                    StateUtil.AddNews(s, NewsKind.Finance, $"월말 결산: 매출 {Money.Won(inc.Revenue)}, 영업이익 {Money.Won(inc.Operating)}, 순이익 {Money.Won(inc.Net)}", c.Id, new NavTarget(Panel.Finance));
            }
            foreach (var b in s.Buildings)
            {
                if (b.PlLast == null) continue;
                b.LossMonths = b.Status == BuildingStatus.Active && Income(b.PlLast).Operating < 0 ? b.LossMonths + 1 : 0;
            }
        }

        /// <summary>자금 부족 경고·파산 판정</summary>
        public static void CheckSolvency(GameState s)
        {
            int grace = Engine.Balance.BankruptcyGraceDays;
            foreach (var c in s.Companies)
            {
                if (c.Bankrupt) continue;
                if (c.Cash >= 0) { c.NegativeCashDays = 0; continue; }
                c.NegativeCashDays++;
                int n = c.NegativeCashDays;
                if (c.IsPlayer && (n == 1 || n == 10 || n == 20 || n == 25 || n == 28))
                    StateUtil.AddNews(s, NewsKind.Warning, $"자금 부족! 현금 {Money.Won(c.Cash)}. {grace - n}일 안에 현금을 회복하지 못하면 파산합니다. (대출·건물 매각·계약 축소)", c.Id, new NavTarget(Panel.Finance));
                if (n >= grace) DeclareBankruptcy(s, c);
            }
        }

        public static void DeclareBankruptcy(GameState s, Company c)
        {
            c.Bankrupt = true;
            Array.Clear(c.Marketing, 0, c.Marketing.Length);
            s.Contracts.RemoveAll(k => k.Owner == c.Id);
            if (c.IsPlayer)
            {
                s.GameOver = new GameOver { Day = s.Day, Won = false, Reason = $"{Engine.Balance.BankruptcyGraceDays}일 동안 현금 부족 상태가 이어져 파산했습니다." };
                StateUtil.AddNews(s, NewsKind.Warning, $"{c.Name} 파산", c.Id);
                return;
            }
            foreach (var b in StateUtil.CompanyBuildings(s, c.Id))
            {
                if (b.Type == BuildingType.Hq) s.Buildings.Remove(b);
                else SellBuilding(s, c, b.Id);
            }
            StateUtil.AddNews(s, NewsKind.Competitor, $"{c.Name}이(가) 자금난으로 파산하여 모든 매장과 공장을 정리했습니다.", c.Id, new NavTarget(Panel.Competitors));
        }
    }
}
