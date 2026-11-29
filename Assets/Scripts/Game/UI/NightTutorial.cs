using System.Collections.Generic;
using GraveyardShift.Aliens;
using GraveyardShift.Marines;
using UnityEngine;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// Short hints on the first night of a campaign (Settings → Tutorial hints): what to defend, the other marines,
    /// help calls, waves and ammo. No key names: the controls are on the How to play screen (title and pause menu).
    /// Each hint shows for a few seconds, then the next one comes. On the night a new alien type first comes, the same
    /// line shows its warning (AlienData.firstSightingHint) the first time one gets near the player's marine.
    /// </summary>
    public class NightTutorial : MonoBehaviour
    {
        [SerializeField] Text _text;
        [SerializeField] PlayerMarineInput _player;   // kept for the scene's reference; the hints watch every player
        [SerializeField] Squad _squad;

        enum Step { Defend, Switch, Done }

        Step _step;
        float _stepTime;
        bool _helpShown, _waveShown, _ammoShown;
        float _extraUntil;
        string _extra;
        readonly List<AlienData> _newAliens = new();
        float _nextLook;

        // Awake, not Start: the HUD is switched on just before Begin, and Start would run after it.
        void Awake()
        {
            _text.text = "";
            _baseY = _text.rectTransform.anchoredPosition.y;
            enabled = false;
        }

        float _baseY;

        /// <summary>
        /// Single player: above the squad cards. Split: above the AI marines' cards and the colony panel stacked in the
        /// bottom centre, and out of the way while the order menu (which opens over that stack) is up.
        /// </summary>
        void Place()
        {
            var rect = _text.rectTransform;
            bool split = World.SplitScreen.Active;
            float y = split ? Mathf.Max(_baseY, NightHud.SplitMenuBottom) : _baseY;
            if (!Mathf.Approximately(rect.anchoredPosition.y, y))
            {
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, y);
            }
            _text.enabled = !(split && OrderMenu.IsOpen);
        }

        /// <summary>Starts the hints for tonight (called when night 1 begins). With <paramref name="skipOpening"/>
        /// (the night HUD's tour has said it), the two opening lines are left out and only the event hints remain.</summary>
        public void Begin(bool skipOpening = false)
        {
            _step = skipOpening ? Step.Done : Step.Defend;
            _stepTime = 0f;
            _helpShown = _waveShown = _ammoShown = false;
            _extraUntil = 0f;
            enabled = true;
        }

        /// <summary>
        /// Tonight's new alien types (spawners whose first night this is, and the Grabber on <paramref name="grabberNight"/>):
        /// their warning shows the first time one comes near. Called at every night's start, after Begin on night 1.
        /// </summary>
        public void AnnounceNewAliens(int night, int grabberNight = -1)
        {
            _newAliens.Clear();
            var grabber = Aliens.AbductionManager.Instance != null ? Aliens.AbductionManager.Instance.GrabberData : null;
            if (night == grabberNight && grabber != null && !string.IsNullOrEmpty(grabber.firstSightingHint))
            {
                _newAliens.Add(grabber);
            }
            foreach (var spawner in FindObjectsByType<AlienSpawner>(FindObjectsInactive.Exclude))
            {
                var data = spawner.Prefab != null ? spawner.Prefab.Data : null;
                if (spawner.FirstNight == night && data != null && !string.IsNullOrEmpty(data.firstSightingHint) && !_newAliens.Contains(data))
                {
                    _newAliens.Add(data);
                }
            }
            if (_newAliens.Count > 0 && !enabled)
            {
                // Not the tutorial night: only the warnings.
                _step = Step.Done;
                _helpShown = _waveShown = _ammoShown = true;
                _extraUntil = 0f;
                enabled = true;
            }
        }

        /// <summary>The first new-type alien within a few cells of the marine shows its warning (four times a second).</summary>
        void LookForNewAliens(Marine marine)
        {
            if (_newAliens.Count == 0 || marine == null || Time.time < _extraUntil)
            {
                return;
            }
            foreach (var hit in Physics2D.OverlapCircleAll(marine.transform.position, 9f, 1 << GameLayers.Aliens))
            {
                var alien = hit.GetComponentInParent<Alien>();
                if (alien != null && _newAliens.Remove(alien.Data))
                {
                    Extra(alien.Data.firstSightingHint);
                    return;
                }
            }
        }

        void Update()
        {
            var night = NightController.Instance;
            if (night == null || night.Current != NightController.State.Playing)
            {
                _text.text = night != null && night.Current == NightController.State.Paused ? _text.text : "";
                if (night != null && (night.Current == NightController.State.Won || night.Current == NightController.State.Lost))
                {
                    enabled = false;
                }
                return;
            }
            _stepTime += Time.deltaTime;
            Place();
            // Every player's marine (both in local co-op): a warning for whoever meets the new alien first.
            bool emptyMagazine = false;
            bool look = Time.time >= _nextLook;
            if (look)
            {
                _nextLook = Time.time + 0.25f;
            }
            foreach (var player in _squad.Players)
            {
                var marine = player.Marine;
                if (marine == null || marine.Health.IsDead)
                {
                    continue;
                }
                if (look)
                {
                    LookForNewAliens(marine);
                }
                emptyMagazine |= marine.Weapon.RoundsInMagazine == 0;
            }

            // Hints that answer something happening, over the current step for a few seconds.
            if (!_helpShown && FirstCalling() != null)
            {
                Extra("A marine is calling for help: switch to them, or send help.");
                _helpShown = true;
            }
            else if (!_waveShown && NightPlan.Current != null && NightPlan.Current.WaveJustStarted(night.Progress, 0.02f))
            {
                Extra("A wave is coming. Turrets and the other marines help; keep the shelter safe.");
                _waveShown = true;
            }
            else if (!_ammoShown && emptyMagazine)
            {
                Extra("Magazine empty: reload. The squad shares one ammo supply; buy more by day.");
                _ammoShown = true;
            }

            string line = _step switch
            {
                Step.Defend => "Keep the shelter (green cross) and the generator standing until dawn.",
                Step.Switch => "Your other marines hold their posts. You can switch to any of them.",
                _ => "",
            };
            bool stepDone = _step switch
            {
                Step.Defend => _stepTime > 8f,
                Step.Switch => _stepTime > 10f,
                _ => false,
            };
            if (stepDone)
            {
                _step++;
                _stepTime = 0f;
            }
            _text.text = Time.time < _extraUntil ? _extra : line;
            if (_step == Step.Done && Time.time >= _extraUntil && _helpShown && _waveShown && _newAliens.Count == 0)
            {
                _text.text = "";
                enabled = false;
            }
        }

        void Extra(string text)
        {
            _extra = text;
            _extraUntil = Time.time + 7f;
        }

        Marine FirstCalling()
        {
            foreach (var m in _squad.Members)
            {
                if (!m.Health.IsDead && _squad.IsCallingForHelp(m))
                {
                    return m;
                }
            }
            return null;
        }
    }
}
