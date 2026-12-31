using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace QingXu
{
    internal partial class Board
    {
        readonly DispatcherTimer edgeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        Canvas layer;
        Todo dragTask;
        Border origin, ghost, marker;
        UIElement above, below;
        Point start;
        int slot;
        bool intoFocus, valid;

        void BindDragging()
        {
            layer = Part<Canvas>("DragLayer");
            root.MouseMove += (s,e) => {
                if (dragTask == null) return;
                if (e.LeftButton != MouseButtonState.Pressed) { EndDrag(false); return; }
                Point p = e.GetPosition(root);
                if (ghost == null && (p - start).Length < 5) return;
                if (ghost == null)
                {
                    origin.Opacity = .32;
                    ToolTipService.SetIsEnabled(origin, false);
                    ghost = Frame(Label(dragTask.Title, 15, Ink, true), 12, "White");
                    ghost.BorderBrush = Paint("#6C938A");
                    ghost.BorderThickness = new Thickness(1);
                    ghost.Padding = new Thickness(16,0,16,0);
                    ghost.Width = 262;
                    ghost.Height = 51;
                    ghost.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Opacity = .18 };
                    marker = Frame(null, 2, Accent);
                    marker.Height = 3;
                    layer.Children.Add(marker);
                    layer.Children.Add(ghost);
                    edgeTimer.Start();
                }
                TrackDrag(p, false);
            };
            edgeTimer.Tick += delegate { if (ghost != null) TrackDrag(Mouse.GetPosition(root), true); };
            root.MouseLeftButtonUp += (s,e) => {
                if (dragTask == null) return;
                if (ghost != null) TrackDrag(e.GetPosition(root), false);
                EndDrag(true);
                e.Handled = true;
            };
            root.LostMouseCapture += (s,e) => { if (e.OriginalSource == root) EndDrag(false); };
        }

        void StartDrag(Border row, Todo task, MouseButtonEventArgs e)
        {
            if (!root.CaptureMouse()) return;
            origin = row;
            dragTask = task;
            start = e.GetPosition(root);
            e.Handled = true;
        }

        void TrackDrag(Point p, bool scroll)
        {
            Canvas.SetLeft(ghost, p.X - 115);
            Canvas.SetTop(ghost, p.Y + 10);
            intoFocus = p.X >= focusScroll.TranslatePoint(new Point(), root).X - focusScroll.Margin.Left;
            var viewer = intoFocus ? focusScroll : laterScroll;
            Panel panel = intoFocus ? (Panel)focusList : later;
            var top = viewer.TranslatePoint(new Point(), root);
            double bottom = top.Y + viewer.ActualHeight;
            double minY = intoFocus ? current.TranslatePoint(new Point(), root).Y - 12 : top.Y - 30;
            valid = p.X >= 0 && p.X < root.Width && p.Y > minY && p.Y <= bottom + 24;
            marker.Visibility = valid ? Visibility.Visible : Visibility.Hidden;
            if (!valid)
            {
                Shift(ref above, null, 0);
                Shift(ref below, null, 0);
                return;
            }
            if (scroll)
            {
                if (p.Y < top.Y + 28) viewer.ScrollToVerticalOffset(viewer.VerticalOffset - 9);
                if (p.Y > bottom - 28) viewer.ScrollToVerticalOffset(viewer.VerticalOffset + 9);
            }
            double height = intoFocus ? FocusHeight : LaterHeight;
            int length = intoFocus ? Math.Max(0, focusCount - 1) : queue.Count;
            var pos = panel.TranslatePoint(new Point(), root);
            int index = Math.Max(0, Math.Min(length, (int)Math.Floor((p.Y - pos.Y) / height + .5)));
            bool atTop = intoFocus && (focusCount == 0 || p.Y < top.Y - 28) &&
                (active.Count == 0 || !active[0].InProgress || dragTask.InProgress);
            slot = intoFocus ? (atTop ? 0 : index + 1) : index;
            if (intoFocus && !atTop)
            {
                Shift(ref above, index > 0 ? panel.Children[index - 1] : null, -4);
                Shift(ref below, index < length ? panel.Children[index] : null, 4);
            }
            else
            {
                Shift(ref above, atTop ? null : QueueRow(index - 1), -4);
                Shift(ref below, atTop ? null : QueueRow(index), 4);
            }
            marker.Width = panel.ActualWidth - 16;
            Canvas.SetLeft(marker, pos.X + 8);
            Canvas.SetTop(marker, atTop ? minY + 9 : Math.Max(top.Y, Math.Min(bottom - 3, pos.Y + index * height - 1)));
        }

        static void Shift(ref UIElement current, UIElement next, double offset)
        {
            if (current == next) return;
            if (current != null) current.RenderTransform = Transform.Identity;
            current = next;
            if (current == null) return;
            var motion = new TranslateTransform();
            current.RenderTransform = motion;
            motion.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, offset, TimeSpan.FromMilliseconds(90)));
        }

        void EndDrag(bool apply)
        {
            if (dragTask == null) return;
            var item = dragTask;
            bool click = ghost == null;
            dragTask = null;
            Shift(ref above, null, 0);
            Shift(ref below, null, 0);
            origin.Opacity = 1;
            ToolTipService.SetIsEnabled(origin, true);
            ghost = origin = marker = null;
            edgeTimer.Stop();
            layer.Children.Clear();
            root.ReleaseMouseCapture();
            if (!apply) return;
            if (click) Edit(item, false);
            else if (valid) {
                if (!intoFocus && (filter != View.Later || searchBox.Text != ""))
                {
                    int target = slot < queue.Count ? active.IndexOf(queue[slot]) : active.Count;
                    intoFocus = target < focusCount;
                    slot = intoFocus ? target : target - focusCount;
                }
                book.Move(item, active, intoFocus, slot);
                Commit();
            }
        }
    }
}
