using UnityEngine;
using UnityEngine.Rendering;

// First-person arms: the soldier's own sleeves and gloves, cut down to the arms by the armory (FPA_<soldier>), drawn
// together with the first-person gun. Posed every frame right after the gun: shoulders fixed under the camera, both
// hands placed on the gun's grips (HandGrip frames, same as every third-person soldier), fingers closed by the grip
// pose clips. The animator is stepped here (Drive), so the hands sit on this frame's gun, never one frame behind.
[DisallowMultipleComponent]
public class FirstPersonArms : MonoBehaviour
{
    static readonly int PGrip = Animator.StringToHash("Grip");
    public enum Grip { Rifle = 0, Pistol = 1, Vertical = 2, Grenade = 3, Free = 4 }

    // shoulder line in camera space and how far the torso is turned to the right (bladed stance)
    public static Vector3 RifleShoulders = new Vector3(0.02f, -0.255f, -0.08f);
    public static float RifleTwist = 22f;
    public static Vector3 PistolShoulders = new Vector3(0.0f, -0.26f, -0.06f);
    public static float PistolTwist = 6f;
    public static float Reach = 0.92f;          // fraction of the arm a hand may reach before the shoulders move forward
    public static Vector3 RightElbowHint = new Vector3(0.45f, -0.5f, -0.05f);
    public static Vector3 LeftElbowHint = new Vector3(-0.4f, -0.55f, 0.15f);
    // pistols: both arms pushed out towards the gun, elbows down (forearms rise from below, not across the view)
    public static Vector3 PistolRightElbowHint = new Vector3(0.22f, -0.75f, 0.1f);
    public static Vector3 PistolLeftElbowHint = new Vector3(-0.22f, -0.75f, 0.1f);

    Animator _anim;
    ShareBones _share;
    Transform _lUp, _rUp, _lHand, _rHand;
    Vector3 _midRoot; bool _measured, _rotOnly;
    // measured hands: IK goal = hand frame * fix; palm contact point from the wrist in goal space
    Quaternion _rFix = Quaternion.identity, _lFix = Quaternion.identity;
    Vector3 _rOff = new Vector3(0.05f, -0.015f, 0f), _lOff = new Vector3(-0.05f, -0.015f, 0f);
    Vector3 _rPos, _lPos, _rHint, _lHint; Quaternion _rRot = Quaternion.identity, _lRot = Quaternion.identity; float _rW, _lW;
    Vector3 _shoulders; float _push, _twist, _armLen = 0.5f; bool _hasPose;

    public Animator Anim => _anim;

    public static FirstPersonArms Create(GameObject prefab, Transform parent, int layer)
    {
        if (prefab == null) return null;
        var go = Instantiate(prefab, parent);
        go.name = "FP_Arms";
        if (!go.TryGetComponent<FirstPersonArms>(out var a)) a = go.AddComponent<FirstPersonArms>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            if (r is SkinnedMeshRenderer s) { s.updateWhenOffscreen = true; s.skinnedMotionVectors = false; }
        }
        a.Init();
        return a;
    }

    void Init()
    {
        _anim = GetComponent<Animator>();
        if (_anim == null) return;
        _anim.applyRootMotion = false;
        _anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        _anim.enabled = false;               // stepped by Drive
        _lUp = _anim.GetBoneTransform(HumanBodyBones.LeftUpperArm); _rUp = _anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
        _lHand = _anim.GetBoneTransform(HumanBodyBones.LeftHand); _rHand = _anim.GetBoneTransform(HumanBodyBones.RightHand);
        _share = ShareBones.Find(transform, false);
    }

    /// <summary>
    /// Hand axes of this avatar for a known IK goal (identity): fingers from the wrist to the middle knuckle, palm normal
    /// from the knuckle line. Gives the goal for any hand frame without relying on the rig's bone axes.
    /// </summary>
    void Calibrate(bool right)
    {
        Transform h = right ? _rHand : _lHand;
        Transform mid = _anim.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal);
        Transform idx = _anim.GetBoneTransform(right ? HumanBodyBones.RightIndexProximal : HumanBodyBones.LeftIndexProximal);
        Transform lit = _anim.GetBoneTransform(right ? HumanBodyBones.RightLittleProximal : HumanBodyBones.LeftLittleProximal);
        if (h == null || mid == null || idx == null || lit == null) return;
        Vector3 f = mid.position - h.position; float len = f.magnitude; if (len < 1e-4f) return; f /= len;
        Vector3 side = idx.position - lit.position;      // towards the thumb
        Vector3 palm = (right ? Vector3.Cross(f, side) : Vector3.Cross(side, f)).normalized;
        // goal is identity here, so goal space = world space
        var fix = Quaternion.Inverse(Quaternion.LookRotation(f, palm));
        Vector3 off = f * (len * 0.5f) + palm * (0.017f * transform.lossyScale.y);
        if (right) { _rFix = fix; _rOff = off; } else { _lFix = fix; _lOff = off; }
    }

    void Measure()
    {
        // shoulder line of the base pose (no IK), in root space
        _rW = _lW = 0f;
        _anim.Update(0f);
        if (_lUp != null && _rUp != null) _midRoot = transform.InverseTransformPoint((_lUp.position + _rUp.position) * 0.5f);
        var lo = _anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        if (_rUp != null && lo != null && _rHand != null)
            _armLen = (Vector3.Distance(_rUp.position, lo.position) + Vector3.Distance(lo.position, _rHand.position)) / Mathf.Max(0.01f, transform.lossyScale.y);
        // both hands turned to the identity goal (rotation only), then read back
        _rRot = _lRot = Quaternion.identity; _rW = _lW = 1f; _rotOnly = true;
        _anim.Update(0f);
        Calibrate(true); Calibrate(false);
        _rotOnly = false; _rW = _lW = 0f;
        _measured = true;
    }

    /// <summary>Places the arms under the camera (parent) and steps the animator with both hands on their goals.</summary>
    /// <param name="right">palm frame of the right hand (world), weight</param>
    public void Drive(Grip grip, bool pistol, HandGrip.Frame right, float rightW, HandGrip.Frame left, float leftW, float dt)
    {
        if (_anim == null) return;
        if (!_measured) Measure();
        Vector3 sh = pistol ? PistolShoulders : RifleShoulders;
        float tw = pistol ? PistolTwist : RifleTwist;
        if (!_hasPose) { _shoulders = sh; _twist = tw; _hasPose = true; }
        float k = 1f - Mathf.Exp(-10f * dt);
        _shoulders = Vector3.Lerp(_shoulders, sh, k); _twist = Mathf.Lerp(_twist, tw, k);

        _rRot = right.rot * _rFix; _rPos = right.palm - _rRot * _rOff; _rW = rightW;
        _lRot = left.rot * _lFix; _lPos = left.palm - _lRot * _lOff; _lW = leftW;

        // shoulders: the stance, pushed forward as far as a long gun's hand guard needs (never back)
        var p = transform.parent;
        transform.localRotation = Quaternion.Euler(0f, _twist, 0f);
        Vector3 basePos = _shoulders - transform.localRotation * Vector3.Scale(_midRoot, transform.localScale);
        transform.localPosition = basePos + Vector3.forward * _push;
        if (p != null)
        {
            float reach = _armLen * Reach * transform.lossyScale.y / Mathf.Max(0.01f, p.lossyScale.y);
            float need = Mathf.Max(PushFor(_rUp, _rPos, _rW, reach, p), PushFor(_lUp, _lPos, _lW, reach, p));
            _push = _hasPush ? Mathf.Lerp(_push, need, k) : need; _hasPush = true;
        }
        transform.localPosition = basePos + Vector3.forward * _push;
        Vector3 rh = pistol ? PistolRightElbowHint : RightElbowHint, lh = pistol ? PistolLeftElbowHint : LeftElbowHint;
        _rHint = p != null ? p.TransformPoint(rh) : transform.TransformPoint(rh);
        _lHint = p != null ? p.TransformPoint(lh) : transform.TransformPoint(lh);

        _anim.SetInteger(PGrip, (int)grip);
        _anim.Update(dt);
        _share?.Apply();
    }

    public int IkCalls { get; private set; }

    /// <summary>Test: how far each wrist ended from its goal (cm) and the rotation error (degrees).</summary>
    public string Report()
    {
        if (_anim == null) return "no animator";
        string H(Transform h, Vector3 p, Quaternion r, AvatarIKGoal g)
        {
            if (h == null) return "-";
            return $"{Vector3.Distance(h.position, p) * 100f:F1}cm ikRot {Quaternion.Angle(_anim.GetIKRotation(g), r):F0}deg ikPos {Vector3.Distance(_anim.GetIKPosition(g), p) * 100f:F1}cm";
        }
        float arm = 0f;
        var lo = _anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        if (_rUp != null && lo != null && _rHand != null) arm = Vector3.Distance(_rUp.position, lo.position) + Vector3.Distance(lo.position, _rHand.position);
        var pr = transform.parent;
        string L(HumanBodyBones b) { var t = _anim.GetBoneTransform(b); if (t == null || pr == null) return "-"; var v = pr.InverseTransformPoint(t.position); return $"({v.x:F2},{v.y:F2},{v.z:F2})"; }
        string geo = $"push {_push:F2} sh R{L(HumanBodyBones.RightUpperArm)} L{L(HumanBodyBones.LeftUpperArm)} el R{L(HumanBodyBones.RightLowerArm)} L{L(HumanBodyBones.LeftLowerArm)} wr R{L(HumanBodyBones.RightHand)} L{L(HumanBodyBones.LeftHand)}";
        return geo + $" ik {IkCalls} scale {transform.lossyScale.y:F3} arm {arm * 100f:F0}cm R {H(_rHand, _rPos, _rRot, AvatarIKGoal.RightHand)} | L {H(_lHand, _lPos, _lRot, AvatarIKGoal.LeftHand)} | shoulderToR {(_rUp != null ? Vector3.Distance(_rUp.position, _rPos) * 100f : 0f):F0}cm shoulderToL {(_lUp != null ? Vector3.Distance(_lUp.position, _lPos) * 100f : 0f):F0}cm";
    }

    bool _hasPush;

    // how far forward (parent space) the shoulders must sit, from the stance position, for this wrist goal to be in reach
    float PushFor(Transform shoulder, Vector3 goal, float w, float reach, Transform parent)
    {
        if (shoulder == null || w < 0.01f) return 0f;
        Vector3 s = parent.InverseTransformPoint(shoulder.position) - Vector3.forward * _push;
        Vector3 d = parent.InverseTransformPoint(goal) - s;
        float lat2 = d.x * d.x + d.y * d.y, r2 = reach * reach;
        float t = lat2 >= r2 ? d.z : d.z - Mathf.Sqrt(r2 - lat2);
        return Mathf.Clamp(t, 0f, 0.3f);
    }

    void OnAnimatorIK(int layer)
    {
        if (_anim == null) return;
        IkCalls++;
        Set(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, _rPos, _rRot, _rHint, _rW);
        Set(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, _lPos, _lRot, _lHint, _lW);
    }

    void Set(AvatarIKGoal g, AvatarIKHint h, Vector3 p, Quaternion r, Vector3 hint, float w)
    {
        _anim.SetIKPositionWeight(g, _rotOnly ? 0f : w); _anim.SetIKRotationWeight(g, w);
        _anim.SetIKPosition(g, p); _anim.SetIKRotation(g, r);
        _anim.SetIKHintPositionWeight(h, _rotOnly ? 0f : w * 0.8f); _anim.SetIKHintPosition(h, hint);
    }
}
