// 공급 계약과 배송.
// 재고 이동: 출하 시 공급자 재고 → 운송 중(Shipment), 도착 시 운송 중 → 구매자 재고. 각 배송은 정확히 한 번 도착 처리 후 제거됩니다.
using System;
using System.Collections.Generic;
using static Eum.Engine.Ledger;

namespace Eum.Engine
{
    public sealed class ContractInput
    {
        public PartyRef Seller;
        public PartyRef Buyer;
        public ProductId Product;
        public int Qty;
        public int IntervalDays;
        public Payment Payment;
        public ShortagePolicy Shortage;
    }

    public sealed class ContractQuote
    {
        public int Distance;
        public int TransitDays;
        public long UnitPrice;
        public long Goods;
        public long Freight;
        public double FreightPerUnit;
        public double ShipmentsPerMonth;
    }

    public static class Contracts
    {
        public static int TransitDays(int distance) => 1 + distance / Balance.TilesPerDay;

        static bool SellerIsWarehouse(GameState s, PartyRef seller) =>
            seller.IsBuilding && StateUtil.GetBuilding(s, seller.Id)?.Type == BuildingType.Warehouse;

        public static long Freight(GameState s, PartyRef seller, ProductId p, int distance, int qty)
        {
            if (qty <= 0) return 0;
            var def = Products.Get(p);
            int trucks = (qty + def.TruckCapacity - 1) / def.TruckCapacity;
            double disc = SellerIsWarehouse(s, seller) ? 1 - Balance.WarehouseDiscount : 1;
            return trucks * Balance.TruckFixed + Money.Round(qty * def.FreightPerTile * distance * disc);
        }

        public static Result Validate(GameState s, string companyId, ContractInput c)
        {
            string pn = Products.Get(c.Product).Name;
            if (c.Qty < 1 || c.Qty > 20000) return Result.Fail("1회 수량은 1~20,000 사이여야 합니다");
            if (c.IntervalDays < 1 || c.IntervalDays > 30) return Result.Fail("출하 주기는 1~30일입니다");
            if (c.Seller.Same(c.Buyer)) return Result.Fail("같은 곳끼리는 계약할 수 없습니다");
            if (!c.Seller.IsBuilding && !c.Buyer.IsBuilding) return Result.Fail("외부 업체끼리의 계약은 만들 수 없습니다");
            if (!c.Seller.IsBuilding)
            {
                var e = StateUtil.GetExternal(s, c.Seller.Id);
                if (e == null || e.Role != ExternalRole.Seller) return Result.Fail("공급자가 아닙니다");
                if (e.Product != c.Product) return Result.Fail($"{e.Name}은(는) {pn}을(를) 팔지 않습니다");
            }
            else
            {
                var b = StateUtil.GetBuilding(s, c.Seller.Id);
                if (b == null || b.Owner != companyId) return Result.Fail("자사 건물만 출하지로 지정할 수 있습니다");
                if (!Buildings.CanShip(b.Type, c.Product)) return Result.Fail($"{b.Name}에서는 {pn}을(를) 출하할 수 없습니다");
            }
            if (!c.Buyer.IsBuilding)
            {
                var e = StateUtil.GetExternal(s, c.Buyer.Id);
                if (e == null || e.Role != ExternalRole.Buyer) return Result.Fail("매입처가 아닙니다");
                if (e.Product != c.Product) return Result.Fail($"{e.Name}은(는) {pn}을(를) 사지 않습니다");
            }
            else
            {
                var b = StateUtil.GetBuilding(s, c.Buyer.Id);
                if (b == null || b.Owner != companyId) return Result.Fail("자사 건물만 입고지로 지정할 수 있습니다");
                if (!Buildings.Accepts(b.Type, c.Product)) return Result.Fail($"{b.Name}은(는) {pn}을(를) 받을 수 없습니다");
            }
            return Result.Success();
        }

        public static Result Create(GameState s, string companyId, ContractInput c)
        {
            var v = Validate(s, companyId, c);
            if (!v.Ok) return v;
            int distance = Placement.Distance(s, c.Seller, c.Buyer);
            var k = new Contract
            {
                Id = s.NextId++,
                Owner = companyId,
                Seller = c.Seller,
                Buyer = c.Buyer,
                Product = c.Product,
                Qty = c.Qty,
                IntervalDays = c.IntervalDays,
                NextShipDay = s.Day,
                Payment = c.Seller.IsBuilding ? Payment.OnShip : c.Payment,
                Shortage = c.Shortage,
                StartDay = s.Day,
                TransitDays = TransitDays(distance),
                Distance = distance,
            };
            s.Contracts.Add(k);
            return Result.Success(k.Id);
        }

        public static long CancelPenalty(GameState s, Contract c)
        {
            if (c.Seller.IsBuilding && c.Buyer.IsBuilding) return 0;
            if (s.Day - c.StartDay >= Balance.MinContractDays) return 0;
            var e = StateUtil.GetExternal(s, c.Seller.IsBuilding ? c.Buyer.Id : c.Seller.Id);
            long price = e == null ? 0 : Market.Price(e);
            return Money.Round(price * c.Qty * Balance.CancelPenaltyRate);
        }

        public static Result Cancel(GameState s, string companyId, int contractId)
        {
            var c = s.Contracts.Find(q => q.Id == contractId);
            if (c == null || c.Owner != companyId) return Result.Fail("계약을 찾을 수 없습니다");
            long penalty = CancelPenalty(s, c);
            var company = StateUtil.GetCompany(s, companyId);
            if (penalty > 0)
                Post(s, company, $"계약 중도 해지 위약금({StateUtil.PartyName(s, c.Seller)}→{StateUtil.PartyName(s, c.Buyer)})", CashFlow.Operating, -1,
                    L(Account.OtherLoss, penalty), L(Account.Cash, -penalty));
            c.Active = false;
            s.Contracts.Remove(c);
            if (company.IsPlayer)
                StateUtil.AddNews(s, NewsKind.Contract, $"계약 해지: {StateUtil.PartyName(s, c.Seller)} → {StateUtil.PartyName(s, c.Buyer)} {Products.Get(c.Product).Name}" + (penalty > 0 ? $" (위약금 {penalty:#,0}원)" : ""), companyId);
            return Result.Success();
        }

        /// <summary>건물이 없어질 때 관련 계약 정리(위약금 없음)</summary>
        public static void DropForBuilding(GameState s, int buildingId) =>
            s.Contracts.RemoveAll(c => (c.Seller.IsBuilding && c.Seller.Id == buildingId) || (c.Buyer.IsBuilding && c.Buyer.Id == buildingId));

        public static int Inbound(GameState s, PartyRef to)
        {
            int sum = 0;
            foreach (var sh in s.Shipments) if (sh.To.Same(to)) sum += sh.Qty;
            return sum;
        }

        /// <summary>하루 처리 3단계: 배송 도착</summary>
        public static void ProcessArrivals(GameState s)
        {
            var remaining = new List<Shipment>();
            foreach (var sh in s.Shipments)
            {
                if (sh.ArriveDay > s.Day) { remaining.Add(sh); continue; }
                var holder = StateUtil.GetCompany(s, sh.Holder);
                string pn = Products.Get(sh.Product).Name;
                if (sh.To.IsBuilding)
                {
                    var b = StateUtil.GetBuilding(s, sh.To.Id);
                    if (b == null || b.Owner != sh.Holder)
                    {
                        // 도착지가 매각·철거됨: 운송 중 재고 손실
                        Post(s, holder, $"배송 도착지 소멸로 {pn} 폐기", L(Account.OtherLoss, sh.Cost), L(Account.InTransit, -sh.Cost));
                        if (sh.Payable > 0) Post(s, holder, "외상매입금 지급", CashFlow.Operating, -1, L(Account.Payables, sh.Payable), L(Account.Cash, -sh.Payable));
                        continue;
                    }
                    Inventory.Add(b, sh.Product, sh.Qty, sh.Cost, sh.Quality);
                    Post(s, holder, $"입고: {pn} {sh.Qty} → {b.Name}", CashFlow.None, b.Id, L(Account.Inventory, sh.Cost), L(Account.InTransit, -sh.Cost));
                    if (sh.Payable > 0)
                        Post(s, holder, $"외상매입금 지급({StateUtil.PartyName(s, sh.From)})", CashFlow.Operating, b.Id, L(Account.Payables, sh.Payable), L(Account.Cash, -sh.Payable));
                }
                else
                {
                    // 외부 매입처 도착: 매출 인식
                    var e = StateUtil.GetExternal(s, sh.To.Id);
                    long revenue = sh.Qty * sh.SaleUnitPrice;
                    Post(s, holder, $"도매 판매: {pn} {sh.Qty} → {e?.Name ?? "매입처"}", CashFlow.Operating, sh.From.IsBuilding ? sh.From.Id : -1,
                        L(Account.Cash, revenue), L(Account.Revenue, -revenue), L(Account.Cogs, sh.Cost), L(Account.InTransit, -sh.Cost));
                    if (e != null) e.Stock += sh.Qty;
                }
            }
            s.Shipments = remaining;
        }

        /// <summary>하루 처리 5단계: 출하일이 된 계약 출하</summary>
        public static void ProcessShipments(GameState s)
        {
            foreach (var c in s.Contracts.ToArray())
            {
                if (!c.Active || s.Day < c.NextShipDay) continue;
                var company = StateUtil.GetCompany(s, c.Owner);
                if (company.Bankrupt) continue;
                var sellerB = c.Seller.IsBuilding ? StateUtil.GetBuilding(s, c.Seller.Id) : null;
                var buyerB = c.Buyer.IsBuilding ? StateUtil.GetBuilding(s, c.Buyer.Id) : null;
                if (c.Seller.IsBuilding && (sellerB == null || sellerB.Status != BuildingStatus.Active)) continue;
                if (c.Buyer.IsBuilding && (buyerB == null || buyerB.Status != BuildingStatus.Active)) continue;
                var ext = !c.Seller.IsBuilding ? StateUtil.GetExternal(s, c.Seller.Id) : !c.Buyer.IsBuilding ? StateUtil.GetExternal(s, c.Buyer.Id) : null;
                string pn = Products.Get(c.Product).Name;

                int available = sellerB != null ? Inventory.Qty(sellerB, c.Product) : ext?.Stock ?? 0;
                int space = buyerB != null
                    ? Math.Max(0, Inventory.FreeSpace(buyerB) - Inbound(s, c.Buyer))
                    : ext != null ? Math.Max(0, ext.MaxStock - ext.Stock - Inbound(s, c.Buyer)) : 0;
                int qty = Math.Min(c.Qty, Math.Min(available, space));
                if (available < c.Qty)
                {
                    if (s.Day - c.LastShortageDay >= 7 && company.IsPlayer)
                        StateUtil.AddNews(s, NewsKind.Warning, $"공급 부족: {StateUtil.PartyName(s, c.Seller)}의 {pn} 재고가 계약량({c.Qty})보다 적습니다({available})", c.Owner,
                            new NavTarget(Panel.Supply, buyerB?.Id ?? sellerB?.Id ?? -1));
                    c.LastShortageDay = s.Day;
                    if (c.Shortage == ShortagePolicy.Wait) qty = 0;
                }
                if (qty <= 0) { c.NextShipDay = s.Day + 1; continue; }

                // 대금·운송비 지급 능력 확인(대량 할인은 최종 수량 기준)
                Func<int, long> priceFor = q => !c.Seller.IsBuilding && ext != null ? Market.SellerUnitPrice(ext, q) : 0;
                long cashAvail = company.Cash + (c.Payment == Payment.OnArrival ? company.Get(Account.Payables) : 0);
                Func<int, long> need = q => Freight(s, c.Seller, c.Product, c.Distance, q) + q * priceFor(q);
                if (need(qty) > cashAvail)
                {
                    int lo = 0, hi = qty;
                    while (lo < hi)
                    {
                        int mid = (lo + hi + 1) / 2;
                        if (need(mid) <= cashAvail) lo = mid; else hi = mid - 1;
                    }
                    qty = c.Shortage == ShortagePolicy.Wait ? 0 : lo;
                    if (qty <= 0)
                    {
                        c.FailedPayments++;
                        c.NextShipDay = s.Day + 1;
                        if (company.IsPlayer && c.FailedPayments == 1)
                            StateUtil.AddNews(s, NewsKind.Warning, $"현금 부족으로 출하 보류: {StateUtil.PartyName(s, c.Seller)} → {StateUtil.PartyName(s, c.Buyer)}", c.Owner, new NavTarget(Panel.Finance));
                        if (c.FailedPayments >= 10)
                        {
                            c.Active = false;
                            s.Contracts.Remove(c);
                            StateUtil.AddNews(s, NewsKind.Contract, $"대금 미지급 누적으로 계약 자동 해지: {StateUtil.PartyName(s, c.Seller)} → {StateUtil.PartyName(s, c.Buyer)}", c.Owner);
                        }
                        continue;
                    }
                }
                c.FailedPayments = 0;
                long unitPrice = priceFor(qty);
                long freight = Freight(s, c.Seller, c.Product, c.Distance, qty);
                int bid = buyerB?.Id ?? sellerB?.Id ?? -1;
                Shipment sh;
                if (!c.Seller.IsBuilding && ext != null)
                {
                    long goods = qty * unitPrice;
                    ext.Stock -= qty;
                    if (c.Payment == Payment.OnShip)
                        Post(s, company, $"매입 출하: {ext.Name} {pn} {qty}×{unitPrice:#,0}", CashFlow.Operating, bid, L(Account.InTransit, goods), L(Account.Cash, -goods));
                    else
                        Post(s, company, $"매입 출하(외상): {ext.Name} {pn} {qty}×{unitPrice:#,0}", CashFlow.None, bid, L(Account.InTransit, goods), L(Account.Payables, -goods));
                    sh = NewShipment(s, c, qty, goods, ext.Quality, c.Payment == Payment.OnArrival ? goods : 0, 0);
                }
                else if (sellerB != null)
                {
                    var (cost, quality) = Inventory.Remove(sellerB, c.Product, qty);
                    Post(s, company, $"출하: {sellerB.Name} {pn} {qty}", CashFlow.None, sellerB.Id, L(Account.InTransit, cost), L(Account.Inventory, -cost));
                    long salePrice = !c.Buyer.IsBuilding && ext != null ? Market.BuyerPrice(ext) : 0;
                    sh = NewShipment(s, c, qty, cost, quality, 0, salePrice);
                }
                else continue;
                Post(s, company, $"운송비({c.Distance}칸, {qty}{Products.Get(c.Product).Unit})", CashFlow.Operating, bid, L(Account.Transport, freight), L(Account.Cash, -freight));
                s.Shipments.Add(sh);
                c.ShippedTotal += qty;
                c.NextShipDay = s.Day + c.IntervalDays;
            }
        }

        static Shipment NewShipment(GameState s, Contract c, int qty, long cost, double quality, long payable, long salePrice) => new Shipment
        {
            Id = s.NextId++, ContractId = c.Id, Product = c.Product, Qty = qty, Cost = cost, Quality = quality, Holder = c.Owner,
            From = c.Seller, To = c.Buyer, ShipDay = s.Day, ArriveDay = s.Day + c.TransitDays, Payable = payable, SaleUnitPrice = salePrice,
        };

        /// <summary>계약 1회 예상 비용(화면 표시용)</summary>
        public static ContractQuote Quote(GameState s, ContractInput c)
        {
            int distance = Placement.Distance(s, c.Seller, c.Buyer);
            var ext = !c.Seller.IsBuilding ? StateUtil.GetExternal(s, c.Seller.Id) : !c.Buyer.IsBuilding ? StateUtil.GetExternal(s, c.Buyer.Id) : null;
            long unit = ext == null ? 0 : ext.Role == ExternalRole.Seller ? Market.SellerUnitPrice(ext, c.Qty) : Market.BuyerPrice(ext);
            long freight = Freight(s, c.Seller, c.Product, distance, c.Qty);
            return new ContractQuote
            {
                Distance = distance, TransitDays = TransitDays(distance), UnitPrice = unit, Goods = unit * c.Qty, Freight = freight,
                FreightPerUnit = c.Qty > 0 ? (double)freight / c.Qty : 0, ShipmentsPerMonth = 30.0 / Math.Max(1, c.IntervalDays),
            };
        }

        public static ContractInput ToInput(Contract c) => new ContractInput
        {
            Seller = c.Seller, Buyer = c.Buyer, Product = c.Product, Qty = c.Qty, IntervalDays = c.IntervalDays, Payment = c.Payment, Shortage = c.Shortage,
        };
    }
}
