using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QingXu
{
    internal partial class Board
    {
        // Match a time expression only at the start, separated from the task by whitespace.
        static readonly Regex SchedulePrefix = new Regex(
            @"^(?:(?<delay>[1-9][0-9]{0,3})\s*分钟后|in\s+(?<delay>[1-9][0-9]{0,3})\s*(?:min|minutes?)|(?<day>今天|明天|后天|today|tomorrow)?\s*(?<hour>[01]?[0-9]|2[0-3])[:：](?<minute>[0-5][0-9]))\s+(?<task>.+)$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        bool literalTitle;
        Border suggestion;

        static DateTime? ParseSchedule(string text, DateTime now, out string title)
        {
            title = text.Trim();
            var match = SchedulePrefix.Match(title);
            if (!match.Success) return null;
            title = match.Groups["task"].Value;
            if (match.Groups["delay"].Success)
                return now.AddMinutes(Int32.Parse(match.Groups["delay"].Value));
            string day = match.Groups["day"].Value;
            var point = now.Date.AddDays(day == "明天" || day.Equals("tomorrow", StringComparison.OrdinalIgnoreCase) ? 1 : day == "后天" ? 2 : 0)
                .AddHours(Int32.Parse(match.Groups["hour"].Value))
                .AddMinutes(Int32.Parse(match.Groups["minute"].Value));
            return day.Length == 0 && point <= now ? point.AddDays(1) : point;
        }

        DateTime? ReadDraft(out string title)
        {
            title = input.Text.Trim();
            return literalTitle ? null : ParseSchedule(title, DateTime.Now, out title);
        }

        void BindQuickEntry()
        {
            suggestion = Part<Border>("Suggestion");
            var clear = Part<Button>("KeepText");
            clear.Content = Glyph("close", Accent, 12);
            clear.Click += delegate {
                literalTitle = true;
                suggestion.Visibility = Visibility.Collapsed;
                input.Focus();
                input.CaretIndex = input.Text.Length;
            };
            Part<Button>("ReviewTime").Click += delegate { Edit(null, false, true); };
            input.TextChanged += delegate {
                if (input.Text.Length == 0) literalTitle = false;
                Part<TextBlock>("Hint").Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                RefreshSuggestion();
            };
        }

        void RefreshSuggestion()
        {
            string title;
            var time = ReadDraft(out title);
            suggestion.Visibility = time.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (!time.HasValue) return;
            var review = Part<Button>("ReviewTime");
            review.Content = When(time.Value);
            review.Foreground = Paint(time <= DateTime.Now ? Colors[3] : Accent);
        }
    }
}
