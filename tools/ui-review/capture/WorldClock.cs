using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using UnityEngine;

// Only the isolated QA process may advance a world. Never write day or NPC state.
public static class WorldClock
{
    static float Fraction(string phase)
    {
        switch (phase)
        {
            case "night": return .08f;
            case "morning": return .25f;
            case "day": return .5f;
            case "evening": return .82f;
            default: throw new ArgumentException("Expected night, morning, day or evening");
        }
    }

    sealed class Observer
    {
        readonly Func<WorldGameObject, bool> present;
        readonly Func<WorldGameObject, WorldGameObject, string> entrance;
        readonly HashSet<string> known = new HashSet<string>();
        readonly Dictionary<string, WorldGameObject> objects = new Dictionary<string, WorldGameObject>();
        readonly Dictionary<string, State> previous = new Dictionary<string, State>();
        readonly StreamWriter log;
        int lastCount = -1;
        float refreshAt;

        struct State
        {
            public bool found, visible, disabled;
            public string point, zone, closed;
            public float home, onWay;
            public Vector2 position;
            public int instance;
        }

        public Observer(StreamWriter log, Assembly runtime)
        {
            this.log = log;
            // Bind to the actual presence rules of the loaded notebook.
            var locations = runtime.GetType("KeeperAssistantMod.Game.NpcLocations", true);
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            present = (Func<WorldGameObject, bool>)Delegate.CreateDelegate(typeof(Func<WorldGameObject, bool>),
                locations.GetMethod("IsPresent", flags));
            entrance = (Func<WorldGameObject, WorldGameObject, string>)Delegate.CreateDelegate(
                typeof(Func<WorldGameObject, WorldGameObject, string>), locations.GetMethod("EntranceNotice", flags));
            foreach (var npc in MainGame.me.save.known_npcs.npcs)
                if (npc != null && !string.IsNullOrEmpty(npc.npc_id)) known.Add(Canonical(npc.npc_id));
        }

        static string Canonical(string id) { return id == "npc_ms_charm" ? "npc_actress" : id; }

        void Index(string id, WorldGameObject npc)
        {
            if (string.IsNullOrEmpty(id)) return;
            id = Canonical(id);
            if (!id.StartsWith("npc_", StringComparison.Ordinal) && id != "donkey" && id != "talking_skull" && !known.Contains(id)) return;
            WorldGameObject previousObject;
            if (!objects.TryGetValue(id, out previousObject) || previousObject == null || !present(previousObject))
                objects[id] = npc;
        }

        public void Sample(bool boundary)
        {
            var save = MainGame.me.save;
            var clock = TimeOfDay.me;
            float k = clock.GetTimeK();
            if (lastCount != WorldMap.objs.Count || Time.time >= refreshAt || boundary)
            {
                lastCount = WorldMap.objs.Count;
                refreshAt = Time.time + 1;
                objects.Clear();
                foreach (string id in known) objects[id] = null;
                foreach (string id in previous.Keys) objects[id] = null;
                foreach (var npc in WorldMap.objs)
                {
                    if (npc == null || npc.is_player || npc.is_removed || npc.is_dead) continue;
                    Index(npc.obj_id, npc);
                    if (npc.custom_tag != npc.obj_id) Index(npc.custom_tag, npc);
                }
            }
            foreach (var pair in objects)
            {
                var npc = pair.Value;
                var state = new State();
                if (npc != null && !npc.is_removed && !npc.is_dead)
                {
                    state.found = true;
                    state.instance = npc.GetInstanceID();
                    state.visible = present(npc);
                    state.disabled = npc.IsDisabled();
                    state.point = npc.cur_gd_point;
                    state.position = npc.pos;
                    state.zone = npc.GetMyWorldZoneId();
                    state.home = npc.GetParam("is_in_home", 0f);
                    state.onWay = npc.GetParam("on_the_way_now", 0f);
                    state.closed = entrance(MainGame.me.player, npc);
                }
                State last;
                if (!boundary && previous.TryGetValue(pair.Key, out last) && last.instance == state.instance &&
                    last.visible == state.visible && last.disabled == state.disabled && last.point == state.point &&
                    last.home == state.home && last.onWay == state.onWay && last.zone == state.zone && last.closed == state.closed &&
                    last.position.Equals(state.position)) continue;
                previous[pair.Key] = state;
                log.WriteLine(JsonConvert.SerializeObject(new {
                    day = save.day, weekday = save.day_of_week, phase = clock.time_of_day_enum.ToString(),
                    time_of_day = clock.time_of_day, k, npc_id = pair.Key, known = known.Contains(pair.Key),
                    IsPresent = state.visible, IsDisabled = state.disabled, cur_gd_point = state.point,
                    pos = state.found ? new float[] { state.position.x, state.position.y } : null,
                    zone = state.zone, is_in_home = state.home, on_the_way_now = state.onWay, entrance = state.closed,
                    exists = state.found, instance = state.instance, boundary
                }));
            }
            if (boundary || Time.frameCount % 60 == 0) log.Flush();
        }
    }

    public static IEnumerator Run(string output, Assembly scanRuntime, int weekday, string phase)
    {
        bool scan = scanRuntime != null;
        if (!scan && weekday == -1 && string.IsNullOrEmpty(phase)) yield break;
        if (weekday < -1 || weekday > 5) throw new ArgumentOutOfRangeException("weekday");
        var save = MainGame.me.save;
        var clock = TimeOfDay.me;
        int day = save.day;
        float k = clock.GetTimeK();
        int days = weekday < 0 ? 0 : (weekday - save.day_of_week + 6) % 6;
        float targetK = string.IsNullOrEmpty(phase) ? k : Fraction(phase);
        // A frame can cross the requested instant. Repeating the same phase must not advance a full week.
        if (days == 0 && targetK < k)
        {
            if (string.Equals(phase, clock.time_of_day_enum.ToString(), StringComparison.OrdinalIgnoreCase))
                targetK = k;
            else days = weekday < 0 ? 1 : 6;
        }
        double target = scan ? day + 6 + (double)k : day + days + (double)targetK;
        float start = Time.realtimeSinceStartup;
        double progress = day + (double)k;
        float active = start;
        using (var stream = scan ? new StreamWriter(Path.Combine(output, "npc-transitions.jsonl"), false) : null)
        {
            var observer = scan ? new Observer(stream, scanRuntime) : null;
            if (scan) observer.Sample(true);
            try
            {
                while (save.day + (double)clock.GetTimeK() < target - .000001)
                {
                    double secondsLeft = (target - progress) * 450;
                    Time.timeScale = scan || secondsLeft > 4 ? 30f : Mathf.Clamp((float)secondsLeft * 8, 1, 30);
                    yield return null;
                    if (MainGame.me.save != save || MainGame.me.player.is_dead)
                        throw new InvalidOperationException("QA world changed during time advance");
                    double now = save.day + (double)clock.GetTimeK();
                    if (now > progress)
                    {
                        progress = now;
                        active = Time.realtimeSinceStartup;
                    }
                    if (Time.realtimeSinceStartup - active > 12 || Time.realtimeSinceStartup - start > 860)
                        throw new TimeoutException("World clock stalled on day " + save.day + " at " + clock.GetTimeK());
                    if (scan) observer.Sample(false);
                }
            }
            finally { Time.timeScale = 0; }
            if (scan) observer.Sample(true);
            if (!scan && ((weekday >= 0 && save.day_of_week != weekday) ||
                (!string.IsNullOrEmpty(phase) && !string.Equals(phase, clock.time_of_day_enum.ToString(), StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("World clock overshot the requested weekday or phase");
            File.AppendAllText(Path.Combine(output, "world-clock.jsonl"), JsonConvert.SerializeObject(new {
                scan, runtime = scan ? scanRuntime.GetName().Name : null, startDay = day, startK = k, endDay = save.day, endK = clock.GetTimeK(),
                endPhase = clock.time_of_day_enum.ToString(), elapsed = Time.realtimeSinceStartup - start
            }) + "\n");
        }
    }
}
