// 저장 데이터 포맷: 버전·체크섬·상태 전체(JSON). 저장 위치(파일)와 무관한 순수 함수입니다.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

namespace Eum.Engine
{
    public sealed class SaveMeta
    {
        public string Slot;
        public string CompanyName;
        public int Day;
        public long Cash;
        public GameMode Mode;
        public long SavedAt;
    }

    public sealed class LoadResult
    {
        public bool Ok;
        public string Error;
        public GameState State;
        public int MigratedFrom = -1;
        public string Warning;
    }

    public static class SaveFormat
    {
        public const string Format = "eum-empire-save";

        /// <summary>공개 필드만 저장(계산용 속성·정적 데이터 제외)</summary>
        sealed class FieldsOnlyResolver : DefaultContractResolver
        {
            protected override List<MemberInfo> GetSerializableMembers(Type t) =>
                t.GetFields(BindingFlags.Public | BindingFlags.Instance).Cast<MemberInfo>().ToList();

            protected override JsonProperty CreateProperty(MemberInfo member, MemberSerialization ms)
            {
                var p = base.CreateProperty(member, ms);
                p.Readable = true;
                p.Writable = true;
                return p;
            }
        }

        public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
        {
            ContractResolver = new FieldsOnlyResolver(),
            NullValueHandling = NullValueHandling.Include,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            Formatting = Formatting.None,
            FloatFormatHandling = FloatFormatHandling.String,
        };

        public static string Fnv1a(string str)
        {
            uint h = 0x811c9dc5;
            foreach (char ch in str)
            {
                h ^= ch;
                h = unchecked(h * 0x01000193);
            }
            return h.ToString("x8");
        }

        public static string StateJson(GameState s) => JsonConvert.SerializeObject(s, Settings);

        /// <summary>날짜처럼 보이는 문자열을 DateTime으로 바꾸지 않는 파서(체크섬 일관성)</summary>
        public static JToken Parse(string text)
        {
            using (var reader = new JsonTextReader(new System.IO.StringReader(text)) { DateParseHandling = DateParseHandling.None, FloatParseHandling = FloatParseHandling.Double })
            {
                var t = JToken.ReadFrom(reader);
                while (reader.Read()) { if (reader.TokenType != JsonToken.Comment) throw new JsonReaderException("추가 데이터"); }
                return t;
            }
        }

        public static SaveMeta Meta(GameState s, string slot, long savedAt)
        {
            var me = StateUtil.Player(s);
            return new SaveMeta { Slot = slot, CompanyName = me.Name, Day = s.Day, Cash = me.Cash, Mode = s.Mode, SavedAt = savedAt };
        }

        public static string Serialize(GameState s, string slot, long savedAt)
        {
            string stateJson = StateJson(s);
            var file = new JObject
            {
                ["format"] = Format,
                ["saveVersion"] = Sim.SaveVersion,
                ["savedAt"] = savedAt,
                ["checksum"] = Fnv1a(stateJson),
                ["meta"] = Parse(JsonConvert.SerializeObject(Meta(s, slot, savedAt), Settings)),
                ["state"] = Parse(stateJson),
            };
            return file.ToString(Formatting.None);
        }

        /// <summary>이전 버전을 현재 버전으로 변환. 버전마다 함수 하나씩 추가합니다.</summary>
        static readonly Dictionary<int, Func<JObject, JObject>> Migrations = new Dictionary<int, Func<JObject, JObject>>
        {
            // 0 → 1: 프로토타입 저장 형식. 누락 필드를 기본값으로 채움
            [0] = s =>
            {
                if (s["DemandCarry"] == null) s["DemandCarry"] = new JObject();
                if (s["Objectives"] == null) s["Objectives"] = new JArray();
                s["SaveVersion"] = 1;
                return s;
            },
        };

        public static LoadResult Deserialize(string text)
        {
            JObject raw;
            try { raw = Parse(text) as JObject; }
            catch { raw = null; }
            if (raw == null) return new LoadResult { Error = "저장 파일을 읽을 수 없습니다(JSON 형식 오류)." };
            if ((string)raw["format"] != Format || raw["saveVersion"]?.Type != JTokenType.Integer || !(raw["state"] is JObject stateObj))
                return new LoadResult { Error = "EUM BUSINESS EMPIRE 3D 저장 파일이 아닙니다." };
            int v = (int)raw["saveVersion"];
            if (v > Sim.SaveVersion) return new LoadResult { Error = $"더 새로운 버전(v{v})에서 만든 저장입니다. 게임을 업데이트하세요." };
            string warning = null;
            string checksum = (string)raw["checksum"];
            if (checksum != null && Fnv1a(stateObj.ToString(Formatting.None)) != checksum)
                warning = "체크섬이 일치하지 않습니다. 파일이 수정되었거나 손상되었을 수 있습니다.";
            int from = v;
            while (v < Sim.SaveVersion)
            {
                if (!Migrations.TryGetValue(v, out var m)) return new LoadResult { Error = $"v{v} 저장 데이터를 변환할 수 없습니다." };
                stateObj = m(stateObj);
                v++;
            }
            GameState s;
            try { s = stateObj.ToObject<GameState>(JsonSerializer.Create(Settings)); }
            catch (Exception e) { return new LoadResult { Error = $"저장 데이터 손상: {e.Message}" }; }
            string problem = Validate(s);
            if (problem != null) return new LoadResult { Error = $"저장 데이터 손상: {problem}" };
            return new LoadResult { Ok = true, State = s, MigratedFrom = from != Sim.SaveVersion ? from : -1, Warning = warning };
        }

        public static string Validate(GameState s)
        {
            if (s == null) return "상태 없음";
            if (s.Map == null || s.Map.Tiles == null || s.Map.Tiles.Length != s.Map.Size * s.Map.Size) return "지도 데이터 오류";
            if (s.Companies == null || s.Buildings == null || s.Contracts == null || s.Shipments == null || s.Externals == null || s.Districts == null) return "목록 누락";
            if (!s.Companies.Any(c => c.IsPlayer)) return "플레이어 회사 없음";
            foreach (var c in s.Companies)
            {
                if (c.Ledger == null || c.Ledger.Length != Accounts.Count) return $"회사 {c.Name} 원장 오류";
                if (Ledger.TrialBalance(c) != 0) return $"회사 {c.Name} 대차 불일치";
            }
            foreach (var b in s.Buildings)
            {
                if (b.Inv == null || b.Inv.Length != Products.Count) return "건물 데이터 오류";
                foreach (var lot in b.Inv) if (lot != null && lot.Qty < 0) return $"{b.Name} 재고 수량 오류";
            }
            if (s.Market == null || s.Market.Length != Products.Count) s.Market = new List<MarketDay>[Products.Count];
            if (s.DemandCarry == null) s.DemandCarry = new Dictionary<string, double>();
            return null;
        }
    }
}
