using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// "Tools > NoMansLand > UI > Render HUD Icons": photographs every gun a player can carry (its first-person model seen
// from the right, barrel pointing right) and every grenade model in a small studio of its own (a preview scene: the
// open scene is not touched), and saves them as sprites for the HUD:
//   Assets/_Project/UI/HudIcons/Gun_<asset>.png      -> WeaponData.hudIcon
//   Assets/_Project/UI/HudIcons/Grenade_<type>.png   -> HudCatalog.grenadeIcons
// Each picture is taken on black and on white at twice the size: where the two differ is background, so the edges come
// out clean and see-through; then it is cropped and halved (smooth edges).
public static class HudIconRenderer
{
    const string Dir = "Assets/_Project/UI/HudIcons";
    const int GunW = 1024, GunH = 512, NadeSize = 512;

    [MenuItem("Tools/NoMansLand/UI/Render HUD Icons")]
    public static void RenderAll()
    {
        Directory.CreateDirectory(Dir);
        var wc = WeaponCatalog.I; var hc = HudCatalog.I;
        if (wc == null || hc == null) { Debug.LogError("[HudIcons] WeaponCatalog / HudCatalog missing in Resources"); return; }
        var guns = new List<WeaponData>();
        foreach (var list in new[] { wc.primaries, wc.sidearms })
            if (list != null) foreach (var w in list) if (w != null && !guns.Contains(w)) guns.Add(w);

        var made = new List<(WeaponData gun, int nade, string path)>();
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var studio = new Studio(scene);
            foreach (var w in guns)
            {
                var prefab = w.viewModel != null ? w.viewModel : w.worldModel;
                if (prefab == null) { Debug.LogWarning("[HudIcons] no model for " + w.name); continue; }
                string path = $"{Dir}/Gun_{w.name}.png";
                if (studio.Shoot(prefab, true, GunW, GunH, path)) made.Add((w, -1, path));
            }
            for (int t = 0; t < 5; t++)
            {
                var prefab = GrenadeThrower.ModelFor((GrenadeType)t, 0);
                if (prefab == null) { Debug.LogWarning("[HudIcons] no model for the " + (GrenadeType)t + " grenade"); continue; }
                string path = $"{Dir}/Grenade_{(GrenadeType)t}.png";
                if (studio.Shoot(prefab, false, NadeSize, NadeSize, path)) made.Add((null, t, path));
            }
            studio.Dispose();
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }

        AssetDatabase.Refresh();
        if (hc.grenadeIcons == null || hc.grenadeIcons.Length != 5) hc.grenadeIcons = new Sprite[5];
        foreach (var (gun, nade, path) in made)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 1024;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (gun != null) { gun.hudIcon = sp; EditorUtility.SetDirty(gun); }
            else hc.grenadeIcons[nade] = sp;
        }
        EditorUtility.SetDirty(hc);
        AssetDatabase.SaveAssets();
        Debug.Log($"[HudIcons] {made.Count} pictures ({guns.Count} guns + grenades) in {Dir}");
    }

    sealed class Studio
    {
        readonly Scene _scene;
        readonly Camera _cam;
        readonly Light _key, _fill, _rim;

        public Studio(Scene scene)
        {
            _scene = scene;
            var cg = new GameObject("HudIconCamera");
            SceneManager.MoveGameObjectToScene(cg, scene);
            _cam = cg.AddComponent<Camera>();
            _cam.scene = scene;
            _cam.enabled = false;
            _cam.orthographic = true;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.allowHDR = false; _cam.allowMSAA = false;
            var data = _cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false; data.renderShadows = false; data.antialiasing = AntialiasingMode.None;
            _key = MakeLight("Key", 1.35f, new Color(1f, 0.97f, 0.92f));
            _fill = MakeLight("Fill", 0.55f, new Color(0.82f, 0.88f, 1f));
            _rim = MakeLight("Rim", 0.7f, new Color(1f, 1f, 1f));
        }

        Light MakeLight(string name, float intensity, Color c)
        {
            var g = new GameObject(name);
            SceneManager.MoveGameObjectToScene(g, _scene);
            var l = g.AddComponent<Light>();
            l.type = LightType.Directional; l.intensity = intensity; l.color = c; l.shadows = LightShadows.None;
            return l;
        }

        public void Dispose()
        {
            if (_cam != null) Object.DestroyImmediate(_cam.gameObject);
            foreach (var l in new[] { _key, _fill, _rim }) if (l != null) Object.DestroyImmediate(l.gameObject);
        }

        public bool Shoot(GameObject prefab, bool gun, int w, int h, string path)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, _scene);
            if (go == null) return false;
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var rends = new List<Renderer>();
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) { r.enabled = false; continue; }
                    if (r.enabled && r.gameObject.activeInHierarchy && (r is MeshRenderer || r is SkinnedMeshRenderer)) rends.Add(r);
                }
                if (rends.Count == 0) { Debug.LogWarning("[HudIcons] nothing to see in " + prefab.name); return false; }
                Bounds b = rends[0].bounds;
                foreach (var r in rends) b.Encapsulate(r.bounds);

                // the gun: from its right side (ejection port), barrel to the right; a grenade: three-quarters from above
                Vector3 up = Vector3.up, fwd = Vector3.forward;
                var gm = go.GetComponent<GunModel>();
                if (gun && gm != null && gm.muzzle != null) fwd = gm.muzzle.forward;
                fwd = Vector3.ProjectOnPlane(fwd, up);
                fwd = fwd.sqrMagnitude > 0.01f ? fwd.normalized : Vector3.forward;
                Vector3 right = Vector3.Cross(up, fwd);
                Vector3 toCam = gun ? right : (right * 0.72f + up * 0.5f - fwd * 0.48f).normalized;
                var rot = Quaternion.LookRotation(-toCam, up);

                // fit the camera to the model as the camera sees it
                Vector3 mn = Vector3.one * float.MaxValue, mx = -mn;
                var inv = Quaternion.Inverse(rot);
                for (int i = 0; i < 8; i++)
                {
                    var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var l = inv * (c - b.center);
                    mn = Vector3.Min(mn, l); mx = Vector3.Max(mx, l);
                }
                Vector3 mid = (mn + mx) * 0.5f, size = mx - mn;
                float aspect = (float)w / h;
                _cam.orthographicSize = Mathf.Max(size.y * 0.5f, size.x * 0.5f / aspect) * 1.06f;
                _cam.transform.rotation = rot;
                _cam.transform.position = b.center + rot * new Vector3(mid.x, mid.y, 0f) + toCam * (size.z + 1f);
                _cam.nearClipPlane = 0.01f; _cam.farClipPlane = size.z * 2f + 3f;

                // studio light: warm key from above on the camera side, cool fill from below on the other, a rim behind
                Vector3 camRight = rot * Vector3.right;
                _key.transform.rotation = Quaternion.LookRotation(-(toCam * 0.7f + up * 0.9f - camRight * 0.35f).normalized, up);
                _fill.transform.rotation = Quaternion.LookRotation(-(toCam * 0.6f - up * 0.25f + camRight * 0.7f).normalized, up);
                _rim.transform.rotation = Quaternion.LookRotation(-(-toCam * 0.8f + up * 0.6f).normalized, up);

                var black = Grab(w * 2, h * 2, Color.black);
                var white = Grab(w * 2, h * 2, Color.white);
                var tex = Compose(black, white, w * 2, h * 2);
                if (tex == null) { Debug.LogWarning("[HudIcons] empty picture for " + prefab.name); return false; }
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                return true;
            }
            finally { Object.DestroyImmediate(go); }
        }

        Color32[] Grab(int w, int h, Color bg)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            _cam.targetTexture = rt;
            _cam.backgroundColor = bg;
            _cam.Render();
            _cam.targetTexture = null;
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels32();
            Object.DestroyImmediate(t);
            return px;
        }

        // model where black and white agree; crop to it (with a margin) and halve with 2x2 averaging
        static Texture2D Compose(Color32[] b, Color32[] wh, int w, int h)
        {
            var on = new bool[w * h];
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    int d = (wh[i].r - b[i].r) + (wh[i].g - b[i].g) + (wh[i].b - b[i].b);
                    if (d > 3 * 128) continue;                      // background
                    on[i] = true;
                    if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y;
                }
            if (x1 < 0) return null;
            const int Pad = 8;
            x0 = Mathf.Max(0, x0 - Pad) & ~1; y0 = Mathf.Max(0, y0 - Pad) & ~1;
            x1 = Mathf.Min(w - 1, x1 + Pad); y1 = Mathf.Min(h - 1, y1 + Pad);
            int ow = (x1 - x0 + 2) / 2, oh = (y1 - y0 + 2) / 2;
            var tex = new Texture2D(ow, oh, TextureFormat.RGBA32, false);
            var o = new Color32[ow * oh];
            for (int y = 0; y < oh; y++)
                for (int x = 0; x < ow; x++)
                {
                    int r = 0, g = 0, bl = 0, n = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int sx = x0 + x * 2 + (k & 1), sy = y0 + y * 2 + (k >> 1);
                        if (sx >= w || sy >= h) continue;
                        int i = sy * w + sx;
                        if (!on[i]) continue;
                        r += b[i].r; g += b[i].g; bl += b[i].b; n++;
                    }
                    o[y * ow + x] = n == 0 ? new Color32(0, 0, 0, 0) : new Color32((byte)(r / n), (byte)(g / n), (byte)(bl / n), (byte)(n * 255 / 4));
                }
            tex.SetPixels32(o); tex.Apply();
            return tex;
        }
    }
}
