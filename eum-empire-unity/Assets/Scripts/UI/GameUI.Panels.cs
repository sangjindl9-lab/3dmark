// 큰 화면: 회사 요약, 시장, 공급망, 재무, 연구·마케팅, 경쟁사, 저장·설정. 모든 표·차트는 시뮬레이션 기록에 연결됩니다.
using System.Collections.Generic;
using System.Linq;
using Eum.Engine;
using Eum.Game;
using UnityEngine;

namespace Eum.UI
{
    public sealed partial class GameUI
    {
        void BeginPanel(Rect r, string key)
        {
            GUILayout.BeginArea(r);
            scrolls[key] = GUILayout.BeginScrollView(Scroll(key));
        }

        static void EndPanel()
        {
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        static void Kpis(IList<(string label, string value)> items, float width)
        {
            int perRow = Mathf.Max(1, Mathf.FloorToInt(width / 170));
            for (int i = 0; i < items.Count; i += perRow)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < Mathf.Min(items.Count, i + perRow); j++)
                {
                    GUILayout.BeginVertical(Ui.Panel, GUILayout.Width(160));
                    GUILayout.Label(items[j].label, Ui.Muted);
                    GUILayout.Label(items[j].value, new GUIStyle(Ui.Header) { fontSize = 16 });
                    GUILayout.EndVertical();
                }
                GUILayout.EndHorizontal();
            }
        }

        // ───────────── 회사 요약 ─────────────
        void CompanyPanel(Rect r)
        {
            var s = root.State;
            var me = StateUtil.Player(s);
            var bs = Ledger.Balance(me);
            var last = me.History.LastOrDefault();
            var inc = last != null ? Ledger.Income(last.Delta) : (IncomeSummary?)null;
            BeginPanel(r, "company");
            var k = new List<(string, string)>
            {
                ("현금", Ui.Signed(me.Cash)), ("순자산", Ui.Won(bs.Equity)), ("기업가치", Ui.Won(Ledger.CompanyValue(me))), ("차입금", Ui.Won(-me.Get(Account.Loans))),
                ("지난달 매출", inc != null ? Ui.Won(inc.Value.Revenue) : "-"), ("지난달 순이익", inc != null ? Ui.Signed(inc.Value.Net) : "-"),
            };
            foreach (var p in Products.Consumer)
            {
                var m = Demand.Share(s, p, 30);
                k.Add(($"{Products.Get(p).Name} 점유율(30일)", m.Sold > 0 ? Ui.Pct(m.ShareOf(me.Id)) : "-"));
            }
            Kpis(k, r.width);
            if (s.Objectives.Count > 0)
            {
                GUILayout.Label("경영 목표", Ui.Header);
                foreach (var o in s.Objectives)
                {
                    float prog = Mathf.Clamp01((float)Sim.ObjectiveProgress(s, o));
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((o.Done ? Ui.Col("✔ ", Ui.Pos) : "□ ") + o.Label, Ui.Label, GUILayout.Width(r.width - 300));
                    var br = GUILayoutUtility.GetRect(160, 10, GUILayout.Width(160));
                    Ui.Bar(new Rect(br.x, br.y + 6, br.width, 7), prog, o.Done ? Ui.Pos : Ui.Accent);
                    GUILayout.Label(o.Done ? $"{Calendar.Date(o.DoneDay)} 달성" : Ui.Pct(prog, 0), Ui.Muted, GUILayout.Width(100));
                    GUILayout.EndHorizontal();
                }
            }
            var mine = StateUtil.CompanyBuildings(s, me.Id);
            var issues = mine.SelectMany(b => Diagnostics.ForBuilding(s, b).Select(i => (b, i))).OrderBy(x => x.i.Severity).Take(12).ToList();
            GUILayout.Label($"문제와 원인 ({issues.Count}건)", Ui.Header);
            if (issues.Count == 0) GUILayout.Label("현재 감지된 문제가 없습니다.", Ui.Muted);
            foreach (var (b, i) in issues)
            {
                var issue = new Issue { Severity = i.Severity, Text = $"<b>{b.Name}</b>: {i.Text}", Nav = i.Nav ?? new NavTarget(Panel.Building, b.Id) };
                var bid = b.Id;
                IssueRow(issue, () => { root.Open(Panel.None); root.Navigate(issue.Nav.Panel == Panel.Building ? new NavTarget(Panel.Building, bid) : issue.Nav); });
            }
            GUILayout.Label($"보유 건물 {mine.Count}곳", Ui.Header);
            float[] w = { 220, 90, 120, 160, 140, 140, 60 };
            Ui.TableRow(w, new[] { "이름", "종류", "상태", "최근 7일", "이번 달 영업이익", "지난 달", "" }, true);
            foreach (var b in mine)
            {
                var h7 = b.Hist.Skip(Mathf.Max(0, b.Hist.Count - 7)).ToList();
                string seven = b.Type == BuildingType.Store ? $"매출 {Ui.Won(h7.Sum(h => h.Revenue))}" : b.Def.Recipe != null ? $"생산 {h7.Sum(h => h.Produced):#,0}" : "-";
                GUILayout.BeginHorizontal();
                GUILayout.Label(b.Name, Ui.Cell, GUILayout.Width(w[0]));
                GUILayout.Label(b.Def.Name, Ui.CellRight, GUILayout.Width(w[1]));
                GUILayout.Label(b.Status == BuildingStatus.Active ? "운영" : $"건설 {b.CompleteDay - s.Day}일 남음", Ui.CellRight, GUILayout.Width(w[2]));
                GUILayout.Label(seven, Ui.CellRight, GUILayout.Width(w[3]));
                GUILayout.Label(Ui.Signed(Ledger.Income(b.PlMonth).Operating), Ui.CellRight, GUILayout.Width(w[4]));
                GUILayout.Label(b.PlLast == null ? "-" : Ui.Signed(Ledger.Income(b.PlLast).Operating), Ui.CellRight, GUILayout.Width(w[5]));
                if (GUILayout.Button("보기 ›", Ui.Link, GUILayout.Width(w[6]))) { root.Open(Panel.None); root.Navigate(new NavTarget(Panel.Building, b.Id)); }
                GUILayout.EndHorizontal();
            }
            EndPanel();
        }

        // ───────────── 시장 ─────────────
        ProductId marketProduct = ProductId.Bread;

        void MarketPanel(Rect r)
        {
            var s = root.State;
            if (root.PanelArg != null && root.PanelArg.Panel == Panel.Market && root.PanelArg.Product >= 0) { marketProduct = (ProductId)root.PanelArg.Product; root.PanelArg = null; }
            var p = marketProduct;
            var def = Products.Get(p);
            BeginPanel(r, "market");
            GUILayout.BeginHorizontal();
            foreach (var x in Products.Consumer) if (Ui.Btn(Products.Get(x).Name, p == x, GUILayout.Width(80))) marketProduct = x;
            if (Ui.Btn($"지도에 {def.Name} 수요 표시", false, GUILayout.Width(170))) { root.Overlay = p == ProductId.Bread ? OverlayMode.DemandBread : OverlayMode.DemandClothing; root.Open(Panel.None); }
            if (Ui.Btn("지도에 지가 표시", false, GUILayout.Width(130))) { root.Overlay = OverlayMode.LandPrice; root.Open(Panel.None); }
            GUILayout.EndHorizontal();
            var m = Demand.Share(s, p, 30);
            double potentialDaily = s.Districts.Sum(d => Demand.DistrictDemand(d, p));
            Kpis(new List<(string, string)>
            {
                ("도시 잠재 수요(하루)", $"{potentialDaily:#,0}{def.Unit}"), ("최근 30일 판매", m.Sold.ToString("#,0")),
                ("시장 포착률", m.Potential > 0 ? Ui.Pct((double)m.Sold / m.Potential) : "-"), ("기준 가격", $"{def.RefPrice:#,0}원"),
                ("가격 민감도", def.PriceElasticity.ToString("0.0")), ("품질 중요도", def.QualityWeight.ToString("0.0")),
            }, r.width);
            GUILayout.Label("회사별 점유율(최근 30일 판매량)", Ui.Header);
            var sb = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
            Ui.ShareBar(sb, s.Companies.Select(c => (c.Name, Ui.Hex(c.Color), (double)(m.ByCompany.TryGetValue(c.Id, out var v) ? v : 0))).ToList());
            var days = s.Market[(int)p] ?? new List<MarketDay>();
            var recent = days.Skip(Mathf.Max(0, days.Count - 60)).ToList();
            var cr = GUILayoutUtility.GetRect(10, 200, GUILayout.ExpandWidth(true));
            Ui.LineChart(cr, s.Companies.Select(c => new Ui.Series { Name = c.Name, Color = Ui.Hex(c.Color), Values = recent.Select(d => (double)(d.ByCompany.TryGetValue(c.Id, out var v) ? v : 0)).ToArray() }).ToList(),
                recent.Select(d => Calendar.DayOfMonth(d.Day) + "일").ToList(), false);
            GUILayout.Label("잠재 수요 중 매장이 포착하지 못한 몫은 시외 구매·구매 포기로 빠집니다. 가격이 낮고 품질·브랜드·서비스가 좋고 가까울수록 더 많이 포착합니다.", Ui.Muted);

            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(r.width / 2 - 20));
            var stores = s.Buildings.Where(b => b.Type == BuildingType.Store && b.Status == BuildingStatus.Active && b.Listings[(int)p] != null && b.Listings[(int)p].Enabled).OrderBy(b => b.Listings[(int)p].Price).ToList();
            GUILayout.Label($"매장별 가격 비교 ({stores.Count}곳)", Ui.Header);
            float[] w1 = { 200, 80, 50, 80, 80 };
            Ui.TableRow(w1, new[] { "매장", "가격", "품질", "7일 판매", "품절 손실" }, true);
            foreach (var b in stores)
            {
                var c = StateUtil.GetCompany(s, b.Owner);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(Ui.Col("■ ", Ui.Hex(c.Color)) + b.Name, Ui.Cell, GUILayout.Width(w1[0]))) { root.Open(Panel.None); root.Navigate(new NavTarget(Panel.Building, b.Id)); }
                GUILayout.Label($"{b.Listings[(int)p].Price:#,0}원", Ui.CellRight, GUILayout.Width(w1[1]));
                GUILayout.Label(Inventory.Qty(b, p) > 0 ? $"{b.Inv[(int)p].Quality:0}" : "-", Ui.CellRight, GUILayout.Width(w1[2]));
                GUILayout.Label(StateUtil.SumHist(b, d => d.Sold, p).ToString("#,0"), Ui.CellRight, GUILayout.Width(w1[3]));
                GUILayout.Label(StateUtil.SumHist(b, d => d.Lost, p).ToString("#,0"), Ui.CellRight, GUILayout.Width(w1[4]));
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            GUILayout.Label("지역별 특성", Ui.Header);
            float[] w2 = { 70, 70, 50, 70, 70, 70, 70 };
            Ui.TableRow(w2, new[] { "지역", "인구", "소득", "가격민감", "품질선호", "브랜드선호", "하루 수요" }, true);
            foreach (var d in s.Districts.OrderByDescending(d => Demand.DistrictDemand(d, p)))
                Ui.TableRow(w2, new[] { d.Name, d.Population.ToString("#,0"), d.Income.ToString("0.00"), d.PriceSensitivity.ToString("0.00"), d.QualityPref.ToString("0.00"), d.BrandPref.ToString("0.00"), Demand.DistrictDemand(d, p).ToString("#,0") });
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            GUILayout.Label("외부 도매 시장", Ui.Header);
            float[] w3 = { 200, 50, 70, 90, 50, 130, 80, 60 };
            Ui.TableRow(w3, new[] { "업체", "구분", "상품", "현재 단가", "품질", "재고", "하루 능력", "" }, true);
            foreach (var e in s.Externals)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(e.Name, Ui.Cell, GUILayout.Width(w3[0]));
                GUILayout.Label(e.Role == ExternalRole.Seller ? "공급" : "매입", Ui.CellRight, GUILayout.Width(w3[1]));
                GUILayout.Label(Products.Get(e.Product).Name, Ui.CellRight, GUILayout.Width(w3[2]));
                GUILayout.Label($"{Market.Price(e):#,0}원", Ui.CellRight, GUILayout.Width(w3[3]));
                GUILayout.Label(e.Role == ExternalRole.Seller ? $"{e.Quality:0}" : "-", Ui.CellRight, GUILayout.Width(w3[4]));
                GUILayout.Label($"{e.Stock:#,0} / {e.MaxStock:#,0}", Ui.CellRight, GUILayout.Width(w3[5]));
                GUILayout.Label(e.RatePerDay.ToString("#,0"), Ui.CellRight, GUILayout.Width(w3[6]));
                if (GUILayout.Button("계약 ›", Ui.Link, GUILayout.Width(w3[7]))) root.Open(Panel.Supply, new NavTarget { Panel = Panel.Supply, ExternalId = e.Id, Product = (int)e.Product });
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("외부 공급자의 재고는 모든 회사가 함께 씁니다. 수요가 몰리면 값이 오르고 물량이 부족해집니다.", Ui.Muted);
            EndPanel();
        }

        // ───────────── 공급망 ─────────────
        PartyRef? ncBuyer, ncSeller;
        int ncProduct = -1;
        string ncArgKey = "";
        Payment ncPayment = Payment.OnShip;
        ShortagePolicy ncShortage = ShortagePolicy.Partial;
        int editContract = -1;

        static string RefKey(PartyRef? p) => p == null ? "" : $"{p.Value.Kind}:{p.Value.Id}";

        void InitNewContractFromArg(GameState s)
        {
            var arg = root.PanelArg;
            string key = arg == null ? "none" : $"{arg.BuildingId}:{arg.ExternalId}:{arg.Product}";
            if (key == ncArgKey) return;
            ncArgKey = key;
            ncBuyer = ncSeller = null;
            ncProduct = arg != null ? arg.Product : -1;
            var mineAccept = s.Buildings.Where(b => b.Owner == "player" && b.Def.Accepts.Length > 0).ToList();
            if (arg != null && arg.ExternalId >= 0)
            {
                var e = StateUtil.GetExternal(s, arg.ExternalId);
                if (e != null && e.Role == ExternalRole.Seller) ncSeller = PartyRef.E(e.Id);
                if (e != null && e.Role == ExternalRole.Buyer) ncBuyer = PartyRef.E(e.Id);
            }
            var focus = arg != null && arg.BuildingId >= 0 ? StateUtil.GetBuilding(s, arg.BuildingId) : null;
            if (focus != null && focus.Owner == "player")
            {
                if (focus.Def.Accepts.Length > 0) ncBuyer = PartyRef.B(focus.Id);
                else if (Buildings.Shippable(focus.Type).Count > 0) ncSeller = PartyRef.B(focus.Id);
            }
            if (ncBuyer == null && ncSeller == null && mineAccept.Count > 0) ncBuyer = PartyRef.B(mineAccept[0].Id);
            fields.Remove("ncQty");
            fields.Remove("ncInterval");
        }

        List<ProductId> ProductsFor(GameState s, PartyRef? sel, PartyRef? buy)
        {
            var ps = System.Enum.GetValues(typeof(ProductId)).Cast<ProductId>().ToList();
            if (sel != null)
            {
                if (sel.Value.IsBuilding) { var b = StateUtil.GetBuilding(s, sel.Value.Id); ps = ps.Where(p => b != null && Buildings.CanShip(b.Type, p)).ToList(); }
                else { var e = StateUtil.GetExternal(s, sel.Value.Id); ps = ps.Where(p => e != null && e.Product == p).ToList(); }
            }
            if (buy != null)
            {
                if (buy.Value.IsBuilding) { var b = StateUtil.GetBuilding(s, buy.Value.Id); ps = ps.Where(p => b != null && Buildings.Accepts(b.Type, p)).ToList(); }
                else { var e = StateUtil.GetExternal(s, buy.Value.Id); ps = ps.Where(p => e != null && e.Product == p).ToList(); }
            }
            return ps;
        }

        void SupplyPanel(Rect r)
        {
            var s = root.State;
            InitNewContractFromArg(s);
            float half = r.width / 2 - 10;
            GUILayout.BeginArea(new Rect(r.x, r.y, half, r.height));
            scrolls["supplyL"] = GUILayout.BeginScrollView(Scroll("supplyL"));
            NewContract(s, half);
            var ships = s.Shipments.Where(x => x.Holder == "player").ToList();
            GUILayout.Label($"운송 중 배송 {ships.Count}건", Ui.Header);
            float[] w = { 60, 60, 220, 70, 110 };
            Ui.TableRow(w, new[] { "상품", "수량", "출발 → 도착", "도착", "운송중 원가" }, true);
            foreach (var x in ships.Take(40))
                Ui.TableRow(w, new[] { Products.Get(x.Product).Name, x.Qty.ToString("#,0"), $"{StateUtil.PartyName(s, x.From)} → {StateUtil.PartyName(s, x.To)}", x.ArriveDay <= s.Day ? "오늘" : $"{x.ArriveDay - s.Day}일 후", Ui.Won(x.Cost) + (x.Payable > 0 ? " (외상)" : "") });
            if (ships.Count == 0) GUILayout.Label("운송 중인 물량이 없습니다.", Ui.Muted);
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            GUILayout.BeginArea(new Rect(r.x + half + 20, r.y, half, r.height));
            scrolls["supplyR"] = GUILayout.BeginScrollView(Scroll("supplyR"));
            var mine = s.Contracts.Where(k => k.Owner == "player").ToList();
            GUILayout.Label($"내 공급 계약 {mine.Count}건", Ui.Header);
            if (mine.Count == 0) GUILayout.Label("계약이 없습니다. 왼쪽에서 새 계약을 만드세요.", Ui.Muted);
            int focus = root.PanelArg?.BuildingId ?? -1;
            foreach (var k in mine) ContractRow(s, k, focus >= 0 && ((k.Buyer.IsBuilding && k.Buyer.Id == focus) || (k.Seller.IsBuilding && k.Seller.Id == focus)));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void ContractRow(GameState s, Contract k, bool highlight)
        {
            var q = Contracts.Quote(s, Contracts.ToInput(k));
            long penalty = Contracts.CancelPenalty(s, k);
            var style = new GUIStyle(Ui.Panel);
            if (highlight) style.normal.background = Ui.Tex(Ui.Hex("#2a2a1c"));
            GUILayout.BeginVertical(style);
            string tags = (s.Day - k.LastShortageDay <= 7 ? Ui.Col(" [공급 부족]", Ui.Neg) : "") + (k.FailedPayments > 0 ? Ui.Col(" [대금 부족]", Ui.Neg) : "");
            GUILayout.Label($"<b>{Products.Get(k.Product).Name}</b> {StateUtil.PartyName(s, k.Seller)} → {StateUtil.PartyName(s, k.Buyer)}{tags}", Ui.Label);
            GUILayout.Label($"{k.Qty:#,0}{Products.Get(k.Product).Unit} / {k.IntervalDays}일마다 · 거리 {k.Distance}칸 · 운송 {k.TransitDays}일 · 다음 출하 {(k.NextShipDay <= s.Day ? "오늘" : $"{k.NextShipDay - s.Day}일 후")}\n" +
                            (q.UnitPrice > 0 ? $"단가 {q.UnitPrice:#,0}원 · " : "") + $"운송비 회당 {Ui.Won(q.Freight)} (개당 {q.FreightPerUnit:#,0}원) · 결제 {(k.Payment == Payment.OnShip ? "출하 시" : "도착 시")} · 부족 시 {(k.Shortage == ShortagePolicy.Partial ? "부분 출하" : "전량 대기")} · 누적 {k.ShippedTotal:#,0}", Ui.Small);
            if (editContract != k.Id)
            {
                GUILayout.BeginHorizontal();
                if (Ui.Btn("수정", false, GUILayout.Width(60))) { editContract = k.Id; fields[$"eq{k.Id}"] = k.Qty.ToString(); fields[$"ei{k.Id}"] = k.IntervalDays.ToString(); }
                if (Ui.Btn("해지" + (penalty > 0 ? $" (위약금 {Ui.Won(penalty)})" : ""))) root.Command(Command.CancelContract(k.Id), "계약을 해지했습니다");
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("수량", Ui.Muted, GUILayout.Width(30));
                string qs = Field($"eq{k.Id}", k.Qty.ToString(), GUILayout.Width(70));
                GUILayout.Label("주기(일)", Ui.Muted, GUILayout.Width(50));
                string isv = Field($"ei{k.Id}", k.IntervalDays.ToString(), GUILayout.Width(40));
                if (Ui.Btn(k.Shortage == ShortagePolicy.Partial ? "부분 출하" : "전량 대기", false, GUILayout.Width(80)))
                    root.Command(Command.UpdateContract(k.Id, k.Qty, k.IntervalDays, k.Shortage == ShortagePolicy.Partial ? ShortagePolicy.Wait : ShortagePolicy.Partial));
                if (Ui.Btn("저장", true, GUILayout.Width(50)) && root.Command(Command.UpdateContract(k.Id, (int)ParseLong(qs, k.Qty), (int)ParseLong(isv, k.IntervalDays), k.Shortage), "계약을 수정했습니다").Ok) editContract = -1;
                if (Ui.Btn("취소", false, GUILayout.Width(50))) editContract = -1;
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
        }

        void NewContract(GameState s, float width)
        {
            GUILayout.BeginVertical(Ui.Panel);
            GUILayout.Label("새 공급 계약", Ui.Header);
            // 입고지(구매자)
            GUILayout.Label("① 입고지(구매자)", Ui.Muted);
            var buyerOptions = new List<(PartyRef r, string label)>();
            foreach (var b in s.Buildings.Where(b => b.Owner == "player" && b.Def.Accepts.Length > 0))
                buyerOptions.Add((PartyRef.B(b.Id), $"[자사] {b.Name}{(b.Status != BuildingStatus.Active ? " (건설 중)" : "")}"));
            foreach (var e in s.Externals.Where(e => e.Role == ExternalRole.Buyer))
                buyerOptions.Add((PartyRef.E(e.Id), $"[외부 매입처] {e.Name} — {Products.Get(e.Product).Name} {Market.BuyerPrice(e):#,0}원에 매입"));
            if (buyerOptions.Count == 0) GUILayout.Label("받을 수 있는 자사 건물이 없습니다. 먼저 매장·공장·물류센터를 지으세요.", Ui.Muted);
            foreach (var (rf, label) in buyerOptions)
                if (GUILayout.Button(label, new GUIStyle(ncBuyer != null && ncBuyer.Value.Same(rf) ? Ui.ButtonOn : Ui.Button) { alignment = TextAnchor.MiddleLeft, wordWrap = false }))
                {
                    ncBuyer = rf;
                    if (ncSeller != null && ProductsFor(s, ncSeller, ncBuyer).Count == 0) ncSeller = null;
                }
            // 공급자
            GUILayout.Label("② 공급자(출하지)", Ui.Muted);
            var buyerB = ncBuyer != null && ncBuyer.Value.IsBuilding ? StateUtil.GetBuilding(s, ncBuyer.Value.Id) : null;
            bool buyerExternal = ncBuyer != null && !ncBuyer.Value.IsBuilding;
            var sellerOptions = new List<(PartyRef r, string label)>();
            if (!buyerExternal)
                foreach (var e in s.Externals.Where(e => e.Role == ExternalRole.Seller && (buyerB == null || Buildings.Accepts(buyerB.Type, e.Product))))
                    sellerOptions.Add((PartyRef.E(e.Id), $"[외부] {e.Name} — {Products.Get(e.Product).Name} {Market.SellerPrice(e):#,0}원 · 품질 {e.Quality:0} · 재고 {e.Stock:#,0}"));
            foreach (var b in s.Buildings.Where(b => b.Owner == "player" && Buildings.Shippable(b.Type).Count > 0 && (buyerB == null || b.Id != buyerB.Id)))
                if (ProductsFor(s, PartyRef.B(b.Id), ncBuyer).Count > 0) sellerOptions.Add((PartyRef.B(b.Id), $"[자사] {b.Name}"));
            if (sellerOptions.Count == 0) GUILayout.Label("선택한 입고지에 맞는 공급자가 없습니다.", Ui.Muted);
            foreach (var (rf, label) in sellerOptions)
                if (GUILayout.Button(label, new GUIStyle(ncSeller != null && ncSeller.Value.Same(rf) ? Ui.ButtonOn : Ui.Button) { alignment = TextAnchor.MiddleLeft, wordWrap = false })) ncSeller = rf;
            var avail = ProductsFor(s, ncSeller, ncBuyer);
            if (avail.Count == 0) { GUILayout.EndVertical(); return; }
            var p = ncProduct >= 0 && avail.Contains((ProductId)ncProduct) ? (ProductId)ncProduct : avail[0];
            if (avail.Count > 1)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("상품", Ui.Muted, GUILayout.Width(40));
                foreach (var x in avail) if (Ui.Btn(Products.Get(x).Name, p == x)) ncProduct = (int)x;
                GUILayout.EndHorizontal();
            }
            bool consumer = Products.Get(p).Tier == ProductTier.Consumer;
            GUILayout.BeginHorizontal();
            GUILayout.Label("1회 수량", Ui.Muted, GUILayout.Width(60));
            int qty = (int)ParseLong(Field("ncQty", consumer ? (p == ProductId.Bread ? "300" : "40") : "600", GUILayout.Width(80)), 1);
            GUILayout.Label("출하 주기(일)", Ui.Muted, GUILayout.Width(80));
            int interval = (int)ParseLong(Field("ncInterval", consumer ? "1" : "2", GUILayout.Width(40)), 1);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (ncSeller != null && !ncSeller.Value.IsBuilding)
            {
                if (Ui.Btn("출하 시 선결제", ncPayment == Payment.OnShip)) ncPayment = Payment.OnShip;
                if (Ui.Btn("도착 시 지급(외상)", ncPayment == Payment.OnArrival)) ncPayment = Payment.OnArrival;
            }
            if (Ui.Btn("부족 시 부분 출하", ncShortage == ShortagePolicy.Partial)) ncShortage = ShortagePolicy.Partial;
            if (Ui.Btn("전량 대기", ncShortage == ShortagePolicy.Wait)) ncShortage = ShortagePolicy.Wait;
            GUILayout.EndHorizontal();
            if (ncSeller == null || ncBuyer == null) { GUILayout.Label("공급자와 입고지를 고르세요.", Ui.Muted); GUILayout.EndVertical(); return; }
            var input = new ContractInput { Seller = ncSeller.Value, Buyer = ncBuyer.Value, Product = p, Qty = qty, IntervalDays = interval, Payment = ncPayment, Shortage = ncShortage };
            var v = Contracts.Validate(s, "player", input);
            var q = Contracts.Quote(s, input);
            Ui.Kv("거리 / 운송 소요", $"{q.Distance}칸 / {q.TransitDays}일", 140);
            if (q.UnitPrice > 0) Ui.Kv(ncSeller.Value.IsBuilding ? "매입처 단가" : "매입 단가", $"{q.UnitPrice:#,0}원" + (!ncSeller.Value.IsBuilding && q.UnitPrice < Market.SellerPrice(StateUtil.GetExternal(s, ncSeller.Value.Id)) ? Ui.Col(" (대량 할인 적용)", Ui.Pos) : ""), 140);
            if (ncSeller.Value.IsBuilding && ncBuyer.Value.IsBuilding) Ui.Kv("사내 이동", "원가 그대로 이전(대금 없음)", 140);
            Ui.Kv("회당 운송비", $"{Ui.Won(q.Freight)} (개당 {q.FreightPerUnit:#,0}원 · 트럭 {(qty + Products.Get(p).TruckCapacity - 1) / Mathf.Max(1, Products.Get(p).TruckCapacity)}대)", 140);
            if (!ncSeller.Value.IsBuilding) Ui.Kv("회당 대금", Ui.Won(q.Goods), 140);
            if (!ncBuyer.Value.IsBuilding) Ui.Kv("회당 예상 매출", Ui.Won(q.UnitPrice * qty), 140);
            Ui.Kv("월 예상 지출", $"<b>{Ui.Won((long)((q.Goods + q.Freight) * q.ShipmentsPerMonth))}</b> (월 {q.ShipmentsPerMonth:0.0}회)", 140);
            Ui.Kv("월 물량", $"{qty * q.ShipmentsPerMonth:#,0}{Products.Get(p).Unit} (하루 {(double)qty / Mathf.Max(1, interval):#,0})", 140);
            if (!v.Ok) GUILayout.Label(Ui.Col(v.Error, Ui.Neg), Ui.Small);
            GUILayout.Label("외부 업체 계약을 30일 안에 해지하면 1회분 금액의 20% 위약금이 있습니다. 보관 공간이 부족하면 남는 공간만큼만 출하됩니다.", Ui.Muted);
            GUI.enabled = v.Ok;
            if (Ui.Btn("계약 체결", true, GUILayout.Height(32)) && root.Command(Command.CreateContract(input), "공급 계약을 체결했습니다").Ok) ncArgKey = "";
            GUI.enabled = true;
            GUILayout.EndVertical();
        }

        // ───────────── 재무 ─────────────
        int finTab;
        string loanAmount = "100000000";
        int loanTerm = 24;

        List<MonthRecord> Months(Company me)
        {
            var list = me.History.Skip(Mathf.Max(0, me.History.Count - 11)).ToList();
            list.Add(me.Month);
            return list;
        }

        void FinancePanel(Rect r)
        {
            var s = root.State;
            var me = StateUtil.Player(s);
            GUILayout.BeginArea(new Rect(r.x, r.y, r.width, 30));
            GUILayout.BeginHorizontal();
            string[] tabs = { "월별 손익계산서", "현금흐름", "재무상태표", "대출", "거래 기록" };
            for (int i = 0; i < tabs.Length; i++) if (Ui.Btn(tabs[i], finTab == i, GUILayout.Width(120))) finTab = i;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            var inner = new Rect(r.x, r.y + 36, r.width, r.height - 36);
            BeginPanel(inner, "fin" + finTab);
            var ms = Months(me);
            switch (finTab)
            {
                case 0: IncomeStatement(ms, inner.width); break;
                case 1: CashFlowView(me, ms, inner.width); break;
                case 2: BalanceSheetView(me); break;
                case 3: LoansView(s, me); break;
                case 4: JournalView(me); break;
            }
            EndPanel();
        }

        void IncomeStatement(List<MonthRecord> ms, float width)
        {
            var inc = ms.Select(m => Ledger.Income(m.Delta)).ToList();
            var cr = GUILayoutUtility.GetRect(10, 200, GUILayout.ExpandWidth(true));
            Ui.LineChart(cr, new List<Ui.Series>
            {
                new Ui.Series { Name = "매출", Color = Ui.Hex("#2f80ed"), Values = inc.Select(i => (double)i.Revenue).ToArray() },
                new Ui.Series { Name = "영업이익", Color = Ui.Hex("#27ae60"), Values = inc.Select(i => (double)i.Operating).ToArray() },
                new Ui.Series { Name = "순이익", Color = Ui.Hex("#e67e22"), Values = inc.Select(i => (double)i.Net).ToArray() },
            }, ms.Select(m => Calendar.Month(m.Index)).ToList());
            float first = 150, col = Mathf.Max(70, (width - first - 20) / ms.Count);
            var w = new float[] { first, col };
            Ui.TableRow(w, new[] { "항목" }.Concat(ms.Select(m => Calendar.Month(m.Index) + (m.Closed ? "" : "(진행)"))).ToList(), true);
            void Row(string name, IEnumerable<long> vals, bool total = false) =>
                Ui.TableRow(w, new[] { total ? $"<b>{name}</b>" : name }.Concat(vals.Select(v => total ? Ui.Signed(v) : Ui.Won(v))).ToList());
            Row("매출", inc.Select(i => i.Revenue));
            Row("매출원가", inc.Select(i => i.Cogs));
            Row("매출총이익", inc.Select(i => i.Gross), true);
            foreach (var a in Ledger.Opex) Row("   " + Ledger.Label[(int)a], ms.Select(m => m.Delta[(int)a]));
            Row("영업이익", inc.Select(i => i.Operating), true);
            Row("영업외수익", ms.Select(m => -m.Delta[(int)Account.OtherIncome]));
            Row("영업외손실", ms.Select(m => m.Delta[(int)Account.OtherLoss]));
            Row("이자비용", ms.Select(m => m.Delta[(int)Account.Interest]));
            Row("순이익", inc.Select(i => i.Net), true);
            GUILayout.Label("모든 숫자는 회사 원장의 분개를 월별로 집계한 값입니다. 원재료·상품 매입은 재고자산으로 기록되고 판매될 때 매출원가가 됩니다. 공장 인건비·전력비는 생산이 있으면 제품 원가에 포함됩니다. 건물 건설·토지 매입·대출 원금은 비용이 아닙니다.", Ui.Muted);
        }

        void CashFlowView(Company me, List<MonthRecord> ms, float width)
        {
            var cr = GUILayoutUtility.GetRect(10, 200, GUILayout.ExpandWidth(true));
            Ui.LineChart(cr, new List<Ui.Series> { new Ui.Series { Name = "월말 현금", Color = Ui.Hex("#2f80ed"), Values = ms.Select(m => (double)(m.Closed ? m.CashEnd : me.Cash)).ToArray() } },
                ms.Select(m => Calendar.Month(m.Index)).ToList());
            float first = 260, col = Mathf.Max(70, (width - first - 20) / ms.Count);
            var w = new float[] { first, col };
            Ui.TableRow(w, new[] { "구분" }.Concat(ms.Select(m => Calendar.Month(m.Index))).ToList(), true);
            Ui.TableRow(w, new[] { "영업활동(판매 대금, 매입, 운영비, 이자)" }.Concat(ms.Select(m => Ui.Signed(m.Cf[0]))).ToList());
            Ui.TableRow(w, new[] { "투자활동(건설, 토지, 자산 매각)" }.Concat(ms.Select(m => Ui.Signed(m.Cf[1]))).ToList());
            Ui.TableRow(w, new[] { "재무활동(자본금, 대출 실행·상환)" }.Concat(ms.Select(m => Ui.Signed(m.Cf[2]))).ToList());
            Ui.TableRow(w, new[] { "<b>순현금 증감</b>" }.Concat(ms.Select(m => Ui.Signed(m.Cf[0] + m.Cf[1] + m.Cf[2]))).ToList());
            Ui.TableRow(w, new[] { "월말 현금" }.Concat(ms.Select(m => Ui.Won(m.Closed ? m.CashEnd : me.Cash))).ToList());
            GUILayout.Label("이익과 현금은 다릅니다: 재고를 많이 사 두면 이익은 그대로지만 현금은 줄고, 대출을 받으면 현금은 늘지만 이익은 늘지 않습니다.", Ui.Muted);
        }

        void BalanceSheetView(Company me)
        {
            var bs = Ledger.Balance(me);
            float[] w = { 220, 160 };
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(400));
            Ui.TableRow(w, new[] { "자산", "" }, true);
            foreach (var a in Ledger.Assets) Ui.TableRow(w, new[] { Ledger.Label[(int)a], Ui.Won(me.Get(a)) });
            Ui.TableRow(w, new[] { "<b>자산 총계</b>", Ui.Won(bs.Assets) });
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUILayout.Width(400));
            Ui.TableRow(w, new[] { "부채와 자본", "" }, true);
            Ui.TableRow(w, new[] { "외상매입금", Ui.Won(-me.Get(Account.Payables)) });
            Ui.TableRow(w, new[] { "차입금", Ui.Won(-me.Get(Account.Loans)) });
            Ui.TableRow(w, new[] { "<b>부채 총계</b>", Ui.Won(bs.Liabilities) });
            Ui.TableRow(w, new[] { "자본금", Ui.Won(bs.CapitalStock) });
            Ui.TableRow(w, new[] { "이익잉여금(누적 순이익)", Ui.Signed(bs.Retained) });
            Ui.TableRow(w, new[] { "<b>자본 총계</b>", Ui.Won(bs.Equity) });
            Ui.TableRow(w, new[] { "<b>부채+자본</b>", Ui.Won(bs.Liabilities + bs.Equity) });
            Ui.TableRow(w, new[] { "기업가치(추정)", Ui.Won(Ledger.CompanyValue(me)) });
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.Label($"기업가치 = 순자산 + 최근 3개월 평균 월 순이익(흑자일 때) × {Balance.ValueEarningsMultiple}.", Ui.Muted);
        }

        void LoansView(GameState s, Company me)
        {
            long limit = Finance.CreditLimit(me);
            double rate = Finance.LoanRate(s, me);
            if (me.Cash < 30_000_000 || me.NegativeCashDays > 0)
            {
                GUILayout.BeginVertical(new GUIStyle(Ui.Panel) { normal = { background = Ui.Tex(Ui.Hex("#4b2420")) } });
                GUILayout.Label(me.NegativeCashDays > 0 ? $"<b>현금 부족 {me.NegativeCashDays}일째 — {Balance.BankruptcyGraceDays - me.NegativeCashDays}일 안에 회복하지 못하면 파산</b>" : "<b>현금이 얼마 남지 않았습니다</b>", Ui.Label);
                GUILayout.Label("대응: ① 아래에서 추가 대출 ② 적자 건물 매각(건물 상세창 → 매각) ③ 공급 계약 수량 축소 ④ 마케팅·연구 중단 ⑤ 가동률 낮추기", Ui.Small);
                GUILayout.BeginHorizontal();
                if (Ui.Btn("공급 계약 보기")) root.Open(Panel.Supply);
                if (Ui.Btn("마케팅 예산")) root.Open(Panel.Research);
                if (Ui.Btn("건물 목록")) root.Open(Panel.Company);
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(520));
            GUILayout.Label("신규 대출", Ui.Header);
            Ui.Kv("대출 한도", $"<b>{Ui.Won(limit)}</b> (순자산 × {Balance.EquityMultiple} + 토지·건물 담보 × {Balance.CollateralRate} − 기존 대출)");
            Ui.Kv("적용 금리", $"연 {rate * 100:0.00}% (부채비율이 높을수록 상승)");
            GUILayout.BeginHorizontal();
            GUILayout.Label("금액(원)", Ui.Muted, GUILayout.Width(60));
            loanAmount = GUILayout.TextField(loanAmount, Ui.Field, GUILayout.Width(140));
            foreach (var t in new[] { 12, 24, 36, 60 }) if (Ui.Btn($"{t}개월", loanTerm == t, GUILayout.Width(60))) loanTerm = t;
            GUILayout.EndHorizontal();
            long amount = ParseLong(loanAmount, 0);
            GUILayout.Label($"매달 원금 {Ui.Won(amount / Mathf.Max(1, loanTerm))} + 이자(첫 달 약 {Ui.Won((long)(amount * rate / 12))})를 월말에 상환합니다. 대출금은 현금(자산)과 차입금(부채)으로 기록되며 수익이 아닙니다.", Ui.Small);
            if (Ui.Btn("대출 실행", true, GUILayout.Width(120))) root.Command(Command.TakeLoan(amount, loanTerm), $"{Ui.Won(amount)} 대출을 받았습니다");
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            GUILayout.Label("대출 현황", Ui.Header);
            if (me.Loans.Count == 0) GUILayout.Label("대출이 없습니다.", Ui.Muted);
            foreach (var ln in me.Loans.ToArray())
            {
                GUILayout.BeginVertical(Ui.Panel);
                GUILayout.Label($"<b>{Ui.Won(ln.Principal)}</b> · 연 {ln.AnnualRate * 100:0.00}% · {ln.TermMonths}개월", Ui.Label);
                GUILayout.Label($"잔액 {Ui.Won(ln.Remaining)} · 상환 {ln.MonthsPaid}/{ln.TermMonths}회 · 실행 {Calendar.Date(ln.StartDay)}", Ui.Small);
                GUILayout.BeginHorizontal();
                if (Ui.Btn("전액 조기상환")) root.Command(Command.RepayLoan(ln.Id, ln.Remaining), "대출을 전액 상환했습니다");
                if (Ui.Btn("1,000만원 상환")) root.Command(Command.RepayLoan(ln.Id, System.Math.Min(ln.Remaining, 10_000_000)), "1,000만원 상환");
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        void JournalView(Company me)
        {
            float[] w = { 130, 330, 600 };
            Ui.TableRow(w, new[] { "날짜", "내용", "분개(차변 + / 대변 −)" }, true);
            for (int i = me.Journal.Count - 1; i >= Mathf.Max(0, me.Journal.Count - 120); i--)
            {
                var j = me.Journal[i];
                Ui.TableRow(w, new[] { Calendar.Date(j.Day), j.Memo, string.Join(" / ", j.Lines.Select(l => $"{Ledger.Label[(int)l.Account]} {(l.Amount > 0 ? "+" : "")}{l.Amount:#,0}")) });
            }
            GUILayout.Label("최근 400건까지 보관합니다. 월별 합계는 전체 기간이 보존됩니다.", Ui.Muted);
        }

        // ───────────── 연구·마케팅 ─────────────
        void ResearchPanel(Rect r)
        {
            var s = root.State;
            var me = StateUtil.Player(s);
            BeginPanel(r, "research");
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(r.width / 2 - 20));
            GUILayout.Label("품질 연구개발", Ui.Header);
            GUILayout.Label($"연구 단계마다 자사 공장·농장 생산품의 기술 품질이 +{Balance.QualityPerLevel} 오릅니다(최대 {Balance.ResearchMaxLevel}단계, 기간 {Balance.ResearchDays}일). 외부에서 사 온 상품의 품질에는 영향이 없습니다. 연구비는 착수 시 비용 처리됩니다.", Ui.Muted);
            if (me.Research != null) GUILayout.Label(Ui.Col($"진행 중: {(me.Research.Category == ProductCategory.Food ? "식품" : "의류")} 연구 — {Calendar.Date(me.Research.EndDay)} 완료 예정 ({me.Research.EndDay - s.Day}일 남음)", Ui.Hex("#9cc3ff")), Ui.Label);
            foreach (var cat in new[] { ProductCategory.Food, ProductCategory.Apparel })
            {
                int lvl = me.ResearchLevel[(int)cat];
                long cost = Commands.ResearchCost(me, cat);
                GUILayout.BeginVertical(Ui.Panel);
                GUILayout.Label($"<b>{(cat == ProductCategory.Food ? "식품(밀·밀가루·빵)" : "의류(원면·원단·의류)")}</b> · 현재 {lvl}단계", Ui.Label);
                if (lvl >= Balance.ResearchMaxLevel) GUILayout.Label("최고 단계", Ui.Muted);
                else
                {
                    GUI.enabled = me.Research == null && me.Cash >= cost;
                    if (Ui.Btn($"{lvl + 1}단계 연구 착수 ({Ui.Won(cost)})", true)) root.Command(Command.StartResearch(cat), "연구를 시작했습니다");
                    GUI.enabled = true;
                }
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            GUILayout.Label("마케팅(브랜드 인지도)", Ui.Header);
            GUILayout.Label($"월 예산을 매일 나누어 지출합니다. 인지도는 지출에 따라 오르고 매일 조금씩 줄어듭니다. 인지도 100이면 지역 브랜드 선호에 따라 매장 매력도가 최대 +{Balance.BrandMaxBonus * 100:0}% 오릅니다.", Ui.Muted);
            foreach (var p in Products.Consumer)
            {
                GUILayout.BeginVertical(Ui.Panel);
                GUILayout.Label($"<b>{Products.Get(p).Name}</b> · 내 인지도 {me.Brand[(int)p]:0.0}", Ui.Label);
                foreach (var c in s.Companies)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(c.Name, Ui.Small, GUILayout.Width(90));
                    var br = GUILayoutUtility.GetRect(100, 12, GUILayout.ExpandWidth(true));
                    Ui.Bar(new Rect(br.x, br.y + 3, br.width, 7), (float)c.Brand[(int)p] / 100f, Ui.Hex(c.Color));
                    GUILayout.Label($"{c.Brand[(int)p]:0}", Ui.Small, GUILayout.Width(30));
                    GUILayout.EndHorizontal();
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label("월 예산(원)", Ui.Muted, GUILayout.Width(70));
                string v = Field($"mkt{(int)p}", me.Marketing[(int)p].ToString(), GUILayout.Width(120));
                if (Ui.Btn($"적용 (현재 {Ui.Won(me.Marketing[(int)p])}/월)", true))
                {
                    long budget = System.Math.Max(0, ParseLong(v, 0));
                    root.Command(Command.SetMarketing(p, budget), $"{Products.Get(p).Name} 마케팅 예산을 {Ui.Won(budget)}/월로 정했습니다");
                }
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            EndPanel();
        }

        // ───────────── 경쟁사 ─────────────
        void CompetitorPanel(Rect r)
        {
            var s = root.State;
            BeginPanel(r, "competitors");
            var shares = Products.Consumer.ToDictionary(p => p, p => Demand.Share(s, p, 30));
            float[] w = { 150, 120, 50, 180, 110, 110, 110, 100, 80, 80, 60 };
            Ui.TableRow(w, new[] { "회사", "전략", "매장", "공장·농장", "지난달 매출", "지난달 순이익", "순자산", "차입금", "빵 점유율", "의류 점유율", "상태" }, true);
            foreach (var c in s.Companies)
            {
                var last = c.History.LastOrDefault();
                var inc = last != null ? Ledger.Income(last.Delta) : (IncomeSummary?)null;
                var bl = StateUtil.CompanyBuildings(s, c.Id);
                string factories = string.Join(", ", bl.Where(b => b.Def.Recipe != null).Select(b => b.Def.Name));
                Ui.TableRow(w, new[]
                {
                    Ui.Col("■ ", Ui.Hex(c.Color)) + $"<b>{c.Name}</b>" + (c.IsPlayer ? " (나)" : ""),
                    c.Ai != null ? Ai.Profile(c.Ai.Strategy).Label : "플레이어",
                    bl.Count(b => b.Type == BuildingType.Store).ToString(),
                    factories.Length > 0 ? factories : "-",
                    inc != null ? Ui.Won(inc.Value.Revenue) : "-",
                    inc != null ? Ui.Signed(inc.Value.Net) : "-",
                    Ui.Won(Ledger.Balance(c).Equity),
                    Ui.Won(-c.Get(Account.Loans)),
                    shares[ProductId.Bread].Sold > 0 ? Ui.Pct(shares[ProductId.Bread].ShareOf(c.Id)) : "-",
                    shares[ProductId.Clothing].Sold > 0 ? Ui.Pct(shares[ProductId.Clothing].ShareOf(c.Id)) : "-",
                    c.Bankrupt ? Ui.Col("파산", Ui.Neg) : c.NegativeCashDays > 0 ? Ui.Col("자금난", Ui.Neg) : "정상",
                });
            }
            GUILayout.Label("경쟁사는 플레이어와 같은 규칙(현금, 대출 한도, 공급자 재고, 생산능력, 배치 제한)으로 움직입니다. 재무 수치는 공시 정보로 공개됩니다.", Ui.Muted);
            GUILayout.BeginHorizontal();
            foreach (var c in s.Companies.Where(c => c.Ai != null))
            {
                GUILayout.BeginVertical(Ui.Panel, GUILayout.Width(r.width / 3 - 14));
                GUILayout.Label(Ui.Col($"<b>{c.Name}</b>", Ui.Hex(c.Color)) + $" · {Ai.Profile(c.Ai.Strategy).Label}", Ui.Label);
                GUILayout.Label("최근 판단: " + (c.Ai.Plan.Length > 0 ? c.Ai.Plan : "-"), Ui.Small);
                var news = s.News.Where(n => n.CompanyId == c.Id).Reverse().Take(8);
                foreach (var n in news) GUILayout.Label($"{Ui.Col(Calendar.Date(n.Day), Ui.MutedC)} {n.Text}", Ui.Small);
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
            EndPanel();
        }

        // ───────────── 저장·설정 ─────────────
        void SystemPanel(Rect r)
        {
            var s = root.State;
            BeginPanel(r, "system");
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(r.width / 2 - 20));
            GUILayout.Label("저장 슬롯", Ui.Header);
            if (slotCache == null) slotCache = SaveStore.List();
            foreach (var slot in SaveStore.Slots)
            {
                slotCache.TryGetValue(slot, out var m);
                GUILayout.BeginHorizontal(Ui.Panel);
                GUILayout.Label($"<b>{SaveStore.Label(slot)}</b>\n" + (m != null ? $"<size=11>{m.CompanyName} · {Calendar.Date(m.Day)} · 현금 {Ui.Won(m.Cash)} · {System.DateTimeOffset.FromUnixTimeMilliseconds(m.SavedAt).LocalDateTime:yyyy-MM-dd HH:mm}</size>" : Ui.Col("<size=11>비어 있음</size>", Ui.MutedC)), Ui.Label);
                if (slot != "auto" && Ui.Btn("저장", false, GUILayout.Width(60)))
                {
                    string err = SaveStore.Save(s, slot);
                    root.ToastMsg(err == null ? $"{SaveStore.Label(slot)}에 저장했습니다" : "저장 실패: " + err, err == null ? 1 : 2);
                    slotCache = null;
                }
                GUI.enabled = m != null;
                if (Ui.Btn("불러오기", false, GUILayout.Width(70)))
                {
                    var res = SaveStore.Load(slot);
                    if (res.Ok) { root.Load(res.State); root.ToastMsg($"{SaveStore.Label(slot)}을(를) 불러왔습니다", 1); if (res.Warning != null) root.ToastMsg(res.Warning, 2); }
                    else root.ToastMsg(res.Error, 2);
                }
                if (Ui.Btn("삭제", false, GUILayout.Width(50))) { SaveStore.Delete(slot); slotCache = null; }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (Ui.Btn("파일로 내보내기"))
            {
                try { root.ToastMsg("내보냈습니다: " + SaveStore.Export(s), 1); importCache = null; }
                catch (System.Exception e) { root.ToastMsg("내보내기 실패: " + e.Message, 2); }
            }
            if (Ui.Btn("내보내기 폴더 열기")) Application.OpenURL("file://" + SaveStore.ExportDir);
            GUILayout.EndHorizontal();
            GUILayout.Label($"내보내기·가져오기 폴더: {SaveStore.ExportDir}\n가져오기는 시작 화면에서 합니다. 저장 내용: 날짜·난수 상태, 도시·건물, 회사 원장·월별 결산·대출, 재고 수량·원가, 계약과 운송 중 배송, 경쟁사 상태, 통계, 튜토리얼 진행도. 버전과 체크섬이 들어갑니다.", Ui.Muted);
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            GUILayout.Label("환경설정", Ui.Header);
            var st = root.Settings;
            var toggle = new GUIStyle(GUI.skin.toggle) { font = Ui.Font, fontSize = 13 };
            toggle.normal.textColor = Ui.Text;
            bool changed = false;
            bool v1 = GUILayout.Toggle(st.Sound, " 효과음", toggle); changed |= v1 != st.Sound; st.Sound = v1;
            GUILayout.Label($"음량 {st.Volume * 100:0}%", Ui.Muted);
            float vol = GUILayout.HorizontalSlider(st.Volume, 0, 1); changed |= Mathf.Abs(vol - st.Volume) > 0.001f; st.Volume = vol;
            bool v2 = GUILayout.Toggle(st.Shadows, " 그림자(끄면 성능 향상)", toggle); changed |= v2 != st.Shadows; st.Shadows = v2;
            GUILayout.Label($"장식 차량 수: {st.DecorCars}", Ui.Muted);
            int cars = Mathf.RoundToInt(GUILayout.HorizontalSlider(st.DecorCars, 0, 150) / 10f) * 10; changed |= cars != st.DecorCars; st.DecorCars = cars;
            GUILayout.Label("장식 차량은 경제 계산과 무관합니다. 실제 배송 트럭(흰 짐칸 + 회사 색 운전석)은 계약 배송과 연동됩니다.", Ui.Muted);
            bool v3 = GUILayout.Toggle(st.Autosave, " 월말 자동 저장", toggle); changed |= v3 != st.Autosave; st.Autosave = v3;
            bool v4 = GUILayout.Toggle(st.ShowPerf, " 성능 정보 표시(FPS·하루 처리 시간)", toggle); changed |= v4 != st.ShowPerf; st.ShowPerf = v4;
            GUILayout.Label($"UI 크기 {st.UiScale * 100:0}%", Ui.Muted);
            float ui = Mathf.Round(GUILayout.HorizontalSlider(st.UiScale, 0.7f, 1.4f) * 20) / 20; changed |= Mathf.Abs(ui - st.UiScale) > 0.001f; st.UiScale = ui;
            if (changed) root.SaveSettings();
            GUILayout.Space(10);
            GUILayout.Label("게임", Ui.Header);
            GUILayout.BeginHorizontal();
            if (Ui.Btn("시작 화면으로(저장하지 않은 진행은 사라짐)")) root.Quit();
            if (Ui.Btn("게임 종료")) Application.Quit();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            EndPanel();
        }
    }
}
