using GraveyardShift.Aliens;
using GraveyardShift.Sound;
using UnityEngine;

namespace GraveyardShift.Marines
{
    /// <summary>
    /// The rifle-butt shove (F / R3): every alien within reach all around the marine takes a little damage, is knocked
    /// back and stunned for a moment (Bruisers only stagger), for when aliens are on top of you. A thud, a ring flash
    /// and a short cooldown. AI marines use it when three or more aliens are on them. Added to each marine at startup.
    /// </summary>
    public class Shove : MonoBehaviour
    {
        /// <summary>Reach from the marine's centre, in cells.</summary>
        public const float Reach = 1.5f;
        const float Damage = 8f;
        /// <summary>Launch speed; aliens slide about 1.8 cells before they stop.</summary>
        const float Speed = 6f;
        const float StunSeconds = 0.7f;
        public const float Cooldown = 4f;

        static Sprite s_ring;

        Marine _marine;
        float _lastShove = float.NegativeInfinity;
        SpriteRenderer _ring;
        float _ringStarted = float.NegativeInfinity;

        public bool Ready => Time.time - _lastShove >= Cooldown;
        /// <summary>0 right after a shove, 1 when ready again.</summary>
        public float Charge => Mathf.Clamp01((Time.time - _lastShove) / Cooldown);

        void Awake() => _marine = GetComponent<Marine>();

        /// <summary>Shoves if ready and the marine is up. True if it went off (even with no alien in reach).</summary>
        public bool TryShove()
        {
            if (!Ready || _marine == null || _marine.Health.IsDead || _marine.IsRolling)
            {
                return false;
            }
            _lastShove = Time.time;
            Vector2 at = _marine.Position;
            int hit = 0;
            // A copy: an alien killed by the shove leaves the list.
            foreach (var alien in new System.Collections.Generic.List<Alien>(Alien.Active))
            {
                Vector2 to = (Vector2)alien.transform.position - at;
                if (to.sqrMagnitude <= Reach * Reach && alien.Shove(transform, at, Damage, Speed, StunSeconds))
                {
                    hit++;
                }
            }
            GameAudio.Play(GameAudio.Library?.shove, at);
            Feedback.Impact(at, hit > 0 ? 0.22f : 0.08f, 3f);
            ShowRing();
            return true;
        }

        void ShowRing()
        {
            if (_ring == null)
            {
                var go = new GameObject("Shove Ring");
                go.transform.SetParent(transform, false);
                _ring = go.AddComponent<SpriteRenderer>();
                _ring.sprite = Ring();
                _ring.sortingOrder = 50;
            }
            _ringStarted = Time.time;
            _ring.enabled = true;
        }

        void LateUpdate()
        {
            if (_ring == null || !_ring.enabled)
            {
                return;
            }
            float t = (Time.time - _ringStarted) / 0.22f;
            if (t >= 1f)
            {
                _ring.enabled = false;
                return;
            }
            // Grows from the marine out to the shove's reach, fading; doesn't turn with the marine.
            float size = Mathf.Lerp(0.4f, 1f, Mathf.Sqrt(t));
            _ring.transform.rotation = Quaternion.identity;
            _ring.transform.localScale = new Vector3(size, size, 1f);
            _ring.color = new Color(1f, 0.93f, 0.75f, 0.85f * (1f - t));
        }

        /// <summary>A one-pixel pixel-art ring the size of the shove's reach (16 pixels a cell, point filtered).</summary>
        static Sprite Ring()
        {
            if (s_ring != null)
            {
                return s_ring;
            }
            int radius = Mathf.RoundToInt(Reach * 16f);
            int size = radius * 2 + 3;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var clear = new Color32[size * size];
            texture.SetPixels32(clear);
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    if (Mathf.Abs(d - radius) < 0.75f)
                    {
                        texture.SetPixel(x, y, Color.white);
                    }
                    else if (Mathf.Abs(d - (radius - 1.5f)) < 0.5f)
                    {
                        texture.SetPixel(x, y, new Color(1f, 1f, 1f, 0.45f));
                    }
                }
            }
            texture.Apply();
            s_ring = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 16f);
            return s_ring;
        }
    }
}
