// 게임 상태. 모든 클래스는 공개 필드만 가진 순수 데이터라 JSON으로 그대로 저장됩니다.
// 상품별·계정별 값은 enum 값을 인덱스로 하는 배열에 담습니다.
using System.Collections.Generic;

namespace Eum.Engine
{
    /// <summary>원장 계정. 차변(+) / 대변(-) 부호 규칙.</summary>
    public enum Account
    {
        Cash, Inventory, InTransit, Land, Buildings, AccumDep, // 자산
        Payables, Loans,                                        // 부채
        Capital,                                                // 자본
        Revenue, OtherIncome,                                   // 수익
        Cogs, Wages, Rent, Transport, Marketing, Maintenance, Utilities, Depreciation, Interest, Research, OtherLoss, // 비용
    }

    public enum CashFlow { None = -1, Operating = 0, Investing = 1, Financing = 2 }

    public static class Accounts
    {
        public const int Count = 22;
        public static long[] New() => new long[Count];
    }

    public sealed class JournalLine
    {
        public Account Account;
        public long Amount;
        public JournalLine() { }
        public JournalLine(Account a, long amount) { Account = a; Amount = amount; }
    }

    public sealed class JournalEntry
    {
        public int Id;
        public int Day;
        public string Memo;
        public List<JournalLine> Lines = new List<JournalLine>();
        public int BuildingId = -1;
        public CashFlow Cf = CashFlow.None;
    }

    public sealed class MonthRecord
    {
        public int Index;
        /// <summary>이 달 계정별 증감(차변 +)</summary>
        public long[] Delta = Accounts.New();
        /// <summary>영업·투자·재무 현금흐름</summary>
        public long[] Cf = new long[3];
        public long CashEnd;
        public bool Closed;
    }

    public sealed class Loan
    {
        public int Id;
        public long Principal;
        public long Remaining;
        public double AnnualRate;
        public int TermMonths;
        public int MonthsPaid;
        public int StartDay;
    }

    public sealed class ResearchProject
    {
        public ProductCategory Category;
        public int EndDay;
        public long Cost;
    }

    public enum Strategy { LowCost, Premium, Vertical }

    public sealed class PriceMemo
    {
        public long Price;
        public double Profit;
        public int Dir;
    }

    public sealed class AiState
    {
        public Strategy Strategy;
        public int NextEvalDay;
        public int LastBuildDay = -999;
        public string Plan = "";
        /// <summary>"매장ID:상품" → 가격 탐색 기록</summary>
        public Dictionary<string, PriceMemo> PriceMemo = new Dictionary<string, PriceMemo>();
    }

    public sealed class Company
    {
        public string Id;
        public string Name;
        public string Color;
        public bool IsPlayer;
        public long[] Ledger = Accounts.New();
        public MonthRecord Month = new MonthRecord();
        public List<MonthRecord> History = new List<MonthRecord>();
        public List<JournalEntry> Journal = new List<JournalEntry>();
        public List<Loan> Loans = new List<Loan>();
        public double[] Brand = new double[Products.Count];
        /// <summary>상품별 월 마케팅 예산(원)</summary>
        public long[] Marketing = new long[Products.Count];
        /// <summary>식품·의류 품질 연구 단계</summary>
        public int[] ResearchLevel = new int[2];
        public ResearchProject Research;
        public int NegativeCashDays;
        public bool Bankrupt;
        public AiState Ai;

        public long Cash => Ledger[(int)Account.Cash];
        public long Get(Account a) => Ledger[(int)a];
    }

    public sealed class Lot
    {
        public int Qty;
        public long Cost;
        public double Quality;
    }

    public sealed class Listing
    {
        public long Price;
        public bool Enabled = true;
        public bool UserSet;
    }

    public enum ProductionLimit { None, Input, Space, Utilization }

    public sealed class DayStat
    {
        public int Day;
        public int[] Demand = new int[Products.Count];
        public int[] Sold = new int[Products.Count];
        public int[] Lost = new int[Products.Count];
        public long Revenue;
        public int Produced;
        public ProductionLimit Limit;
    }

    public enum BuildingStatus { Construction, Active }

    public sealed class Building
    {
        public int Id;
        public BuildingType Type;
        public string Owner;
        public string Name;
        public int X, Y, W, H;
        public Tenure Tenure;
        /// <summary>매입 시 토지 취득가, 임차 시 기준 땅값</summary>
        public long LandValue;
        public long LeasePerDay;
        public BuildingStatus Status;
        public int StartDay;
        public int CompleteDay;
        public long Capex;
        public long AccumDep;
        /// <summary>상품별 재고(없으면 null)</summary>
        public Lot[] Inv = new Lot[Products.Count];
        /// <summary>매장 진열 상품(취급 안 하면 null)</summary>
        public Listing[] Listings = new Listing[Products.Count];
        public int StaffLevel = 2;
        public int Utilization = 100;
        public List<DayStat> Hist = new List<DayStat>();
        public long[] PlMonth = Accounts.New();
        public long[] PlLast;
        public int LossMonths;

        public BuildingDef Def => Buildings.Get(Type);
    }

    public enum PartyKind { Building, External }

    public struct PartyRef
    {
        public PartyKind Kind;
        public int Id;
        public PartyRef(PartyKind k, int id) { Kind = k; Id = id; }
        public static PartyRef B(int id) => new PartyRef(PartyKind.Building, id);
        public static PartyRef E(int id) => new PartyRef(PartyKind.External, id);
        public bool Same(PartyRef o) => Kind == o.Kind && Id == o.Id;
        public bool IsBuilding => Kind == PartyKind.Building;
    }

    public enum ExternalRole { Seller, Buyer }

    public sealed class ExternalParty
    {
        public int Id;
        public string Name;
        public ExternalRole Role;
        public ProductId Product;
        /// <summary>지도 밖 위치(칸 좌표)</summary>
        public double X, Y;
        public long BasePrice;
        public double Quality;
        /// <summary>판매자: 하루 보충량 / 구매자: 하루 소비량</summary>
        public int RatePerDay;
        public int Stock;
        public int MaxStock;
    }

    public enum Payment { OnShip, OnArrival }
    public enum ShortagePolicy { Partial, Wait }

    public sealed class Contract
    {
        public int Id;
        public string Owner;
        public PartyRef Seller;
        public PartyRef Buyer;
        public ProductId Product;
        public int Qty;
        public int IntervalDays;
        public int NextShipDay;
        public Payment Payment;
        public ShortagePolicy Shortage;
        public int StartDay;
        public bool Active = true;
        public int TransitDays;
        public int Distance;
        public long ShippedTotal;
        public int LastShortageDay = -999;
        public int FailedPayments;
    }

    public sealed class Shipment
    {
        public int Id;
        public int ContractId;
        public ProductId Product;
        public int Qty;
        /// <summary>운송 중 재고 계정 금액(외부 매입분은 매입가)</summary>
        public long Cost;
        public double Quality;
        /// <summary>운송 중 재고를 보유한 회사</summary>
        public string Holder;
        public PartyRef From;
        public PartyRef To;
        public int ShipDay;
        public int ArriveDay;
        /// <summary>도착 시 지급할 외상</summary>
        public long Payable;
        /// <summary>외부 매입처 판매 단가</summary>
        public long SaleUnitPrice;
    }

    public sealed class District
    {
        public int Id;
        public string Name;
        public double Cx, Cy;
        public int Population;
        public double Income;
        public double PriceSensitivity;
        public double QualityPref;
        public double BrandPref;
    }

    public sealed class CityMap
    {
        public int Size;
        /// <summary>Zone 값(0 도로)</summary>
        public int[] Tiles;
        public long[] LandPrice;
        public int[] District;
        public Zone ZoneAt(int x, int y) => (Zone)Tiles[y * Size + x];
        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size;
    }

    public enum NewsKind { Info, Warning, Contract, Competitor, Finance, Construction }

    public enum Panel { None, Building, Supply, Finance, Market, Company, Competitors, Research, Build, System }

    public sealed class NavTarget
    {
        public Panel Panel;
        public int BuildingId = -1;
        public int Product = -1;
        public int ExternalId = -1;
        public NavTarget() { }
        public NavTarget(Panel p, int buildingId = -1, int product = -1) { Panel = p; BuildingId = buildingId; Product = product; }
    }

    public sealed class NewsItem
    {
        public int Id;
        public int Day;
        public NewsKind Kind;
        public string Text;
        public string CompanyId;
        public NavTarget Nav;
    }

    public sealed class MarketDay
    {
        public int Day;
        public int Potential;
        public int Sold;
        public int Lost;
        public Dictionary<string, int> ByCompany = new Dictionary<string, int>();
        public Dictionary<string, long> RevenueByCompany = new Dictionary<string, long>();
    }

    public enum ObjectiveKind { ProfitStreak, MarketShare, FullChain, CompanyValue }

    public sealed class Objective
    {
        public string Id;
        public ObjectiveKind Kind;
        public string Label;
        public double Target;
        public ProductId Product;
        public bool Done;
        public int DoneDay = -1;
    }

    public sealed class TutorialState
    {
        public int Step;
        public HashSet<string> Flags = new HashSet<string>();
    }

    public sealed class GameOver
    {
        public int Day;
        public bool Won;
        public string Reason;
    }

    public enum GameMode { Tutorial, Free }

    public sealed class GameState
    {
        public int SaveVersion;
        public int Seed;
        public uint Rng;
        public int Day;
        public GameMode Mode;
        public Difficulty Difficulty;
        public CityMap Map;
        public List<District> Districts = new List<District>();
        public List<Company> Companies = new List<Company>();
        public List<Building> Buildings = new List<Building>();
        public List<ExternalParty> Externals = new List<ExternalParty>();
        public List<Contract> Contracts = new List<Contract>();
        public List<Shipment> Shipments = new List<Shipment>();
        public int NextId = 1;
        public List<NewsItem> News = new List<NewsItem>();
        /// <summary>상품별 최근 60일 시장 기록</summary>
        public List<MarketDay>[] Market = new List<MarketDay>[Products.Count];
        /// <summary>"지역:상품" → 수요 소수점 이월분</summary>
        public Dictionary<string, double> DemandCarry = new Dictionary<string, double>();
        public List<Objective> Objectives = new List<Objective>();
        public TutorialState Tutorial;
        public GameOver GameOver;
    }

    public readonly struct Result
    {
        public readonly bool Ok;
        public readonly string Error;
        public readonly int Id;
        Result(bool ok, string error, int id) { Ok = ok; Error = error; Id = id; }
        public static Result Success(int id = -1) => new Result(true, null, id);
        public static Result Fail(string error) => new Result(false, error, -1);
    }
}
