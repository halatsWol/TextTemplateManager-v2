using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Diagnostics;

namespace TextTemplateManager.Helpers
{
    /// <summary>Scrolls a one-line TextBox that is too narrow for its text: after a short hover the text runs to its
    /// end, waits, jumps back and runs again until the pointer leaves, which puts it back at the start. A press
    /// stops it, so selecting by dragging isn't fought.</summary>
    public static class HoverMarquee
    {
        private const double MinPixelsPerSecond = 60;
        private const double MaxPixelsPerSecond = 110;
        private const double MaxRunSeconds = 5;
        private static readonly TimeSpan StartDelay = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan EndPause = TimeSpan.FromSeconds(1.5);
        private static readonly TimeSpan StartPause = TimeSpan.FromSeconds(1);

        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled", typeof(bool), typeof(HoverMarquee), new PropertyMetadata(false, OnIsEnabledChanged));

        public static bool GetIsEnabled(TextBox box) => (bool)box.GetValue(IsEnabledProperty);
        public static void SetIsEnabled(TextBox box, bool value) => box.SetValue(IsEnabledProperty, value);

        private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
            "State", typeof(Marquee), typeof(HoverMarquee), new PropertyMetadata(null));

        private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBox box || !(bool)e.NewValue || box.GetValue(StateProperty) != null) return;
            box.SetValue(StateProperty, new Marquee(box));
        }

        private sealed class Marquee
        {
            private enum Phase { Waiting, Running, AtEnd, AtStart }

            private readonly TextBox _box;
            private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
            private readonly Stopwatch _clock = new();
            private Phase _phase;
            private double _startOffset;
            private bool _inside, _pressed;

            public Marquee(TextBox box)
            {
                _box = box;
                _timer.Tick += (_, _) => Step();
                box.PointerEntered += (_, _) => { _inside = true; if (!_pressed) Start(); };
                // A drag-select leaves the box while it scrolls the text; resetting then would fight it.
                box.PointerExited += (_, _) => { _inside = false; if (!_pressed) Reset(); };
                box.PointerCanceled += (_, _) => { _inside = _pressed = false; Reset(); };
                // The TextBox handles presses and releases itself.
                box.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => { _pressed = true; _timer.Stop(); }), true);
                box.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, e) => Released(e)), true);
                box.PointerCaptureLost += (_, _) => { if (_pressed) { _pressed = false; if (!_inside) Reset(); } };
                box.Unloaded += (_, _) => { _inside = _pressed = false; _timer.Stop(); };
            }

            private void Released(PointerRoutedEventArgs e)
            {
                var at = e.GetCurrentPoint(_box).Position;
                _inside = at.X >= 0 && at.Y >= 0 && at.X < _box.ActualWidth && at.Y < _box.ActualHeight;
                _pressed = false;
                if (!_inside) Reset();
            }

            private ScrollViewer? Viewer() => FindViewer(_box);

            private void Start()
            {
                Enter(Phase.Waiting);
                _timer.Start();
            }

            private void Reset()
            {
                _timer.Stop();
                Viewer()?.ChangeView(0, null, null, true);
            }

            private void Enter(Phase phase)
            {
                _phase = phase;
                _startOffset = Viewer()?.HorizontalOffset ?? 0;
                _clock.Restart();
            }

            private void Step()
            {
                var viewer = Viewer();
                if (viewer == null || viewer.ScrollableWidth <= 0) { _clock.Restart(); return; }
                var elapsed = _clock.Elapsed;
                switch (_phase)
                {
                    case Phase.Waiting when elapsed >= StartDelay:
                        Enter(Phase.Running);
                        break;
                    case Phase.Running:
                        // Long overflows speed up so a run stays short, but never past reading pace.
                        double speed = Math.Clamp(viewer.ScrollableWidth / MaxRunSeconds, MinPixelsPerSecond, MaxPixelsPerSecond);
                        double offset = Math.Min(_startOffset + elapsed.TotalSeconds * speed, viewer.ScrollableWidth);
                        viewer.ChangeView(offset, null, null, true);
                        if (offset >= viewer.ScrollableWidth) Enter(Phase.AtEnd);
                        break;
                    case Phase.AtEnd when elapsed >= EndPause:
                        viewer.ChangeView(0, null, null, true);
                        Enter(Phase.AtStart);
                        _startOffset = 0;
                        break;
                    case Phase.AtStart when elapsed >= StartPause:
                        Enter(Phase.Running);
                        _startOffset = 0;
                        break;
                }
            }

            private static ScrollViewer? FindViewer(DependencyObject parent)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
                {
                    var child = VisualTreeHelper.GetChild(parent, i);
                    if (child is ScrollViewer viewer) return viewer;
                    if (FindViewer(child) is { } found) return found;
                }
                return null;
            }
        }
    }
}
