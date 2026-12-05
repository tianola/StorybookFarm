using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StorybookFarm.Client
{
    public sealed class ModalNavigation
    {
        private readonly List<Selectable> candidates = new List<Selectable>();
        private readonly List<Selectable> controls = new List<Selectable>();
        private Transform owner;

        public void Update(Transform panel, EventSystem events, bool takeFocus)
        {
            if (events == null) return;
            var selected = events.currentSelectedGameObject;
            if (panel == null)
            {
                if (owner != null && selected != null && selected.transform.IsChildOf(owner))
                    events.SetSelectedGameObject(null);
                owner = null;
                return;
            }
            owner = panel;
            candidates.Clear(); controls.Clear();
            panel.GetComponentsInChildren(false, candidates);
            foreach (var control in candidates)
            {
                if (control.GetComponent<ControlFocus>() == null)
                    control.gameObject.AddComponent<ControlFocus>();
                if (control.IsActive() && control.IsInteractable()) controls.Add(control);
            }
            for (int i = 0; i < controls.Count; i++)
            {
                var previous = controls[(i + controls.Count - 1) % controls.Count];
                var next = controls[(i + 1) % controls.Count];
                controls[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = previous, selectOnLeft = previous,
                    selectOnDown = next, selectOnRight = next
                };
            }
            if (!takeFocus) return;
            foreach (var control in controls)
                if (control.gameObject == selected) return;
            events.SetSelectedGameObject(controls.Count > 0 ? controls[0].gameObject : null);
        }
    }
}
