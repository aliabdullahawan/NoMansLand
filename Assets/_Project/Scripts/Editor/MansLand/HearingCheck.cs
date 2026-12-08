using System.Text;
using UnityEditor;
using UnityEngine;

// Prints what the 3D hearing model (CombatFX.Hear) gives for a rifle shot from typical places around a listener at the
// origin looking along +Z: near / mid / far / very far / out of earshot, in front / behind, a floor above / below.
// Walls are not tested here (no scene); the play test covers the occlusion ray.
public static class HearingCheck
{
    [MenuItem("Tools/NoMansLand/Audio/Hearing Check")]
    public static void Run()
    {
        var sb = new StringBuilder();
        float range = 700f, min = 9f;          // an unsuppressed rifle (CombatFX.ShotRange)
        var cases = new (string name, Vector3 p)[]
        {
            ("near, in front 10 m", new Vector3(0f, 0f, 10f)),
            ("near, beside 10 m", new Vector3(10f, 0f, 0f)),
            ("near, behind 10 m", new Vector3(0f, 0f, -10f)),
            ("one floor below (4 m down, 3 m away)", new Vector3(0f, -4f, 3f)),
            ("one floor above (4 m up, 3 m away)", new Vector3(0f, 4f, 3f)),
            ("hill below, 60 m away 6 m down", new Vector3(0f, -6f, 60f)),
            ("mid, in front 90 m", new Vector3(0f, 0f, 90f)),
            ("far, in front 300 m", new Vector3(0f, 0f, 300f)),
            ("far, behind 300 m", new Vector3(0f, 0f, -300f)),
            ("very far, in front 600 m", new Vector3(0f, 0f, 600f)),
            ("very far, 680 m", new Vector3(0f, 0f, 680f)),
            ("out of earshot, 720 m", new Vector3(0f, 0f, 720f)),
        };
        sb.AppendLine($"rifle shot: minDist {min} m, range {range} m");
        foreach (var c in cases)
        {
            var h = CombatFX.Hear(c.p, Vector3.zero, Quaternion.identity, min, range, false);
            int band = CombatFX.ShotBand(c.p.magnitude, range);
            string bn = band switch { 0 => "near", 1 => "mid", 2 => "far", 3 => "very far", _ => "out of earshot" };
            sb.AppendLine($"{c.name,-40} band {bn,-14} {h}");
        }
        System.IO.Directory.CreateDirectory("Library/MansLandCmd");
        System.IO.File.WriteAllText("Library/MansLandCmd/hearing.txt", sb.ToString());
        Debug.Log("[Audio] hearing check written to Library/MansLandCmd/hearing.txt");
    }
}
