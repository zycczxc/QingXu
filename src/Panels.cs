using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;

namespace QingXu
{
    internal partial class Board
    {
        void OpenSheet(string title, double width = 444, FrameworkElement accessory = null)
        {
            HideToast();
            sheet.Children.Clear();
            shade.Visibility = Visibility.Visible;
            var dialog = Part<Border>("Sheet");
            dialog.Width = width;
            var slide = new TranslateTransform();
            dialog.RenderTransform = slide;
            slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(145))
                { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            var head = new DockPanel { Margin = new Thickness(0,0,0,18) };
            DockTo(head, ActionButton(Glyph("close", Gray, 17), CloseSheet, "关闭"), Dock.Right);
            if (accessory != null) DockTo(head, accessory, Dock.Right);
            head.Children.Add(Written(title, 25));
            sheet.Children.Add(head);
            KeyboardNavigation.SetTabNavigation(shade, KeyboardNavigationMode.Cycle);
            shade.Focusable = true;
            shade.Focus();
        }

        void CloseSheet()
        {
            shade.Visibility = Visibility.Collapsed;
            sheet.Children.Clear();
            Keyboard.ClearFocus();
        }

        static Border Field(TextBox field)
        {
            var box = Frame(field, 9, "#F4EFDA");
            box.Padding = new Thickness(10,0,10,0);
            box.Height = 41;
            box.BorderBrush = Brushes.Transparent;
            box.BorderThickness = new Thickness(1);
            field.GotKeyboardFocus += delegate { box.BorderBrush = Paint("#76A99A"); };
            field.LostKeyboardFocus += delegate { box.BorderBrush = Brushes.Transparent; };
            return box;
        }

        static Button Chip(string text, Action click)
        {
            var button = ActionButton(text, click);
            button.Padding = new Thickness(11,4,11,4);
            button.Background = Paint("#F3EDD5");
            button.FontSize = 13;
            return button;
        }

        void Section(string title)
        {
            var label = Label(title, 13, Gray, true);
            label.Margin = new Thickness(0,19,0,9);
            sheet.Children.Add(label);
        }

        void Choice(string title, bool selected, Action choose, string color = Ink)
        {
            var row = new DockPanel();
            if (selected) DockTo(row, Glyph("check", Accent, 18), Dock.Right);
            row.Children.Add(Label(title, 14, color));
            var button = ActionButton(row, choose);
            button.Height = 43;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(10,0,10,0);
            if (selected) button.Background = Paint("#DDEEDC");
            sheet.Children.Add(button);
        }

        void SortOptions()
        {
            OpenSheet("当前聚焦");
            Choice("按紧急程度排序", !book.Manual, delegate { book.AutoSort(); CloseSheet(); Commit(); });
            Choice("手动排序", book.Manual, delegate {
                if (!book.Manual)
                {
                    book.Items = active.Concat(book.Items.Where(t => t.Completed.HasValue)).ToList();
                    book.Manual = true;
                }
                CloseSheet();
                Commit();
            });
            var help = Label("到时和一小时内提醒的任务优先，其余按优先级和提醒时间排列。拖动可切换到手动排序。", 13, Gray);
            help.TextWrapping = TextWrapping.Wrap;
            help.Margin = new Thickness(8,10,8,6);
            sheet.Children.Add(help);
            Section("聚焦任务上限");
            var count = new UniformGrid { Rows = 1 };
            foreach (int number in new[] { 3, 5, 7 })
            {
                var option = Chip(number + " 项", delegate {
                    book.Limit = number;
                    CloseSheet();
                    Commit();
                });
                option.Margin = new Thickness(2);
                if (book.Limit == number) { option.Foreground = Brushes.White; option.Background = Paint(Accent); }
                count.Children.Add(option);
            }
            sheet.Children.Add(count);
        }

        void PriorityMenu()
        {
            OpenSheet("任务优先级");
            foreach (int p in new[] { 3, 2, 1, 0 })
                Choice(Priorities[p], p == draft.Priority, delegate {
                    draft.Priority = p;
                    Part<Button>("Priority").Content = Glyph("flag", Colors[p], 19, p > 0);
                    CloseSheet();
                    input.Focus();
                }, Colors[p]);
        }

        void ChangeHistory(IEnumerable<Todo> tasks, bool delete)
        {
            var selected = tasks.Where(t => t.Completed.HasValue).ToDictionary(t => t, t => t.Completed);
            if (selected.Count == 0) return;
            Action revert;
            if (delete)
            {
                var original = book.Items;
                book.Items = original.Where(t => !selected.ContainsKey(t)).ToList();
                revert = () => book.Items = original;
            }
            else
            {
                foreach (var task in selected.Keys) task.Completed = null;
                revert = delegate {
                    foreach (var pair in selected) pair.Key.Completed = pair.Value;
                };
            }
            CloseSheet();
            Commit();
            if (!dirty) Notice((delete ? "已删除 " : "已恢复 ") + selected.Count + " 项任务", revert);
        }

        void History()
        {
            OpenSheet("已完成", 508);
            var query = new TextBox { FontSize = 15, ToolTip = "搜索已完成的任务或附件名" };
            sheet.Children.Add(Field(query));
            var checks = new Dictionary<Todo, CheckBox>();
            var checkStyle = (Style)root.Resources["HistoryCheck"];
            var toolbar = new DockPanel { Margin = new Thickness(0,12,0,8) };
            var all = new CheckBox { Style = checkStyle, FontSize = 14, Foreground = Paint(Ink) };
            DockTo(toolbar, all, Dock.Left);
            var count = Label("", 13, Gray);
            count.Margin = new Thickness(10,0,0,0);
            Func<IEnumerable<Todo>> selected = () => checks.Where(p => p.Value.IsChecked == true).Select(p => p.Key);
            var delete = Chip("批量删除", () => ChangeHistory(selected(), true));
            delete.Foreground = Paint(Colors[3]);
            delete.Background = Paint("#F9E7D9");
            delete.Margin = new Thickness(8,0,0,0);
            DockTo(toolbar, delete, Dock.Right);
            var restore = Chip("批量恢复", () => ChangeHistory(selected(), false));
            restore.Foreground = Brushes.White;
            restore.Background = Paint(Accent);
            DockTo(toolbar, restore, Dock.Right);
            toolbar.Children.Add(count);
            sheet.Children.Add(toolbar);

            bool syncing = false;
            Action updateSelection = delegate {
                if (syncing) return;
                int n = selected().Count();
                all.IsEnabled = checks.Count > 0;
                syncing = true;
                all.IsChecked = n == 0 ? false : n == checks.Count ? true : (bool?)null;
                syncing = false;
                count.Text = n == 0 ? "共 " + checks.Count + " 项" : "已选 " + n + " / " + checks.Count;
                delete.IsEnabled = restore.IsEnabled = n > 0;
            };
            RoutedEventHandler toggleAll = delegate {
                if (syncing) return;
                bool select = checks.Values.Any(c => c.IsChecked != true);
                syncing = true;
                foreach (var check in checks.Values) check.IsChecked = select;
                syncing = false;
                updateSelection();
            };
            all.Checked += toggleAll;
            all.Unchecked += toggleAll;

            var results = new StackPanel();
            var viewer = new ScrollViewer { Content = results, MaxHeight = 395,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            sheet.Children.Add(viewer);
            Action update = null;
            update = delegate {
                var keep = new HashSet<Todo>(selected());
                checks.Clear();
                results.Children.Clear();
                string filter = query.Text.Trim();
                all.Content = filter.Length == 0 ? "全选" : "全选结果";
                var source = book.Items.Where(t => t.Completed.HasValue).OrderByDescending(t => t.Completed);
                foreach (var task in source.Where(t => MatchesTask(t, filter)))
                {
                    var row = new DockPanel { Height = 48 };
                    DockTo(row, ActionButton(Glyph("trash", Gray, 16), () => Remove(task), "删除"), Dock.Right);
                    DockTo(row, ActionButton(Glyph("back", Accent, 18),
                        () => ChangeHistory(new[] { task }, false), "恢复任务"), Dock.Right);
                    Action refreshLinks = delegate {
                        Save();
                        double offset = viewer.VerticalOffset;
                        update();
                        viewer.ScrollToVerticalOffset(offset);
                    };
                    if (task.Attachments != null && task.Attachments.Count > 0)
                        DockTo(row, AttachmentButton(this, task, refreshLinks), Dock.Right);
                    string match = MatchingFile(task, filter);
                    if (match != null)
                    {
                        var link = SearchLink(task, match, refreshLinks);
                        link.Width = 106;
                        DockTo(row, link, Dock.Right);
                    }
                    var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                    info.Children.Add(CustomWritingFont ? Written(task.Title, 15) : Label(task.Title));
                    info.Children.Add(Label(When(task.Completed.Value) + " 完成", 12, Gray));
                    var check = new CheckBox { Style = checkStyle, Content = info, IsChecked = keep.Contains(task),
                        ToolTip = task.Title, Margin = new Thickness(0,1,6,1) };
                    System.Windows.Automation.AutomationProperties.SetName(check, task.Title);
                    check.Checked += delegate { updateSelection(); };
                    check.Unchecked += delegate { updateSelection(); };
                    checks.Add(task, check);
                    row.Children.Add(check);
                    results.Children.Add(row);
                }
                updateSelection();
                if (results.Children.Count == 0)
                    results.Children.Add(Label(query.Text.Length > 0 ? "没有匹配的任务" : "还没有完成的任务", 14, Gray));
                viewer.ScrollToTop();
            };
            query.TextChanged += delegate { update(); };
            update();
            query.Focus();
        }

        void Preferences()
        {
            OpenSheet("设置");
            var fonts = new DockPanel { Margin = new Thickness(0,0,0,9) };
            DockTo(fonts, Chip("更改", EditFonts), Dock.Right);
            var currentFonts = Label("任务字体    " + SelectedFont(ChineseFonts, book.ChineseFont).Name +
                "  ·  " + SelectedFont(EnglishFonts, book.EnglishFont).Name);
            fonts.Children.Add(currentFonts);
            sheet.Children.Add(fonts);
            Choice("双击 Ctrl 显示或隐藏", !book.DisableShortcut, delegate {
                book.DisableShortcut = !book.DisableShortcut;
                Save();
                Preferences();
            });
            Choice("提醒时播放提示音", !book.Muted, delegate {
                book.Muted = !book.Muted;
                Save();
                Preferences();
            });
            Section("快捷键");
            sheet.Children.Add(Label("Ctrl+N    新建任务       Ctrl+F    搜索       Esc    隐藏", 13, Gray));
            Section("桌面便签");
            Choice("便签透明化", book.TransparentNotes, delegate {
                ToggleTransparency();
                Preferences();
            });
            var noteHelp = Label("拖动顶部线圈移动整本便签，松手后记住位置。滚轮翻页，点页码回到第一页。拖动纸面撕下单页，也可点右下折角。点 + 或在空白页写下任务，按回车添加。", 13, Gray);
            noteHelp.TextWrapping = TextWrapping.Wrap;
            sheet.Children.Add(noteHelp);
            Section("轻序");
            var help = Label("关闭窗口后，轻序会在系统托盘继续提醒。退出应用后，错过的提醒会在下次启动时补发。", 13, Gray);
            help.TextWrapping = TextWrapping.Wrap;
            sheet.Children.Add(help);
            Choice("退出轻序", false, Quit, Colors[3]);
        }
    }
}
