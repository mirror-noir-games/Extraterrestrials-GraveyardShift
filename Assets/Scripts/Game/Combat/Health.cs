using System;
using UnityEngine;

namespace GraveyardShift.Combat
{
    public class Health : MonoBehaviour
    {
        [SerializeField] float _max = 100f;

        public float Max => _max;
        public float Current { get; private set; }
        public float Fraction => _max > 0f ? Current / _max : 0f;
        public bool IsDead => Current <= 0f;
        /// <summary>Takes no damage while set (a marine in the middle of a dive roll).</summary>
        public bool Invulnerable { get; set; }
        /// <summary>The share of incoming damage taken, e.g. 0.75 for the reinforced shelter's plating.</summary>
        public float DamageScale { get; set; } = 1f;

        public event Action<Health> Changed;
        public event Action<Health> Died;

        void Awake() => Current = _max;

        /// <summary>Back to full health, e.g. when a pooled alien is reused.</summary>
        public void ResetHealth(float max)
        {
            _max = max;
            Current = max;
            Changed?.Invoke(this);
        }

        /// <summary>Sets health directly, e.g. when restoring a saved campaign. Doesn't raise Died.</summary>
        public void SetCurrent(float value)
        {
            Current = Mathf.Clamp(value, 0f, _max);
            Changed?.Invoke(this);
        }

        public void TakeDamage(float amount)
        {
            if (IsDead || amount <= 0f || Invulnerable)
            {
                return;
            }
            Current = Mathf.Max(0f, Current - amount * DamageScale);
            Changed?.Invoke(this);
            if (IsDead)
            {
                Died?.Invoke(this);
            }
        }
    }
}
