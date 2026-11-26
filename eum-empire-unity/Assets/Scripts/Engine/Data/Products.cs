// 상품 정의 데이터. 가격 단위는 원(정수).
namespace Eum.Engine
{
    public enum ProductId { Wheat = 0, Flour = 1, Bread = 2, Cotton = 3, Fabric = 4, Clothing = 5 }
    public enum ProductTier { Raw, Intermediate, Consumer }
    public enum ProductCategory { Food = 0, Apparel = 1 }

    public sealed class ProductDef
    {
        public ProductId Id;
        public string Name;
        public ProductTier Tier;
        public string Unit;
        /// <summary>기준 소매가(수요 계산의 기준점)</summary>
        public long RefPrice;
        /// <summary>1인당 하루 기본 수요</summary>
        public double PerCapitaDaily;
        public double PriceElasticity;
        public double QualityWeight;
        public double IncomeElasticity;
        public int TruckCapacity;
        /// <summary>단위·칸당 운송비(원)</summary>
        public double FreightPerTile;
        /// <summary>시외 구매·구매 포기 매력도</summary>
        public double OutsideAttraction;
        public ProductCategory Category;
        public string Color;
    }

    public static class Products
    {
        public const int Count = 6;

        public static readonly ProductDef[] All =
        {
            new ProductDef { Id = ProductId.Wheat, Name = "밀", Tier = ProductTier.Raw, Unit = "포대", RefPrice = 900, TruckCapacity = 400, FreightPerTile = 4, Category = ProductCategory.Food, Color = "#d9b45a" },
            new ProductDef { Id = ProductId.Flour, Name = "밀가루", Tier = ProductTier.Intermediate, Unit = "포대", RefPrice = 3500, TruckCapacity = 300, FreightPerTile = 4, Category = ProductCategory.Food, Color = "#efe6cf" },
            new ProductDef { Id = ProductId.Bread, Name = "빵", Tier = ProductTier.Consumer, Unit = "개", RefPrice = 3000, PerCapitaDaily = 0.02, PriceElasticity = 2.2, QualityWeight = 0.6, IncomeElasticity = 0.3, TruckCapacity = 1200, FreightPerTile = 0.8, OutsideAttraction = 0.55, Category = ProductCategory.Food, Color = "#c98a3c" },
            new ProductDef { Id = ProductId.Cotton, Name = "원면", Tier = ProductTier.Raw, Unit = "꾸러미", RefPrice = 1800, TruckCapacity = 300, FreightPerTile = 5, Category = ProductCategory.Apparel, Color = "#f4f4f0" },
            new ProductDef { Id = ProductId.Fabric, Name = "원단", Tier = ProductTier.Intermediate, Unit = "필", RefPrice = 7000, TruckCapacity = 250, FreightPerTile = 5, Category = ProductCategory.Apparel, Color = "#6d8fc7" },
            new ProductDef { Id = ProductId.Clothing, Name = "의류", Tier = ProductTier.Consumer, Unit = "벌", RefPrice = 35000, PerCapitaDaily = 0.0022, PriceElasticity = 1.7, QualityWeight = 1.0, IncomeElasticity = 1.0, TruckCapacity = 500, FreightPerTile = 3, OutsideAttraction = 0.7, Category = ProductCategory.Apparel, Color = "#b5537a" },
        };

        public static readonly ProductId[] Consumer = { ProductId.Bread, ProductId.Clothing };

        public static ProductDef Get(ProductId p) => All[(int)p];
    }
}
