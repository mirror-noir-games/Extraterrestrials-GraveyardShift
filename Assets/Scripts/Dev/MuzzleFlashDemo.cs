using System;
using System.Collections.Generic;
using GraveyardShift.Combat;
using UnityEngine;

namespace GraveyardShift.Dev
{
    /// <summary>
    /// A gun in the muzzle flash comparison (Dev_MuzzleFlash): fires bursts at a weapon's rate with plain tracers and no
    /// damage, so the flash styles can be compared side by side without a night running. All guns fire and pause
    /// together: a burst, a pause, then the next burst.
    /// </summary>
    public class MuzzleFlashDemo : MonoBehaviour, IShotSource
    {
        [SerializeField] WeaponData _data;
        [Tooltip("Rounds per second for a gun without WeaponData (the turret).")]
        [SerializeField] float _roundsPerSecond = 4f;
        [SerializeField] int _pellets = 1;
        [SerializeField] float _spreadDegrees = 2f;
        [SerializeField] Transform _muzzle;
        [SerializeField] Sprite _tracer;
        [SerializeField] Material _tracerMaterial;
        [Tooltip("Seconds of firing, then seconds of pause.")]
        [SerializeField] float _burstSeconds = 2.5f, _pauseSeconds = 1.2f;
        [SerializeField] float _tracerSpeed = 40f, _tracerRange = 13f;

        public event Action Fired;
        public float ShotInterval => 1f / Rate;
        public WeaponData FlashData => _data;

        float Rate => _data != null ? _data.roundsPerSecond : _roundsPerSecond;
        int Pellets => _data != null ? _data.pellets : _pellets;
        float Spread => _data != null ? _data.spreadDegrees : _spreadDegrees;

        struct Tracer
        {
            public Transform transform;
            public Vector3 velocity;
            public float dieAt;
        }

        readonly List<Tracer> _tracers = new();
        readonly Stack<Transform> _spare = new();
        float _nextShot;

        void Update()
        {
            float cycle = _burstSeconds + _pauseSeconds;
            bool firing = Time.time % cycle < _burstSeconds;
            if (firing && Time.time >= _nextShot)
            {
                _nextShot = Time.time + ShotInterval;
                for (int i = 0; i < Pellets; i++)
                {
                    float angle = _muzzle.eulerAngles.z + UnityEngine.Random.Range(-Spread, Spread);
                    Launch(Quaternion.Euler(0f, 0f, angle));
                }
                Fired?.Invoke();
            }
            for (int i = _tracers.Count - 1; i >= 0; i--)
            {
                var t = _tracers[i];
                if (Time.time >= t.dieAt)
                {
                    t.transform.gameObject.SetActive(false);
                    _spare.Push(t.transform);
                    _tracers.RemoveAt(i);
                    continue;
                }
                t.transform.position += t.velocity * Time.deltaTime;
            }
        }

        void Launch(Quaternion rotation)
        {
            Transform tracer;
            if (_spare.Count > 0)
            {
                tracer = _spare.Pop();
                tracer.gameObject.SetActive(true);
            }
            else
            {
                var go = new GameObject("Tracer");
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = _tracer;
                renderer.sortingOrder = 20;
                if (_tracerMaterial != null)
                {
                    renderer.sharedMaterial = _tracerMaterial;
                }
                tracer = go.transform;
            }
            tracer.SetPositionAndRotation(_muzzle.position, rotation);
            float speed = _tracerSpeed * (Pellets > 1 ? UnityEngine.Random.Range(0.85f, 1.1f) : 1f);
            _tracers.Add(new Tracer
            {
                transform = tracer,
                velocity = rotation * Vector3.right * speed,
                dieAt = Time.time + _tracerRange / _tracerSpeed,
            });
        }
    }
}
