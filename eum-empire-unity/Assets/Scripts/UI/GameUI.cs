// 게임 화면(IMGUI). 상단: 날짜·현금·당월 손익·배속 / 좌측: 메뉴 / 우측: 선택 상세 / 하단: 경고·계약·경쟁사 뉴스
// 모든 숫자는 GameState(원장·기록)에서 읽으며, 버튼은 모두 GameRoot.Command로 실제 명령을 실행합니다.
using System.Collections.Generic;
using System.Linq;
using Eum.Engine;
using Eum.Game;
using UnityEngine;

namespace Eum.UI
{
    public sealed partial class GameUI : MonoBehaviour
    {
        GameRoot root;
        float W, H;
        readonly Dictionary<string, string> fields = new Dictionary<string, string>();
        readonly Dictionary<string, Vector2> scrolls = new Dictionary<string, Vector2>();
        bool showOverlay;
        int newsFilter;
        bool repaint;

        void Start() => root = GameRoot.I;

        string Field(string key, string initial, params GUILayoutOption[] opts)
        {
            if (!fields.TryGetValue(key, out var v)) v = initial;
            v = GUILayout.TextField(v, Ui.Field, opts);
            fields[key] = v;
            return v;
        }

        static long ParseLong(string s, long fallback) => long.TryParse(s.Replace(",", "").Trim(), out var v) ? v : fallback;

        Vector2 Scroll(string key) => scrolls.TryGetValue(key, out var v) ? v : Vector2.zero;

        /// <summary>패널 영역을 그리고 지도 입력을 막음</summary>
        void PanelBox(Rect r)
        {
            GUI.Box(r, GUIContent.none, Ui.Panel);
            if (repaint) UiInput.Block(r);
        }

        void OnGUI()
        {
            if (root == null) return;
            Ui.Init();
            float scale = Screen.height / 900f * Mathf.Clamp(root.Settings.UiScale, 0.6f, 1.6f);
            UiInput.Scale = scale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            W = Screen.width / scale;
            H = Screen.height / scale;
            repaint = Event.current.type == EventType.Repaint;
            if (repaint) UiInput.BeginFrame();

            if (root.State == null) StartScreen();
            else
            {
                WorldLabels();
                TopBar();
                LeftMenu();
                if (root.OpenPanel == Panel.Build) BuildDrawer();
                if (root.Selected >= 0) BuildingPanel();
                else if (root.SelectedExternal >= 0) ExternalPanel();
                BottomBar();
                if (root.OpenPanel != Panel.None && root.OpenPanel != Panel.Build) PanelHost();
                if (root.State.Tutorial != null) TutorialBox();
                HoverTip();
                if (root.State.GameOver != null) GameOverBox();
                if (root.Settings.ShowPerf)
                    GUI.Label(new Rect(150, H - 190, 600, 20), $"{root.Fps:0} FPS · 하루 처리 {root.LastDayMs:0.00}ms · 건물 {root.State.Buildings.Count} · 배송 {root.State.Shipments.Count}", Ui.Small);
            }
            Toasts();
            if (repaint) UiInput.EndFrame();
        }

        // ───────────── 시작 화면 ─────────────
        GameMode newMode = GameMode.Tutorial;
        Difficulty newDiff = Difficulty.Normal;
        long newCapital;
        Dictionary<string, SaveMeta> slotCache;
        string[] importCache;
        string startMsg = "";

        void StartScreen()
        {
            Ui.Fill(new Rect(0, 0, W, H), Ui.Bg);
            var card = new Rect(W / 2 - 480, H / 2 - 330, 960, 660);
            PanelBox(card);
            GUILayout.BeginArea(new Rect(card.x + 24, card.y + 18, card.width - 48, card.height - 36));
            GUILayout.Label("EUM BUSINESS EMPIRE " + Ui.Col("3D", Ui.Accent), new GUIStyle(Ui.Title) { fontSize = 28 });
            GUILayout.Label("생산 · 유통 · 판매 · 투자 · 기업 경쟁 경영 시뮬레이션", Ui.Muted);
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(430));
            GUILayout.Label("새 게임", Ui.Header);
            GUILayout.BeginHorizontal();
            if (Ui.Btn("튜토리얼", newMode == GameMode.Tutorial)) newMode = GameMode.Tutorial;
            if (Ui.Btn("자유 경영", newMode == GameMode.Free)) newMode = GameMode.Free;
            GUILayout.EndHorizontal();
            GUILayout.Label(newMode == GameMode.Tutorial
                ? "부지 선택 → 소매점 건설 → 빵 구매 계약 → 가격 설정 → 첫 매출 → 월말 결산을 직접 해 보며 배웁니다. 경쟁사 1곳."
                : "경쟁사 3곳(저가형·고급형·수직계열화형)과 함께 경영합니다. 목표: 3개월 연속 흑자, 빵 점유율 30%, 자체 공급망, 기업가치 20억원.", Ui.Muted);
            GUILayout.Label("회사 이름", Ui.Muted);
            string name = Field("companyName", "이음상사");
            if (newMode == GameMode.Free)
            {
                GUILayout.Label("난이도", Ui.Muted);
                GUILayout.BeginHorizontal();
                for (int d = 0; d < 3; d++)
                    if (Ui.Btn(Balance.Difficulties[d].Name, (int)newDiff == d)) { newDiff = (Difficulty)d; newCapital = 0; }
                GUILayout.EndHorizontal();
                GUILayout.Label($"경쟁사 자본 {Ui.Won(Balance.Diff(newDiff).AiCapital)}", Ui.Muted);
                GUILayout.Label("초기 자본", Ui.Muted);
                GUILayout.BeginHorizontal();
                long cap = newCapital > 0 ? newCapital : Balance.Diff(newDiff).Capital;
                foreach (long c in new long[] { 300_000_000, 400_000_000, 600_000_000, 1_000_000_000, 1_500_000_000 })
                    if (Ui.Btn(Ui.Won(c), cap == c)) newCapital = c;
                GUILayout.EndHorizontal();
            }
            GUILayout.Label("지도 시드", Ui.Muted);
            string seedText = Field("seed", Random.Range(1, 999999).ToString());
            GUILayout.Space(8);
            if (GUILayout.Button("게임 시작", Ui.ButtonOn, GUILayout.Height(40)))
            {
                int seed = int.TryParse(seedText, out var sd) ? sd : 1;
                root.NewGame(new NewGameOptions
                {
                    Seed = seed, Mode = newMode, Difficulty = newMode == GameMode.Tutorial ? Difficulty.Easy : newDiff,
                    CompanyName = name, Capital = newMode == GameMode.Tutorial ? 0 : newCapital,
                });
                slotCache = null;
            }
            GUILayout.EndVertical();
            GUILayout.Space(30);
            GUILayout.BeginVertical();
            GUILayout.Label("불러오기", Ui.Header);
            if (slotCache == null) slotCache = SaveStore.List();
            foreach (var slot in SaveStore.Slots)
            {
                slotCache.TryGetValue(slot, out var m);
                GUI.enabled = m != null;
                string text = m != null ? $"<b>{SaveStore.Label(slot)}</b>   {m.CompanyName} · {Calendar.Date(m.Day)} · 현금 {Ui.Won(m.Cash)}" : $"<b>{SaveStore.Label(slot)}</b>   비어 있음";
                if (GUILayout.Button(text, new GUIStyle(Ui.Button) { alignment = TextAnchor.MiddleLeft, richText = true }, GUILayout.Height(32))) LoadResultApply(SaveStore.Load(slot));
                GUI.enabled = true;
            }
            GUILayout.Space(8);
            GUILayout.Label($"파일 가져오기 ({SaveStore.ExportDir})", Ui.Muted);
            if (importCache == null) importCache = SaveStore.ImportCandidates();
            var sv = GUILayout.BeginScrollView(Scroll("import"), GUILayout.Height(110));
            scrolls["import"] = sv;
            if (importCache.Length == 0) GUILayout.Label("이 폴더에 .json 저장 파일을 넣으면 여기 표시됩니다.", Ui.Muted);
            foreach (var f in importCache)
                if (GUILayout.Button(System.IO.Path.GetFileName(f), new GUIStyle(Ui.Button) { alignment = TextAnchor.MiddleLeft })) LoadResultApply(SaveStore.Import(f));
            GUILayout.EndScrollView();
            if (Ui.Btn("목록 새로고침")) { slotCache = null; importCache = null; }
            if (startMsg.Length > 0) GUILayout.Label(Ui.Col(startMsg, Ui.Neg), Ui.Label);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            GUILayout.Label("조작: 좌클릭 드래그 이동 · 우클릭 드래그 회전 · 휠 확대/축소 · WASD/화살표 이동 · Q/E 회전 · Esc 취소", Ui.Muted);
            GUILayout.EndArea();
        }

        void LoadResultApply(LoadResult r)
        {
            if (!r.Ok) { startMsg = r.Error; root.ToastMsg(r.Error, 2); return; }
            root.Load(r.State);
            if (r.Warning != null) root.ToastMsg(r.Warning, 2);
            if (r.MigratedFrom >= 0) root.ToastMsg($"v{r.MigratedFrom} 저장 데이터를 현재 버전으로 변환했습니다", 0);
            slotCache = null;
        }

        // ───────────── 상단 막대 ─────────────
        void TopBar()
        {
            var s = root.State;
            var me = StateUtil.Player(s);
            var inc = Ledger.Income(me.Month.Delta);
            var r = new Rect(0, 0, W, 50);
            Ui.Fill(r, Ui.PanelBg);
            if (repaint) UiInput.Block(r);
            GUI.Label(new Rect(14, 14, 140, 24), "EUM " + Ui.Col("EMPIRE", Ui.Accent), Ui.Header);
            float x = 150;
            void Stat(string label, string value, float w)
            {
                GUI.Label(new Rect(x, 5, w, 16), label, Ui.Muted);
                GUI.Label(new Rect(x, 21, w, 24), value, Ui.Header);
                x += w;
            }
            Stat("날짜", Calendar.Date(s.Day), 160);
            Stat("현금", Ui.Signed(me.Cash), 130);
            Stat("당월 손익", Ui.Signed(inc.Net), 130);
            Stat("당월 매출", Ui.Won(inc.Revenue), 130);
            if (me.NegativeCashDays > 0)
            {
                Ui.Fill(new Rect(x, 6, 150, 38), Ui.Hex("#5a1f1c"));
                if (GUI.Button(new Rect(x, 6, 150, 38), $"자금 부족\n파산까지 {Balance.BankruptcyGraceDays - me.NegativeCashDays}일", new GUIStyle(Ui.Small) { alignment = TextAnchor.MiddleCenter })) root.Open(Panel.Finance);
            }
            float bx = W - 420;
            (int speed, string label)[] speeds = { (0, "Ⅱ 정지"), (1, "▶ 1배"), (2, "▶▶ 2배"), (4, "▶▶▶ 4배") };
            foreach (var (sp, label) in speeds)
            {
                if (Ui.Btn(new Rect(bx, 10, 68, 30), label, root.Clock.Speed == sp)) root.SetSpeed(sp);
                bx += 72;
            }
            if (Ui.Btn(new Rect(bx, 10, 56, 30), "+1일")) { root.SetSpeed(0); root.StepDay(); }
            GUI.Label(new Rect(W - 120, 15, 115, 22), Ui.Col(me.Name, Mats(me.Color)), new GUIStyle(Ui.Header) { alignment = TextAnchor.MiddleRight });
        }

        static Color Mats(string hex) => Ui.Hex(hex);

        // ───────────── 좌측 메뉴 ─────────────
        static readonly (Panel panel, string label)[] Menu =
        {
            (Panel.Build, "건설"), (Panel.Company, "회사"), (Panel.Market, "시장"), (Panel.Supply, "공급망"), (Panel.Finance, "재무"),
            (Panel.Research, "연구·마케팅"), (Panel.Competitors, "경쟁사"), (Panel.System, "저장·설정"),
        };

        static readonly (OverlayMode mode, string label)[] Overlays =
        {
            (OverlayMode.None, "끄기"), (OverlayMode.DemandBread, "빵 수요"), (OverlayMode.DemandClothing, "의류 수요"),
            (OverlayMode.LandPrice, "지가"), (OverlayMode.Logistics, "물류 접근성"), (OverlayMode.Zones, "용도 지역"),
        };

        void LeftMenu()
        {
            float y = 60;
            foreach (var (panel, label) in Menu)
            {
                var r = new Rect(10, y, 126, 34);
                if (repaint) UiInput.Block(r);
                if (Ui.Btn(r, label, root.OpenPanel == panel))
                {
                    root.Open(root.OpenPanel == panel ? Panel.None : panel);
                    if (panel == Panel.Build && root.OpenPanel != Panel.Build) root.SetBuildMode(null);
                }
                y += 38;
            }
            var or = new Rect(10, y, 126, 34);
            if (repaint) UiInput.Block(or);
            if (Ui.Btn(or, "지도 표시", root.Overlay != OverlayMode.None)) showOverlay = !showOverlay;
            y += 38;
            if (!showOverlay) return;
            var box = new Rect(10, y, 126, Overlays.Length * 28 + 34);
            PanelBox(box);
            float oy = y + 6;
            foreach (var (mode, label) in Overlays)
            {
                if (Ui.Btn(new Rect(16, oy, 114, 24), label, root.Overlay == mode)) root.Overlay = mode;
                oy += 28;
            }
            if (root.Overlay != OverlayMode.None && root.Overlay != OverlayMode.Zones)
            {
                GUI.Label(new Rect(16, oy, 30, 16), "낮음", Ui.Muted);
                for (int i = 0; i < 40; i++) Ui.Fill(new Rect(46 + i * 1.2f, oy + 4, 1.3f, 8), Eum.Render.CityView.Heat(i / 39f));
                GUI.Label(new Rect(98, oy, 30, 16), "높음", Ui.Muted);
            }
        }

        // ───────────── 건설 메뉴 ─────────────
        Tenure buildTenure = Tenure.Lease;

        void BuildDrawer()
        {
            var s = root.State;
            var me = StateUtil.Player(s);
            var r = new Rect(146, 60, 380, H - 240);
            PanelBox(r);
            GUILayout.BeginArea(new Rect(r.x + 10, r.y + 8, r.width - 20, r.height - 16));
            GUILayout.BeginHorizontal();
            GUILayout.Label("건설", Ui.Header);
            if (GUILayout.Button("✕", Ui.Link, GUILayout.Width(20))) { root.SetBuildMode(null); root.Open(Panel.None); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (Ui.Btn("부지 임차", buildTenure == Tenure.Lease)) buildTenure = Tenure.Lease;
            if (Ui.Btn("부지 매입", buildTenure == Tenure.Own)) buildTenure = Tenure.Own;
            GUILayout.EndHorizontal();
            if (root.Build != null) root.Build.Tenure = buildTenure;
            GUILayout.Label(buildTenure == Tenure.Lease
                ? $"임차: 초기 비용은 건설비만. 매달 땅값의 {Balance.MonthlyLeaseRate * 100:0.0}%를 임대료로 냅니다(중심가일수록 비쌈)."
                : "매입: 땅값을 한 번에 지불(토지 자산으로 남고 감가상각 없음). 임대료가 없지만 현금이 크게 묶입니다.", Ui.Muted);
            var sv = GUILayout.BeginScrollView(Scroll("build"));
            scrolls["build"] = sv;
            foreach (var t in Buildings.Buildable)
            {
                var d = Buildings.Get(t);
                bool on = root.Build != null && root.Build.Type == t;
                string zones = string.Join("/", d.Zones.Select(z => CityGen.ZoneLabel[(int)z]));
                string cost = me.Cash >= d.ConstructionCost ? Ui.Won(d.ConstructionCost) : Ui.Col(Ui.Won(d.ConstructionCost), Ui.Neg);
                string text = $"<b>{d.Name}</b>  <size=11>{d.W}×{d.H}칸 · {zones}</size>\n<size=11>{d.Description}</size>\n<size=11>건설비 {cost} · {d.ConstructionDays}일 · 유지비 하루 {d.MaintenancePerDay:#,0}원{(d.Workers > 0 ? $" · 인력 {d.Workers}명" : "")}</size>";
                var style = new GUIStyle(on ? Ui.ButtonOn : Ui.Button) { alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true };
                if (GUILayout.Button(text, style)) root.SetBuildMode(on ? null : new BuildMode { Type = t, Tenure = buildTenure });
            }
            GUILayout.EndScrollView();
            if (root.Build != null) GUILayout.Label(Ui.Col("지도에서 위치를 고르세요. 초록색이면 건설 가능, 빨간색이면 이유가 표시됩니다.", Ui.Warn), Ui.Small);
            GUILayout.EndArea();
        }

        // ───────────── 하단 소식 ─────────────
        void BottomBar()
        {
            var s = root.State;
            var r = new Rect(146, H - 160, W - 146 - 410, 150);
            PanelBox(r);
            string[] tabs = { "전체", "경고", "계약·건설", "경쟁사 뉴스" };
            for (int i = 0; i < tabs.Length; i++)
                if (Ui.Btn(new Rect(r.x + 8 + i * 92, r.y + 6, 88, 22), tabs[i], newsFilter == i)) newsFilter = i;
            var items = new List<NewsItem>();
            for (int i = s.News.Count - 1; i >= 0 && items.Count < 40; i--)
            {
                var n = s.News[i];
                bool ok = newsFilter == 0 || (newsFilter == 1 && n.Kind == NewsKind.Warning) || (newsFilter == 2 && (n.Kind == NewsKind.Contract || n.Kind == NewsKind.Construction)) || (newsFilter == 3 && n.Kind == NewsKind.Competitor);
                if (ok) items.Add(n);
            }
            GUILayout.BeginArea(new Rect(r.x + 8, r.y + 32, r.width - 16, r.height - 38));
            var sv = GUILayout.BeginScrollView(Scroll("news"));
            scrolls["news"] = sv;
            if (items.Count == 0) GUILayout.Label("소식이 없습니다", Ui.Muted);
            foreach (var n in items)
            {
                Color c = n.Kind == NewsKind.Warning ? Ui.Hex("#ffcf80") : n.Kind == NewsKind.Competitor ? Ui.Hex("#d9c7ff") : n.Kind == NewsKind.Finance ? Ui.Hex("#9fe0b8") : Ui.Text;
                string who = "";
                if (n.CompanyId != null && n.CompanyId != "player")
                {
                    var comp = s.Companies.Find(q => q.Id == n.CompanyId);
                    if (comp != null) who = Ui.Col("■ ", Ui.Hex(comp.Color));
                }
                GUILayout.BeginHorizontal();
                GUILayout.Label(Calendar.Date(n.Day), Ui.Muted, GUILayout.Width(118));
                GUILayout.Label(who + Ui.Col(n.Text, c), new GUIStyle(Ui.Small) { wordWrap = false, clipping = TextClipping.Clip });
                if (n.Nav != null && GUILayout.Button("이동 ›", Ui.Link, GUILayout.Width(46))) root.Navigate(n.Nav);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // ───────────── 지도 위 이름표(지역·외부 업체) ─────────────
        void WorldLabels()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var s = root.State;
            var style = new GUIStyle(Ui.Small) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            void Tag(Vector3 world, string text, Color bg)
            {
                var sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0) return;
                var p = new Vector2(sp.x / UiInput.Scale, (Screen.height - sp.y) / UiInput.Scale);
                var size = style.CalcSize(new GUIContent(text));
                var rr = new Rect(p.x - size.x / 2 - 6, p.y - 10, size.x + 12, 20);
                Ui.Fill(rr, bg);
                GUI.Label(rr, text, style);
            }
            foreach (var d in s.Districts) Tag(new Vector3((float)d.Cx, 3.8f, (float)d.Cy), d.Name, new Color(0.1f, 0.14f, 0.2f, 0.55f));
            foreach (var e in s.Externals)
                Tag(new Vector3((float)e.X, 1.8f, (float)e.Y), $"{(e.Role == ExternalRole.Seller ? "공급" : "매입")}·{e.Name}", e.Role == ExternalRole.Seller ? new Color(0.18f, 0.62f, 0.36f, 0.85f) : new Color(0.75f, 0.42f, 0.11f, 0.85f));
        }

        // ───────────── 튜토리얼·알림·툴팁·게임 종료 ─────────────
        bool tutorialHidden;

        void TutorialBox()
        {
            var t = root.State.Tutorial;
            var step = Sim.TutorialSteps[t.Step];
            if (tutorialHidden)
            {
                var br = new Rect(W / 2 - 100, 58, 200, 28);
                if (repaint) UiInput.Block(br);
                if (Ui.Btn(br, $"튜토리얼 보기 ({t.Step + 1}/{Sim.TutorialSteps.Length})")) tutorialHidden = false;
                return;
            }
            var r = new Rect(W / 2 - 250, 58, 500, 150);
            Ui.Fill(r, new Color(0.09f, 0.16f, 0.27f, 0.96f));
            Ui.Fill(new Rect(r.x, r.y, r.width, 2), Ui.Accent);
            if (repaint) UiInput.Block(r);
            GUILayout.BeginArea(new Rect(r.x + 12, r.y + 8, r.width - 24, r.height - 14));
            GUILayout.BeginHorizontal();
            GUILayout.Label(Ui.Col($"튜토리얼 {t.Step + 1}/{Sim.TutorialSteps.Length}", Ui.Hex("#9cc3ff")), Ui.Small);
            if (GUILayout.Button("접기", Ui.Link, GUILayout.Width(34))) tutorialHidden = true;
            GUILayout.EndHorizontal();
            GUILayout.Label(step.title, Ui.Header);
            GUILayout.Label(step.text, Ui.Label);
            GUILayout.EndArea();
            float seg = (r.width - 24) / Sim.TutorialSteps.Length;
            for (int i = 0; i < Sim.TutorialSteps.Length; i++)
                Ui.Fill(new Rect(r.x + 12 + i * seg, r.yMax - 10, seg - 4, 5), i < t.Step ? Ui.Pos : i == t.Step ? Ui.Accent : Ui.Line);
        }

        void Toasts()
        {
            float y = 60;
            foreach (var t in root.Toasts.ToArray())
            {
                var c = t.Kind == 2 ? Ui.Hex("#4b2420") : t.Kind == 1 ? Ui.Hex("#1d4030") : Ui.Hex("#22324a");
                var size = Ui.Toast.CalcHeight(new GUIContent(t.Text), 360);
                var r = new Rect(W - 410 - 380, y, 370, size + 14);
                Ui.Fill(r, c);
                GUI.Label(new Rect(r.x + 8, r.y + 7, 354, size), t.Text, Ui.Label);
                y += r.height + 6;
            }
        }

        void HoverTip()
        {
            var h = root.Hover;
            if (h == null || root.Build == null) return;
            var mp = Event.current.mousePosition;
            var lines = new List<string> { h.Ok ? Ui.Col("<b>건설 가능</b>", Ui.Pos) : Ui.Col("<b>건설 불가</b>", Ui.Neg) };
            foreach (var reason in h.Reasons) lines.Add(Ui.Col("· " + reason, Ui.Neg));
            lines.Add($"필요 자금: <b>{Ui.Won(h.Cost)}</b>");
            lines.Add(Ui.Col($"땅값 {Ui.Won(h.LandCost)} · 임대 시 월 {Ui.Won(h.LeasePerDay * 30)}", Ui.MutedC));
            lines.Add(Ui.Col("클릭하여 건설 · Esc 취소", Ui.MutedC));
            string text = string.Join("\n", lines);
            float hgt = Ui.Tip.CalcHeight(new GUIContent(text), 300);
            GUI.Box(new Rect(mp.x + 18, mp.y + 18, 300, hgt + 4), text, Ui.Tip);
        }

        bool gameOverClosed;

        void GameOverBox()
        {
            var g = root.State.GameOver;
            if (gameOverClosed) return;
            var r = new Rect(W / 2 - 220, H / 2 - 110, 440, 200);
            Ui.Fill(new Rect(0, 50, W, H - 50), new Color(0, 0, 0, 0.55f));
            if (repaint) UiInput.Block(new Rect(0, 50, W, H - 50));
            PanelBox(r);
            GUILayout.BeginArea(new Rect(r.x + 16, r.y + 14, r.width - 32, r.height - 24));
            GUILayout.Label(g.Won ? "🏆 목표 달성!" : "파산", Ui.Title);
            GUILayout.Label(g.Reason, Ui.Label);
            GUILayout.Label(Calendar.Date(g.Day), Ui.Muted);
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (g.Won && Ui.Btn("계속 경영하기", true)) gameOverClosed = true;
            if (!g.Won && Ui.Btn("닫고 재무 기록 보기")) { gameOverClosed = true; root.Open(Panel.Finance); }
            if (Ui.Btn("시작 화면으로")) { gameOverClosed = false; root.Quit(); }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        // ───────────── 큰 화면(회사·시장·공급망·재무·연구·경쟁사·저장) ─────────────
        static readonly Dictionary<Panel, string> PanelTitles = new Dictionary<Panel, string>
        {
            { Panel.Company, "회사 요약" }, { Panel.Market, "시장 조사 · 상품별 수요·가격·점유율" }, { Panel.Supply, "공급 계약과 배송 현황" },
            { Panel.Finance, "재무: 손익계산서 · 현금흐름 · 대출" }, { Panel.Research, "연구개발 · 마케팅" }, { Panel.Competitors, "경쟁사 현황" },
            { Panel.System, "저장 · 불러오기 · 환경설정" },
        };

        void PanelHost()
        {
            Ui.Fill(new Rect(0, 50, W, H - 50), new Color(0, 0, 0, 0.45f));
            if (repaint) UiInput.Block(new Rect(0, 50, W, H - 50));
            float pw = Mathf.Min(W - 40, 1240), ph = Mathf.Min(H - 80, 860);
            var r = new Rect(W / 2 - pw / 2, 64, pw, ph);
            PanelBox(r);
            GUI.Label(new Rect(r.x + 16, r.y + 10, r.width - 80, 26), PanelTitles.TryGetValue(root.OpenPanel, out var t) ? t : "", Ui.Title);
            if (GUI.Button(new Rect(r.xMax - 40, r.y + 8, 30, 28), "✕", Ui.Button)) { root.Open(Panel.None); return; }
            var inner = new Rect(r.x + 16, r.y + 44, r.width - 32, r.height - 56);
            switch (root.OpenPanel)
            {
                case Panel.Company: CompanyPanel(inner); break;
                case Panel.Market: MarketPanel(inner); break;
                case Panel.Supply: SupplyPanel(inner); break;
                case Panel.Finance: FinancePanel(inner); break;
                case Panel.Research: ResearchPanel(inner); break;
                case Panel.Competitors: CompetitorPanel(inner); break;
                case Panel.System: SystemPanel(inner); break;
            }
        }
    }
}
