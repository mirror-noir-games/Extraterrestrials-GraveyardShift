using System;
using GraveyardShift.Marines;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift
{
    /// <summary>
    /// Runs one night shift once started: a short intro, then the clock from tonight's sunset to dawn (the times and
    /// the real length come from the campaign settings, longer as winter comes on). Reaching dawn wins;
    /// losing the shelter or every marine loses (losing the generator only blacks out the colony). Handles pause. What happens before and after is up to the
    /// ShiftDirector.
    /// </summary>
    public class NightController : MonoBehaviour
    {
        public enum State { Idle, Intro, Playing, Paused, Won, Lost }

        [SerializeField] GameInput _input;
        [Tooltip("Real seconds from sunset to dawn; set for each night by Begin.")]
        [SerializeField] float _shiftSeconds = 180f;
        [SerializeField] float _introSeconds = 3f;

        float _elapsed;
        float _introLeft;
        int _sunsetMinutes = 22 * 60;
        int _darkMinutes = 8 * 60;

        public static NightController Instance { get; private set; }

        public State Current { get; private set; } = State.Idle;
        public int NightNumber { get; private set; } = 1;
        /// <summary>0 at sunset, 1 at dawn.</summary>
        public float Progress => Mathf.Clamp01(_elapsed / _shiftSeconds);
        public bool IsCombatActive => Current == State.Playing;
        /// <summary>
        /// Dawn has come but aliens are still on the map: no more spawn, and the night is won once they're all dead
        /// (or after <see cref="MopUpSeconds"/>, when the rest crawl back underground).
        /// </summary>
        public bool DawnReached => _elapsed >= _shiftSeconds && (Current == State.Playing || Current == State.Paused);
        /// <summary>The most real seconds the dawn mop-up can last (it was 75 until 2026-11-11).</summary>
        public static float MopUpSeconds { get; set; } = DefaultMopUpSeconds;
        public const float DefaultMopUpSeconds = 30f;
        /// <summary>During the dawn mop-up, the seconds until the aliens left go back underground; 0 otherwise.</summary>
        public float MopUpLeft => DawnReached ? Mathf.Max(0f, _shiftSeconds + MopUpSeconds - _elapsed) : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetMopUp() => MopUpSeconds = DefaultMopUpSeconds;
        public bool MarinesCanAct => Current == State.Playing || Current == State.Intro;
        public bool IsOver => Current == State.Won || Current == State.Lost;
        public string LoseReason { get; private set; }
        public GameInput Input => _input;

        public string ClockText => Clock(_sunsetMinutes + Mathf.FloorToInt(Progress * _darkMinutes));

        /// <summary>Tonight's sunrise, when the shift ends ("06:09").</summary>
        public string DawnText => Clock(_sunsetMinutes + _darkMinutes);

        /// <summary>Hours of darkness tonight (for the HUD's hour ticks).</summary>
        public float DarkHours => _darkMinutes / 60f;

        static string Clock(int minutes)
        {
            minutes = (minutes % 1440 + 1440) % 1440;
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }

        public event Action<State> StateChanged;

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
        }

        void Start()
        {
            Marine.AnyDied += OnMarineDied;
            if (Shelter.Instance != null)
            {
                Shelter.Instance.Health.Died += _ => Lose("The shelter fell.");
            }
        }

        void OnDestroy()
        {
            Marine.AnyDied -= OnMarineDied;
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
            }
        }

        /// <summary>Starts a night: the clock runs from <paramref name="sunsetMinutes"/> for
        /// <paramref name="darkMinutes"/> game minutes, in <paramref name="realSeconds"/> real seconds.</summary>
        public void Begin(int nightNumber, int sunsetMinutes, int darkMinutes, float realSeconds)
        {
            Prepare(nightNumber, sunsetMinutes, darkMinutes, realSeconds);
            _introLeft = _introSeconds;
            SetState(State.Intro);
        }

        /// <summary>Sets tonight's number and clock without starting it, so the HUD shows them while the night waits
        /// (the night HUD's tour, before <see cref="Begin"/>).</summary>
        public void Prepare(int nightNumber, int sunsetMinutes, int darkMinutes, float realSeconds)
        {
            NightNumber = nightNumber;
            _sunsetMinutes = sunsetMinutes;
            _darkMinutes = Mathf.Max(60, darkMinutes);
            _shiftSeconds = Mathf.Max(10f, realSeconds);
            _elapsed = 0f;
        }

        void Update()
        {
            switch (Current)
            {
                case State.Intro:
                    _introLeft -= Time.deltaTime;
                    if (_introLeft <= 0f)
                    {
                        SetState(State.Playing);
                    }
                    break;

                case State.Playing:
                    // Esc closes the order menu first; the pause menu needs another press. The other co-op player's
                    // Start pauses at once, closing the menu.
                    bool otherPaused = UI.OrderMenu.IsOpen && GameInput.PausePressedExcept(UI.OrderMenu.OpenedBy);
                    if (otherPaused || GameInput.AnyPausePressed && !UI.OrderMenu.IsOpen && UI.OrderMenu.ClosedFrame != Time.frameCount)
                    {
                        UI.OrderMenu.CloseIfOpen();
                        Time.timeScale = 0f;
                        SetState(State.Paused);
                        break;
                    }
                    _elapsed += Time.deltaTime;
                    // At dawn nothing new comes; the night ends once the last alien is dead.
                    if (_elapsed >= _shiftSeconds && (Aliens.AlienSpawner.TotalAlive + Aliens.AbductionManager.CarriersAlive == 0 || _elapsed >= _shiftSeconds + MopUpSeconds))
                    {
                        SetState(State.Won);
                    }
                    break;

                case State.Paused:
                    // The pause menu (ShiftDirector) resumes the night.
                    break;
            }
        }

        /// <summary>Back to the night from the pause menu.</summary>
        public void Resume()
        {
            if (Current == State.Paused)
            {
                Time.timeScale = 1f;
                SetState(State.Playing);
            }
        }

        void OnMarineDied(Marine _)
        {
            if (Marine.Alive.Count == 0)
            {
                Lose("Your squad is gone.");
            }
        }

        void Lose(string reason)
        {
            if (Current == State.Idle || IsOver)
            {
                return;
            }
            LoseReason = reason;
            Time.timeScale = 1f;
            SetState(State.Lost);
        }

        void SetState(State state)
        {
            Current = state;
            StateChanged?.Invoke(state);
        }
    }
}
