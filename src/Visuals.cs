using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Automation;

namespace QingXu
{
    internal partial class Board
    {
        internal const string Accent = "#206859";
        internal const string Ink = "#20324D";
        internal const string Gray = "#616D69";
        internal static readonly string[] Colors = { "#849290", "#2F7F6F", "#9B651E", "#B64333" };
        static readonly string[] ChinesePriorities = { "无优先级", "低优先级", "中优先级", "高优先级" };
        static readonly string[] EnglishPriorities = { "No priority", "Low", "Medium", "High" };
        string[] Priorities { get { return English ? EnglishPriorities : ChinesePriorities; } }
        static readonly Dictionary<string, Brush> brushes = new Dictionary<string, Brush>();
        static readonly Dictionary<string, string> paths = new Dictionary<string, string>
        {
            {"language", "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2 M2 12H22 M12 2C5 7 5 17 12 22C19 17 19 7 12 2"},
            {"type", "M3 20L9 4L15 20 M5 15H13 M15 9H22 M18.5 9V20"},
            {"keys", "M4 5H20Q22 5 22 7V17Q22 19 20 19H4Q2 19 2 17V7Q2 5 4 5Z M6 9h.2 M10 9h.2 M14 9h.2 M18 9h.2 M6 12h.2 M10 12h.2 M14 12h.2 M18 12h.2 M8 15H16"},
            {"layers", "M2 8L12 3L22 8L12 13Z M2 12L12 17L22 12 M2 16L12 21L22 16"},
            {"pointer", "M4 3L20 11L13 13L10 20Z M14 14L20 20 M14 4V2 M18 6L20 4"},
            {"power", "M12 2V11 M6 5A9 9 0 1 0 18 5"},
            {"help", "M12 2A10 10 0 1 0 12 22A10 10 0 1 0 12 2 M9 9Q9 6 12 6Q15 6 15 9C15 12 12 11 12 14 M12 17v.3"},
            {"play", "M6 4Q6 2 8 3L21 11Q22 12 21 13L8 21Q6 22 6 20Z"},
            {"pause", "M6 4H9V20H6Z M15 4H18V20H15Z"},
            {"sort", "M3 6H21 M3 12H15 M3 18H9"},
            {"left", "M15 5L8 12L15 19"},
            {"right", "M9 5L16 12L9 19"},
            {"search", "M18 10 A8 8 0 1 1 2 10 A8 8 0 1 1 18 10 M16 16 L22 22"},
            {"plus", "M4 12H20 M12 4V20"},
            {"folder", "M2 6Q2 4 4 4H9L12 7H20Q22 7 22 9V18Q22 20 20 20H4Q2 20 2 18Z M2 10H22"},
            {"clip", "M20 11L11 20A6 6 0 0 1 2.5 11.5L12 2A4 4 0 0 1 17.7 7.7L8 17.4A2 2 0 0 1 5.2 14.6L14 5.8"},
            {"close", "M5 5L19 19 M19 5L5 19"},
            {"min", "M4 12H20"},
            {"down", "M5 9L12 16L19 9"},
            {"up", "M12 20V4 M5 11L12 4L19 11"},
            {"check", "M5 12L10 17L20 6"},
            {"done", "M21.5 11 A9.6 9.6 0 1 1 16 3 M8 11L12 15L21 5"},
            {"pin", "M6 3H18 M8 3V10L4 14V15H20V14L16 10V3 M12 15V22"},
            {"bell", "M6 9 A6 6 0 0 1 18 9 Q18 14 21 16V17H3V16Q6 14 6 9 M10 20 Q12 23 14 20 M12 3V2"},
            {"flag", "M5 22V3 Q9 1 13 3 Q17 5 21 3V14Q17 16 13 14 Q9 12 5 14"},
            {"settings", "M10 2L14 2L15 4.5L17 5.6L19.8 5.3L22 9L20 11V13L22 15L19.8 18.7L17 18.4L15 19.5L14 22H10L9 19.5L7 18.4L4.2 18.7L2 15L4 13V11L2 9L4.2 5.3L7 5.6L9 4.5Z M15.5 12 A3.5 3.5 0 1 1 8.5 12 A3.5 3.5 0 1 1 15.5 12"},
            {"trash", "M3 6H21 M9 6V3H15V6 M5 6L6 21H18L19 6 M10 10V17 M14 10V17"},
            {"edit", "M4 16L17 3L21 7L8 20L3 21Z M14 6L18 10"},
            {"back", "M10 5L3 11L10 17 M4 11H15Q21 11 21 18"},
            {"clock", "M22 12A10 10 0 1 1 2 12A10 10 0 1 1 22 12 M12 6V12L16 14"},
            {"calendar", "M3 5H21V21H3Z M7 2V7 M17 2V7 M3 10H21 M8 15H10 M14 15H16"},
            {"grip", "M9 5v.1 M15 5v.1 M9 12v.1 M15 12v.1 M9 19v.1 M15 19v.1"}
        };

        internal static Stream Asset(string name)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        }

        internal static BitmapImage Bitmap(string name)
        {
            using (var stream = Asset(name))
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        internal static Brush Paint(string hex)
        {
            Brush result;
            if (!brushes.TryGetValue(hex, out result))
            {
                result = (Brush)new BrushConverter().ConvertFromString(hex);
                result.Freeze();
                brushes.Add(hex, result);
            }
            return result;
        }

        internal static Viewbox Glyph(string key, string color, double size, bool solid = false)
        {
            var path = new System.Windows.Shapes.Path {
                Data = Geometry.Parse(paths[key]), Stroke = Paint(color),
                StrokeThickness = key == "grip" ? 3.4 : key == "up" || key == "check" ? 2.4 : 1.8,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Fill = solid ? Paint(color) : null
            };
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
        }

        internal static TextBlock Label(string text, double size = 14, string color = Ink, bool bold = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = Paint(color),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        }

        static StackPanel Level(int priority)
        {
            var bars = Line();
            string color = Colors[priority];
            if (priority == 3)
            {
                var star = Star(color);
                star.Width = star.Height = 16;
                star.Stretch = Stretch.Fill;
                bars.Children.Add(star);
                return bars;
            }
            for (int i = 1; i <= 3; i++)
            {
                var bar = Frame(null, 1.5, i <= priority ? color : "#D8D7C3");
                bar.Width = 3;
                bar.Height = i * 4 + 1;
                bar.VerticalAlignment = VerticalAlignment.Bottom;
                bar.Margin = new Thickness(1,0,1,0);
                bars.Children.Add(bar);
            }
            return bars;
        }

        internal static Button ActionButton(object content, Action action, string tip = null)
        {
            var button = new Button { Content = content, ToolTip = tip, Height = 34, MinWidth = 32 };
            if (tip != null) AutomationProperties.SetName(button, tip);
            button.Click += delegate { action(); };
            return button;
        }

        internal static StackPanel Line()
        {
            return new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        }

        internal static void DockTo(DockPanel parent, UIElement item, Dock side)
        {
            DockPanel.SetDock(item, side);
            parent.Children.Add(item);
        }

        internal static Border Frame(UIElement content, double radius, string background)
        {
            return new Border { Child = content, CornerRadius = new CornerRadius(radius), Background = Paint(background) };
        }
    }
}


