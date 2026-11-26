// 3D 도시. 경제 상태를 읽기만 하며, 장식(차량·나무·주택)은 렌더러 전용 난수로 만들어 경제 계산에 영향을 주지 않습니다.
// 실제 배송 트럭은 state.Shipments(출하일·도착일)에서 위치를 계산하고, 장식 차량은 실제 시간으로만 움직입니다.
using System.Collections.Generic;
using Eum.Engine;
using Eum.Game;
using UnityEngine;

namespace Eum.Render
{
    public sealed class CityView : MonoBehaviour
    {
        const int Px = 8; // 지면 텍스처: 칸당 픽셀
        static readonly Color[] ZoneColors = { Mats.Hex("#4a4d52"), Mats.Hex("#d9d3c7"), Mats.Hex("#a9c98f"), Mats.Hex("#b9b4a6"), Mats.Hex("#c7c48a") };
        static readonly Dictionary<BuildingType, float> Height = new Dictionary<BuildingType, float>
        {
            { BuildingType.Store, 1.2f }, { BuildingType.Warehouse, 1.6f }, { BuildingType.Mill, 2.5f }, { BuildingType.Bakery, 1.5f },
            { BuildingType.Spinning, 1.5f }, { BuildingType.Sewing, 1.8f }, { BuildingType.WheatFarm, 0.9f }, { BuildingType.CottonFarm, 0.9f }, { BuildingType.Hq, 3.6f },
        };

        sealed class BuildingView { public GameObject Go; public string Key; public Transform Marker; }

        GameRoot root;
        Transform world, decorRoot, buildingsRoot, trucksRoot, carsRoot;
        Texture2D groundTex;
        Color[] basePixels;
        int worldVersion = -1, version = -1;
        OverlayMode overlay = (OverlayMode)(-1);
        int overlayHubs = -1;
        string occupiedKey = "";
        readonly Dictionary<int, BuildingView> views = new Dictionary<int, BuildingView>();
        readonly Dictionary<int, GameObject> trucks = new Dictionary<int, GameObject>();
        readonly List<(Transform t, bool horizontal, float line, int dir, float speed, float offset)> cars = new List<(Transform, bool, float, int, float, float)>();
        GameObject ghost, selection;
        Light sun;

        public static float BuildingHeight(BuildingType t) => Height[t];

        void Start()
        {
            root = GameRoot.I;
            sun = FindSun();
        }

        static Light FindSun()
        {
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) return l;
            return null;
        }

        void Update()
        {
            var s = root.State;
            if (root.WorldVersion != worldVersion)
            {
                worldVersion = root.WorldVersion;
                Rebuild(s);
            }
            if (s == null) return;
            if (sun) sun.shadows = root.Settings.Shadows ? LightShadows.Soft : LightShadows.None;
            if (cars.Count != root.Settings.DecorCars) BuildCars(s);
            if (root.Version != version)
            {
                version = root.Version;
                SyncBuildings(s);
                UpdateDecorOcclusion(s);
            }
            // 물류 접근성은 자사 물류센터·공장이 늘거나 줄 때만 다시 계산
            int hubs = root.Overlay == OverlayMode.Logistics ? s.Buildings.FindAll(b => b.Owner == "player" && (b.Type == BuildingType.Warehouse || b.Def.Recipe != null)).Count : -1;
            if (root.Overlay != overlay || hubs != overlayHubs) { overlayHubs = hubs; PaintGround(s, root.Overlay); }
            SyncTrucks(s);
            AnimateCars();
            UpdateSelection(s);
        }

        // ───────────── 정적 도시 ─────────────
        void Rebuild(GameState s)
        {
            if (world) Destroy(world.gameObject);
            views.Clear();
            trucks.Clear();
            cars.Clear();
            occupiedKey = "";
            overlay = (OverlayMode)(-1);
            if (s == null) return;
            world = new GameObject("World").transform;
            world.SetParent(transform, false);
            buildingsRoot = new GameObject("Buildings").transform; buildingsRoot.SetParent(world, false);
            trucksRoot = new GameObject("Trucks").transform; trucksRoot.SetParent(world, false);
            carsRoot = new GameObject("DecorCars").transform; carsRoot.SetParent(world, false);

            int n = s.Map.Size;
            // 지도 밖 들판
            MeshKit.Box(world, 400, 0.1f, 400, Mats.Lit("#93a77a"), n / 2f, -0.16f, n / 2f).GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // 지도 지면: 구역·도로·차선을 그린 텍스처
            groundTex = new Texture2D(n * Px, n * Px, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, anisoLevel = 4 };
            basePixels = BuildGroundPixels(s);
            var ground = MeshKit.Part(world, GroundMesh(n), Mats.Textured(groundTex), Vector3.zero, Vector3.one, 0, false);
            ground.name = "Ground";
            PaintGround(s, OverlayMode.None);
            BuildDecor(s);
            BuildExternals(s);
            ghost = MeshKit.Box(world, 1, 1, 1, Mats.Ghost());
            ghost.name = "Ghost";
            ghost.SetActive(false);
            selection = BuildSelection();
            BuildCars(s);
            var hq = s.Buildings.Find(b => b.Owner == "player" && b.Type == BuildingType.Hq);
            if (hq != null) CameraRig.I?.Focus(hq.X + 1, hq.Y + 1);
        }

        static Mesh GroundMesh(int n)
        {
            var m = new Mesh();
            m.vertices = new[] { new Vector3(0, 0, 0), new Vector3(0, 0, n), new Vector3(n, 0, n), new Vector3(n, 0, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            return m;
        }

        Color[] BuildGroundPixels(GameState s)
        {
            int n = s.Map.Size, w = n * Px;
            var px = new Color[w * w];
            var rnd = Rng.Local(s.Seed ^ 0x6a0d);
            var dash = new Color(0.94f, 0.94f, 0.9f);
            for (int ty = 0; ty < n; ty++)
                for (int tx = 0; tx < n; tx++)
                {
                    int code = s.Map.Tiles[ty * n + tx];
                    Color c = ZoneColors[code];
                    if (code != 0) c *= 0.97f + (float)rnd() * 0.06f;
                    c.a = 1;
                    for (int y = 0; y < Px; y++)
                        for (int x = 0; x < Px; x++)
                        {
                            Color p = c;
                            if (code == 0)
                            {
                                bool hRoad = CityGen.IsRoadIndex(ty), vRoad = CityGen.IsRoadIndex(tx);
                                // 차선 점선: 교차로가 아닌 도로 칸 가운데
                                if (hRoad && !vRoad && (y == Px / 2 || y == Px / 2 - 1) && x >= 1 && x <= Px - 3) p = dash;
                                if (vRoad && !hRoad && (x == Px / 2 || x == Px / 2 - 1) && y >= 1 && y <= Px - 3) p = dash;
                            }
                            else if (x == 0 || y == 0) p *= 0.93f; // 필지 경계
                            px[(ty * Px + y) * w + tx * Px + x] = p;
                        }
                }
            return px;
        }

        /// <summary>지면 텍스처에 지도 표시(수요·지가·물류·용도)를 섞어 칠함</summary>
        void PaintGround(GameState s, OverlayMode mode)
        {
            overlay = mode;
            if (groundTex == null) return;
            int n = s.Map.Size, w = n * Px;
            if (mode == OverlayMode.None)
            {
                groundTex.SetPixels(basePixels);
                groundTex.Apply(true);
                return;
            }
            var vals = new double[n * n];
            var sellers = s.Externals.FindAll(e => e.Role == ExternalRole.Seller);
            var hubs = s.Buildings.FindAll(b => b.Owner == "player" && (b.Type == BuildingType.Warehouse || b.Def.Recipe != null));
            double min = double.MaxValue, max = double.MinValue;
            for (int i = 0; i < n * n; i++)
            {
                double x = i % n + 0.5, y = i / n + 0.5;
                switch (mode)
                {
                    case OverlayMode.DemandBread: vals[i] = Demand.CatchmentAt(s, ProductId.Bread, x, y); break;
                    case OverlayMode.DemandClothing: vals[i] = Demand.CatchmentAt(s, ProductId.Clothing, x, y); break;
                    case OverlayMode.LandPrice: vals[i] = s.Map.LandPrice[i]; break;
                    case OverlayMode.Zones: vals[i] = s.Map.Tiles[i]; break;
                    case OverlayMode.Logistics:
                        double best = double.MaxValue;
                        foreach (var e in sellers) best = System.Math.Min(best, System.Math.Abs(e.X - x) + System.Math.Abs(e.Y - y));
                        foreach (var h in hubs) best = System.Math.Min(best, System.Math.Abs(h.X + h.W / 2.0 - x) + System.Math.Abs(h.Y + h.H / 2.0 - y));
                        vals[i] = -best; // 가까울수록 높음
                        break;
                }
                if (s.Map.Tiles[i] != 0) { min = System.Math.Min(min, vals[i]); max = System.Math.Max(max, vals[i]); }
            }
            var zoneTint = new[] { Color.black, Mats.Hex("#f2994a"), Mats.Hex("#27ae60"), Mats.Hex("#828282"), Mats.Hex("#e2c044") };
            var px = (Color[])basePixels.Clone();
            for (int ty = 0; ty < n; ty++)
                for (int tx = 0; tx < n; tx++)
                {
                    int i = ty * n + tx;
                    if (s.Map.Tiles[i] == 0) continue;
                    Color tint = mode == OverlayMode.Zones ? zoneTint[s.Map.Tiles[i]] : Heat((float)((vals[i] - min) / System.Math.Max(1e-9, max - min)));
                    for (int y = 0; y < Px; y++)
                        for (int x = 0; x < Px; x++)
                        {
                            int k = (ty * Px + y) * w + tx * Px + x;
                            px[k] = Color.Lerp(px[k], tint, 0.68f);
                        }
                }
            groundTex.SetPixels(px);
            groundTex.Apply(true);
        }

        public static Color Heat(float v)
        {
            Color[] stops = { new Color32(49, 54, 149, 255), new Color32(69, 160, 220, 255), new Color32(120, 200, 120, 255), new Color32(250, 220, 80, 255), new Color32(215, 48, 39, 255) };
            float x = Mathf.Clamp(v, 0, 0.9999f) * (stops.Length - 1);
            int i = Mathf.FloorToInt(x);
            return Color.Lerp(stops[i], stops[i + 1], x - i);
        }

        // 장식은 칸 단위로 기록해 두었다가, 회사 건물이 들어선 칸을 빼고 다시 합칩니다.
        sealed class DecorItem { public int Tile; public Mesh Mesh; public Material Mat; public Matrix4x4 M; public bool Shadow = true; }
        readonly List<DecorItem> decor = new List<DecorItem>();

        void BuildDecor(GameState s)
        {
            decor.Clear();
            int n = s.Map.Size;
            var rnd = Rng.Local(s.Seed ^ 0xdec0);
            var roofMat = Mats.Lit("#9c5a46");
            var trunkMat = Mats.Lit("#6b4a2f");
            var leafMat = Mats.Lit("#3f7d3a");
            var stripeMat = Mats.Lit("#f5f5f5");
            var tankMat = Mats.Lit("#c9c9c2");
            var lampMat = Mats.Lit("#3a3f47");
            var bulbMat = Mats.Glow(Mats.Hex("#fff3c0"));
            var houseMats = new[] { Mats.Lit("#efe4d4"), Mats.Lit("#e8dcc6"), Mats.Lit("#f3ede2"), Mats.Lit("#ddd3c4") };
            void Add(int tile, Mesh mesh, Material mat, Vector3 pos, Vector3 scale, float rotY = 0, bool shadow = true) =>
                decor.Add(new DecorItem { Tile = tile, Mesh = mesh, Mat = mat, M = Matrix4x4.TRS(pos, Quaternion.Euler(0, rotY, 0), scale), Shadow = shadow });
            float center = n / 2f;
            for (int i = 0; i < n * n; i++)
            {
                int x = i % n, y = i / n, code = s.Map.Tiles[i];
                double r = rnd();
                if (code == 2 && r < 0.62)
                {
                    bool tall = Mathf.Abs(x - center) + Mathf.Abs(y - center) < 22 && rnd() < 0.3;
                    float h = tall ? 1.4f + (float)rnd() * 1.6f : 0.45f + (float)rnd() * 0.25f;
                    float sz = tall ? 0.7f : 0.55f + (float)rnd() * 0.15f;
                    Add(i, MeshKit.Cube, houseMats[(int)(rnd() * houseMats.Length)], new Vector3(x + 0.5f, h / 2, y + 0.5f), new Vector3(sz, h, sz));
                    if (!tall) Add(i, MeshKit.Roof, roofMat, new Vector3(x + 0.5f, h, y + 0.5f), new Vector3(sz * 1.1f, 0.3f, sz * 1.05f), rnd() < 0.5 ? 0 : 90);
                }
                else if ((code == 2 || code == 1) && r < 0.85 || code == 4 && r < 0.12)
                {
                    float tx = x + 0.2f + (float)rnd() * 0.6f, tz = y + 0.2f + (float)rnd() * 0.6f, k = 0.8f + (float)rnd() * 0.5f;
                    Add(i, MeshKit.Cylinder, trunkMat, new Vector3(tx, 0.15f * k, tz), new Vector3(0.08f * k, 0.15f * k, 0.08f * k));
                    Add(i, MeshKit.Cone, leafMat, new Vector3(tx, 0.25f * k, tz), new Vector3(0.45f * k, 0.6f * k, 0.45f * k));
                }
                else if (code == 1 && r < 0.95)
                {
                    for (int k = 0; k < 4; k++) Add(i, MeshKit.Cube, stripeMat, new Vector3(x + 0.2f + k * 0.2f, 0.005f, y + 0.5f), new Vector3(0.03f, 0.01f, 0.4f), 0, false);
                }
                else if (code == 3 && r < 0.25)
                {
                    Add(i, MeshKit.Cylinder, tankMat, new Vector3(x + 0.5f, 0.35f, y + 0.5f), new Vector3(0.5f, 0.35f, 0.5f));
                }
                if (code == 0 && CityGen.IsRoadIndex(x) && CityGen.IsRoadIndex(y))
                {
                    Add(-1, MeshKit.Cube, lampMat, new Vector3(x + 0.08f, 0.5f, y + 0.08f), new Vector3(0.05f, 1f, 0.05f));
                    Add(-1, MeshKit.Cube, bulbMat, new Vector3(x + 0.08f, 1.02f, y + 0.08f), new Vector3(0.14f, 0.08f, 0.14f), 0, false);
                }
            }
            occupiedKey = "";
            UpdateDecorOcclusion(s);
        }

        void UpdateDecorOcclusion(GameState s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var b in s.Buildings) sb.Append(b.Id).Append(':').Append(b.X).Append(',').Append(b.Y).Append('|');
            string key = sb.ToString();
            if (key == occupiedKey) return;
            occupiedKey = key;
            if (decorRoot) Destroy(decorRoot.gameObject);
            decorRoot = new GameObject("Decor").transform;
            decorRoot.SetParent(world, false);
            int n = s.Map.Size;
            var occ = new bool[n * n];
            foreach (var b in s.Buildings)
                for (int y = b.Y; y < b.Y + b.H; y++)
                    for (int x = b.X; x < b.X + b.W; x++) occ[y * n + x] = true;
            var shadowed = new MeshKit.Batcher();
            var flat = new MeshKit.Batcher();
            foreach (var d in decor)
            {
                if (d.Tile >= 0 && occ[d.Tile]) continue;
                (d.Shadow ? shadowed : flat).Add(d.Mesh, d.Mat, d.M);
            }
            shadowed.Build(decorRoot, "DecorBatch", true);
            flat.Build(decorRoot, "DecorFlat", false);
        }

        void BuildExternals(GameState s)
        {
            foreach (var e in s.Externals)
            {
                var go = new GameObject("External " + e.Name);
                go.transform.SetParent(world, false);
                go.transform.localPosition = new Vector3((float)e.X, 0, (float)e.Y);
                MeshKit.Box(go.transform, 2.6f, 0.1f, 2.6f, Mats.Lit("#8f8f8a"));
                MeshKit.Box(go.transform, 1.8f, 0.9f, 1.4f, Mats.Lit(e.Role == ExternalRole.Seller ? "#d6dccf" : "#e0d6c8"));
                MeshKit.Box(go.transform, 1.85f, 0.14f, 0.08f, Mats.Lit(e.Role == ExternalRole.Seller ? "#2e9e5b" : "#d9822b"), 0, 0.7f, 0.72f);
                var col = go.AddComponent<BoxCollider>();
                col.center = new Vector3(0, 0.6f, 0);
                col.size = new Vector3(2.6f, 1.2f, 2.6f);
                go.AddComponent<ExternalTag>().Id = e.Id;
            }
        }

        // ───────────── 장식 차량(경제와 무관) ─────────────
        void BuildCars(GameState s)
        {
            if (carsRoot) foreach (Transform c in carsRoot) Destroy(c.gameObject);
            cars.Clear();
            int count = root.Settings.DecorCars;
            var rnd = Rng.Local(s.Seed ^ 0xca75);
            var roads = new List<int>();
            for (int i = 0; i < s.Map.Size; i++) if (CityGen.IsRoadIndex(i)) roads.Add(i);
            string[] palette = { "#d64541", "#2f80ed", "#f2f2f2", "#333840", "#e3a21a", "#5aa469" };
            for (int i = 0; i < count; i++)
            {
                var go = MeshKit.Box(carsRoot, 0.34f, 0.16f, 0.18f, Mats.Lit(palette[i % palette.Length]), 0, 0.06f, 0);
                cars.Add((go.transform, rnd() < 0.5, roads[(int)(rnd() * roads.Count)], rnd() < 0.5 ? 1 : -1, 1.2f + (float)rnd() * 1.6f, (float)rnd() * 100));
            }
        }

        void AnimateCars()
        {
            float L = Balance.MapSize, t = Time.time;
            foreach (var c in cars)
            {
                float along = Mathf.Repeat(c.offset + t * c.speed * c.dir, L);
                float lane = c.dir > 0 ? 0.32f : 0.68f;
                if (c.horizontal)
                {
                    c.t.localPosition = new Vector3(along, 0.06f, c.line + lane);
                    c.t.localRotation = Quaternion.Euler(0, c.dir > 0 ? 0 : 180, 0);
                }
                else
                {
                    c.t.localPosition = new Vector3(c.line + lane, 0.06f, along);
                    c.t.localRotation = Quaternion.Euler(0, c.dir > 0 ? -90 : 90, 0);
                }
            }
        }

        // ───────────── 회사 건물 ─────────────
        static float Facing(GameState s, Building b)
        {
            bool Road(int x, int y) => s.Map.InBounds(x, y) && s.Map.Tiles[y * s.Map.Size + x] == 0;
            for (int x = b.X; x < b.X + b.W; x++) if (Road(x, b.Y + b.H)) return 0;
            for (int y = b.Y; y < b.Y + b.H; y++) if (Road(b.X + b.W, y)) return 90;
            for (int y = b.Y; y < b.Y + b.H; y++) if (Road(b.X - 1, y)) return -90;
            return 180;
        }

        void SyncBuildings(GameState s)
        {
            var seen = new HashSet<int>();
            foreach (var b in s.Buildings)
            {
                seen.Add(b.Id);
                var owner = StateUtil.GetCompany(s, b.Owner);
                float total = Mathf.Max(1, b.CompleteDay - b.StartDay);
                float progress = b.Status == BuildingStatus.Active ? 1 : Mathf.Clamp01((s.Day - b.StartDay) / total);
                string key = $"{b.Type}|{b.Status}|{Mathf.RoundToInt(progress * 10)}|{owner.Color}";
                if (views.TryGetValue(b.Id, out var v) && v.Key == key) continue;
                if (v != null) Destroy(v.Go);
                var go = new GameObject(b.Name);
                go.transform.SetParent(buildingsRoot, false);
                go.transform.localPosition = new Vector3(b.X + b.W / 2f, 0.01f, b.Y + b.H / 2f);
                var inner = new GameObject("model").transform;
                inner.SetParent(go.transform, false);
                inner.localRotation = Quaternion.Euler(0, Facing(s, b), 0);
                var color = Mats.Hex(owner.Color);
                if (b.Status == BuildingStatus.Active) BuildingModels.Build(inner, b.Type, b.W, b.H, color);
                else BuildingModels.Construction(inner, b.W, b.H, Height[b.Type], progress, color);
                var marker = MeshKit.Part(go.transform, MeshKit.Octa, Mats.Glow(color), new Vector3(0, Height[b.Type] + 0.7f, 0), Vector3.one * 0.6f, 0, false).transform;
                var col = go.AddComponent<BoxCollider>();
                col.center = new Vector3(0, Height[b.Type] / 2, 0);
                col.size = new Vector3(b.W - 0.1f, Height[b.Type], b.H - 0.1f);
                go.AddComponent<BuildingTag>().Id = b.Id;
                views[b.Id] = new BuildingView { Go = go, Key = key, Marker = marker };
            }
            var gone = new List<int>();
            foreach (var kv in views) if (!seen.Contains(kv.Key)) { Destroy(kv.Value.Go); gone.Add(kv.Key); }
            foreach (var id in gone) views.Remove(id);
        }

        // ───────────── 실제 배송 트럭 ─────────────
        static float RoadLine(double v)
        {
            int step = Balance.RoadEvery;
            int max = (Balance.MapSize - 2) / step * step;
            return Mathf.Clamp(Mathf.RoundToInt((float)v / step) * step, 0, max) + 0.5f;
        }

        static Vector3[] TruckPath((double x, double y) a, (double x, double y) b)
        {
            float rA = RoadLine(a.y), cB = RoadLine(b.x), rB = RoadLine(b.y);
            return new[]
            {
                new Vector3((float)a.x, 0.05f, (float)a.y), new Vector3((float)a.x, 0.05f, rA), new Vector3(cB, 0.05f, rA),
                new Vector3(cB, 0.05f, rB), new Vector3((float)b.x, 0.05f, rB), new Vector3((float)b.x, 0.05f, (float)b.y),
            };
        }

        void SyncTrucks(GameState s)
        {
            var seen = new HashSet<int>();
            double now = s.Day + root.Clock.Fraction;
            foreach (var sh in s.Shipments)
            {
                seen.Add(sh.Id);
                if (!trucks.TryGetValue(sh.Id, out var go))
                {
                    var owner = StateUtil.GetCompany(s, sh.Holder);
                    go = new GameObject("Truck " + sh.Id);
                    go.transform.SetParent(trucksRoot, false);
                    var companyMat = Mats.Lit(owner.Color);
                    MeshKit.Box(go.transform, 0.5f, 0.26f, 0.24f, Mats.Lit("#f5f5f5"), -0.06f, 0.06f, 0); // 짐칸
                    MeshKit.Box(go.transform, 0.18f, 0.2f, 0.22f, companyMat, 0.27f, 0.06f, 0);          // 운전석(회사 색)
                    MeshKit.Box(go.transform, 0.5f, 0.05f, 0.25f, companyMat, -0.06f, 0.32f, 0);
                    var a = Placement.PartyPos(s, sh.From);
                    var bp = Placement.PartyPos(s, sh.To);
                    go.AddComponent<TruckPathHolder>().Path = a != null && bp != null ? TruckPath(a.Value, bp.Value) : new Vector3[0];
                    trucks[sh.Id] = go;
                }
                var path = go.GetComponent<TruckPathHolder>().Path;
                if (path.Length < 2) continue;
                float t = Mathf.Clamp01((float)((now - sh.ShipDay) / System.Math.Max(1, sh.ArriveDay - sh.ShipDay)));
                float total = 0;
                for (int i = 1; i < path.Length; i++) total += Vector3.Distance(path[i - 1], path[i]);
                float d = t * total;
                int seg = 0;
                while (seg < path.Length - 2 && d > Vector3.Distance(path[seg], path[seg + 1])) { d -= Vector3.Distance(path[seg], path[seg + 1]); seg++; }
                Vector3 p0 = path[seg], p1 = path[seg + 1];
                float len = Vector3.Distance(p0, p1);
                go.transform.localPosition = Vector3.Lerp(p0, p1, len > 0 ? d / len : 0);
                var dir = p1 - p0;
                if (dir.sqrMagnitude > 1e-6f) go.transform.localRotation = Quaternion.LookRotation(dir) * Quaternion.Euler(0, -90, 0);
            }
            var gone = new List<int>();
            foreach (var kv in trucks) if (!seen.Contains(kv.Key)) { Destroy(kv.Value); gone.Add(kv.Key); }
            foreach (var id in gone) trucks.Remove(id);
        }

        // ───────────── 선택·건설 미리보기 ─────────────
        GameObject BuildSelection()
        {
            var go = new GameObject("Selection");
            go.transform.SetParent(world, false);
            var m = Mats.Glow(Mats.Hex("#ffd400"));
            // 12개 모서리 막대(단위 상자 기준, UpdateSelection에서 크기 조정)
            for (int i = 0; i < 12; i++) MeshKit.Part(go.transform, MeshKit.Cube, m, Vector3.zero, Vector3.one, 0, false).name = "edge" + i;
            MeshKit.Part(go.transform, MeshKit.Octa, m, Vector3.zero, Vector3.one * 0.7f, 0, false).name = "info";
            go.SetActive(false);
            return go;
        }

        void UpdateSelection(GameState s)
        {
            foreach (var kv in views) if (kv.Value.Marker) kv.Value.Marker.localPosition = new Vector3(0, Height[StateUtil.GetBuilding(s, kv.Key)?.Type ?? BuildingType.Store] + 0.7f + Mathf.Sin(Time.time * 2 + kv.Key) * 0.08f, 0);
            var b = root.Selected >= 0 ? StateUtil.GetBuilding(s, root.Selected) : null;
            if (b == null) selection.SetActive(false);
            else
            {
                selection.SetActive(true);
                float w = b.W - 0.05f, d = b.H - 0.05f, h = Height[b.Type] + 0.2f, t = 0.05f;
                selection.transform.localPosition = new Vector3(b.X + b.W / 2f, 0, b.Y + b.H / 2f);
                var e = selection.transform;
                int k = 0;
                foreach (float y in new[] { 0f, h })
                {
                    SetBar(e.GetChild(k++), new Vector3(0, y, -d / 2), new Vector3(w, t, t));
                    SetBar(e.GetChild(k++), new Vector3(0, y, d / 2), new Vector3(w, t, t));
                    SetBar(e.GetChild(k++), new Vector3(-w / 2, y, 0), new Vector3(t, t, d));
                    SetBar(e.GetChild(k++), new Vector3(w / 2, y, 0), new Vector3(t, t, d));
                }
                foreach (var (x, z) in new[] { (-w / 2, -d / 2), (w / 2, -d / 2), (-w / 2, d / 2), (w / 2, d / 2) })
                    SetBar(e.GetChild(k++), new Vector3(x, h / 2, z), new Vector3(t, h, t));
                e.GetChild(12).localPosition = new Vector3(0, h + 1.4f + Mathf.Sin(Time.time * 3) * 0.12f, 0);
                e.GetChild(12).localRotation = Quaternion.Euler(0, Time.time * 90, 0);
            }
        }

        static void SetBar(Transform t, Vector3 pos, Vector3 scale)
        {
            t.localPosition = pos;
            t.localScale = scale;
        }

        /// <summary>건설 모드에서 마우스 아래 칸을 받아 미리보기를 갱신합니다(CameraRig가 호출).</summary>
        public void UpdateGhost(GameState s, int tileX, int tileY, bool valid)
        {
            var m = root.Build;
            if (m == null || !valid || s == null)
            {
                if (ghost) ghost.SetActive(false);
                root.Hover = null;
                return;
            }
            var def = Buildings.Get(m.Type);
            int fx = tileX - (def.W - 1) / 2, fy = tileY - (def.H - 1) / 2;
            var chk = Placement.Check(s, m.Type, fx, fy, m.Tenure);
            bool affordable = StateUtil.Player(s).Cash >= chk.ConstructionCost;
            bool ok = chk.Ok && affordable;
            float h = Height[m.Type];
            ghost.SetActive(true);
            ghost.transform.localPosition = new Vector3(fx + def.W / 2f, 0.05f + h / 2, fy + def.H / 2f);
            ghost.transform.localScale = new Vector3(def.W - 0.15f, h, def.H - 0.15f);
            var col = ok ? new Color(0.23f, 0.82f, 0.42f, 0.5f) : new Color(0.91f, 0.3f, 0.24f, 0.5f);
            ghost.GetComponent<MeshRenderer>().sharedMaterial.color = col;
            var reasons = new List<string>(chk.Reasons);
            if (!affordable) reasons.Add("현금이 부족합니다");
            root.Hover = new HoverInfo { X = fx, Y = fy, Ok = ok, Reasons = reasons, Cost = chk.ConstructionCost, LandCost = chk.LandCost, LeasePerDay = chk.LeasePerDay };
        }

        public void FocusRequestTarget(GameState s, int id)
        {
            var b = StateUtil.GetBuilding(s, id);
            if (b != null) CameraRig.I?.Focus(b.X + b.W / 2f, b.Y + b.H / 2f);
        }
    }
}
