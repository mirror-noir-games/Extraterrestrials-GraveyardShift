using GraveyardShift.Marines;
using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// Follows the controlled marine, leaning toward where they aim, and stays inside the map. In local co-op the
    /// screen is split and SplitScreen moves the cameras instead.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraFollow : MonoBehaviour
    {
        [SerializeField] PlayerMarineInput _player;
        [SerializeField] Squad _squad;
        [Tooltip("How far toward the aim point the camera leans, as a fraction of the distance.")]
        [SerializeField, Range(0f, 0.5f)] float _lookAhead = 0.25f;
        [SerializeField] float _maxLookAhead = 4f;
        [SerializeField] float _smoothTime = 0.15f;

        Camera _camera;
        Vector3 _velocity;
        /// <summary>Where the camera follows to, before the screen shake is added.</summary>
        Vector3 _base;
        bool _hasBase;

        void Awake() => _camera = GetComponent<Camera>();

        /// <summary>
        /// Player 1, or in local co-op the other player when player 1 has no living marine left (then the screen
        /// isn't split and this camera shows the one still playing).
        /// </summary>
        PlayerMarineInput Followed()
        {
            if ((_player.Marine == null || _player.Marine.Health.IsDead) && _squad != null)
            {
                foreach (var player in _squad.Players)
                {
                    if (player.Marine != null && !player.Marine.Health.IsDead)
                    {
                        return player;
                    }
                }
            }
            return _player;
        }

        void LateUpdate()
        {
            var player = Followed();
            if (player.Marine == null || SplitScreen.Active)
            {
                // SplitScreen moves the camera; pick up from wherever it leaves it.
                _hasBase = false;
                return;
            }
            if (!_hasBase)
            {
                _base = transform.position;
                _hasBase = true;
            }
            _base = Vector3.SmoothDamp(_base, Target(player), ref _velocity, _smoothTime);
            transform.position = _base + (Vector3)Feedback.ShakeOffset(player.Index);
        }

        Vector3 Target(PlayerMarineInput player)
        {
            Vector2 marine = player.Marine.Position;
            Vector2 lean = Vector2.ClampMagnitude((player.AimPoint - marine) * _lookAhead, _maxLookAhead);
            Vector2 target = marine + lean;

            var grid = ColonyGrid.Instance;
            if (grid != null)
            {
                Rect map = grid.WorldRect;
                float halfHeight = _camera.orthographicSize;
                float halfWidth = halfHeight * _camera.aspect;
                target.x = map.width > halfWidth * 2f ? Mathf.Clamp(target.x, map.xMin + halfWidth, map.xMax - halfWidth) : map.center.x;
                target.y = map.height > halfHeight * 2f ? Mathf.Clamp(target.y, map.yMin + halfHeight, map.yMax - halfHeight) : map.center.y;
            }
            return new Vector3(target.x, target.y, _base.z);
        }
    }
}
