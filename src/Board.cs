using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace QingXu
{
    internal partial class Board : Window
    {
        readonly Grid root;
        readonly TaskBook book;
        readonly Storage storage;
        readonly StackPanel focusList, current;
        readonly Canvas later;
        readonly ScrollViewer focusScroll, laterScroll;
        readonly TextBox input;
        readonly Grid shade;
        readonly StackPanel sheet;
        readonly DispatcherTimer toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        readonly ImageBrush highlight = new ImageBrush(Bitmap("Highlight.png"));
        readonly ImageSource tape = Bitmap("Tape.png");
        List<Todo> active;
        Todo draft = new Todo();
        Action undo;
        bool dirty;
        int focusCount;
        DateTime lastRefresh;

        T Part<T>(string name) where T : FrameworkElement { return (T)root.FindName(name); }

        public Board(TaskBook data, Storage files)
        {
            book = data;
            clickShortcut = new PaperShortcut(3, SlashKey, book.ClickThroughKey, book.ClickThroughModifiers);
            transparencyShortcut = new PaperShortcut(4, PeriodKey, book.TransparencyKey, book.TransparencyModifiers);
            storage = files;
            Icon = Bitmap("logo.png");
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 14;
            Foreground = Paint(Ink);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            using (var stream = Asset("Board.xaml")) root = (Grid)XamlReader.Load(stream);
            root.Width = 1000;
            root.Height = 698;
            root.Background = new ImageBrush(Bitmap("Spread.jpg"));
            root.Clip = new RectangleGeometry(new Rect(0, 0, root.Width, root.Height), 13, 13);
            ApplyWritingFont();
            var frame = new Grid { Margin = new Thickness(26) };
            var shadow = Frame(null, 13, "#F8EED3");
            shadow.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 5, Opacity = .19 };
            frame.Children.Add(shadow);
            frame.Children.Add(root);
            double w = root.Width + 52, h = root.Height + 52;
            double scale = Math.Min(1, Math.Min(SystemParameters.WorkArea.Width / w, SystemParameters.WorkArea.Height / h));
            Width = Math.Floor(w * scale);
            Height = Math.Floor(h * scale);
            Content = new Viewbox { Child = frame };
            Part<Image>("Logo").Source = Icon;
            focusList = Part<StackPanel>("FocusList");
            current = Part<StackPanel>("Current");
            later = Part<Canvas>("Later");
            focusScroll = Part<ScrollViewer>("FocusScroll");
            laterScroll = Part<ScrollViewer>("LaterScroll");
            input = Part<TextBox>("Input");
            shade = Part<Grid>("Shade");
            sheet = Part<StackPanel>("SheetContent");
            Part<Border>("Sheet").MaxHeight = 662;
            shade.MouseLeftButtonDown += (s,e) => { if (e.OriginalSource == shade) CloseSheet(); };
            Part<StackPanel>("HistoryContent").Children.Insert(0, Glyph("done", "#405F5B", 19));
            Part<Button>("History").Click += delegate { History(); };
            BindQueue();
            SetupButton("Settings", "settings", 20, Preferences, "#405F5B");
            SetupButton("AddLater", "plus", 20, () => Edit(null, true), "#405F5B");
            Part<Button>("Sort").Click += delegate { SortOptions(); };
            var sort = Part<StackPanel>("SortContent");
            sort.Children.Insert(0, Glyph("sort", Gray, 17));
            sort.Children.Add(Glyph("down", Gray, 13));
            BindTimeline();
            SetupButton("Close", "close", 17, Conceal);
            SetupButton("Minimize", "min", 17, () => WindowState = WindowState.Minimized);
            SetupButton("Pin", "pin", 17, delegate {
                Topmost = !Topmost;
                Part<Button>("Pin").Content = Glyph("pin", Topmost ? Accent : "#50655F", 17, Topmost);
            });
            SetupButton("New", "plus", 22, () => Edit(null, false), Accent);
            SetupButton("Submit", "up", 21, Submit, "White");
            SetupButton("Priority", "flag", 19, PriorityMenu);
            SetupButton("Alarm", "bell", 20, () => Edit(null, false, true));
            Part<Grid>("Brand").MouseLeftButtonDown += DragWindow;
            Part<Grid>("Header").MouseLeftButtonDown += DragWindow;
            BindQuickEntry();
            EnableFileDrop(Part<Border>("Composer"), paths => {
                var incoming = new Todo();
                return Attach(this, incoming, paths, () => Edit(null, false, dropped: incoming.Attachments));
            });
            input.GotKeyboardFocus += delegate { Part<Border>("Composer").BorderBrush = Paint("#76A99A"); };
            input.LostKeyboardFocus += delegate { Part<Border>("Composer").BorderBrush = Paint("#C0CAB5"); };
            input.KeyDown += (s,e) => { if (e.Key == Key.Enter) { e.Handled = true; Submit(); } };
            PreviewKeyDown += Shortcuts;
            toastTimer.Tick += delegate { HideToast(); };
            Part<Button>("Undo").Click += delegate {
                var action = undo;
                HideToast();
                if (action != null) { action(); Commit(); }
            };
            BindDragging();
            ApplyLanguage();
            Render();
        }

        void SetupButton(string name, string icon, double size, Action action, string color = "#50655F")
        {
            var button = Part<Button>(name);
            button.Content = Glyph(icon, color, size);
            button.Click += delegate { action(); };
        }

        void DragWindow(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        void Shortcuts(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.LeftCtrl && e.Key != Key.RightCtrl) previous = pressed = 0;
            if (e.Key == Key.Escape)
            {
                if (dragTask != null) EndDrag(false);
                else if (shade.IsVisible && backToSettings) Preferences();
                else if (shade.IsVisible) CloseSheet();
                else if (searchBox.IsVisible) ShowSearch(false);
                else Conceal();
                e.Handled = true;
                return;
            }
            if (shade.IsVisible) return;
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (e.Key == Key.F) ShowSearch(true);
                else if (e.Key == Key.N) Edit(null, false);
                else if (e.Key == Key.Z && undo != null && !input.CanUndo)
                    Part<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else return;
                e.Handled = true;
            }
        }

        void Submit()
        {
            if (String.IsNullOrWhiteSpace(input.Text)) { input.Focus(); return; }
            string title;
            var schedule = ReadDraft(out title);
            if (schedule <= DateTime.Now) { Edit(null, false, true); return; }
            draft.Title = title;
            draft.Reminder = schedule;
            book.Items.Add(draft);
            ResetInput();
            Commit();
            input.Focus();
        }

        void ResetInput()
        {
            draft = new Todo();
            input.Clear();
            input.IsUndoEnabled = false;
            input.IsUndoEnabled = true;
            Part<Button>("Priority").Content = Glyph("flag", Gray, 19);
        }

        bool Save()
        {
            try { storage.Save(book); dirty = false; return true; }
            catch (Exception ex) {
                dirty = true;
                Notice(L("保存失败，将自动重试。", "Save failed. Retrying automatically. ") + ex.Message);
                return false;
            }
        }

        void Commit()
        {
            HideToast();
            Save();
            Render();
            CheckReminders();
        }

        void Notice(string text, Action restore = null)
        {
            toastTimer.Stop();
            undo = restore;
            Part<Button>("Undo").Visibility = restore == null ? Visibility.Collapsed : Visibility.Visible;
            Part<TextBlock>("ToastText").Text = text;
            Part<Border>("Toast").Visibility = Visibility.Visible;
            toastTimer.Start();
        }

        void HideToast()
        {
            toastTimer.Stop();
            undo = null;
            Part<Border>("Toast").Visibility = Visibility.Collapsed;
        }

        void Finish(Todo task)
        {
            if (task.Completed.HasValue) return;
            bool wasCurrent = task.InProgress;
            var position = task.Note;
            task.Note = null;
            task.InProgress = false;
            task.Completed = DateTime.Now;
            Commit();
            if (!dirty) Notice(L("已完成  ", "Completed  ") + task.Title, () => {
                task.Completed = null;
                task.Note = position;
                if (position != null) task.InProgress = true;
                else if (wasCurrent) book.Start(task);
            });
        }

        void Remove(Todo task)
        {
            int index = book.Items.IndexOf(task);
            book.Items.Remove(task);
            CloseSheet();
            Commit();
            if (!dirty) Notice(L("已删除  ", "Deleted  ") + task.Title, () => book.Items.Insert(index, task));
        }

        string When(DateTime time)
        {
            int days = (time.Date - DateTime.Today).Days;
            string day = days == 0 ? L("今天", "Today") : days == 1 ? L("明天", "Tomorrow") : days == -1 ? L("昨天", "Yesterday") :
                DateLabel(time);
            return day + " " + time.ToString("HH:mm");
        }

        void Render()
        {
            EndDrag(false);
            EndNoteDrag(false);
            lastRefresh = DateTime.Now;
            active = book.Active(lastRefresh);
            focusCount = book.FocusCount(active);
            RefreshMini();
            RefreshNotes();
            Part<TextBlock>("Today").Text = lastRefresh.ToString(L("M月d日    dddd", "ddd, MMM d"), UiCulture);
            Part<TextBlock>("Mode").Text = book.Manual ? L("手动排序", "Manual") : L("紧急优先", "By urgency");
            DrawTimeline(lastRefresh);
            RenderQueue();
            Part<TextBlock>("DoneCount").Text = (book.Items.Count - active.Count).ToString();
            focusList.Children.Clear();
            current.Children.Clear();
            Part<TextBlock>("Next").Visibility = focusCount > 1 ? Visibility.Visible : Visibility.Collapsed;
            int running = active.Count(t => t.InProgress);
            Part<TextBlock>("Next").Text = running > 1 ? L("同时进行 " + running + " 项", running + " in progress") : L("接下来", "Up next");
            for (int i = 0; i < focusCount; i++)
            {
                var panel = i == 0 ? current : focusList;
                panel.Children.Add(Row(active[i], true, i == focusCount - 1, i == 0));
            }
            if (focusCount == 0)
            {
                var empty = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,112,0,0) };
                var mark = Frame(Glyph("check", Accent, 32), 31, "#E1EEDB");
                mark.Height = mark.Width = 62;
                empty.Children.Add(mark);
                var title = Written(active.Count == 0 ? L("添加第一件任务", "Add your first task") : L("选择要聚焦的任务", "Choose a task to focus on"), 23);
                title.HorizontalAlignment = HorizontalAlignment.Center;
                title.Margin = new Thickness(0,18,0,8);
                empty.Children.Add(title);
                empty.Children.Add(Label(active.Count == 0 ? L("在下方写下任务，按回车添加", "Type a task below and press Enter") : L("从左侧拖入任务，开始聚焦", "Drag a task here from the left"), 14, Gray));
                focusList.Children.Add(empty);
            }
        }

        const int FocusHeight = 70;
        const int LaterHeight = 53;

        void ToggleWork(Todo task)
        {
            if (task.Note != null) { PutBack(task); return; }
            var previous = active.FirstOrDefault(t => t.InProgress && t.Note == null);
            bool deferred = task.Deferred;
            book.Start(task.InProgress ? null : task);
            focusScroll.ScrollToTop();
            Commit();
            if (!dirty && previous != null && previous != task) {
                Notice(L("已暂停  ", "Paused  ") + previous.Title, () => {
                    task.Deferred = deferred;
                    book.Start(previous);
                });
            }
        }

        Button WorkButton(Todo task, bool prominent)
        {
            var content = Line();
            bool running = task.InProgress;
            string text = running ? L("暂停", "Pause") : L("开始", "Start");
            string color = prominent && !running ? "White" : prominent ? Accent : "#778E89";
            content.Children.Add(Glyph(running ? "pause" : "play", color, 13, true));
            if (prominent) {
                var caption = Label(text, 13, color, true);
                caption.Margin = new Thickness(6,0,0,0);
                content.Children.Add(caption);
            }
            var button = ActionButton(content, () => ToggleWork(task), task.Note != null ? L("暂停并收回桌面便签", "Pause and return note to notebook") : text + L("这项任务", " task"));
            button.Margin = new Thickness(0,0,7,0);
            button.Width = prominent ? (English ? 83 : 75) : 32;
            if (prominent) button.Background = Paint(running ? "#C0FFFFFF" : Accent);
            return button;
        }

        Border Row(Todo task, bool large, bool last, bool first = false)
        {
            var dock = new DockPanel();
            var row = Frame(dock, first ? 3 : 7, "Transparent");
            if (first)
            {
                row.Background = highlight;
                row.Effect = new DropShadowEffect {
                    ShadowDepth = 3, BlurRadius = 6, Color = Color.FromRgb(74,57,23), Opacity = .24
                };
                var layers = new Grid();
                row.Child = layers;
                layers.Children.Add(dock);
                layers.Children.Add(new Image {
                    Source = tape, Width = 94, Height = 20, VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0,-9,0,0), IsHitTestVisible = false
                });
            }
            row.Height = first ? 90 : large ? FocusHeight : LaterHeight;
            row.Tag = task;
            EnableFileDrop(row, paths => Attach(this, task, paths));
            row.Cursor = Cursors.Hand;
            row.Padding = new Thickness(first ? 0 : large ? 9 : 6,0,first ? 7 : large ? 9 : 5,0);
            var ring = new Grid { Width = large ? 22 : 18, Height = large ? 22 : 18 };
            var box = Stroke("M1 2 Q9 1 17 1 L17.5 17 Q8 16 2 18 Z", first ? Ink : "#748783", 1.45);
            box.Stretch = Stretch.Fill;
            ring.Children.Add(box);
            var check = Glyph("check", Accent, large ? 23 : 19);
            check.Visibility = Visibility.Hidden;
            ring.Children.Add(check);
            var complete = ActionButton(ring, () => Finish(task), L("完成任务", "Complete task"));
            complete.Width = large ? 42 : 35;
            complete.Height = 40;
            complete.Padding = new Thickness(0);
            complete.Margin = new Thickness(0,0,large ? 7 : 4,0);
            complete.MouseEnter += delegate { check.Visibility = Visibility.Visible; };
            complete.MouseLeave += delegate { check.Visibility = Visibility.Hidden; };
            DockTo(dock, complete, Dock.Left);

            var body = new DockPanel();
            dock.Children.Add(new Border { Child = body, BorderBrush = Paint("#547F9D9B"),
                BorderThickness = new Thickness(0,0,0,!first && !last ? 1 : 0) });
            var tools = Line();

            var meta = Line();
            bool next = !task.InProgress && active.Count > 1 && active[1].InProgress && active.FirstOrDefault(t => !t.InProgress) == task;
            if (first || task.InProgress || next)
            {
                if (task.InProgress) {
                    var status = Frame(null, 4, Accent);
                    status.Width = status.Height = 7;
                    status.Margin = new Thickness(0,0,6,0);
                    meta.Children.Add(status);
                }
                var state = Label(task.Note != null ? L("已贴 · 进行中", "Posted") : task.InProgress ? L("正在做", "In progress") : L("下一项", "Next"), 13, Accent, true);
                state.Margin = new Thickness(0,0,10,0);
                meta.Children.Add(state);
            }
            if (task.Priority > 0 && large)
            {
                meta.Children.Add(Level(task.Priority));
                var priority = Label(task.Priority == 3 ? L("重要", "High") : Priorities[task.Priority], 12.5, task.Priority == 3 ? Colors[3] : Gray);
                priority.Margin = new Thickness(5,0,0,0);
                meta.Children.Add(priority);
            }
            bool timed = task.Reminder.HasValue;
            var alarmLine = Line();
            bool due = task.IsDue(lastRefresh);
            string timeColor = due ? Colors[3] : "#53625D";
            alarmLine.Children.Add(Glyph(task.Acknowledged ? "clock" : "bell", timeColor, large ? 16 : 13));
            if (large || timed)
            {
                string caption = timed ? (task.Acknowledged ? L("已提醒  ", "Sent  ") : "") + When(task.Reminder.Value) : L("添加提醒", "Set reminder");
                var time = Label(caption, large ? 13 : 12, timeColor);
                time.Margin = new Thickness(6,0,0,0);
                alarmLine.Children.Add(time);
            }
            var alarm = ActionButton(alarmLine, () => Edit(task, false, true),
                timed ? L("修改提醒  ", "Edit reminder  ") + When(task.Reminder.Value) : L("添加提醒", "Set reminder"));
            alarm.Padding = new Thickness(large ? 9 : 4,0,large ? 9 : 4,0);
            alarm.Margin = new Thickness(4,0,large ? 9 : 0,0);
            alarm.Height = 32;
            if (large && timed) alarm.Background = Paint(due ? "#FBE4D1" : first ? "#A5FFFFF2" : "#EFEFDC");
            alarm.Visibility = timed ? Visibility.Visible : Visibility.Hidden;
            if (task.Attachments != null && task.Attachments.Count > 0)
                tools.Children.Add(AttachmentButton(this, task));
            if (large) tools.Children.Add(alarm);
            else if (timed) {
                alarm.Margin = alarm.Padding = new Thickness(0);
                alarm.Height = 18;
                meta.Children.Add(alarm);
            }
            Button post = null;
            if (large && task.Note == null)
            {
                post = ActionButton(Glyph("pin", Gray, 16), () => PostNote(task, FreeSpot()), L("贴到桌面并开始，隐藏轻序后可见", "Start and post to desktop when hidden"));
                post.Visibility = Visibility.Collapsed;
                tools.Children.Add(post);
            }
            if (large) tools.Children.Add(WorkButton(task, first));
            if (large && !first) {
                var grip = Glyph("grip", "#9DABA0", 19);
                grip.Cursor = Cursors.SizeAll;
                tools.Children.Add(grip);
            }
            Button start = null;
            StackPanel level = null;
            if (!large) {
                var action = new Grid { Width = 32 };
                if (task.Priority > 0)
                {
                    level = Level(task.Priority);
                    level.HorizontalAlignment = HorizontalAlignment.Center;
                    action.Children.Add(level);
                }
                start = WorkButton(task, false);
                start.Margin = new Thickness(0);
                start.Content = Glyph(task.InProgress ? "pause" : "play", Accent, 14, true);
                start.Visibility = Visibility.Hidden;
                action.Children.Add(start);
                tools.Children.Add(action);
            }
            DockTo(body, tools, Dock.Right);
            var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = Written(task.Title, first ? 23 : large ? 19 : 16.5);
            if (!first) content.Children.Add(name);
            string match = large ? null : MatchingFile(task, searchBox.Text.Trim());
            if (match != null) content.Children.Add(SearchLink(task, match));
            else if (meta.Children.Count > 0) {
                meta.Margin = first ? new Thickness(0,0,0,5) : new Thickness(0,3,0,0);
                content.Children.Add(meta);
            }
            if (first) content.Children.Add(name);
            body.Children.Add(content);

            row.ToolTip = task.Title + L("\n单击编辑 · 拖动排序", "\nClick to edit · Drag to reorder");
            ToolTipService.SetInitialShowDelay(row, 850);
            row.MouseEnter += delegate {
                if (!first) row.Background = Paint("#18338373");
                if (large) alarm.Visibility = Visibility.Visible;
                if (post != null) post.Visibility = Visibility.Visible;
                if (level != null) level.Visibility = Visibility.Hidden;
                if (start != null) start.Visibility = Visibility.Visible;
            };
            row.MouseLeave += delegate {
                if (!first) row.Background = Brushes.Transparent;
                if (!timed) alarm.Visibility = Visibility.Hidden;
                if (post != null) post.Visibility = Visibility.Collapsed;
                if (level != null) level.Visibility = Visibility.Visible;
                if (start != null) start.Visibility = Visibility.Hidden;
            };
            row.MouseLeftButtonDown += (s,e) => StartDrag(row, task, e);
            row.MouseRightButtonUp += delegate { Edit(task, false); };
            return row;
        }
    }
}
