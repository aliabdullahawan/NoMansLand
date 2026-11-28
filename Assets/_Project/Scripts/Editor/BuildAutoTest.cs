using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildAutoTest
{
    const string OutputPath = "E:/GAME DATA/Builds/NoMansLand_auto/NoMansLand.exe";

    public static void BuildWindows()
    {
        List<string> scenes = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (scene.enabled) scenes.Add(scene.path);
        }

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);

        if (report.summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("BuildAutoTest: build failed with result " + report.summary.result);
            throw new System.Exception("BuildAutoTest: build failed with result " + report.summary.result);
        }

        Debug.Log("BuildAutoTest: build succeeded -> " + OutputPath);
    }
}
