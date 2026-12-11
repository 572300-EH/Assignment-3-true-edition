using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace TextStudio.Editor
{
    /// <summary>Coalesces preview invalidation and advances animation only while the specimen is visible.</summary>
    internal sealed class TextStudioStylePreviewController
    {
        double _lastTime;
        ulong _revision;
        bool _dirty = true;
        bool _wasVisible;
        bool _hasRendered;
        internal float Time { get; private set; }
        internal bool IsPaused { get; private set; }
        internal ulong Revision => _revision;

        internal TextStudioStylePreviewController(double now, float initialTime = 0f)
        {
            _lastTime = now;
            Time = Mathf.Max(0f, initialTime);
        }

        internal void Invalidate() => _dirty = true;

        internal void SetPaused(bool paused, double now)
        {
            IsPaused = paused;
            _lastTime = now;
        }

        internal bool Tick(double now, bool visible, bool continuous, ulong revision, Action<float> render)
        {
            double elapsed = Math.Max(0, now - _lastTime);
            _lastTime = now;
            if (!visible)
            {
                _wasVisible = false;
                return false;
            }

            if (_wasVisible && !IsPaused)
                Time += (float)elapsed;
            _wasVisible = true;
            if (!_dirty && _hasRendered && _revision == revision && (IsPaused || !continuous))
                return false;

            render(Time);
            _revision = revision;
            _dirty = false;
            _hasRendered = true;
            return true;
        }

        internal static bool IsVisible(VisualElement element)
        {
            if (element?.panel == null)
                return false;
            Rect bounds = element.worldBound;
            if (bounds.width <= 0 || bounds.height <= 0 || !bounds.Overlaps(element.panel.visualTree.worldBound))
                return false;
            for (VisualElement current = element; current != null; current = current.parent)
            {
                if (current.resolvedStyle.display == DisplayStyle.None || current.resolvedStyle.visibility == Visibility.Hidden)
                    return false;
                if (current is ScrollView scroll && !bounds.Overlaps(scroll.contentViewport.worldBound))
                    return false;
            }
            return true;
        }
    }
}
