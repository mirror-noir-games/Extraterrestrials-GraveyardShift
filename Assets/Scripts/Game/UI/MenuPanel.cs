using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace GraveyardShift.UI
{
    /// <summary>
    /// A centred panel with a title, some text and up to three buttons: the title screen, morning reports, game over.
    /// Works with mouse and gamepad (the first button is selected).
    /// </summary>
    public class MenuPanel : MonoBehaviour
    {
        [SerializeField] GameObject _root;
        [SerializeField] Text _title;
        [SerializeField] Text _body;
        [SerializeField] Button[] _buttons;

        public bool IsOpen => _root.activeSelf;

        public void Show(string title, string body, params (string label, Action action)[] options)
        {
            _root.SetActive(true);
            _title.text = title;
            _body.text = body;
            for (int i = 0; i < _buttons.Length; i++)
            {
                var button = _buttons[i];
                bool used = i < options.Length;
                button.gameObject.SetActive(used);
                button.onClick.RemoveAllListeners();
                if (used)
                {
                    var action = options[i].action;
                    button.GetComponentInChildren<Text>().text = options[i].label;
                    button.onClick.AddListener(() =>
            {
                Sound.GameAudio.PlayUi(Sound.GameAudio.Library?.uiConfirm);
                action();
            });
                }
            }
            EventSystem.current?.SetSelectedGameObject(_buttons[0].gameObject);
        }

        public void Hide() => _root.SetActive(false);
    }
}
