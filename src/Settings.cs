using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace QingXu
{
    internal partial class Board
    {
        bool backToSettings;

        StackPanel PreferenceGroup(string title)
        {
            var caption = Label(title, 13, "#507169", true);
            caption.Margin = new Thickness(4,14,0,7);
            sheet.Children.Add(caption);
            var group = new StackPanel();
            var card = Frame(group, 14, "#FFFFFF");
            card.BorderBrush = Paint("#E0E7E1");
            card.BorderThickness = new Thickness(1);
            card.Padding = new Thickness(15,2,11,2);
            sheet.Children.Add(card);
            return group;
        }

        static DockPanel PreferenceRow(StackPanel group, string icon, string title, TextBlock detail, string color, string tint)
        {
            if (group.Children.Count > 0)
                group.Children.Add(new Border { Height = 1, Margin = new Thickness(45,0,5,0), Background = Paint("#EDF0EC") });
            var row = new DockPanel { Height = 62, LastChildFill = false };
            var symbol = Frame(Glyph(icon, color, 18), 10, tint);
            symbol.Width = symbol.Height = 33;
            symbol.Margin = new Thickness(0,0,12,0);
            DockTo(row, symbol, Dock.Left);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Label(title, 15, "#203D39", true));
            if (detail != null)
            {
                detail.Margin = new Thickness(0,3,0,0);
                words.Children.Add(detail);
            }
            DockTo(row, words, Dock.Left);
            group.Children.Add(row);
            return row;
        }

        CheckBox Switch(DockPanel row, string title, bool on, Action<CheckBox> change)
        {
            var toggle = new CheckBox { IsChecked = on, Style = (Style)root.Resources["PreferenceSwitch"],
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9,0,0,0) };
            AutomationProperties.SetName(toggle, title);
            toggle.Click += delegate {
                change(toggle);
                if (!SystemParameters.ClientAreaAnimation) return;
                var knob = (FrameworkElement)toggle.Template.FindName("Knob", toggle);
                if (knob == null) return;
                var move = new TranslateTransform();
                knob.RenderTransform = move;
                move.BeginAnimation(TranslateTransform.XProperty,
                    new DoubleAnimation(toggle.IsChecked == true ? -18 : 18, 0, TimeSpan.FromMilliseconds(145)) {
                        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                        FillBehavior = FillBehavior.Stop
                    });
            };
            DockTo(row, toggle, Dock.Right);
            return toggle;
        }

        void Preferences()
        {
            OpenSheet(L("设置", "Settings"), 604, settings: true);
            var general = PreferenceGroup(L("常规", "General"));
            var language = PreferenceRow(general, "language", L("界面语言", "Language"), null, "#376F99", "#EAF2FD");
            var options = Line();
            var track = Frame(options, 12, "#EFF3F0");
            track.Padding = new Thickness(3);
            track.VerticalAlignment = VerticalAlignment.Center;
            track.Margin = new Thickness(0,0,5,0);
            DockTo(language, track, Dock.Right);
            foreach (bool english in new[] { false, true })
            {
                var label = english ? "English" : "简体中文";
                bool current = english == English;
                var option = ActionButton(label, delegate {
                    if (english == English) return;
                    book.EnglishUI = english;
                    ApplyLanguage();
                    Render();
                    Preferences();
                    Save();
                });
                option.Height = 29;
                option.Width = 83;
                option.FontSize = 13;
                option.Padding = new Thickness(0);
                option.Foreground = Paint(current ? "White" : "#506960");
                if (current) option.Background = Paint(Accent);
                AutomationProperties.SetItemStatus(option, current ? L("已选择", "Selected") : "");
                options.Children.Add(option);
            }

            var fontRow = PreferenceRow(general, "type", L("任务字体", "Task fonts"), null, "#785A9B", "#F3EDFA");
            var summary = Line();
            var names = FontName(SelectedFont(ChineseFonts, book.ChineseFont)) + "  ·  " +
                FontName(SelectedFont(EnglishFonts, book.EnglishFont));
            var value = Label(names, 14, "#42615A");
            value.MaxWidth = 330;
            value.Margin = new Thickness(0,0,9,0);
            summary.Children.Add(value);
            summary.Children.Add(Glyph("right", "#77908A", 15));
            DockTo(fontRow, ActionButton(summary, EditFonts, L("更改任务字体", "Change task fonts")), Dock.Right);

            string sound = L("提醒音", "Reminder sound");
            var soundRow = PreferenceRow(general, "bell", sound, null, "#AD701F", "#FFF3D9");
            Switch(soundRow, sound, !book.Muted, toggle => { book.Muted = toggle.IsChecked != true; Save(); });

            var shortcuts = PreferenceGroup(L("快捷操作", "Shortcuts"));
            string global = ShortcutTitle(null);
            var globalHint = Label(book.ShortcutKey == 0 ? L("全局热键 · 连按两次 Ctrl", "Global shortcut · Press Ctrl twice") :
                L("全局热键", "Global shortcut"), 12, "#60756F");
            var main = PreferenceRow(shortcuts, "keys", global, globalHint, Accent, "#DFF3EA");
            bool mainKeyConflict = shortcutFallback;
            Switch(main, global, !book.DisableShortcut, toggle => {
                if (!ApplyShortcut(book.ShortcutKey, book.ShortcutModifiers, toggle.IsChecked != true))
                {
                    toggle.IsChecked = !book.DisableShortcut;
                    Notice(ShortcutConflict);
                }
                else if (mainKeyConflict) Preferences();
            });
            ShortcutButton(main, null, shortcutFallback);
            string transparent = ShortcutTitle(transparencyShortcut);
            var glassHint = Label(L("淡化便签纸张，保留文字", "Keep text, fade the paper"), 12, "#60756F");
            var glass = PreferenceRow(shortcuts, "layers", transparent, glassHint, "#46769F", "#EAF2FD");
            string pass = ShortcutTitle(clickShortcut);
            var hint = Label("", 12, "#60756F");
            var through = PreferenceRow(shortcuts, "pointer", pass, hint, "#87613B", "#FBF0E3");
            var click = Switch(through, pass, ClickThrough, toggle => ToggleClickThrough());
            var clickKey = ShortcutButton(through, clickShortcut, clickShortcut.Conflict);
            Action sync = delegate {
                bool available = book.TransparentNotes;
                click.IsEnabled = clickKey.IsEnabled = available;
                click.IsChecked = ClickThrough;
                hint.Text = available ? L("让点击穿过透明便签", "Click windows behind notes") :
                    L("开启透明模式后可用", "Enable transparent notes first");
                click.Opacity = available ? 1 : .45;
            };
            Switch(glass, transparent, book.TransparentNotes, toggle => { ToggleTransparency(); sync(); });
            ShortcutButton(glass, transparencyShortcut, transparencyShortcut.Conflict);
            sync();

            var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0,13,0,0) };
            DockTo(footer, FooterLink("help", L("使用指南与快捷键", "Guide & keyboard shortcuts"), Accent, Guide), Dock.Left);
            var exit = FooterLink("power", L("退出轻序", "Quit QingXu"), "#A15042", Quit);
            exit.ToolTip = L("退出后将停止提醒", "Reminders stop until you reopen QingXu");
            DockTo(footer, exit, Dock.Right);
            sheet.Children.Add(footer);
        }

        static Button FooterLink(string icon, string title, string color, Action action)
        {
            var content = Line();
            content.Children.Add(Glyph(icon, color, 16));
            var name = Label(title, 13, color);
            name.Margin = new Thickness(7,0,0,0);
            content.Children.Add(name);
            var button = ActionButton(content, action);
            AutomationProperties.SetName(button, title);
            return button;
        }

        void Guide()
        {
            OpenSheet(L("使用指南", "Quick guide"), 554, settings: true, back: true);
            var group = PreferenceGroup(L("任务面板", "Task board"));
            foreach (var item in new[] {
                new[] { "Ctrl + N", L("新建任务", "New task") },
                new[] { "Ctrl + F", L("搜索任务或附件", "Find tasks or attachments") },
                new[] { "Esc", L("关闭弹窗或隐藏面板", "Close a dialog or hide the board") }
            })
            {
                var row = new DockPanel { Height = 43 };
                DockTo(row, KeyCaps(item[0], false), Dock.Right);
                row.Children.Add(Label(item[1]));
                group.Children.Add(row);
            }
            Section(L("桌面便签", "Desktop notes"));
            foreach (string text in new[] {
                L("拖动线圈移动整本，滚轮翻页，点页码回到第一页。", "Drag the rings to move the notebook. Scroll to flip pages or click the page number to go back to the first page."),
                L("点任一底角贴到桌面，也可以直接拖动纸面。点「＋」输入任务，按 Enter 添加。", "Click either bottom corner to post a note, or drag the page to place it. Click + and press Enter to add a task."),
                L("鼠标穿透时，可用热键或在系统托盘右键点击轻序，取消「便签鼠标穿透」。", "To interact with notes again, use the shortcut or right-click the tray icon and turn off Click-through."),
                L("关闭窗口后仍会提醒。退出应用后，错过的提醒会在下次启动时补发。", "Closing the window keeps reminders active. Missed reminders appear the next time you start QingXu.")
            })
            {
                var paragraph = Label(text, 14);
                paragraph.TextWrapping = TextWrapping.Wrap;
                paragraph.Margin = new Thickness(0,3,0,9);
                sheet.Children.Add(paragraph);
            }
        }
    }
}
