using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Lets external tools drive the editor without a socket (survives every domain reload):
//   write menu paths (one per line) to Library/MansLandCmd/cmd.txt -> they run in order on the next editor tick,
//   the result goes to Library/MansLandCmd/done.txt. A line "refresh" runs AssetDatabase.Refresh().
// Every warning / error / [MansLand] log line is appended to Logs/mansland_console.txt.
[InitializeOnLoad]
public static class MansLandCommandWatcher
{
    static readonly string Dir = Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/MansLandCmd"));
    static readonly string Cmd = Path.Combine(Dir, "cmd.txt");
    static readonly string Done = Path.Combine(Dir, "done.txt");
    static readonly string LogFile = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/mansland_console.txt"));
    static double _next;

    static MansLandCommandWatcher()
    {
        Directory.CreateDirectory(Dir);
        EditorApplication.update += Tick;
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
    }

    static void OnLog(string msg, string stack, LogType type)
    {
        if (type == LogType.Log && !msg.StartsWith("[MansLand]")) return;
        try
        {
            string line = $"{DateTime.Now:HH:mm:ss} {type}: {msg}";
            if (type == LogType.Exception || type == LogType.Error) line += "\n   " + (stack ?? "").Replace("\n", "\n   ").TrimEnd();
            File.AppendAllText(LogFile, line + "\n");
        }
        catch { }
    }

    static void Tick()
    {
        if (EditorApplication.timeSinceStartup < _next) return;
        _next = EditorApplication.timeSinceStartup + 0.5;
        if (!File.Exists(Cmd) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string[] lines;
        try { lines = File.ReadAllLines(Cmd); File.Delete(Cmd); } catch { return; }
        foreach (var raw in lines)
        {
            string l = raw.Trim();
            if (l.Length == 0) continue;
            string result;
            var t0 = DateTime.Now;
            try
            {
                if (l == "refresh") { AssetDatabase.Refresh(); result = "ok"; }
                else result = EditorApplication.ExecuteMenuItem(l) ? "ok" : "menu not found";
            }
            catch (Exception e) { result = "exception: " + e.Message; Debug.LogException(e); }
            File.AppendAllText(Done, $"{DateTime.Now:HH:mm:ss} {l} -> {result} ({(DateTime.Now - t0).TotalSeconds:F1}s)\n");
        }
    }
}
