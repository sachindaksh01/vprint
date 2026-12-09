using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace SunderImpose;

public static class VdpEngine
{
	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		WriteIndented = false
	};

	public const string EngineZipUrl = "https://printji.in/impose/releases/engine/sunder_engine_win_py310.zip";

	public const string EngineManifestUrl = "https://printji.in/impose/releases/engine/engine.json";

	private static Task<(bool Ok, string Message)>? _ensureRun;

	private static readonly object EnsureGate = new object();

	public const int PositioningVersion = 33;

	private static int _scriptVersion = -1;

	private static readonly JsonSerializerOptions ReadOpts = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true
	};

	public static bool IsAvailable => Locate().HasValue;

	public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sunder Impose", "engine");

	private static string VerFile => Path.Combine(InstallDir, "engine.ver");

	public static int InstalledVersion => LocalVersion();

	public static bool UsesInstalledEngine
	{
		get
		{
			(string, string)? tuple = Locate();
			if (tuple.HasValue)
			{
				return tuple.Value.Item2.Contains(InstallDir, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
	}

	public static int ScriptVersion
	{
		get
		{
			if (_scriptVersion >= 0)
			{
				return _scriptVersion;
			}
			int scriptVersion = 0;
			try
			{
				string text = RunRawJson("--version");
				if (text != null)
				{
					using JsonDocument jsonDocument = JsonDocument.Parse(text);
					if (jsonDocument.RootElement.TryGetProperty("version", out var value))
					{
						scriptVersion = value.GetInt32();
					}
				}
			}
			catch
			{
				scriptVersion = 0;
			}
			return _scriptVersion = scriptVersion;
		}
	}

	public static int ScriptVersionKnown => _scriptVersion;

	private static bool ExternalEngineAvailable()
	{
		string baseDirectory = AppContext.BaseDirectory;
		if (File.Exists(Path.Combine(baseDirectory, "engine", "vdp_engine.exe")))
		{
			return true;
		}
		if (File.Exists(Path.Combine(baseDirectory, "engine", "python.exe")) && File.Exists(Path.Combine(baseDirectory, "engine", "vdp_engine.py")))
		{
			return true;
		}
		string environmentVariable = Environment.GetEnvironmentVariable("SUNDER_VDP_SCRIPT");
		if (!string.IsNullOrEmpty(environmentVariable) && File.Exists(environmentVariable))
		{
			return true;
		}
		return File.Exists("D:\\Sunder Impose App\\SUNDER_VDP_ENGINE\\vdp_engine.py");
	}

	private static bool InstallDirEngine()
	{
		if (File.Exists(Path.Combine(InstallDir, "python.exe")))
		{
			return File.Exists(Path.Combine(InstallDir, "vdp_engine.py"));
		}
		return false;
	}

	private static int LocalVersion()
	{
		try
		{
			return int.Parse(File.ReadAllText(VerFile).Trim());
		}
		catch
		{
			return 0;
		}
	}

	public static Task<int> ServerVersionAsync()
	{
		return Task.Run(async () =>
		{
			try
			{
				using HttpClient http = new HttpClient
				{
					Timeout = TimeSpan.FromSeconds(10L)
				};
				using JsonDocument jsonDocument = JsonDocument.Parse(await http.GetStringAsync("https://printji.in/impose/releases/engine/engine.json"));
				return jsonDocument.RootElement.GetProperty("version").GetInt32();
			}
			catch
			{
				return 0;
			}
		});
	}

	public static Task<(bool Ok, string Message)> EnsureEngineAsync(IProgress<string>? progress = null, bool force = false, CancellationToken ct = default(CancellationToken), IProgress<double>? pct = null)
	{
		Task<(bool, string)> task;
		lock (EnsureGate)
		{
			task = _ensureRun;
			task = ((task == null || task.IsCompleted) ? (_ensureRun = Task.Run(() => EnsureEngineCoreAsync(progress, force, ct, pct))) : _ensureRun);
		}
		return task;
	}

	private static async Task<(bool Ok, string Message)> EnsureEngineCoreAsync(IProgress<string>? progress, bool force, CancellationToken ct, IProgress<double>? pct)
	{
		if (!force && ExternalEngineAvailable())
		{
			return (Ok: true, Message: "ready");
		}
		int serverVer = await ServerVersionAsync();
		if (!force && InstallDirEngine() && (serverVer == 0 || LocalVersion() >= serverVer))
		{
			return (Ok: true, Message: "ready");
		}
		try
		{
			progress?.Report("Connecting…");
			string tmpZip = TempFiles.In("sunder_engine.zip");
			await PackDownload.FetchAsync((serverVer > 0) ? $"{"https://printji.in/impose/releases/engine/sunder_engine_win_py310.zip"}?v={serverVer}" : "https://printji.in/impose/releases/engine/sunder_engine_win_py310.zip", tmpZip, "Downloading the print engine", progress, pct, ct);
			progress?.Report("Installing the print engine…");
			if (force)
			{
				RemovePackOnDisk("engine");
			}
			Directory.CreateDirectory(InstallDir);
			await Task.Run(() =>
			{
				ZipFile.ExtractToDirectory(tmpZip, InstallDir, overwriteFiles: true);
			});
			try
			{
				File.Delete(tmpZip);
			}
			catch
			{
			}
			_scriptVersion = -1;
			int num = await Task.Run(() => InstallDirEngine() ? ScriptVersion : 0);
			int num2 = ((num > 0) ? num : ((serverVer <= 0) ? 1 : serverVer));
			try
			{
				File.WriteAllText(VerFile, num2.ToString());
			}
			catch
			{
			}
			return InstallDirEngine() ? (Ok: true, Message: "installed") : (Ok: false, Message: "install incomplete");
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			return (Ok: false, Message: "cancelled");
		}
		catch (OperationCanceledException)
		{
			return (Ok: false, Message: "Network stalled — check the internet connection and try again.");
		}
		catch (Exception ex3)
		{
			return (Ok: false, Message: ex3.Message);
		}
	}

	public static void RemovePackOnDisk(string pack)
	{
		string installDir = InstallDir;
		try
		{
			if (pack == "sr")
			{
				if (Directory.Exists(Path.Combine(installDir, "sr")))
				{
					Directory.Delete(Path.Combine(installDir, "sr"), recursive: true);
				}
			}
			else if (pack == "face")
			{
				if (Directory.Exists(Path.Combine(installDir, "face")))
				{
					Directory.Delete(Path.Combine(installDir, "face"), recursive: true);
				}
			}
			else
			{
				if (!Directory.Exists(installDir))
				{
					return;
				}
				string[] directories = Directory.GetDirectories(installDir);
				foreach (string path in directories)
				{
					string fileName = Path.GetFileName(path);
					if (!fileName.Equals("sr", StringComparison.OrdinalIgnoreCase) && !fileName.Equals("face", StringComparison.OrdinalIgnoreCase))
					{
						try
						{
							Directory.Delete(path, recursive: true);
						}
						catch
						{
						}
					}
				}
				directories = Directory.GetFiles(installDir);
				foreach (string path2 in directories)
				{
					try
					{
						File.Delete(path2);
					}
					catch
					{
					}
				}
			}
		}
		catch
		{
		}
	}

	public static string? PythonExe()
	{
		string[] array = new string[3]
		{
			Path.Combine(AppContext.BaseDirectory, "engine", "python.exe"),
			Path.Combine(InstallDir, "python.exe"),
			"D:\\Sunder Impose App\\vdp_bundle\\python.exe"
		};
		foreach (string text in array)
		{
			if (File.Exists(text))
			{
				return text;
			}
		}
		return null;
	}

	private static (string FileName, string ArgPrefix)? Locate()
	{
		string environmentVariable = Environment.GetEnvironmentVariable("SUNDER_VDP_ENGINE_DIR");
		if (!string.IsNullOrWhiteSpace(environmentVariable) && File.Exists(Path.Combine(environmentVariable, "vdp_engine.py")))
		{
			return (new string[2]
			{
				Path.Combine(environmentVariable, "python.exe"),
				Path.Combine(InstallDir, "python.exe")
			}.FirstOrDefault(File.Exists) ?? "python", "\"" + Path.Combine(environmentVariable, "vdp_engine.py") + "\" ");
		}
		string baseDirectory = AppContext.BaseDirectory;
		string text = Path.Combine(baseDirectory, "engine", "vdp_engine.exe");
		if (File.Exists(text))
		{
			return (text, "");
		}
		string text2 = Path.Combine(baseDirectory, "engine", "python.exe");
		string text3 = Path.Combine(baseDirectory, "engine", "vdp_engine.py");
		if (File.Exists(text2) && File.Exists(text3))
		{
			return (text2, "\"" + text3 + "\" ");
		}
		string text4 = Path.Combine(InstallDir, "python.exe");
		string text5 = Path.Combine(InstallDir, "vdp_engine.py");
		if (File.Exists(text4) && File.Exists(text5))
		{
			return (text4, "\"" + text5 + "\" ");
		}
		string text6 = Environment.GetEnvironmentVariable("SUNDER_VDP_SCRIPT");
		if (string.IsNullOrEmpty(text6) || !File.Exists(text6))
		{
			string text7 = "D:\\Sunder Impose App\\SUNDER_VDP_ENGINE\\vdp_engine.py";
			if (File.Exists(text7))
			{
				text6 = text7;
			}
		}
		if (!string.IsNullOrEmpty(text6) && File.Exists(text6))
		{
			return ("python", "\"" + text6 + "\" ");
		}
		return null;
	}

	public static void ResetScriptVersion()
	{
		_scriptVersion = -1;
	}

	private static string WriteJobJson(VdpJob job, string purpose)
	{
		string text = TempFiles.In("sunder_vdp_job_" + purpose + ".json");
		File.WriteAllText(text, JsonSerializer.Serialize(job, JsonOpts));
		return text;
	}

	public static string WriteJobJson(VdpJob job)
	{
		return WriteJobJson(job, "build");
	}

	public static VdpResult Build(VdpJob job, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		if (progress != null)
		{
			job.Progress = true;
		}
		string text = WriteJobJson(job, "build");
		DateTime dateTime = DateTime.UtcNow.AddSeconds(-2.0);
		VdpResult vdpResult = RunResult("\"" + text + "\"", progress, ct);
		if (vdpResult.Cancelled)
		{
			try
			{
				File.Delete(job.Output + ".part");
			}
			catch
			{
			}
			try
			{
				if (File.Exists(job.Output) && File.GetLastWriteTimeUtc(job.Output) >= dateTime)
				{
					File.Delete(job.Output);
				}
			}
			catch
			{
			}
		}
		return vdpResult;
	}

	public static VdpResult Preview(VdpJob job, int index, string outPng, bool back = false)
	{
		string value = WriteJobJson(job, "preview");
		string value2 = (back ? "back" : "front");
		return RunResult($"\"{value}\" --preview {index} --side {value2} --out \"{outPng}\"");
	}

	public static VdpResult Check(VdpJob job, CancellationToken ct = default(CancellationToken))
	{
		string text = WriteJobJson(job, "check");
		return RunResult("\"" + text + "\" --check", null, ct);
	}

	public static VdpPageInfo? PageInfo(string pdf)
	{
		try
		{
			string text = RunRawJson("--pageinfo \"" + pdf + "\"");
			if (text == null)
			{
				return null;
			}
			VdpPageInfo vdpPageInfo = JsonSerializer.Deserialize<VdpPageInfo>(text, ReadOpts);
			return (vdpPageInfo != null && vdpPageInfo.Ok && vdpPageInfo.WMm > 0.0 && vdpPageInfo.HMm > 0.0) ? vdpPageInfo : null;
		}
		catch
		{
			return null;
		}
	}

	private static (string Out, string Err, bool Cancelled)? Run(string args, IProgress<(int Done, int Total)>? progress, CancellationToken ct)
	{
		(string, string)? tuple = Locate();
		if (!tuple.HasValue)
		{
			return null;
		}
		ProcessStartInfo processStartInfo = new ProcessStartInfo
		{
			FileName = tuple.Value.Item1,
			Arguments = tuple.Value.Item2 + args,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8
		};
		processStartInfo.Environment["PYTHONIOENCODING"] = "utf-8";
		Process p = new Process
		{
			StartInfo = processStartInfo
		};
		try
		{
			StringBuilder so = new StringBuilder();
			StringBuilder se = new StringBuilder();
			p.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					lock (so)
					{
						so.AppendLine(e.Data);
					}
				}
			};
			p.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data == null)
				{
					return;
				}
				if (progress != null && e.Data.StartsWith("{\"progress\"", StringComparison.Ordinal))
				{
					try
					{
						using JsonDocument jsonDocument = JsonDocument.Parse(e.Data);
						progress.Report((jsonDocument.RootElement.GetProperty("progress").GetInt32(), jsonDocument.RootElement.GetProperty("total").GetInt32()));
						return;
					}
					catch
					{
					}
				}
				lock (se)
				{
					if (se.Length < 16000)
					{
						se.AppendLine(e.Data);
					}
				}
			};
			p.Start();
			p.BeginOutputReadLine();
			p.BeginErrorReadLine();
			using (ct.Register(() =>
			{
				try
				{
					if (!p.HasExited)
					{
						p.Kill(entireProcessTree: true);
					}
				}
				catch
				{
				}
			}))
			{
				p.WaitForExit();
			}
			p.WaitForExit();
			return (so.ToString(), se.ToString(), ct.IsCancellationRequested);
		}
		finally
		{
			if (p != null)
			{
				((IDisposable)p).Dispose();
			}
		}
	}

	internal static string? RunRawJson(string args)
	{
		try
		{
			return Run(args, null, default)?.Out.Split('\n').Select((string l) => l.Trim()).LastOrDefault((string l) => l.StartsWith("{"));
		}
		catch
		{
			return null;
		}
	}

	private static VdpResult RunResult(string args, IProgress<(int Done, int Total)>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		try
		{
			(string, string, bool)? tuple = Run(args, progress, ct);
			if (!tuple.HasValue)
			{
				return new VdpResult
				{
					Ok = false,
					Error = "VDP engine not found (bundled vdp\\vdp_engine.exe or Python)."
				};
			}
			(string, string, bool) value = tuple.Value;
			var (text, text2, _) = value;
			if (value.Item3)
			{
				return new VdpResult
				{
					Ok = false,
					Cancelled = true,
					Error = "Cancelled."
				};
			}
			string text3 = (from l in text.Split('\n')
				select l.Trim()).LastOrDefault((string l) => l.StartsWith("{"));
			if (text3 == null)
			{
				return new VdpResult
				{
					Ok = false,
					Error = "No result from VDP engine. " + text2.Trim()
				};
			}
			VdpResult vdpResult = JsonSerializer.Deserialize<VdpResult>(text3, ReadOpts) ?? new VdpResult
			{
				Ok = false,
				Error = "Bad result JSON."
			};
			if (!vdpResult.Ok && string.IsNullOrEmpty(vdpResult.Error))
			{
				vdpResult.Error = text2.Trim();
			}
			return vdpResult;
		}
		catch (Exception ex)
		{
			return new VdpResult
			{
				Ok = false,
				Error = ex.Message
			};
		}
	}
}
