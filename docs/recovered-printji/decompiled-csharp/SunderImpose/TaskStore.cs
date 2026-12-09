using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace SunderImpose;

public static class TaskStore
{
	public const string Pending = "pending";

	public const string InProgress = "inprogress";

	public const string Done = "done";

	private static readonly object Lock = new object();

	private static List<TaskItem> _items = new List<TaskItem>();

	private static string _path = "";

	private static readonly HashSet<string> _dirty = new HashSet<string>();

	private static string Me => LanChat.Main?.SelfId ?? "";

	private static string MyName => LanChat.Main?.SelfName ?? "";

	public static event Action? Changed;

	public static void Init(string dir)
	{
		lock (Lock)
		{
			_path = Path.Combine(dir, "tasks.json");
			_items = DataSafety.LoadJson<List<TaskItem>>(_path) ?? new List<TaskItem>();
			_dirty.Clear();
			foreach (TaskItem item in _items)
			{
				_dirty.Add(item.Id);
			}
		}
	}

	public static List<TaskItem> TakeDirty()
	{
		lock (Lock)
		{
			List<TaskItem> result = _items.Where((TaskItem t) => _dirty.Contains(t.Id)).ToList();
			_dirty.Clear();
			return result;
		}
	}

	public static void MarkDirty(IEnumerable<TaskItem> items)
	{
		lock (Lock)
		{
			foreach (TaskItem item in items)
			{
				_dirty.Add(item.Id);
			}
		}
	}

	public static bool MergeFromCloud(TaskItem inc)
	{
		string me = Me;
		if (inc.Id.Length == 0 || inc.Title.Length == 0)
		{
			return false;
		}
		if (me.Length == 0 || (me != inc.FromId && me != inc.ToId))
		{
			return false;
		}
		bool flag = false;
		lock (Lock)
		{
			TaskItem taskItem = _items.FirstOrDefault((TaskItem x) => x.Id == inc.Id);
			TaskItem taskItem3;
			int dismissed;
			if (taskItem == null)
			{
				TaskItem taskItem2 = inc;
				if (taskItem2.Log == null)
				{
					List<TaskLog> list = (taskItem2.Log = new List<TaskLog>());
				}
				taskItem3 = inc;
				if (inc.Status == "done")
				{
					DateTime? doneUtc = inc.DoneUtc;
					if (doneUtc.HasValue)
					{
						DateTime valueOrDefault = doneUtc.GetValueOrDefault();
						dismissed = (((DateTime.UtcNow - valueOrDefault).TotalDays > 7.0) ? 1 : 0);
						goto IL_011a;
					}
				}
				dismissed = 0;
				goto IL_011a;
			}
			if (inc.UpdatedUtc > taskItem.UpdatedUtc)
			{
				taskItem.Title = inc.Title;
				taskItem.Note = inc.Note;
				taskItem.Status = inc.Status;
				taskItem.UpdatedUtc = inc.UpdatedUtc;
				taskItem.DoneUtc = inc.DoneUtc;
				if (inc.FromName.Length > 0)
				{
					taskItem.FromName = inc.FromName;
				}
				if (inc.ToName.Length > 0)
				{
					taskItem.ToName = inc.ToName;
				}
				if (taskItem.Status != "done")
				{
					taskItem.Dismissed = false;
				}
				flag = true;
			}
			foreach (TaskLog l in inc.Log ?? new List<TaskLog>())
			{
				if (!taskItem.Log.Any((TaskLog x) => x.AtUtc == l.AtUtc && x.ById == l.ById && x.Status == l.Status))
				{
					taskItem.Log.Add(l);
					flag = true;
				}
			}
			if (flag)
			{
				taskItem.Log.Sort((TaskLog a, TaskLog b) => a.AtUtc.CompareTo(b.AtUtc));
			}
			if (MergeEntries(taskItem, inc))
			{
				flag = true;
			}
			goto IL_02cd;
			IL_011a:
			taskItem3.Dismissed = (byte)dismissed != 0;
			_items.Add(inc);
			flag = true;
			goto IL_02cd;
			IL_02cd:
			if (flag)
			{
				Save();
			}
		}
		if (flag)
		{
			Raise();
		}
		return flag;
	}

	public static List<TaskItem> All()
	{
		lock (Lock)
		{
			return _items.OrderByDescending((TaskItem t) => t.UpdatedUtc).ToList();
		}
	}

	public static TaskItem? Find(string id)
	{
		lock (Lock)
		{
			return _items.FirstOrDefault((TaskItem t) => t.Id == id);
		}
	}

	public static int OpenForMe()
	{
		string me = Me;
		lock (Lock)
		{
			return Enumerable.Count(_items, (TaskItem t) => t.ToId == me && t.FromId != me && t.Status != "done" && !t.Dismissed);
		}
	}

	public static string Label(string status)
	{
		if (!(status == "inprogress"))
		{
			if (status == "done")
			{
				return "Complete";
			}
			return "Pending";
		}
		return "Under process";
	}

	public static TaskItem Create(string title, string note, string toId, string toName)
	{
		Telemetry.Log("record", "tasks", "task");
		LanChat main = LanChat.Main;
		string me = Me;
		string myName = MyName;
		DateTime utcNow = DateTime.UtcNow;
		TaskItem taskItem = new TaskItem
		{
			Id = Guid.NewGuid().ToString("N"),
			Title = title.Trim(),
			Note = note.Trim(),
			FromId = me,
			FromName = myName,
			ToId = toId,
			ToName = toName,
			Status = "pending",
			CreatedUtc = utcNow,
			UpdatedUtc = utcNow,
			Log = 
			{
				new TaskLog
				{
					AtUtc = utcNow,
					ById = me,
					ByName = myName,
					Status = "created"
				}
			}
		};
		lock (Lock)
		{
			_items.Add(taskItem);
			_dirty.Add(taskItem.Id);
			Save();
		}
		Raise();
		if (main != null && toId != me)
		{
			main.SendTask(toId, taskItem.Id, JsonSerializer.Serialize(taskItem), "\ud83d\udccb Task for " + toName + ": " + taskItem.Title, "\ud83d\udccb New task for you: " + taskItem.Title);
		}
		return taskItem;
	}

	public static void SetStatus(string id, string status)
	{
		string me = Me;
		string myName = MyName;
		TaskItem taskItem;
		lock (Lock)
		{
			taskItem = _items.FirstOrDefault((TaskItem x) => x.Id == id);
			if (taskItem == null || taskItem.Status == status)
			{
				return;
			}
			DateTime utcNow = DateTime.UtcNow;
			taskItem.Status = status;
			taskItem.UpdatedUtc = utcNow;
			taskItem.DoneUtc = ((status == "done") ? new DateTime?(utcNow) : ((DateTime?)null));
			if (status != "done")
			{
				taskItem.Dismissed = false;
			}
			taskItem.Log.Add(new TaskLog
			{
				AtUtc = utcNow,
				ById = me,
				ByName = myName,
				Status = status
			});
			if (taskItem.Log.Count > 60)
			{
				taskItem.Log.RemoveRange(1, taskItem.Log.Count - 60);
			}
			_dirty.Add(taskItem.Id);
			Save();
		}
		Raise();
		string text = ((taskItem.FromId == me) ? taskItem.ToId : taskItem.FromId);
		if (text != me && LanChat.Main != null)
		{
			string text2;
			if (status == "done")
			{
				text2 = "\ud83d\udccb Completed: " + taskItem.Title;
			}
			else
			{
				text2 = ((!(status == "inprogress")) ? ("\ud83d\udccb Back to pending: " + taskItem.Title) : ("\ud83d\udccb Under process: " + taskItem.Title));
			}
			string text3 = text2;
			LanChat.Main.SendTask(text, taskItem.Id, JsonSerializer.Serialize(taskItem), text3, text3);
		}
	}

	public static string FilesDir(string taskId)
	{
		string text = Path.Combine(Path.GetDirectoryName(_path) ?? Path.GetTempPath(), "task_files", Safe(taskId));
		Directory.CreateDirectory(text);
		return text;
	}

	public static string LocalPath(string taskId, TaskEntry e)
	{
		return Path.Combine(FilesDir(taskId), Safe(e.Id) + "_" + Safe(e.FileName));
	}

	private static string Safe(string s)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			stringBuilder.Append((Array.IndexOf(invalidFileNameChars, c) >= 0 || c < ' ') ? '_' : c);
		}
		string text = stringBuilder.ToString().Trim().TrimStart('.');
		if (text.Length == 0)
		{
			text = "file";
		}
		if (text.Length > 80)
		{
			string text2 = Path.GetExtension(text);
			if (text2.Length > 12)
			{
				text2 = "";
			}
			text = text.Substring(0, 80 - text2.Length) + text2;
		}
		return text;
	}

	public static void AddNote(string taskId, string text)
	{
		text = text.Trim();
		if (text.Length != 0)
		{
			if (text.Length > 2000)
			{
				text = text.Substring(0, 2000);
			}
			AddEntry(taskId, new TaskEntry
			{
				Text = text
			});
		}
	}

	public static TaskEntry? AddAttachment(string taskId, string sourcePath, string? text = null)
	{
		if (!File.Exists(sourcePath))
		{
			return null;
		}
		FileInfo fileInfo = new FileInfo(sourcePath);
		if (fileInfo.Length > 104857600)
		{
			return null;
		}
		TaskEntry taskEntry = new TaskEntry
		{
			Id = Guid.NewGuid().ToString("N"),
			FileName = Path.GetFileName(sourcePath),
			Size = fileInfo.Length,
			Text = (text ?? "").Trim()
		};
		string text2 = LocalPath(taskId, taskEntry);
		try
		{
			if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(text2), StringComparison.OrdinalIgnoreCase))
			{
				File.Copy(sourcePath, text2, overwrite: true);
			}
		}
		catch
		{
			return null;
		}
		if (AddEntry(taskId, taskEntry) == null)
		{
			return null;
		}
		TaskCloud.QueueUpload(taskId, taskEntry.Id, text2);
		return taskEntry;
	}

	private static TaskEntry? AddEntry(string taskId, TaskEntry e)
	{
		string me = Me;
		string myName = MyName;
		DateTime utcNow = DateTime.UtcNow;
		if (e.Id.Length == 0)
		{
			e.Id = Guid.NewGuid().ToString("N");
		}
		e.AtUtc = utcNow;
		e.ById = me;
		e.ByName = myName;
		TaskItem taskItem;
		lock (Lock)
		{
			taskItem = _items.FirstOrDefault((TaskItem x) => x.Id == taskId);
			if (taskItem == null)
			{
				return null;
			}
			TaskItem taskItem2 = taskItem;
			if (taskItem2.Entries == null)
			{
				List<TaskEntry> list = (taskItem2.Entries = new List<TaskEntry>());
			}
			taskItem.Entries.Add(e);
			if (taskItem.Entries.Count > 200)
			{
				taskItem.Entries.RemoveRange(0, taskItem.Entries.Count - 200);
			}
			taskItem.UpdatedUtc = utcNow;
			_dirty.Add(taskItem.Id);
			Save();
		}
		Raise();
		Announce(taskItem, (e.FileName.Length > 0) ? ("\ud83d\udcce " + e.FileName + ((e.Text.Length > 0) ? (" — " + e.Text) : "")) : ("\ud83d\udcdd " + e.Text));
		return e;
	}

	public static void MarkStored(string taskId, string entryId, string fileKey)
	{
		TaskItem taskItem;
		lock (Lock)
		{
			taskItem = _items.FirstOrDefault((TaskItem x) => x.Id == taskId);
			TaskEntry taskEntry = taskItem?.Entries.FirstOrDefault((TaskEntry x) => x.Id == entryId);
			if (taskItem == null || taskEntry == null)
			{
				return;
			}
			taskEntry.FileKey = fileKey;
			taskEntry.Stored = true;
			taskItem.UpdatedUtc = DateTime.UtcNow;
			_dirty.Add(taskItem.Id);
			Save();
		}
		Raise();
		Announce(taskItem, null);
	}

	private static void Announce(TaskItem t, string? line)
	{
		string me = Me;
		string text = ((t.FromId == me) ? t.ToId : t.FromId);
		if (!(text == me) && LanChat.Main != null)
		{
			string text2 = ((line == null) ? "" : ("\ud83d\udccb " + Short(t.Title) + ": " + line));
			LanChat.Main.SendTask(text, t.Id, JsonSerializer.Serialize(t), text2, text2);
		}
	}

	private static string Short(string s)
	{
		if (s.Length <= 40)
		{
			return s;
		}
		return s.Substring(0, 40) + "…";
	}

	private static bool MergeEntries(TaskItem cur, TaskItem inc)
	{
		bool flag = false;
		if (cur.Entries == null)
		{
			List<TaskEntry> list = (cur.Entries = new List<TaskEntry>());
		}
		foreach (TaskEntry e in inc.Entries ?? new List<TaskEntry>())
		{
			TaskEntry taskEntry = cur.Entries.FirstOrDefault((TaskEntry x) => x.Id == e.Id);
			if (taskEntry == null)
			{
				cur.Entries.Add(e);
				flag = true;
			}
			else if (!taskEntry.Stored && e.Stored)
			{
				taskEntry.FileKey = e.FileKey;
				taskEntry.Stored = true;
				flag = true;
			}
		}
		if (flag)
		{
			cur.Entries.Sort((TaskEntry a, TaskEntry b) => a.AtUtc.CompareTo(b.AtUtc));
		}
		return flag;
	}

	public static void Dismiss(string id)
	{
		lock (Lock)
		{
			TaskItem taskItem = _items.FirstOrDefault((TaskItem x) => x.Id == id);
			if (taskItem == null)
			{
				return;
			}
			taskItem.Dismissed = true;
			Save();
		}
		Raise();
	}

	public static void Apply(string json, string fromId, string fromName)
	{
		TaskItem inc;
		try
		{
			inc = JsonSerializer.Deserialize<TaskItem>(json);
		}
		catch
		{
			return;
		}
		if (inc == null || inc.Id.Length == 0 || inc.Title.Length == 0)
		{
			return;
		}
		string me = Me;
		if ((fromId != inc.FromId && fromId != inc.ToId) || (me != inc.FromId && me != inc.ToId))
		{
			return;
		}
		inc.Title = ((inc.Title.Length > 200) ? inc.Title.Substring(0, 200) : inc.Title);
		inc.Note = ((inc.Note.Length > 1000) ? inc.Note.Substring(0, 1000) : inc.Note);
		lock (Lock)
		{
			TaskItem taskItem = _items.FirstOrDefault((TaskItem x) => x.Id == inc.Id);
			if (taskItem == null)
			{
				inc.Dismissed = false;
				TaskItem taskItem2 = inc;
				if (taskItem2.Log == null)
				{
					List<TaskLog> list = (taskItem2.Log = new List<TaskLog>());
				}
				_items.Add(inc);
			}
			else
			{
				if (inc.UpdatedUtc > taskItem.UpdatedUtc)
				{
					taskItem.Title = inc.Title;
					taskItem.Note = inc.Note;
					taskItem.Status = inc.Status;
					taskItem.UpdatedUtc = inc.UpdatedUtc;
					taskItem.DoneUtc = inc.DoneUtc;
					if (inc.FromName.Length > 0)
					{
						taskItem.FromName = inc.FromName;
					}
					if (inc.ToName.Length > 0)
					{
						taskItem.ToName = inc.ToName;
					}
					if (taskItem.Status != "done")
					{
						taskItem.Dismissed = false;
					}
				}
				foreach (TaskLog l in inc.Log ?? new List<TaskLog>())
				{
					if (!taskItem.Log.Any((TaskLog x) => x.AtUtc == l.AtUtc && x.ById == l.ById && x.Status == l.Status))
					{
						taskItem.Log.Add(l);
					}
				}
				taskItem.Log.Sort((TaskLog a, TaskLog b) => a.AtUtc.CompareTo(b.AtUtc));
				MergeEntries(taskItem, inc);
			}
			if (_items.Count > 2000)
			{
				_items = _items.OrderByDescending((TaskItem t) => t.UpdatedUtc).Take(2000).ToList();
			}
			_dirty.Add(inc.Id);
			Save();
		}
		Raise();
	}

	private static void Save()
	{
		if (_path.Length == 0)
		{
			return;
		}
		try
		{
			DataSafety.SaveJson(_path, _items);
		}
		catch
		{
		}
	}

	private static void Raise()
	{
		try
		{
			Changed?.Invoke();
		}
		catch
		{
		}
	}
}
