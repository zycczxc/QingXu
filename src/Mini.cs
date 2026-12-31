using System;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace QingXu
{
    internal partial class Board
    {
        Window mini;
        Todo pageTask;
        Todo bookmark;
        int pageIndex, wheelDelta;
        TornSheet turning;
        Canvas turnUnderlay;
        Grid notebook;
        Image curl;
        bool postFromLeft;
        Button transparency;
        Canvas page;
        TextBox noteInput;
        string noteDraft = "";
        bool composing;
        BitmapImage binding, paper, sticky;
        const string PenInk = "#20324D";

        Window CornerWindow(string title, UIElement content, Thickness padding)
        {
            var card = Frame(content, 10, "#FFF8D9");
            card.Margin = new Thickness(18);
            card.Padding = padding;
            card.Effect = new DropShadowEffect {
                BlurRadius = 16, Opacity = .2, ShadowDepth = 3, Color = Color.FromRgb(21, 24, 53)
            };
            var window = new Window {
                Width = 362, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None,
                AllowsTransparency = true, ShowActivated = false, ShowInTaskbar = false,
                ResizeMode = ResizeMode.NoResize, Topmost = true, Background = Brushes.Transparent,
                FontFamily = FontFamily, Content = card, Resources = root.Resources, Title = title
            };
            window.SizeChanged += delegate { PositionCards(); };
            return window;
        }

        void WorkAreaChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "WorkArea") {
                PositionCards();
                RefreshNotes();
            }
        }

        Point NotebookPosition()
        {
            var saved = book.NotebookPosition;
            if (saved != null) return KeepOnScreen(new Point(saved.Left, saved.Top), 290);
            var area = SystemParameters.WorkArea;
            return new Point(area.Left, area.Top + 6);
        }

        void PositionCards()
        {
            if (quitting) return;
            var area = SystemParameters.WorkArea;
            if (mini != null && movingNote != mini)
            {
                var position = NotebookPosition();
                mini.Left = position.X;
                mini.Top = position.Y;
            }
            if (popup != null)
            {
                popup.Left = area.Right - popup.Width - 2;
                popup.Top = area.Bottom - popup.ActualHeight;
            }
        }

        Window PaperWindow(Grid content, string title, double height)
        {
            var window = new Window {
                Title = title, Width = 336, Height = height,
                WindowStyle = WindowStyle.None, AllowsTransparency = true,
                ShowActivated = false, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                Topmost = true, Background = Brushes.Transparent, Content = content, Resources = root.Resources
            };
            window.SourceInitialized += delegate { ApplyPaperInput(window); };
            return window;
        }

        const int GWL_EXSTYLE = -20;
        const int WS_EX_TRANSPARENT = 0x20;

        [DllImport("user32.dll")]
        static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        bool ClickThrough { get { return book.TransparentNotes && book.ClickThroughNotes; } }

        void ApplyPaperInput(Window window)
        {
            // AllowsTransparency creates a layered window. Windows can then route
            // mouse input through the entire surface, even to another process.
            var hwnd = new WindowInteropHelper(window).Handle;
            int style = GetWindowLong(hwnd, GWL_EXSTYLE);
            int next = ClickThrough ? style | WS_EX_TRANSPARENT : style & ~WS_EX_TRANSPARENT;
            if (next != style) SetWindowLong(hwnd, GWL_EXSTYLE, next);
            window.AllowDrop = !ClickThrough;
        }

        static readonly DropShadowEffect InkHalo = new DropShadowEffect {
            BlurRadius = 2, ShadowDepth = 0, Color = System.Windows.Media.Colors.White, Opacity = 1
        };

        void ToggleTransparency()
        {
            book.TransparentNotes = !book.TransparentNotes;
            SetPaperShortcuts(mini != null);
            UpdatePaperMode();
        }

        void ToggleClickThrough()
        {
            book.ClickThroughNotes = !book.ClickThroughNotes;
            UpdatePaperMode();
        }

        void UpdatePaperMode()
        {
            Save();
            if (mini != null)
            {
                StopPageMotion();
                ApplyPaperInput(mini);
                UpdateTransparencyButton();
                StylePaper(mini, page);
            }
            foreach (var window in notes.Values)
            {
                ApplyPaperInput(window);
                StylePaper(window, (Canvas)((Grid)window.Content).Children[0]);
            }
        }

        void UpdateTransparencyButton()
        {
            string hint = book.TransparentNotes ? L("恢复纸张背景", "Restore paper") : L("便签透明化", "Transparent notes");
            if (transparencyShortcut.Active) hint += "  " + PaperName(transparencyShortcut);
            transparency.ToolTip = hint;
            System.Windows.Automation.AutomationProperties.SetName(transparency, hint);
            transparency.Background = Paint(book.TransparentNotes ? Accent : "#FFF6CC");
            transparency.Content = new System.Windows.Shapes.Path {
                Data = Geometry.Parse("M8,1 A7,7 0 1 0 8,15 A7,7 0 1 0 8,1 Z M8,1 A7,7 0 0 1 8,15 Z"),
                Fill = book.TransparentNotes ? Brushes.White : Paint(Accent),
                Stroke = book.TransparentNotes ? Brushes.White : Paint(Accent),
                StrokeThickness = 1.4, Width = 16, Height = 16
            };
        }

        void StylePaper(Window host, Canvas leaf)
        {
            bool clear = book.TransparentNotes;
            bool hover = !ClickThrough && (host.IsMouseOver ||
                (host == mini && noteInput != null && noteInput.IsKeyboardFocusWithin));
            double opacity = clear ? (hover ? .22 : .055) : 1;
            if (host == mini)
            {
                notebook.Background.Opacity = clear ? (hover ? .16 : .045) : 1;
                leaf.Background.Opacity = opacity;
                transparency.Opacity = ClickThrough ? 0 : clear && !hover ? .28 : 1;
                curl.Opacity = clear ? .72 : 1;
            }
            else ((Grid)host.Content).Background.Opacity = clear ? (hover ? .38 : .14) : 1;

            // Tint the paper separately so task ink stays legible on a dark desktop.
            leaf.Effect = clear ? InkHalo : null;
            foreach (FrameworkElement item in leaf.Children)
            {
                var button = item as Button;
                var panel = item as StackPanel;
                bool control = button != null || item is System.Windows.Shapes.Path ||
                    (panel != null && panel.Children.OfType<Button>().Any());
                if (control) item.Opacity = clear && !hover ? 0 : 1;
                item.Effect = clear && (button == null || button.Background != Paint(Accent)) ? InkHalo : null;
            }
        }

        void ShowMini()
        {
            if (mini != null || quitting) return;
            if (binding == null) binding = Bitmap("Binding.png");
            if (paper == null) paper = Bitmap("Leaf.png");
            notebook = new Grid { Background = new ImageBrush(binding) };
            var cover = new Grid();
            cover.Children.Add(notebook);
            // Keep the hover artwork out of the page texture used for turns and drags.
            curl = new Image {
                Source = Bitmap("Corner.png"), Width = 44, Height = 44,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(24,0,24,34),
                IsHitTestVisible = false, RenderTransform = new ScaleTransform(0,0)
            };
            cover.Children.Add(curl);
            var handle = new Border {
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(24,9,24,0),
                Height = 43, Background = Brushes.Transparent, Cursor = Cursors.SizeAll,
                ToolTip = L("拖动线圈移动整本便签", "Drag the rings to move the notebook")
            };
            handle.MouseLeftButtonDown += (s,e) => BeginNoteDrag(mini, null, e);
            cover.Children.Add(handle);
            transparency = ActionButton(null, ToggleTransparency);
            transparency.MinWidth = transparency.Width = transparency.Height = 26;
            transparency.Padding = new Thickness(5);
            transparency.VerticalAlignment = VerticalAlignment.Top;
            transparency.HorizontalAlignment = HorizontalAlignment.Right;
            transparency.Margin = new Thickness(0,21,8,0);
            UpdateTransparencyButton();
            cover.Children.Add(transparency);
            mini = PaperWindow(cover, L("轻序 · 便签本", "QingXu · Notebook"), 308);
            EnableFileDrop(mini, paths => Attach(mini, pageTask, paths));
            MouseEventHandler hover = (sender,e) => {
                if (mini == sender && page != null && book.TransparentNotes) StylePaper(mini, page);
            };
            mini.MouseEnter += hover;
            mini.MouseLeave += hover;
            mini.PreviewMouseWheel += WheelPage;
            mini.PreviewKeyDown += PageKey;
            mini.Closing += delegate { if (dragSource == mini) EndNoteDrag(false); };
            mini.Closed += delegate {
                SetPaperShortcuts(false);
                StopPageMotion();
                mini = null;
                notebook = null;
                curl = null;
                transparency = null;
                page = null;
                pageTask = null;
                bookmark = null;
                pageIndex = wheelDelta = 0;
                noteInput = null;
                composing = noteDraft.Length > 0 || draftFiles.Count > 0;
                PositionCards();
            };
            PositionCards();
            RefreshMini();
            mini.Show();
            SetPaperShortcuts(true);
            UpdateTransparencyButton();
        }

        void WheelPage(object sender, MouseWheelEventArgs e)
        {
            if (noteInput != null || dragSource != null || !notebook.IsHitTestVisible) return;
            e.Handled = true;
            if (Math.Sign(wheelDelta) != Math.Sign(e.Delta)) wheelDelta = 0;
            wheelDelta += e.Delta;
            if (Math.Abs(wheelDelta) < Mouse.MouseWheelDeltaForOneLine) return;
            TurnPage(pageIndex - Math.Sign(wheelDelta));
            wheelDelta = 0;
        }

        void PageKey(object sender, KeyEventArgs e)
        {
            if (noteInput != null || dragSource != null || !notebook.IsHitTestVisible ||
                Keyboard.Modifiers != ModifierKeys.None) return;
            switch (e.Key)
            {
                case Key.Left: case Key.PageUp: TurnPage(pageIndex - 1); break;
                case Key.Right: case Key.PageDown: TurnPage(pageIndex + 1); break;
                case Key.Home: TurnPage(0); break;
                case Key.End: TurnPage(active.Count); break;
                default: return;
            }
            e.Handled = true;
        }

        void StopPageMotion()
        {
            if (returningPage != null) returningPage.Close();
            if (turning == null) return;
            turning.BeginAnimation(TornSheet.ProgressProperty, null);
            notebook.Children.Remove(turning);
            if (turnUnderlay != null) notebook.Children.Remove(turnUnderlay);
            turnUnderlay = null;
            turning = null;
            page.Opacity = 1;
        }

        void TurnPage(int index)
        {
            var pages = active.Where(t => t.Note == null).ToList();
            index = Math.Min(pages.Count - 1, Math.Max(0, index));
            if (index < 0 || index == pageIndex || noteInput != null || dragSource != null) return;
            StopPageMotion();
            var previous = page;
            bool forward = index > pageIndex;
            bool animate = SystemParameters.ClientAreaAnimation &&
                previous.ActualWidth > 0 && previous.ActualHeight > 0;
            // Capture before removal so the old page still inherits the button templates.
            var sheet = animate && forward ? new TornSheet(previous, false, true) : null;
            pageIndex = index;
            bookmark = index == 0 ? null : pages[index];
            RefreshMini();
            if (!animate) return;

            notebook.UpdateLayout();
            if (!forward)
            {
                sheet = new TornSheet(page, false, true);
                previous.IsHitTestVisible = false;
                turnUnderlay = previous;
                notebook.Children.Insert(0, previous);
                page.Opacity = 0;
            }
            turning = sheet;
            notebook.Children.Add(sheet);
            var roll = new DoubleAnimation(forward ? 0 : 1, forward ? 1 : 0, TimeSpan.FromMilliseconds(260)) {
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            roll.Completed += delegate { if (turning == sheet) StopPageMotion(); };
            sheet.BeginAnimation(TornSheet.ProgressProperty, roll);
        }

        void RefreshMini()
        {
            if (mini == null) return;
            StopPageMotion();
            var pages = active.Where(t => t.Note == null).ToList();
            if (noteInput != null && (composing || pages.Count == 0 || noteDraft.Length > 0)) return;
            int index = bookmark == null ? 0 : pages.IndexOf(bookmark);
            if (index < 0) index = Math.Min(pageIndex, pages.Count - 1);
            pageIndex = Math.Max(0, index);
            bookmark = pageIndex == 0 ? null : pages[pageIndex];
            bool completed = pageTask != null && pageTask.Completed.HasValue;
            bool posted = pageTask != null && pageTask.Note != null && !notes.ContainsKey(pageTask);
            bool tear = (completed || posted) && SystemParameters.ClientAreaAnimation &&
                page.ActualWidth > 0 && page.ActualHeight > 0;
            var previous = page;
            pageTask = composing || noteDraft.Length > 0 ? null : pages.ElementAtOrDefault(pageIndex);
            noteInput = null;

            page = NotebookPage(pageTask, pageIndex, pages.Count);
            if (pageTask == null)
            {
                WriteBlankPage();
                StylePaper(mini, page);
            }
            notebook.Children.Insert(0, page);
            if (tear) {
                var pad = notebook;
                TearOff(pad, previous, completed, delegate {
                    if (pad != notebook) return;
                    if (pad.Children.Count == 1) pad.IsHitTestVisible = true;
                }, postFromLeft);
            }
            if (previous != null) notebook.Children.Remove(previous);
        }

        Canvas NotebookPage(Todo task, int index, int count)
        {
            var leaf = new Canvas {
                Margin = new Thickness(24,52,24,34), Background = new ImageBrush(paper)
            };
            if (task != null)
            {
                WritePage(leaf, task, mini, index);
                if (count > 1) AddPageControls(leaf, index, count);
                StylePaper(mini, leaf);
            }
            return leaf;
        }

        void AddPageControls(Canvas leaf, int index, int count)
        {
            var controls = Line();
            var back = ActionButton(Glyph("left", Accent, 19), () => TurnPage(index - 1), L("上一页  ←", "Previous  ←"));
            var next = ActionButton(Glyph("right", Accent, 19), () => TurnPage(index + 1), L("下一页  →", "Next  →"));
            back.Height = next.Height = 28;
            back.IsEnabled = index > 0;
            next.IsEnabled = index + 1 < count;
            var number = Written((index + 1) + " / " + count, 15, "#60604E");
            number.MinWidth = 56;
            number.TextAlignment = TextAlignment.Center;
            number.VerticalAlignment = VerticalAlignment.Center;
            number.ToolTip = L("滚轮翻页 · 单击回到第一页", "Scroll to flip · Click for first page");
            number.Cursor = Cursors.Hand;
            number.MouseLeftButtonDown += (s,e) => { e.Handled = true; TurnPage(0); };
            controls.Children.Add(back);
            controls.Children.Add(number);
            controls.Children.Add(next);
            controls.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            Place(leaf, controls, (288 - controls.DesiredSize.Width) / 2, 193);
        }

        static void TearOff(Grid pad, Canvas previous, bool completed, Action finish, bool fromLeft = false)
        {
            if (previous.ActualWidth <= 0 || previous.ActualHeight <= 0) {
                finish();
                return;
            }
            pad.IsHitTestVisible = false;
            var sheet = new TornSheet(previous, completed, fromLeft: fromLeft);
            sheet.Effect = new DropShadowEffect {
                BlurRadius = 10, ShadowDepth = 4, Direction = 265, Opacity = .32,
                Color = Color.FromRgb(65, 44, 18)
            };
            pad.Children.Add(sheet);
            var turn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(completed ? 720 : 410));
            turn.Completed += delegate {
                pad.Children.Remove(sheet);
                finish();
            };
            sheet.BeginAnimation(TornSheet.ProgressProperty, turn);
        }

        TextBlock Written(string text, double size, string ink = PenInk)
        {
            var label = Label(text, size, ink);
            label.FontFamily = handwriting;
            return label;
        }

        static void Place(Canvas page, FrameworkElement element, double x, double y)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, y);
            page.Children.Add(element);
        }

        static System.Windows.Shapes.Path Stroke(string path, string color, double thickness)
        {
            return new System.Windows.Shapes.Path {
                Data = Geometry.Parse(path), Stroke = Paint(color), StrokeThickness = thickness,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
        }

        static System.Windows.Shapes.Path Star(string color)
        {
            return Stroke("M1 8 L18 5 L5 19 L8 1 L17 16 L1 8", color, 1.65);
        }

        void WriteBlankPage()
        {
            Place(page, Stroke("M3 7 Q26 5 57 5 L5 10 Q34 8 59 8", "#837DD6AF", 8), 17,19);
            Place(page, Written(L("新便签", "New"), 18, Accent), 22,10);
            var close = ActionButton(Glyph("close", "#827B64", 15), mini.Close, L("收起便签本", "Hide notebook"));
            Place(page, close, 247,4);

            var editor = new TextBox {
                FontFamily = handwriting, FontSize = 22, Foreground = Paint(PenInk),
                Width = 252, Height = draftFiles.Count > 0 ? 76 : 108, TextWrapping = TextWrapping.Wrap,
                VerticalContentAlignment = VerticalAlignment.Top, MaxLength = 300,
                Text = noteDraft, CaretIndex = noteDraft.Length, Cursor = Cursors.IBeam
            };
            noteInput = editor;
            editor.IsKeyboardFocusWithinChanged += delegate {
                if (editor == noteInput && mini != null) StylePaper(mini, page);
            };
            TextBlock.SetLineHeight(editor, 36);
            TextBlock.SetLineStackingStrategy(editor, LineStackingStrategy.BlockLineHeight);
            System.Windows.Automation.AutomationProperties.SetName(editor, L("便签任务标题", "Note title"));
            var hint = Written(draftFiles.Count == 0 ? L("写下要做的事…", "Write a task…") : FileLabel(draftFiles[0]), 21, "#797968");
            hint.MaxWidth = 250;
            hint.IsHitTestVisible = false;
            Place(page, hint, 19,48);
            Place(page, editor, 18,44);
            DrawAttachments(page, mini, null);

            var time = Written("", 15, Accent);
            time.MaxWidth = 123;
            Place(page, time, 89,12);
            var add = ActionButton(Written(L("添加  ↵", "Add  ↵"), 18, "White"), () => AddFromPage(false), L("添加任务  Enter", "Add task  Enter"));
            add.Background = Paint(Accent);
            add.Padding = new Thickness(11,0,11,0);
            add.Width = 89;
            Place(page, add, 169,169);
            var post = ActionButton(Written(L("贴到桌面", "Post note"), 17, Accent), () => AddFromPage(true), L("添加并贴到桌面", "Add and post to desktop"));
            Place(page, post, 12,169);
            var back = ActionButton(Glyph("back", Gray, 17), CancelPage, L("取消输入  Esc", "Cancel  Esc"));
            Place(page, back, 215,4);

            Action update = delegate {
                noteDraft = editor.Text;
                hint.Visibility = noteDraft.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                back.Visibility = composing || noteDraft.Length > 0 ? Visibility.Visible : Visibility.Hidden;
                string title;
                var now = DateTime.Now;
                var alarm = ParseSchedule(noteDraft, now, out title);
                bool past = alarm <= now;
                time.Text = past ? L("提醒时间已过", "Time has passed") : alarm.HasValue ? When(alarm.Value) : "";
                time.Foreground = Paint(past ? Colors[3] : Accent);
                add.IsEnabled = post.IsEnabled = !past && (title.Length > 0 || draftFiles.Count > 0);
            };
            editor.TextChanged += delegate { update(); };
            editor.KeyDown += (s,e) => {
                if (e.Key == Key.Enter) { e.Handled = true; AddFromPage(false); }
                if (e.Key == Key.Escape) { e.Handled = true; CancelPage(); }
            };
            update();
        }

        void CancelPage()
        {
            draftFiles.Clear();
            noteDraft = "";
            composing = false;
            noteInput = null;
            RefreshMini();
        }

        void AddFromPage(bool post)
        {
            if (noteInput == null) return;
            string title;
            var now = DateTime.Now;
            var alarm = ParseSchedule(noteInput.Text, now, out title);
            if (title.Length == 0 && draftFiles.Count > 0) title = FileLabel(draftFiles[0]);
            if (title.Length == 0 || alarm <= now) { noteInput.Focus(); return; }
            var task = new Todo { Title = title, Reminder = alarm };
            if (draftFiles.Count > 0)
            {
                task.Attachments = draftFiles.ToList();
                draftFiles.Clear();
            }
            noteDraft = "";
            composing = false;
            noteInput = null;
            book.Items.Add(task);
            if (post) PostNote(task, FreeSpot());
            else Commit();
            if (dirty) Reveal();
            else if (!post && pageTask != task)
            {
                var leaf = page;
                var feedback = Frame(Written(L("已添加到清单", "Added to list"), 17, Accent), 4, "#DBEFCE");
                feedback.Padding = new Thickness(12,4,12,4);
                Place(leaf, feedback, 13,6);
                var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(220)) {
                    BeginTime = TimeSpan.FromSeconds(1.2)
                };
                fade.Completed += delegate { leaf.Children.Remove(feedback); };
                feedback.BeginAnimation(OpacityProperty, fade);
            }
        }

        void SetCurl(bool show, bool right = false)
        {
            if (curl == null) return;
            if (show)
            {
                curl.HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                curl.LayoutTransform = right ? Transform.Identity : new ScaleTransform(-1,1);
                curl.RenderTransformOrigin = new Point(right ? 1 : 0, 1);
            }
            var scale = (ScaleTransform)curl.RenderTransform;
            double size = show ? 1 : 0;
            var duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation && dragSource == null
                ? (show ? 145 : 100) : 0);
            var motion = new DoubleAnimation(size, duration) {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, motion);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, motion);
        }

        void AddCorner(Canvas sheet, Todo task, bool right)
        {
            var corner = ActionButton(null, () => PostFromCorner(task, right),
                (right ? L("右", "Right") : L("左", "Left")) + L("下角 · 拖动超过纸宽的 3/4 撕下，单击自动贴到桌面", " corner · Drag to tear off or click to post"));
            corner.Template = (ControlTemplate)root.Resources["PaperCorner"];
            corner.Width = 34;
            corner.Height = 29;
            corner.MouseEnter += delegate { if (dragSource == null) SetCurl(true, right); };
            corner.MouseLeave += delegate { SetCurl(false); };
            corner.PreviewMouseLeftButtonDown += (s,e) => BeginNoteDrag(mini, task, e, right);
            Place(sheet, corner, right ? 288 - corner.Width : 0, 222 - corner.Height);
        }

        void PostFromCorner(Todo task, bool right)
        {
            postFromLeft = !right;
            try { PostNote(task, FreeSpot()); }
            finally { postFromLeft = false; }
        }

        void WritePage(Canvas sheet, Todo task, Window host, int index = 0)
        {
            bool posted = host != mini;
            sheet.Cursor = Cursors.SizeAll;
            if (!posted) sheet.MouseLeftButtonDown += (s,e) => BeginNoteDrag(host, task, e);
            bool running = posted || task.InProgress;
            string accent = running ? "#22594D" : "#555447";
            Place(sheet, Stroke("M3 7 Q26 5 57 5 L5 10 Q34 8 59 8", running ? "#837DD6AF" : "#7EEAC172", 8), 17,19);
            Place(sheet, Written(running ? L("正在做", "Doing") : index == 0 ? L("下一项", "Next") : L("待办", "To do"), English ? 16 : 18, accent), 22,10);
            if (!running)
            {
                var start = ActionButton(Written(L("开始", "Start"), English ? 15 : 17, "#1A605D"), () => ToggleWork(task), L("开始这项任务", "Start task"));
                start.Padding = new Thickness(9,0,9,0);
                Place(sheet, start, 86,5);
                Place(sheet, Stroke("M0 2 Q19 -1 35 0", "#981A605D", 1.3), 94,33);
            }
            if (task.Priority > 0)
            {
                string ink = new[] { "", "#476968", "#99601E", "#BF4738" }[task.Priority];
                Place(sheet, Star(ink), 149,12);
                Place(sheet, Written(new[] { "", L("较低", "Low"), L("中等", "Mid"), L("重要", "High") }[task.Priority], English ? 14 : 17, ink), 172,11);
            }
            if (!posted)
            {
                var add = ActionButton(Glyph("plus", Accent, 20), delegate {
                    composing = true;
                    RefreshMini();
                    noteInput.Focus();
                }, L("添加新任务", "New task"));
                Place(sheet, add, 214,4);
            }
            var dismiss = ActionButton(Glyph("close", "#827B64", 15), delegate {
                if (posted) PutBack(task);
                else host.Close();
            }, posted ? L("收回便签并暂停任务", "Return note and pause task") : L("收起便签本", "Hide notebook"));
            Place(sheet, dismiss, 247,4);

            var title = Written(task.Title, 26);
            title.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            double singleLine = title.DesiredSize.Width;
            if (singleLine > 252 && singleLine <= 318) title.FontSize *= 250 / singleLine;
            title.Width = 252;
            title.TextWrapping = TextWrapping.Wrap;
            title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            title.LineHeight = 36;
            title.Measure(new Size(title.Width, Double.PositiveInfinity));
            bool hasFiles = task.Attachments != null && task.Attachments.Count > 0;
            if (title.DesiredSize.Height > (hasFiles ? 78 : 108))
            {
                title.FontSize = 20;
                title.LineHeight = hasFiles ? 26 : 27;
            }
            title.MaxHeight = hasFiles ? 78 : 108;
            title.RenderTransform = new RotateTransform(-1);
            title.ToolTip = task.Title + (posted ? L("\n拖动移位 · 单击打开轻序", "\nDrag to move · Click to open QingXu") : L("\n拖动撕下并贴到桌面 · 单击打开轻序", "\nDrag to post · Click to open QingXu"));
            ToolTipService.SetInitialShowDelay(title, 420);
            Place(sheet, title, 19,44);
            DrawAttachments(sheet, host, task);

            var action = Line();
            var box = Stroke("M1 2 Q9 1 17 1 L17.5 17 Q8 16 2 18 Z", PenInk, 1.6);
            box.Width = 25;
            box.Height = 20;
            action.Children.Add(box);
            action.Children.Add(Written(L("完成", "Done"), 19));
            var done = ActionButton(action, () => Finish(task), L("完成任务", "Complete task"));
            done.Padding = new Thickness(8,0,8,0);
            done.Height = 38;
            done.PreviewMouseLeftButtonDown += (s,e) => { if (e.ClickCount > 1) e.Handled = true; };
            Place(sheet, done, 11, posted ? 167 : 155);

            if (!posted)
            {
                AddCorner(sheet, task, false);
                AddCorner(sheet, task, true);
            }

            if (task.Reminder.HasValue && !task.Acknowledged)
            {
                var time = task.Reminder.Value;
                var reminder = Line();
                string ink = task.IsDue(DateTime.Now) ? "#AD3E2A" : "#515869";
                reminder.Children.Add(Glyph("clock", ink, 16));
                string date = When(time);
                var caption = Written(" " + date, date.Length > 12 ? 14 : 17, ink);
                caption.MaxWidth = 145;
                reminder.Children.Add(caption);
                reminder.ToolTip = date;
                reminder.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
                Place(sheet, reminder, 265 - reminder.DesiredSize.Width, (posted ? 186 : 174) - reminder.DesiredSize.Height / 2);
            }
        }
    }
}
