// 건물 정의 데이터. 금액은 원(정수), 시간은 게임 일(day).
using System.Collections.Generic;

namespace Eum.Engine
{
    public enum BuildingType { Store, Warehouse, Mill, Bakery, Spinning, Sewing, WheatFarm, CottonFarm, Hq }
    public enum Zone { Road = 0, Commercial = 1, Residential = 2, Industrial = 3, Rural = 4 }
    public enum BuildingKind { Store, Warehouse, Factory, Farm, Hq }
    public enum Tenure { Lease, Own }

    public sealed class Recipe
    {
        /// <summary>1회 배치에 필요한 (상품, 수량)</summary>
        public (ProductId product, int qty)[] Inputs;
        public ProductId Output;
        public int OutputQty;
        public int BatchesPerDay;
    }

    public sealed class BuildingDef
    {
        public BuildingType Type;
        public string Name;
        public BuildingKind Kind;
        public int W, H;
        public Zone[] Zones;
        public long ConstructionCost;
        public int ConstructionDays;
        public int LifeMonths;
        public int Workers;
        public long MaintenancePerDay;
        public long PowerPerDay;
        public int Storage;
        public Recipe Recipe;
        public ProductId[] Accepts;
        public string Description;
    }

    public static class Buildings
    {
        static readonly ProductId[] AllProducts = { ProductId.Wheat, ProductId.Flour, ProductId.Bread, ProductId.Cotton, ProductId.Fabric, ProductId.Clothing };

        public static readonly BuildingDef[] All =
        {
            new BuildingDef { Type = BuildingType.Store, Name = "소매점", Kind = BuildingKind.Store, W = 2, H = 2, Zones = new[] { Zone.Commercial, Zone.Residential },
                ConstructionCost = 70_000_000, ConstructionDays = 12, LifeMonths = 120, Workers = 0, MaintenancePerDay = 25_000, PowerPerDay = 20_000, Storage = 1500,
                Accepts = new[] { ProductId.Bread, ProductId.Clothing },
                Description = "빵과 의류를 진열해 주변 지역 주민에게 판매합니다. 입지·가격·품질·브랜드·서비스로 경쟁합니다." },
            new BuildingDef { Type = BuildingType.Warehouse, Name = "물류센터", Kind = BuildingKind.Warehouse, W = 3, H = 3, Zones = new[] { Zone.Industrial },
                ConstructionCost = 110_000_000, ConstructionDays = 18, LifeMonths = 180, Workers = 2, MaintenancePerDay = 35_000, PowerPerDay = 15_000, Storage = 20_000,
                Accepts = AllProducts,
                Description = "대량 보관 거점(2만 단위). 외부 공급자에게 트럭 2대분 이상 주문하면 5%, 5대분 이상이면 9% 할인됩니다. 이 센터에서 출발하는 자사 배송은 거리당 운송비가 30% 저렴합니다." },
            new BuildingDef { Type = BuildingType.Mill, Name = "제분소", Kind = BuildingKind.Factory, W = 3, H = 3, Zones = new[] { Zone.Industrial },
                ConstructionCost = 200_000_000, ConstructionDays = 28, LifeMonths = 180, Workers = 5, MaintenancePerDay = 40_000, PowerPerDay = 60_000, Storage = 8_000,
                Recipe = new Recipe { Inputs = new[] { (ProductId.Wheat, 3) }, Output = ProductId.Flour, OutputQty = 2, BatchesPerDay = 200 },
                Accepts = new[] { ProductId.Wheat }, Description = "밀 3포대로 밀가루 2포대를 만듭니다. 최대 하루 400포대." },
            new BuildingDef { Type = BuildingType.Bakery, Name = "제빵공장", Kind = BuildingKind.Factory, W = 3, H = 3, Zones = new[] { Zone.Industrial },
                ConstructionCost = 190_000_000, ConstructionDays = 25, LifeMonths = 180, Workers = 6, MaintenancePerDay = 40_000, PowerPerDay = 70_000, Storage = 8_000,
                Recipe = new Recipe { Inputs = new[] { (ProductId.Flour, 1) }, Output = ProductId.Bread, OutputQty = 4, BatchesPerDay = 300 },
                Accepts = new[] { ProductId.Flour }, Description = "밀가루 1포대로 빵 4개를 만듭니다. 최대 하루 1,200개." },
            new BuildingDef { Type = BuildingType.Spinning, Name = "방직공장", Kind = BuildingKind.Factory, W = 3, H = 3, Zones = new[] { Zone.Industrial },
                ConstructionCost = 240_000_000, ConstructionDays = 30, LifeMonths = 180, Workers = 6, MaintenancePerDay = 45_000, PowerPerDay = 90_000, Storage = 6_000,
                Recipe = new Recipe { Inputs = new[] { (ProductId.Cotton, 2) }, Output = ProductId.Fabric, OutputQty = 1, BatchesPerDay = 400 },
                Accepts = new[] { ProductId.Cotton }, Description = "원면 2꾸러미로 원단 1필을 짭니다. 최대 하루 400필." },
            new BuildingDef { Type = BuildingType.Sewing, Name = "봉제공장", Kind = BuildingKind.Factory, W = 3, H = 3, Zones = new[] { Zone.Industrial },
                ConstructionCost = 170_000_000, ConstructionDays = 24, LifeMonths = 180, Workers = 8, MaintenancePerDay = 35_000, PowerPerDay = 40_000, Storage = 5_000,
                Recipe = new Recipe { Inputs = new[] { (ProductId.Fabric, 2) }, Output = ProductId.Clothing, OutputQty = 1, BatchesPerDay = 200 },
                Accepts = new[] { ProductId.Fabric }, Description = "원단 2필로 의류 1벌을 만듭니다. 최대 하루 200벌." },
            new BuildingDef { Type = BuildingType.WheatFarm, Name = "밀 농장", Kind = BuildingKind.Farm, W = 4, H = 4, Zones = new[] { Zone.Rural },
                ConstructionCost = 80_000_000, ConstructionDays = 18, LifeMonths = 240, Workers = 5, MaintenancePerDay = 20_000, PowerPerDay = 15_000, Storage = 6_000,
                Recipe = new Recipe { Inputs = new (ProductId, int)[0], Output = ProductId.Wheat, OutputQty = 60, BatchesPerDay = 10 },
                Accepts = new ProductId[0], Description = "밀을 재배합니다. 최대 하루 600포대." },
            new BuildingDef { Type = BuildingType.CottonFarm, Name = "목화 농장", Kind = BuildingKind.Farm, W = 4, H = 4, Zones = new[] { Zone.Rural },
                ConstructionCost = 90_000_000, ConstructionDays = 18, LifeMonths = 240, Workers = 5, MaintenancePerDay = 20_000, PowerPerDay = 15_000, Storage = 6_000,
                Recipe = new Recipe { Inputs = new (ProductId, int)[0], Output = ProductId.Cotton, OutputQty = 80, BatchesPerDay = 10 },
                Accepts = new ProductId[0], Description = "원면을 재배합니다. 최대 하루 800꾸러미." },
            new BuildingDef { Type = BuildingType.Hq, Name = "본사", Kind = BuildingKind.Hq, W = 2, H = 2, Zones = new[] { Zone.Commercial },
                ConstructionCost = 0, ConstructionDays = 0, LifeMonths = 120, Workers = 1, MaintenancePerDay = 15_000, PowerPerDay = 5_000, Storage = 0,
                Accepts = new ProductId[0], Description = "회사 본사(임차 사무실). 경영 인력이 근무합니다." },
        };

        public static readonly BuildingType[] Buildable =
        {
            BuildingType.Store, BuildingType.Warehouse, BuildingType.WheatFarm, BuildingType.Mill, BuildingType.Bakery,
            BuildingType.CottonFarm, BuildingType.Spinning, BuildingType.Sewing,
        };

        public static BuildingDef Get(BuildingType t) => All[(int)t];

        public static bool Accepts(BuildingType t, ProductId p) => System.Array.IndexOf(Get(t).Accepts, p) >= 0;

        /// <summary>이 건물에서 출하 가능한 상품</summary>
        public static IReadOnlyList<ProductId> Shippable(BuildingType t)
        {
            var def = Get(t);
            if (def.Kind == BuildingKind.Warehouse) return def.Accepts;
            if (def.Recipe != null) return new[] { def.Recipe.Output };
            return new ProductId[0];
        }

        public static bool CanShip(BuildingType t, ProductId p)
        {
            foreach (var q in Shippable(t)) if (q == p) return true;
            return false;
        }
    }
}
