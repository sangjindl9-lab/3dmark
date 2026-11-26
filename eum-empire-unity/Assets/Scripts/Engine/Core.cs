// 난수·화폐·달력 공통 규칙
using System;

namespace Eum.Engine
{
    /// <summary>시드 난수(mulberry32). 상태는 GameState.Rng 정수 하나로 저장됩니다.</summary>
    public static class Rng
    {
        public static double Next(ref uint state)
        {
            unchecked
            {
                state += 0x6D2B79F5u;
                uint t = state;
                t = (t ^ (t >> 15)) * (t | 1u);
                t ^= t + (t ^ (t >> 7)) * (t | 61u);
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        public static double Next(GameState s) => Next(ref s.Rng);

        /// <summary>렌더링·장식 전용 독립 난수(경제 상태와 무관)</summary>
        public static Func<double> Local(int seed)
        {
            uint st = unchecked((uint)seed);
            return () => Next(ref st);
        }
    }

    /// <summary>
    /// 화폐·수량 규칙
    /// - 금액은 원 단위 정수(long). 비율 계산 결과는 반올림(0.5는 0에서 먼 쪽).
    /// - 수량은 정수. 생산·출하·판매 가능량은 내림.
    /// </summary>
    public static class Money
    {
        public static long Round(double x)
        {
            if (double.IsNaN(x) || double.IsInfinity(x)) throw new InvalidOperationException($"금액 계산 오류: {x}");
            return (long)Math.Round(x, MidpointRounding.AwayFromZero);
        }

        public static string Won(long x)
        {
            string sign = x < 0 ? "-" : "";
            long a = Math.Abs(x);
            if (a >= 100_000_000)
            {
                double eok = a / 100_000_000.0;
                return sign + (eok >= 100 ? eok.ToString("0") : eok.ToString("0.00")) + "억원";
            }
            if (a >= 10_000) return sign + Math.Round(a / 10_000.0, MidpointRounding.AwayFromZero).ToString("#,0") + "만원";
            return sign + a.ToString("#,0") + "원";
        }

        public static string Num(double x, int digits = 0) => x.ToString(digits == 0 ? "#,0" : "#,0." + new string('#', digits));
    }

    /// <summary>고정 달력: 1년 = 12개월, 1개월 = 30일</summary>
    public static class Calendar
    {
        public static int MonthIndex(int day) => day / Balance.DaysPerMonth;
        public static int DayOfMonth(int day) => day % Balance.DaysPerMonth + 1;
        public static bool IsMonthEnd(int day) => day % Balance.DaysPerMonth == Balance.DaysPerMonth - 1;

        public static string Date(int day)
        {
            int m = MonthIndex(day);
            return $"{Balance.StartYear + m / Balance.MonthsPerYear}년 {m % Balance.MonthsPerYear + 1}월 {DayOfMonth(day)}일";
        }

        public static string Month(int index) => $"{Balance.StartYear + index / Balance.MonthsPerYear}.{index % Balance.MonthsPerYear + 1:00}";
    }
}
