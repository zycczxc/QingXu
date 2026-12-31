using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace QingXu
{
    internal partial class Board
    {
        void Edit(Todo existing, bool laterTask, bool setAlarm = false, DateTime? scheduled = null,
            List<string> dropped = null)
        {
            var task = existing ?? (laterTask ? new Todo() : draft);
            var attachments = new Border { HorizontalAlignment = HorizontalAlignment.Right };
            OpenSheet(existing != null ? L("编辑任务", "Edit task") : laterTask ? L("添加到后续任务", "Add to Later") : L("新建任务", "New task"), 668, attachments);
            var form = new StackPanel { Background = Brushes.Transparent };
            sheet.Children.Add(form);
            string titleText = task.Title ?? "";
            if (existing == null && !laterTask)
            {
                var inferred = ReadDraft(out titleText);
                if (!scheduled.HasValue) scheduled = inferred;
            }
            if (dropped != null && String.IsNullOrWhiteSpace(titleText)) titleText = FileLabel(dropped[0]);
            var title = new TextBox {
                Text = titleText, MaxLength = 300,
                FontSize = 16, FontWeight = FontWeights.SemiBold, ToolTip = L("任务名称", "Task name")
            };
            if (CustomWritingFont)
            {
                title.FontFamily = handwriting;
                title.FontSize = 18;
                title.FontWeight = FontWeights.Normal;
            }
            var placeholder = Label(L("任务名称", "Task name"), 16, Gray);
            placeholder.IsHitTestVisible = false;
            placeholder.Margin = new Thickness(14,0,0,0);
            var name = new Grid();
            var titleFrame = Field(title);
            titleFrame.Height = 46;
            name.Children.Add(titleFrame);
            name.Children.Add(placeholder);
            title.TextChanged += delegate { placeholder.Visibility = title.Text == "" ? Visibility.Visible : Visibility.Hidden; };
            placeholder.Visibility = title.Text == "" ? Visibility.Visible : Visibility.Hidden;
            form.Children.Add(name);

            // Stage edits locally so Escape never changes the task's links.
            var originalFiles = task.Attachments == null ? new List<string>() : task.Attachments.ToList();
            var pending = new Todo { Attachments = dropped ?? originalFiles.ToList() };
            Action redraw = null;
            redraw = delegate {
                attachments.Child = AttachmentButton(this, pending, redraw, true);
            };
            redraw();
            EnableFileDrop(form, paths => Attach(this, pending, paths, redraw));
            EnableFileDrop(attachments, paths => Attach(this, pending, paths, redraw));

            int priority = task.Priority;
            var levels = Line();
            levels.Margin = new Thickness(0,13,0,0);
            var buttons = new Button[4];
            var caption = Label(L("优先级", "Priority"), 13, Gray);
            caption.Width = 65;
            levels.Children.Add(caption);
            Action refreshPriority = delegate {
                for (int i = 0; i < 4; i++)
                {
                    bool selected = priority == i;
                    buttons[i].Background = Paint(selected ? "#DDEEDC" : "Transparent");
                    buttons[i].Foreground = Paint(selected ? Accent : "#435855");
                }
            };
            for (int i = 0; i < 4; i++)
            {
                int p = i;
                var content = Line();
                if (p > 0) content.Children.Add(Level(p));
                content.Children.Add(new TextBlock { Text = new[] { L("无", "None"), L("  低", "  Low"), L("  中", "  Medium"), L("  高 · 重要", "  High") }[p], FontSize = 13 });
                var choice = ActionButton(content, () => { priority = p; refreshPriority(); });
                choice.Focusable = false;
                choice.Width = English ? 92 : p == 3 ? 96 : 69;
                choice.Height = 32;
                buttons[i] = choice;
                levels.Children.Add(choice);
            }
            refreshPriority();
            form.Children.Add(levels);
            var picker = new ReminderPicker(this, task.Reminder, setAlarm, scheduled);
            form.Children.Add(picker.Presets);
            form.Children.Add(picker.Pickers);

            var footer = new DockPanel { Margin = new Thickness(0,17,0,0) };
            Action save = delegate {
                if (String.IsNullOrWhiteSpace(title.Text) && pending.Attachments.Count > 0)
                    title.Text = FileLabel(pending.Attachments[0]);
                if (String.IsNullOrWhiteSpace(title.Text)) {
                    picker.Message(L("请输入任务名称", "Enter a task name"), true);
                    title.Focus();
                    return;
                }
                if (!picker.Validate()) return;
                if (!originalFiles.SequenceEqual(pending.Attachments, PathComparer))
                {
                    // A desktop note can also receive files while this editor is hidden.
                    var currentFiles = task.Attachments ?? new List<string>();
                    var concurrent = currentFiles.Except(originalFiles, PathComparer);
                    task.Attachments = pending.Attachments.Where(path =>
                        !originalFiles.Contains(path, PathComparer) || currentFiles.Contains(path, PathComparer))
                        .Union(concurrent, PathComparer).ToList();
                }
                task.Title = title.Text.Trim();
                task.Priority = priority;
                if (task.Reminder != picker.Value) task.Acknowledged = false;
                task.Reminder = picker.Value;
                if (existing == null) {
                    if (laterTask) book.AddLater(task, active);
                    else { book.Items.Add(task); ResetInput(); }
                }
                CloseSheet();
                Commit();
                if (laterTask) {
                    if (searchBox.IsVisible) ShowSearch(false);
                    SelectFilter(View.Later);
                    laterScroll.ScrollToEnd();
                }
                input.Focus();
            };
            var submit = ActionButton(existing == null ? L("添加任务", "Add task") : L("保存", "Save"), save);
            submit.Width = 105;
            submit.Height = 39;
            submit.Background = Paint(Accent);
            submit.Foreground = Brushes.White;
            submit.FontWeight = FontWeights.SemiBold;
            submit.IsDefault = true;
            DockTo(footer, submit, Dock.Right);
            var cancel = ActionButton(L("取消", "Cancel"), CloseSheet);
            cancel.Width = 65;
            cancel.Margin = new Thickness(0,0,9,0);
            DockTo(footer, cancel, Dock.Right);
            if (existing != null)
            {
                var trash = ActionButton(Glyph("trash", Gray, 17), () => Remove(task), L("删除任务", "Delete task"));
                trash.Margin = new Thickness(0,0,9,0);
                DockTo(footer, trash, Dock.Left);
            }
            footer.Children.Add(picker.Summary);
            form.Children.Add(footer);
            if (setAlarm && !String.IsNullOrWhiteSpace(title.Text)) picker.FocusHour();
            else { title.Focus(); title.CaretIndex = title.Text.Length; }
        }

        sealed class ReminderPicker
        {
            internal readonly StackPanel Presets = Line();
            internal readonly Grid Pickers = new Grid();
            internal readonly TextBlock Summary = Label("", 13, Accent, true);
            internal DateTime? Value { get; private set; }

            readonly Button[] days = new Button[42];
            readonly Button[] hours = new Button[24];
            readonly Button[] minutes = new Button[12];
            readonly Button[] shortcuts = new Button[5];
            readonly TextBlock monthLabel = Label("", 15, Ink, true);
            readonly TextBox hour = new TextBox();
            readonly TextBox minute = new TextBox();
            readonly DateTime? original;
            DateTime date, month, firstCell;
            bool explicitDay, updating;
            bool validTime = true;

            readonly Board board;
            string L(string zh, string en) { return board.L(zh, en); }

            internal ReminderPicker(Board owner, DateTime? existing, bool enable, DateTime? initial)
            {
                board = owner;
                original = existing;
                Presets.Margin = new Thickness(0,9,0,16);
                var label = Label(L("提醒", "Reminder"), 13, Gray);
                label.Width = 72;
                Presets.Children.Add(label);
                Shortcut(0, L("不提醒", "None"), () => null);
                Shortcut(1, L("10 分钟后", "In 10 min"), () => DateTime.Now.AddMinutes(10));
                Shortcut(2, L("30 分钟后", "In 30 min"), () => DateTime.Now.AddMinutes(30));
                Shortcut(3, L("1 小时后", "In 1 hour"), () => DateTime.Now.AddHours(1));
                Shortcut(4, L("明早 9 点", "Tomorrow 9 AM"), () => DateTime.Today.AddDays(1).AddHours(9));

                Pickers.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(306) });
                Pickers.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                Pickers.ColumnDefinitions.Add(new ColumnDefinition());
                var calendar = Frame(CalendarPanel(), 16, "#F7F1DB");
                calendar.Padding = new Thickness(12,10,12,11);
                Pickers.Children.Add(calendar);
                var clock = Frame(ClockPanel(), 16, "#F7F1DB");
                clock.Padding = new Thickness(14,10,14,13);
                Grid.SetColumn(clock, 2);
                Pickers.Children.Add(clock);
                DateTime? value = initial ?? existing;
                if (enable && !value.HasValue) value = NextQuarter();
                Assign(value, value.HasValue ? -1 : 0, initial.HasValue || existing.HasValue);
            }

            static DateTime NextQuarter()
            {
                var now = DateTime.Now;
                return now.Date.AddMinutes((int)(now.TimeOfDay.TotalMinutes / 15 + 1) * 15);
            }

            internal void FocusHour() { hour.Focus(); hour.SelectAll(); }

            void Shortcut(int i, string title, Func<DateTime?> when)
            {
                var b = Chip(title, () => Assign(when(), i, i > 0));
                b.Height = 32;
                b.Focusable = false;
                b.Margin = new Thickness(0,0,7,0);
                Presets.Children.Add(b);
                shortcuts[i] = b;
            }

            void HighlightPreset(int selected)
            {
                for (int i = 0; i < shortcuts.Length; i++) {
                    shortcuts[i].Foreground = Paint(i == selected ? Accent : "#52645D");
                    shortcuts[i].Background = Paint(i == selected ? "#DDEEDC" : "#F3EDD5");
                }
            }

            void Assign(DateTime? instant, int preset, bool fixedDay)
            {
                explicitDay = fixedDay;
                var reference = instant ?? NextQuarter();
                date = reference.Date;
                Value = instant;
                validTime = true;
                WriteClock(reference.Hour, reference.Minute);
                ShowMonth(date);
                HighlightPreset(preset);
                Refresh();
            }

            static void Mark(Button b, bool selected, string normal)
            {
                b.Background = selected ? Paint(Accent) : Brushes.Transparent;
                b.Foreground = selected ? Brushes.White : Paint(normal);
            }

            StackPanel CalendarPanel()
            {
                var panel = new StackPanel();
                var nav = new DockPanel { Height = 36 };
                var next = ActionButton(Glyph("right", Gray, 17), () => ShowMonth(month.AddMonths(1)), L("下个月", "Next month"));
                var prev = ActionButton(Glyph("left", Gray, 17), () => ShowMonth(month.AddMonths(-1)), L("上个月", "Previous month"));
                DockTo(nav, next, Dock.Right);
                DockTo(nav, prev, Dock.Right);
                var today = ActionButton(L("今天", "Today"), () => SelectDay(DateTime.Today));
                today.FontSize = 12;
                today.Foreground = Paint(Accent);
                today.Margin = new Thickness(0,0,8,0);
                DockTo(nav, today, Dock.Right);
                monthLabel.Margin = new Thickness(9,0,0,0);
                nav.Children.Add(monthLabel);
                panel.Children.Add(nav);
                var week = new UniformGrid { Columns = 7, Height = 32 };
                foreach (char c in L("一二三四五六日", "MTWTFSS"))
                {
                    var name = Label(c.ToString(), 12, Gray);
                    name.HorizontalAlignment = HorizontalAlignment.Center;
                    week.Children.Add(name);
                }
                panel.Children.Add(week);
                var grid = new UniformGrid { Columns = 7, Rows = 6, Height = 218 };
                for (int i = 0; i < 42; i++)
                {
                    int index = i;
                    var b = ActionButton("", () => SelectDay(firstCell.AddDays(index)));
                    b.Width = b.Height = 33;
                    b.Padding = new Thickness(0);
                    b.Focusable = false;
                    grid.Children.Add(b);
                    days[i] = b;
                }
                panel.Children.Add(grid);
                panel.PreviewMouseWheel += (s,e) => {
                    ShowMonth(month.AddMonths(e.Delta > 0 ? -1 : 1));
                    e.Handled = true;
                };
                return panel;
            }

            void SelectDay(DateTime day)
            {
                explicitDay = true;
                date = day;
                ShowMonth(day);
                ReadClock();
            }

            void ShowMonth(DateTime day)
            {
                if (day.Year < 2 || day.Year > 9998) return;
                month = new DateTime(day.Year, day.Month, 1);
                firstCell = month.AddDays(-(((int)month.DayOfWeek + 6) % 7));
                monthLabel.Text = month.ToString(L("yyyy 年 M 月", "MMM yyyy"), board.UiCulture);
                for (int i = 0; i < days.Length; i++) {
                    DateTime item = firstCell.AddDays(i);
                    days[i].Content = item.Day.ToString();
                    days[i].IsEnabled = item >= DateTime.Today;
                    days[i].FontWeight = item == DateTime.Today ? FontWeights.Bold : FontWeights.Normal;
                }
                HighlightDay();
            }

            void HighlightDay()
            {
                for (int i = 0; i < days.Length; i++)
                {
                    DateTime item = firstCell.AddDays(i);
                    Mark(days[i], Value.HasValue && item == date, item == DateTime.Today ? Accent :
                        item.Month == month.Month ? Ink : "#929884");
                }
            }

            StackPanel ClockPanel()
            {
                var panel = new StackPanel();
                var fields = Line();
                fields.HorizontalAlignment = HorizontalAlignment.Center;
                fields.Height = 61;
                fields.Children.Add(TimeField(hour, L("小时", "Hour")));
                var divider = Label(":", 27, Ink, true);
                divider.Margin = new Thickness(9,0,9,5);
                fields.Children.Add(divider);
                fields.Children.Add(TimeField(minute, L("分钟", "Minute")));
                panel.Children.Add(fields);
                NumberGrid(panel, hours, L("小时", "Hour"), 1);
                NumberGrid(panel, minutes, L("分钟", "Minute"), 5);
                return panel;
            }

            void NumberGrid(StackPanel panel, Button[] numbers, string heading, int step)
            {
                var label = Label(heading, 12, Gray);
                label.Margin = new Thickness(7,5,0,4);
                panel.Children.Add(label);
                var grid = new UniformGrid { Columns = 6 };
                for (int i = 0; i < numbers.Length; i++)
                {
                    int value = i * step;
                    var button = ActionButton(value.ToString("00"), delegate {
                        SetPart(step == 1 ? hour : minute, value);
                    });
                    button.Focusable = false;
                    button.FontSize = 13;
                    button.Padding = new Thickness(0);
                    button.Height = 28;
                    button.Margin = new Thickness(3,0,3,1);
                    numbers[i] = button;
                    grid.Children.Add(button);
                }
                panel.Children.Add(grid);
            }

            Border TimeField(TextBox field, string name)
            {
                field.FontSize = 29;
                field.FontWeight = FontWeights.SemiBold;
                field.MaxLength = 2;
                field.TextAlignment = TextAlignment.Center;
                field.ToolTip = name + L(" · 滚轮或 ↑ ↓ 微调，支持直接输入 0930", " · Scroll, press ↑ ↓ or type 0930");
                InputMethod.SetIsInputMethodEnabled(field, false);
                var frame = Frame(field, 12, "White");
                frame.BorderThickness = new Thickness(1);
                frame.BorderBrush = Paint("#DAD8C5");
                frame.Width = 76;
                frame.Height = 51;
                field.PreviewMouseLeftButtonDown += (s,e) => {
                    field.Focus();
                    field.SelectAll();
                    e.Handled = true;
                };
                field.GotKeyboardFocus += delegate {
                    frame.BorderBrush = Paint(Accent);
                    field.SelectAll();
                };
                field.LostKeyboardFocus += delegate {
                    frame.BorderBrush = Paint("#DAD8C5");
                    if (field.Text.Length == 1) field.Text = "0" + field.Text;
                };
                field.PreviewMouseWheel += (s,e) => {
                    Adjust(field, e.Delta > 0 ? 1 : -1);
                    e.Handled = true;
                };
                field.PreviewKeyDown += (s,e) => {
                    if (e.Key == Key.Up || e.Key == Key.Down) {
                        Adjust(field, e.Key == Key.Up ? 1 : -1);
                        e.Handled = true;
                    }
                    else if (field == minute && (e.Key == Key.Left || e.Key == Key.Back && minute.Text == "")) {
                        FocusHour();
                        e.Handled = true;
                    }
                    else if (field == hour && e.Key == Key.Right) {
                        minute.Focus();
                        minute.SelectAll();
                        e.Handled = true;
                    }
                };
                field.PreviewTextInput += (s,e) => {
                    e.Handled = true;
                    if (field == hour && (e.Text == ":" || e.Text == "：")) {
                        minute.Focus(); minute.SelectAll();
                        return;
                    }
                    if (e.Text.Length != 1 || e.Text[0] < '0' || e.Text[0] > '9') return;
                    string digits = field.SelectionLength > 0 || field.Text.Length == 2 ? e.Text : field.Text + e.Text;
                    field.Text = digits;
                    field.CaretIndex = digits.Length;
                    if (field == hour && (digits.Length == 2 || digits[0] > '2')) {
                        minute.Focus();
                        minute.SelectAll();
                    }
                };
                DataObject.AddPastingHandler(field, (s,e) => {
                    string text = e.DataObject.GetData(DataFormats.UnicodeText) as string;
                    e.CancelCommand();
                    if (text == null) return;
                    string digits = text.Trim().Replace(":", "").Replace("：", "");
                    int value;
                    if (!Int32.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value)) return;
                    if (digits.Length <= 2) SetPart(field, value);
                    else if (digits.Length <= 4) { WriteClock(value / 100, value % 100); ReadClock(); }
                });
                field.TextChanged += delegate { if (!updating) ReadClock(); };
                return frame;
            }

            void Adjust(TextBox field, int delta)
            {
                int number;
                Int32.TryParse(field.Text, out number);
                int limit = field == hour ? 24 : 60;
                SetPart(field, (number + delta + limit) % limit);
                field.SelectAll();
            }

            void SetPart(TextBox field, int number)
            {
                updating = true;
                field.Text = number.ToString("00");
                updating = false;
                ReadClock();
            }

            void WriteClock(int h, int m)
            {
                updating = true;
                hour.Text = h.ToString("00");
                minute.Text = m.ToString("00");
                updating = false;
            }

            void ReadClock()
            {
                int h, m;
                HighlightPreset(-1);
                if (!Int32.TryParse(hour.Text, out h) || h < 0 || h >= 24 ||
                    !Int32.TryParse(minute.Text, out m) || m < 0 || m >= 60)
                {
                    validTime = false;
                    Message(L("小时范围 00–23，分钟范围 00–59", "Use hours 00–23 and minutes 00–59"), true);
                    return;
                }
                validTime = true;
                if (!explicitDay)
                {
                    date = DateTime.Today;
                    if (date.AddHours(h).AddMinutes(m) <= DateTime.Now) date = date.AddDays(1);
                }
                Value = date.AddHours(h).AddMinutes(m);
                if (month.Month != date.Month || month.Year != date.Year) ShowMonth(date);
                Refresh();
            }

            void Refresh()
            {
                HighlightDay();
                for (int i = 0; i < hours.Length; i++)
                    Mark(hours[i], Value.HasValue && Value.Value.Hour == i, Ink);
                for (int i = 0; i < minutes.Length; i++)
                    Mark(minutes[i], Value.HasValue && Value.Value.Minute == i * 5, Ink);
                Validate();
            }

            internal void Message(string text, bool error)
            {
                Summary.Text = text;
                Summary.Foreground = Paint(error ? Colors[3] : Accent);
            }

            internal bool Validate()
            {
                if (!validTime) {
                    Message(L("小时范围 00–23，分钟范围 00–59", "Use hours 00–23 and minutes 00–59"), true);
                    return false;
                }
                if (!Value.HasValue) {
                    Message(L("不设置提醒", "No reminder"), false);
                    return true;
                }
                var value = Value.Value;
                if (value <= DateTime.Now && value != original) {
                    Message(L("时间已过，请选择更晚的时间", "Choose a future time"), true);
                    return false;
                }
                int daysAway = (value.Date - DateTime.Today).Days;
                string when = daysAway == 0 ? L("今天", "Today") : daysAway == 1 ? L("明天", "Tomorrow") :
                    board.DateLabel(value);
                Message(when + "  " + value.ToString("HH:mm") + (value <= DateTime.Now ? L("  已到时", "  Due") : L("  提醒", "")), false);
                return true;
            }
        }
    }
}
