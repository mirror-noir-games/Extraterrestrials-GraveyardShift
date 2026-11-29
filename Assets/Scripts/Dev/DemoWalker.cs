using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// A character in the perspective comparison (Dev_Perspective). Walks a loop, or chases another walker. In the
    /// top-down style it rotates to face where it's going; in the 3/4 style it picks a front/back/side sprite, plays
    /// a two-frame walk, and sorts by its feet so it can walk behind buildings.
    /// </summary>
    public class DemoWalker : MonoBehaviour
    {
        public enum Style { TopDown, ThreeQuarter }

        [SerializeField] Style _style;
        [SerializeField] SpriteRenderer _renderer;
        [SerializeField] float _speed = 3f;
        [Tooltip("Points to walk between, in world space. Ignored when following.")]
        [SerializeField] Vector2[] _path;
        [Tooltip("Chase this walker instead of walking the path.")]
        [SerializeField] Transform _follow;
        [SerializeField] Vector2 _followOffset;
        [Header("3/4 sprites (2 walk frames each; left is the right side flipped)")]
        [SerializeField] Sprite[] _down;
        [SerializeField] Sprite[] _up;
        [SerializeField] Sprite[] _side;

        int _next;
        float _frameClock;
        Vector2 _facing = Vector2.right;

        void Update()
        {
            Vector2 position = transform.position;
            Vector2 target = _follow != null ? (Vector2)_follow.position + _followOffset : _path[_next];
            Vector2 to = target - position;
            bool moving = to.magnitude > 0.6f || (_follow == null && to.magnitude > 0.05f);
            if (_follow == null && to.magnitude <= 0.05f)
            {
                _next = (_next + 1) % _path.Length;
            }
            if (moving)
            {
                transform.position = Vector2.MoveTowards(position, target, _speed * Time.deltaTime);
                // Turn smoothly, like a person changing direction.
                _facing = Vector3.Slerp(_facing, to.normalized, 10f * Time.deltaTime).normalized;
            }

            if (_style == Style.TopDown)
            {
                _renderer.transform.right = _facing;
                return;
            }

            _frameClock += moving ? Time.deltaTime : 0f;
            int frame = Mathf.FloorToInt(_frameClock / 0.18f) % 2;
            if (Mathf.Abs(_facing.x) > Mathf.Abs(_facing.y))
            {
                _renderer.sprite = Pick(_side, frame);
                _renderer.flipX = _facing.x < 0f;
            }
            else
            {
                _renderer.sprite = Pick(_facing.y > 0f ? _up : _down, frame);
                _renderer.flipX = false;
            }
            // Lower on screen = closer to the camera = drawn on top.
            _renderer.sortingOrder = -Mathf.RoundToInt(transform.position.y * 16f);
        }

        static Sprite Pick(Sprite[] frames, int frame) => frames.Length == 0 ? null : frames[frame % frames.Length];
    }
}
