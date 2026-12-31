using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

namespace QingXu
{
    internal partial class Board
    {
        readonly Dictionary<Todo,Window> notes = new Dictionary<Todo,Window>();
        Window dragSource, movingNote;
        Window returningPage;
        LiftedPage lifted;
        Canvas underneath;
        Todo movingTask;
        Point pressPoint, originalPosition, pageGrip;
        bool clickTitle;
        bool? cornerRight;

        void PostNote(Todo task, Point position)
        {
            if (task.Completed.HasValue) return;
            task.Note = new NotePosition { Left = position.X, Top = position.Y };
            task.InProgress = true;
            task.Deferred = false;
            Commit();
            if (IsVisible && !dirty) Notice(L("已贴到桌面，隐藏轻序后可见", "Posted. Hide QingXu to see the note."));
        }

        void PutBack(Todo task)
        {
            task.Note = null;
            task.InProgress = false;
            Commit();
        }

        Point FreeSpot()
        {
            var occupied = active.Where(t => t.Note != null)
                .Select(t => new Point(t.Note.Left, t.Note.Top)).ToList();
            return FreeSpot(occupied);
        }

        Point FreeSpot(List<Point> positions)
        {
            var area = SystemParameters.WorkArea;
            var pad = NotebookPosition();
            for (double y = area.Top + 30; y + 260 <= area.Bottom; y += 260)
            {
                for (double x = area.Left; x + 320 <= area.Right; x += 306)
                {
                    if (Math.Abs(x - pad.X) < 292 && Math.Abs(y - pad.Y) < 268) continue;
                    if (!positions.Any(n => Math.Abs(n.X - x) < 292 && Math.Abs(n.Y - y) < 236))
                        return new Point(x, y);
                }
            }
            double side = pad.X < area.Left + (area.Width - 336) / 2 ? area.Right - 336 : area.Left;
            return KeepOnScreen(new Point(side, area.Top + 28 * (positions.Count % 8)));
        }

        bool CoversNotebook(Point position)
        {
            var pad = NotebookPosition();
            return Math.Abs(position.X - pad.X) < 184 && Math.Abs(position.Y - pad.Y - 24) < 156;
        }

        // Screen working areas are in pixels. WPF uses logical coordinates.
        Point KeepOnScreen(Point desired, double bottomInset = 260)
        {
            var transform = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
            var center = transform.Transform(desired + new Vector(168,141));
            var area = Forms.Screen.FromPoint(new System.Drawing.Point((int)center.X, (int)center.Y)).WorkingArea;
            transform.Invert();
            var min = transform.Transform(new Point(area.Left, area.Top));
            var max = transform.Transform(new Point(area.Right, area.Bottom));
            return new Point(Math.Max(min.X - 16, Math.Min(desired.X, max.X - 320)),
                             Math.Max(min.Y - 6, Math.Min(desired.Y, max.Y - bottomInset)));
        }

        Window MakeNote(Todo task, Point position)
        {
            if (sticky == null) sticky = Bitmap("Sticky.png");
            var paperGrid = new Grid { Background = new ImageBrush(sticky) };
            var window = PaperWindow(paperGrid, L("轻序 · 桌面便签", "QingXu · Desktop note"), 282);
            EnableFileDrop(window, paths => Attach(window, task, paths));
            paperGrid.MouseLeftButtonDown += (s,e) => BeginNoteDrag(window, task, e);
            var content = new Canvas { Background = Brushes.Transparent, Margin = new Thickness(24,28,24,32) };
            WritePage(content, task, window);
            paperGrid.Children.Add(content);
            StylePaper(window, content);
            MouseEventHandler hover = delegate {
                if (paperGrid.Background != null && book.TransparentNotes) StylePaper(window, content);
            };
            window.MouseEnter += hover;
            window.MouseLeave += hover;
            window.Left = position.X;
            window.Top = position.Y;
            window.Closed += delegate {
                Window posted;
                if (notes.TryGetValue(task, out posted) && posted == window) notes.Remove(task);
            };
            return window;
        }

        void RefreshNotes()
        {
            if (quitting || !IsLoaded) return;
            bool show = !IsVisible || WindowState == WindowState.Minimized;
            foreach (var pair in notes.ToArray())
            {
                var task = pair.Key;
                var window = pair.Value;
                if (show && task.Note != null && active.Contains(task)) continue;
                notes.Remove(task);
                if (show && task.Completed.HasValue && SystemParameters.ClientAreaAnimation)
                {
                    var host = (Grid)window.Content;
                    var leaf = (Canvas)host.Children[0];
                    if (paper == null) paper = Bitmap("Leaf.png");
                    leaf.Background = new ImageBrush(paper);
                    host.Background = null;
                    TearOff(host, leaf, true, window.Close);
                    host.Children.Remove(leaf);
                }
                else window.Close();
            }
            if (!show) return;
            var locations = active.Where(t => t.Note != null).ToDictionary(t => t,
                t => KeepOnScreen(new Point(t.Note.Left, t.Note.Top)));
            var occupied = locations.Values.ToList();
            foreach (var pair in locations)
            {
                var task = pair.Key;
                var position = pair.Value;
                if (CoversNotebook(position))
                {
                    position = FreeSpot(occupied);
                    occupied.Add(position);
                }
                Window window;
                if (notes.TryGetValue(task, out window))
                {
                    if (window == movingNote) continue;
                    window.Left = position.X;
                    window.Top = position.Y;
                    var host = (Grid)window.Content;
                    var content = (Canvas)host.Children[0];
                    content.Children.Clear();
                    WritePage(content, task, window);
                    StylePaper(window, content);
                }
                else
                {
                    window = MakeNote(task, position);
                    notes.Add(task, window);
                    window.Show();
                }
            }
        }

        void BeginNoteDrag(Window source, Todo task, MouseButtonEventArgs e, bool? rightCorner = null)
        {
            if (dragSource != null || !source.CaptureMouse()) return;
            if (source == mini) StopPageMotion();
            dragSource = source;
            pressPoint = MousePosition(source);
            if (source == mini && task != null) pageGrip = e.GetPosition(page);
            movingTask = task;
            originalPosition = new Point(source.Left, source.Top);
            clickTitle = e.OriginalSource is TextBlock;
            cornerRight = rightCorner;
            source.MouseMove += MoveNote;
            source.MouseLeftButtonUp += DropNote;
            source.LostMouseCapture += CancelNote;
            source.PreviewKeyDown += CancelOnEscape;
            source.Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        static Point MousePosition(Window source)
        {
            Point pixels = source.PointToScreen(Mouse.GetPosition(source));
            return PresentationSource.FromVisual(source).CompositionTarget.TransformFromDevice.Transform(pixels);
        }

        void MoveNote(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) { EndNoteDrag(false); return; }
            TrackNote(MousePosition(dragSource));
        }

        void TrackNote(Point pointer)
        {
            Vector offset = pointer - pressPoint;
            if (movingNote == null && offset.Length < 6)
            {
                // Even a small pull cancels the corner's click-to-post shortcut.
                if (offset.LengthSquared > 0) cornerRight = null;
                return;
            }
            Point position = originalPosition + offset;
            // The binding belongs to the whole notebook, including its blank page.
            if (movingTask == null)
            {
                movingNote = dragSource;
                movingNote.Left = position.X;
                movingNote.Top = position.Y;
                return;
            }
            if (dragSource == mini)
            {
                if (lifted == null) LiftPage();
                lifted.Pull(offset);
                if (lifted.Detached)
                {
                    movingNote.Left = position.X + page.Margin.Left - lifted.Border;
                    movingNote.Top = position.Y + page.Margin.Top - lifted.Border;
                }
                if (!movingNote.IsVisible) movingNote.Show();
                return;
            }
            if (movingNote == null)
            {
                movingNote = dragSource;
                var content = (Grid)movingNote.Content;
                content.RenderTransformOrigin = new Point(.5,.5);
                content.RenderTransform = new RotateTransform(-3);
                content.Opacity = .93;
            }
            movingNote.Left = position.X;
            movingNote.Top = position.Y;
        }

        void LiftPage()
        {
            var remaining = active.Where(t => t.Note == null && t != movingTask).ToList();
            int index = Math.Max(0, Math.Min(pageIndex, remaining.Count - 1));
            underneath = NotebookPage(remaining.ElementAtOrDefault(index), index, remaining.Count);
            underneath.IsHitTestVisible = false;
            notebook.Children.Insert(0, underneath);

            SetCurl(false);
            lifted = new LiftedPage(page, pageGrip);
            var surface = new Grid();
            surface.Children.Add(lifted);
            movingNote = PaperWindow(surface, L("轻序 · 撕下便签", "QingXu · Tear off note"), lifted.Height);
            movingNote.Width = lifted.Width;
            movingNote.Left = mini.Left + page.Margin.Left - lifted.Border;
            movingNote.Top = mini.Top + page.Margin.Top - lifted.Border;
            movingNote.IsHitTestVisible = false;
            page.Opacity = 0;
        }

        void ReleasePage(Window overlay, Todo task, bool drop)
        {
            var leaf = lifted;
            lifted = null;
            if (drop && !leaf.Detached && SystemParameters.ClientAreaAnimation)
            {
                returningPage = overlay;
                overlay.Closed += delegate {
                    if (returningPage != overlay) return;
                    returningPage = null;
                    RestorePage();
                };
                leaf.SpringBack(overlay);
                return;
            }
            overlay.Close();
            RestorePage();
            if (!drop || !leaf.Detached) return;
            var position = KeepOnScreen(originalPosition + leaf.Offset + new Vector(0,24));
            // The pointer already tore this page. Skip the automatic corner tear.
            pageTask = null;
            PostNote(task, CoversNotebook(position) ? FreeSpot() : position);
        }

        void RestorePage()
        {
            notebook.Children.Remove(underneath);
            underneath = null;
            page.Opacity = 1;
        }

        void CancelNote(object sender, MouseEventArgs e) { EndNoteDrag(false); }
        void CancelOnEscape(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; EndNoteDrag(false); }
        }

        void DropNote(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            TrackNote(MousePosition(dragSource));
            EndNoteDrag(true);
        }

        void EndNoteDrag(bool drop)
        {
            if (dragSource == null) return;
            var source = dragSource;
            var moving = movingNote;
            var task = movingTask;
            dragSource = movingNote = null;
            movingTask = null;
            source.MouseMove -= MoveNote;
            source.MouseLeftButtonUp -= DropNote;
            source.LostMouseCapture -= CancelNote;
            source.PreviewKeyDown -= CancelOnEscape;
            source.Cursor = null;
            source.ReleaseMouseCapture();
            if (task == null)
            {
                if (moving == null) return;
                if (drop)
                {
                    var pad = KeepOnScreen(new Point(source.Left, source.Top), 290);
                    book.NotebookPosition = new NotePosition { Left = pad.X, Top = pad.Y };
                    Save();
                }
                PositionCards();
                if (drop) RefreshNotes();
                return;
            }
            if (lifted != null)
            {
                ReleasePage(moving, task, drop);
                return;
            }
            if (moving == null)
            {
                if (drop && cornerRight.HasValue) PostFromCorner(task, cornerRight.Value);
                else if (drop && clickTitle) Reveal();
                return;
            }
            var position = new Point(moving.Left, moving.Top);
            var content = (Grid)moving.Content;
            content.RenderTransform = Transform.Identity;
            content.Opacity = 1;
            if (!drop)
            {
                moving.Left = originalPosition.X;
                moving.Top = originalPosition.Y;
                return;
            }
            position = KeepOnScreen(position);
            PostNote(task, CoversNotebook(position) ? FreeSpot() : position);
            if (SystemParameters.ClientAreaAnimation)
            {
                var settle = new RotateTransform();
                content.RenderTransform = settle;
                settle.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(-3, 0, TimeSpan.FromMilliseconds(150)));
            }
        }
    }
}
