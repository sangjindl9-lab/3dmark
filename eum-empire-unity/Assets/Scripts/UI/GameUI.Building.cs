// 우측 상세창: 선택한 건물(개요·가격·생산·재고·계약·손익·문제 진단)과 외부 업체
using System.Collections.Generic;
using System.Linq;
using Eum.Engine;
using Eum.Game;
using UnityEngine;

namespace Eum.UI
{
    public sealed partial class GameUI
    {
        enum BTab { Overview, Sales, Production, Inventory, Contracts, Pl }
        BTab btab;
        int btabFor = -1;
        bool confirmSell;
        int utilDraft = -1;

        Rect RightRect => new Rect(W - 400, 60, 390, H - 230);

        void BuildingPanel()
        {
            var s = root.State;
            var b = StateUtil.GetBuilding(s, root.Selected);
            if (b == null) { root.Select(-1); return; }
            if (btabFor != b.Id)
            {
                btabFor = b.Id;
                btab = root.PanelArg != null && root.PanelArg.BuildingId == b.Id && root.PanelArg.Product >= 0 ? BTab.Sales : BTab.Overview;
                confirmSell = false;
                utilDraft = -1;
            }
            var owner = StateUtil.GetCompany(s, b.Owner);
            bool mine = owner.IsPlayer;
            var r = RightRect;
            PanelBox(r);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            GUILayout.BeginHorizontal();
            GUILayout.Label(Ui.Col("■ ", Ui.Hex(owner.Color)) + $"<b>{b.Name}</b>", Ui.Header);
            if (GUILayout.Button("✕", Ui.Link, GUILayout.Width(20))) root.Select(-1);
            GUILayout.EndHorizontal();
            GUILayout.Label($"{b.Def.Name} · {owner.Name}{(mine ? "" : " (경쟁사)")} · {(b.Tenure == Tenure.Own ? "부지 소유" : $"임차 월 {Ui.Won(b.LeasePerDay * 30)}")}", Ui.Muted);
            if (b.Status == BuildingStatus.Construction)
            {
                float prog = Mathf.Clamp01((s.Day - b.StartDay) / (float)Mathf.Max(1, b.CompleteDay - b.StartDay));
                var pr = GUILayoutUtility.GetRect(10, 18, GUILayout.ExpandWidth(true));
                Ui.Bar(pr, prog, Ui.Hex("#e88e2a"));
                GUI.Label(pr, $"건설 중 {prog * 100:0}% · 완공까지 {b.CompleteDay - s.Day}일", new GUIStyle(Ui.Small) { alignment = TextAnchor.MiddleCenter });
            }
            var tabs = new List<(BTab, string)> { (BTab.Overview, "개요") };
            if (b.Type == BuildingType.Store) tabs.Add((BTab.Sales, "가격·판매"));
            if (b.Def.Recipe != null) tabs.Add((BTab.Production, "생산"));
            if (mine) { tabs.Add((BTab.Inventory, "재고")); tabs.Add((BTab.Contracts, "계약")); tabs.Add((BTab.Pl, "손익")); }
            GUILayout.BeginHorizontal();
            foreach (var (t, label) in tabs) if (Ui.Btn(label, btab == t)) btab = t;
            GUILayout.EndHorizontal();
            var sv = GUILayout.BeginScrollView(Scroll("bpanel"));
            scrolls["bpanel"] = sv;
            switch (btab)
            {
                case BTab.Overview: BOverview(s, b, mine); break;
                case BTab.Sales: BSales(s, b, mine); break;
                case BTab.Production: BProduction(s, b, mine); break;
                case BTab.Inventory: BInventory(b); break;
                case BTab.Contracts: BContracts(s, b); break;
                case BTab.Pl: BPl(b); break;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void BOverview(GameState s, Building b, bool mine)
        {
            var def = b.Def;
            GUILayout.Label(def.Description, Ui.Muted);
            int n = Mathf.Min(7, b.Hist.Count);
            var h7 = b.Hist.Skip(b.Hist.Count - n).ToList();
            if (b.Type == BuildingType.Store) Ui.Kv("최근 7일 매출", Ui.Won(h7.Sum(h => h.Revenue)));
            if (def.Recipe != null) Ui.Kv("최근 7일 생산", $"{h7.Sum(h => h.Produced):#,0} {Products.Get(def.Recipe.Output).Unit}");
            if (mine)
            {
                var f = Finance.DailyFixed(b);
                Ui.Kv("하루 고정비", $"{Ui.Won(f.Total)} (인건비 {f.Wages:#,0} · 임대 {f.Rent:#,0} · 유지 {f.Maintenance:#,0} · 전력 {f.Utilities:#,0})");
                Ui.Kv("장부가", $"건물 {Ui.Won(b.Capex - b.AccumDep)}" + (b.Tenure == Tenure.Own ? $" · 토지 {Ui.Won(b.LandValue)}" : ""));
            }
            Ui.Kv("보관", $"{Inventory.Total(b):#,0} / {def.Storage:#,0}");
            if (!mine)
            {
                GUILayout.Label("경쟁사 매장의 진열 가격은 [가격·판매] 탭에서 볼 수 있습니다. 재고·원가는 공개되지 않습니다.", Ui.Muted);
                return;
            }
            GUILayout.Space(6);
            GUILayout.Label("문제 진단", Ui.Header);
            if (b.Status != BuildingStatus.Active) GUILayout.Label("건설 중입니다. 완공 전에 공급 계약을 미리 맺어 둘 수 있습니다(완공일부터 출하).", Ui.Muted);
            else
            {
                var issues = Diagnostics.ForBuilding(s, b);
                if (issues.Count == 0) GUILayout.Label(Ui.Col("특별한 문제가 발견되지 않았습니다.", Ui.Pos), Ui.Label);
                foreach (var i in issues) IssueRow(i, () => { if (i.Nav != null && i.Nav.Panel == Panel.Building && i.Nav.BuildingId == b.Id) btab = BTab.Sales; else root.Navigate(i.Nav); });
            }
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (Ui.Btn("공급 계약 관리")) root.Open(Panel.Supply, new NavTarget(Panel.Supply, b.Id));
            if (b.Type != BuildingType.Hq && !confirmSell && Ui.Btn("매각·철거…")) confirmSell = true;
            GUILayout.EndHorizontal();
            if (confirmSell)
            {
                GUILayout.Label($"매각 시 회수액 약 <b>{Ui.Won(Finance.SaleProceeds(b))}</b> (건물 장부가의 {Balance.BuildingSaleRecovery * 100:0}%{(b.Tenure == Tenure.Own ? $", 토지의 {Balance.LandSaleRecovery * 100:0}%" : "")}). 재고는 원가의 50%로 처분, 관련 계약은 종료됩니다.", Ui.Small);
                GUILayout.BeginHorizontal();
                if (Ui.Btn("매각 확정", true)) { root.Command(Command.Sell(b.Id), $"{b.Name}을(를) 매각했습니다"); root.Select(-1); }
                if (Ui.Btn("취소")) confirmSell = false;
                GUILayout.EndHorizontal();
            }
        }

        void IssueRow(Issue i, System.Action go)
        {
            Color c = i.Severity == Severity.High ? Ui.Neg : i.Severity == Severity.Mid ? Ui.Warn : Ui.Hex("#6c8bb3");
            GUILayout.BeginHorizontal();
            var bar = GUILayoutUtility.GetRect(3, 30, GUILayout.Width(3), GUILayout.ExpandHeight(true));
            Ui.Fill(bar, c);
            GUILayout.Label(i.Text, Ui.Small);
            if (i.Nav != null && GUILayout.Button(NavLabel(i.Nav.Panel) + " ›", Ui.Link, GUILayout.Width(52))) go();
            GUILayout.EndHorizontal();
        }

        static string NavLabel(Panel p) => p == Panel.Supply ? "공급망" : p == Panel.Market ? "시장" : p == Panel.Building ? "가격" : p == Panel.Finance ? "재무" : "이동";

        void BSales(GameState s, Building b, bool mine)
        {
            foreach (var p in Products.Consumer)
            {
                var l = b.Listings[(int)p];
                if (l == null) continue;
                var def = Products.Get(p);
                GUILayout.BeginVertical(Ui.Panel);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"<b>{def.Name}</b>", Ui.Header);
                if (mine)
                {
                    bool on = GUILayout.Toggle(l.Enabled, " 판매", new GUIStyle(GUI.skin.toggle) { font = Ui.Font, fontSize = 12 });
                    if (on != l.Enabled) root.Command(Command.SetListing(b.Id, p, on));
                }
                GUILayout.EndHorizontal();
                if (mine)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("판매가", Ui.Muted, GUILayout.Width(60));
                    string key = $"price:{b.Id}:{(int)p}";
                    string v = Field(key, l.Price.ToString(), GUILayout.Width(100));
                    GUILayout.Label("원", Ui.Small, GUILayout.Width(16));
                    if (Ui.Btn("적용", true, GUILayout.Width(60)))
                    {
                        long price = ParseLong(v, l.Price);
                        root.Command(Command.SetPrice(b.Id, p, price), $"{def.Name} 가격을 {price:#,0}원으로 정했습니다");
                        fields[key] = price.ToString();
                    }
                    GUILayout.EndHorizontal();
                }
                else Ui.Kv("판매가", $"{l.Price:#,0}원", 120);
                Ui.Kv("기준가(시장 기대)", $"{def.RefPrice:#,0}원", 120);
                var r = Diagnostics.Rivals(s, b, p);
                if (r != null) Ui.Kv($"주변 경쟁 {r.Count}곳 평균", (l.Price > r.AvgPrice * 1.08 ? Ui.Col($"{r.AvgPrice:#,0}원", Ui.Neg) : $"{r.AvgPrice:#,0}원") + $" · 품질 {r.AvgQuality:0}", 120);
                if (mine)
                {
                    double uc = Inventory.UnitCost(b, p);
                    Ui.Kv("재고 / 단위원가", $"{Inventory.Qty(b, p):#,0}{def.Unit} · " + (uc > 0 ? $"{uc:#,0}원 (마진 {(l.Price - uc) / l.Price * 100:0}%)" : "-"), 120);
                    Ui.Kv("품질", Inventory.Qty(b, p) > 0 ? $"{b.Inv[(int)p].Quality:0}" : "-", 120);
                    int dem = StateUtil.SumHist(b, d => d.Demand, p), sold = StateUtil.SumHist(b, d => d.Sold, p), lost = StateUtil.SumHist(b, d => d.Lost, p);
                    Ui.Kv("7일 수요/판매/품절", $"{dem:#,0} / <b>{sold:#,0}</b> / " + (lost > 0 ? Ui.Col(lost.ToString("#,0"), Ui.Neg) : "0"), 120);
                }
                GUILayout.EndVertical();
            }
            if (!mine) return;
            GUILayout.BeginVertical(Ui.Panel);
            GUILayout.Label("<b>서비스 수준(직원)</b>", Ui.Header);
            GUILayout.BeginHorizontal();
            string[] names = { "기본", "표준", "고급" };
            for (int lvl = 1; lvl <= 3; lvl++)
            {
                string text = $"{names[lvl - 1]}\n<size=10>{Balance.StaffByLevel[lvl - 1]}명 · 하루 {Balance.StaffByLevel[lvl - 1] * Balance.RetailWage:#,0}원\n매력도 ×{Balance.ServiceFactor[lvl - 1]}</size>";
                if (GUILayout.Button(text, new GUIStyle(b.StaffLevel == lvl ? Ui.ButtonOn : Ui.Button) { wordWrap = true, richText = true }, GUILayout.Height(54)))
                    root.Command(Command.SetStaff(b.Id, lvl));
            }
            GUILayout.EndHorizontal();
            GUILayout.Label("서비스가 높을수록 같은 가격에서 더 많은 손님을 끌어옵니다.", Ui.Muted);
            GUILayout.EndVertical();
        }

        void BProduction(GameState s, Building b, bool mine)
        {
            var def = b.Def;
            var r = def.Recipe;
            var plan = Production.Plan(b);
            string inputs = r.Inputs.Length == 0 ? "토지·노동" : string.Join(" + ", r.Inputs.Select(x => $"{Products.Get(x.product).Name} {x.qty}"));
            GUILayout.Label($"<b>레시피</b>: {inputs} → {Products.Get(r.Output).Name} {r.OutputQty} · 최대 하루 {r.BatchesPerDay * r.OutputQty:#,0}{Products.Get(r.Output).Unit}", Ui.Label);
            if (mine)
            {
                if (utilDraft < 0) utilDraft = b.Utilization;
                GUILayout.BeginVertical(Ui.Panel);
                GUILayout.Label($"목표 가동률 <b>{utilDraft}%</b>", Ui.Label);
                utilDraft = Mathf.RoundToInt(GUILayout.HorizontalSlider(utilDraft, 0, 100) / 5f) * 5;
                if (Ui.Btn("적용", true)) root.Command(Command.SetUtilization(b.Id, utilDraft), $"가동률 {utilDraft}%로 설정");
                GUILayout.Label($"인건비 = 인원 {def.Workers}명 × 하루 {Balance.FactoryWage:#,0}원 × (40% 고정 + 60% × 가동률). 전력비는 실제 생산량에 비례.", Ui.Muted);
                GUILayout.EndVertical();
            }
            string[] limitText = { "", "원재료 부족", "보관 공간 부족", "가동률 설정" };
            Ui.Kv("오늘 예상 생산", $"{plan.Batches * r.OutputQty:#,0} {Products.Get(r.Output).Unit}" + (plan.Limit != ProductionLimit.None ? Ui.Col($" ({limitText[(int)plan.Limit]})", Ui.Neg) : ""));
            if (mine)
            {
                Ui.Kv("예상 가공비(하루)", $"인건비 {plan.Wages:#,0} + 전력 {plan.Power:#,0}원");
                double uc = Inventory.UnitCost(b, r.Output);
                Ui.Kv("완제품 단위원가", uc > 0 ? $"{uc:#,0}원 (재료+가공비)" : "-");
                foreach (var (p, q) in r.Inputs) Ui.Kv($"{Products.Get(p).Name} 재고", $"{Inventory.Qty(b, p):#,0} (하루 최대 {q * r.BatchesPerDay:#,0} 필요)");
                Ui.Kv($"{Products.Get(r.Output).Name} 재고", $"{Inventory.Qty(b, r.Output):#,0} · 품질 " + (Inventory.Qty(b, r.Output) > 0 ? $"{b.Inv[(int)r.Output].Quality:0}" : "-"));
            }
            GUILayout.Label("최근 생산 기록", Ui.Header);
            var area = GUILayoutUtility.GetRect(10, 60, GUILayout.ExpandWidth(true));
            Ui.Fill(area, Ui.Hex("#0f151d"));
            int n = Mathf.Min(14, b.Hist.Count);
            float bw = area.width / 14f;
            for (int i = 0; i < n; i++)
            {
                var h = b.Hist[b.Hist.Count - n + i];
                float frac = h.Produced / (float)(r.OutputQty * r.BatchesPerDay);
                var c = h.Limit == ProductionLimit.Input || h.Limit == ProductionLimit.Space ? Ui.Neg : Ui.Accent;
                Ui.Fill(new Rect(area.x + i * bw + 1, area.yMax - area.height * frac, bw - 2, area.height * frac), c);
            }
            GUILayout.Label("자사 시설 간 이동은 원가로 이전되므로 공장 손익에는 비용만 보이고, 이익은 판매하는 매장(또는 외부 매입처 판매)에서 나타납니다.", Ui.Muted);
        }

        void BInventory(Building b)
        {
            Ui.Kv("보관", $"{Inventory.Total(b):#,0} / {b.Def.Storage:#,0}");
            float[] w = { 80, 70, 90, 80, 40 };
            Ui.TableRow(w, new[] { "상품", "수량", "재고원가", "단위원가", "품질" }, true);
            bool any = false;
            foreach (var p in System.Enum.GetValues(typeof(ProductId)).Cast<ProductId>())
            {
                var lot = b.Inv[(int)p];
                if (lot == null || lot.Qty <= 0) continue;
                any = true;
                Ui.TableRow(w, new[] { Products.Get(p).Name, lot.Qty.ToString("#,0"), Ui.Won(lot.Cost), $"{(double)lot.Cost / lot.Qty:#,0}원", $"{lot.Quality:0}" });
            }
            if (!any) GUILayout.Label("재고 없음", Ui.Muted);
        }

        void BContracts(GameState s, Building b)
        {
            void Rows(IEnumerable<Contract> list)
            {
                bool any = false;
                foreach (var k in list)
                {
                    any = true;
                    GUILayout.Label($"{StateUtil.PartyName(s, k.Seller)} → {StateUtil.PartyName(s, k.Buyer)} · {Products.Get(k.Product).Name} {k.Qty:#,0} / {k.IntervalDays}일마다", Ui.Small);
                }
                if (!any) GUILayout.Label("없음", Ui.Muted);
            }
            GUILayout.Label("입고 계약", Ui.Header);
            Rows(s.Contracts.Where(k => k.Buyer.IsBuilding && k.Buyer.Id == b.Id));
            GUILayout.Label("출하 계약", Ui.Header);
            Rows(s.Contracts.Where(k => k.Seller.IsBuilding && k.Seller.Id == b.Id));
            var ships = s.Shipments.Where(x => (x.To.IsBuilding && x.To.Id == b.Id) || (x.From.IsBuilding && x.From.Id == b.Id)).ToList();
            GUILayout.Label($"운송 중 {ships.Count}건", Ui.Header);
            foreach (var x in ships) GUILayout.Label($"{Products.Get(x.Product).Name} {x.Qty:#,0} · {StateUtil.PartyName(s, x.From)} → {StateUtil.PartyName(s, x.To)} · 도착 D-{Mathf.Max(0, x.ArriveDay - s.Day)}", Ui.Small);
            if (Ui.Btn("새 계약 / 계약 수정", true)) root.Open(Panel.Supply, new NavTarget(Panel.Supply, b.Id));
        }

        static readonly Account[] PlRows =
        {
            Account.Revenue, Account.Cogs, Account.Wages, Account.Rent, Account.Transport, Account.Maintenance, Account.Utilities, Account.Depreciation, Account.OtherIncome, Account.OtherLoss,
        };

        void BPl(Building b)
        {
            var cur = b.PlMonth;
            var last = b.PlLast ?? Accounts.New();
            long V(long[] pl, Account a) => a == Account.Revenue || a == Account.OtherIncome ? -pl[(int)a] : pl[(int)a];
            float[] w = { 120, 110, 110 };
            Ui.TableRow(w, new[] { "항목", "이번 달(진행)", "지난 달" }, true);
            foreach (var a in PlRows) Ui.TableRow(w, new[] { Ledger.Label[(int)a], Ui.Won(V(cur, a)), Ui.Won(V(last, a)) });
            Ui.TableRow(w, new[] { "<b>건물 영업이익</b>", Ui.Signed(Ledger.Income(cur).Operating), Ui.Signed(Ledger.Income(last).Operating) });
            GUILayout.Label("원장의 건물별 분개를 집계한 값입니다. 본사·마케팅·이자는 회사 전체 비용이라 포함되지 않습니다." + (b.LossMonths > 0 ? $" 연속 적자 {b.LossMonths}개월." : ""), Ui.Muted);
        }

        void ExternalPanel()
        {
            var s = root.State;
            var e = StateUtil.GetExternal(s, root.SelectedExternal);
            if (e == null) { root.SelectExternal(-1); return; }
            var r = RightRect;
            PanelBox(r);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<b>{e.Name}</b>", Ui.Header);
            if (GUILayout.Button("✕", Ui.Link, GUILayout.Width(20))) root.SelectExternal(-1);
            GUILayout.EndHorizontal();
            GUILayout.Label($"외부 {(e.Role == ExternalRole.Seller ? "공급자" : "매입처")} · {Products.Get(e.Product).Name}", Ui.Muted);
            Ui.Kv($"현재 {(e.Role == ExternalRole.Seller ? "판매" : "매입")} 단가", $"<b>{Market.Price(e):#,0}원</b> (기준 {e.BasePrice:#,0}원)");
            Ui.Kv("보유 재고", $"{e.Stock:#,0} / {e.MaxStock:#,0}");
            Ui.Kv($"하루 {(e.Role == ExternalRole.Seller ? "공급" : "소비")}능력", e.RatePerDay.ToString("#,0"));
            if (e.Role == ExternalRole.Seller) Ui.Kv("품질", $"{e.Quality:0}");
            var users = s.Contracts.Where(k => (!k.Seller.IsBuilding && k.Seller.Id == e.Id) || (!k.Buyer.IsBuilding && k.Buyer.Id == e.Id)).ToList();
            Ui.Kv("거래 중인 계약", $"{users.Count}건 ({string.Join(", ", users.Select(k => StateUtil.GetCompany(s, k.Owner).Name).Distinct())})");
            GUILayout.Label(e.Role == ExternalRole.Seller
                ? $"재고가 줄수록 값이 오릅니다(최대 +{Balance.SellerScarcity * 100:0}%). 트럭 2대분 이상 주문 시 {Balance.BulkDiscountSmall * 100:0}%, 5대분 이상 {Balance.BulkDiscountLarge * 100:0}% 할인. 경쟁사와 같은 재고를 나눠 씁니다."
                : $"재고가 쌓일수록 매입가가 내려갑니다(최대 -{Balance.BuyerGlut * 100:0}%).", Ui.Muted);
            if (Ui.Btn("이 업체와 계약하기", true)) root.Open(Panel.Supply, new NavTarget { Panel = Panel.Supply, ExternalId = e.Id, Product = (int)e.Product });
            GUILayout.EndArea();
        }
    }
}
