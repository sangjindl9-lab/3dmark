// 환경설정(PlayerPrefs). 경제 상태와 무관한 표시·편의 설정만 저장합니다.
using UnityEngine;

namespace Eum.Game
{
    public sealed class GameSettings
    {
        public bool Sound = true;
        public float Volume = 0.5f;
        public bool Shadows = true;
        public int DecorCars = 40;
        public bool Autosave = true;
        public bool ShowPerf;
        /// <summary>UI 배율(1 = 1600×900 기준)</summary>
        public float UiScale = 1f;

        const string Key = "eum-empire-settings";

        public static GameSettings Load()
        {
            try
            {
                string raw = PlayerPrefs.GetString(Key, "");
                if (!string.IsNullOrEmpty(raw)) return JsonUtility.FromJson<GameSettings>(raw) ?? new GameSettings();
            }
            catch { /* 손상된 설정은 기본값으로 */ }
            return new GameSettings();
        }

        public void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }
    }
}
