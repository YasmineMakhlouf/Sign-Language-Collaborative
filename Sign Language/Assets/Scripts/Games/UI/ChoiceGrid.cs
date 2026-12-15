using System;
using System.Collections.Generic;
using UnityEngine;

namespace SawtakBeidak.Games
{
    public class ChoiceGrid : MonoBehaviour
    {
        [SerializeField] private ChoiceButtonView[] buttons = new ChoiceButtonView[4];

        public event Action<int> Chosen;
        public int Capacity => buttons != null ? buttons.Length : 0;
        private bool locked;

        private void Awake()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i].GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() =>
                {
                    if (locked) return;
                    locked = true;
                    Chosen?.Invoke(index);
                });
            }
        }

        public void Show(IList<string> options)
        {
            locked = false;
            for (int i = 0; i < buttons.Length; i++)
            {
                bool used = i < options.Count;
                buttons[i].gameObject.SetActive(used);
                if (!used) continue;
                buttons[i].SetText(options[i]);
                buttons[i].SetState(ChoiceButtonView.State.Normal);
                buttons[i].GetComponent<UnityEngine.UI.Button>().interactable = true;
            }
        }

        public void Reveal(int chosen, int correct)
        {
            locked = true;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i].gameObject.activeSelf) continue;
                buttons[i].GetComponent<UnityEngine.UI.Button>().interactable = false;
                buttons[i].SetState(i == correct ? ChoiceButtonView.State.Correct
                    : i == chosen ? ChoiceButtonView.State.Wrong : ChoiceButtonView.State.Dimmed);
            }
        }

        public void Lock() => locked = true;
    }
}
