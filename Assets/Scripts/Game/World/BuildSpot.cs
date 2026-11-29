using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>A fixed place where a turret can be built during the day shift.</summary>
    public class BuildSpot : MonoBehaviour
    {
        [SerializeField] string _displayName = "Build spot";
        [SerializeField] SpriteRenderer _marker;

        public string DisplayName => _displayName;
        public Turret Turret { get; private set; }
        public bool HasWorkingTurret => Turret != null && !Turret.IsDestroyed;

        static readonly System.Collections.Generic.List<BuildSpot> s_all = new();
        public static System.Collections.Generic.IReadOnlyList<BuildSpot> All => s_all;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        /// <summary>The build spot with this name (a gate post and its gate's turret spot share one), or null.</summary>
        public static BuildSpot Named(string name)
        {
            foreach (var spot in s_all)
            {
                if (spot.DisplayName == name)
                {
                    return spot;
                }
            }
            return null;
        }

        public void Build(Turret prefab)
        {
            if (Turret == null)
            {
                Turret = Instantiate(prefab, transform.position, Quaternion.identity, transform);
                _marker.enabled = false;
            }
        }

        public void ShowMarker(bool visible) => _marker.enabled = visible && Turret == null;
    }
}
