using GraveyardShift.Aliens;
using GraveyardShift.Marines;
using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// Dev_Sandbox only: a label over each AI marine saying what it's doing (order, helping or chasing, backing off,
    /// reloading, its target and why). Off by default; the button in the top-left corner turns it on (mouse).
    /// The second button draws every alien's A* route, coloured by its route personality (flankers in white, with
    /// their flank point), and shows tonight's cunning and wave plan (AlienRouting).
    /// </summary>
    public class AiDebugOverlay : MonoBehaviour
    {
        bool _on;
        bool _routes;
        GUIStyle _style;
        Texture2D _dot;

        static readonly Color[] s_personality =
        {
            new(1f, 0.35f, 0.3f), new(0.3f, 0.8f, 1f), new(0.5f, 1f, 0.35f), new(1f, 0.8f, 0.2f),
            new(0.8f, 0.45f, 1f), new(1f, 0.55f, 0.85f), new(0.3f, 1f, 0.8f), new(1f, 0.6f, 0.3f),
        };

        void OnGUI()
        {
            if (GUI.Button(new Rect(8f, 8f, 130f, 24f), _on ? "AI labels: on" : "AI labels: off"))
            {
                _on = !_on;
            }
            if (GUI.Button(new Rect(146f, 8f, 130f, 24f), _routes ? "Routes: on" : "Routes: off"))
            {
                _routes = !_routes;
            }
            var camera = Camera.main;
            if (camera == null)
            {
                return;
            }
            if (_routes)
            {
                DrawRoutes(camera);
            }
            if (!_on)
            {
                return;
            }
            _style ??= new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.LowerCenter, normal = { textColor = Color.yellow } };
            foreach (var marine in Marine.Alive)
            {
                if (marine.IsControlled || !marine.TryGetComponent(out MarineAI ai))
                {
                    continue;
                }
                Vector3 screen = camera.WorldToScreenPoint(marine.Position + new Vector2(0f, 1.2f));
                if (screen.z < 0f)
                {
                    continue;
                }
                var rect = new Rect(screen.x - 160f, Screen.height - screen.y - 40f, 320f, 40f);
                GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), ai.DebugState, Shadow());
                GUI.Label(rect, ai.DebugState, _style);
            }
        }

        void DrawRoutes(Camera camera)
        {
            if (_dot == null)
            {
                _dot = new Texture2D(1, 1);
                _dot.SetPixel(0, 0, Color.white);
                _dot.Apply();
            }
            var routing = AlienRouting.Instance;
            string header = routing != null
                ? $"Cunning {routing.Cunning:0.00}   plan {routing.Plan}   tonight: {string.Join(" ", AlienRouting.PlansTonight)}\n" +
                  $"In through N {AlienRouting.EntriesBySide[0]}  E {AlienRouting.EntriesBySide[1]}  S {AlienRouting.EntriesBySide[2]}  W {AlienRouting.EntriesBySide[3]}   in alleys {AlienRouting.AlleyShare:P0}"
                : "No alien routing tonight";
            GUI.color = Color.black;
            GUI.Label(new Rect(9f, 37f, 900f, 40f), header);
            GUI.color = Color.white;
            GUI.Label(new Rect(8f, 36f, 900f, 40f), header);
            foreach (var alien in Alien.Active)
            {
                var pathing = alien.Pathing;
                var path = pathing?.CurrentPath;
                if (path == null)
                {
                    continue;
                }
                bool flanking = pathing.Flanking;
                GUI.color = flanking ? Color.white : s_personality[pathing.Orders.personality % s_personality.Length];
                for (int i = Mathf.Max(0, pathing.Waypoint); i < path.Count; i += 2)
                {
                    Vector3 v = camera.WorldToViewportPoint(path[i]);
                    if (v.x < 0f || v.x > 1f || v.y < 0f || v.y > 1f)
                    {
                        continue;
                    }
                    GUI.DrawTexture(new Rect(v.x * Screen.width - 1.5f, (1f - v.y) * Screen.height - 1.5f, 3f, 3f), _dot);
                }
                if (flanking && path.Count > 0)
                {
                    Vector3 end = camera.WorldToViewportPoint(path[path.Count - 1]);
                    GUI.DrawTexture(new Rect(end.x * Screen.width - 5f, (1f - end.y) * Screen.height - 5f, 10f, 10f), _dot);
                }
            }
            GUI.color = Color.white;
        }

        GUIStyle _shadow;
        GUIStyle Shadow() => _shadow ??= new GUIStyle(_style) { normal = { textColor = Color.black } };
    }
}
