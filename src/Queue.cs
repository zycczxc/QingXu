using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QingXu
{
    internal partial class Board
    {
        enum View { Later, All, Important }
        View filter, beforeSearch;
        readonly Button[] filters = new Button[3];
        TextBox searchBox;
        List<Todo> queue = new List<Todo>();
        readonly Dictionary<int, Border> visibleRows = new Dictionary<int, Border>();

        void BindQueue()
        {
            searchBox = Part<TextBox>("Find");
            SetupButton("Search", "search", 20, () => ShowSearch(!searchBox.IsVisible), "#405F5B");
            var panel = Part<StackPanel>("Filters");
            foreach (View option in Enum.GetValues(typeof(View)))
            {
                var button = ActionButton("", () => SelectFilter(option));
                button.Height = 33;
                button.FontSize = 13;
                button.Width = 80;
                button.Margin = new Thickness(0,0,2,0);
                button.Padding = new Thickness(0);
                filters[(int)option] = button;
                panel.Children.Add(button);
            }
            searchBox.TextChanged += delegate {
                Part<TextBlock>("FindHint").Visibility = searchBox.Text == "" ? Visibility.Visible : Visibility.Collapsed;
                SelectFilter(filter);
            };
            laterScroll.ScrollChanged += delegate { LayoutQueue(); };
            later.SizeChanged += delegate { LayoutQueue(); };
        }

        void ShowSearch(bool show)
        {
            if (show && searchBox.IsVisible) { searchBox.Focus(); searchBox.SelectAll(); return; }
            if (show) beforeSearch = filter;
            Part<Border>("FindBox").Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Part<StackPanel>("Identity").Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            Part<Button>("Search").Content = Glyph(show ? "close" : "search", "#405F5B", 20);
            searchBox.Clear();
            SelectFilter(show ? View.All : beforeSearch);
            if (show) searchBox.Focus();
            else input.Focus();
        }

        void SelectFilter(View view)
        {
            filter = view;
            laterScroll.ScrollToTop();
            RenderQueue();
        }

        void RenderQueue()
        {
            string query = searchBox.Text.Trim();
            var matches = active.Where(t => MatchesTask(t, query)).ToList();
            var top = new HashSet<Todo>(active.Take(focusCount));
            var choices = new[] {
                matches.Where(t => !top.Contains(t)).ToList(),
                matches,
                matches.Where(t => t.Priority == 3).ToList()
            };
            var labels = new[] { L("后续", "Later"), L("全部", "All"), L("重要", "High") };
            for (int i = 0; i < filters.Length; i++)
            {
                bool selected = i == (int)filter;
                filters[i].Content = labels[i] + "  " + choices[i].Count;
                filters[i].Background = selected ? Paint("#98A6D8BA") : Brushes.Transparent;
                filters[i].Foreground = selected ? Paint("#174A41") : Paint("#485954");
                filters[i].FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            }
            queue = choices[(int)filter];
            later.Children.Clear();
            visibleRows.Clear();
            later.Height = Math.Max(1, queue.Count) * LaterHeight;
            if (queue.Count == 0)
            {
                var text = query != "" ? L("没有匹配的任务", "No matches") : filter == View.Important ? L("高优先级任务会显示在这里", "High priority tasks appear here") :
                    filter == View.All ? L("还没有待办任务", "No tasks yet") : L("把稍后处理的任务拖到这里", "Drag tasks here for later");
                var hint = Label(text, 13, "#65736D");
                Canvas.SetLeft(hint, 16);
                Canvas.SetTop(hint, 16);
                later.Children.Add(hint);
            }
            LayoutQueue();
        }

        // Only materialize the visible rows and a small margin for smooth wheel scrolling.
        void LayoutQueue()
        {
            if (queue.Count == 0 || later.ActualWidth < 100) return;
            int first = Math.Max(0, (int)(laterScroll.VerticalOffset / LaterHeight) - 2);
            int end = Math.Min(queue.Count, first + (int)Math.Ceiling(laterScroll.ViewportHeight / LaterHeight) + 5);
            foreach (var i in visibleRows.Keys.Where(k => k < first || k >= end).ToList())
            {
                later.Children.Remove(visibleRows[i]);
                visibleRows.Remove(i);
            }
            for (int i = first; i < end; i++)
            {
                Border row;
                if (!visibleRows.TryGetValue(i, out row))
                {
                    row = Row(queue[i], false, false);
                    visibleRows.Add(i, row);
                    Canvas.SetTop(row, i * LaterHeight);
                    later.Children.Add(row);
                }
                row.Width = later.ActualWidth;
            }
        }

        UIElement QueueRow(int index)
        {
            Border row;
            return visibleRows.TryGetValue(index, out row) ? row : null;
        }
    }
}
