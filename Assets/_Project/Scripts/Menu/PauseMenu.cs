using Mirror;
using UnityEngine;

// Esc / Start in a match: frees the cursor and opens the pause menu; again: back to the game.
public class PauseMenu : MonoBehaviour
{
    static PauseMenu _i;
    static int _skip = -1, _covered = -9;
    public static bool IsOpen { get; private set; }

    /// <summary>A sub-menu closed itself with Esc this frame: don't open the pause menu with the same press.</summary>
    public static void SkipFrame() => _skip = Time.frameCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (_i != null) return;
        var go = new GameObject("PauseMenu");
        DontDestroyOnLoad(go);
        _i = go.AddComponent<PauseMenu>();
    }

    void Update()
    {
        if (!NetworkClient.isConnected || NetworkClient.localPlayer == null) { if (IsOpen) Close(); return; }
        if (IsOpen || GameInput.Rebinding || _skip == Time.frameCount) return;      // open: the pause screen handles Esc / Start
        // another screen is up (map, armory) or closed with this very press: Esc / Start belonged to it
        if (MenuRoot.Covers) { _covered = Time.frameCount; return; }
        if (Time.frameCount - _covered <= 1) return;
        if (!GameInput.Pressed(Act.Pause)) return;
        if (DeployMenu.IsOpen || Dialog.IsOpen) return;
        Open();
    }

    public static void Open()
    {
        IsOpen = true;
        GameInput.MenuOpen = true;
        GameInput.ResetToggles();
        PlayerLook.LockCursor(false);
        MenuRoot.ShowPause(true);
    }

    public static void Close()
    {
        IsOpen = false;
        GameInput.MenuOpen = false;
        MenuRoot.ShowPause(false);
        var h = NetworkClient.localPlayer != null ? NetworkClient.localPlayer.GetComponent<Health>() : null;
        if (h != null && !h.IsDead && !DeployMenu.IsOpen) PlayerLook.LockCursor(true);
    }
}
