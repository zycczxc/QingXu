using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace QingXu
{
    internal partial class Board
    {
        sealed class FontChoice
        {
            internal readonly string Id, Name, Source;

            internal FontChoice(string name, string source = null)
            {
                Name = name;
                Source = source;
                if (source != null) Id = source.Split('.')[0];
            }
        }

        static readonly FontChoice[] ChineseFonts = {
            new FontChoice("原版手写"),
            new FontChoice("霞鹜文楷", "wenkai.ttf#QingXu Pen"),
            new FontChoice("975 圆体", "yuan.ttf#QingXu Round"),
            new FontChoice("思源黑体", "sans.otf#QingXu Sans"),
            new FontChoice("思源宋体", "serif.otf#QingXu Serif"),
            new FontChoice("得意黑", "smiley.ttf#Smiley Sans Oblique"),
            new FontChoice("马善政毛笔楷书", "mashanzheng.ttf#Ma Shan Zheng"),
            new FontChoice("站酷快乐体", "zcoolkuaile.ttf#ZCOOL KuaiLe")
        };
        static readonly FontChoice[] EnglishFonts = {
            new FontChoice("跟随中文"),
            new FontChoice("Caveat", "caveat.ttf#QingXu Script"),
            new FontChoice("Nunito", "nunito.ttf#QingXu Soft"),
            new FontChoice("Lora", "lora.ttf#QingXu Book")
        };

        FontFamily handwriting;
        bool CustomWritingFont { get { return book.ChineseFont != null || book.EnglishFont != null; } }

        static FontChoice SelectedFont(FontChoice[] choices, string id)
        {
            return choices.FirstOrDefault(f => f.Id == id) ?? choices[0];
        }

        static FontFamily WritingFont(FontChoice chineseFont, FontChoice englishFont)
        {
            // The Latin face must come first because the Chinese fonts also contain Latin glyphs.
            string latin = englishFont.Source == null ? "" : "./fonts/" + englishFont.Source + ", ";
            string han = chineseFont.Source == null ? "./#QingXu Note" : "./fonts/" + chineseFont.Source;
            return new FontFamily(new Uri("pack://application:,,,/"),
                latin + han + ", KaiTi, Microsoft YaHei UI, Segoe UI Emoji");
        }

        void ApplyWritingFont()
        {
            handwriting = WritingFont(SelectedFont(ChineseFonts, book.ChineseFont),
                SelectedFont(EnglishFonts, book.EnglishFont));
            foreach (var name in new[] { "Wordmark", "FocusTitle", "Today", "Next", "Input", "Hint" })
                Part<FrameworkElement>(name).SetValue(TextBlock.FontFamilyProperty, handwriting);
        }

        void EditFonts()
        {
            OpenSheet(L("任务字体", "Task fonts"), 570, settings: true, back: true);
            var han = SelectedFont(ChineseFonts, book.ChineseFont);
            var latin = SelectedFont(EnglishFonts, book.EnglishFont);
            var sample = Label(L("明天 09:30 和 Alex 核对设计稿", "Review designs · 明天 09:30"), 26);
            sample.HorizontalAlignment = HorizontalAlignment.Center;
            var preview = Frame(sample, 9, "#FFF4CD");
            preview.Height = 72;
            if (paper == null) paper = Bitmap("Leaf.png");
            preview.Background = new ImageBrush(paper) { Stretch = Stretch.UniformToFill };
            sheet.Children.Add(preview);

            Section(L("中文", "Chinese"));
            var chineseGrid = new UniformGrid { Columns = 2 };
            sheet.Children.Add(chineseGrid);
            Section(L("英文与数字", "English and numbers"));
            var englishGrid = new UniformGrid { Columns = 2 };
            sheet.Children.Add(englishGrid);

            Action refresh = delegate { sample.FontFamily = WritingFont(han, latin); };
            foreach (var font in ChineseFonts)
                refresh += AddFontChoice(chineseGrid, font, WritingFont(font, EnglishFonts[0]),
                    () => han == font, delegate { han = font; refresh(); });
            foreach (var font in EnglishFonts)
                refresh += AddFontChoice(englishGrid, font, WritingFont(ChineseFonts[0], font),
                    () => latin == font, delegate { latin = font; refresh(); });

            var actions = new DockPanel { Margin = new Thickness(0,18,0,0), LastChildFill = false };
            DockTo(actions, Chip(L("恢复默认", "Reset"), delegate {
                han = ChineseFonts[0];
                latin = EnglishFonts[0];
                refresh();
            }), Dock.Left);
            var save = ActionButton(L("保存", "Save"), delegate {
                book.ChineseFont = han.Id;
                book.EnglishFont = latin.Id;
                ApplyWritingFont();
                Render();
                Preferences();
                Save();
            });
            save.Width = 88;
            save.Background = Paint(Accent);
            save.Foreground = Brushes.White;
            save.IsDefault = true;
            DockTo(actions, save, Dock.Right);
            var cancel = ActionButton(L("取消", "Cancel"), Preferences);
            cancel.Width = 68;
            DockTo(actions, cancel, Dock.Right);
            sheet.Children.Add(actions);
            refresh();
        }

        string FontName(FontChoice font)
        {
            if (!English) return font.Name;
            if (font == EnglishFonts[0]) return "Match Chinese";
            if (font == ChineseFonts[0]) return "Original";
            switch (font.Id)
            {
                case "wenkai": return "LXGW WenKai";
                case "yuan": return "975 Yuan";
                case "sans": return "Source Han Sans";
                case "serif": return "Source Han Serif";
                case "smiley": return "Smiley Sans";
                case "mashanzheng": return "Ma Shan Zheng";
                case "zcoolkuaile": return "ZCOOL KuaiLe";
                default: return font.Name;
            }
        }

        Action AddFontChoice(UniformGrid grid, FontChoice font, FontFamily family, Func<bool> selected, Action select)
        {
            var row = new DockPanel();
            var check = Glyph("check", Accent, 17);
            DockTo(row, check, Dock.Right);
            var name = Label(FontName(font), 19);
            name.FontFamily = family;
            row.Children.Add(name);
            var button = ActionButton(row, select, FontName(font));
            button.Height = 43;
            button.Margin = new Thickness(2);
            button.Padding = new Thickness(12,0,12,0);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            grid.Children.Add(button);
            return delegate {
                bool active = selected();
                button.Background = Paint(active ? "#D7EFE4" : "#FFFFFF");
                check.Visibility = active ? Visibility.Visible : Visibility.Hidden;
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, active ? L("已选择", "Selected") : "");
            };
        }
    }
}
