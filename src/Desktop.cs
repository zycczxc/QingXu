using System;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace QingXu
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\QingXu.Show.v1", out first))
            {
                if (!first) { signal.Set(); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QingXu");
                try
                {
                    var storage = new Storage(directory);
                    var board = new Board(storage.Load(), storage);
                    app.MainWindow = board;
                    var listener = ThreadPool.RegisterWaitForSingleObject(signal,
                        (s,expired) => board.Dispatcher.BeginInvoke(new Action(board.Reveal)), null, -1, false);
                    try {
                        board.StartDesktop();
                        app.Run(board);
                    }
                    finally { listener.Unregister(null); board.StopDesktop(); }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message + "\n\n任务目录\n" + directory, "轻序", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }

    internal partial class Board
    {
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);

        [StructLayout(LayoutKind.Sequential)]
        struct LastInput
        {
            public uint Size;
            public uint Time;
        }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LastInput input);

        LastInput lastInput = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
        const int ControlKey = 0x11;
        uint inputAtTransition;
        readonly DispatcherTimer shortcutTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        Forms.NotifyIcon tray;
        Window popup;
        Action translateReminder;
        Todo alert;
        bool held, quitting;
        long pressed, previous;

        internal void StartDesktop()
        {
            using (var stream = Asset("app.ico"))
                tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream, 32, 32), Text = Title };
            var menu = new Forms.ContextMenuStrip();
            var openItem = menu.Items.Add("", null, (s,e) => Reveal());
            var newItem = menu.Items.Add("", null, (s,e) => { Reveal(); if (!shade.IsVisible) Edit(null, false); });
            var passThrough = new Forms.ToolStripMenuItem("", null, (s,e) => ToggleClickThrough());
            menu.Items.Add(passThrough);
            menu.Items.Add(new Forms.ToolStripSeparator());
            var quitItem = menu.Items.Add("", null, (s,e) => Quit());
            menu.Opening += delegate {
                openItem.Text = L("打开轻序", "Open QingXu");
                newItem.Text = L("新建任务", "New task");
                passThrough.Text = L("便签鼠标穿透", "Click-through");
                quitItem.Text = L("退出轻序", "Quit QingXu");
                passThrough.Visible = mini != null && book.TransparentNotes;
                passThrough.Checked = ClickThrough;
                passThrough.ShortcutKeyDisplayString = clickShortcut.Active ? PaperName(clickShortcut) :
                    clickShortcut.Conflict ? L("热键不可用", "Unavailable") : "";
            };
            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s,e) => { if (e.Button == Forms.MouseButtons.Left) Toggle(); };
            tray.Visible = true;
            Closing += (s,e) => { if (!quitting) { e.Cancel = true; Conceal(); } };
            StateChanged += delegate {
                if (WindowState == WindowState.Minimized) ShowMini();
                else if (mini != null) mini.Close();
                RefreshNotes();
            };
            ContentRendered += delegate { input.Focus(); CheckReminders(); };
            SystemParameters.StaticPropertyChanged += WorkAreaChanged;
            clock.Tick += delegate {
                DateTime now = DateTime.Now;
                if (dirty && now.Second % 5 == 0) Save();
                if (dragTask == null && dragSource == null && (now.Date != lastRefresh.Date ||
                    active.Any(t => t.Urgency(now) != t.Urgency(lastRefresh)))) Render();
                if (now.Minute != drawnMinute.Minute || now.Hour != drawnMinute.Hour)
                {
                    DrawTimeline(now);
                    RefreshSuggestion();
                }
                CheckReminders();
            };
            StartShortcut();
            clock.Start();
        }

        internal void StopDesktop()
        {
            SystemParameters.StaticPropertyChanged -= WorkAreaChanged;
            StopShortcut();
            clock.Stop();
            if (tray != null) {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Icon.Dispose();
                tray.Dispose();
            }
        }

        void Quit()
        {
            if (dirty && !Save()) { Reveal(); return; }
            quitting = true;
            Application.Current.Shutdown();
        }

        void ObserveControl(bool down, uint inputTime, bool combined)
        {
            if (book.DisableShortcut || combined)
            {
                previous = pressed = 0;
                held = down;
                return;
            }
            if (held == down)
            {
                // Input during a press (Ctrl+C, Ctrl+V, etc.) or between taps cancels the pair.
                if (inputTime != inputAtTransition) previous = pressed = 0;
                return;
            }
            held = down;
            inputAtTransition = inputTime;
            long tick = System.Diagnostics.Stopwatch.GetTimestamp() * 1000L / System.Diagnostics.Stopwatch.Frequency;
            if (down)
            {
                pressed = tick;
            }
            else if (pressed > 0 && tick - pressed < 240)
            {
                if (previous > 0 && tick - previous <= 330)
                {
                    previous = 0;
                    Toggle();
                }
                else previous = tick;
            }
            else previous = 0;
        }

        void Toggle()
        {
            if (!IsVisible || WindowState == WindowState.Minimized)
            {
                Reveal();
                return;
            }
            Conceal();
        }

        internal void Reveal()
        {
            EndNoteDrag(false);
            if (mini != null) mini.Close();
            if (!IsVisible) Show();
            DrawTimeline(DateTime.Now);
            RefreshSuggestion();
            WindowState = WindowState.Normal;
            RefreshNotes();
            if (!Activate() && !Topmost)
            {
                // Windows can keep focus in another app even after showing a tray window.
                Topmost = true;
                Topmost = false;
            }
            if (!shade.IsVisible) input.Focus();
        }

        void Conceal()
        {
            EndDrag(false);
            Hide();
            RefreshNotes();
            ShowMini();
        }

        void CheckReminders()
        {
            var now = DateTime.Now;
            if (alert != null && book.Items.Contains(alert) && alert.IsDue(now)) return;
            if (popup != null) { popup.Close(); popup = null; translateReminder = null; }
            alert = book.Items.Where(t => t.IsDue(now)).OrderBy(t => t.Reminder).FirstOrDefault();
            if (alert == null) return;

            var item = alert;
            var panel = new StackPanel();
            var heading = Line();
            heading.Children.Add(Glyph("bell", Accent, 18));
            var reminderLabel = Label("", 13, Gray);
            heading.Children.Add(reminderLabel);
            panel.Children.Add(heading);
            var title = Written(item.Title, 20);
            title.SetBinding(TextBlock.FontFamilyProperty, new System.Windows.Data.Binding("FontFamily") { Source = input });
            title.TextWrapping = TextWrapping.Wrap;
            title.MaxHeight = 74;
            title.ToolTip = item.Title;
            title.Margin = new Thickness(0,12,0,18);
            panel.Children.Add(title);
            var buttons = Line();
            var snooze = Chip("", () => { item.Reminder = DateTime.Now.AddMinutes(10); Commit(); });
            var dismiss = Chip("", () => { item.Acknowledged = true; Commit(); });
            var done = Chip("", () => Finish(item));
            done.Foreground = Brushes.White;
            done.Background = Paint(Accent);
            dismiss.Margin = new Thickness(9,0,9,0);
            buttons.Children.Add(snooze);
            buttons.Children.Add(dismiss);
            buttons.Children.Add(done);
            panel.Children.Add(buttons);
            popup = CornerWindow(Title, panel, new Thickness(21));
            popup.Closing += (s,e) => {
                if (!quitting && alert == item && item.IsDue(DateTime.Now) && book.Items.Contains(item))
                {
                    item.Acknowledged = true;
                    Save();
                    alert = null;
                    popup = null;
                    translateReminder = null;
                    Render();
                }
            };
            translateReminder = delegate {
                popup.Title = L("轻序提醒", "QingXu reminder");
                reminderLabel.Text = "   " + popup.Title + "   ·   " + When(item.Reminder.Value);
                snooze.Content = L("10 分钟后", "In 10 min");
                dismiss.Content = L("知道了", "Dismiss");
                done.Content = L("完成任务", "Done");
            };
            translateReminder();
            popup.Show();
            if (!book.Muted) SystemSounds.Asterisk.Play();
        }
    }
}
