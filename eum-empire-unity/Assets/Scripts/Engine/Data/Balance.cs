// 경제 계수. 플레이 테스트 결과에 따라 이 파일만 조정합니다.
namespace Eum.Engine
{
    public enum Difficulty { Easy = 0, Normal = 1, Hard = 2 }

    public sealed class DifficultyDef
    {
        public string Name;
        public long Capital;
        public int AiEvalDays;
        public long AiExpansionCash;
        public long AiCapital;
        public double LoanRateAdj;
    }

    public static class Balance
    {
        // 달력: 1개월 = 30일, 1년 = 12개월
        public const int DaysPerMonth = 30;
        public const int MonthsPerYear = 12;
        public const int StartYear = 2027;

        // 지도
        public const int MapSize = 48;
        public const int RoadEvery = 6;
        public const long LandPriceCenter = 30_000_000;
        public const long LandPriceEdge = 3_000_000;
        /// <summary>월 임대료 = 땅값 × 이 비율</summary>
        public const double MonthlyLeaseRate = 0.025;
        /// <summary>본사는 건물 일부 층만 임차</summary>
        public const double HqLeaseShare = 0.3;

        // 수요
        public const double DistanceDecay = 9;
        public const double SpillFraction = 0.55;
        public const double SpillDecay = 12;
        public const double BrandMaxBonus = 0.6;
        public static readonly double[] ServiceFactor = { 0.82, 1.0, 1.14 };
        public static readonly int[] StaffByLevel = { 2, 3, 4 };
        public const double QualityPivot = 50;

        // 임금(하루)
        public const long RetailWage = 55_000;
        public const long FactoryWage = 90_000;
        public const long OfficeWage = 110_000;

        // 물류
        public const long TruckFixed = 20_000;
        public const int TilesPerDay = 28;
        public const double WarehouseDiscount = 0.3;

        // 외부 시장
        public const double SellerScarcity = 0.35;
        public const double BuyerGlut = 0.35;
        public const double BulkDiscountSmall = 0.05;
        public const double BulkDiscountLarge = 0.09;
        public const int MinContractDays = 30;
        public const double CancelPenaltyRate = 0.2;

        // 마케팅
        public const double MarketingGainPerWon = 0.0000009;
        public const double BrandDecay = 0.004;

        // 연구
        public const long ResearchBaseCost = 60_000_000;
        public const double ResearchCostGrowth = 1.6;
        public const int ResearchDays = 30;
        public const int QualityPerLevel = 8;
        public const int ResearchMaxLevel = 5;

        // 품질
        public const double InputQualityWeight = 0.5;
        public const double BaseTech = 45;
        public const double FarmBase = 50;

        // 재무
        public const double BaseRate = 0.055;
        public const double LeveragePremium = 0.08;
        public const double EquityMultiple = 0.6;
        public const double CollateralRate = 0.5;
        public const double OverdraftRate = 0.24;
        public const int BankruptcyGraceDays = 30;
        public const double BuildingSaleRecovery = 0.65;
        public const double LandSaleRecovery = 0.9;
        public const double ValueEarningsMultiple = 24;

        public static readonly DifficultyDef[] Difficulties =
        {
            new DifficultyDef { Name = "쉬움", Capital = 1_000_000_000, AiEvalDays = 10, AiExpansionCash = 500_000_000, AiCapital = 600_000_000, LoanRateAdj = -0.01 },
            new DifficultyDef { Name = "보통", Capital = 600_000_000, AiEvalDays = 7, AiExpansionCash = 320_000_000, AiCapital = 700_000_000, LoanRateAdj = 0 },
            new DifficultyDef { Name = "어려움", Capital = 400_000_000, AiEvalDays = 5, AiExpansionCash = 240_000_000, AiCapital = 850_000_000, LoanRateAdj = 0.015 },
        };

        public static DifficultyDef Diff(Difficulty d) => Difficulties[(int)d];
    }
}
