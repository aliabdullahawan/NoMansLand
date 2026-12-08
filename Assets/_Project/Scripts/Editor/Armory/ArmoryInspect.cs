using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Dumps hierarchy + bounds of gun / attachment / character assets so the armory builder can be tuned.
public static class ArmoryInspect
{
    const string Out = "Library/MansLandCmd/armory_inspect.txt";

    [MenuItem("Tools/NoMansLand/Armory/Inspect Guns")]
    public static void InspectGuns()
    {
        var sb = new StringBuilder();
        string[] roots = {
            "Assets/ThirdParty/AssetsFromStore/Low Poly AR Weapon Pack 3/Prefabs/Weapons",
            "Assets/ThirdParty/AssetsFromStore/Low Poly ShotGun Weapon Pack 2/Prefabs/Weapons",
            "Assets/ThirdParty/AssetsFromStore/Low Poly Weapon Pack 4_MW_1/Prefabs/Weapons",
            "Assets/ThirdParty/AssetsFromStore/Low Poly Weapon Series V 1/Prefabs/New/Weapons",
        };
        foreach (var r in roots)
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { r }))
                Dump(sb, AssetDatabase.GUIDToAssetPath(g), 6);
        foreach (var p in new[] {
            "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/AWM/source/AWM.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/Colt1911/source/Colt1911_LP.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/Kar98/source/Kar98.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/m249/source/model.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/M4/source/m4_commando.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/MP5/MP5.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/Guns/S1897/source/Shotgun.fbx" })
            Dump(sb, p, 4);
        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[ArmoryInspect] wrote " + Out);
    }

    [MenuItem("Tools/NoMansLand/Armory/Inspect Attachments")]
    public static void InspectAttachments()
    {
        var sb = new StringBuilder();
        foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/ThirdParty/AssetsFromStore" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (!p.Contains("Low Poly") || p.Contains("/Weapons/")) continue;
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null) continue;
            var b = Bounds(go.transform, out int n);
            sb.Append(p.Substring(p.IndexOf("Prefabs/") + 8)).Append(" | rend ").Append(n).Append(" | min ").Append(V(b.min)).Append(" max ").Append(V(b.max))
              .Append(" | rootScale ").Append(V(go.transform.localScale)).Append(" rot ").Append(V(go.transform.localEulerAngles)).Append('\n');
        }
        File.WriteAllText("Library/MansLandCmd/armory_attach.txt", sb.ToString());
        Debug.Log("[ArmoryInspect] attachments done");
    }

    [MenuItem("Tools/NoMansLand/Armory/Inspect Misc")]
    public static void InspectMisc()
    {
        var sb = new StringBuilder();
        foreach (var dir in new[] { "Assets/ThirdParty/AssetsFromStore/JMO Assets/WarFX", "Assets/ThirdParty/AssetsFromStore/Vefects", "Assets/ThirdParty/AssetsFromStore/Grenades testing" })
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                var ps = go.GetComponentsInChildren<ParticleSystem>(true);
                var rs = go.GetComponentsInChildren<Renderer>(true);
                sb.Append(p).Append(" | ps ").Append(ps.Length).Append(" | r ").Append(rs.Length);
                foreach (var r in rs) if (r.sharedMaterial != null) { sb.Append(" | ").Append(r.sharedMaterial.shader.name); break; }
                if (ps.Length > 0) sb.Append(" | sim ").Append(ps[0].main.simulationSpace).Append(" life ").Append(ps[0].main.duration).Append(" loop ").Append(ps[0].main.loop);
                sb.Append(" | rot ").Append(V(go.transform.localEulerAngles)).Append(" scale ").Append(V(go.transform.localScale));
                var comps = go.GetComponents<Component>();
                foreach (var c in comps) if (c != null && !(c is Transform) && !(c is ParticleSystem) && !(c is Renderer)) sb.Append(" +").Append(c.GetType().Name);
                sb.Append('\n');
            }
        foreach (var dir in new[] { "Assets/_Project/Art/Soldiers", "Assets/ThirdParty/AssetsFromThirdpartySites/Characters", "Assets/ThirdParty/AssetsFromThirdpartySites/CharacterAnimations" })
            foreach (var g in AssetDatabase.FindAssets("t:Model", new[] { dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (imp == null || go == null) continue;
                var b = Bounds(go.transform, out int n);
                var clips = AnimationUtility.GetAnimationClips(go);
                sb.Append(p).Append(" | anim ").Append(imp.animationType).Append(" scale ").Append(imp.globalScale).Append(" units ").Append(imp.useFileScale)
                  .Append(" | rend ").Append(n).Append(" | size ").Append(V(b.size)).Append(" min ").Append(V(b.min))
                  .Append(" | clips ").Append(clips.Length);
                foreach (var c in clips) if (!c.name.StartsWith("__")) sb.Append(" [").Append(c.name).Append(' ').Append(c.length.ToString("0.00")).Append("s]");
                var anim = go.GetComponent<Animator>();
                sb.Append(" | avatar ").Append(anim != null && anim.avatar != null ? anim.avatar.name + (anim.avatar.isHuman ? " human" : " generic") + (anim.avatar.isValid ? "" : " INVALID") : "none");
                sb.Append('\n');
            }
        File.WriteAllText("Library/MansLandCmd/armory_misc.txt", sb.ToString());
        Debug.Log("[ArmoryInspect] misc done");
    }

    [MenuItem("Tools/NoMansLand/Armory/Inspect Soldiers")]
    public static void InspectSoldiers()
    {
        var sb = new StringBuilder();
        foreach (var p in new[] { "Assets/_Project/Art/Soldiers/Soldier_Tactical.fbx", "Assets/_Project/Art/Soldiers/Soldier_Vanguard.fbx", "Assets/_Project/Art/Soldiers/Soldier_Mark.fbx",
            "Assets/_Project/Art/Soldiers/Soldier_FinalEcho.fbx", "Assets/ThirdParty/AssetsFromThirdpartySites/Characters/06/source/H5 Soldier Women.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/Characters/07/source/H5 Soldier.fbx", "Assets/ThirdParty/AssetsFromThirdpartySites/CharacterAnimations/01/b083-runtoblastb.fbx",
            "Assets/ThirdParty/AssetsFromThirdpartySites/CharacterAnimations/MixamoProRiflePack/X Bot.fbx", "Assets/ThirdParty/AssetsFromStore/Grenades testing/Prefabs/Hi-Ex Grenade Thrown.prefab" })
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            if (go == null) { sb.Append("MISSING ").Append(p).Append('\n'); continue; }
            sb.Append("### ").Append(p).Append('\n');
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                sb.Append("  ").Append(r.name).Append(" [").Append(r.GetType().Name).Append("]");
                foreach (var m in r.sharedMaterials) sb.Append(" {").Append(m != null ? m.name + ":" + m.shader.name + ":" + (m.mainTexture != null ? m.mainTexture.name : "-") : "null").Append('}');
                sb.Append('\n');
            }
            int bones = 0; var names = new StringBuilder();
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) { bones++; if (bones < 70) names.Append(t.name).Append(','); }
            sb.Append("  transforms ").Append(bones).Append(": ").Append(names).Append('\n');
        }
        File.WriteAllText("Library/MansLandCmd/armory_soldiers.txt", sb.ToString());
    }

    static void Dump(StringBuilder sb, string path, int depth)
    {
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (go == null) { sb.Append("MISSING ").Append(path).Append('\n'); return; }
        var b = Bounds(go.transform, out int n);
        sb.Append("### ").Append(path).Append(" | rend ").Append(n).Append(" | min ").Append(V(b.min)).Append(" max ").Append(V(b.max)).Append('\n');
        Walk(sb, go.transform, go.transform, 0, depth);
    }

    static void Walk(StringBuilder sb, Transform t, Transform root, int d, int max)
    {
        sb.Append(new string(' ', d * 2)).Append(t.name).Append("  p").Append(V(t.localPosition)).Append(" r").Append(V(t.localEulerAngles)).Append(" s").Append(V(t.localScale));
        var mf = t.GetComponent<MeshFilter>(); var smr = t.GetComponent<SkinnedMeshRenderer>();
        Mesh m = mf != null ? mf.sharedMesh : smr != null ? smr.sharedMesh : null;
        if (m != null)
        {
            var bb = MeshBounds(t, root, m.bounds);
            sb.Append(" | mesh ").Append(m.name).Append(" v").Append(m.vertexCount).Append(" min").Append(V(bb.min)).Append(" max").Append(V(bb.max));
            var r = t.GetComponent<Renderer>();
            if (r != null) foreach (var mat in r.sharedMaterials) sb.Append(" {").Append(mat != null ? mat.name + ":" + mat.shader.name : "null").Append('}');
        }
        sb.Append('\n');
        if (d >= max) { if (t.childCount > 0) sb.Append(new string(' ', d * 2 + 2)).Append("... ").Append(t.childCount).Append(" children\n"); return; }
        foreach (Transform c in t) Walk(sb, c, root, d + 1, max);
    }

    static Bounds MeshBounds(Transform t, Transform root, Bounds mb)
    {
        var b = new Bounds(); bool any = false;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y, (i & 4) == 0 ? mb.min.z : mb.max.z);
            Vector3 p = root.InverseTransformPoint(t.TransformPoint(c));
            if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
        }
        return b;
    }

    public static Bounds Bounds(Transform root, out int n)
    {
        var b = new Bounds(); bool any = false; n = 0;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            Mesh m = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null;
            if (m == null) continue;
            n++;
            var mb = MeshBounds(r.transform, root, m.bounds);
            if (!any) { b = mb; any = true; } else b.Encapsulate(mb);
        }
        return b;
    }

    static string V(Vector3 v) => "(" + v.x.ToString("0.###") + "," + v.y.ToString("0.###") + "," + v.z.ToString("0.###") + ")";
}
