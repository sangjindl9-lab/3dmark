// 외부 시장 참여자(도매 공급자·매입처). 무한 재고가 아니라 보유 재고와 하루 공급(소비)능력을 가집니다.
using System.Collections.Generic;

namespace Eum.Engine
{
    public static class Market
    {
        static ExternalParty E(string name, ExternalRole role, ProductId p, double x, double y, long price, double q, int rate, int max, double ratio) =>
            new ExternalParty { Name = name, Role = role, Product = p, X = x, Y = y, BasePrice = price, Quality = q, RatePerDay = rate, MaxStock = max, Stock = (int)System.Math.Round(max * ratio) };

        public static List<ExternalParty> Create(GameState s)
        {
            var list = new List<ExternalParty>
            {
                E("한빛 곡물상사", ExternalRole.Seller, ProductId.Wheat, -5, 14, 900, 45, 1500, 20000, 0.7),
                E("대륙 제분 도매", ExternalRole.Seller, ProductId.Flour, 20, -5, 3500, 50, 600, 8000, 0.7),
                E("새벽 베이커리 도매", ExternalRole.Seller, ProductId.Bread, 53, 18, 1750, 42, 2200, 15000, 0.7),
                E("라움 제과 유통", ExternalRole.Seller, ProductId.Bread, 30, -5, 2250, 70, 550, 4000, 0.7),
                E("남해 면화 수입", ExternalRole.Seller, ProductId.Cotton, 14, 53, 1500, 50, 1200, 15000, 0.7),
                E("동방 섬유", ExternalRole.Seller, ProductId.Fabric, 53, 34, 7000, 50, 300, 4000, 0.7),
                E("모던 의류 도매", ExternalRole.Seller, ProductId.Clothing, 53, 26, 20000, 45, 260, 3000, 0.7),
                E("아틀리에 패션 유통", ExternalRole.Seller, ProductId.Clothing, 38, -5, 27000, 75, 95, 1200, 0.7),
                E("광역 제과유통(매입)", ExternalRole.Buyer, ProductId.Bread, 53, 42, 1500, 0, 900, 9000, 0.3),
                E("아울렛 의류유통(매입)", ExternalRole.Buyer, ProductId.Clothing, -5, 22, 16000, 0, 90, 1200, 0.3),
                E("서부 제분 조합(매입)", ExternalRole.Buyer, ProductId.Wheat, -5, 30, 800, 0, 900, 9000, 0.3),
                E("광역 식품가공(매입)", ExternalRole.Buyer, ProductId.Flour, 26, 53, 3100, 0, 450, 5000, 0.3),
                E("수출 섬유상사(매입)", ExternalRole.Buyer, ProductId.Cotton, -5, 40, 1300, 0, 700, 8000, 0.3),
                E("광역 의류제조(매입)", ExternalRole.Buyer, ProductId.Fabric, 40, 53, 6200, 0, 250, 3000, 0.3),
            };
            foreach (var e in list) e.Id = s.NextId++;
            return list;
        }

        /// <summary>공급자 판매 단가: 재고가 줄수록 오름</summary>
        public static long SellerPrice(ExternalParty e)
        {
            double ratio = e.MaxStock > 0 ? (double)e.Stock / e.MaxStock : 0;
            return Money.Round(e.BasePrice * (1 + Balance.SellerScarcity * (1 - ratio)));
        }

        /// <summary>매입처 매입 단가: 재고가 쌓일수록 내려감</summary>
        public static long BuyerPrice(ExternalParty e)
        {
            double ratio = e.MaxStock > 0 ? (double)e.Stock / e.MaxStock : 1;
            return Money.Round(e.BasePrice * (1 - Balance.BuyerGlut * ratio));
        }

        public static long Price(ExternalParty e) => e.Role == ExternalRole.Seller ? SellerPrice(e) : BuyerPrice(e);

        /// <summary>대량 매입 할인: 트럭 2대분 이상 5%, 5대분 이상 9%</summary>
        public static double BulkDiscount(ProductId p, int qty)
        {
            int truck = Products.Get(p).TruckCapacity;
            if (qty >= truck * 5) return Balance.BulkDiscountLarge;
            if (qty >= truck * 2) return Balance.BulkDiscountSmall;
            return 0;
        }

        public static long SellerUnitPrice(ExternalParty e, int qty) => Money.Round(SellerPrice(e) * (1 - BulkDiscount(e.Product, qty)));

        /// <summary>하루 처리 2단계</summary>
        public static void Update(GameState s)
        {
            foreach (var e in s.Externals)
            {
                if (e.Role == ExternalRole.Seller) e.Stock = System.Math.Min(e.MaxStock, e.Stock + e.RatePerDay);
                else e.Stock = System.Math.Max(0, e.Stock - e.RatePerDay);
            }
        }
    }
}
