using System.Collections.Generic;
using UnityEngine;

// Sits on the root of every gun prefab built by the Armory builder.
// Canonical gun space: +Z = barrel direction, +Y = up, origin = where the right hand holds the grip.
// The markers tell the soldier rig / first-person view where the hands go, where bullets leave and where
// attachments mount (Gunsmith).
public class GunModel : MonoBehaviour
{
    public Transform grip;      // right hand (pistol grip)
    public Transform foregrip;  // left hand (hand guard / pump / support hand on pistols)
    public Transform muzzle;    // flash + tracer start, +Z out of the barrel
    public Transform sight;     // eye point for aiming down the iron sights
    public Transform mag;       // magazine (drops out during reload in first person)
    public Transform stock;     // rear end of the gun (shoulder)
    public Transform ejection;  // spent cases fly out from here (+X = right)
    public float length = 0.8f; // metres, muzzle to stock

    [Header("Attachment mounts")]
    public Transform opticMount;   // top of the rail
    public Transform underMount;   // under the hand guard
    public Transform sideMount;    // right side of the hand guard (laser); pistols: under the barrel
    public Transform lightMount;   // left side of the hand guard (flashlight)
    public Transform magMount;     // mag well (replacement mags); falls back to mag
    public Transform stockMount;   // where a replacement stock bolts on; falls back to stock
    public GameObject underRail, sideRail, lightRail;   // rail plates fitted with an attachment (from the pack presets)
    public Vector3 underRailPos, sideRailPos, lightRailPos;
    public Renderer[] ironSights;  // hidden when an optic is fitted
    public Renderer[] magParts;    // hidden when a different mag is fitted
    public Renderer[] stockParts;  // hidden when a different stock is fitted
    public bool allowOptic = true, allowMag, allowStock;
    public bool builtInScope;      // the model has a scope (no rail): aiming shows the zoomed scope picture
    public bool builtInHolo;       // the model has a holographic sight: aiming shows its reticle
    public bool builtInDot;        // the model has a small red-dot sight: aiming shows a red dot
    public Renderer[] builtInLenses;   // glass of the built-in sight (hidden on the first-person gun, like an optic's)
    public float scopeRadius = 0.017f;   // built-in scope: rear lens radius (metres)

    readonly List<GameObject> _fitted = new List<GameObject>();
    Transform _opticEye;
    Light _torch; LineRenderer _laser;
    Vector3 _magPos; Quaternion _magRot; bool _magCached;
    Transform _magOverride;

    /// <summary>A vertical fore grip is fitted: the support hand closes around it.</summary>
    public bool VerticalGrip { get; private set; }
    /// <summary>The magazine in use (a fitted replacement mag, or the gun's own).</summary>
    /// <summary>Straight stock (shotguns, bolt rifles): the grip wrist sits just under the sight line, no pistol grip.</summary>
    public bool StraightStock => grip != null && sight != null && sight.localPosition.y - grip.localPosition.y < 0.115f;
    public Transform MagTransform => _magOverride != null ? _magOverride : mag;
    public Transform Eye => _opticEye != null ? _opticEye : sight;
    public bool HasOptic => _opticEye != null;
    public AttachmentData Optic { get; private set; }
    /// <summary>Lens renderers of the fitted optic (the first-person gun hides them: the sight picture is drawn instead).</summary>
    public Renderer[] Lenses => Optic != null ? _opticLenses : builtInLenses ?? _noLenses;
    Renderer[] _opticLenses = _noLenses;
    static readonly Renderer[] _noLenses = new Renderer[0];
    /// <summary>Rear lens radius in metres (gun space) of whatever scope/sight is in use.</summary>
    public float LensRadius => Optic != null && Optic.lensRadius > 0f ? Optic.lensRadius * transform.lossyScale.y : scopeRadius * transform.lossyScale.y;
    /// <summary>Scope picture shape of the sight in use: 0 round eyepiece, 1 rectangular window.</summary>
    public int SightWindow => Optic != null ? Optic.window : 0;
    public float SightAspect => Optic != null && Optic.windowAspect > 0.2f ? Optic.windowAspect : 1f;
    /// <summary>1x tube sight in use: how far its rear opening sits behind the eye point (metres); 0 = open sight.</summary>
    public float TubeDepth => Optic != null && Optic.tubeDepth > 0f ? Optic.tubeDepth * transform.lossyScale.z : 0f;
    /// <summary>Magnification of the sight in use (1 = irons / red dot / holo).</summary>
    /// <summary>The fitted optic is a thermal scope.</summary>
    public bool Thermal => Optic != null && Optic.thermal;
    /// <summary>Thermal picture of the fitted optic: 0 none, 1 white-hot grey, 2 red heat on the normal world.</summary>
    public int ThermalMode => Thermal ? 1 + Mathf.Clamp(Optic.thermalPalette, 0, 1) : 0;
    public float Magnification => Optic != null ? Mathf.Max(1f, Optic.magnification) : builtInScope ? 4f : 1f;
    public ScopeOverlay.Kind SightKind => Optic != null
        ? (Optic.reticle == 3 ? ScopeOverlay.Kind.Scope : Optic.reticle == 2 ? ScopeOverlay.Kind.Holo : Optic.reticle == 1 ? ScopeOverlay.Kind.Dot : ScopeOverlay.Kind.None)
        : builtInHolo ? ScopeOverlay.Kind.Holo : builtInDot ? ScopeOverlay.Kind.Dot : builtInScope ? ScopeOverlay.Kind.Scope : ScopeOverlay.Kind.None;
    /// <summary>A 1x reflex sight is in use (fitted optic or the model's own dot / holo): the eye sits closer than on irons.</summary>
    public bool ReflexSight => HasOptic || builtInHolo || builtInDot;

    public bool Allows(AttachSlot s)
    {
        switch (s)
        {
            case AttachSlot.Optic: return allowOptic && opticMount != null;
            case AttachSlot.Muzzle: return muzzle != null;
            case AttachSlot.Underbarrel: return underMount != null;
            case AttachSlot.Laser: return sideMount != null;
            case AttachSlot.Light: return lightMount != null;
            case AttachSlot.Mag: return allowMag && (magMount != null || mag != null);
            case AttachSlot.Stock: return allowStock && (stockMount != null || stock != null);
        }
        return false;
    }

    /// <summary>Bounds of a part in gun space (from the mesh bounds, so the gun's own rotation does not inflate them).</summary>
    Bounds LocalBounds(GameObject part)
    {
        var b = new Bounds(); bool any = false;
        foreach (var mf in part.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var m = transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(c);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }

    // Removes whatever was fitted and fits these (null entries = empty slot).
    public void Fit(AttachmentData[] mods)
    {
        foreach (var g in _fitted) if (g != null) Kill(g);
        _fitted.Clear();
        _opticEye = null; Optic = null; _opticLenses = _noLenses; _torch = null; _laser = null; _magOverride = null; _muzzleDev = null;
        VerticalGrip = false;
        Show(ironSights, true); Show(magParts, true); Show(stockParts, true);
        if (foregrip != null) { if (!_foreCached) { _forePos = foregrip.localPosition; _foreCached = true; } foregrip.localPosition = _forePos; }
        if (mods == null) return;
        foreach (var a in mods)
        {
            if (a == null || a.prefab == null || !Allows(a.slot)) continue;
            Transform mount = Mount(a.slot);
            if (mount == null) continue;
            var go = Instantiate(a.prefab, transform);
            go.name = "ATT_" + a.name;
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Kill(c);
            go.transform.localRotation = mount.localRotation;
            go.transform.localPosition = mount.localPosition - mount.localRotation * a.anchor;
            go.layer = gameObject.layer;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
            _fitted.Add(go);
            Rail(a.slot);
            switch (a.slot)
            {
                case AttachSlot.Underbarrel:
                    if (foregrip == null) break;
                    var gb = LocalBounds(go);
                    if (a.name.Contains("ForwardGrip") || a.name.Contains("Grip_"))
                    {
                        // the support hand closes around the middle of the vertical grip
                        VerticalGrip = true;
                        float bottom = Mathf.Min(gb.min.y, mount.localPosition.y - 0.02f);
                        foregrip.localPosition = new Vector3(_forePos.x, Mathf.Lerp(mount.localPosition.y, bottom, 0.5f), gb.size.z > 0.005f ? gb.center.z : mount.localPosition.z);
                    }
                    else if (a.name.Contains("Launcher"))
                    {
                        // under-barrel launcher: the support hand cups the launcher body
                        foregrip.localPosition = new Vector3(_forePos.x, gb.min.y + 0.004f, Mathf.Lerp(gb.min.z, gb.max.z, 0.45f));
                    }
                    break;
                case AttachSlot.Optic:
                    Show(ironSights, false);
                    _opticEye = new GameObject("OpticEye").transform;
                    _opticEye.SetParent(go.transform, false);
                    _opticEye.localPosition = a.eye;
                    Optic = a;
                    _opticLenses = FindLenses(go);
                    break;
                case AttachSlot.Mag:
                    Show(magParts, false);
                    _magOverride = go.transform;
                    break;
                case AttachSlot.Stock:
                    Show(stockParts, false);
                    break;
                case AttachSlot.Muzzle:
                    _muzzleDev = go;   // the flash moves to the end of the new muzzle device
                    break;
            }
            if (a.flashlight)
            {
                var lg = new GameObject("Torch"); lg.transform.SetParent(go.transform, false);
                lg.transform.localPosition = a.anchor + Vector3.forward * 0.05f;
                _torch = lg.AddComponent<Light>(); _torch.type = LightType.Spot; _torch.range = 28f; _torch.spotAngle = 38f;
                _torch.intensity = 6f; _torch.color = new Color(1f, 0.96f, 0.88f); _torch.shadows = LightShadows.None;
            }
            if (a.laserBeam)
            {
                var lg = new GameObject("Laser"); lg.transform.SetParent(go.transform, false);
                lg.transform.localPosition = a.anchor + Vector3.forward * 0.03f;
                _laser = lg.AddComponent<LineRenderer>();
                _laser.positionCount = 2; _laser.widthMultiplier = 0.004f; _laser.useWorldSpace = true;
                var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
                if (_laserMat == null)
                {
                    _laserMat = new Material(sh) { color = new Color(1f, 0.1f, 0.08f, 1f) };
                    if (_laserMat.HasProperty("_BaseColor")) _laserMat.SetColor("_BaseColor", new Color(1f, 0.1f, 0.08f));
                }
                _laser.sharedMaterial = _laserMat;
                _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }

    bool _foreCached; Vector3 _forePos;
    static Material _laserMat;

    // works in edit mode too (armory previews)
    static Renderer[] FindLenses(GameObject optic)
    {
        var list = new System.Collections.Generic.List<Renderer>();
        foreach (var r in optic.GetComponentsInChildren<Renderer>(true))
        {
            // a lens renderer is one whose every material is glass (never hide a body that merely has a glass slot)
            bool allGlass = r.sharedMaterials.Length > 0;
            foreach (var m in r.sharedMaterials)
                if (m == null || (m.name.IndexOf("Lens", System.StringComparison.OrdinalIgnoreCase) < 0 && m.name.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) < 0)) allGlass = false;
            if (allGlass) list.Add(r);
        }
        return list.ToArray();
    }

    static void Kill(Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    void Rail(AttachSlot s)
    {
        GameObject prefab = s == AttachSlot.Underbarrel ? underRail : s == AttachSlot.Laser ? sideRail : s == AttachSlot.Light ? lightRail : null;
        if (prefab == null) return;
        Vector3 p = s == AttachSlot.Underbarrel ? underRailPos : s == AttachSlot.Laser ? sideRailPos : lightRailPos;
        var go = Instantiate(prefab, transform);
        go.name = "RAIL_" + prefab.name;
        go.transform.localPosition = p; go.transform.localRotation = Quaternion.identity;
        foreach (var c in go.GetComponentsInChildren<Collider>(true)) Kill(c);
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
        _fitted.Add(go);
    }

    // Where the bullet / flash comes out after a muzzle device has been fitted.
    public Vector3 MuzzlePoint
    {
        get
        {
            if (muzzle == null) return transform.position;
            if (_muzzleDev != null) return muzzle.position + muzzle.forward * DeviceLength(_muzzleDev);
            return muzzle.position;
        }
    }
    GameObject _muzzleDev;

    float DeviceLength(GameObject g)
    {
        float z = 0f;
        foreach (var r in g.GetComponentsInChildren<Renderer>())
            z = Mathf.Max(z, transform.InverseTransformPoint(r.bounds.max).z - muzzle.localPosition.z);
        return Mathf.Max(0f, z);
    }

    void LateUpdate()
    {
        if (_laser != null)
        {
            // along the barrel: attachment models are turned to fit their rail, so their own forward can point anywhere
            Vector3 a = _laser.transform.position, d = transform.forward;
            Vector3 b;
            var cam = Camera.main;
            var pm = GetComponentInParent<PlayerMotor>();
            if (gameObject.layer == CombatFX.ViewLayer && cam != null && (pm == null || !pm.IsSprinting))
            {
                // first person: the beam meets the crosshair (where the shot goes), not a parallel line beside it
                Transform ct = cam.transform;
                Vector3 o = ct.position + ct.forward * 0.6f;
                b = Physics.Raycast(o, ct.forward, out var ch, 80f, ~((1 << 2) | (1 << CombatFX.ViewLayer)), QueryTriggerInteraction.Ignore) ? ch.point : ct.position + ct.forward * 80f;
            }
            else b = Physics.Raycast(a, d, out var hit, 80f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? hit.point : a + d * 80f;
            _laser.SetPosition(0, a); _laser.SetPosition(1, b);
        }
    }

    Transform Mount(AttachSlot s)
    {
        switch (s)
        {
            case AttachSlot.Optic: return opticMount;
            case AttachSlot.Muzzle: return muzzle;
            case AttachSlot.Underbarrel: return underMount;
            case AttachSlot.Laser: return sideMount;
            case AttachSlot.Light: return lightMount;
            case AttachSlot.Mag: return magMount != null ? magMount : mag;
            case AttachSlot.Stock: return stockMount != null ? stockMount : stock;
        }
        return null;
    }

    static void Show(Renderer[] rs, bool on)
    {
        if (rs == null) return;
        foreach (var r in rs) if (r != null) r.enabled = on;
    }

    // 0 = mag seated, 1 = mag fully out (hidden). Used by the first-person reload.
    public void SetMagOut(float t)
    {
        Transform m = _magOverride != null ? _magOverride : mag;
        if (m == null) return;
        if (!_magCached || _magOverride != null && _magTarget != m) { _magPos = m.localPosition; _magRot = m.localRotation; _magCached = true; _magTarget = m; }
        m.localPosition = _magPos + Vector3.down * (0.25f * t) + Vector3.back * (0.03f * t);
        m.localRotation = _magRot * Quaternion.Euler(18f * t, 0f, 0f);
        bool show = t < 0.98f;
        if (_magOverride != null) foreach (var r in m.GetComponentsInChildren<Renderer>(true)) r.enabled = show;
        else if (magParts != null && magParts.Length > 0) Show(magParts, show);
        else foreach (var r in m.GetComponentsInChildren<Renderer>(true)) r.enabled = show;
    }
    Transform _magTarget;

    public void SetLayer(int layer)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    public void SetShadows(UnityEngine.Rendering.ShadowCastingMode mode)
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = mode;
    }

    /// <summary>Caps the gun's detail with Unity's Mesh LOD. A first-person gun is so close that Unity always picks the
    /// full mesh (the Kar98 is 190k triangles); this picks, per mesh, the simplest built-in level that still has at least
    /// <paramref name="minTris"/> triangles (a small mesh keeps its full detail). -1 gives the choice back to Unity.</summary>
    public void CapDetail(int minTris)
    {
        foreach (var mr in GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!mr.TryGetComponent(out MeshFilter f) || f.sharedMesh == null) continue;
            var m = f.sharedMesh;
            int pick = -1;
            if (minTris >= 0 && m.lodCount > 1)
            {
                pick = 0;
                for (int l = 1; l < m.lodCount; l++)
                {
                    long t = 0;
                    for (int s = 0; s < m.subMeshCount; s++) t += m.GetLod(s, l).indexCount / 3;
                    if (t < minTris) break;
                    pick = l;
                }
            }
            mr.forceMeshLod = (short)pick;
        }
    }
}
