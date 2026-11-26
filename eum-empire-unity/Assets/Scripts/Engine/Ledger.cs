// 복식부기 원장. 모든 금액 변동은 Post 하나로만 일어나며, 화면의 재무 숫자는 모두 이 원장에서 파생됩니다.
using System;
using System.Collections.Generic;

namespace Eum.Engine
{
    public struct IncomeSummary
    {
        public long Revenue, Cogs, Gross, Opex, Operating, NonOp, Net;
    }

    public struct BalanceSummary
    {
        public long Assets, Liabilities, CapitalStock, Retained, Equity;
    }

    public static class Ledger
    {
        public static readonly Account[] Assets = { Account.Cash, Account.Inventory, Account.InTransit, Account.Land, Account.Buildings, Account.AccumDep };
        public static readonly Account[] Revenues = { Account.Revenue, Account.OtherIncome };
        public static readonly Account[] Expenses =
        {
            Account.Cogs, Account.Wages, Account.Rent, Account.Transport, Account.Marketing, Account.Maintenance,
            Account.Utilities, Account.Depreciation, Account.Interest, Account.Research, Account.OtherLoss,
        };
        public static readonly Account[] Opex =
        {
            Account.Wages, Account.Rent, Account.Transport, Account.Marketing, Account.Maintenance, Account.Utilities, Account.Depreciation, Account.Research,
        };

        public static readonly string[] Label =
        {
            "현금", "재고자산", "운송 중 재고", "토지", "건물·설비", "감가상각누계액", "외상매입금", "차입금", "자본금",
            "매출", "영업외수익", "매출원가", "인건비", "임대료", "운송비", "마케팅비", "유지비", "전력비", "감가상각비", "이자비용", "연구개발비", "영업외손실",
        };

        const int JournalKeep = 400;

        public static bool IsPl(Account a) => a >= Account.Revenue;

        public static JournalLine L(Account a, long amount) => new JournalLine(a, amount);

        /// <summary>분개 기록. 대차 합이 0이 아니면 예외. 현금 분개는 현금흐름 구분이 필수.</summary>
        public static void Post(GameState s, Company c, string memo, CashFlow cf, int buildingId, params JournalLine[] lines)
        {
            var nonZero = new List<JournalLine>();
            long sum = 0;
            bool touchesCash = false;
            long cashAmount = 0;
            foreach (var l in lines)
            {
                if (l.Amount == 0) continue;
                nonZero.Add(l);
                sum += l.Amount;
                if (l.Account == Account.Cash) { touchesCash = true; cashAmount += l.Amount; }
            }
            if (nonZero.Count == 0) return;
            if (sum != 0) throw new InvalidOperationException($"대차 불일치({sum}): {memo}");
            if (touchesCash && cf == CashFlow.None) throw new InvalidOperationException($"현금흐름 구분 누락: {memo}");
            EnsureMonth(s, c);
            foreach (var l in nonZero)
            {
                c.Ledger[(int)l.Account] += l.Amount;
                c.Month.Delta[(int)l.Account] += l.Amount;
            }
            if (touchesCash) c.Month.Cf[(int)cf] += cashAmount;
            c.Month.CashEnd = c.Cash;
            if (buildingId >= 0)
            {
                var b = StateUtil.GetBuilding(s, buildingId);
                if (b != null)
                    foreach (var l in nonZero)
                        if (IsPl(l.Account)) b.PlMonth[(int)l.Account] += l.Amount;
            }
            c.Journal.Add(new JournalEntry { Id = s.NextId++, Day = s.Day, Memo = memo, Lines = nonZero, BuildingId = buildingId, Cf = touchesCash ? cf : CashFlow.None });
            if (c.Journal.Count > JournalKeep) c.Journal.RemoveRange(0, c.Journal.Count - JournalKeep);
        }

        public static void Post(GameState s, Company c, string memo, params JournalLine[] lines) => Post(s, c, memo, CashFlow.None, -1, lines);

        static void EnsureMonth(GameState s, Company c)
        {
            int mi = Calendar.MonthIndex(s.Day);
            if (c.Month.Index != mi)
            {
                CloseMonth(c);
                c.Month = new MonthRecord { Index = mi, CashEnd = c.Cash };
            }
        }

        public static void CloseMonth(Company c)
        {
            if (c.Month.Closed) return;
            c.Month.Closed = true;
            c.Month.CashEnd = c.Cash;
            c.History.Add(c.Month);
            if (c.History.Count > 120) c.History.RemoveAt(0);
        }

        public static void StartNextMonth(GameState s, Company c, int nextIndex)
        {
            CloseMonth(c);
            c.Month = new MonthRecord { Index = nextIndex, CashEnd = c.Cash };
            foreach (var b in s.Buildings)
            {
                if (b.Owner != c.Id) continue;
                b.PlLast = b.PlMonth;
                b.PlMonth = Accounts.New();
            }
        }

        public static IncomeSummary Income(long[] d)
        {
            if (d == null) d = Accounts.New();
            var r = new IncomeSummary();
            r.Revenue = -d[(int)Account.Revenue];
            r.Cogs = d[(int)Account.Cogs];
            r.Gross = r.Revenue - r.Cogs;
            foreach (var a in Opex) r.Opex += d[(int)a];
            r.Operating = r.Gross - r.Opex;
            r.NonOp = -d[(int)Account.OtherIncome] - d[(int)Account.OtherLoss] - d[(int)Account.Interest];
            r.Net = r.Operating + r.NonOp;
            return r;
        }

        public static BalanceSummary Balance(Company c)
        {
            var l = c.Ledger;
            var r = new BalanceSummary();
            foreach (var a in Assets) r.Assets += l[(int)a];
            r.Liabilities = -(l[(int)Account.Payables] + l[(int)Account.Loans]);
            r.CapitalStock = -l[(int)Account.Capital];
            long pl = 0;
            foreach (var a in Revenues) pl += l[(int)a];
            foreach (var a in Expenses) pl += l[(int)a];
            r.Retained = -pl;
            r.Equity = r.CapitalStock + r.Retained;
            return r;
        }

        public static long TrialBalance(Company c)
        {
            long s = 0;
            foreach (var v in c.Ledger) s += v;
            return s;
        }

        public static long CompanyValue(Company c)
        {
            var bs = Balance(c);
            int n = Math.Min(3, c.History.Count);
            double avg = 0;
            for (int i = c.History.Count - n; i < c.History.Count; i++) avg += Income(c.History[i].Delta).Net;
            if (n > 0) avg /= n;
            return (long)Math.Round(bs.Equity + Math.Max(0, avg) * Engine.Balance.ValueEarningsMultiple);
        }
    }
}
