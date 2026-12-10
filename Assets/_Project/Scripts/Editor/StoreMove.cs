using System.IO;
using UnityEditor;
using UnityEngine;

// Moves the store files the game uses (list from the usage scan) into Assets/ThirdParty/StoreUsed, keeping GUIDs.
public static class StoreMove
{
    const string From = "Assets/ThirdParty/AssetsFromStore/", To = "Assets/ThirdParty/StoreUsed/";

    [MenuItem("Tools/NoMansLand/Store/Move Used Assets")]
    public static void Move()
    {
        var list = File.ReadAllLines("Library/MansLandCmd/move_list.txt");
        int ok = 0, fail = 0;
        var log = new System.Text.StringBuilder();
        foreach (var src in list)
            if (src.StartsWith(From)) Folder(Path.GetDirectoryName(To + src.Substring(From.Length)).Replace('\\', '/'));
        try
        {
            AssetDatabase.StartAssetEditing();
            foreach (var src in list)
            {
                if (!src.StartsWith(From) || !File.Exists(src)) continue;
                string dst = To + src.Substring(From.Length);
                string err = AssetDatabase.MoveAsset(src, dst);
                if (string.IsNullOrEmpty(err)) ok++; else { fail++; log.AppendLine(src + " : " + err); }
            }
        }
        finally { AssetDatabase.StopAssetEditing(); AssetDatabase.Refresh(); }
        File.WriteAllText("Library/MansLandCmd/move_result.txt", $"moved {ok} failed {fail}\n" + log);
        Debug.Log($"[StoreMove] moved {ok}, failed {fail}");
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        Folder(Path.GetDirectoryName(path).Replace('\\', '/'));
        AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
    }
}
