using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GraveyardShift
{
    /// <summary>
    /// The player's own key and button bindings: overrides on the GameControls actions, kept as JSON in PlayerPrefs
    /// and applied to every player's copy of the actions (<see cref="GameInput"/>). Rebound on the Key bindings screen
    /// (Settings). Movement, aiming, pause and the menu keys stay fixed.
    /// </summary>
    public static class InputBindings
    {
        const string Key = "GraveyardShift.Settings.Bindings";
        public const string KeyboardGroup = "Keyboard&Mouse";
        public const string GamepadGroup = "Gamepad";

        /// <summary>The Player actions that can be rebound, with the names shown for them, in screen order.</summary>
        public static readonly (string action, string label)[] Rebindable =
        {
            ("Fire", "Fire"),
            ("Special", "Special (upgrade II)"),
            ("Reload", "Reload"),
            ("SwapWeapon", "Swap weapon"),
            ("Dodge", "Dive roll"),
            ("Shove", "Shove"),
            ("Flare", "Throw flare"),
            ("SwitchNext", "Switch marine"),
            ("SwitchPrevious", "Previous marine"),
            ("SelectMarine1", "Marine 1"),
            ("SelectMarine2", "Marine 2"),
            ("SelectMarine3", "Marine 3"),
            ("Orders", "Squad orders"),
            ("ToggleAimHelper", "Aim helper"),
        };

        /// <summary>Raised when the bindings change, so every player's actions pick them up.</summary>
        public static event Action Changed;

        /// <summary>Puts the stored overrides on a copy of the actions (clearing any others).</summary>
        public static void Apply(InputActionAsset actions)
        {
            actions.RemoveAllBindingOverrides();
            string json = PlayerPrefs.GetString(Key, "");
            if (json.Length > 0)
            {
                try
                {
                    actions.LoadBindingOverridesFromJson(json);
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"Couldn't load the key bindings, using the defaults: {e.Message}");
                }
            }
        }

        /// <summary>Stores the overrides of these actions as everyone's bindings.</summary>
        public static void Save(InputActionAsset actions)
        {
            PlayerPrefs.SetString(Key, actions.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>Back to the default bindings.</summary>
        public static void ResetAll()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        /// <summary>The first plain (not composite) binding of an action in a control scheme, or -1.</summary>
        public static int BindingIndex(InputAction action, string group)
        {
            var bindings = action.bindings;
            for (int i = 0; i < bindings.Count; i++)
            {
                var b = bindings[i];
                if (!b.isComposite && !b.isPartOfComposite && b.groups != null && b.groups.Contains(group))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>How a binding reads on screen ("F", "LEFT CLICK", "RT"), or "" if the action has none in that scheme.</summary>
        public static string Display(InputAction action, string group)
        {
            int index = BindingIndex(action, group);
            if (index < 0)
            {
                return "";
            }
            string text = action.GetBindingDisplayString(index, InputBinding.DisplayStringOptions.DontIncludeInteractions);
            return Pretty(text, action.bindings[index].effectivePath);
        }

        /// <summary>Xbox names for the face buttons and triggers, plain words for the mouse.</summary>
        static string Pretty(string text, string path)
        {
            switch (path)
            {
                case "<Gamepad>/buttonSouth": return "A";
                case "<Gamepad>/buttonEast": return "B";
                case "<Gamepad>/buttonWest": return "X";
                case "<Gamepad>/buttonNorth": return "Y";
                case "<Gamepad>/leftTrigger": return "LT";
                case "<Gamepad>/rightTrigger": return "RT";
                case "<Gamepad>/leftShoulder": return "LB";
                case "<Gamepad>/rightShoulder": return "RB";
                case "<Gamepad>/leftStickPress": return "L3";
                case "<Gamepad>/rightStickPress": return "R3";
                case "<Gamepad>/select": return "View";
                case "<Gamepad>/start": return "Start";
                case "<Mouse>/leftButton": return "Left click";
                case "<Mouse>/rightButton": return "Right click";
                case "<Mouse>/middleButton": return "Middle click";
            }
            if (path != null && path.StartsWith("<Gamepad>/dpad/"))
            {
                return "D-pad " + path.Substring("<Gamepad>/dpad/".Length);
            }
            if (string.IsNullOrWhiteSpace(text) && path != null)
            {
                // Keys whose display name is blank (Space): the name from the path.
                string key = path.Substring(path.LastIndexOf('/') + 1);
                return key.Length > 0 ? char.ToUpperInvariant(key[0]) + key.Substring(1) : path;
            }
            return text;
        }
    }
}
