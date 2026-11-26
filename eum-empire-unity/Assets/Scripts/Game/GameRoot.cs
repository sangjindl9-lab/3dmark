// 게임 컨트롤러: 시뮬레이션 상태·시계·명령 실행·선택·알림·자동 저장.
// 렌더링 프레임과 경제 계산은 분리: Update에서 GameClock으로 "처리할 일수"만 계산하고 Sim.AdvanceDay는 하루 단위로만 호출합니다.
using System.Collections.Generic;
using Eum.Engine;
using UnityEngine;

namespace Eum.Game
{
    public enum OverlayMode { None, DemandBread, DemandClothing, LandPrice, Logistics, Zones }

    public sealed class BuildMode
    {
        public BuildingType Type;
        public Tenure Tenure;
    }

    public sealed class Toast
    {
        public string Text;
        public int Kind; // 0 정보, 1 성공, 2 오류
        public float Until;
    }

    public sealed class HoverInfo
    {
        public int X, Y;
        public bool Ok;
        public List<string> Reasons = new List<string>();
        public long Cost, LandCost, LeasePerDay;
    }

    public sealed class GameRoot : MonoBehaviour
    {
        public static GameRoot I { get; private set; }

        public GameState State;
        public readonly GameClock Clock = new GameClock();
        public int Selected = -1;
        public int SelectedExternal = -1;
        public BuildMode Build;
        public OverlayMode Overlay;
        public Panel OpenPanel = Panel.None;
        public NavTarget PanelArg;
        public readonly List<Toast> Toasts = new List<Toast>();
        public HoverInfo Hover;
        public GameSettings Settings;
        /// <summary>상태가 바뀔 때마다 증가(렌더러 동기화용)</summary>
        public int Version;
        /// <summary>새 게임·불러오기 때마다 증가(도시 재생성용)</summary>
        public int WorldVersion;
        public int FocusRequest = -1;
        public double LastDayMs;
        public float Fps;

        float fpsTimer;
        int fpsFrames;

        void Awake()
        {
            I = this;
            Settings = GameSettings.Load();
            Application.targetFrameRate = 60;
        }

        public void NewGame(NewGameOptions o) => Load(Sim.NewGame(o));

        public void Load(GameState s)
        {
            State = s;
            Selected = SelectedExternal = -1;
            Build = null;
            OpenPanel = Panel.None;
            Clock.Speed = 0;
            Clock.Fraction = 0;
            WorldVersion++;
            Version++;
        }

        public void Quit()
        {
            State = null;
            WorldVersion++;
            Version++;
        }

        public void SetSpeed(int speed) => Clock.Speed = speed;

        void Update()
        {
            fpsFrames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 1) { Fps = fpsFrames / fpsTimer; fpsFrames = 0; fpsTimer = 0; }
            Toasts.RemoveAll(t => t.Until < Time.unscaledTime);
            if (State == null) return;
            if (State.GameOver != null && !State.GameOver.Won) Clock.Speed = 0;
            int days = Clock.Tick(Time.unscaledDeltaTime);
            for (int i = 0; i < days; i++) StepDay();
        }

        public void StepDay()
        {
            var s = State;
            if (s == null) return;
            var me = StateUtil.Player(s);
            long revBefore = me.Get(Account.Revenue);
            int lastNews = s.News.Count > 0 ? s.News[s.News.Count - 1].Id : 0;
            bool monthEnd = Calendar.IsMonthEnd(s.Day);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Sim.AdvanceDay(s);
            LastDayMs = sw.Elapsed.TotalMilliseconds;
            if (revBefore == 0 && me.Get(Account.Revenue) != 0) SoundFx.Play(SoundFx.Sale);
            if (s.News.Exists(n => n.Id > lastNews && n.Kind == NewsKind.Construction)) SoundFx.Play(SoundFx.Complete);
            if (monthEnd)
            {
                SoundFx.Play(SoundFx.Month);
                if (Settings.Autosave)
                {
                    string err = SaveStore.Save(s, "auto");
                    if (err == null) ToastMsg("자동 저장 완료", 0); else ToastMsg("자동 저장 실패: " + err, 2);
                }
            }
            if (s.GameOver != null && !s.GameOver.Won) Clock.Speed = 0;
            Version++;
        }

        /// <summary>플레이어 명령. 실패하면 이유를 알림으로 보여줍니다.</summary>
        public Result Command(Command cmd, string okText = null)
        {
            if (State == null) return Result.Fail("게임 없음");
            var r = Commands.Apply(State, "player", cmd);
            if (!r.Ok)
            {
                ToastMsg(r.Error, 2);
                SoundFx.Play(SoundFx.Error);
            }
            else
            {
                Sim.CheckTutorial(State);
                if (okText != null) ToastMsg(okText, 1);
                SoundFx.Play(cmd.Type == CommandType.Build ? SoundFx.Build : SoundFx.Click);
            }
            Version++;
            return r;
        }

        public void ToastMsg(string text, int kind)
        {
            Toasts.Add(new Toast { Text = text, Kind = kind, Until = Time.unscaledTime + (kind == 2 ? 4.5f : 2.8f) });
            if (Toasts.Count > 4) Toasts.RemoveAt(0);
        }

        public void Select(int id)
        {
            Selected = id;
            SelectedExternal = -1;
            if (id >= 0) Build = null;
        }

        public void SelectExternal(int id)
        {
            SelectedExternal = id;
            Selected = -1;
        }

        public void SetBuildMode(BuildMode m)
        {
            Build = m;
            if (m != null) Selected = -1;
            Hover = null;
        }

        public void Open(Panel p, NavTarget arg = null)
        {
            OpenPanel = p;
            PanelArg = arg;
            if (p == Panel.Finance && State != null)
            {
                Sim.TutorialFlag(State, "financeViewed");
                Version++;
            }
        }

        /// <summary>문제 원인·뉴스에서 해당 화면으로 이동</summary>
        public void Navigate(NavTarget nav)
        {
            if (nav == null) return;
            if (nav.Panel == Panel.Building && nav.BuildingId >= 0)
            {
                OpenPanel = Panel.None;
                PanelArg = nav;
                Select(nav.BuildingId);
                FocusRequest = nav.BuildingId;
                return;
            }
            Open(nav.Panel, nav);
        }

        public void SaveSettings() => Settings.Save();
    }
}
