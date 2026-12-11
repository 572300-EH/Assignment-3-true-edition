using UnityEngine;
using UnityEngine.EventSystems;

namespace TextStudio.Examples.Production
{
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class TextStudioTextMagnifierDragHandle : MonoBehaviour,
        IBeginDragHandler,
        IDragHandler,
        IEndDragHandler
    {
        [SerializeField] TextStudioTextMagnifierExample _controller;

        public TextStudioTextMagnifierExample Controller => _controller;

        public void Configure(TextStudioTextMagnifierExample controller)
        {
            _controller = controller;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_controller != null) _controller.BeginPointerDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_controller != null) _controller.ContinuePointerDrag(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_controller != null) _controller.EndPointerDrag(eventData);
        }
    }
}
