// 재질: 프로젝트 렌더 파이프라인(Built-in Standard 또는 URP Lit)에 맞는 셰이더를 찾아 색상별로 캐시합니다.
// 빌드에서 셰이더가 빠지지 않도록 에디터 설정 스크립트가 Resources/EumLit·EumGhost·EumGlow 재질을 만들어 둡니다.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Eum.Render
{
    public static class Mats
    {
        static Material lit, ghost, glow;
        static readonly Dictionary<int, Material> litCache = new Dictionary<int, Material>();
        static readonly Dictionary<int, Material> glowCache = new Dictionary<int, Material>();

        public static Shader LitShader()
        {
            Shader s = null;
            if (GraphicsSettings.currentRenderPipeline != null) s = Shader.Find("Universal Render Pipeline/Lit");
            if (s == null) s = Shader.Find("Standard");
            if (s == null) s = Shader.Find("Legacy Shaders/Diffuse");
            if (s == null) s = Shader.Find("Unlit/Color");
            return s;
        }

        static Material BaseLit => lit ? lit : (lit = Resources.Load<Material>("EumLit") ?? new Material(LitShader()));

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        static int Key(Color c) => ((int)(c.r * 255) << 24) | ((int)(c.g * 255) << 16) | ((int)(c.b * 255) << 8) | (int)(c.a * 255);

        public static Material Lit(Color c)
        {
            int k = Key(c);
            if (!litCache.TryGetValue(k, out var m))
            {
                m = new Material(BaseLit) { color = c };
                litCache[k] = m;
            }
            return m;
        }

        public static Material Lit(string hex) => Lit(Hex(hex));

        /// <summary>스스로 빛나는 재질(표시등·마커)</summary>
        public static Material Glow(Color c)
        {
            int k = Key(c);
            if (!glowCache.TryGetValue(k, out var m))
            {
                var baseMat = glow ? glow : (glow = Resources.Load<Material>("EumGlow"));
                m = baseMat ? new Material(baseMat) : new Material(BaseLit);
                m.color = c;
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * 0.8f);
                glowCache[k] = m;
            }
            return m;
        }

        /// <summary>건설 미리보기용 반투명 재질(없으면 불투명으로 대체)</summary>
        public static Material Ghost()
        {
            if (ghost) return ghost;
            var baseMat = Resources.Load<Material>("EumGhost");
            ghost = baseMat ? new Material(baseMat) : new Material(BaseLit);
            return ghost;
        }

        public static Material Textured(Texture tex)
        {
            var m = new Material(BaseLit) { color = Color.white, mainTexture = tex };
            return m;
        }
    }
}
