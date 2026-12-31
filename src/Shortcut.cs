using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace QingXu
{
    internal partial class Board
    {
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);

        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr window, int id);

        const int HotKeyMessage = 0x0312;
        const int NoRepeat = 0x4000;
        const int SlashKey = 0xBF; // VK_OEM_2
        const int PeriodKey = 0xBE; // VK_OEM_PERIOD
        sealed class PaperShortcut
        {
            public readonly int Id, DefaultKey;
            public int Key, Modifiers;
            public bool Active, Conflict;

            public PaperShortcut(int id, int defaultKey, int? key, int modifiers)
            {
                Id = id;
                DefaultKey = defaultKey;
                Key = key ?? defaultKey;
                Modifiers = key.HasValue ? modifiers : (int)ModifierKeys.Control;
            }
        }
        readonly PaperShortcut clickShortcut, transparencyShortcut;
        string ShortcutConflict { get { return L("热键已被占用或不可用，请换一个组合。", "Shortcut unavailable. Try another combination."); } }

        string ShortcutTitle(PaperShortcut shortcut)
        {
            if (shortcut == null) return L("显示或隐藏轻序", "Show or hide QingXu");
            return shortcut == clickShortcut ? L("鼠标穿透", "Click-through") : L("透明模式", "Transparent notes");
        }

        string PaperName(PaperShortcut shortcut)
        {
            return shortcut.Key == 0 ? L("已停用", "Disabled") : ShortcutName(shortcut.Key, shortcut.Modifiers);
        }
        HwndSource shortcutSource;
        int shortcutId;
        bool shortcutFallback;
        Button recorder;
        Action recordMainShortcut;

        bool RecordingShortcut
        {
            get { return recorder != null && recorder.IsKeyboardFocused && IsActive; }
        }

        void StartShortcut()
        {
            shortcutSource = HwndSource.FromHwnd(new WindowInteropHelper(this).EnsureHandle());
            shortcutSource.AddHook(ShortcutMessage);
            shortcutTimer.Tick += PollControl;
            if (!ApplyShortcut(book.ShortcutKey, book.ShortcutModifiers, book.DisableShortcut, false))
            {
                shortcutFallback = true;
                shortcutTimer.Start();
                Notice(L("已保存的热键不可用，暂用双击 Ctrl。可在设置中更改。", "Shortcut unavailable. Press Ctrl twice or change it in Settings."));
            }
        }

        void StopShortcut()
        {
            SetPaperShortcuts(false);
            shortcutTimer.Stop();
            shortcutTimer.Tick -= PollControl;
            if (shortcutSource != null && !shortcutSource.IsDisposed)
            {
                if (shortcutId != 0) UnregisterHotKey(shortcutSource.Handle, shortcutId);
                shortcutSource.RemoveHook(ShortcutMessage);
            }
            shortcutId = 0;
            shortcutSource = null;
        }

        IntPtr ShortcutMessage(IntPtr window, int message, IntPtr id, IntPtr data, ref bool handled)
        {
            if (message != HotKeyMessage) return IntPtr.Zero;
            bool transparencyKey = id.ToInt32() == transparencyShortcut.Id && transparencyShortcut.Active;
            if (transparencyKey || (id.ToInt32() == clickShortcut.Id && clickShortcut.Active))
            {
                handled = true;
                if (!quitting && !RecordingShortcut && mini != null)
                {
                    if (dragSource != null) EndNoteDrag(false);
                    if (transparencyKey) ToggleTransparency();
                    else if (book.TransparentNotes) ToggleClickThrough();
                }
            }
            if (shortcutId != 0 && id.ToInt32() == shortcutId)
            {
                handled = true;
                if (!quitting)
                {
                    if (RecordingShortcut) recordMainShortcut();
                    else Toggle();
                }
            }
            return IntPtr.Zero;
        }

        void SetPaperShortcuts(bool visible)
        {
            SetPaperShortcut(transparencyShortcut, visible);
            SetPaperShortcut(clickShortcut, visible && book.TransparentNotes);
        }

        void SetPaperShortcut(PaperShortcut shortcut, bool enabled)
        {
            enabled = enabled && shortcut.Key != 0;
            if (enabled == shortcut.Active || shortcutSource == null || shortcutSource.IsDisposed) return;
            if (!enabled)
            {
                UnregisterHotKey(shortcutSource.Handle, shortcut.Id);
                shortcut.Active = false;
                return;
            }
            shortcut.Active = ValidShortcut(shortcut.Key, shortcut.Modifiers) &&
                RegisterHotKey(shortcutSource.Handle, shortcut.Id, shortcut.Modifiers | NoRepeat, shortcut.Key);
            shortcut.Conflict = !shortcut.Active;
        }

        string ShortcutOwner(PaperShortcut editing, int key, int modifiers)
        {
            if (key == 0) return null;
            if (editing != null && !book.DisableShortcut && key == book.ShortcutKey && modifiers == book.ShortcutModifiers)
                return ShortcutTitle(null);
            foreach (var other in new[] { clickShortcut, transparencyShortcut })
                if (other != editing && key == other.Key && modifiers == other.Modifiers) return ShortcutTitle(other);
            return null;
        }

        bool SavePaperShortcut(PaperShortcut shortcut, int key, int modifiers)
        {
            // Probe availability while the main board is open and note hotkeys are released.
            if (key != 0)
            {
                if (!ValidShortcut(key, modifiers) || ShortcutOwner(shortcut, key, modifiers) != null ||
                    !RegisterHotKey(shortcutSource.Handle, shortcut.Id, modifiers | NoRepeat, key))
                    return false;
                UnregisterHotKey(shortcutSource.Handle, shortcut.Id);
            }
            shortcut.Key = key;
            shortcut.Modifiers = modifiers;
            shortcut.Conflict = false;
            if (shortcut == clickShortcut)
            {
                book.ClickThroughKey = key;
                book.ClickThroughModifiers = modifiers;
            }
            else
            {
                book.TransparencyKey = key;
                book.TransparencyModifiers = modifiers;
            }
            Save();
            return true;
        }

        void PollControl(object sender, EventArgs e)
        {
            bool down = GetAsyncKeyState(ControlKey) < 0;
            if (!down && !held && previous == 0) return;
            GetLastInputInfo(ref lastInput);
            ObserveControl(down, lastInput.Time, RecordingShortcut ||
                (down && (Keyboard.Modifiers & ~ModifierKeys.Control) != 0));
        }

        bool ApplyShortcut(int key, int modifiers, bool disabled, bool persist = true)
        {
            int nextId = 0;
            if (!disabled && key != 0)
            {
                if (!ValidShortcut(key, modifiers)) return false;
                if (persist && ShortcutOwner(null, key, modifiers) != null) return false;
                if (shortcutId != 0 && key == book.ShortcutKey && modifiers == book.ShortcutModifiers)
                    return true;

                // Reserve the replacement before releasing the working combination.
                nextId = shortcutId == 1 ? 2 : 1;
                if (!RegisterHotKey(shortcutSource.Handle, nextId, modifiers | NoRepeat, key))
                    return false;
            }
            if (shortcutId != 0) UnregisterHotKey(shortcutSource.Handle, shortcutId);
            shortcutId = nextId;
            shortcutFallback = false;
            held = false;
            previous = pressed = 0;
            shortcutTimer.IsEnabled = !disabled && key == 0;
            book.ShortcutKey = key;
            book.ShortcutModifiers = modifiers;
            book.DisableShortcut = disabled;
            if (persist) Save();
            return true;
        }

        static bool ValidShortcut(int key, int modifiers)
        {
            const ModifierKeys allowed = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift;
            if ((modifiers & ~(int)allowed) != 0) return false;
            if (key >= 0x70 && key <= 0x7A) return true; // F1 through F11
            if ((modifiers & (int)(ModifierKeys.Control | ModifierKeys.Alt)) == 0) return false;
            if (modifiers == (int)ModifierKeys.Control && (key == 'N' || key == 'F' || key == 'Z'))
                return false;
            return key >= 'A' && key <= 'Z' || key >= '0' && key <= '9' || key == 0x20 || key == SlashKey || key == PeriodKey ||
                key >= 0x60 && key <= 0x69;
        }

        string ShortcutName(int key, int modifiers)
        {
            if (key == 0) return L("双击 Ctrl", "Double Ctrl");
            var flags = (ModifierKeys)modifiers;
            string name = key == -1 ? "…" : key == PeriodKey ? "." : key == SlashKey ? "/" : key == 0x20 ? L("空格", "Space") : key >= '0' && key <= '9' ?
                ((char)key).ToString() : KeyInterop.KeyFromVirtualKey(key).ToString();
            return ((flags & ModifierKeys.Control) != 0 ? "Ctrl + " : "") +
                   ((flags & ModifierKeys.Alt) != 0 ? "Alt + " : "") +
                   ((flags & ModifierKeys.Shift) != 0 ? "Shift + " : "") + name;
        }

        StackPanel KeyCaps(string combo, bool large)
        {
            var strip = Line();
            bool twice = combo == ShortcutName(0, 0);
            string[] keys = twice ? new[] { "Ctrl", "Ctrl" } : combo.Split(new[] { " + " }, StringSplitOptions.None);
            foreach (string key in keys)
            {
                if (strip.Children.Count > 0)
                {
                    var join = Label(twice ? "›" : "+", large ? 20 : 14, "#77918A");
                    join.Margin = new Thickness(large ? 10 : 5,0,large ? 10 : 5,0);
                    strip.Children.Add(join);
                }
                var capText = Label(key, large ? 21 : 13, "#25584E", true);
                capText.HorizontalAlignment = HorizontalAlignment.Center;
                var cap = Frame(capText, large ? 10 : 6, "#FAFCFB");
                cap.MinWidth = large ? 54 : 27;
                cap.Height = large ? 51 : 27;
                cap.Padding = new Thickness(large ? 16 : 7,0,large ? 16 : 7,1);
                cap.BorderBrush = Paint("#C8D9D3");
                cap.BorderThickness = new Thickness(1,1,1,large ? 4 : 2);
                strip.Children.Add(cap);
            }
            return strip;
        }

        Button ShortcutButton(DockPanel row, PaperShortcut shortcut, bool conflict)
        {
            string name = shortcut == null ? ShortcutName(book.ShortcutKey, book.ShortcutModifiers) : PaperName(shortcut);
            var content = Line();
            if (conflict) content.Children.Add(Label(L("冲突  ", "Conflict  "), 12, Colors[3]));
            if (shortcut != null && shortcut.Key == 0) content.Children.Add(Label(L("设置热键", "Set shortcut"), 13, Accent));
            else content.Children.Add(KeyCaps(name, false));
            var pencil = Glyph("edit", "#6B8980", 14);
            pencil.Margin = new Thickness(9,0,0,0);
            content.Children.Add(pencil);
            var tip = conflict ? (shortcut == null ? L("热键不可用，暂用双击 Ctrl。点击更改", "Unavailable. Double Ctrl is active. Click to edit") : ShortcutConflict)
                : L("更改热键", "Edit shortcut") + " · " + ShortcutTitle(shortcut) + " · " + name;
            var fit = new Viewbox { Child = content, StretchDirection = StretchDirection.DownOnly };
            var button = ActionButton(fit, () => EditShortcut(shortcut), tip);
            button.Padding = new Thickness(5,0,5,0);
            button.Height = 37;
            DockTo(row, button, Dock.Right);
            return button;
        }

        void EditShortcut(PaperShortcut shortcut = null)
        {
            bool paperKey = shortcut != null;
            OpenSheet(ShortcutTitle(shortcut), 544, settings: true, back: true);
            int key = paperKey ? shortcut.Key : book.ShortcutKey;
            int modifiers = paperKey ? shortcut.Modifiers : book.ShortcutModifiers;
            var prompt = Label(L("按下新的快捷键", "Press a new shortcut"), 14, Gray);
            prompt.Margin = new Thickness(2,14,0,10);
            sheet.Children.Add(prompt);
            var capture = ActionButton(null, () => { if (recorder != null) recorder.Focus(); });
            var preview = new Viewbox { StretchDirection = StretchDirection.DownOnly };
            capture.Content = preview;
            capture.Height = 100;
            recorder = capture;
            var area = Frame(capture, 14, "#FFFFFF");
            area.BorderThickness = new Thickness(2);
            capture.Loaded += delegate { if (recorder == capture) capture.Focus(); };
            capture.GotKeyboardFocus += delegate {
                area.BorderBrush = Paint("#4FA28B");
                prompt.Text = L("按下新的快捷键", "Press a new shortcut");
            };
            capture.LostKeyboardFocus += delegate {
                area.BorderBrush = Paint("#DBE5DF");
                prompt.Text = L("点击下方按键继续录入", "Click the keys below to resume recording");
            };
            capture.FocusVisualStyle = null;
            capture.Unloaded += delegate {
                if (recorder == capture) { recorder = null; recordMainShortcut = null; }
            };
            sheet.Children.Add(area);
            var status = Label("", 13, Gray);
            status.Margin = new Thickness(2,9,0,6);
            status.TextWrapping = TextWrapping.Wrap;
            sheet.Children.Add(status);
            var help = Label(L("Ctrl 或 Alt 搭配字母、数字、句点、斜杠或空格，可加 Shift。也可以使用 F1 至 F11。",
                "Use Ctrl or Alt with a letter, number, period, slash or Space. Shift is optional. F1–F11 also work."), 13, Gray);
            help.TextWrapping = TextWrapping.Wrap;
            help.Margin = new Thickness(2,0,0,0);
            sheet.Children.Add(help);
            var save = Chip(!paperKey && book.DisableShortcut ? L("保存并启用", "Save & enable") : L("保存", "Save"), delegate {
                if (paperKey ? SavePaperShortcut(shortcut, key, modifiers) : ApplyShortcut(key, modifiers, false)) Preferences();
                else
                {
                    status.Text = ShortcutConflict;
                    status.Foreground = Paint(Colors[3]);
                    capture.Focus();
                }
            });
            save.Background = Paint(Accent);
            save.Foreground = Paint("White");
            save.MinWidth = 80;
            save.IsDefault = true;
            Action select = delegate {
                bool off = paperKey && key == 0;
                string name = off ? L("已停用", "Disabled") : ShortcutName(key, modifiers);
                preview.Child = off ? (UIElement)Label(name, 19, Gray) : KeyCaps(name, true);
                System.Windows.Automation.AutomationProperties.SetName(capture, name);
                string owner = ShortcutOwner(shortcut, key, modifiers);
                status.Text = owner != null ? L("此组合已用于", "Already used for ") + owner :
                    !paperKey && key == 0 ? L("连续按两次 Ctrl 即可显示或隐藏轻序。", "Press Ctrl twice to show or hide QingXu.") :
                    L("按 Enter 保存，按 Esc 返回。", "Press Enter to save or Esc to go back.");
                status.Foreground = Paint(owner != null ? Colors[3] : Accent);
                save.IsEnabled = owner == null;
            };
            bool composingKeys = false;
            capture.LostKeyboardFocus += delegate {
                if (!composingKeys) return;
                composingKeys = false;
                select();
            };
            recordMainShortcut = delegate {
                composingKeys = false;
                key = book.ShortcutKey;
                modifiers = book.ShortcutModifiers;
                select();
            };
            capture.PreviewKeyUp += (sender,e) => {
                if (composingKeys && Keyboard.Modifiers == ModifierKeys.None)
                {
                    composingKeys = false;
                    select();
                }
            };
            capture.PreviewKeyDown += (sender,e) => {
                var pressedKey = e.Key == Key.System ? e.SystemKey : e.Key;
                if (pressedKey == Key.Tab) return;
                e.Handled = true;
                if (e.IsRepeat) return;
                if (pressedKey == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
                {
                    if (save.IsEnabled) save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    return;
                }
                if (pressedKey == Key.LeftCtrl || pressedKey == Key.RightCtrl ||
                    pressedKey == Key.LeftShift || pressedKey == Key.RightShift ||
                    pressedKey == Key.LeftAlt || pressedKey == Key.RightAlt)
                {
                    composingKeys = true;
                    preview.Child = KeyCaps(ShortcutName(-1, (int)Keyboard.Modifiers), true);
                    return;
                }
                composingKeys = false;
                int candidate = KeyInterop.VirtualKeyFromKey(pressedKey);
                int flags = (int)Keyboard.Modifiers;
                if (!ValidShortcut(candidate, flags))
                {
                    status.Text = L("按键无效或与轻序快捷键冲突，请重新按键。", "Invalid or reserved shortcut. Try another combination.");
                    status.Foreground = Paint(Colors[3]);
                    save.IsEnabled = false;
                    return;
                }
                key = candidate;
                modifiers = flags;
                select();
            };
            var actions = new DockPanel { Margin = new Thickness(0,22,0,0), LastChildFill = false };
            var reset = Chip(L("恢复默认", "Reset"), delegate {
                key = paperKey ? shortcut.DefaultKey : 0;
                modifiers = paperKey ? (int)ModifierKeys.Control : 0;
                select();
                capture.Focus();
            });
            reset.ToolTip = ShortcutName(paperKey ? shortcut.DefaultKey : 0, (int)ModifierKeys.Control);
            reset.Background = Paint("#E6EEE9");
            DockTo(actions, reset, Dock.Left);
            if (paperKey) DockTo(actions, ActionButton(L("停用", "Disable"), delegate {
                key = modifiers = 0;
                select();
                capture.Focus();
            }), Dock.Left);
            DockTo(actions, save, Dock.Right);
            var cancel = ActionButton(L("取消", "Cancel"), Preferences);
            cancel.Width = 74;
            DockTo(actions, cancel, Dock.Right);
            sheet.Children.Add(actions);
            select();
            capture.Focus();
        }
    }
}
