// IMGUI 공통: 한글 글꼴·어두운 테마 스킨, 화면 배율, 입력 차단 영역, 위젯(표·차트·막대)
using System.Collections.Generic;
using Eum.Engine;
using UnityEngine;

namespace Eum.UI
{
    /// <summary>UI가 덮은 영역 위에서는 지도 입력(드래그·클릭·휠)을 막습니다.</summary>
    public static class UiInput
    {
        static readonly List<Rect> rects = new List<Rect>();
        static readonly List<Rect> building = new List<Rect>();
        public static float Scale = 1;

        public static void BeginFrame() => building.Clear();
        public static void Block(Rect r) => building.Add(r);
        public static void EndFrame()
        {
            rects.Clear();
            rects.AddRange(building);
        }

        /// <summary>Input.mousePosition(왼쪽 아래 원점, 픽셀) 기준</summary>
        public static bool IsOverUi(Vector3 mouse)
        {
            var p = new Vector2(mouse.x / Scale, (Screen.height - mouse.y) / Scale);
            foreach (var r in rects) if (r.Contains(p)) return true;
            return false;
        }
    }

    public static class Ui
    {
        public static GUIStyle Panel, Header, Title, Label, Small, Muted, Button, ButtonOn, Link, Field, Tip, Cell, CellRight, CellHead, Toast;
        public static Font Font;
        static readonly Dictionary<Color, Texture2D> texCache = new Dictionary<Color, Texture2D>();
        static bool ready;

        public static readonly Color Bg = Hex("#121820"), PanelBg = new Color(0.08f, 0.106f, 0.145f, 0.95f), Panel2 = Hex("#1b2431"), Line = Hex("#2c3a4d");
        public static readonly Color Text = Hex("#e6ebf2"), MutedC = Hex("#8d9bb0"), Accent = Hex("#3d8bfd"), Pos = Hex("#3ccf7a"), Neg = Hex("#ff6b5f"), Warn = Hex("#f2b33d");

        public static Color Hex(string h) => ColorUtility.TryParseHtmlString(h, out var c) ? c : Color.magenta;

        public static Texture2D Tex(Color c)
        {
            if (texCache.TryGetValue(c, out var t) && t) return t;
            t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            texCache[c] = t;
            return t;
        }

        public static void Init()
        {
            if (ready) return;
            ready = true;
            Font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Arial Unicode MS", "Arial" }, 14);
            GUIStyle S(GUIStyle baseStyle, int size, Color color, FontStyle fs = FontStyle.Normal)
            {
                var s = new GUIStyle(baseStyle) { font = Font, fontSize = size, fontStyle = fs, richText = true, wordWrap = true };
                s.normal.textColor = color;
                s.hover.textColor = color;
                return s;
            }
            Label = S(GUI.skin.label, 13, Text);
            Small = S(GUI.skin.label, 11, Text);
            Muted = S(GUI.skin.label, 11, MutedC);
            Header = S(GUI.skin.label, 14, Text, FontStyle.Bold);
            Title = S(GUI.skin.label, 17, Text, FontStyle.Bold);
            Panel = new GUIStyle(GUI.skin.box) { padding = new RectOffset(10, 10, 8, 8) };
            Panel.normal.background = Tex(PanelBg);
            Button = S(GUI.skin.button, 13, Text);
            Button.wordWrap = false;
            Button.normal.background = Tex(Hex("#263244"));
            Button.hover.background = Tex(Hex("#30405a"));
            Button.active.background = Tex(Hex("#3a5578"));
            Button.padding = new RectOffset(8, 8, 5, 5);
            Button.alignment = TextAnchor.MiddleCenter;
            ButtonOn = new GUIStyle(Button);
            ButtonOn.normal.background = ButtonOn.hover.background = Tex(Accent);
            ButtonOn.normal.textColor = ButtonOn.hover.textColor = Color.white;
            Link = S(GUI.skin.label, 12, Hex("#7fb4ff"));
            Link.wordWrap = false;
            Field = S(GUI.skin.textField, 13, Text);
            Field.wordWrap = false;
            Field.richText = false;
            Field.normal.background = Field.focused.background = Field.hover.background = Tex(Hex("#0f151d"));
            Field.focused.textColor = Text;
            Tip = new GUIStyle(Panel) { font = Font, fontSize = 12, richText = true, wordWrap = true };
            Tip.normal.background = Tex(new Color(0.07f, 0.1f, 0.15f, 0.96f));
            Tip.normal.textColor = Text;
            Cell = S(GUI.skin.label, 12, Text);
            Cell.wordWrap = false;
            Cell.clipping = TextClipping.Clip;
            CellRight = new GUIStyle(Cell) { alignment = TextAnchor.MiddleRight };
            CellHead = new GUIStyle(Cell);
            CellHead.normal.textColor = MutedC;
            Toast = new GUIStyle(Tip) { fontSize = 13 };
        }

        public static string Won(long x) => Money.Won(x);
        public static string Col(string text, Color c) => $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{text}</color>";
        public static string Signed(long x) => x > 0 ? Col(Money.Won(x), Pos) : x < 0 ? Col(Money.Won(x), Neg) : Money.Won(x);
        public static string Pct(double x, int digits = 1) => (x * 100).ToString(digits == 0 ? "0" : "0." + new string('0', digits)) + "%";

        public static void Fill(Rect r, Color c) => GUI.DrawTexture(r, Tex(c));

        public static bool Btn(string text, bool on = false, params GUILayoutOption[] opts) => GUILayout.Button(text, on ? ButtonOn : Button, opts);
        public static bool Btn(Rect r, string text, bool on = false) => GUI.Button(r, text, on ? ButtonOn : Button);

        public static void Kv(string key, string value, float keyWidth = 150)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(key, Muted, GUILayout.Width(keyWidth));
            GUILayout.Label(value, Label);
            GUILayout.EndHorizontal();
        }

        /// <summary>간단한 표: 첫 열은 왼쪽, 나머지는 오른쪽 정렬</summary>
        public static void TableRow(float[] widths, IList<string> cells, bool head = false)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < cells.Count; i++)
                GUILayout.Label(cells[i], head ? CellHead : i == 0 ? Cell : CellRight, GUILayout.Width(widths[System.Math.Min(i, widths.Length - 1)]));
            GUILayout.EndHorizontal();
        }

        public static void Bar(Rect r, float frac, Color c)
        {
            Fill(r, Hex("#0f151d"));
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(frac), r.height), c);
        }

        static void Dot(Vector2 p, Color c, float s)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(p.x - s / 2, p.y - s / 2, s, s), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        /// <summary>선 그리기: 작은 사각형을 촘촘히 찍어 표현(GUI 배율과 무관하게 안정적)</summary>
        public static void LineSeg(Vector2 a, Vector2 b, Color c, float w = 2)
        {
            float len = (b - a).magnitude;
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / 1.2f));
            for (int i = 0; i <= steps; i++) Dot(Vector2.Lerp(a, b, (float)i / steps), c, w);
        }

        public sealed class Series
        {
            public string Name;
            public Color Color;
            public double[] Values;
        }

        /// <summary>선 그래프(실제 시뮬레이션 기록만 받음)</summary>
        public static void LineChart(Rect r, IList<Series> series, IList<string> labels, bool money = true)
        {
            Fill(r, Panel2);
            double min = 0, max = 0;
            int n = 0;
            foreach (var s in series)
            {
                n = Mathf.Max(n, s.Values.Length);
                foreach (var v in s.Values) { min = System.Math.Min(min, v); max = System.Math.Max(max, v); }
            }
            if (n == 0) { GUI.Label(r, "  아직 데이터가 없습니다", Muted); return; }
            if (max == min) max = min + 1;
            float l = r.x + 78, rr = r.xMax - 16, t = r.y + 22, b = r.yMax - 20;
            float X(int i) => n <= 1 ? l : l + (rr - l) * i / (n - 1);
            float Y(double v) => (float)(t + (1 - (v - min) / (max - min)) * (b - t));
            foreach (var tick in new[] { min, (min + max) / 2, max })
            {
                Fill(new Rect(l, Y(tick), rr - l, 1), Line);
                GUI.Label(new Rect(r.x + 2, Y(tick) - 9, 74, 18), money ? Money.Won((long)tick) : ((long)tick).ToString("#,0"), new GUIStyle(Muted) { alignment = TextAnchor.MiddleRight, wordWrap = false });
            }
            if (min < 0) Fill(new Rect(l, Y(0), rr - l, 1), MutedC);
            int every = Mathf.Max(1, Mathf.CeilToInt(n / 12f));
            for (int i = 0; i < labels.Count && i < n; i += every)
                GUI.Label(new Rect(X(i) - 30, b + 2, 60, 18), labels[i], new GUIStyle(Muted) { alignment = TextAnchor.UpperCenter, wordWrap = false });
            float lx = l;
            foreach (var s in series)
            {
                Fill(new Rect(lx, r.y + 6, 10, 10), s.Color);
                GUI.Label(new Rect(lx + 13, r.y + 2, 120, 18), s.Name, Muted);
                lx += 20 + Muted.CalcSize(new GUIContent(s.Name)).x;
                for (int i = 1; i < s.Values.Length; i++) LineSeg(new Vector2(X(i - 1), Y(s.Values[i - 1])), new Vector2(X(i), Y(s.Values[i])), s.Color);
                for (int i = 0; i < s.Values.Length; i++) Dot(new Vector2(X(i), Y(s.Values[i])), s.Color, 5);
            }
        }

        /// <summary>점유율 막대</summary>
        public static void ShareBar(Rect r, IList<(string name, Color color, double value)> parts)
        {
            double total = 0;
            foreach (var p in parts) total += p.value;
            if (total <= 0) { Fill(r, Panel2); GUI.Label(r, "  판매 기록 없음", Muted); return; }
            float x = r.x;
            foreach (var p in parts)
            {
                if (p.value <= 0) continue;
                float w = (float)(r.width * p.value / total);
                Fill(new Rect(x, r.y, w, r.height), p.color);
                if (p.value / total > 0.09) GUI.Label(new Rect(x, r.y, w, r.height), $"{p.name} {p.value / total * 100:0}%", new GUIStyle(Small) { alignment = TextAnchor.MiddleCenter, wordWrap = false });
                x += w;
            }
        }
    }
}
