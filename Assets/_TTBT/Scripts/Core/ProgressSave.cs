using System;
using System.Collections.Generic;

namespace TTBT.Core
{
    /// <summary>TDD §5: solved level ids, hint steps used, retries. No cloud, no account. Pure data + JSON.</summary>
    public sealed class ProgressSave
    {
        public sealed class Entry { public int Hints, Undos, Resets, Placements; public long Ms; }
        public readonly Dictionary<string, Entry> Solved = new Dictionary<string, Entry>();
        public float Music = 0.5f, Ambience = 0.6f, Sfx = 0.8f;
        public bool ReduceMotion, UnlockAll;

        public bool IsUnlocked(LevelData d)
        {
            if (UnlockAll || d.Tier == "tutorial") return true;
            if (d.Tier == "mastery") return Solved.ContainsKey("T3");
            if (d.Tier == "blackout") return Solved.ContainsKey("E3");
            return Solved.ContainsKey("M3");
        }

        public void Record(string id, Entry e)
        {
            if (Solved.TryGetValue(id, out var old)) e.Hints = Math.Min(old.Hints, e.Hints); // keep the best (fewest hints)
            Solved[id] = e;
        }

        public string ToJson()
        {
            var solved = new Dictionary<string, object>();
            foreach (var kv in Solved)
                solved[kv.Key] = new Dictionary<string, object> { ["hints"] = kv.Value.Hints, ["undos"] = kv.Value.Undos, ["resets"] = kv.Value.Resets, ["placements"] = kv.Value.Placements, ["ms"] = kv.Value.Ms };
            return MiniJson.Write(new Dictionary<string, object>
            {
                ["version"] = 1, ["solved"] = solved,
                ["settings"] = new Dictionary<string, object> { ["music"] = Music, ["ambience"] = Ambience, ["sfx"] = Sfx, ["reduceMotion"] = ReduceMotion, ["unlockAll"] = UnlockAll }
            });
        }

        /// <summary>QA UR-07: invalid JSON starts fresh and reports it; never throws.</summary>
        public static ProgressSave FromJson(string json, out string notice)
        {
            notice = null; var p = new ProgressSave();
            if (string.IsNullOrWhiteSpace(json)) return p;
            try
            {
                var d = (Dictionary<string, object>)MiniJson.Parse(json);
                if (d.TryGetValue("solved", out var so) && so is Dictionary<string, object> sd)
                    foreach (var kv in sd)
                    {
                        var e = (Dictionary<string, object>)kv.Value;
                        long L(string k) => e.TryGetValue(k, out var v) && v != null ? Convert.ToInt64(v) : 0;
                        p.Solved[kv.Key] = new Entry { Hints = (int)L("hints"), Undos = (int)L("undos"), Resets = (int)L("resets"), Placements = (int)L("placements"), Ms = L("ms") };
                    }
                if (d.TryGetValue("settings", out var st) && st is Dictionary<string, object> s)
                {
                    float F(string k, float def) => s.TryGetValue(k, out var v) && v is double x ? (float)x : def;
                    bool B(string k) => s.TryGetValue(k, out var v) && v is bool b && b;
                    p.Music = F("music", p.Music); p.Ambience = F("ambience", p.Ambience); p.Sfx = F("sfx", p.Sfx);
                    p.ReduceMotion = B("reduceMotion"); p.UnlockAll = B("unlockAll");
                }
            }
            catch (Exception) { notice = "The save file could not be read, so progress starts fresh."; return new ProgressSave(); }
            return p;
        }
    }
}
