using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// What the bots do: samples every second (how they move, what they are busy with, whether their cover really hides them)
// and pictures of them in cover, looking over it, hiding and sprinting: battle_bots_*.jpg
public static partial class BattlePlayTest
{
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Bots")] static void BotsMenu() => Begin("bots");

    static readonly Dictionary<string, int> _doing = new Dictionary<string, int>(), _pace = new Dictionary<string, int>();
    static int _samples, _downs, _hidden;

    static void Count(Dictionary<string, int> d, string k) { d.TryGetValue(k, out int n); d[k] = n + 1; }

    static void BotSample()
    {
        foreach (var b in Object.FindObjectsByType<BotBrain>())
        {
            var me = b.GetComponent<PlayerScore>(); if (me == null || me.Dead) continue;
            float v = b.GetComponent<NavMeshAgent>().velocity.magnitude;
            _samples++; Count(_doing, b.Doing);
            Count(_pace, v < 0.3f ? (b.Crouched ? "crouched still" : "standing still") : b.Crouched ? "crouch-walk" : v > 5f ? "sprint" : v > 3f ? "run" : "walk");
            if (!b.Doing.EndsWith(" down") || v > 0.3f) continue;
            _downs++;
            var c = b.GetComponent<Collider>().bounds;
            bool seen = PlayerScore.All.Any(p => p != null && !p.Dead && Match.Enemies(me, p) && Vector3.Distance(p.transform.position, c.center) < 40f
                && Open(p.transform.position + Vector3.up * (p.IsBot ? 0.7f : 1.7f), c.center));
            if (!seen) _hidden++;
        }
    }

    // nothing but soldiers in between
    static bool Open(Vector3 a, Vector3 b) => !Physics.Linecast(a, b, out var h, ~(1 << 2), QueryTriggerInteraction.Ignore) || h.collider.GetComponentInParent<Health>() != null;

    static string Shares(Dictionary<string, int> d) => string.Join(", ", d.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {100f * k.Value / Mathf.Max(1, _samples):0}%"));

    static string BotReport()
    {
        string s = $"bots, {_samples} looks: {Shares(_pace)} | {Shares(_doing)} | in cover out of sight of every enemy {100f * _hidden / Mathf.Max(1, _downs):0}% of {_downs} | stuck helped {BotBrain.Unstuck}, moved aside {BotBrain.Warped}, ran from grenades {BotBrain.Fled}";
        _doing.Clear(); _pace.Clear(); _samples = _downs = _hidden = 0; BotBrain.Unstuck = BotBrain.Warped = BotBrain.Fled = 0;
        return s;
    }

    static IEnumerator Bots()
    {
        _keepAlive = true;
        var go = new GameObject("BotCam"); var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.fieldOfView = 55f;
        string[] want = { "Fight down", "Fight up", "Hide down", "Fight run", "Bound down", "Hunt", "Search", "Hide run" };
        var got = new Dictionary<string, int>(); int n = 0;
        for (int t = 0; t < 420 && n < 24; t++)
        {
            yield return 0.35f; if (t % 3 == 0) BotSample();
            foreach (var b in Object.FindObjectsByType<BotBrain>().OrderBy(_ => Random.value))
            {
                string d = b.Doing; got.TryGetValue(d, out int have);
                if (b.GetComponent<PlayerScore>().Dead || !want.Contains(d) || have >= (d.StartsWith("Fight") ? 5 : 2)) continue;
                var at = b.GetComponent<Collider>().bounds.center;
                // a clear view from the side, the enemy to the right or left
                Vector3 eye = default; bool ok = false;
                foreach (float a in new[] { 75f, -75f, 110f, -110f, 45f, -45f })
                {
                    eye = at + Quaternion.Euler(0f, a, 0f) * b.transform.forward * 5f + Vector3.up * 1.6f;
                    if (Open(eye, at) && !Physics.CheckSphere(eye, 0.3f)) { ok = true; break; }
                }
                if (!ok) continue;
                go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye));
                Render(cam, 960, 640, true, "battle_bots_" + n.ToString("00")); Log($"picture {n:00}: {b.Info}");
                got[d] = have + 1; n++;
                break;
            }
        }
        Object.Destroy(go);
        Log(BotReport());
    }
}
