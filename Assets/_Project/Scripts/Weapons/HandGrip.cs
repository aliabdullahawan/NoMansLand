using UnityEngine;

// Where and how each hand holds a gun, in gun space (+Z barrel, +Y up, +X right, origin = right-hand grip).
// A frame is the palm's contact point plus the hand's orientation: +Z = along the metacarpals (wrist to knuckles),
// +Y = the way the palm faces. Each rig turns that into its own IK goal (FirstPersonArms measures its hands).
// Used by the first-person arms and by every third-person soldier, so all hands hold all guns the same way.
public enum GripStyle { Rifle, Pistol, Vertical }

public static class HandGrip
{
    // tunables (checked with Armory > Capture FP Hands)
    public static float RifleRake = 18f;           // pistol-grip angle (bottom leans back), degrees
    public static float PistolRake = 14f;
    // a straight stock's wrist (shotguns, bolt rifles) sits just under the sight line: the hand holds it from below and
    // to the right (palm up and in, thumb over the top), so the wrist and sleeve stay under the gun
    public static Vector3 StraightFingers = new Vector3(-0.3f, 0.12f, 0.95f);
    public static Vector3 StraightPalmOut = new Vector3(-0.55f, 0.83f, 0f);
    public static Vector3 StraightPalmNudge = new Vector3(0.014f, -0.036f, 0.005f);
    public static float GripHalfWidth = 0.016f;     // half thickness of a pistol grip
    public static Vector3 RightPalmNudge = new Vector3(0.004f, 0.012f, -0.012f);   // x right, y down the grip, z forward
    public static float GuardTilt = 20f;            // support palm turned toward the right side of the hand guard
    public static float GuardFingerYaw = 40f;       // support fingers point forward and across, to the right
    public static Vector3 LeftGuardNudge = new Vector3(-0.012f, -0.004f, 0f);
    public static float PostRadius = 0.017f;        // vertical fore grip
    public static Vector3 PistolSupportNudge = new Vector3(-0.036f, -0.02f, 0.004f);
    // pistols: both hands a little further down the grip than a rifle hand, so the slide and sights stand clear above
    // the gloves in first person (a high grip with bulky gloves hides most of a compact pistol)
    public static float PistolHandsLower = 0.009f;
    // the support hand holds a long hand guard no further than this in front of the grip hand (metres): a shooter's
    // arm length, not the barrel length, sets where the left hand goes, so long rifles don't drag the shoulders forward
    public static float MaxSupportSpan = 0.34f;

    public struct Frame
    {
        public Vector3 palm; public Quaternion rot;
        public Frame(Vector3 p, Quaternion r) { palm = p; rot = r; }
        public Frame ToWorld(Transform t) => new Frame(t.TransformPoint(palm), t.rotation * rot);
    }

    /// <summary>Hand orientation: metacarpals along fingers, palm facing palmOut.</summary>
    public static Quaternion Hand(Vector3 fingers, Vector3 palmOut)
    {
        Vector3 f = fingers.normalized;
        return Quaternion.LookRotation(f, Vector3.ProjectOnPlane(palmOut, f).normalized);
    }

    public static GripStyle StyleOf(GunModel gun, bool pistol) =>
        pistol ? GripStyle.Pistol : gun != null && gun.VerticalGrip ? GripStyle.Vertical : GripStyle.Rifle;

    /// <summary>Right hand on the pistol grip (handshake grip, palm on the right panel, thumb round the left side) or round a straight stock's wrist.</summary>
    public static Frame Right(GunModel gun, bool pistol)
    {
        Vector3 g = gun != null && gun.grip != null ? gun.transform.InverseTransformPoint(gun.grip.position) : Vector3.zero;
        if (!pistol && gun != null && gun.StraightStock) return new Frame(g + StraightPalmNudge, Hand(StraightFingers, StraightPalmOut));
        float a = (pistol ? PistolRake : RifleRake) * Mathf.Deg2Rad;
        Vector3 down = new Vector3(0f, -Mathf.Cos(a), -Mathf.Sin(a));     // along the grip, downwards
        Vector3 fwd = new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a));       // across the grip, forwards
        Vector3 palm = g + Vector3.right * (GripHalfWidth + RightPalmNudge.x) + down * (RightPalmNudge.y + (pistol ? PistolHandsLower : 0f)) + fwd * RightPalmNudge.z;
        return new Frame(palm, Hand(fwd, Vector3.left));
    }

    /// <summary>Support hand: under the hand guard, on a vertical grip, or wrapped over the right hand on a pistol.</summary>
    public static Frame Left(GunModel gun, GripStyle style)
    {
        Vector3 fore = gun != null && gun.foregrip != null ? gun.transform.InverseTransformPoint(gun.foregrip.position) : new Vector3(0f, -0.02f, 0.3f);
        switch (style)
        {
            case GripStyle.Pistol:
            {
                float a = PistolRake * Mathf.Deg2Rad;
                Vector3 fwd = new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a));
                Vector3 g = gun != null && gun.grip != null ? gun.transform.InverseTransformPoint(gun.grip.position) : Vector3.zero;
                Vector3 palmOut = new Vector3(0.92f, 0.38f, 0f);
                Vector3 down = new Vector3(0f, -Mathf.Cos(a), -Mathf.Sin(a));
                return new Frame(g + PistolSupportNudge + down * PistolHandsLower, Hand(fwd, palmOut));
            }
            case GripStyle.Vertical:
            {
                Vector3 fingers = new Vector3(0.35f, 0f, 0.94f);
                Vector3 palmOut = new Vector3(0.94f, 0f, -0.35f);
                return new Frame(fore - palmOut.normalized * PostRadius, Hand(fingers, palmOut));
            }
            default:
            {
                if (gun != null && gun.grip != null)
                {
                    float gz = gun.transform.InverseTransformPoint(gun.grip.position).z;
                    float span = MaxSupportSpan / Mathf.Max(0.01f, gun.transform.lossyScale.z);
                    if (fore.z > gz + span) fore.z = gz + span;
                }
                Vector3 palmOut = Quaternion.Euler(0f, 0f, -GuardTilt) * Vector3.up;       // up, turned a little to the right
                Vector3 fingers = Quaternion.Euler(0f, GuardFingerYaw, 0f) * Vector3.forward;
                return new Frame(fore + LeftGuardNudge, Hand(fingers, palmOut));
            }
        }
    }

    /// <summary>Left hand on the magazine (reloads): palm up under the mag.</summary>
    public static Frame OnMag(GunModel gun)
    {
        var m = gun != null ? gun.MagTransform : null;
        Vector3 p = m != null ? gun.transform.InverseTransformPoint(m.position) + new Vector3(-0.01f, -0.06f, 0f) : new Vector3(0f, -0.12f, 0.12f);
        return new Frame(p, Hand(new Vector3(0.4f, 0f, 0.9f), Vector3.up));
    }
}
