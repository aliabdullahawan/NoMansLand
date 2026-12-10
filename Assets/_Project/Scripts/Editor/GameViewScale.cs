using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// The Game view's "Scale" slider above 1x crops the edges of the picture (HUD corners cut off).
// This puts every open Game view back to 1x.
public static class GameViewScale
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    [MenuItem("Tools/NoMansLand/Game View Scale 1x")]
    public static void ResetScale()
    {
        var t = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        foreach (var w in Resources.FindObjectsOfTypeAll(t).Cast<EditorWindow>())
        {
            var snap = t.GetMethod("SnapZoom", All, null, new[] { typeof(float) }, null);
            if (snap != null) snap.Invoke(w, new object[] { 1f });
            float now = -1;
            var za = t.GetField("m_ZoomArea", All)?.GetValue(w);
            if (za != null) now = ((Vector2)za.GetType().GetProperty("scale", All).GetValue(za)).x;
            w.Repaint();
            Debug.Log($"[GameView] scale set to 1x (now {now:0.00}, SnapZoom {(snap != null ? "ok" : "missing")})");
        }
    }
}
