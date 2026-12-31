using System;
using System.Globalization;
using System.Windows.Controls;

namespace QingXu
{
    internal partial class Board
    {
        bool English { get { return book.EnglishUI; } }
        string L(string zh, string en) { return English ? en : zh; }
        CultureInfo UiCulture { get { return CultureInfo.GetCultureInfo(English ? "en-US" : "zh-CN"); } }

        void ApplyLanguage()
        {
            Title = L("轻序", "QingXu");
            Part<TextBlock>("Wordmark").Text = Title;
            Part<TextBlock>("FocusTitle").Text = L("当前聚焦", "In focus");
            Part<TextBlock>("FindHint").Text = L("搜索任务或附件名", "Find tasks or files");
            Part<TextBlock>("HistoryLabel").Text = L("已完成", "Completed");
            Part<TextBlock>("Hint").Text = L("写下任务，例如「明天 09:30 设计评审」", "Try “Tomorrow 09:30 Design review”");
            Part<Button>("Undo").Content = L("撤销", "Undo");
            Part<Button>("Search").ToolTip = L("搜索任务  Ctrl+F", "Search  Ctrl+F");
            Part<Button>("AddLater").ToolTip = L("添加到后续任务", "Add to Later");
            Part<Button>("History").ToolTip = L("查看已完成的任务", "View completed tasks");
            Part<Button>("Settings").ToolTip = L("设置", "Settings");
            Part<Button>("Pin").ToolTip = L("窗口置顶", "Always on top");
            Part<Button>("Minimize").ToolTip = L("最小化", "Minimize");
            Part<Button>("Close").ToolTip = L("隐藏到托盘  Esc", "Hide to tray  Esc");
            Part<Button>("Sort").ToolTip = L("排序和聚焦数量", "Sort and set focus limit");
            Part<Button>("New").ToolTip = L("新建任务  Ctrl+N", "New task  Ctrl+N");
            Part<Button>("Submit").ToolTip = L("添加任务  Enter", "Add task  Enter");
            Part<Button>("Priority").ToolTip = L("优先级", "Priority");
            Part<Button>("Alarm").ToolTip = L("定时提醒", "Set reminder");
            Part<Button>("ReviewTime").ToolTip = L("调整识别的提醒时间", "Edit reminder time");
            Part<Button>("KeepText").ToolTip = L("将这次输入完整保留为标题", "Keep the full text as the title");
            timeline.ToolTip = L("单击刻度新建提醒，单击圆点编辑任务", "Click a time to add a reminder or a dot to edit a task");
            RefreshSuggestion();
            if (tray != null) tray.Text = Title;
            if (popup != null && translateReminder != null) translateReminder();
        }

        string DateLabel(DateTime value)
        {
            return value.ToString(value.Year == DateTime.Today.Year ? L("M月d日", "MMM d") :
                L("yyyy年M月d日", "MMM d, yyyy"), UiCulture);
        }
    }
}
