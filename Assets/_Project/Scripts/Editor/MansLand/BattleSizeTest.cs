using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

// Do the 2 m tall soldiers (SoldierBody.Size) fit into the map? The player's capsule is walked into every place under a
// roof (houses, bunkers, towers, the church, boats) once with the old size (1.8 m) and once with the size of now; the
// feet of the bots are measured against the ground; a soldier is photographed in the doors (size_*.jpg).
public static partial class BattlePlayTest
{
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Body Size")] static void SizeMenu() => Begin("size");

    static IEnumerator Size()
    {
        _keepAlive = true;
        yield return 8f;
        var body = Me.GetComponent<SoldierBody>(); var cc = Me.GetComponent<CharacterController>(); var cam = Camera.main;
        Put(BattleMap.PointSpots(2)[0]); yield return 2.5f;
        Vector3 feet = Me.transform.position;
        Log($"player: capsule {cc.height:F2} m high, radius {cc.radius:F2}; eyes {cam.transform.position.y - feet.y:F2} m, names hang at {body.AboveHead.y - feet.y:F2} m");
        var off = new List<float>(); var top = new List<float>(); var hit = new List<float>(); var cap = new List<float>();
        for (int k = 0; k < 12; k++)
        {
            foreach (var b in Object.FindObjectsByType<BotBrain>())
            {
                var sb = b.GetComponent<SoldierBody>(); if (sb == null || sb.Anim == null || b.Crouched || b.GetComponent<Health>().IsDead) continue;
                if (!Physics.Raycast(b.transform.position, Vector3.down, out var g, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore) || g.normal.y < 0.97f) continue;
                off.Add(sb.Anim.transform.position.y - g.point.y); top.Add(sb.AboveHead.y - g.point.y);
                var c = b.GetComponent<CapsuleCollider>().bounds; cap.Add(c.max.y - g.point.y);
                var h = b.GetComponentsInChildren<Hitbox>().FirstOrDefault(x => x.isHead); if (h != null) hit.Add(h.transform.position.y - g.point.y);
            }
            yield return 0.5f;
        }
        string Mid(List<float> l) { if (l.Count == 0) return "-"; l.Sort(); return $"{l[l.Count / 2]:F2} (from {l[l.Count / 20]:F2} to {l[l.Count - 1 - l.Count / 20]:F2})"; }
        Log($"bots ({off.Count} looks): feet above the ground {Mid(off)} m, capsule top {Mid(cap)}, head hitbox {Mid(hit)}, names hang at {Mid(top)}");
        var dummy = Object.FindObjectsByType<SoldierBody>().FirstOrDefault(s => s.GetComponent<BotBrain>() == null && s.GetComponent<PlayerMotor>() == null && s.GetComponent<NetworkIdentity>() != null);
        Log(dummy != null ? $"dummy is there at {dummy.transform.position:F1}, names hang at {dummy.AboveHead.y - dummy.Anim.transform.position.y:F2} m" : "NO dummy");

        // every place under a roof
        var t = NavMesh.CalculateTriangulation(); var rooms = new List<(Vector3 p, string name)>(); var main = BattleMap.PointSpots(2)[0];
        for (int i = 0; i < t.indices.Length; i += 3)
        {
            Vector3 a = t.vertices[t.indices[i]], b = t.vertices[t.indices[i + 1]], c = t.vertices[t.indices[i + 2]];
            if (Vector3.Cross(b - a, c - a).magnitude < 0.8f || !NavMesh.SamplePosition((a + b + c) / 3f, out var h, 1f, NavMesh.AllAreas)) continue;
            if (!Physics.Raycast(h.position + Vector3.up * 0.5f, Vector3.up, out var r, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            if (rooms.Any(q => (q.p - h.position).sqrMagnitude < 12f)) continue;
            rooms.Add((h.position, r.collider.transform.parent != null ? r.collider.transform.parent.name + "/" + r.collider.name : r.collider.name));
        }
        yield return 0.2f;
        var ways = new List<(List<Vector3> w, string name)>(); var path = new NavMeshPath();
        foreach (var r in rooms)
        {
            if (!NavMesh.CalculatePath(main, r.p, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            var w = new List<Vector3>(); float len = 0f; var cs = path.corners;
            for (int i = cs.Length - 1; i >= 0; i--) { w.Insert(0, cs[i]); if (i < cs.Length - 1) len += Vector3.Distance(cs[i], cs[i + 1]); if (len > 16f) break; }
            if (w.Count > 1) ways.Add((w, r.name));
        }
        yield return 0.2f;
        Log($"{rooms.Count} places under a roof, {ways.Count} with a path");
        float H = cc.height, R = cc.radius, S = cc.stepOffset; var failed = new List<int>[2];
        Vector3 home = Me.transform.position;
        for (int pass = 0; pass < 2; pass++)
        {
            failed[pass] = new List<int>();
            for (int i = 0; i < ways.Count; i++)
            {
                cc.height = pass == 0 ? 1.8f : H; cc.radius = pass == 0 ? 0.3f : R; cc.stepOffset = pass == 0 ? 0.3f : S; cc.center = Vector3.up * cc.height * 0.5f;
                if (!WalkIn(cc, ways[i].w, out Vector3 at))
                {
                    failed[pass].Add(i);
                    if (pass == 1 && !failed[0].Contains(i))
                        Log($"   too big for {ways[i].name} at {at:F1}: " + string.Join(", ", Physics.OverlapCapsule(at + Vector3.up * (R + 0.1f), at + Vector3.up * (H - R + 0.1f), R + 0.1f, ~(1 << 2), QueryTriggerInteraction.Ignore).Where(x => x != cc && !x.transform.IsChildOf(cc.transform)).Select(x => x.name).Distinct()));
                }
                if (i % 25 == 24) { cc.height = H; cc.radius = R; cc.stepOffset = S; cc.center = Vector3.up * H * 0.5f; yield return 0.02f; }
            }
            cc.height = H; cc.radius = R; cc.stepOffset = S; cc.center = Vector3.up * H * 0.5f;
        }
        Log($"walked into {ways.Count} rooms: 1.8 m soldier stuck {failed[0].Count} times, {H:F1} m soldier {failed[1].Count} times, new trouble {failed[1].Count(i => !failed[0].Contains(i))}");
        Put(home); yield return 1f;

        // a soldier in the doors, as tall as they come
        var go = new GameObject("SizeCam"); var sc = go.AddComponent<Camera>(); sc.CopyFrom(cam); sc.targetTexture = null; sc.enabled = false; sc.fieldOfView = 55f; sc.nearClipPlane = 0.05f;
        var d1 = sc.GetUniversalAdditionalCameraData(); var d0 = cam.GetComponent<UniversalAdditionalCameraData>(); d1.renderPostProcessing = true; d1.volumeLayerMask = d0.volumeLayerMask; d1.antialiasing = d0.antialiasing;
        var man = new GameObject("SizeMan"); man.SetActive(false); var ms = man.AddComponent<SoldierBody>(); ms.standalone = true; ms.team = 0; ms.variant = 0; ms.weapon = WeaponCatalog.I.primaries[0]; man.SetActive(true);
        int shots = 0, doors = 0, under2 = 0, under218 = 0; var kinds = new HashSet<string>();
        foreach (var w in ways)
        {
            string kind = w.name.Split('/').Last().Split('_')[0] + w.name.Split('/').First();
            // the door: the lowest place on the way in, with a wall on both sides
            Vector3 door = Vector3.zero, dir = Vector3.forward; float low = 9f;
            for (int i = 0; i + 1 < w.w.Count; i++)
                for (float s = 0f; s < Vector3.Distance(w.w[i], w.w[i + 1]); s += 0.08f)
                {
                    Vector3 p = Vector3.MoveTowards(w.w[i], w.w[i + 1], s);
                    if (!Physics.Raycast(p + Vector3.up * 1f, Vector3.down, out var g, 2.5f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    if (!Physics.Raycast(g.point + Vector3.up * 0.5f, Vector3.up, out var r, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    Vector3 d = Flat(w.w[i + 1] - w.w[i]), q = g.point + Vector3.up * 1.2f, side = Vector3.Cross(Vector3.up, d);
                    if (!Physics.Raycast(q, side, 1.1f, ~(1 << 2), QueryTriggerInteraction.Ignore) || !Physics.Raycast(q, -side, 1.1f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    if (r.point.y - g.point.y < low) { low = r.point.y - g.point.y; door = g.point; dir = d; }
                }
            if (low > 8f) continue;
            doors++; if (low < 2f) under2++; else if (low < 2.18f) under218++;
            if (kinds.Contains(kind) || shots >= 10 || low > 2.5f) continue;
            Vector3 eye = door - dir * 3.4f + Vector3.up * 1.5f;
            if (Physics.Linecast(eye, door - dir * 0.3f + Vector3.up * 1.4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
            kinds.Add(kind);
            man.transform.SetPositionAndRotation(door, Quaternion.LookRotation(-dir)); go.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(door + Vector3.up * 1.15f - eye));
            yield return 0.6f;
            Render(sc, 900, 900, true, "size_door" + shots); Log($"door {shots}: {w.name} at {door:F1}, {low:F2} m high"); shots++;
        }
        Log($"{doors} doors on these ways: {under2} lower than 2 m, {under218} between 2 m and 2.18 m");
        Object.Destroy(man); Object.Destroy(go);
        // the own view: straight on and down to the feet
        Shot("size_view"); yield return 0.5f;
        var look = Me.GetComponent<PlayerLook>();
        yield return 0.5f;
    }

    static bool WalkIn(CharacterController cc, List<Vector3> way, out Vector3 at)
    {
        cc.enabled = false; cc.transform.position = way[0] + Vector3.up * 0.15f; cc.enabled = true; Physics.SyncTransforms();
        int i = 1, slow = 0; at = way[0];
        for (int step = 0; step < 2500; step++)
        {
            Vector3 to = way[i] - cc.transform.position; to.y = 0f;
            if (to.magnitude < 0.3f) { if (++i >= way.Count) { at = cc.transform.position; return Mathf.Abs(at.y - way[way.Count - 1].y) < 1.2f; } slow = 0; continue; }
            Vector3 before = cc.transform.position;
            cc.Move(to.normalized * 0.07f + Vector3.down * 0.1f);
            Vector3 moved = cc.transform.position - before; moved.y = 0f;
            if (moved.magnitude > 0.02f) slow = 0; else if (++slow > 40) break;
        }
        at = cc.transform.position;
        return false;
    }
}
