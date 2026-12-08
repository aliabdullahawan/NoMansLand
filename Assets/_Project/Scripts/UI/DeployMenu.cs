using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

// Full-map matches: after you die, choose where to deploy: Forest, Old Town, Port, Trenches or Snow Pass
// (click, or press 1-5; Space = random). You land on a random free spot in that section.
// No choice within Health.DeployTimeout seconds = random section. Added to the local player by Health at runtime.
public class DeployMenu : MonoBehaviour
{
    Health _health;
    bool _shown, _sent;
    GUIStyle _title, _small, _button;

    void Awake() { _health = GetComponent<Health>(); }

    bool Active => _health != null && _health.IsDead && _health.ChoosesDeploy;

    void Update()
    {
        bool active = Active;
        if (active && !_shown) { _shown = true; _sent = false; PlayerLook.LockCursor(false); }
        else if (!active && _shown) { _shown = false; if (_health != null && !_health.IsDead) PlayerLook.LockCursor(true); }
        if (!active || _sent || !Ready) return;

        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.digit1Key.wasPressedThisFrame) Deploy(0);
        else if (kb.digit2Key.wasPressedThisFrame) Deploy(1);
        else if (kb.digit3Key.wasPressedThisFrame) Deploy(2);
        else if (kb.digit4Key.wasPressedThisFrame) Deploy(3);
        else if (kb.digit5Key.wasPressedThisFrame) Deploy(4);
        else if (kb.spaceKey.wasPressedThisFrame) Deploy(-1);
    }

    float Elapsed => (float)(NetworkTime.time - _health.DiedAt);
    bool Ready => Elapsed >= _health.RespawnDelay;

    void Deploy(int sector)
    {
        if (_sent) return;
        _sent = true;
        _health.CmdDeploy(sector);
    }

    void OnGUI()
    {
        if (!Active) return;
        GUI.depth = -10;
        if (_title == null)
        {
            _title = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 17, fontStyle = FontStyle.Bold };
        }

        float w = 440f, h = 400f;
        var box = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUILayout.BeginArea(new Rect(box.x + 20f, box.y + 14f, w - 40f, h - 28f));
        GUILayout.Label("YOU DIED", _title, GUILayout.Height(36f));
        GUILayout.Label("Choose where to deploy", _small);
        GUILayout.Space(10f);

        bool ready = Ready;
        GUI.enabled = ready && !_sent;
        for (int i = 0; i < MapSector.Names.Length; i++)
            if (GUILayout.Button($"{i + 1}   {MapSector.Names[i]}", _button, GUILayout.Height(40f))) Deploy(i);
        GUILayout.Space(4f);
        if (GUILayout.Button("Random  (Space)", _button, GUILayout.Height(34f))) Deploy(-1);
        GUI.enabled = true;

        GUILayout.Space(8f);
        float wait = _health.RespawnDelay - Elapsed;
        float auto = _health.RespawnDelay + Health.DeployTimeout - Elapsed;
        string info = _sent ? "Deploying..." : !ready ? $"Ready in {Mathf.CeilToInt(wait)}" : $"Random deploy in {Mathf.Max(0, Mathf.CeilToInt(auto))}";
        GUILayout.Label(info, _small);
        GUILayout.EndArea();
    }
}
