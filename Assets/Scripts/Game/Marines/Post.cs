using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// A guard position a marine can be assigned to during the day shift. The marine patrols a short line through
    /// the post (post ± patrol offset) when there's nothing to shoot.
    /// </summary>
    public class Post : MonoBehaviour
    {
        [SerializeField] string _displayName = "Post";
        [SerializeField] SpriteRenderer _marker;
        [Tooltip("Half of the patrol line, from the post to one end. Zero means stand still.")]
        [SerializeField] Vector2 _patrolOffset;

        public string DisplayName => _displayName;
        public Vector2 Position => transform.position;
        public Vector2 PatrolOffset => _patrolOffset;

        public void ShowMarker(bool visible) => _marker.enabled = visible;
    }
}
