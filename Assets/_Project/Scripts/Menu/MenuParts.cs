using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Small pieces shared by the play, waiting room, armory and loading screens.
public static class Nav
{
    /// <summary>Up / down through these (skips nulls), explicit so the controller never jumps somewhere odd.</summary>
    public static void Column(IList<Selectable> s, Selectable above = null, Selectable below = null)
    {
        var list = new List<Selectable>();
        foreach (var x in s) if (x != null) list.Add(x);
        for (int i = 0; i < list.Count; i++)
        {
            var n = list[i].navigation; n.mode = Navigation.Mode.Explicit;
            n.selectOnUp = i > 0 ? list[i - 1] : above;
            n.selectOnDown = i < list.Count - 1 ? list[i + 1] : below;
            list[i].navigation = n;
        }
    }

    /// <summary>Left / right through these.</summary>
    public static void Row(IList<Selectable> s)
    {
        for (int i = 0; i < s.Count; i++)
        {
            if (s[i] == null) continue;
            var n = s[i].navigation; n.mode = Navigation.Mode.Explicit;
            n.selectOnLeft = i > 0 ? s[i - 1] : null;
            n.selectOnRight = i < s.Count - 1 ? s[i + 1] : null;
            s[i].navigation = n;
        }
    }

    public static void Set(Selectable s, Selectable up = null, Selectable down = null, Selectable left = null, Selectable right = null)
    {
        if (s == null) return;
        var n = s.navigation; n.mode = Navigation.Mode.Explicit;
        if (up != null) n.selectOnUp = up;
        if (down != null) n.selectOnDown = down;
        if (left != null) n.selectOnLeft = left;
        if (right != null) n.selectOnRight = right;
        s.navigation = n;
    }
}

// A choice box: game modes, sectors, skies, soldiers, guns. Chosen = gold fill and frame; focus = gold frame.
public class Tile
{
    public UiSel sel; public RectTransform rt; public Image bg, frame, check, x;
    public TextMeshProUGUI title, sub;
    public Func<bool> chosen, enabled;

    public static Tile Make(RectTransform parent, string title, string sub, float x, float y, float w, float h, Action click,
                            float titleSize = 23f, bool checkBox = false)
    {
        var t = new Tile();
        t.rt = Ui.At(Ui.Rect("Tile " + title, parent), x, y, w, h);
        t.bg = t.rt.gameObject.AddComponent<Image>();
        t.frame = Ui.Frame(t.rt, Ui.LineSoft);
        float tx = 14;
        if (checkBox)
        {
            var box = Ui.At(Ui.Rect("Box", t.rt), 14, 14, 22, 22);
            t.check = box.gameObject.AddComponent<Image>(); t.check.color = new Color32(12, 15, 18, 255); t.check.raycastTarget = false;
            Ui.Frame(box, Ui.Line);
            t.x = Ui.Img(box, Ui.Gold, Art.Check, "X"); Ui.Fill(t.x.rectTransform, 1, 1, 1, 1);
            tx = 48;
        }
        t.title = Ui.Label(t.rt, title, titleSize, Ui.Semi, Ui.Text);
        Ui.At(t.title.rectTransform, tx, 8, w - tx - 10, titleSize + 8);
        if (!string.IsNullOrEmpty(sub))
        {
            t.sub = Ui.Label(t.rt, sub, 17f, Ui.Regular, Ui.Text2, TextAlignmentOptions.TopLeft);
            t.sub.textWrappingMode = TextWrappingModes.Normal; t.sub.overflowMode = TextOverflowModes.Ellipsis;
            Ui.At(t.sub.rectTransform, tx, titleSize + 16, w - tx - 14, h - titleSize - 22);
        }
        t.sel = t.rt.gameObject.AddComponent<UiSel>();
        t.sel.targetGraphic = t.bg;
        t.sel.onClick = click;
        t.sel.onFocus = _ => t.Paint();
        return t;
    }

    public void Paint()
    {
        bool on = enabled == null || enabled();
        if (sel.interactable != on) sel.interactable = on;
        bool f = sel.Focused && on, c = chosen != null && chosen();
        bg.color = c ? new Color32(48, 45, 34, 235) : f ? Ui.RowFocus : new Color32(24, 29, 34, 215);
        frame.color = f ? Ui.Gold : c ? Ui.GoldDim : Ui.LineSoft;
        title.color = !on ? Ui.Text3 : c || f ? Ui.Gold : Ui.Text;
        if (sub != null) sub.color = on ? Ui.Text2 : Ui.A(Ui.Text3, 0.7f);
        if (x != null) x.enabled = c;
    }
}

// The deploy map photo (Resources/MapTop, south up like the planning picture), cut to one sector or the whole island.
public static class SectorPhoto
{
    static Texture2D _tex;
    public static Texture2D Tex => _tex != null ? _tex : (_tex = Resources.Load<Texture2D>("MapTop"));

    static Vector2 ToUv(float x, float z) => new Vector2(
        (BattleMap.PhotoCenter.x + BattleMap.PhotoHalf - x) / (2f * BattleMap.PhotoHalf),
        (z - BattleMap.PhotoCenter.y + BattleMap.PhotoHalf) / (2f * BattleMap.PhotoHalf));

    /// <summary>The part of the photo to show, measured from its top-left (aspect = width / height of the box).</summary>
    public static Rect View(int sector, float aspect = 1f)
    {
        if (sector < 0)
        {
            // the whole island, as the deploy map frames it
            float h = Mathf.Min(0.9f, 1f / Mathf.Max(0.1f, aspect)), w = Mathf.Min(1f, h * aspect);
            return new Rect(Mathf.Clamp(0.47f - w * 0.5f, 0f, 1f - w), Mathf.Clamp(0.51f - h * 0.5f, 0f, 1f - h), w, h);
        }
        var zone = BattleMap.SectorZone(sector);
        Rect r = zone[0];
        foreach (var q in zone) r = Rect.MinMaxRect(Mathf.Min(r.xMin, q.xMin), Mathf.Min(r.yMin, q.yMin), Mathf.Max(r.xMax, q.xMax), Mathf.Max(r.yMax, q.yMax));
        float halfZ = Mathf.Max(r.width / Mathf.Max(0.1f, aspect), r.height) * 0.5f + 10f, halfX = halfZ * aspect;
        Vector2 a = ToUv(r.center.x + halfX, r.center.y - halfZ), b = ToUv(r.center.x - halfX, r.center.y + halfZ);
        var v = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        if (v.width > 1f) { v.x = 0.5f - v.width * 0.5f; }
        else v.x = Mathf.Clamp(v.x, 0f, 1f - v.width);
        if (v.height > 1f) { v.y = 0.5f - v.height * 0.5f; }
        else v.y = Mathf.Clamp(v.y, 0f, 1f - v.height);
        return v;
    }

    /// <summary>Show that view in a RawImage (uvRect counts from the bottom).</summary>
    public static void Apply(RawImage img, Rect view)
    {
        img.texture = Tex;
        img.uvRect = new Rect(view.x, 1f - view.y - view.height, view.width, view.height);
        if (Tex == null) img.color = new Color(0.1f, 0.12f, 0.13f, 1f);
    }

    /// <summary>A world box (x, z) inside a picture showing 'view', as a top-left rectangle in the picture's pixels.</summary>
    public static Rect Box(Rect world, Rect view, Vector2 size)
    {
        Vector2 a = ToUv(world.xMax, world.yMin), b = ToUv(world.xMin, world.yMax);
        float x0 = (a.x - view.x) / view.width * size.x, x1 = (b.x - view.x) / view.width * size.x;
        float y0 = (a.y - view.y) / view.height * size.y, y1 = (b.y - view.y) / view.height * size.y;
        return Rect.MinMaxRect(Mathf.Min(x0, x1), Mathf.Min(y0, y1), Mathf.Max(x0, x1), Mathf.Max(y0, y1));
    }
}
