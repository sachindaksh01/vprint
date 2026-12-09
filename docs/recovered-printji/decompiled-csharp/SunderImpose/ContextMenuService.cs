using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using SunderLicensing;

namespace SunderImpose;

public static class ContextMenuService
{
	private const string RootPath = "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI";

	private static readonly string[] ImageExts = new string[5] { ".jpg", ".jpeg", ".png", ".tif", ".tiff" };

	private const int MaxEntries = 16;

	private const string ChatVerbPath = "Software\\Classes\\*\\shell\\SunderAI.chat";

	private static string CoreExePath()
	{
		try
		{
			string fullPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory.TrimEnd('\\'), "..", ".."));
			string text = Path.Combine(fullPath, "SunderImposeLauncher.exe");
			if (File.Exists(text) && File.Exists(Path.Combine(fullPath, "update.config")))
			{
				return text;
			}
		}
		catch
		{
		}
		string processPath = Environment.ProcessPath;
		if (!string.IsNullOrEmpty(processPath) && processPath.EndsWith("SunderImpose.exe", StringComparison.OrdinalIgnoreCase))
		{
			return processPath;
		}
		return Path.Combine(AppContext.BaseDirectory, "SunderImpose.exe");
	}

	private static LicenseInfo? ReadLicense()
	{
		try
		{
			return new LicenseManager(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SunderImpose"), "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n").GetInfo();
		}
		catch
		{
			return null;
		}
	}

	public static void Sync(List<Preset> presets)
	{
		try
		{
			LicenseInfo lic = ReadLicense();
			if (lic != null && (lic.State == LicenseState.Active || lic.State == LicenseState.Demo) && !lic.HasFeature("ctxmenu"))
			{
				Remove();
				return;
			}
			List<Preset> list = presets.Where((Preset p) => p.InContextMenu && p.Factory && !string.IsNullOrEmpty(p.Id) && Mod(PresetRunner.ModuleIdFor(p))).Take(10).ToList();
			List<Preset> list2 = presets.Where((Preset p) => p.InContextMenu && !p.Factory && !string.IsNullOrEmpty(p.Id) && Mod(PresetRunner.ModuleIdFor(p))).Take(16).ToList();
			RegistryKey cu = Registry.CurrentUser;
			string exe;
			try
			{
				cu.DeleteSubKeyTree("Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI", throwOnMissingSubKey: false);
				try
				{
					using RegistryKey registryKey = cu.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Explorer");
					if (!(registryKey.GetValue("MultipleInvokePromptMinimum") is int num) || num < 512)
					{
						registryKey.SetValue("MultipleInvokePromptMinimum", 512, RegistryValueKind.DWord);
					}
				}
				catch
				{
				}
				List<(string, string, string)> list3 = new (string, string, string)[7]
				{
					("m1", "Imposition (N-up)", "nup"),
					("m2", "PDF Editor", "pdfedit"),
					("m3", "PDF Tools", "pdftool"),
					("m4", "VDP (variable data)", "vdp"),
					("m5", "Shrink PDF", "shrink"),
					("m6", "Plate (offset)", "plate"),
					("m7", "Press Check", "presscheck")
				}.Where(((string, string, string) t) => Mod(t.Item3)).ToList();
				exe = CoreExePath();
				if (list.Count > 0 || list2.Count > 0 || Mod("pdftool") || Mod("aifix") || Mod("shrink") || list3.Count > 0)
				{
					using RegistryKey registryKey2 = cu.CreateSubKey("Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI");
					registryKey2.SetValue("MUIVerb", "PrintJi");
					registryKey2.SetValue("Icon", "\"" + exe + "\",0");
					registryKey2.SetValue("SubCommands", "");
					int num2 = 0;
					foreach (Preset item in list)
					{
						WriteItem($"{"Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI"}\\shell\\p{num2++:00}_{item.Id}", item);
					}
					if (list2.Count > 0)
					{
						using RegistryKey registryKey3 = cu.CreateSubKey("Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\y0_mypresets");
						registryKey3.SetValue("MUIVerb", "My presets");
						registryKey3.SetValue("Icon", "\"" + exe + "\",0");
						registryKey3.SetValue("SubCommands", "");
						int num3 = 0;
						foreach (Preset item2 in list2)
						{
							WriteItem($"{"Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI"}\\shell\\y0_mypresets\\shell\\u{num3++:00}_{item2.Id}", item2);
						}
					}
					if (Mod("pdftool"))
					{
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z1_merge", exe, "Merge PDFs into one", "merge");
						using (RegistryKey registryKey4 = cu.CreateSubKey("Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z2_rotate"))
						{
							registryKey4.SetValue("MUIVerb", "Rotate");
							registryKey4.SetValue("Icon", "\"" + exe + "\",0");
							registryKey4.SetValue("SubCommands", "");
							(string, string, string)[] array = new (string, string, string)[5]
							{
								("r1", "Right 90°", "rotate"),
								("r2", "Left 90°", "rotatel"),
								("r3", "Upside down 180°", "rotate180"),
								("r4", "Auto — match page 1", "rotateauto"),
								("r5", "Choose pages… (odd, even, 1-3)", "rotatepick")
							};
							for (int num4 = 0; num4 < array.Length; num4++)
							{
								var (text, label, op) = array[num4];
								WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z2_rotate\\shell\\" + text, exe, label, op);
							}
						}
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z3_resize", exe, "Resize…", "resize");
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z4_split", exe, "Split — pull out pages…", "split");
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z5_insert", exe, "Insert pages from another PDF…", "insert");
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z6_repeat", exe, "Common back — repeat one page…", "repeat");
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z6b_preflight", exe, "Preflight — check before printing", "preflight");
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z7_organize", exe, "Organize pages…", "organize");
					}
					if (Mod("aifix"))
					{
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\z6c_cmyk", exe, "Convert to CMYK (pure black text)", "cmyk");
					}
					if (Mod("shrink"))
					{
						WriteOp(cu, "Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\a00_compress", exe, "Compress PDF — same pages, smaller file", "shrink");
					}
					if (list3.Count > 0)
					{
						using RegistryKey registryKey5 = cu.CreateSubKey("Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI\\shell\\zz_openin");
						registryKey5.SetValue("MUIVerb", "Open in PrintJi");
						registryKey5.SetValue("Icon", "\"" + exe + "\",0");
						registryKey5.SetValue("SubCommands", "");
						foreach (var (value, value2, value3) in list3)
						{
							using RegistryKey registryKey6 = cu.CreateSubKey($"{"Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI"}\\shell\\zz_openin\\shell\\{value}_{value3}");
							registryKey6.SetValue("MUIVerb", value2);
							registryKey6.SetValue("Icon", "\"" + exe + "\",0");
							using RegistryKey registryKey7 = registryKey6.CreateSubKey("command");
							registryKey7.SetValue("", $"\"{exe}\" --open-module {value3} \"%1\"");
						}
					}
				}
				List<Preset> list4 = list.Where((Preset p) => p.IsBorder).ToList();
				List<Preset> list5 = list2.Where((Preset p) => p.IsBorder).ToList();
				string[] imageExts = ImageExts;
				foreach (string text2 in imageExts)
				{
					string text3 = "Software\\Classes\\SystemFileAssociations\\" + text2 + "\\shell\\SunderAI";
					cu.DeleteSubKeyTree(text3, throwOnMissingSubKey: false);
					if (!Mod("pdftool") && !Mod("aifix") && list4.Count == 0 && list5.Count == 0)
					{
						continue;
					}
					using RegistryKey registryKey8 = cu.CreateSubKey(text3);
					registryKey8.SetValue("MUIVerb", "PrintJi");
					registryKey8.SetValue("Icon", "\"" + exe + "\",0");
					registryKey8.SetValue("SubCommands", "");
					int num5 = 0;
					foreach (Preset item3 in list4)
					{
						using RegistryKey registryKey9 = cu.CreateSubKey($"{text3}\\shell\\b{num5++:00}_{item3.Id}");
						registryKey9.SetValue("MUIVerb", item3.Name);
						registryKey9.SetValue("Icon", "\"" + exe + "\",0");
						using RegistryKey registryKey10 = registryKey9.CreateSubKey("command");
						registryKey10.SetValue("", $"\"{exe}\" --run-preset {item3.Id} \"%1\"");
					}
					if (list5.Count > 0)
					{
						using RegistryKey registryKey11 = cu.CreateSubKey(text3 + "\\shell\\h0_mypresets");
						registryKey11.SetValue("MUIVerb", "My presets");
						registryKey11.SetValue("Icon", "\"" + exe + "\",0");
						registryKey11.SetValue("SubCommands", "");
						int num6 = 0;
						foreach (Preset item4 in list5)
						{
							using RegistryKey registryKey12 = cu.CreateSubKey($"{text3}\\shell\\h0_mypresets\\shell\\u{num6++:00}_{item4.Id}");
							registryKey12.SetValue("MUIVerb", item4.Name);
							registryKey12.SetValue("Icon", "\"" + exe + "\",0");
							using RegistryKey registryKey13 = registryKey12.CreateSubKey("command");
							registryKey13.SetValue("", $"\"{exe}\" --run-preset {item4.Id} \"%1\"");
						}
					}
					if (Mod("pdftool"))
					{
						WriteOp(cu, text3 + "\\shell\\i1_img2pdf", exe, "Photos → one PDF", "img2pdf");
						WriteOp(cu, text3 + "\\shell\\i4_organize", exe, "Organize photos…", "organize");
						WriteOp(cu, text3 + "\\shell\\i5_resize", exe, "Resize photo…", "resize");
					}
					if (!Mod("aifix"))
					{
						continue;
					}
					WriteOp(cu, text3 + "\\shell\\i2_fixphoto", exe, "Fix WhatsApp photo (press-ready)", "fixphoto");
					WriteOp(cu, text3 + "\\shell\\i2b_cmyk", exe, "Convert to CMYK (pure black text)", "cmyk");
					using RegistryKey registryKey14 = cu.CreateSubKey(text3 + "\\shell\\i3_openaifix");
					registryKey14.SetValue("MUIVerb", "Open in AI Fix");
					registryKey14.SetValue("Icon", "\"" + exe + "\",0");
					using RegistryKey registryKey15 = registryKey14.CreateSubKey("command");
					registryKey15.SetValue("", "\"" + exe + "\" --open-module aifix \"%1\"");
				}
				cu.DeleteSubKeyTree("Software\\Classes\\*\\shell\\SunderAI.chat", throwOnMissingSubKey: false);
				if (lic == null || lic.HasFeature("chat"))
				{
					string text4 = (lic?.Customer ?? "").Trim();
					string label2 = ((text4.Length > 0 && text4.Length <= 40) ? ("Send to " + text4 + " chat…") : "Send with PrintJi Chat…");
					WriteOp(cu, "Software\\Classes\\*\\shell\\SunderAI.chat", exe, label2, "chat");
				}
			}
			finally
			{
				if (cu != null)
				{
					((IDisposable)cu).Dispose();
				}
			}
			bool Mod(string id)
			{
				return PresetRunner.LicenceAllows(lic, id);
			}
			void WriteItem(string keyPath, Preset p)
			{
				using RegistryKey registryKey16 = cu.CreateSubKey(keyPath);
				registryKey16.SetValue("MUIVerb", p.Name);
				registryKey16.SetValue("Icon", "\"" + exe + "\",0");
				using RegistryKey registryKey17 = registryKey16.CreateSubKey("command");
				registryKey17.SetValue("", $"\"{exe}\" --run-preset {p.Id} \"%1\"");
			}
		}
		catch
		{
		}
	}

	private static void WriteOp(RegistryKey cu, string keyPath, string exe, string label, string op)
	{
		using RegistryKey registryKey = cu.CreateSubKey(keyPath);
		registryKey.SetValue("MUIVerb", label);
		registryKey.SetValue("Icon", "\"" + exe + "\",0");
		registryKey.SetValue("MultiSelectModel", "Player");
		using RegistryKey registryKey2 = registryKey.CreateSubKey("command");
		registryKey2.SetValue("", $"\"{exe}\" --ctx-op {op} \"%1\"");
	}

	public static void Remove()
	{
		try
		{
			Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\SystemFileAssociations\\.pdf\\shell\\SunderAI", throwOnMissingSubKey: false);
			Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\*\\shell\\SunderAI.chat", throwOnMissingSubKey: false);
			string[] imageExts = ImageExts;
			foreach (string text in imageExts)
			{
				Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\SystemFileAssociations\\" + text + "\\shell\\SunderAI", throwOnMissingSubKey: false);
			}
		}
		catch
		{
		}
	}
}
