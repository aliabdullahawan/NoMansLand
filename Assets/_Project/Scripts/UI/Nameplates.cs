using Mirror;
using UnityEngine;

// Name tags above heads.
// Teammates: always shown (team colour). Enemies: only when close and in clear view.
public class Nameplates : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("Nameplates");
        DontDestroyOnLoad(go);
        go.AddComponent<Nameplates>();
    }

    GUIStyle _style;

    void OnGUI()
    {
        if (!NetworkClient.isConnected) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        PlayerScore me = null;
        var all = FindObjectsByType<PlayerScore>();
        foreach (var s in all) if (s.isLocalPlayer) { me = s; break; }
        if (me == null) return;

        if (_style == null)
            _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

        foreach (var s in all)
        {
            if (s == null || s == me) continue;
            var h = s.GetComponent<Health>();
            if (h != null && h.IsDead) continue;

            Vector3 head = s.transform.position + Vector3.up * (s.IsBot ? 1.3f : 2.1f);
            Vector3 sp = cam.WorldToScreenPoint(head);
            if (sp.z <= 0f) continue;

            bool friend = s.Team == me.Team;
            if (!friend)
            {
                if (sp.z > 25f) continue;
                if (Physics.Linecast(cam.transform.position, head, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<PlayerScore>() != s) continue;
            }

            string label = s.DisplayName + (s.IsBot ? " (bot)" : "");
            if (h != null && friend) label += "  " + Mathf.CeilToInt(h.Current);
            Color c = PlayerScore.TeamColor(s.Team);
            Rect r = new Rect(sp.x - 90f, Screen.height - sp.y - 12f, 180f, 22f);

            _style.normal.textColor = Color.black;
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), label, _style);
            _style.normal.textColor = Color.Lerp(c, Color.white, 0.35f);
            GUI.Label(r, label, _style);
        }
    }
}
