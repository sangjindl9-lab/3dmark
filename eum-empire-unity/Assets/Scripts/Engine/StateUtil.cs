// 상태 조회·뉴스 기록 공통 함수
using System.Collections.Generic;

namespace Eum.Engine
{
    public static class StateUtil
    {
        const int NewsKeep = 250;

        public static Company GetCompany(GameState s, string id)
        {
            foreach (var c in s.Companies) if (c.Id == id) return c;
            throw new KeyNotFoundException($"회사 없음: {id}");
        }

        public static Company Player(GameState s)
        {
            foreach (var c in s.Companies) if (c.IsPlayer) return c;
            return null;
        }

        public static Building GetBuilding(GameState s, int id)
        {
            foreach (var b in s.Buildings) if (b.Id == id) return b;
            return null;
        }

        public static ExternalParty GetExternal(GameState s, int id)
        {
            foreach (var e in s.Externals) if (e.Id == id) return e;
            return null;
        }

        public static string PartyName(GameState s, PartyRef p)
        {
            if (p.Kind == PartyKind.Building) return GetBuilding(s, p.Id)?.Name ?? "(철거된 건물)";
            return GetExternal(s, p.Id)?.Name ?? "(알 수 없음)";
        }

        public static void AddNews(GameState s, NewsKind kind, string text, string companyId = null, NavTarget nav = null)
        {
            s.News.Add(new NewsItem { Id = s.NextId++, Day = s.Day, Kind = kind, Text = text, CompanyId = companyId, Nav = nav });
            if (s.News.Count > NewsKeep) s.News.RemoveRange(0, s.News.Count - NewsKeep);
        }

        /// <summary>오늘의 건물 통계(없으면 생성, 최근 30일 보관)</summary>
        public static DayStat TodayStat(GameState s, Building b)
        {
            if (b.Hist.Count > 0 && b.Hist[b.Hist.Count - 1].Day == s.Day) return b.Hist[b.Hist.Count - 1];
            var st = new DayStat { Day = s.Day };
            b.Hist.Add(st);
            if (b.Hist.Count > 30) b.Hist.RemoveAt(0);
            return st;
        }

        public static List<Building> CompanyBuildings(GameState s, string id, BuildingType? type = null)
        {
            var list = new List<Building>();
            foreach (var b in s.Buildings) if (b.Owner == id && (type == null || b.Type == type)) list.Add(b);
            return list;
        }

        /// <summary>최근 n일 합계</summary>
        public static int SumHist(Building b, System.Func<DayStat, int[]> sel, ProductId p, int days = 7)
        {
            int sum = 0;
            for (int i = System.Math.Max(0, b.Hist.Count - days); i < b.Hist.Count; i++) sum += sel(b.Hist[i])[(int)p];
            return sum;
        }
    }
}
