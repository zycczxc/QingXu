using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace QingXu
{
    internal partial class Board
    {
        readonly List<string> draftFiles = new List<string>();
        static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

        static string FileLabel(string path)
        {
            var name = Path.GetFileName(path.TrimEnd('\\', '/'));
            return String.IsNullOrEmpty(name) ? path : name;
        }

        static string MatchingFile(Todo task, string query)
        {
            if (query.Length == 0 || task.Attachments == null) return null;
            return task.Attachments.FirstOrDefault(path =>
                FileLabel(path).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        static bool MatchesTask(Todo task, string query)
        {
            return task.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                MatchingFile(task, query) != null;
        }

        static bool SupportedAttachment(string path)
        {
            if (Directory.Exists(path)) return true;
            if (!File.Exists(path)) return false;
            var extension = Path.GetExtension(path);
            return PathComparer.Equals(extension, ".txt") || PathComparer.Equals(extension, ".md");
        }

        static void AttachmentFeedback(Window host, string message)
        {
            if (!host.IsVisible) return;
            var card = Frame(Label(message, 13, "White"), 9, "#F0244B44");
            card.Padding = new Thickness(12,7,12,7);
            var popup = new Popup {
                PlacementTarget = host, Placement = PlacementMode.MousePoint,
                VerticalOffset = 18, Child = card, AllowsTransparency = true, IsHitTestVisible = false
            };
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += delegate { timer.Stop(); popup.IsOpen = false; };
            popup.IsOpen = true;
            timer.Start();
        }

        sealed class DropOutline : Adorner
        {
            readonly bool paper;
            public DropOutline(UIElement target, bool paper) : base(target)
            {
                this.paper = paper;
                IsHitTestVisible = false;
            }

            protected override void OnRender(DrawingContext drawing)
            {
                var bounds = new Rect(AdornedElement.RenderSize);
                bounds.Inflate(paper ? -23 : -2, paper ? -28 : -2);
                if (!bounds.IsEmpty)
                    drawing.DrawRoundedRectangle(Paint("#19206859"), new Pen(Paint(Accent), 1.5), bounds, 8, 8);
            }
        }

        void EnableFileDrop(FrameworkElement target, Func<string[],bool> drop)
        {
            target.AllowDrop = true;
            DropOutline outline = null;
            AdornerLayer layer = null;
            Action clear = delegate {
                if (outline != null) layer.Remove(outline);
                outline = null;
            };
            DragEventHandler preview = (sender, e) => {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                e.Handled = true;
                e.Effects = (e.AllowedEffects & DragDropEffects.Link) != 0 ?
                    DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
                if (dragSource != null || (target == mini && (turning != null || !notebook.IsHitTestVisible)))
                    e.Effects = DragDropEffects.None;
                if (e.Effects == DragDropEffects.None) { clear(); return; }
                if (outline != null || e.RoutedEvent == DragDrop.PreviewDropEvent) return;
                var surface = target is Window ? (UIElement)((Window)target).Content : target;
                layer = AdornerLayer.GetAdornerLayer(surface);
                if (layer != null)
                {
                    outline = new DropOutline(surface, target is Window);
                    layer.Add(outline);
                }
            };
            target.PreviewDragEnter += preview;
            target.PreviewDragOver += preview;
            target.PreviewDragLeave += delegate { clear(); };
            target.Unloaded += delegate { clear(); };
            target.PreviewDrop += (sender, e) => {
                clear();
                preview(sender, e);
                if (!e.Handled || e.Effects == DragDropEffects.None) return;
                var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (paths == null || !drop(paths)) e.Effects = DragDropEffects.None;
            };
        }

        List<string> FilesFor(Todo task)
        {
            return task == null ? draftFiles : task.Attachments;
        }

        bool Attach(Window host, Todo task, string[] paths, Action changed = null)
        {
            var files = FilesFor(task) ?? new List<string>();
            var existing = new HashSet<string>(files, PathComparer);
            var accepted = paths.Where(SupportedAttachment).ToList();
            var added = accepted.Where(existing.Add).ToList();
            if (added.Count > 0)
            {
                files.AddRange(added);
                if (task != null) task.Attachments = files;
                UpdateAttachments(task, changed);
            }
            var feedback = new List<string>();
            if (added.Count > 0) feedback.Add(L("已关联 ", "Linked: ") + added.Count + L(" 项", ""));
            if (accepted.Count > added.Count) feedback.Add(L("忽略重复 ", "Skipped duplicates: ") + (accepted.Count - added.Count) + L(" 项", ""));
            if (paths.Length > accepted.Count) feedback.Add(L("仅支持可访问的 TXT、MD 和文件夹", "Choose accessible TXT or MD files or folders"));
            AttachmentFeedback(host, String.Join(" · ", feedback));
            return accepted.Count > 0;
        }

        void UpdateAttachments(Todo task, Action changed)
        {
            if (changed != null) { changed(); return; }
            if (task != null)
            {
                if (!Save()) Reveal();
                else Render();
                return;
            }
            int caret = noteInput.CaretIndex;
            composing = true;
            noteInput = null;
            RefreshMini();
            noteInput.CaretIndex = Math.Min(caret, noteInput.Text.Length);
            noteInput.Focus();
        }

        void OpenAttachment(Window host, Todo task, string path, Action changed, bool locate = false)
        {
            if (!SupportedAttachment(path))
            {
                RepairMenu(host, task, path, changed);
                return;
            }
            try
            {
                if (locate && File.Exists(path))
                    Process.Start("explorer.exe", "/select,\"" + path + "\"");
                else
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" });
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                MessageBox.Show(host, L("无法打开 ", "Cannot open ") + FileLabel(path) + "\n" + ex.Message, L("轻序 · 便签附件", "QingXu · Attachments"));
            }
        }

        void RepairMenu(Window host, Todo task, string path, Action changed)
        {
            var menu = new ContextMenu { PlacementTarget = host, Placement = PlacementMode.MousePoint };
            var message = Label(L("无法访问  ", "Unavailable: ") + FileLabel(path), 13, Gray);
            message.MaxWidth = 260;
            menu.Items.Add(new MenuItem { Header = message, IsEnabled = false });
            foreach (bool folder in new[] { false, true })
            {
                var option = new MenuItem { Header = folder ? L("重新选择文件夹…", "Locate folder…") : L("重新选择文件…", "Locate file…") };
                option.Click += delegate {
                    string replacement = PickFiles(host, folder, false).FirstOrDefault();
                    if (replacement == null) return;
                    var files = FilesFor(task);
                    int index = files.IndexOf(path);
                    if (index < 0) return;
                    if (!SupportedAttachment(replacement)) { AttachmentFeedback(host, L("请选择 TXT、MD 或文件夹", "Choose a TXT or MD file or folder")); return; }
                    if (files.Contains(replacement, PathComparer)) { AttachmentFeedback(host, L("该项目已关联", "Already linked")); return; }
                    files[index] = replacement;
                    UpdateAttachments(task, changed);
                };
                menu.Items.Add(option);
            }
            menu.IsOpen = true;
        }

        Button SearchLink(Todo task, string path, Action changed = null)
        {
            var link = ActionButton(Label(FileLabel(path), 12, Accent),
                () => OpenAttachment(this, task, path, changed), path);
            link.Height = 18;
            link.Padding = new Thickness(0);
            link.HorizontalContentAlignment = HorizontalAlignment.Left;
            return link;
        }

        Button AttachmentButton(Window host, Todo task, Action changed = null, bool showName = false)
        {
            var files = FilesFor(task);
            int count = files == null ? 0 : files.Count;
            var icon = Line();
            icon.Children.Add(Glyph("clip", Accent, 16));
            string label = count == 0 ? "" : " " + count;
            if (showName) label = count == 0 ? L("  添加附件", "  Attach") : "  " + FileLabel(files[0]) + (count > 1 ? L("  ·  共 ", "  ·  Total: ") + count + L(" 项", "") : "");
            if (label.Length > 0)
            {
                var caption = Label(label, 13, Accent, true);
                caption.MaxWidth = 295;
                icon.Children.Add(caption);
            }
            Button clip = null;
            clip = ActionButton(icon, () => AttachmentMenu(clip, host, task, changed),
                L("便签附件 · 可拖入 TXT、MD 文件和文件夹", "Attachments · Drop TXT or MD files or folders here") + (count > 0 ? "\n" + String.Join("\n", files.Take(4)) : ""));
            clip.Height = 28;
            clip.Padding = new Thickness(4,0,4,0);
            return clip;
        }

        void DrawAttachments(Canvas sheet, Window host, Todo task)
        {
            var files = FilesFor(task);
            var clip = AttachmentButton(host, task);
            if (files == null || files.Count == 0)
            {
                if (task == null) Place(sheet, clip, 119,172);
                else if (host == mini) Place(sheet, clip, 43,193);
                else Place(sheet, clip, 242,195);
                return;
            }
            var row = Line();
            row.Children.Add(clip);
            clip.Measure(new Size(Double.PositiveInfinity, 28));
            int visible = Math.Min(2, files.Count);
            double width = (256 - clip.DesiredSize.Width) / visible;
            foreach (var path in files.Take(visible))
            {
                var name = Label(FileLabel(path), 13, Accent);
                name.MaxWidth = width - 12;
                var open = ActionButton(name, () => OpenAttachment(host, task, path, null), path);
                open.Height = 26;
                open.Padding = new Thickness(5,0,5,0);
                open.Margin = new Thickness(2,0,0,0);
                open.Background = Paint("#14206859");
                row.Children.Add(open);
            }
            Place(sheet, row, 14,125);
        }

        sealed class DialogOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }

            public DialogOwner(Window host)
            {
                Handle = new WindowInteropHelper(host).Handle;
            }
        }

        string[] PickFiles(Window host, bool folder, bool multiple)
        {
            if (folder)
            {
                using (var picker = new Forms.FolderBrowserDialog { Description = L("选择要关联的文件夹", "Choose a folder to link") })
                {
                    if (picker.ShowDialog(new DialogOwner(host)) == Forms.DialogResult.OK)
                        return new[] { picker.SelectedPath };
                }
            }
            else
            {
                var picker = new OpenFileDialog {
                    Multiselect = multiple, Filter = L("文本和 Markdown 文件|*.txt;*.md", "Text and Markdown files|*.txt;*.md")
                };
                if (picker.ShowDialog(host) == true) return picker.FileNames;
            }
            return new string[0];
        }

        void AttachmentMenu(Button anchor, Window host, Todo task, Action changed)
        {
            var menu = new ContextMenu {
                PlacementTarget = anchor, Placement = PlacementMode.Bottom,
                Background = Paint("#FFFBE9"), BorderBrush = Paint("#DDD6BB"),
                FontSize = 14, MaxHeight = 360, Resources = root.Resources
            };
            var files = FilesFor(task);
            if (files != null && files.Count > 0)
            {
                foreach (var path in files)
                {
                    var row = Line();
                    var info = new StackPanel { Width = 206, Margin = new Thickness(0,4,4,4) };
                    info.Children.Add(Label(FileLabel(path), 14, Ink, true));
                    string parent = Path.GetDirectoryName(path);
                    string location = String.IsNullOrEmpty(parent) ? path : FileLabel(parent);
                    if (parent != null && location != parent) location += "  ·  " + parent;
                    info.Children.Add(Label(location, 12, Gray));
                    row.Children.Add(info);
                    var pin = ActionButton(Glyph("pin", Accent, 15), delegate {
                        menu.IsOpen = false;
                        files.Remove(path);
                        files.Insert(0, path);
                        UpdateAttachments(task, changed);
                    }, L("置顶，在便签上直接打开", "Pin to note"));
                    pin.IsEnabled = files[0] != path;
                    row.Children.Add(pin);
                    var locate = ActionButton(Glyph("folder", Gray, 16), delegate {
                        menu.IsOpen = false;
                        OpenAttachment(host, task, path, changed, true);
                    }, L("在资源管理器中查看", "Show in Explorer"));
                    row.Children.Add(locate);
                    var remove = ActionButton(Glyph("close", Gray, 14), delegate {
                        menu.IsOpen = false;
                        files.Remove(path);
                        UpdateAttachments(task, changed);
                    }, L("移除链接，保留原文件或文件夹", "Remove link and keep the original"));
                    row.Children.Add(remove);
                    var item = new MenuItem { Header = row, ToolTip = path };
                    item.Click += (s,e) => {
                        if (e.OriginalSource == item) OpenAttachment(host, task, path, changed);
                    };
                    menu.Items.Add(item);
                }
                menu.Items.Add(new Separator());
            }
            foreach (bool folder in new[] { false, true })
            {
                var option = new MenuItem {
                    Header = folder ? L("添加文件夹…", "Add folder…") : L("添加文件…", "Add file…"),
                    Icon = Glyph(folder ? "folder" : "plus", Accent, 16)
                };
                option.Click += delegate {
                    var paths = PickFiles(host, folder, true);
                    if (paths.Length > 0) Attach(host, task, paths, changed);
                };
                menu.Items.Add(option);
            }
            menu.IsOpen = true;
        }
    }
}
