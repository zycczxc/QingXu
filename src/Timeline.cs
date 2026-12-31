using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace QingXu
{
    internal partial class Board
    {
        Canvas timeline;
        Border clockTag;
        TextBlock clockLabel;
        Rectangle cursorLine;
        DateTime drawnMinute;
        const double Gutter = 9;

        void BindTimeline()
        {
            timeline = Part<Canvas>("Timeline");
            timeline.SizeChanged += delegate { DrawTimeline(DateTime.Now); };
            timeline.MouseMove += (s,e) => {
                var marker = e.OriginalSource as FrameworkElement;
                if (marker != null && marker.DataContext is DateTime)
                {
                    PositionCursor((DateTime)marker.DataContext, "");
                    return;
                }
                DateTime time = TimeAt(e.GetPosition(timeline).X);
                PositionCursor(time, time.Date != DateTime.Today ? L("明天 ", "Tomorrow ") : "");
            };
            timeline.MouseLeave += delegate { PositionCursor(DateTime.Now, ""); };
            timeline.MouseLeftButtonDown += (s,e) => {
                Edit(null, false, true, TimeAt(e.GetPosition(timeline).X));
                e.Handled = true;
            };
            ToolTipService.SetInitialShowDelay(timeline, 1200);
        }

        DateTime TimeAt(double x)
        {
            double ratio = Math.Max(0, Math.Min(1, (x - Gutter) / (timeline.ActualWidth - 2 * Gutter)));
            var result = DateTime.Today.AddMinutes(Math.Round(ratio * 96) * 15);
            return result <= DateTime.Now ? result.AddDays(1) : result;
        }

        double TimeX(double minutes)
        {
            return Gutter + (timeline.ActualWidth - Gutter * 2) * minutes / 1440;
        }

        void PositionCursor(DateTime instant, string prefix)
        {
            if (clockTag == null) return;
            double x = TimeX(instant.TimeOfDay.TotalMinutes);
            if (instant > DateTime.Today && instant.TimeOfDay == TimeSpan.Zero && prefix.Length > 0 &&
                Mouse.GetPosition(timeline).X > timeline.ActualWidth / 2) x = TimeX(1440);
            clockLabel.Text = prefix + instant.ToString("HH:mm");
            clockTag.Width = prefix.Length > 0 ? (English ? 117 : 83) : 51;
            Canvas.SetLeft(clockTag, Math.Max(0, Math.Min(x - clockTag.Width / 2, timeline.ActualWidth - clockTag.Width)));
            Canvas.SetLeft(cursorLine, x - 1);
        }

        void DrawTimeline(DateTime now)
        {
            if (timeline.ActualWidth < 100) return;
            drawnMinute = now;
            timeline.Children.Clear();
            for (int i = 0; i <= 96; i++)
            {
                double x = TimeX(i * 15);
                bool major = i % 12 == 0;
                var tick = new Rectangle {
                    Width = 1, Height = major ? 18 : i % 4 == 0 ? 13 : 7,
                    Fill = Paint(i * 15 < now.TimeOfDay.TotalMinutes ? "#C7CCBF" : major ? "#62786D" : "#98AAA2")
                };
                Canvas.SetLeft(tick, x);
                Canvas.SetTop(tick, 41 - tick.Height);
                timeline.Children.Add(tick);
                if (!major) continue;
                var label = Label((i / 4).ToString("00"), 11.5, "#657673");
                label.Width = 18;
                label.TextAlignment = TextAlignment.Center;
                Canvas.SetLeft(label, x - 9);
                Canvas.SetTop(label, 44);
                timeline.Children.Add(label);
            }
            cursorLine = new Rectangle { Fill = Paint(Accent), Width = 2, Height = 25, IsHitTestVisible = false };
            Canvas.SetTop(cursorLine, 17);
            timeline.Children.Add(cursorLine);
            clockLabel = Label("", 12, "White", true);
            clockLabel.TextAlignment = TextAlignment.Center;
            clockTag = Frame(clockLabel, 8, Accent);
            clockTag.Height = 21;
            clockTag.IsHitTestVisible = false;
            timeline.Children.Add(clockTag);
            PositionCursor(now, "");

            var tasks = active.Where(t => t.Reminder.HasValue && !t.Acknowledged && t.Reminder.Value.Date == now.Date);
            foreach (var group in tasks.GroupBy(t => Math.Round(t.Reminder.Value.TimeOfDay.TotalMinutes / 30)))
            {
                var task = group.First();
                var dot = Frame(null, 6, task.Priority == 0 ? Accent : Colors[task.Priority]);
                dot.Width = dot.Height = 11;
                dot.BorderBrush = Brushes.White;
                dot.BorderThickness = new Thickness(2);
                var button = ActionButton(dot, () => {
                    if (group.Count() == 1) Edit(task, false, true);
                    else {
                        OpenSheet(L("附近的提醒", "Nearby reminders"));
                        foreach (var entry in group.OrderBy(t => t.Reminder))
                            Choice(entry.Reminder.Value.ToString("HH:mm") + "     " + entry.Title, false, () => Edit(entry, false, true));
                    }
                }, String.Join("\n", group.Select(t => t.Reminder.Value.ToString("HH:mm") + "  " + t.Title)));
                button.DataContext = task.Reminder.Value;
                button.Width = button.MinWidth = 13;
                button.Height = 20;
                button.Padding = new Thickness(0);
                Canvas.SetTop(button, 24);
                Canvas.SetLeft(button, TimeX(task.Reminder.Value.TimeOfDay.TotalMinutes) - 6.5);
                timeline.Children.Add(button);
            }
        }
    }
}
