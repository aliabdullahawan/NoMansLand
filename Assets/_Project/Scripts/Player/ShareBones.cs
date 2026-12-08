using System.Collections.Generic;
using UnityEngine;

// Character Creator rigs carry "share" helper bones at the elbows and knees (CC_Base_L_ElbowShareBone ...). In their own
// tools a constraint keeps each one halfway between the two limb bones it sits between, which keeps the joint's volume.
// Unity's humanoid never moves them, so the skin they hold stays with one bone and pinches out into a flap as soon as
// the joint bends. Apply() puts them back halfway, right after the animator has posed the limbs.
public sealed class ShareBones
{
    struct Share { public Transform bone, a, b; public Quaternion ra, rb; }
    readonly Share[] _s;

    ShareBones(Share[] s) { _s = s; }

    /// <summary>Share bones under root (null when the rig has none). Call in the rest pose.</summary>
    public static ShareBones Find(Transform root, bool knees)
    {
        if (root == null) return null;
        var list = new List<Share>();
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (!n.EndsWith("ShareBone") || !(n.Contains("Elbow") || knees && n.Contains("Knee"))) continue;
            Transform p = t.parent;
            if (p == null) continue;
            Transform a, b;
            // at its parent's origin: the joint is between the parent and the grandparent
            if ((t.position - p.position).sqrMagnitude < 1e-6f * Mathf.Max(1f, p.lossyScale.sqrMagnitude) && p.parent != null) { a = p.parent; b = p; }
            else
            {
                // otherwise between the parent and its child bone nearest the share bone
                b = null; float best = float.MaxValue;
                foreach (Transform c in p)
                {
                    if (c == t || c.name.Contains("Twist") || c.name.Contains("Share")) continue;
                    float d = (c.position - t.position).sqrMagnitude;
                    if (d < best) { best = d; b = c; }
                }
                a = p;
                if (b == null) continue;
            }
            list.Add(new Share { bone = t, a = a, b = b, ra = Quaternion.Inverse(a.rotation) * t.rotation, rb = Quaternion.Inverse(b.rotation) * t.rotation });
        }
        return list.Count > 0 ? new ShareBones(list.ToArray()) : null;
    }

    public void Apply()
    {
        for (int i = 0; i < _s.Length; i++)
        {
            var s = _s[i];
            if (s.bone == null || s.a == null || s.b == null) continue;
            s.bone.rotation = Quaternion.Slerp(s.a.rotation * s.ra, s.b.rotation * s.rb, 0.5f);
        }
    }

    public int Count => _s.Length;
}
