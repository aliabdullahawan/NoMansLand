using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Mirror;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// The marks above heads: four enemies (8 m, 12 m, 10 m but 25 degrees to the side, 20 m) and one friend (14 m) stand
// still in front of the player. Expected: a red dot over the first two only (within 15 degrees and 15 m) and no name, a
// green name over the friend; a wall or smoke in between hides the dot. Pictures: battle_marks_*.png
public static partial class BattlePlayTest
{
    [MenuItem("Tools/NoMansLand/Mans Land/Battle Test/Marks")] static void MarksMenu() => Begin("marks");

    static IEnumerator Marks()
    {
        _keepAlive = true; yield return 6f;
        var me = Me.GetComponent<PlayerScore>();
        foreach (var b in Object.FindObjectsByType<BotBrain>()) { b.enabled = false; var ag = b.GetComponent<NavMeshAgent>(); if (ag.isOnNavMesh) ag.ResetPath(); ag.velocity = Vector3.zero; }
        var foes = PlayerScore.All.Where(p => p != null && p.IsBot && p.GetComponent<NavMeshAgent>() != null && Match.Enemies(me, p)).Take(4).ToList();
        var friend = PlayerScore.All.FirstOrDefault(p => p != null && p.IsBot && p.GetComponent<NavMeshAgent>() != null && !Match.Enemies(me, p));
        float[] dist = { 8f, 12f, 10f, 20f, 14f }; float[] ang = { -9f, 4f, 25f, -2f, 12f };
        Vector3 eyeAt = Vector3.zero; float yaw = 0f; Vector3[] at = null; int most = 0;
        foreach (var c in Enumerable.Range(0, 6).SelectMany(s => BattleMap.SectorSpots(s)))
            for (int dir = 0; dir < 360 && most < 5; dir += 30)
            {
                var p = new Vector3[5]; int n = 0; Vector3 eye = c + Vector3.up * 1.83f;
                for (int i = 0; i < 5; i++)
                {
                    Vector3 q = c + Quaternion.Euler(0f, dir + ang[i], 0f) * Vector3.forward * dist[i];
                    if (!NavMesh.SamplePosition(BattleMap.Ground(q.x, q.z), out var h, 1.5f, NavMesh.AllAreas)) break;
                    p[i] = h.position;
                    if (Physics.Linecast(eye, p[i] + Vector3.up * 1.2f, ~(1 << 2), QueryTriggerInteraction.Ignore) || TreeBetween(eye, p[i], 1.2f)) break;
                    if (Mathf.Abs(p[i].y - c.y) > dist[i] * 0.12f) break;
                    n++;
                }
                if (n > most) { most = n; at = p; eyeAt = c; yaw = dir; }
            }
        Log($"marks: {most} of 5 placed at {eyeAt:F0} yaw {yaw}, {foes.Count} enemies, friend {(friend != null)}");
        var men = foes.Concat(new[] { friend }).ToArray();
        for (int i = 0; i < men.Length && i < most; i++) { men[i].GetComponent<NavMeshAgent>().Warp(at[i]); men[i].transform.rotation = Quaternion.Euler(0f, yaw + 180f + i * 20f, 0f); }
        Put(eyeAt, yaw); Me.GetComponent<PlayerLook>().TestLevel(); yield return 2f;
        string Say() => $"{Nameplates.Dots} red dots, {Nameplates.Names} names";
        Log("in the open (expected 2 dots): " + Say()); Shot("marks_open"); yield return 0.5f;
        // a wall in front of the nearest enemy
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube); wall.transform.position = Vector3.Lerp(eyeAt, at[0], 0.5f) + Vector3.up; wall.transform.rotation = Quaternion.Euler(0f, yaw + ang[0], 0f); wall.transform.localScale = new Vector3(1.6f, 3f, 0.2f);
        yield return 0.8f; Log("a wall before the first (expected 1 dot): " + Say()); Shot("marks_wall"); yield return 0.5f;
        Object.Destroy(wall); yield return 0.6f; Log("wall gone (expected 2): " + Say());
        Put(eyeAt, yaw + 25f); yield return 0.8f; Log("turned 25 degrees (expected 1, the one at the side): " + Say()); Shot("marks_turned"); yield return 0.5f;
        Put(eyeAt, yaw + 60f); yield return 0.8f; Log("turned away (expected 0): " + Say());
        Put(eyeAt, yaw); yield return 0.8f;
        GrenadeFX.AddSmoke(Vector3.Lerp(eyeAt, at[1], 0.6f), 3f, 9f); yield return 4.5f;
        Log("smoke before the first two (expected 0): " + Say()); yield return 7f; Log("smoke gone (expected 2): " + Say());
        // through a scope
        var wc = Me.GetComponent<WeaponController>(); var cat = WeaponCatalog.I;
        foreach (var optic in new[] { "AT_Scope_4x", "", "scope" })
        {
            var a = cat.attachments.Where(x => x != null && x.slot == AttachSlot.Optic && x.reticle == 3).ElementAtOrDefault(optic == "scope" ? 2 : optic == "" ? 1 : 0); if (a == null) continue;
            var mods = new AttachmentData[Gunsmith.Slots]; mods[(int)AttachSlot.Optic] = a;
            int pi = System.Array.FindIndex(wc.Primaries, w => w != null && w.weaponClass == WeaponClass.AR && w.Gun != null && w.Gun.GetComponent<GunModel>().allowOptic && !w.Gun.GetComponent<GunModel>().builtInHolo && !w.Gun.GetComponent<GunModel>().builtInScope);
            wc.CmdSetPrimary(Mathf.Max(0, pi), Gunsmith.Encode(mods)); yield return 1.2f;
            Put(eyeAt, yaw + ang[1]); Me.GetComponent<PlayerLook>().TestLevel(); Vector3 to = at[1] + Vector3.up * 1.3f - (eyeAt + Vector3.up * 1.83f);
            Me.GetComponent<PlayerLook>().TestPitch(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg);
            WeaponController.TestHoldAds = true; yield return 2.2f;
            bool on = ScopeOverlay.Picture(out var sc, out var pic);
            Log($"scope {a.name}: picture {on} {pic.size:F0} at {pic.center:F0}, {Say()}"); Shot("marks_" + a.name); yield return 0.5f;
            WeaponController.TestHoldAds = false; yield return 0.8f;
        }
    }
}
