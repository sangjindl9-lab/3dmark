// 건물 종류별 절차적 로우폴리 모델. 원점은 바닥 중심, 정면은 +z(도로 쪽으로 회전해 배치).
using Eum.Engine;
using UnityEngine;
using static Eum.Render.MeshKit;

namespace Eum.Render
{
    public static class BuildingModels
    {
        static Material L(string hex) => Mats.Lit(hex);

        public static void Build(Transform p, BuildingType type, int w, int d, Color companyColor)
        {
            float iw = w - 0.3f, id = d - 0.3f;
            var accent = Mats.Lit(companyColor);
            switch (type)
            {
                case BuildingType.Store:
                    Box(p, iw, 0.12f, id, L("#bdb6a8"));
                    Box(p, iw * 0.92f, 0.95f, id * 0.75f, L("#f3efe6"), 0, 0.12f, -id * 0.1f);
                    Box(p, iw * 0.86f, 0.5f, 0.05f, L("#7fb3d5"), 0, 0.2f, id * 0.28f);       // 유리창
                    Box(p, iw * 0.96f, 0.08f, 0.45f, accent, 0, 0.8f, id * 0.36f);           // 차양
                    Box(p, iw * 0.6f, 0.3f, 0.08f, accent, 0, 1.08f, id * 0.27f);            // 간판
                    Box(p, iw * 0.92f, 0.06f, id * 0.75f, L("#8d8d8d"), 0, 1.07f, -id * 0.1f);
                    for (int i = -1; i <= 1; i++) Box(p, 0.04f, 0.01f, 0.35f, L("#ffffff"), i * 0.4f, 0.12f, id * 0.42f);
                    break;
                case BuildingType.Warehouse:
                    Box(p, iw, 0.1f, id, L("#a6a6a0"));
                    Box(p, iw * 0.95f, 1.2f, id * 0.7f, L("#c9ced6"), 0, 0.1f, -id * 0.08f);
                    RoofAt(p, id * 0.7f, 0.35f, iw * 0.95f, L("#8a96a8"), 0, 1.3f, -id * 0.08f, 90);
                    for (int i = 0; i < 4; i++) Box(p, 0.45f, 0.65f, 0.05f, L("#55606e"), -iw * 0.36f + i * iw * 0.24f, 0.1f, id * 0.27f);
                    Box(p, iw * 0.95f, 0.12f, 0.06f, accent, 0, 1.0f, id * 0.28f);
                    Box(p, 0.7f, 0.5f, 0.5f, L("#e8e8e8"), iw * 0.3f, 0.1f, id * 0.4f);
                    break;
                case BuildingType.Mill:
                    Box(p, iw, 0.1f, id, L("#a8a39a"));
                    Box(p, iw * 0.55f, 1.4f, id * 0.6f, L("#e4dccb"), -iw * 0.18f, 0.1f, 0);
                    RoofAt(p, iw * 0.55f, 0.4f, id * 0.6f, L("#9a7b55"), -iw * 0.18f, 1.5f, 0);
                    Cyl(p, 0.38f, 2.2f, L("#d8d8d0"), iw * 0.25f, 0.1f, -id * 0.15f);
                    Cyl(p, 0.38f, 2.2f, L("#d8d8d0"), iw * 0.25f, 0.1f, id * 0.22f);
                    Part(p, Cone, L("#9a9a92"), new Vector3(iw * 0.25f, 2.3f, -id * 0.15f), new Vector3(0.8f, 0.4f, 0.8f));
                    Part(p, Cone, L("#9a9a92"), new Vector3(iw * 0.25f, 2.3f, id * 0.22f), new Vector3(0.8f, 0.4f, 0.8f));
                    Box(p, iw * 0.55f, 0.15f, 0.06f, accent, -iw * 0.18f, 1.1f, id * 0.31f);
                    break;
                case BuildingType.Bakery:
                    Box(p, iw, 0.1f, id, L("#a8a39a"));
                    Box(p, iw * 0.9f, 1.0f, id * 0.7f, L("#e9d6c2"), 0, 0.1f, -id * 0.05f);
                    for (int i = 0; i < 4; i++) RoofAt(p, iw * 0.22f, 0.35f, id * 0.7f, L("#b07850"), -iw * 0.34f + i * iw * 0.225f, 1.1f, -id * 0.05f);
                    Cyl(p, 0.12f, 1.6f, L("#8a6f5a"), iw * 0.35f, 1.0f, -id * 0.25f);
                    Box(p, iw * 0.9f, 0.14f, 0.06f, accent, 0, 0.85f, id * 0.31f);
                    break;
                case BuildingType.Spinning:
                    Box(p, iw, 0.1f, id, L("#a3a39d"));
                    Box(p, iw * 0.95f, 1.1f, id * 0.75f, L("#c9c3d6"), 0, 0.1f, -id * 0.05f);
                    for (int i = 0; i < 5; i++) RoofAt(p, iw * 0.19f, 0.3f, id * 0.75f, L("#6d6f8c"), -iw * 0.38f + i * iw * 0.19f, 1.2f, -id * 0.05f);
                    Cyl(p, 0.15f, 2.2f, L("#7a5555"), -iw * 0.38f, 1.2f, -id * 0.32f);
                    Box(p, iw * 0.95f, 0.14f, 0.06f, accent, 0, 0.9f, id * 0.33f);
                    break;
                case BuildingType.Sewing:
                    Box(p, iw, 0.1f, id, L("#a3a39d"));
                    Box(p, iw * 0.85f, 1.6f, id * 0.7f, L("#e4e0ea"), 0, 0.1f, -id * 0.05f);
                    for (int r = 0; r < 3; r++) Box(p, iw * 0.75f, 0.16f, 0.04f, L("#7fa8c9"), 0, 0.35f + r * 0.42f, id * 0.31f);
                    Box(p, iw * 0.85f, 0.1f, id * 0.7f, accent, 0, 1.7f, -id * 0.05f);
                    break;
                case BuildingType.WheatFarm:
                case BuildingType.CottonFarm:
                {
                    var crop = L(type == BuildingType.WheatFarm ? "#d8b94a" : "#f2f0e4");
                    var leaf = L(type == BuildingType.WheatFarm ? "#b89a32" : "#6f9a54");
                    Box(p, iw, 0.06f, id, L("#8c6d46"));
                    for (int i = 0; i < 9; i++) Box(p, iw * 0.62f, 0.12f, 0.18f, i % 2 == 1 ? crop : leaf, -iw * 0.16f, 0.06f, -id * 0.42f + i * id * 0.105f);
                    Box(p, 0.9f, 0.7f, 1.0f, L("#a8402f"), iw * 0.32f, 0.06f, id * 0.18f);
                    RoofAt(p, 0.9f, 0.4f, 1.0f, L("#5a3b2a"), iw * 0.32f, 0.76f, id * 0.18f);
                    Cyl(p, 0.22f, 1.3f, L("#cfcfcf"), iw * 0.32f, 0.06f, -id * 0.25f);
                    Box(p, 0.5f, 0.06f, 0.08f, accent, iw * 0.32f, 0.6f, id * 0.69f);
                    break;
                }
                case BuildingType.Hq:
                    Box(p, iw, 0.12f, id, L("#b8b2a6"));
                    Box(p, iw * 0.7f, 3.2f, id * 0.7f, L("#9fb4c7"), 0, 0.12f, 0);
                    for (int i = 0; i < 6; i++) Box(p, iw * 0.72f, 0.04f, id * 0.72f, L("#dfe6ec"), 0, 0.5f + i * 0.5f, 0);
                    Box(p, iw * 0.72f, 0.25f, id * 0.72f, accent, 0, 3.3f, 0);
                    break;
            }
        }

        /// <summary>건설 중 외형: 기초, 진행률만큼 올라온 몸체, 비계 기둥, 크레인</summary>
        public static void Construction(Transform p, int w, int d, float height, float progress, Color companyColor)
        {
            float iw = w - 0.3f, id = d - 0.3f;
            Box(p, iw, 0.08f, id, L("#9b8f7a"));
            Box(p, iw * 0.8f, Mathf.Max(0.1f, height * progress), id * 0.7f, L("#cfc6b4"), 0, 0.08f, 0);
            var scaffold = L("#e88e2a");
            float sw = iw * 0.86f, sd = id * 0.76f;
            foreach (var (x, z) in new[] { (-sw / 2, -sd / 2), (sw / 2, -sd / 2), (-sw / 2, sd / 2), (sw / 2, sd / 2) })
                Box(p, 0.05f, height, 0.05f, scaffold, x, 0.08f, z);
            for (int k = 1; k <= 3; k++)
            {
                float y = 0.08f + height * k / 3f;
                Box(p, sw, 0.04f, 0.04f, scaffold, 0, y, -sd / 2);
                Box(p, sw, 0.04f, 0.04f, scaffold, 0, y, sd / 2);
                Box(p, 0.04f, 0.04f, sd, scaffold, -sw / 2, y, 0);
                Box(p, 0.04f, 0.04f, sd, scaffold, sw / 2, y, 0);
            }
            var crane = L("#f2b21c");
            float arm = Mathf.Max(1.4f, iw * 0.9f);
            Box(p, 0.12f, height + 1.2f, 0.12f, crane, iw * 0.45f, 0, -id * 0.45f);
            Box(p, arm, 0.1f, 0.1f, crane, iw * 0.45f - arm / 2 + 0.2f, height + 1.1f, -id * 0.45f);
            Box(p, 0.5f, 0.06f, 0.08f, Mats.Lit(companyColor), 0, 0.08f, id * 0.48f);
        }
    }
}
