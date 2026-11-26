// 쿼터뷰 카메라와 지도 입력: 좌클릭 드래그 이동, 우클릭 드래그 회전, 휠 확대·축소, WASD/화살표 이동, Q/E 회전, Esc 취소.
// 좌클릭(드래그 아님): 건설 모드면 건설, 아니면 건물·외부 업체 선택.
using Eum.Engine;
using Eum.Game;
using Eum.UI;
using UnityEngine;

namespace Eum.Render
{
    public sealed class CameraRig : MonoBehaviour
    {
        public static CameraRig I { get; private set; }

        Camera cam;
        Vector3 target = new Vector3(24, 0, 24);
        float yaw = 45, pitch = 53, dist = 46;
        Vector3 dragStart;
        Vector3 dragTarget;
        float dragYaw;
        int dragButton = -1;
        bool dragMoved;
        GameRoot root;
        CityView view;

        void Awake()
        {
            I = this;
            cam = GetComponent<Camera>();
        }

        void Start()
        {
            root = GameRoot.I;
            view = FindFirstObjectByType<CityView>();
        }

        public void Focus(float x, float y)
        {
            target = new Vector3(x, 0, y);
            dist = Mathf.Min(dist, 28);
        }

        bool GroundTile(Vector3 screen, out int tx, out int ty)
        {
            var ray = cam.ScreenPointToRay(screen);
            tx = ty = 0;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0) return false;
            var p = ray.origin + ray.direction * t;
            tx = Mathf.FloorToInt(p.x);
            ty = Mathf.FloorToInt(p.z);
            return true;
        }

        void Update()
        {
            if (root == null || root.State == null) { Apply(); return; }
            var s = root.State;
            if (root.FocusRequest >= 0) { view?.FocusRequestTarget(s, root.FocusRequest); root.FocusRequest = -1; }
            bool typing = GUIUtility.keyboardControl != 0;
            bool overUi = UiInput.IsOverUi(Input.mousePosition);
            float dt = Time.unscaledDeltaTime;

            // 키보드
            if (!typing)
            {
                float sp = dist / 18f * dt * 12f;
                var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) target += fwd * sp;
                if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) target -= fwd * sp;
                if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) target += right * sp;
                if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) target -= right * sp;
                if (Input.GetKey(KeyCode.Q)) yaw -= dt * 100;
                if (Input.GetKey(KeyCode.E)) yaw += dt * 100;
                if (Input.GetKey(KeyCode.Equals) || Input.GetKey(KeyCode.KeypadPlus)) dist = Mathf.Max(7, dist - dt * 30);
                if (Input.GetKey(KeyCode.Minus) || Input.GetKey(KeyCode.KeypadMinus)) dist = Mathf.Min(90, dist + dt * 30);
                if (Input.GetKeyDown(KeyCode.Escape)) { root.SetBuildMode(null); root.Select(-1); }
            }

            // 휠
            float wheel = Input.mouseScrollDelta.y;
            if (!overUi && Mathf.Abs(wheel) > 0.01f) dist = Mathf.Clamp(dist * (1 - Mathf.Sign(wheel) * 0.1f), 7, 90);

            // 드래그·클릭
            for (int b = 0; b <= 1; b++)
            {
                if (Input.GetMouseButtonDown(b) && !overUi && dragButton < 0)
                {
                    dragButton = b; dragMoved = false;
                    dragStart = Input.mousePosition; dragTarget = target; dragYaw = yaw;
                }
            }
            if (dragButton >= 0)
            {
                var delta = Input.mousePosition - dragStart;
                if (delta.magnitude > 4) dragMoved = true;
                if (dragMoved)
                {
                    if (dragButton == 1) yaw = dragYaw + delta.x * 0.3f;
                    else
                    {
                        float k = dist / 700f;
                        // 지도를 손으로 끄는 느낌: 마우스가 움직인 반대 방향으로 시점 이동
                        target = dragTarget - Quaternion.Euler(0, yaw, 0) * new Vector3(delta.x, 0, delta.y) * k;
                    }
                }
                if (Input.GetMouseButtonUp(dragButton))
                {
                    if (!dragMoved && dragButton == 0) Click(s);
                    dragButton = -1;
                }
            }

            // 건설 미리보기
            if (root.Build != null)
            {
                bool hit = GroundTile(Input.mousePosition, out int tx, out int ty);
                view?.UpdateGhost(s, tx, ty, hit && !overUi);
            }
            else view?.UpdateGhost(s, 0, 0, false);

            target.x = Mathf.Clamp(target.x, -8, 56);
            target.z = Mathf.Clamp(target.z, -8, 56);
            Apply();
        }

        void Click(GameState s)
        {
            if (root.Build != null)
            {
                var h = root.Hover;
                if (h == null) return;
                var m = root.Build;
                var r = root.Command(Eum.Engine.Command.Build(m.Type, h.X, h.Y, m.Tenure), $"{Buildings.Get(m.Type).Name} 건설을 시작했습니다");
                if (r.Ok) { root.SetBuildMode(null); root.Select(r.Id); }
                return;
            }
            var ray = cam.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out var hit, 500f))
            {
                var bt = hit.collider.GetComponentInParent<BuildingTag>();
                if (bt != null) { root.Select(bt.Id); return; }
                var et = hit.collider.GetComponentInParent<ExternalTag>();
                if (et != null) { root.SelectExternal(et.Id); return; }
            }
            root.Select(-1);
        }

        void Apply()
        {
            var rot = Quaternion.Euler(pitch, yaw, 0);
            transform.position = target - rot * Vector3.forward * dist;
            transform.rotation = rot;
        }
    }
}
