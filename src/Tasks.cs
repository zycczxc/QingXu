using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace QingXu
{
    public class NotePosition
    {
        public double Left { get; set; }
        public double Top { get; set; }
    }

    public class Todo
    {
        public string Title { get; set; }
        public int Priority { get; set; }
        public DateTime? Reminder { get; set; }
        public bool Acknowledged { get; set; }
        public DateTime? Completed { get; set; }
        public bool InProgress { get; set; }
        public NotePosition Note { get; set; }
        public List<string> Attachments { get; set; }
        public bool Deferred { get; set; }

        public bool IsDue(DateTime now)
        {
            return !Completed.HasValue && !Acknowledged && Reminder <= now;
        }

        public int Urgency(DateTime now)
        {
            if (!Acknowledged && Reminder <= now) return 6;
            if (!Acknowledged && Reminder <= now.AddHours(1)) return 5;
            return Priority;
        }
    }

    [DataContract]
    public class TaskBook
    {
        [DataMember]
        public List<Todo> Items { get; set; }
        [DataMember]
        public bool Manual { get; set; }
        [DataMember]
        public int Limit { get; set; }
        [DataMember]
        public bool Muted { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public string ChineseFont { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public string EnglishFont { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public bool EnglishUI { get; set; }
        // Keep the user's shortcut preference across the switch to Ctrl.
        [DataMember(Name = "DisableSpace")]
        public bool DisableShortcut { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public int ShortcutKey { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public int ShortcutModifiers { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public NotePosition NotebookPosition { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public bool TransparentNotes { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public bool ClickThroughNotes { get; set; }
        // Missing in older files means Ctrl+/. An explicit zero disables the shortcut.
        [DataMember(EmitDefaultValue = false)]
        public int? ClickThroughKey { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public int ClickThroughModifiers { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public int? TransparencyKey { get; set; }
        [DataMember(EmitDefaultValue = false)]
        public int TransparencyModifiers { get; set; }

        public TaskBook()
        {
            Items = new List<Todo>();
            Limit = 5;
        }

        public List<Todo> Active(DateTime now)
        {
            var tasks = Items.Where(t => !t.Completed.HasValue)
                .OrderByDescending(t => t.InProgress && t.Note == null).ThenByDescending(t => t.InProgress);
            if (Manual) return tasks.ThenBy(t => t.Deferred).ToList();
            return tasks.ThenByDescending(t => t.Urgency(now))
                .ThenBy(t => t.Acknowledged ? DateTime.MaxValue : t.Reminder ?? DateTime.MaxValue)
                .ToList();
        }

        public int FocusCount(List<Todo> active)
        {
            return Math.Min(Limit, Manual ? active.Count(t => !t.Deferred) : active.Count);
        }

        public void Start(Todo task)
        {
            foreach (var item in Items)
                if (item.Note == null) item.InProgress = item == task;
            if (task != null) task.Deferred = false;
        }

        public void AddLater(Todo task, List<Todo> visible)
        {
            int count = FocusCount(visible);
            var ordered = new List<Todo>(visible) { task };
            SetManualOrder(ordered, count);
        }

        // The drop slot refers to the list as displayed, before removing the dragged row.
        public void Move(Todo task, List<Todo> visible, bool intoFocus, int slot)
        {
            int boundary = FocusCount(visible);
            int old = visible.IndexOf(task);
            if (old < 0) return;
            var focus = visible.Take(boundary).ToList();
            var later = visible.Skip(boundary).ToList();
            bool fromFocus = old < boundary;
            var source = fromFocus ? focus : later;
            var target = intoFocus ? focus : later;
            if (source == target && source.IndexOf(task) < slot) slot--;
            source.Remove(task);
            if (intoFocus) {
                slot = Math.Min(slot, Limit - 1);
                if (focus.Count > 0 && focus[0].InProgress) slot = Math.Max(1, slot);
            }
            if (!intoFocus || (slot != 0 && task.Note == null)) {
                task.Note = null;
                task.InProgress = false;
            }
            target.Insert(Math.Max(0, Math.Min(target.Count, slot)), task);

            if (focus.Count > Limit)
            {
                later.Insert(0, focus[Limit]);
                focus.RemoveAt(Limit);
            }
            // Only fill the vacancy from the queue when it contains another eligible task.
            if (fromFocus && !intoFocus && boundary == Limit && later.Count > 1)
            {
                var next = later.First(t => t != task);
                later.Remove(next);
                focus.Add(next);
            }
            var ordered = focus.Concat(later).ToList();
            if (focus.Count != boundary || !ordered.SequenceEqual(visible))
                SetManualOrder(ordered, focus.Count);
        }

        void SetManualOrder(List<Todo> ordered, int count)
        {
            Manual = true;
            for (int i = 0; i < ordered.Count; i++)
                ordered[i].Deferred = i >= count && count < Limit;
            Items = ordered.Concat(Items.Where(t => t.Completed.HasValue)).ToList();
        }

        public void AutoSort()
        {
            Manual = false;
            foreach (Todo task in Items) task.Deferred = false;
        }
    }

    internal class Storage
    {
        readonly string path;
        readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(TaskBook));

        public Storage(string directory)
        {
            Directory.CreateDirectory(directory);
            path = Path.Combine(directory, "tasks.json");
        }

        public TaskBook Load()
        {
            if (!File.Exists(path)) return new TaskBook();
            using (var stream = File.OpenRead(path))
            {
                var book = (TaskBook)serializer.ReadObject(stream);
                if (book == null || book.Items == null || book.Items.Any(t => t == null ||
                    String.IsNullOrWhiteSpace(t.Title) || t.Priority < 0 || t.Priority > 3))
                    throw new InvalidDataException("任务数据格式有误");
                if (book.Limit < 1 || book.Limit > 9) book.Limit = 5;
                return book;
            }
        }

        public void Save(TaskBook book)
        {
            string temp = path + ".tmp";
            using (var stream = File.Create(temp))
            {
                serializer.WriteObject(stream, book);
                stream.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
        }
    }
}
