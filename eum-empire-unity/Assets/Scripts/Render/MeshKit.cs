// 절차적 로우폴리 메시와 조립 도구(외부 모델 없음). 좌표: 1칸 = 1 유닛, y가 위쪽.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Eum.Render
{
    public static class MeshKit
    {
        static Mesh cube, cylinder, cone, roof, octa;

        static Mesh Primitive(PrimitiveType t)
        {
            var go = GameObject.CreatePrimitive(t);
            var m = go.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(go);
            return m;
        }

        public static Mesh Cube => cube ? cube : (cube = Primitive(PrimitiveType.Cube));
        public static Mesh Cylinder => cylinder ? cylinder : (cylinder = Primitive(PrimitiveType.Cylinder));

        /// <summary>밑면 반지름 0.5, 높이 1, 바닥이 y=0인 원뿔</summary>
        public static Mesh Cone
        {
            get
            {
                if (cone) return cone;
                const int seg = 8;
                var v = new List<Vector3>();
                var t = new List<int>();
                for (int i = 0; i < seg; i++)
                {
                    float a0 = i * Mathf.PI * 2 / seg, a1 = (i + 1) * Mathf.PI * 2 / seg;
                    var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0, Mathf.Sin(a0) * 0.5f);
                    var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0, Mathf.Sin(a1) * 0.5f);
                    int b = v.Count;
                    v.Add(p0); v.Add(new Vector3(0, 1, 0)); v.Add(p1);
                    t.Add(b); t.Add(b + 1); t.Add(b + 2);
                    b = v.Count;
                    v.Add(p0); v.Add(p1); v.Add(Vector3.zero);
                    t.Add(b); t.Add(b + 1); t.Add(b + 2);
                }
                cone = Build(v, t);
                return cone;
            }
        }

        /// <summary>폭 1, 높이 1, 깊이 1, 바닥 y=0인 삼각 지붕(용마루가 z축 방향)</summary>
        public static Mesh Roof
        {
            get
            {
                if (roof) return roof;
                var a = new Vector3(-0.5f, 0, -0.5f); var b = new Vector3(0.5f, 0, -0.5f); var c = new Vector3(0, 1, -0.5f);
                var d = new Vector3(-0.5f, 0, 0.5f); var e = new Vector3(0.5f, 0, 0.5f); var f = new Vector3(0, 1, 0.5f);
                var v = new List<Vector3>();
                var t = new List<int>();
                void Tri(Vector3 p, Vector3 q, Vector3 r) { int i = v.Count; v.Add(p); v.Add(q); v.Add(r); t.Add(i); t.Add(i + 1); t.Add(i + 2); }
                void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 s) { Tri(p, q, r); Tri(p, r, s); }
                Tri(a, c, b); Tri(d, e, f);
                Quad(a, d, f, c); Quad(b, c, f, e);
                roof = Build(v, t);
                return roof;
            }
        }

        /// <summary>팔면체(회사 표시 마커)</summary>
        public static Mesh Octa
        {
            get
            {
                if (octa) return octa;
                Vector3 u = Vector3.up * 0.5f, dn = Vector3.down * 0.5f, xp = Vector3.right * 0.35f, xn = Vector3.left * 0.35f, zp = Vector3.forward * 0.35f, zn = Vector3.back * 0.35f;
                var v = new List<Vector3>();
                var t = new List<int>();
                void Tri(Vector3 p, Vector3 q, Vector3 r) { int i = v.Count; v.Add(p); v.Add(q); v.Add(r); t.Add(i); t.Add(i + 1); t.Add(i + 2); }
                Tri(u, zp, xp); Tri(u, xp, zn); Tri(u, zn, xn); Tri(u, xn, zp);
                Tri(dn, xp, zp); Tri(dn, zn, xp); Tri(dn, xn, zn); Tri(dn, zp, xn);
                octa = Build(v, t);
                return octa;
            }
        }

        static Mesh Build(List<Vector3> v, List<int> t)
        {
            var m = new Mesh();
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public static GameObject Part(Transform parent, Mesh mesh, Material mat, Vector3 pos, Vector3 scale, float rotY = 0, bool shadows = true)
        {
            var go = new GameObject("part");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0, rotY, 0);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        /// <summary>바닥이 y인 상자(w×h×d), 중심 (x, z)</summary>
        public static GameObject Box(Transform p, float w, float h, float d, Material m, float x = 0, float y = 0, float z = 0) =>
            Part(p, Cube, m, new Vector3(x, y + h / 2, z), new Vector3(w, h, d));

        public static GameObject Cyl(Transform p, float r, float h, Material m, float x = 0, float y = 0, float z = 0) =>
            Part(p, Cylinder, m, new Vector3(x, y + h / 2, z), new Vector3(r * 2, h / 2, r * 2)); // 기본 원기둥 높이는 2

        public static GameObject RoofAt(Transform p, float w, float h, float d, Material m, float x = 0, float y = 0, float z = 0, float rotY = 0) =>
            Part(p, Roof, m, new Vector3(x, y, z), new Vector3(w, h, d), rotY);

        /// <summary>재질별로 메시를 합쳐 하나의 렌더러로(장식용 대량 객체)</summary>
        public sealed class Batcher
        {
            readonly Dictionary<Material, List<CombineInstance>> items = new Dictionary<Material, List<CombineInstance>>();

            public void Add(Mesh mesh, Material mat, Matrix4x4 m)
            {
                if (!items.TryGetValue(mat, out var list)) items[mat] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, transform = m });
            }

            public void Build(Transform parent, string name, bool shadows = true)
            {
                foreach (var kv in items)
                {
                    var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                    var go = new GameObject(name);
                    go.transform.SetParent(parent, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = kv.Key;
                    r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                }
                items.Clear();
            }
        }
    }
}
