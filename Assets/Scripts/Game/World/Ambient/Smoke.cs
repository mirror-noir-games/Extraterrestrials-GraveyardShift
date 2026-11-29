using UnityEngine;

namespace GraveyardShift.World
{
    /// <summary>
    /// Smoke or steam from a chimney, an exhaust or a vent: puffs that swell and fade while they drift with tonight's wind. Kept in a small pool of sprites per source. A steady source puffs at
    /// its rate; a burst source (the vent grates) hisses out a few puffs now and then; chimneys puff now and then. The generator's exhaust follows
    /// its health: thin and pale while it's fine, thick and dark once hurt, nothing when it's down (the wreck burns).
    /// </summary>
    public class Smoke : MonoBehaviour
    {
        public enum Kind { Steady, Bursts, Generator, Puffs }

        [SerializeField] Sprite[] _frames;
        [SerializeField] Kind _kind;
        [Tooltip("Puffs a second (Steady; the generator's at full health).")]
        [SerializeField] float _rate = 1.2f;
        [SerializeField] float _life = 2.4f;
        [Tooltip("Cells a second the puffs drift in a full wind; still air leaves them a slow drift.")]
        [SerializeField] float _drift = 1.6f;
        [SerializeField] Color _tint = new(0.78f, 0.79f, 0.8f, 0.2f);
        [SerializeField] int _order = 15;
        [SerializeField] Material _material;
        [SerializeField] int _poolSize = 8;

        SpriteRenderer[] _puffs;
        float[] _born;
        Vector2[] _velocity;
        Color[] _colours;
        float _nextPuff;
        int _burstLeft;

        public void Setup(Sprite[] frames, Kind kind, float rate, Color tint, int order, Material material)
        {
            _frames = frames;
            _kind = kind;
            _rate = rate;
            _tint = tint;
            _order = order;
            _material = material;
        }

        void Awake()
        {
            _puffs = new SpriteRenderer[_poolSize];
            _born = new float[_poolSize];
            _velocity = new Vector2[_poolSize];
            _colours = new Color[_poolSize];
            for (int i = 0; i < _poolSize; i++)
            {
                var go = new GameObject("Puff");
                go.transform.SetParent(transform, false);
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sortingOrder = _order;
                if (_material != null)
                {
                    renderer.sharedMaterial = _material;
                }
                renderer.enabled = false;
                _puffs[i] = renderer;
                _born[i] = -100f;
            }
            // Spread out, so the chimneys don't all puff together.
            _nextPuff = Time.time + Random.value * (_kind == Kind.Puffs || _kind == Kind.Generator ? 15f : 2f);
        }

        void Update()
        {
            if (_frames == null || _frames.Length == 0)
            {
                return;
            }
            float now = Time.time;
            bool near = AmbientView.Near(transform.position, 4f);
            if (near && now >= _nextPuff)
            {
                Emit(now);
            }
            Vector2 wind = NightWeather.Wind;
            for (int i = 0; i < _puffs.Length; i++)
            {
                var puff = _puffs[i];
                float age = now - _born[i];
                if (!puff.enabled)
                {
                    continue;
                }
                if (age >= _life || !near)
                {
                    puff.enabled = false;
                    continue;
                }
                // The wind carries a puff away faster as it thins out.
                _velocity[i] = Vector2.Lerp(_velocity[i], wind * _drift + new Vector2(0.1f, 0.25f), Time.deltaTime * 0.8f);
                puff.transform.position += (Vector3)(_velocity[i] * Time.deltaTime);
                // The animation runs from a full puff to wisps, so it plays backwards: a puff leaves the chimney small,
                // swells as it drifts, and fades out over the last part of its life.
                float t = age / _life;
                puff.sprite = _frames[_frames.Length - 1 - Mathf.Min(_frames.Length - 1, (int)(t * _frames.Length))];
                var colour = _colours[i];
                colour.a *= t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
                puff.color = colour;
            }
        }

        /// <summary>A chimney or a healthy exhaust: two to four puffs, then a long pause (smoke all the time was too much).</summary>
        void EmitPuffs(float now)
        {
            if (_burstLeft <= 0)
            {
                _burstLeft = Random.Range(2, 5);
            }
            Spawn(now, _tint);
            _burstLeft--;
            _nextPuff = now + (_burstLeft > 0 ? Random.Range(0.35f, 0.6f) : Random.Range(8f, 18f));
        }

        void Emit(float now)
        {
            float rate = _rate;
            var tint = _tint;
            switch (_kind)
            {
                case Kind.Generator:
                {
                    var generator = Generator.Instance;
                    if (generator != null && generator.IsDown)
                    {
                        _nextPuff = now + 1f;
                        return;
                    }
                    float hurt = generator != null ? 1f - generator.Health.Fraction : 0f;
                    if (hurt < 0.1f)
                    {
                        // Running well: only a puff now and then, like the chimneys.
                        EmitPuffs(now);
                        return;
                    }
                    rate *= 1f + 2f * hurt;
                    // Darker and thicker as it's hurt, but still a haze rather than a solid cloud.
                    tint = Color.Lerp(_tint, new Color(0.18f, 0.17f, 0.17f, 0.5f), hurt * 1.3f);
                    break;
                }
                case Kind.Puffs:
                    EmitPuffs(now);
                    return;
                case Kind.Bursts:
                    if (_burstLeft <= 0)
                    {
                        _burstLeft = Random.Range(3, 6);
                        Sound.GameAudio.Play(Sound.GameAudio.Library?.ventHiss, transform.position);
                    }
                    break;
            }
            Spawn(now, tint);
            if (_kind == Kind.Bursts)
            {
                _burstLeft--;
                _nextPuff = now + (_burstLeft > 0 ? 0.18f : Random.Range(6f, 14f));
            }
            else
            {
                _nextPuff = now + Random.Range(0.6f, 1.4f) / Mathf.Max(0.05f, rate);
            }
        }

        void Spawn(float now, Color tint)
        {
            int slot = System.Array.FindIndex(_puffs, p => !p.enabled);
            if (slot >= 0)
            {
                var puff = _puffs[slot];
                puff.enabled = true;
                _colours[slot] = tint;
                puff.color = tint;
                puff.sprite = _frames[_frames.Length - 1];
                puff.transform.localPosition = new Vector3(Random.Range(-0.1f, 0.1f), Random.Range(-0.1f, 0.1f), 0f);
                puff.flipX = Random.value < 0.5f;
                _born[slot] = now;
                _velocity[slot] = Random.insideUnitCircle * 0.3f;
            }
        }
    }
}
