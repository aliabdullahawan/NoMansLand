using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Armory builder, part 1: soldier models (humanoid rigs + URP materials + prefabs), the animation clips
// (import settings, retargeting) and the shared soldier AnimatorController.
public static class ArmorySoldiers
{
    public const string Src = "Assets/ThirdParty/AssetsFromThirdpartySites";
    public const string Anims = Src + "/CharacterAnimations";
    public const string Pro = Anims + "/MixamoProRiflePack";
    public const string Basic = Anims + "/MixamoBasicShooterPack";
    public const string Out = "Assets/_Project/Art/Armory";
    public const string SoldierPrefabs = "Assets/_Project/Prefabs/Soldiers";
    public const string ControllerPath = Out + "/SoldierController.controller";

    // ------------------------------------------------------------------ humanoid mapping
    static readonly string[][] BodyMap =
    {
        new[] { "Hips", "Hips", "CC_Base_Hip" },
        new[] { "Spine", "Spine", "CC_Base_Waist" },
        new[] { "Chest", "Spine1", "Chest", "CC_Base_Spine01" },
        new[] { "UpperChest", "Spine2", "CC_Base_Spine02" },
        new[] { "Neck", "Neck", "CC_Base_NeckTwist01" },
        new[] { "Head", "Head", "CC_Base_Head" },
        new[] { "LeftShoulder", "LeftShoulder", "Left shoulder", "CC_Base_L_Clavicle" },
        new[] { "LeftUpperArm", "LeftArm", "Left arm", "CC_Base_L_Upperarm" },
        new[] { "LeftLowerArm", "LeftForeArm", "Left elbow", "CC_Base_L_Forearm" },
        new[] { "LeftHand", "LeftHand", "Left wrist", "CC_Base_L_Hand" },
        new[] { "LeftUpperLeg", "LeftUpLeg", "Left leg", "CC_Base_L_Thigh" },
        new[] { "LeftLowerLeg", "LeftLeg", "Left knee", "CC_Base_L_Calf" },
        new[] { "LeftFoot", "LeftFoot", "Left ankle", "CC_Base_L_Foot" },
        new[] { "LeftToes", "LeftToeBase", "Left toe", "CC_Base_L_ToeBase" },
        new[] { "RightShoulder", "RightShoulder", "Right shoulder", "CC_Base_R_Clavicle" },
        new[] { "RightUpperArm", "RightArm", "Right arm", "CC_Base_R_Upperarm" },
        new[] { "RightLowerArm", "RightForeArm", "Right elbow", "CC_Base_R_Forearm" },
        new[] { "RightHand", "RightHand", "Right wrist", "CC_Base_R_Hand" },
        new[] { "RightUpperLeg", "RightUpLeg", "Right leg", "CC_Base_R_Thigh" },
        new[] { "RightLowerLeg", "RightLeg", "Right knee", "CC_Base_R_Calf" },
        new[] { "RightFoot", "RightFoot", "Right ankle", "CC_Base_R_Foot" },
        new[] { "RightToes", "RightToeBase", "Right toe", "CC_Base_R_ToeBase" },
    };
    static readonly string[] FingerUnity = { "Thumb", "Index", "Middle", "Ring", "Little" };
    static readonly string[] FingerMixamo = { "Thumb", "Index", "Middle", "Ring", "Pinky" };
    static readonly string[] FingerCC = { "Thumb", "Index", "Mid", "Ring", "Pinky" };
    static readonly string[] FingerH5 = { "Thumb", "IndexFinger", "MiddleFinger", "RingFinger", "LittleFinger" };
    static readonly string[] Seg = { "Proximal", "Intermediate", "Distal" };

    static string Strip(string n)
    {
        int c = n.LastIndexOf(':');
        if (c >= 0) n = n.Substring(c + 1);
        if (n.StartsWith("b_")) n = n.Substring(2);
        return n;
    }

    // human bone name -> transform
    public static Dictionary<string, Transform> MapBones(Transform root)
    {
        var byName = new Dictionary<string, Transform>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            string s = Strip(t.name);
            if (!byName.ContainsKey(s)) byName[s] = t;
        }
        var res = new Dictionary<string, Transform>();
        foreach (var row in BodyMap)
            for (int i = 1; i < row.Length; i++)
                if (byName.TryGetValue(row[i], out var t)) { res[row[0]] = t; break; }
        for (int side = 0; side < 2; side++)
        {
            string S = side == 0 ? "Left" : "Right", s1 = side == 0 ? "L" : "R";
            for (int f = 0; f < 5; f++)
                for (int k = 0; k < 3; k++)
                {
                    var cands = new List<string>
                    {
                        S + "Hand" + FingerMixamo[f] + (k + 1),
                        "CC_Base_" + s1 + "_" + FingerCC[f] + (k + 1),
                        f == 0 ? "Thumb" + k + "_" + s1 : FingerH5[f] + (k + 1) + "_" + s1,
                    };
                    foreach (var c in cands)
                        if (byName.TryGetValue(c, out var t)) { res[S + " " + FingerUnity[f] + " " + Seg[k]] = t; break; }
                }
        }
        if (res.ContainsKey("UpperChest") && !res.ContainsKey("Chest")) { res["Chest"] = res["UpperChest"]; res.Remove("UpperChest"); }
        return res;
    }

    static void Align(Transform bone, Vector3 childPos, Vector3 dir)
    {
        Vector3 cur = childPos - bone.position;
        if (cur.sqrMagnitude < 1e-10f) return;
        bone.rotation = Quaternion.FromToRotation(cur.normalized, dir.normalized) * bone.rotation;
    }
    static Transform Get(Dictionary<string, Transform> m, string k) => m.TryGetValue(k, out var t) ? t : null;

    // Puts an instance in a clean T-pose (spine up, arms out sideways, legs straight down).
    static void ForceTPose(Dictionary<string, Transform> m)
    {
        var hips = Get(m, "Hips"); var head = Get(m, "Head") ?? Get(m, "Neck");
        if (hips != null && head != null) Align(hips, head.position, Vector3.up);
        var la = Get(m, "LeftUpperArm"); var ra = Get(m, "RightUpperArm");
        if (la == null || ra == null) return;
        Vector3 right = ra.position - la.position; right.y = 0f;
        if (right.sqrMagnitude < 1e-8f) right = Vector3.right;
        right.Normalize();
        foreach (var side in new[] { "Left", "Right" })
        {
            Vector3 d = side == "Left" ? -right : right;
            var up = Get(m, side + "UpperArm"); var lo = Get(m, side + "LowerArm"); var hand = Get(m, side + "Hand");
            if (up != null && lo != null) Align(up, lo.position, d);
            if (lo != null && hand != null) Align(lo, hand.position, d);
            var mid = Get(m, side + " Middle Proximal") ?? Get(m, side + " Index Proximal");
            if (hand != null && mid != null) Align(hand, mid.position, d);
            var ul = Get(m, side + "UpperLeg"); var ll = Get(m, side + "LowerLeg"); var ft = Get(m, side + "Foot");
            if (ul != null && ll != null) Align(ul, ll.position, Vector3.down);
            if (ll != null && ft != null) Align(ll, ft.position, Vector3.down);
        }
    }

    // Model or clip file -> humanoid avatar built from an explicit bone map and an enforced T-pose.
    public static Avatar MakeHumanoid(string path, float height, ModelImporterClipAnimation[] clips = null)
    {
        var imp = AssetImporter.GetAtPath(path) as ModelImporter;
        if (imp == null) { Debug.LogError("[Armory] no model at " + path); return null; }
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (height > 0f)
        {
            var probe = Object.Instantiate(asset);
            float h = WorldBounds(probe).size.y;
            Object.DestroyImmediate(probe);
            if (h > 0.01f && (h < height * 0.85f || h > height * 1.15f))
            {
                imp.globalScale *= height / h;
                imp.SaveAndReimport();
                asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Debug.Log($"[Armory] {Path.GetFileName(path)} was {h:F2} m tall, globalScale -> {imp.globalScale:F3}");
            }
        }
        var inst = Object.Instantiate(asset);
        inst.name = asset.name;
        inst.transform.position = Vector3.zero; inst.transform.rotation = Quaternion.identity;
        var map = MapBones(inst.transform);
        string[] must = { "Hips", "Spine", "Head", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm", "RightLowerArm", "RightHand", "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot" };
        var missing = must.Where(k => !map.ContainsKey(k)).ToArray();
        if (missing.Length > 0)
        {
            Debug.LogError($"[Armory] {path}: humanoid bones not found: {string.Join(", ", missing)}");
            Object.DestroyImmediate(inst);
            return null;
        }
        ForceTPose(map);
        var human = map.Select(kv => new HumanBone { humanName = kv.Key, boneName = kv.Value.name, limit = new HumanLimit { useDefaultValues = true } }).ToArray();
        var skel = new List<SkeletonBone>();
        var seen = new HashSet<string>();
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
        {
            if (!seen.Add(t.name)) continue;
            skel.Add(new SkeletonBone { name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale });
        }
        Object.DestroyImmediate(inst);
        var hd = new HumanDescription
        {
            human = human, skeleton = skel.ToArray(),
            upperArmTwist = 0.5f, lowerArmTwist = 0.5f, upperLegTwist = 0.5f, lowerLegTwist = 0.5f,
            armStretch = 0.05f, legStretch = 0.05f, feetSpacing = 0f, hasTranslationDoF = false,
        };
        imp.animationType = ModelImporterAnimationType.Human;
        imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        imp.humanDescription = hd;
        if (clips != null) imp.clipAnimations = clips;
        imp.SaveAndReimport();
        var av = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>().FirstOrDefault();
        if (av == null || !av.isValid || !av.isHuman) Debug.LogError($"[Armory] {path}: avatar invalid");
        return av;
    }

    public static Bounds WorldBounds(GameObject go)
    {
        var b = new Bounds(go.transform.position, Vector3.zero); bool any = false;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    // ------------------------------------------------------------------ soldiers
    class SoldierDef
    {
        public string id, model; public int team;
        public System.Func<string, Material> mat;   // source material name -> URP material (null = keep)
    }

    static string Tex(string folder, string file) => Src + "/Characters/" + folder + "/textures/" + file;

    static SoldierDef[] Soldiers()
    {
        string A = "Assets/_Project/Art/Soldiers/";
        return new[]
        {
            new SoldierDef { id = "Tactical", model = A + "Soldier_Tactical.fbx", team = 0, mat = n => ArmoryMat.Lit("SOL_Tactical",
                ArmoryMat.FindTex(Src + "/Characters/01/textures", "Color_"), null,
                ArmoryMat.FindTex(Src + "/Characters/01/textures", "channels=B"), ArmoryMat.FindTex(Src + "/Characters/01/textures", "channels=G"), null, null) },
            new SoldierDef { id = "Vanguard", model = A + "Soldier_Vanguard.fbx", team = 0, mat = n => ArmoryMat.Lit("SOL_Vanguard",
                ArmoryMat.FindTex(Src + "/Characters/05/textures", "Color_"), ArmoryMat.FindTex(Src + "/Characters/05/textures", "NormalGL_"),
                ArmoryMat.FindTex(Src + "/Characters/05/textures", "channels=B"), ArmoryMat.FindTex(Src + "/Characters/05/textures", "channels=G"), null, null) },
            new SoldierDef { id = "Mark", model = A + "Soldier_Mark.fbx", team = 0, mat = MarkMat },
            new SoldierDef { id = "H5", model = Src + "/Characters/07/source/H5 Soldier.fbx", team = 1, mat = n => H5Mat("07", n) },
            new SoldierDef { id = "H5Women", model = Src + "/Characters/06/source/H5 Soldier Women.fbx", team = 1, mat = n => H5Mat("06", n) },
            new SoldierDef { id = "FinalEcho", model = A + "Soldier_FinalEcho.fbx", team = 1, mat = EchoMat },
        };
    }

    static Material MarkMat(string n)
    {
        string part = n.StartsWith("Mark_") ? n.Substring(5) : n;
        if (part == "HeadMasked") part = "Head";
        string d = Src + "/Characters/03/textures";
        if (part.StartsWith("SunGlusses"))
        {
            var g = ArmoryMat.Lit("SOL_Mark_Glasses", null, null, null, null, null, null, new Color(0.04f, 0.04f, 0.05f), 0.92f);
            return g;
        }
        Texture2D T(string kind) => ArmoryMat.FindTex(d, "Mark_" + part + "_" + kind) ?? ArmoryMat.FindTex(d, "Mark_" + part + "_" + kind.ToUpperInvariant());
        return ArmoryMat.Lit("SOL_Mark_" + part, T("albedo"), T("normal"), T("metallic"), T("roughness"), T("ao") ?? T("AO"), null);
    }

    static Material H5Mat(string folder, string n)
    {
        string d = Src + "/Characters/" + folder + "/textures";
        string key = n.Replace(' ', '_');   // "Male Techsuit Thighs" -> Male_Techsuit_Thighs
        if (ArmoryMat.FindTex(d, key + "_Base_color") == null) return null;
        return ArmoryMat.Lit("SOL_H5_" + folder + "_" + key, ArmoryMat.FindTex(d, key + "_Base_color"), ArmoryMat.FindTex(d, key + "_Normal_OpenGL"),
            ArmoryMat.FindTex(d, key + "_Metallic"), ArmoryMat.FindTex(d, key + "_Roughness"), null, ArmoryMat.FindTex(d, key + "_Emissive"));
    }

    static Material EchoMat(string n)
    {
        string d = Src + "/Characters/04/textures";
        if (n.StartsWith("FE_helmet"))
            return ArmoryMat.Lit("SOL_Echo_Helmet", ArmoryMat.FindTex(d, "FE_helmet_06_C"), null, null, null, null, null, Color.white, 0.45f);
        return ArmoryMat.Lit("SOL_Echo_Outfit", ArmoryMat.FindTex(d, "BulletstormSoldieroutfitcolor"), ArmoryMat.FindTex(d, "Echosoldiernorm"), null, null, null, null, Color.white, 0.3f);
    }

    public const float HeadHeight = 1.58f;   // head bone (base of the skull) above the feet

    public static void BuildSoldiers(WeaponCatalog cat, AnimatorController ctrl)
    {
        Directory.CreateDirectory(SoldierPrefabs);
        var t0 = new List<GameObject>(); var t1 = new List<GameObject>();
        foreach (var s in Soldiers())
        {
            var imp = AssetImporter.GetAtPath(s.model) as ModelImporter;
            if (imp == null) { Debug.LogWarning("[Armory] soldier model missing: " + s.model); continue; }
            // materials: external URP materials remapped onto the model
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(s.model);
            var names = new HashSet<string>();
            foreach (var r in asset.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) if (m != null) names.Add(m.name);
            foreach (var n in names)
            {
                var m = s.mat(n);
                if (m != null) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), n), m);
            }
            imp.importAnimation = false;
            imp.SaveAndReimport();
            var avatar = MakeHumanoid(s.model, 1.8f);
            if (avatar == null) continue;
            asset = AssetDatabase.LoadAssetAtPath<GameObject>(s.model);

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            inst.name = "SOL_" + s.id;
            if (!inst.TryGetComponent<Animator>(out var anim)) anim = inst.AddComponent<Animator>();
            anim.avatar = avatar; anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            // same build for every soldier: scale so the head bone sits at HeadHeight (eyes ~1.67 m, ~1.8 m tall)
            inst.transform.localScale = Vector3.one;
            var headBone = anim.GetBoneTransform(HumanBodyBones.Head);
            if (headBone != null && headBone.position.y > 0.3f)
            {
                float k = HeadHeight / (headBone.position.y - inst.transform.position.y);
                inst.transform.localScale = Vector3.one * k;
                Debug.Log($"[Armory] {s.id}: head {headBone.position.y / k:F2} m -> scale {k:F3}");
            }
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                smr.updateWhenOffscreen = true;   // dying / crouching poses leave the bind bounds
                smr.skinnedMotionVectors = false;
            }
            string p = SoldierPrefabs + "/SOL_" + s.id + ".prefab";
            var pf = PrefabUtility.SaveAsPrefabAsset(inst, p);
            Object.DestroyImmediate(inst);
            (s.team == 0 ? t0 : t1).Add(pf);
        }
        cat.team0Soldiers = t0.ToArray();
        cat.team1Soldiers = t1.ToArray();
        cat.soldierController = ctrl;
        EditorUtility.SetDirty(cat);
        Debug.Log($"[Armory] soldiers: RED {t0.Count}, BLUE {t1.Count}");
    }

    // ------------------------------------------------------------------ clips
    enum Kind { Loop, Turn, Death, Upper, UpperLoop, Jump }

    static ModelImporterClipAnimation[] ClipSettings(ModelImporter imp, string name, Kind k)
    {
        var src = imp.defaultClipAnimations;
        if (src == null || src.Length == 0) return null;
        var c = src.OrderByDescending(x => x.lastFrame - x.firstFrame).First();
        // ActorCore files carry a 1-frame "0_T-Pose" take first: bind the clip to the longest real take.
        var takes = imp.importedTakeInfos;
        if (takes != null && takes.Length > 1)
        {
            var t = takes.Where(x => !x.name.Contains("T-Pose")).OrderByDescending(x => x.stopTime - x.startTime).FirstOrDefault();
            if (!string.IsNullOrEmpty(t.name))
            {
                c.takeName = t.name;
                c.firstFrame = Mathf.Round(t.startTime * t.sampleRate);
                c.lastFrame = Mathf.Round(t.stopTime * t.sampleRate);
            }
        }
        c.name = name;
        bool loop = k == Kind.Loop || k == Kind.UpperLoop;
        c.loopTime = loop; c.loopPose = false;
        c.lockRootRotation = k != Kind.Turn; c.keepOriginalOrientation = true;
        c.lockRootHeightY = true; c.keepOriginalPositionY = true; c.heightFromFeet = false;
        c.lockRootPositionXZ = k == Kind.Death || k == Kind.Upper || k == Kind.UpperLoop || k == Kind.Turn;
        c.keepOriginalPositionXZ = true;
        c.mirror = false;
        return new[] { c };
    }

    public static Avatar XBot()
    {
        string p = Pro + "/X Bot.fbx";
        var imp = (ModelImporter)AssetImporter.GetAtPath(p);
        var av = AssetDatabase.LoadAllAssetsAtPath(p).OfType<Avatar>().FirstOrDefault();
        if (imp.animationType == ModelImporterAnimationType.Human && av != null && av.isHuman && av.isValid) return av;
        imp.importAnimation = false;
        return MakeHumanoid(p, 0f);
    }

    static AnimationClip ImportMixamo(string folder, string file, Kind k, Avatar xbot)
    {
        string p = folder + "/" + file + ".fbx";
        var imp = AssetImporter.GetAtPath(p) as ModelImporter;
        if (imp == null) { Debug.LogWarning("[Armory] clip missing " + p); return null; }
        bool dirty = imp.animationType != ModelImporterAnimationType.Human || imp.avatarSetup != ModelImporterAvatarSetup.CopyFromOther || imp.sourceAvatar != xbot;
        imp.animationType = ModelImporterAnimationType.Human;
        imp.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
        imp.sourceAvatar = xbot;
        imp.importAnimation = true;
        imp.importBlendShapes = false;
        if (dirty) imp.SaveAndReimport();
        imp.clipAnimations = ClipSettings(imp, file, k);
        imp.SaveAndReimport();
        return LoadClip(p);
    }

    /// <summary>Imports an ActorCore clip as an in-place loop (inspection / cover clips).</summary>
    public static AnimationClip ImportActorCoreLoop(string dir) => ImportActorCore(dir, Kind.Loop);

    static AnimationClip ImportActorCore(string dir, Kind k)
    {
        string folder = Anims + "/" + dir;
        var fbx = Directory.GetFiles(folder, "*.fbx").FirstOrDefault();
        if (fbx == null) { Debug.LogWarning("[Armory] no fbx in " + folder); return null; }
        string p = fbx.Replace('\\', '/');
        var imp = (ModelImporter)AssetImporter.GetAtPath(p);
        imp.importAnimation = true;
        imp.importBlendShapes = false;
        imp.materialImportMode = ModelImporterMaterialImportMode.None;
        if (imp.animationType != ModelImporterAnimationType.Generic && imp.animationType != ModelImporterAnimationType.Human) imp.animationType = ModelImporterAnimationType.Generic;
        imp.SaveAndReimport();
        var clips = ClipSettings(imp, "AC" + dir + "_" + Path.GetFileNameWithoutExtension(p), k);
        MakeHumanoid(p, 0f, clips);
        return LoadClip(p);
    }

    static AnimationClip LoadClip(string p) =>
        AssetDatabase.LoadAllAssetsAtPath(p).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));

    // ------------------------------------------------------------------ controller
    /// <summary>Stand / crouch blend time (s): short, so crouching is near instant.</summary>
    public const float CrouchBlend = 0.08f;

    // The existing soldier controller with every Crouch-triggered transition shortened to CrouchBlend (no full rebuild).
    [MenuItem("Tools/NoMansLand/Armory/Patch Crouch Speed")]
    public static void PatchCrouch()
    {
        var ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (ac == null) { Debug.LogError("[Armory] soldier controller missing"); return; }
        int n = 0;
        void Walk(AnimatorStateMachine sm)
        {
            foreach (var cs in sm.states)
                foreach (var t in cs.state.transitions)
                    if (t.conditions.Any(c => c.parameter == "Crouch") && t.duration > CrouchBlend) { t.duration = CrouchBlend; t.hasExitTime = false; EditorUtility.SetDirty(t); n++; }
            foreach (var t in sm.anyStateTransitions)
                if (t.conditions.Any(c => c.parameter == "Crouch") && t.duration > CrouchBlend) { t.duration = CrouchBlend; EditorUtility.SetDirty(t); n++; }
            foreach (var c in sm.stateMachines) Walk(c.stateMachine);
        }
        foreach (var l in ac.layers) Walk(l.stateMachine);
        EditorUtility.SetDirty(ac);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] crouch transitions shortened: {n}");
    }

    public static AnimatorController BuildAnimator(WeaponCatalog cat)
    {
        Directory.CreateDirectory(Out);
        var xbot = XBot();
        if (xbot == null) { Debug.LogError("[Armory] X Bot avatar failed"); return null; }

        AnimationClip P(string f, Kind k) => ImportMixamo(Pro, f, k, xbot);
        AnimationClip B(string f, Kind k) => ImportMixamo(Basic, f, k, xbot);

        var idle = P("idle aiming", Kind.Loop);
        string[] dirs = { "forward", "forward left", "forward right", "left", "right", "backward", "backward left", "backward right" };
        Vector2[] dv = { new Vector2(0, 1), new Vector2(-0.707f, 0.707f), new Vector2(0.707f, 0.707f), new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(-0.707f, -0.707f), new Vector2(0.707f, -0.707f) };
        var walk = dirs.Select(d => P("walk " + d, Kind.Loop)).ToArray();
        var run = dirs.Select(d => P("run " + d, Kind.Loop)).ToArray();
        var sprint = dirs.Select(d => P("sprint " + d, Kind.Loop)).ToArray();
        var fastRun = ImportActorCore("10", Kind.Loop);
        var cIdle = P("idle crouching aiming", Kind.Loop);
        var cWalk = dirs.Select(d => P("walk crouching " + d, Kind.Loop)).ToArray();
        var turnL = P("turn 90 left", Kind.Turn);
        var turnR = ImportActorCore("02", Kind.Turn) ?? P("turn 90 right", Kind.Turn);
        var cTurnL = ImportActorCore("05", Kind.Turn) ?? P("crouching turn 90 left", Kind.Turn);
        var cTurnR = P("crouching turn 90 right", Kind.Turn);
        var jumpUp = P("jump up", Kind.Jump); var jumpLoop = P("jump loop", Kind.Loop); var jumpDown = P("jump down", Kind.Jump);
        string[] deathNames = { "death from the front", "death from the back", "death from right", "death from front headshot", "death from back headshot", "death crouching headshot front" };
        var deaths = deathNames.Select(d => P(d, Kind.Death)).ToList();
        deaths.Add(ImportActorCore("01", Kind.Death));
        var shoot = ImportActorCore("09", Kind.UpperLoop) ?? B("firing rifle", Kind.UpperLoop);
        var shootCrouch = ImportActorCore("04", Kind.UpperLoop) ?? shoot;
        var reload = B("reloading", Kind.Upper);
        var cReload = ImportActorCore("07", Kind.Upper) ?? reload;
        var toss = B("toss grenade", Kind.Upper);
        var door = ImportActorCore("08", Kind.Upper);
        var hit = B("hit reaction", Kind.Upper);
        var aimIdle = B("rifle aiming idle", Kind.Loop) ?? idle;

        // clip timings for SoldierBody
        if (reload != null) cat.reloadClipSeconds = reload.length;
        if (cReload != null) cat.crouchReloadClipSeconds = cReload.length;
        float cs = ClipSpeed(cWalk[0], 1.3f); cat.crouchClipSpeed = cs;
        var sprintFwd = fastRun != null && ClipSpeed(fastRun, 0f) > 4f ? fastRun : sprint[0];
        cat.sprintClipSpeed = ClipSpeed(sprintFwd, 6.2f);
        EditorUtility.SetDirty(cat);

        // upper body mask
        string maskPath = Out + "/UpperBody.mask";
        var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(maskPath);
        if (mask == null) { mask = new AvatarMask(); AssetDatabase.CreateAsset(mask, maskPath); }
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
        {
            var bp = (AvatarMaskBodyPart)i;
            bool on = bp == AvatarMaskBodyPart.Body || bp == AvatarMaskBodyPart.Head || bp == AvatarMaskBodyPart.LeftArm || bp == AvatarMaskBodyPart.RightArm
                   || bp == AvatarMaskBodyPart.LeftFingers || bp == AvatarMaskBodyPart.RightFingers || bp == AvatarMaskBodyPart.LeftHandIK || bp == AvatarMaskBodyPart.RightHandIK;
            mask.SetHumanoidBodyPartActive(bp, on);
        }
        EditorUtility.SetDirty(mask);

        AssetDatabase.DeleteAsset(ControllerPath);
        var ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        foreach (var f in new[] { "MoveX", "MoveZ", "Speed", "Turn" }) ac.AddParameter(f, AnimatorControllerParameterType.Float);
        foreach (var b in new[] { "Crouch", "Grounded", "Dead", "Shoot", "CrouchReload" }) ac.AddParameter(b, AnimatorControllerParameterType.Bool);
        ac.AddParameter("DeathIndex", AnimatorControllerParameterType.Int);
        foreach (var t in new[] { "Reload", "Throw", "Hit", "Door" }) ac.AddParameter(t, AnimatorControllerParameterType.Trigger);
        ac.AddParameter(new AnimatorControllerParameter { name = "LocoSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        ac.AddParameter(new AnimatorControllerParameter { name = "ReloadSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
        var pars = ac.parameters; foreach (var pr in pars) if (pr.name == "Grounded") pr.defaultBool = true; ac.parameters = pars;

        // ---- base layer
        var sm = ac.layers[0].stateMachine;
        var moveTree = new BlendTree { name = "Move", blendType = BlendTreeType.FreeformDirectional2D, blendParameter = "MoveX", blendParameterY = "MoveZ", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(moveTree, ac);
        moveTree.AddChild(idle, Vector2.zero);
        for (int i = 0; i < 8; i++) if (walk[i] != null) moveTree.AddChild(walk[i], dv[i] * ClipSpeed(walk[i], 1.6f));
        for (int i = 0; i < 8; i++) if (run[i] != null) moveTree.AddChild(run[i], dv[i] * ClipSpeed(run[i], 3.8f));
        for (int i = 0; i < 8; i++)
        {
            var c = i == 0 ? sprintFwd : sprint[i];
            if (c != null) moveTree.AddChild(c, dv[i] * Mathf.Max(ClipSpeed(c, 6.2f), ClipSpeed(run[i], 3.8f) + 1.2f));
        }
        var crouchTree = new BlendTree { name = "Crouch", blendType = BlendTreeType.FreeformDirectional2D, blendParameter = "MoveX", blendParameterY = "MoveZ", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(crouchTree, ac);
        crouchTree.AddChild(cIdle, Vector2.zero);
        for (int i = 0; i < 8; i++) if (cWalk[i] != null) crouchTree.AddChild(cWalk[i], dv[i] * ClipSpeed(cWalk[i], 1.3f));

        var move = sm.AddState("Move", new Vector3(300, 0)); move.motion = moveTree; move.speedParameter = "LocoSpeed"; move.speedParameterActive = true;
        var crouch = sm.AddState("Crouch", new Vector3(300, 120)); crouch.motion = crouchTree; crouch.speedParameter = "LocoSpeed"; crouch.speedParameterActive = true;
        sm.defaultState = move;
        var sTurnL = State(sm, "TurnL", turnL, 560, -60); var sTurnR = State(sm, "TurnR", turnR, 560, 0);
        var sCTurnL = State(sm, "CrouchTurnL", cTurnL, 560, 120); var sCTurnR = State(sm, "CrouchTurnR", cTurnR, 560, 180);
        var sUp = State(sm, "JumpUp", jumpUp, 60, -160); var sAir = State(sm, "Air", jumpLoop, 300, -160); var sLand = State(sm, "Land", jumpDown, 560, -160);

        Tr(move, crouch, CrouchBlend, If("Crouch"));
        Tr(crouch, move, CrouchBlend, IfNot("Crouch"));
        TurnPair(move, sTurnL, sTurnR, false);
        TurnPair(crouch, sCTurnL, sCTurnR, true);
        foreach (var s in new[] { move, crouch, sTurnL, sTurnR, sCTurnL, sCTurnR }) Tr(s, sUp, 0.12f, IfNot("Grounded"));
        Tr(sUp, sAir, 0.15f, null, 0.85f);
        Tr(sUp, sLand, 0.1f, If("Grounded"));
        Tr(sAir, sLand, 0.1f, If("Grounded"));
        Tr(sLand, crouch, CrouchBlend, If("Crouch"));
        Tr(sLand, move, 0.2f, null, 0.55f);
        Tr(sLand, move, 0.15f, Greater("Speed", 1.0f));
        for (int i = 0; i < deaths.Count; i++)
        {
            if (deaths[i] == null) continue;
            var d = State(sm, "Death_" + i, deaths[i], 900, -200 + i * 60);
            var t = sm.AddAnyStateTransition(d);
            t.canTransitionToSelf = false; t.duration = 0.15f; t.hasExitTime = false;
            t.AddCondition(AnimatorConditionMode.If, 0, "Dead");
            t.AddCondition(AnimatorConditionMode.Equals, i, "DeathIndex");
        }

        // ---- upper body (actions only: SoldierBody fades the weight in while one plays)
        var upper = new AnimatorStateMachine { name = "Upper", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(upper, ac);
        ac.AddLayer(new AnimatorControllerLayer { name = "Upper", stateMachine = upper, avatarMask = mask, blendingMode = AnimatorLayerBlendingMode.Override, defaultWeight = 0f });
        var uAim = State(upper, "Aim", aimIdle, 300, 0); upper.defaultState = uAim;
        var uShoot = State(upper, "Shoot", shoot, 560, -60);
        var uShootC = State(upper, "ShootCrouch", shootCrouch, 560, 0);
        var uReload = State(upper, "Reload", reload, 560, 80); uReload.speedParameter = "ReloadSpeed"; uReload.speedParameterActive = true;
        var uReloadC = State(upper, "CrouchReload", cReload, 560, 140); uReloadC.speedParameter = "ReloadSpeed"; uReloadC.speedParameterActive = true;
        var uThrow = State(upper, "Throw", toss, 560, 200);
        var uDoor = State(upper, "Door", door ?? toss, 560, 260);
        Tr(uAim, uShoot, 0.08f, If("Shoot"), -1f, IfNot("Crouch"));
        Tr(uAim, uShootC, 0.08f, If("Shoot"), -1f, If("Crouch"));
        Tr(uShoot, uAim, 0.15f, IfNot("Shoot"));
        Tr(uShootC, uAim, 0.15f, IfNot("Shoot"));
        Tr(uShoot, uShootC, 0.15f, If("Crouch"));
        Tr(uShootC, uShoot, 0.15f, IfNot("Crouch"));
        AnyTr(upper, uReload, "Reload", IfNot("Crouch"));
        AnyTr(upper, uReloadC, "Reload", If("Crouch"));
        AnyTr(upper, uThrow, "Throw", null);
        AnyTr(upper, uDoor, "Door", null);
        foreach (var s in new[] { uReload, uReloadC, uThrow, uDoor }) Tr(s, uAim, 0.2f, null, 0.92f);

        // ---- hit reactions (additive, last layer: also the IK pass)
        var hitSm = new AnimatorStateMachine { name = "Hit", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(hitSm, ac);
        ac.AddLayer(new AnimatorControllerLayer { name = "Hit", stateMachine = hitSm, avatarMask = mask, blendingMode = AnimatorLayerBlendingMode.Additive, defaultWeight = 1f, iKPass = true });
        var hEmpty = hitSm.AddState("Empty", new Vector3(300, 0)); hitSm.defaultState = hEmpty;
        var hReact = State(hitSm, "HitReact", hit, 560, 0);
        var ht = hitSm.AddAnyStateTransition(hReact); ht.canTransitionToSelf = true; ht.duration = 0.05f; ht.hasExitTime = false;
        ht.AddCondition(AnimatorConditionMode.If, 0, "Hit");
        Tr(hReact, hEmpty, 0.2f, null, 0.8f);

        // the base layer must not be an IK layer twice; the layers array is a copy
        var layers = ac.layers; layers[0].iKPass = false; ac.layers = layers;
        EditorUtility.SetDirty(ac);
        AssetDatabase.SaveAssets();
        Debug.Log($"[Armory] animator built: reload clip {cat.reloadClipSeconds:F2}s, crouch reload {cat.crouchReloadClipSeconds:F2}s, crouch speed {cat.crouchClipSpeed:F2}, sprint speed {cat.sprintClipSpeed:F2}");
        return ac;
    }

    static float ClipSpeed(AnimationClip c, float fallback)
    {
        if (c == null) return fallback;
        Vector3 v = c.averageSpeed; v.y = 0f;
        float s = v.magnitude;
        return s > 0.3f && s < 12f ? s : fallback;
    }

    static AnimatorState State(AnimatorStateMachine sm, string name, Motion m, float x, float y)
    {
        var s = sm.AddState(name, new Vector3(x, y));
        s.motion = m;
        return s;
    }

    struct Cond { public AnimatorConditionMode mode; public float th; public string p; }
    static Cond? If(string p) => new Cond { mode = AnimatorConditionMode.If, p = p };
    static Cond? IfNot(string p) => new Cond { mode = AnimatorConditionMode.IfNot, p = p };
    static Cond? Greater(string p, float v) => new Cond { mode = AnimatorConditionMode.Greater, p = p, th = v };
    static Cond? Less(string p, float v) => new Cond { mode = AnimatorConditionMode.Less, p = p, th = v };

    static AnimatorStateTransition Tr(AnimatorState a, AnimatorState b, float dur, Cond? c, float exit = -1f, Cond? c2 = null, Cond? c3 = null)
    {
        var t = a.AddTransition(b);
        t.duration = dur;
        t.hasExitTime = exit >= 0f;
        if (exit >= 0f) t.exitTime = exit;
        foreach (var k in new[] { c, c2, c3 }) if (k.HasValue) t.AddCondition(k.Value.mode, k.Value.th, k.Value.p);
        return t;
    }

    static void AnyTr(AnimatorStateMachine sm, AnimatorState to, string trigger, Cond? c)
    {
        var t = sm.AddAnyStateTransition(to);
        t.canTransitionToSelf = false; t.duration = 0.12f; t.hasExitTime = false;
        t.AddCondition(AnimatorConditionMode.If, 0, trigger);
        if (c.HasValue) t.AddCondition(c.Value.mode, c.Value.th, c.Value.p);
    }

    static void TurnPair(AnimatorState from, AnimatorState l, AnimatorState r, bool crouch)
    {
        Tr(from, l, 0.15f, Less("Turn", -0.45f), -1f, Less("Speed", 0.3f));
        Tr(from, r, 0.15f, Greater("Turn", 0.45f), -1f, Less("Speed", 0.3f));
        foreach (var t in new[] { l, r })
        {
            Tr(t, from, 0.2f, Greater("Speed", 0.6f));
            Tr(t, from, 0.25f, null, 0.9f);
            Tr(t, from, CrouchBlend, crouch ? IfNot("Crouch") : If("Crouch"));
        }
        Tr(l, from, 0.25f, Greater("Turn", -0.15f));
        Tr(r, from, 0.25f, Less("Turn", 0.15f));
    }
}
