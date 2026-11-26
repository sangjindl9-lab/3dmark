// 에디터 자동 설정: 프로젝트를 처음 열면 씬·빌드 설정·재질을 만들어 바로 ▶(Play)할 수 있게 합니다.
// 메뉴: EUM ▸ 프로젝트 설정 다시 적용 / EUM ▸ Windows 빌드 만들기
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Eum.EditorTools
{
    [InitializeOnLoad]
    public static class EumSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";
        const string ResDir = "Assets/Resources";

        static EumSetup()
        {
            EditorApplication.delayCall += () => Apply(false);
        }

        [MenuItem("EUM/프로젝트 설정 다시 적용")]
        static void ApplyMenu() => Apply(true);

        static void Apply(bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            PlayerSettings.companyName = "EUM";
            PlayerSettings.productName = "EUM BUSINESS EMPIRE 3D";
            EnsureMaterials(force);
            EnsureScene();
        }

        static bool IsUrp => GraphicsSettings.currentRenderPipeline != null;

        static Shader LitShader()
        {
            Shader s = IsUrp ? Shader.Find("Universal Render Pipeline/Lit") : Shader.Find("Standard");
            return s != null ? s : Shader.Find("Standard");
        }

        /// <summary>Resources 폴더의 재질이 셰이더(와 필요한 변형)를 빌드에 포함시킵니다.</summary>
        static void EnsureMaterials(bool force)
        {
            if (!Directory.Exists(ResDir)) Directory.CreateDirectory(ResDir);
            var shader = LitShader();
            if (shader == null) { Debug.LogWarning("[EUM] 조명 셰이더를 찾지 못했습니다."); return; }
            Create("EumLit", shader, m => { }, force);
            Create("EumGlow", shader, m =>
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white * 0.8f);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }, force);
            Create("EumGhost", shader, MakeTransparent, force);
            AssetDatabase.SaveAssets();
        }

        static void Create(string name, Shader shader, System.Action<Material> setup, bool force)
        {
            string path = $"{ResDir}/{name}.mat";
            if (!force && AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            var m = new Material(shader) { name = name, color = Color.white };
            setup(m);
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(m, path);
        }

        static void MakeTransparent(Material m)
        {
            m.color = new Color(0.25f, 0.85f, 0.45f, 0.45f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.renderQueue = (int)RenderQueue.Transparent;
            if (IsUrp)
            {
                m.SetFloat("_Surface", 1);
                m.SetFloat("_Blend", 0);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }
            else
            {
                m.SetFloat("_Mode", 2); // Fade
                m.DisableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            }
        }

        /// <summary>빈 메인 씬을 만들고 빌드 목록에 등록(게임 객체는 실행 시 코드로 생성)</summary>
        static void EnsureScene()
        {
            if (!File.Exists(ScenePath))
            {
                if (!Directory.Exists("Assets/Scenes")) Directory.CreateDirectory("Assets/Scenes");
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
                Debug.Log("[EUM] 메인 씬을 만들었습니다: " + ScenePath + " — ▶(Play)를 누르면 게임이 시작됩니다.");
            }
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || scenes[0].path != ScenePath)
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        [MenuItem("EUM/Windows 빌드 만들기")]
        static void BuildWindows()
        {
            Apply(false);
            string path = Path.GetFullPath("Builds/Windows/EUM Empire.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            });
            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[EUM] Windows 빌드 완료: {path} ({report.summary.totalSize / (1024 * 1024)}MB)");
                EditorUtility.RevealInFinder(path);
            }
            else Debug.LogError($"[EUM] Windows 빌드 실패: {report.summary.result} (오류 {report.summary.totalErrors}개). Unity Hub에서 Windows Build Support 모듈이 설치되어 있는지 확인하세요.");
        }
    }
}
