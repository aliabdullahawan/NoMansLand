using UnityEditor;

// Play tests that host a match by themselves (Battle, Man's Land) run without the menus: they set NML_NOMENU=1 just
// before entering play mode (MenuFlow.On reads it). It is cleared as soon as the editor is back in edit mode, so a
// normal Play always shows the menus.
[InitializeOnLoad]
public static class NoMenuForTests
{
    const string Var = "NML_NOMENU";

    static NoMenuForTests()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s == PlayModeStateChange.EnteredEditMode) Set(false);
        };
        // a reload while not playing (e.g. after a compile): nothing should be left from a test
        if (!EditorApplication.isPlayingOrWillChangePlaymode) Set(false);
    }

    public static void Set(bool on) => System.Environment.SetEnvironmentVariable(Var, on ? "1" : null);
}
