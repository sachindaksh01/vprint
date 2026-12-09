using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace SunderImpose;

internal static class TelemetryState
{
	private sealed class State
	{
		public string Salt { get; set; } = "";

		public string SpecsHash { get; set; } = "";

		public DateTime SpecsSentUtc { get; set; }

		public string ShellLogSeen { get; set; } = "";
	}

	private static readonly object Gate = new object();

	private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose", "telemetry_state.json");

	public static string Salt
	{
		get
		{
			lock (Gate)
			{
				State state = Load();
				if (state.Salt.Length == 0)
				{
					state.Salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
					Save(state);
				}
				return state.Salt;
			}
		}
	}

	public static (string Hash, DateTime SentUtc) Specs
	{
		get
		{
			lock (Gate)
			{
				State state = Load();
				return (Hash: state.SpecsHash, SentUtc: state.SpecsSentUtc);
			}
		}
	}

	public static string ShellLogSeen
	{
		get
		{
			lock (Gate)
			{
				return Load().ShellLogSeen;
			}
		}
		set
		{
			lock (Gate)
			{
				State state = Load();
				state.ShellLogSeen = value;
				Save(state);
			}
		}
	}

	private static State Load()
	{
		try
		{
			return File.Exists(FilePath) ? (JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath)) ?? new State()) : new State();
		}
		catch
		{
			return new State();
		}
	}

	private static void Save(State s)
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
			string text = FilePath + ".tmp";
			File.WriteAllText(text, JsonSerializer.Serialize(s));
			File.Move(text, FilePath, overwrite: true);
		}
		catch
		{
		}
	}

	public static void SpecsSent(string hash)
	{
		lock (Gate)
		{
			State state = Load();
			state.SpecsHash = hash;
			state.SpecsSentUtc = DateTime.UtcNow;
			Save(state);
		}
	}
}
