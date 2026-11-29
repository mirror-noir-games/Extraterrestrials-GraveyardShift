using System;
using System.Collections;
using System.Collections.Generic;
using GraveyardShift.Marines;
using GraveyardShift.UI;
using GraveyardShift.World;
using UnityEngine;

namespace GraveyardShift.Campaign
{
    /// <summary>
    /// The first-time tours (<see cref="GuidedTour"/>, when they show: <see cref="Tours"/>): the day shift's, walking
    /// through the status bar, the shelter and generator, the three pages and the commands; and the night HUD's, with the
    /// night held before its opening until the player is done. Both can be replayed from the pause menu.
    /// </summary>
    public partial class ShiftDirector
    {
        /// <summary>The frame a tour closed on: the Esc / Start that skipped it must not also open the pause menu.</summary>
        int _tourClosedFrame = -1;

        bool TourOpen => GuidedTour.Current != null || _tourClosedFrame == Time.frameCount;

        // ---------- Day ----------

        /// <summary>The day shift's tour, the first time a player sees it.</summary>
        void MaybeDayTour()
        {
            if (_day.IsOpen && Tours.ShouldShow(Tours.Kind.Day))
            {
                RunDayTour(null);
            }
        }

        void RunDayTour(Action then)
        {
            var group = _day.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = _day.gameObject.AddComponent<CanvasGroup>();
            }
            group.interactable = false;
            group.blocksRaycasts = false;
            var page = _page;
            GuidedTour.Run(DayTourSteps(), _night.Input, _panelArt, _buttonArt, () =>
            {
                Tours.MarkSeen(Tours.Kind.Day);
                _tourClosedFrame = Time.frameCount;
                group.interactable = true;
                group.blocksRaycasts = true;
                _page = page;
                _day.ForgetSelection(); // back on START, as when the day opens
                RefreshDay();
                then?.Invoke();
            });
        }

        /// <summary>Shows a day page for a tour step, with the map highlight the step is about (none for null).</summary>
        void TourPage(DayPage page, DayScreen.Focus[] focus)
        {
            if (_page != page)
            {
                _page = page;
                RefreshDay();
            }
            MapView.SetFocus(focus ?? Array.Empty<DayScreen.Focus>());
        }

        DayScreen.Focus[] ShelterAndGenerator()
        {
            var focus = new List<DayScreen.Focus>();
            if (Shelter.Instance != null)
            {
                focus.Add(new DayScreen.Focus(DayMapView.BoundsOf(Shelter.Instance.transform), ""));
            }
            if (Generator.Instance != null)
            {
                focus.Add(new DayScreen.Focus(DayMapView.BoundsOf(Generator.Instance.transform), ""));
            }
            return focus.ToArray();
        }

        Bounds? FirstTurretSpot => _buildSpots.Length > 0 ? new Bounds(_buildSpots[0].transform.position, new Vector3(3f, 3f, 0f)) : null;

        List<GuidedTour.Step> DayTourSteps()
        {
            var s = State;
            return new List<GuidedTour.Step>
            {
                new()
                {
                    title = "THE DAY SHIFT",
                    body = $"Sunset is at {Sunset(s.night)}. Until then the colony is yours to get ready: repair it, look after the squad and spend your money.",
                    enter = () => TourPage(DayPage.Colony, null),
                },
                new()
                {
                    title = "YOUR SITUATION",
                    body = "Day, money, ammo, colonists and how tired you are. On the right: how dark and long tonight is, and the weather.",
                    target = f => GuidedTour.Around(f, _day.BarArea),
                    enter = () => TourPage(DayPage.Colony, null),
                },
                new()
                {
                    title = "DEFEND THESE TWO",
                    body = "The aliens go for the SHELTER, where the colonists hide, and the GENERATOR. Lose the shelter and the night is lost; lose the generator and the lights and turrets go out.",
                    target = f =>
                    {
                        var focus = ShelterAndGenerator();
                        if (focus.Length == 0)
                        {
                            return GuidedTour.Around(f, MapView.Frame);
                        }
                        var all = focus[0].bounds;
                        foreach (var b in focus)
                        {
                            all.Encapsulate(b.bounds);
                        }
                        all.Expand(new Vector3(16f, 12f, 0f));
                        return GuidedTour.Around(f, _camera, all);
                    },
                    enter = () => TourPage(DayPage.Colony, ShelterAndGenerator()),
                },
                new()
                {
                    title = "THREE PAGES",
                    body = "COLONY, SQUAD and ARMORY. Switch pages with {TabPrevious} and {TabNext}.",
                    target = f => GuidedTour.Around(f, _day.TabArea),
                    enter = () => TourPage(DayPage.Colony, null),
                },
                new()
                {
                    title = "COLONY",
                    body = "Repair, upgrade and build turrets. The row you pick shows on the map what it changes, like this turret spot.",
                    target = f => GuidedTour.Around(f, _day.ListArea),
                    mark = f => FirstTurretSpot is Bounds b ? GuidedTour.Around(f, _camera, b) : null,
                    enter = () => TourPage(DayPage.Colony, FirstTurretSpot is Bounds b
                        ? new[] { new DayScreen.Focus(b, _buildSpots[0].DisplayName.ToUpperInvariant()) } : null),
                },
                new()
                {
                    title = "SQUAD",
                    body = "Where each marine stands guard tonight and what they carry. Heal them, buy coffee and stims, hire when someone falls.",
                    target = f => GuidedTour.Around(f, _day.ListArea),
                    enter = () => TourPage(DayPage.Squad, null),
                },
                new()
                {
                    title = "ARMORY",
                    body = "Ammo is shared by the whole squad. Flares light up the dark. New weapons come in with the supply drops, day by day.",
                    target = f => GuidedTour.Around(f, _day.ListArea),
                    enter = () => TourPage(DayPage.Armory, null),
                },
                new()
                {
                    title = "WHEN YOU ARE READY",
                    body = "START NIGHT SHIFT. Too tired? Rest tonight: the squad plays the night without you, a little worse.",
                    target = f => GuidedTour.Around(f, _day.CommandArea),
                    enter = () => TourPage(DayPage.Colony, null),
                },
            };
        }

        // ---------- Night ----------

        /// <summary>Tonight shows the night HUD's tour first (in split-screen co-op too, with its own steps).</summary>
        bool NightTourTonight => Tours.ShouldShow(CoopPlayers.IsCoop ? Tours.Kind.CoopNight : Tours.Kind.Night);

        /// <summary>Holds the night until the dusk transition is over and the tour is done, then begins it.</summary>
        IEnumerator NightTourThenBegin(Action begin)
        {
            while (_transitions > 0)
            {
                yield return null;
            }
            Time.timeScale = 0f;
            RunNightTour(() =>
            {
                Time.timeScale = 1f;
                begin();
            });
        }

        void RunNightTour(Action then)
        {
            var hud = _nightHud.GetComponent<NightHud>();
            bool coop = CoopPlayers.IsCoop;
            // Before the night starts the screen isn't split yet: split it now, so the tour shows each player's half.
            World.SplitScreen.DuringTour = coop;
            var tour = GuidedTour.Run(coop ? CoopNightTourSteps(hud) : NightTourSteps(hud), _night.Input, _panelArt, _buttonArt, () =>
            {
                World.SplitScreen.DuringTour = false;
                // The co-op tour covers the single-player one too; seen solo, the co-op one still shows the first co-op night.
                Tours.MarkSeen(Tours.Kind.Night);
                if (coop)
                {
                    Tours.MarkSeen(Tours.Kind.CoopNight);
                }
                _tourClosedFrame = Time.frameCount;
                then?.Invoke();
            });
            tour.LastLabel = _night.Current == NightController.State.Idle ? "TO DAWN" : "GOT IT";
        }

        /// <summary>
        /// The rect covering a part of the world in one half of the split screen (0 = player 1's, on the left), in
        /// <paramref name="frame"/>'s local space.
        /// </summary>
        static Rect? AroundInHalf(RectTransform frame, Camera camera, Marine marine, int half)
        {
            if (camera == null || marine == null)
            {
                return null;
            }
            var size = frame.rect.size;
            var world = new Bounds(marine.transform.position, new Vector3(3f, 3f, 0f));
            Vector2 Map(Vector3 point)
            {
                Vector2 v = camera.WorldToViewportPoint(point);
                return new Vector2((half * 0.5f + v.x * 0.5f - 0.5f) * size.x, (v.y - 0.5f) * size.y);
            }
            Vector2 lo = Map(world.min), hi = Map(world.max);
            return Rect.MinMaxRect(Mathf.Min(lo.x, hi.x), Mathf.Min(lo.y, hi.y), Mathf.Max(lo.x, hi.x), Mathf.Max(lo.y, hi.y));
        }

        /// <summary>
        /// The night tour in split-screen co-op: player 1's part of the HUD is cut out on the left, player 2's outlined
        /// on the right; the colony panel and the top are shared.
        /// </summary>
        List<GuidedTour.Step> CoopNightTourSteps(NightHud hud)
        {
            var steps = NightTourSteps(hud);
            Rect? Of(RectTransform frame, RectTransform part) => hud != null && part != null ? GuidedTour.Around(frame, part) : null;
            steps[1] = new()
            {
                title = "THIS IS YOU",
                body = "Each of you leads one marine: player 1 on the left half, player 2 on the right. The third holds their post on their own and calls for help when they need it.",
                target = f => hud != null ? AroundInHalf(f, hud.TourCamera, hud.TourMarineOf(0), 0) : null,
                mark = f => hud != null ? AroundInHalf(f, World.SplitScreen.Player2Camera, hud.TourMarineOf(1), 1) : null,
            };
            steps[2] = new()
            {
                title = "YOUR SQUAD",
                body = "Your cards sit in your corners, with your health. The other marine's card is in the middle; it flashes HELP! when they're in trouble: switch to them with {SwitchNext}.",
                target = f => hud != null ? Of(f, hud.TourCardOf(hud.TourMarineOf(0))) : null,
                mark = f => hud != null ? Of(f, hud.TourCardOf(hud.TourMarineOf(1))) : null,
            };
            steps[4] = new()
            {
                title = "YOUR WEAPONS",
                body = "Each of you has a weapon panel beside your card: the magazine, the squad's shared ammo and flares. {Reload} reloads, {Flare} throws a flare.",
                target = f => hud != null ? Of(f, hud.TourWeaponOf(0)) : null,
                mark = f => hud != null ? Of(f, hud.TourWeaponOf(1)) : null,
            };
            return steps;
        }

        List<GuidedTour.Step> NightTourSteps(NightHud hud)
        {
            var s = State;
            return new List<GuidedTour.Step>
            {
                new()
                {
                    title = $"NIGHT SHIFT {s.night}",
                    body = $"Hold the colony until dawn ({Sunrise(s.night)}). A quick look at your HUD first; the night waits.",
                },
                new()
                {
                    title = "THIS IS YOU",
                    body = "You lead one marine. The other two hold their posts on their own and call for help when they need it.",
                    target = f => hud != null && hud.TourMarine != null
                        ? GuidedTour.Around(f, hud.TourCamera, new Bounds(hud.TourMarine.transform.position, new Vector3(3f, 3f, 0f)))
                        : null,
                },
                new()
                {
                    title = "YOUR SQUAD",
                    body = "Health and what each marine is doing. A card flashes HELP! when one is in trouble: switch to them with {SwitchNext}.",
                    target = f => hud != null ? GuidedTour.Around(f, hud.TourCards) : null,
                },
                new()
                {
                    title = "COLONY STATUS",
                    body = "The clock runs to dawn. Under it, the shelter and the generator. Keep both standing.",
                    target = f => hud != null ? GuidedTour.Around(f, hud.TourColony) : null,
                },
                new()
                {
                    title = "YOUR WEAPON",
                    body = "Rounds in the magazine, the squad's shared ammo and your flares. {Reload} reloads, {Flare} throws a flare.",
                    target = f => hud != null ? GuidedTour.Around(f, hud.TourWeapon) : null,
                },
                new()
                {
                    title = "WATCH THE TOP",
                    body = "Warnings and radio calls show up here. Arrows at the edge of the screen point to trouble.",
                    target = f =>
                    {
                        var toast = hud != null ? GuidedTour.Around(f, hud.TourToast) : null;
                        if (toast == null)
                        {
                            return null;
                        }
                        // The toast's two lines and the radio subtitle under them.
                        var r = toast.Value;
                        float width = Mathf.Min(r.width, 1100f);
                        return Rect.MinMaxRect(r.center.x - width / 2f, r.yMax - 190f, r.center.x + width / 2f, r.yMax);
                    },
                },
            };
        }
    }
}
