using System.Collections.Generic;
using Mirror;
using UnityEngine;

// Where my kills lie: the server tells the killer where the body fell (KillMarkMsg). While the soldier is down the cross
// sits there; at their respawn the body becomes a Corpse and the cross follows it; when that body has sunk away
// (Corpse.Lifetime), the cross goes too. A soldier that gets up where it fell (no body left) loses its cross.
// Drawn by MiniMap (mini-map) and MapScreen (the big map).
public static class KillMarks
{
    public class Mark
    {
        public uint victim; public Vector3 pos; public float at, aliveAt = -1f;
        public Corpse body; public bool linked;
    }

    public static readonly List<Mark> All = new List<Mark>();
    public static readonly Color Color = new Color32(232, 84, 66, 255);
    static int _frame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); _frame = -1; }

    public static void Add(uint victim, Vector3 pos)
    {
        All.RemoveAll(m => m.victim == victim && !m.linked);     // an older body of theirs keeps its own cross
        All.Add(new Mark { victim = victim, pos = pos, at = Time.time });
    }

    /// <summary>Follow the bodies (once a frame, whoever asks first).</summary>
    public static void Tick()
    {
        if (_frame == Time.frameCount) return;
        _frame = Time.frameCount;
        if (!NetworkClient.active) { All.Clear(); return; }
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var m = All[i];
            if (m.linked)
            {
                if (m.body == null) { All.RemoveAt(i); continue; }      // the body has sunk away
                m.pos = m.body.transform.position;
                continue;
            }
            foreach (var c in Corpse.Bodies)
                if (c != null && c.Of == m.victim && c.Made >= m.at - 0.1f) { m.body = c; m.linked = true; m.pos = c.transform.position; break; }
            if (m.linked) continue;

            NetworkClient.spawned.TryGetValue(m.victim, out var ni);
            var h = ni != null ? ni.GetComponent<Health>() : null;
            if (h == null) { All.RemoveAt(i); continue; }               // left the match: their body went with them
            if (h.IsDead) { m.aliveAt = -1f; continue; }
            if (m.aliveAt < 0f) m.aliveAt = Time.time;
            if (Time.time - m.aliveAt > 1.5f) All.RemoveAt(i);          // up again and no body was left behind
        }
    }
}
