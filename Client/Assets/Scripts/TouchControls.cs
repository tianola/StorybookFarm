using UnityEngine;
using UnityEngine.EventSystems;

namespace StorybookFarm.Client
{
    // UGUI touch pad that owns exactly one pointer through PointerStick: a second finger
    // tapping an action button (or even this pad) can never steal the joystick.
    public sealed class JoystickZone : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public PointerStick Stick { get; set; }
        public RectTransform Handle;
        private RectTransform pad;
        private Canvas canvas;
        private float radius = 110f;

        private void Awake()
        {
            pad = (RectTransform)transform;
            canvas = GetComponentInParent<Canvas>();
            radius = pad.rect.width * .5f;
        }

        public void OnPointerDown(PointerEventData ev)
        {
            if (Stick == null || !Stick.Begin(ev.pointerId)) return;
            OnDrag(ev);
        }

        public void OnDrag(PointerEventData ev)
        {
            if (Stick == null || canvas == null) return;
            Vector2 center = RectTransformUtility.WorldToScreenPoint(null, pad.position);
            Vector2 offset = ev.position - center;
            // Overlay canvas: screen pixels / scaleFactor = canvas units used by the pad rect.
            Stick.Drag(ev.pointerId, offset / (radius * canvas.scaleFactor));
            if (Handle != null)
                Handle.anchoredPosition = Vector2.ClampMagnitude(offset / canvas.scaleFactor, radius * .8f);
        }

        public void OnPointerUp(PointerEventData ev)
        {
            Stick?.End(ev.pointerId);
            if (Handle != null) Handle.anchoredPosition = Vector2.zero;
        }
    }
}
