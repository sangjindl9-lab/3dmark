// 부트스트랩: 어떤 씬에서 시작해도(빈 씬 포함) 게임에 필요한 객체를 코드로 구성합니다.
// 씬·프리팹 파일에 의존하지 않으므로 Unity 버전이나 템플릿이 달라도 그대로 동작합니다.
using Eum.Render;
using Eum.UI;
using UnityEngine;

namespace Eum.Game
{
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (GameRoot.I != null) return;
            // 씬에 있던 기본 카메라·조명은 정리하고 게임 전용으로 다시 만든다
            foreach (var c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Object.Destroy(c.gameObject);
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) Object.Destroy(l.gameObject);

            var rootGo = new GameObject("EUM Empire");
            Object.DontDestroyOnLoad(rootGo);
            rootGo.AddComponent<GameRoot>();
            rootGo.AddComponent<SoundFx>();
            rootGo.AddComponent<CityView>();
            rootGo.AddComponent<GameUI>();

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            Object.DontDestroyOnLoad(camGo);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 38;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.74f, 0.84f, 0.92f);
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CameraRig>();

            var sunGo = new GameObject("Sun");
            Object.DontDestroyOnLoad(sunGo);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(50, -30, 0);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.85f, 0.9f, 1f);
            RenderSettings.ambientEquatorColor = new Color(0.62f, 0.64f, 0.6f);
            RenderSettings.ambientGroundColor = new Color(0.42f, 0.4f, 0.33f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = cam.backgroundColor;
            RenderSettings.fogStartDistance = 110;
            RenderSettings.fogEndDistance = 220;
            QualitySettings.shadowDistance = 120;
        }
    }
}
