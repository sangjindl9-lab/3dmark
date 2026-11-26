// 게임 시계: 실제 경과 시간(초)을 처리할 게임 일수로 변환합니다.
// 경제 계산은 하루 단위로만 진행되며, 배속은 "하루를 얼마나 자주 처리하는가"만 바꿉니다.
using System;

namespace Eum.Engine
{
    public sealed class GameClock
    {
        /// <summary>1배속에서 하루가 걸리는 실제 시간(초)</summary>
        public const double SecondsPerDay1x = 1.2;
        /// <summary>한 프레임에서 최대 처리 일수(느린 PC에서 화면이 멈추지 않도록)</summary>
        public const int MaxDaysPerFrame = 4;

        /// <summary>0(정지), 1, 2, 4</summary>
        public int Speed;
        /// <summary>0~1: 하루 안의 진행 비율(배송 트럭 위치 보간용, 경제 계산에는 쓰지 않음)</summary>
        public double Fraction;

        public int Tick(double dtSeconds)
        {
            if (Speed == 0) return 0;
            double dt = Math.Min(dtSeconds, 0.25); // 창 전환 등 큰 공백은 잘라냄
            Fraction += dt * Speed / SecondsPerDay1x;
            int days = (int)Math.Floor(Fraction);
            if (days > MaxDaysPerFrame) { days = MaxDaysPerFrame; Fraction = MaxDaysPerFrame; }
            Fraction -= days;
            return days;
        }
    }
}
