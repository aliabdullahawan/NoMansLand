using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Armory builder, part 4: first-person arms.
//  - FPA_<soldier>: the soldier prefab with every mesh cut down to the arms (triangles skinned to the upper arm and
//    below), so the local player sees its own sleeves, gloves and hands holding the gun
//  - grip poses for the fingers (humanoid muscle clips, so one set fits every soldier) and the FP arms controller
public static class ArmoryArms
{
    const string Out = ArmorySoldiers.Out + "/FPArms";

    static IEnumerable<GameObject> AllSoldiers(WeaponCatalog cat) =>
        (cat.team0Soldiers ?? new GameObject[0]).Concat(cat.team1Soldiers ?? new GameObject[0]).Where(s => s != null);

    static HashSet<Transform> ArmBones(Animator anim)
    {
        var set = new HashSet<Transform>();
        foreach (var b in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm })
        {
            var t = anim.GetBoneTransform(b);
            if (t == null) continue;
            foreach (var c in t.GetComponentsInChildren<Transform>(true)) set.Add(c);
        }
        return set;
    }

    [MenuItem("Tools/NoMansLand/Armory/Probe Soldier Arms")]
    public static void Probe()
    {
        var cat = ArmoryBuild.Catalog();
        var sb = new StringBuilder();
        foreach (var pf in AllSoldiers(cat))
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(pf);
            var anim = inst.GetComponent<Animator>();
            sb.AppendLine($"== {pf.name} avatar {(anim.avatar != null ? anim.avatar.name : "-")} human {anim.isHuman}");
            var fingers = new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightThumbProximal, HumanBodyBones.RightLittleDistal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftThumbIntermediate };
            sb.AppendLine("   fingers: " + string.Join(", ", fingers.Select(f => f + "=" + (anim.GetBoneTransform(f) != null ? anim.GetBoneTransform(f).name : "NONE"))));
            var arm = ArmBones(anim);
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = smr.sharedMesh;
                if (m == null) { sb.AppendLine("   " + smr.name + ": no mesh"); continue; }
                var bw = m.boneWeights; var bones = smr.bones;
                bool[] isArm = bones.Select(b => b != null && arm.Contains(b)).ToArray();
                int armVerts = 0;
                for (int i = 0; i < bw.Length; i++)
                {
                    float w = (isArm[bw[i].boneIndex0] ? bw[i].weight0 : 0) + (isArm[bw[i].boneIndex1] ? bw[i].weight1 : 0) + (isArm[bw[i].boneIndex2] ? bw[i].weight2 : 0) + (isArm[bw[i].boneIndex3] ? bw[i].weight3 : 0);
                    if (w >= 0.5f) armVerts++;
                }
                sb.AppendLine($"   {smr.name}: verts {m.vertexCount} readable {m.isReadable} sub {m.subMeshCount} bones {bones.Length} armVerts {armVerts} bounds {m.bounds.size}");
            }
            Object.DestroyImmediate(inst);
        }
        File.WriteAllText("Library/MansLandCmd/arms_probe.txt", sb.ToString());
        Debug.Log("[Armory] arms probe written");
    }

    [MenuItem("Tools/NoMansLand/Armory/Probe Catalog")]
    public static void ProbeCatalog()
    {
        var cat = ArmoryBuild.Catalog();
        var sb = new StringBuilder();
        var so = new SerializedObject(cat);
        foreach (var list in new[] { "primaries", "sidearms" })
        {
            var arr = so.FindProperty(list);
            for (int i = 0; i < arr.arraySize; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                var obj = e.objectReferenceValue;
                sb.AppendLine($"{list}[{i}] obj={(obj != null ? obj.name : "null")} id={e.objectReferenceEntityIdValue} path={AssetDatabase.GetAssetPath(e.objectReferenceEntityIdValue)}");
            }
        }
        foreach (var g in AssetDatabase.FindAssets("WD_ t:Object", new[] { "Assets/_Project/Data" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            var main = AssetDatabase.LoadMainAssetAtPath(p);
            sb.AppendLine($"{p} guid {g} type {AssetDatabase.GetMainAssetTypeAtPath(p)} main {(main != null ? main.GetType().Name : "null")}");
        }
        File.WriteAllText("Library/MansLandCmd/catalog_probe.txt", sb.ToString());
    }

    // ------------------------------------------------------------------ build
    [MenuItem("Tools/NoMansLand/Armory/Step 6 - First Person Arms")]
    public static void BuildMenu() { Build(ArmoryBuild.Catalog()); }

    public static void Build(WeaponCatalog cat)
    {
        Directory.CreateDirectory(Out);
        var ctrl = BuildController();
        var list = new List<GameObject>();
        foreach (var pf in AllSoldiers(cat))
        {
            var a = BuildArms(pf, ctrl);
            if (a != null) list.Add(a);
        }
        cat.fpArms = list.ToArray();
        EditorUtility.SetDirty(cat);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] first-person arms: {string.Join(", ", list.Select(a => a.name))}");
    }

    static GameObject BuildArms(GameObject soldier, AnimatorController ctrl)
    {
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(soldier);
        try
        {
            var anim = inst.GetComponent<Animator>();
            if (anim == null || !anim.isHuman || anim.GetBoneTransform(HumanBodyBones.RightIndexProximal) == null || anim.GetBoneTransform(HumanBodyBones.LeftIndexProximal) == null)
            {
                Debug.Log($"[Armory] {soldier.name}: no finger bones, its players use a team-mate's first-person arms");
                return null;
            }
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            var arm = ArmBones(anim);
            int kept = 0;
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = smr.sharedMesh;
                if (m == null) { Object.DestroyImmediate(smr); continue; }
                var bw = m.boneWeights; var bones = smr.bones; var verts = m.vertices; var bind = m.bindposes;
                bool[] isArm = bones.Select(b => b != null && arm.Contains(b)).ToArray();
                // the sleeve is cut part-way down the upper arm: no shoulder cap, collar or straps (seen as loose flaps)
                Vector3 BindPos(Transform b) { int k = System.Array.IndexOf(bones, b); return k >= 0 && k < bind.Length ? bind[k].inverse.MultiplyPoint3x4(Vector3.zero) : new Vector3(float.NaN, 0f, 0f); }
                var segs = new List<(Vector3 a, Vector3 b)>();
                foreach (var side in new[] { (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm) })
                {
                    Vector3 a = BindPos(anim.GetBoneTransform(side.Item1)), b = BindPos(anim.GetBoneTransform(side.Item2));
                    if (!float.IsNaN(a.x) && !float.IsNaN(b.x)) segs.Add((a, b));
                }
                // the whole arm chain, for the "how far from the limb" test (loose cloth hangs well off the bone line)
                var chain = new List<(Vector3 a, Vector3 b)>();
                foreach (var c in new[] {
                    (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm), (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand), (HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal),
                    (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm), (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand), (HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal) })
                {
                    Vector3 a = BindPos(anim.GetBoneTransform(c.Item1)), b = BindPos(anim.GetBoneTransform(c.Item2));
                    if (!float.IsNaN(a.x) && !float.IsNaN(b.x)) chain.Add((a, b));
                }
                float upperLen = segs.Count > 0 ? segs.Average(s => (s.b - s.a).magnitude) : 0f;
                var hist = new int[12]; int offLimb = 0;
                var armVert = new bool[bw.Length];
                for (int i = 0; i < bw.Length; i++)
                {
                    float w = (isArm[bw[i].boneIndex0] ? bw[i].weight0 : 0) + (isArm[bw[i].boneIndex1] ? bw[i].weight1 : 0)
                            + (isArm[bw[i].boneIndex2] ? bw[i].weight2 : 0) + (isArm[bw[i].boneIndex3] ? bw[i].weight3 : 0);
                    armVert[i] = w >= 0.5f;
                    if (!armVert[i] || segs.Count == 0) continue;
                    // nearest arm: how far from the shoulder towards the elbow (0 shoulder, 1 elbow)
                    float best = float.MaxValue, t = 1f;
                    foreach (var sg in segs)
                    {
                        Vector3 ab = sg.b - sg.a; float tt = Vector3.Dot(verts[i] - sg.a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude);
                        float dist = (verts[i] - (sg.a + ab * Mathf.Clamp01(tt))).sqrMagnitude;
                        if (dist < best) { best = dist; t = tt; }
                    }
                    if (t < ShoulderCut) { armVert[i] = false; continue; }
                    // distance from the limb's bone line, in upper-arm lengths
                    float near = float.MaxValue;
                    foreach (var sg in chain)
                    {
                        Vector3 ab = sg.b - sg.a; float tt = Mathf.Clamp01(Vector3.Dot(verts[i] - sg.a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                        near = Mathf.Min(near, (verts[i] - (sg.a + ab * tt)).magnitude);
                    }
                    float r = upperLen > 1e-5f ? near / upperLen : 0f;
                    hist[Mathf.Min(hist.Length - 1, (int)(r / 0.05f))]++;
                    if (r > LimbRadius) { armVert[i] = false; offLimb++; }
                }
                Debug.Log($"[Armory] {soldier.name}/{smr.name}: limb distance histogram (x0.05 upper arm) {string.Join(" ", hist)}; {offLimb} loose verts cut");
                var copy = Object.Instantiate(m);
                copy.name = m.name + "_FPArms";
                // kept vertices follow the arm alone: their chest / spine share would stretch them into flaps once the
                // arms are posed far from the body
                var nbw = (BoneWeight[])bw.Clone();
                for (int i = 0; i < nbw.Length; i++)
                {
                    if (!armVert[i]) continue;
                    var b = nbw[i];
                    float w0 = isArm[b.boneIndex0] ? b.weight0 : 0f, w1 = isArm[b.boneIndex1] ? b.weight1 : 0f, w2 = isArm[b.boneIndex2] ? b.weight2 : 0f, w3 = isArm[b.boneIndex3] ? b.weight3 : 0f;
                    float sum = w0 + w1 + w2 + w3;
                    if (sum < 1e-4f) continue;
                    b.weight0 = w0 / sum; b.weight1 = w1 / sum; b.weight2 = w2 / sum; b.weight3 = w3 / sum;
                    nbw[i] = b;
                }
                copy.boneWeights = nbw;
                int tris = 0;
                for (int sub = 0; sub < m.subMeshCount; sub++)
                {
                    var t = m.GetTriangles(sub);
                    var keep = new List<int>(t.Length / 3);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                        if (armVert[t[i]] && armVert[t[i + 1]] && armVert[t[i + 2]]) { keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]); }
                    copy.SetTriangles(keep, sub, false);
                    tris += keep.Count / 3;
                }
                if (tris == 0) { Object.DestroyImmediate(copy); Object.DestroyImmediate(smr); continue; }
                string mp = Out + "/" + soldier.name + "_" + Safe(smr.name) + ".asset";
                AssetDatabase.DeleteAsset(mp);
                AssetDatabase.CreateAsset(copy, mp);
                smr.sharedMesh = copy;
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                smr.receiveShadows = false;
                kept += tris;
            }
            foreach (var relay in inst.GetComponentsInChildren<SoldierIKRelay>(true)) Object.DestroyImmediate(relay);
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            if (!inst.TryGetComponent<FirstPersonArms>(out _)) inst.AddComponent<FirstPersonArms>();
            inst.name = "FPA_" + soldier.name;
            string path = Out + "/FPA_" + soldier.name + ".prefab";
            var saved = PrefabUtility.SaveAsPrefabAsset(inst, path);
            Debug.Log($"[Armory] {saved.name}: {kept} arm triangles");
            return saved;
        }
        finally { Object.DestroyImmediate(inst); }
    }

    /// <summary>Upper arm kept from this far down (0 shoulder, 1 elbow).</summary>
    public static float ShoulderCut = 0.15f;
    /// <summary>Kept geometry must lie within this many upper-arm lengths of the arm's bone line (sleeve, glove);
    /// beyond it is loose cloth (jacket skirt, straps) that flaps once the arm is raised to the gun.</summary>
    public static float LimbRadius = 0.32f;

    static string Safe(string n) => new string(n.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_').ToArray());

    // ------------------------------------------------------------------ grip poses (humanoid finger muscles)
    // muscle values: -1 = curled closed, +1 = straight (Unity "Stretched" muscles); Spread: + = apart
    public struct HandShape
    {
        public float thumb1, thumb2, thumb3, thumbSpread;
        public float index1, index2, index3, middle, ring, little, spread;
    }

    // right hand: wrapped round a pistol grip, index finger straight along the frame (off the trigger guard, on it when firing)
    public static HandShape RightGrip = new HandShape { thumb1 = -0.2f, thumb2 = -0.3f, thumb3 = -0.3f, thumbSpread = 0.1f, index1 = -0.35f, index2 = -0.55f, index3 = -0.4f, middle = -0.55f, ring = -0.58f, little = -0.6f, spread = -0.2f };
    public static HandShape LeftGuard = new HandShape { thumb1 = 0f, thumb2 = 0.1f, thumb3 = 0.1f, thumbSpread = 0.3f, index1 = -0.45f, index2 = -0.5f, index3 = -0.4f, middle = -0.5f, ring = -0.5f, little = -0.5f, spread = -0.2f };
    public static HandShape LeftPost = new HandShape { thumb1 = -0.3f, thumb2 = -0.3f, thumb3 = -0.3f, thumbSpread = 0.1f, index1 = -0.6f, index2 = -0.6f, index3 = -0.5f, middle = -0.62f, ring = -0.62f, little = -0.62f, spread = -0.3f };
    public static HandShape LeftPistol = new HandShape { thumb1 = 0.1f, thumb2 = 0.2f, thumb3 = 0.2f, thumbSpread = -0.1f, index1 = -0.5f, index2 = -0.5f, index3 = -0.4f, middle = -0.5f, ring = -0.5f, little = -0.5f, spread = -0.3f };
    public static HandShape Fist = new HandShape { thumb1 = -0.5f, thumb2 = -0.5f, thumb3 = -0.4f, thumbSpread = 0f, index1 = -0.7f, index2 = -0.7f, index3 = -0.6f, middle = -0.7f, ring = -0.7f, little = -0.7f, spread = -0.3f };
    public static HandShape Relaxed = new HandShape { thumb1 = 0f, thumb2 = 0.2f, thumb3 = 0.2f, thumbSpread = 0.2f, index1 = -0.15f, index2 = -0.15f, index3 = -0.15f, middle = -0.2f, ring = -0.25f, little = -0.3f, spread = 0f };

    static void Add(AnimationClip c, string side, HandShape h)
    {
        void C(string prop, float v) => AnimationUtility.SetEditorCurve(c, EditorCurveBinding.FloatCurve("", typeof(Animator), side + "Hand." + prop), AnimationCurve.Constant(0f, 1f, v));
        C("Thumb.1 Stretched", h.thumb1); C("Thumb.Spread", h.thumbSpread); C("Thumb.2 Stretched", h.thumb2); C("Thumb.3 Stretched", h.thumb3);
        C("Index.1 Stretched", h.index1); C("Index.Spread", h.spread); C("Index.2 Stretched", h.index2); C("Index.3 Stretched", h.index3);
        foreach (var f in new[] { "Middle", "Ring", "Little" })
        {
            float v = f == "Middle" ? h.middle : f == "Ring" ? h.ring : h.little;
            C(f + ".1 Stretched", v); C(f + ".2 Stretched", v); C(f + ".3 Stretched", v);
            C(f + ".Spread", f == "Middle" ? 0f : h.spread * (f == "Little" ? -1f : -0.5f));
        }
    }

    public static AnimationClip GripClip(string name, HandShape right, HandShape left)
    {
        string p = Out + "/Grip_" + name + ".anim";
        var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(p);
        if (c == null) { c = new AnimationClip(); AssetDatabase.CreateAsset(c, p); }
        c.ClearCurves();
        Add(c, "Right", right);
        Add(c, "Left", left);
        var st = AnimationUtility.GetAnimationClipSettings(c); st.loopTime = true; AnimationUtility.SetAnimationClipSettings(c, st);
        EditorUtility.SetDirty(c);
        return c;
    }

    public static AvatarMask FingersMask()
    {
        string p = Out + "/Fingers.mask";
        var m = AssetDatabase.LoadAssetAtPath<AvatarMask>(p);
        if (m == null) { m = new AvatarMask(); AssetDatabase.CreateAsset(m, p); }
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
        {
            var bp = (AvatarMaskBodyPart)i;
            m.SetHumanoidBodyPartActive(bp, bp == AvatarMaskBodyPart.LeftFingers || bp == AvatarMaskBodyPart.RightFingers);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>The grip clips in FirstPersonArms.Grip order.</summary>
    public static AnimationClip[] GripClips() => new[]
    {
        GripClip("Rifle", RightGrip, LeftGuard),
        GripClip("Pistol", RightGrip, LeftPistol),
        GripClip("Vertical", RightGrip, LeftPost),
        GripClip("Grenade", Fist, Relaxed),
        GripClip("Free", RightGrip, Relaxed),
    };

    static AnimatorController BuildController()
    {
        string p = Out + "/FPArms.controller";
        AssetDatabase.DeleteAsset(p);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(p);
        ac.AddParameter("Grip", AnimatorControllerParameterType.Int);
        // base: the rifle aiming idle (upper body, shoulders); the IK pass puts the hands on the gun
        var basePose = AssetDatabase.LoadAllAssetsAtPath(ArmorySoldiers.Basic + "/rifle aiming idle.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        var sm = ac.layers[0].stateMachine;
        var s0 = sm.AddState("Pose"); s0.motion = basePose; sm.defaultState = s0;
        var layers = ac.layers; layers[0].iKPass = true; ac.layers = layers;
        // fingers: one grip pose per Grip value
        var fsm = new AnimatorStateMachine { name = "Fingers", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(fsm, ac);
        ac.AddLayer(new AnimatorControllerLayer { name = "Fingers", stateMachine = fsm, avatarMask = FingersMask(), blendingMode = AnimatorLayerBlendingMode.Override, defaultWeight = 1f });
        var clips = GripClips();
        string[] names = { "Rifle", "Pistol", "Vertical", "Grenade", "Free" };
        for (int i = 0; i < clips.Length; i++)
        {
            var st = fsm.AddState(names[i], new Vector3(300, i * 60));
            st.motion = clips[i];
            if (i == 0) fsm.defaultState = st;
            var t = fsm.AddAnyStateTransition(st);
            t.canTransitionToSelf = false; t.duration = 0.12f; t.hasExitTime = false;
            t.AddCondition(AnimatorConditionMode.Equals, i, "Grip");
        }
        EditorUtility.SetDirty(ac);
        AssetDatabase.SaveAssets();
        return ac;
    }
    // ------------------------------------------------------------------ capture (test): every weapon held by the FP arms
    [MenuItem("Tools/NoMansLand/Armory/Capture FP Hands - All Weapons (play)")]
    public static void CaptureAll() { Capture("hands", null); }

    [MenuItem("Tools/NoMansLand/Armory/Capture FP Hands - Attachments (play)")]
    public static void CaptureMods() { Capture("handsmods", "mods"); }

    [MenuItem("Tools/NoMansLand/Armory/Capture FP Hands - Team 1 Arms (play)")]
    public static void CaptureTeam1() { Capture("handst1", "team1"); }

    static List<T> Refs<T>(Object owner, string prop) where T : Object
    {
        var l = new List<T>();
        var arr = new SerializedObject(owner).FindProperty(prop);
        if (arr == null) return l;
        for (int i = 0; i < arr.arraySize; i++)
        {
            var e = arr.GetArrayElementAtIndex(i);
            var o = e.objectReferenceValue as T;
            if (o == null && e.objectReferenceEntityIdValue != default) o = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GetAssetPath(e.objectReferenceEntityIdValue));
            if (o != null) l.Add(o);
        }
        return l;
    }

    static void Capture(string prefix, string mode)
    {
        var cat = ArmoryBuild.Catalog();
        // grip poses are tuned between captures: the clips update in place (the controller and arms keep their links)
        if (cat.fpArms == null || cat.fpArms.Length == 0 || cat.fpArms.Any(a => a == null)) Build(cat);
        else { GripClips(); AssetDatabase.SaveAssets(); }
        var active = SceneManager.GetActiveScene();
        if (active.isDirty) { Debug.LogError("[Armory] hands capture: save the open scene first"); return; }
        // an untitled scene here means an earlier capture did not finish: keep its way back
        if (!string.IsNullOrEmpty(active.path) || !EditorPrefs.HasKey("ArmoryShowcaseReturn")) EditorPrefs.SetString("ArmoryShowcaseReturn", active.path);
        string done = "Library/MansLandCmd/" + prefix + "_done.txt";
        if (File.Exists(done)) File.Delete(done);
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        cat = ArmoryBuild.Catalog();     // NewScene unloads unreferenced assets, the catalog included
        var go = new GameObject("HandsShowcase");
        var hs = go.AddComponent<HandsShowcase>();
        hs.outPrefix = prefix;
        var arms0 = cat.FpArms(cat.team0Soldiers != null && cat.team0Soldiers.Length > 0 ? cat.team0Soldiers[0] : null, 0);
        var arms1 = cat.FpArms(cat.team1Soldiers != null && cat.team1Soldiers.Length > 0 ? cat.team1Soldiers[0] : null, 1);
        var list = new List<HandsShowcase.Entry>();
        // through the serialized catalog: NewScene unloads assets nothing referenced, leaving dead C# references
        var guns = Refs<WeaponData>(cat, "primaries").Concat(Refs<WeaponData>(cat, "sidearms")).Where(w => w != null && w.Gun != null).ToList();
        // Library/MansLandCmd/hands_filter.txt: optional name parts, one per line (quick re-checks of a few guns)
        string ff = "Library/MansLandCmd/hands_filter.txt";
        var filter = File.Exists(ff) ? File.ReadAllLines(ff).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray() : new string[0];
        if (filter.Length > 0 && mode == null) guns = guns.Where(w => filter.Any(f => w.name.Contains(f))).ToList();
        if (mode == null || mode == "team1")
        {
            var arms = mode == "team1" ? arms1 : arms0;
            foreach (var w in guns)
            {
                list.Add(new HandsShowcase.Entry { weapon = w, ads = 0f, arms = arms, label = w.name + " hip" });
                list.Add(new HandsShowcase.Entry { weapon = w, ads = 1f, arms = arms, label = w.name + " ads" });
            }
        }
        else
        {
            // each underbarrel / optic / laser that fits, on the first gun it fits, hip and aimed
            var atts = Refs<AttachmentData>(cat, "attachments").Where(a => a != null && (a.slot == AttachSlot.Underbarrel || a.slot == AttachSlot.Optic || a.slot == AttachSlot.Laser || a.slot == AttachSlot.Mag)).ToList();
            foreach (var a in atts)
            {
                foreach (var w in guns)
                {
                    if (!a.Fits(w)) continue;
                    var gm = w.Gun.GetComponent<GunModel>();
                    if (gm == null || !gm.Allows(a.slot)) continue;
                    var mods = new[] { a };
                    list.Add(new HandsShowcase.Entry { weapon = w, mods = mods, ads = 0f, arms = arms0, label = w.name + " + " + a.name + " hip" });
                    list.Add(new HandsShowcase.Entry { weapon = w, mods = mods, ads = 1f, arms = arms0, label = w.name + " + " + a.name + " ads" });
                    break;
                }
            }
        }
        hs.entries = list.ToArray();
        hs.cell = list.Count > 20 ? 220 : 300;
        Debug.Log($"[Armory] hands capture '{prefix}': {list.Count} views of {guns.Count} weapons");
        EditorApplication.isPlaying = true;
    }
}
