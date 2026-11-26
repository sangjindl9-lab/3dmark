// 저장 슬롯: Application.persistentDataPath/saves/{슬롯}.json (자동 1개 + 수동 5개)
// 내보내기·가져오기: 내 문서/EUM Empire 폴더(없으면 persistentDataPath/exports)
using System;
using System.Collections.Generic;
using System.IO;
using Eum.Engine;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Eum.Game
{
    public static class SaveStore
    {
        public static readonly string[] Slots = { "auto", "slot1", "slot2", "slot3", "slot4", "slot5" };

        public static string Label(string slot) => slot == "auto" ? "자동 저장" : "슬롯 " + slot.Substring(4);

        static string Dir
        {
            get
            {
                string d = Path.Combine(Application.persistentDataPath, "saves");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string ExportDir
        {
            get
            {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string d = string.IsNullOrEmpty(docs) ? Path.Combine(Application.persistentDataPath, "exports") : Path.Combine(docs, "EUM Empire");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>성공하면 null, 실패하면 오류 메시지</summary>
        public static string Save(GameState s, string slot)
        {
            try
            {
                string path = Path.Combine(Dir, slot + ".json");
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, SaveFormat.Serialize(s, slot, Now()));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path); // 쓰는 도중 꺼져도 기존 저장이 깨지지 않도록 임시 파일 후 교체
                return null;
            }
            catch (Exception e) { return e.Message; }
        }

        public static LoadResult Load(string slot)
        {
            string path = Path.Combine(Dir, slot + ".json");
            if (!File.Exists(path)) return new LoadResult { Error = "빈 슬롯입니다" };
            try { return SaveFormat.Deserialize(File.ReadAllText(path)); }
            catch (Exception e) { return new LoadResult { Error = e.Message }; }
        }

        public static void Delete(string slot)
        {
            string path = Path.Combine(Dir, slot + ".json");
            if (File.Exists(path)) File.Delete(path);
        }

        /// <summary>슬롯별 요약(파일을 읽어 meta만 사용)</summary>
        public static Dictionary<string, SaveMeta> List()
        {
            var r = new Dictionary<string, SaveMeta>();
            foreach (var slot in Slots)
            {
                string path = Path.Combine(Dir, slot + ".json");
                if (!File.Exists(path)) continue;
                try
                {
                    var meta = SaveFormat.Parse(File.ReadAllText(path))["meta"];
                    if (meta != null) r[slot] = meta.ToObject<SaveMeta>(Newtonsoft.Json.JsonSerializer.Create(SaveFormat.Settings));
                }
                catch { /* 손상 파일은 목록에서 제외 */ }
            }
            return r;
        }

        public static string Export(GameState s)
        {
            var me = StateUtil.Player(s);
            string path = Path.Combine(ExportDir, $"eum-empire-{me.Name}-day{s.Day}.json");
            File.WriteAllText(path, SaveFormat.Serialize(s, "export", Now()));
            return path;
        }

        public static string[] ImportCandidates()
        {
            var files = new List<string>(Directory.GetFiles(ExportDir, "*.json"));
            files.Sort((a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
            return files.ToArray();
        }

        public static LoadResult Import(string path)
        {
            try { return SaveFormat.Deserialize(File.ReadAllText(path)); }
            catch (Exception e) { return new LoadResult { Error = e.Message }; }
        }
    }
}
