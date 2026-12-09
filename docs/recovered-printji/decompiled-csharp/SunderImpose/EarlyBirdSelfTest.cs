using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Microsoft.Win32;
using SunderLicensing;

namespace SunderImpose;

internal static class EarlyBirdSelfTest
{
	private const string TestMobile = "9000000098";

	private static int _fails;

	private static string Ver => Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "";

	private static void Check(bool ok, string what)
	{
		Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what);
		if (!ok)
		{
			_fails++;
		}
	}

	public static int Run(string[] args)
	{
		if (args.Length >= 2 && args[1] == "live-start")
		{
			return LiveStart();
		}
		if (args.Length >= 4 && args[1] == "live-verify")
		{
			return LiveVerify(args[2], args[3]);
		}
		_fails = 0;
		Console.WriteLine("early-bird self-test");
		Check(EarlyBirdClient.NormaliseMobile("98765 43210") == "9876543210", "spaces are fine");
		Check(EarlyBirdClient.NormaliseMobile("+91 98765-43210") == "9876543210", "+91 and dashes are fine");
		Check(EarlyBirdClient.NormaliseMobile("09876543210") == "9876543210", "a leading 0 is fine");
		Check(EarlyBirdClient.NormaliseMobile("5876543210") == "" && EarlyBirdClient.NormaliseMobile("98765") == "", "not a mobile: refused before anything is sent");
		Check(EarlyBirdClient.NormaliseMobile("+92 300 1234567") == "+923001234567", "outside India: + and the country code");
		Check(EarlyBirdClient.NormaliseMobile("0092 300-1234567") == "+923001234567", "outside India: 00 and the country code");
		Check(EarlyBirdClient.NormaliseMobile("+91 98765 43210") == "9876543210" && EarlyBirdClient.NormaliseMobile("+92 30") == "", "+91 is still India; a short foreign number is refused");
		object sent = null;
		EarlyBirdClient earlyBirdClient = new EarlyBirdClient("http://127.0.0.1:9", "9.2.1")
		{
			Fake = (object b) =>
			{
				sent = b;
				return "{\"ok\":true,\"on\":true}";
			}
		};
		Check(earlyBirdClient.IsOn(), "status on → the card shows");
		earlyBirdClient.Fake = (object _) => "{\"ok\":true,\"on\":false}";
		Check(!earlyBirdClient.IsOn(), "status off → the card stays hidden, the trial stays");
		earlyBirdClient.Fake = (object _) =>
		{
			throw new InvalidOperationException("no network");
		};
		Check(!earlyBirdClient.IsOn(), "portal unreachable → hidden, nothing breaks");
		earlyBirdClient.Fake = (object _) => "<html>502</html>";
		Check(!earlyBirdClient.IsOn(), "a page that is not JSON → hidden");
		earlyBirdClient.Fake = (object b) =>
		{
			sent = b;
			return "{\"ok\":true,\"ticket\":\"t123\",\"mobile\":\"90******99\",\"maybe\":true}";
		};
		EarlyBirdClient.Result result = earlyBirdClient.Start("Renu", "Sunder Printing Press", "Karnal", "9000000098", "fp");
		string text = JsonSerializer.Serialize(sent);
		Check(result.Ok && result.Ticket == "t123" && result.MaskedMobile == "90******99" && result.Maybe, "start: ticket, masked number, 'may still arrive'");
		Check(text.Contains("\"action\":\"start\"") && text.Contains("\"mobile\":\"9000000098\"") && text.Contains("\"version\":\"9.2.1\""), "start sends action, mobile and version");
		earlyBirdClient.Fake = (object _) => "{\"ok\":false,\"field\":\"mobile\",\"error\":\"Use the mobile number that has WhatsApp.\"}";
		result = earlyBirdClient.Start("Renu", "Press", "Karnal", "9000000098", "fp");
		Check(!result.Ok && result.Field == "mobile" && result.Error.Length > 0, "a refused field comes back named");
		earlyBirdClient.Fake = (object _) => "{\"ok\":false,\"off\":true,\"error\":\"The offer has ended.\"}";
		Check(earlyBirdClient.Start("a", "b", "c", "9000000098", "fp").Off, "the offer ended between status and start");
		earlyBirdClient.Fake = (object _) => "{\"ok\":true,\"serial\":\"SUNDER-EB26-TEST-0001\",\"token\":\"abc.def\"}";
		EarlyBirdClient.Result result2 = earlyBirdClient.Verify("t123", "123456", "fp");
		Check(result2.Ok && result2.Serial == "SUNDER-EB26-TEST-0001" && result2.Token == "abc.def", "verify: serial + token");
		earlyBirdClient.Fake = (object _) => "{\"ok\":false,\"field\":\"code\",\"error\":\"That code is not right. 4 tries left.\"}";
		result2 = earlyBirdClient.Verify("t123", "000000", "fp");
		Check(!result2.Ok && result2.Field == "code", "a wrong code points at the code box");
		LicenseInfo licenseInfo = new LicenseInfo
		{
			State = LicenseState.Active,
			ExpiryUtc = new DateTime(2099, 12, 31, 0, 0, 0, DateTimeKind.Utc)
		};
		Check(licenseInfo.IsLifetime && !LicenseWindow.OfferFor(licenseInfo), "a 2099 licence is lifetime and is never offered the deal again");
		Check(LicenseWindow.OfferFor(new LicenseInfo
		{
			State = LicenseState.Active,
			Plan = "demo",
			ExpiryUtc = DateTime.UtcNow.AddDays(5.0)
		}), "a trial PC is offered it");
		Check(LicenseWindow.OfferFor(new LicenseInfo
		{
			State = LicenseState.Demo,
			Plan = "pro",
			ExpiryUtc = DateTime.UtcNow.AddDays(-5.0)
		}), "an expired licence is offered it");
		Check(!LicenseWindow.OfferFor(new LicenseInfo
		{
			State = LicenseState.Active,
			Plan = "pro",
			ExpiryUtc = DateTime.UtcNow.AddDays(200.0)
		}), "a paying licence is not");
		Console.WriteLine((_fails == 0) ? "EARLY-BIRD SELF-TEST PASS" : $"EARLY-BIRD SELF-TEST FAIL ({_fails})");
		return (_fails != 0) ? 1 : 0;
	}

	private static int LiveStart()
	{
		EarlyBirdClient earlyBirdClient = new EarlyBirdClient("https://printji.in/impose/api", Ver);
		Console.WriteLine("status on: " + earlyBirdClient.IsOn());
		EarlyBirdClient.Result result = earlyBirdClient.Start("PrintJi test", "PrintJi test press", "Karnal", "9000000098", MachineFingerprint.Get());
		Console.WriteLine($"start ok={result.Ok} ticket={result.Ticket} mobile={result.MaskedMobile} dryrun={result.DryRun} maybe={result.Maybe} field={result.Field} error={result.Error}");
		return (!result.Ok) ? 1 : 0;
	}

	private static int LiveVerify(string ticket, string code)
	{
		EarlyBirdClient earlyBirdClient = new EarlyBirdClient("https://printji.in/impose/api", Ver);
		EarlyBirdClient.Result result = earlyBirdClient.Verify(ticket, (code == "000000") ? "111111" : "000000", MachineFingerprint.Get());
		Console.WriteLine($"wrong code: ok={result.Ok} field={result.Field} error={result.Error}");
		EarlyBirdClient.Result r = earlyBirdClient.Verify(ticket, code, MachineFingerprint.Get());
		Console.WriteLine($"verify ok={r.Ok} serial={r.Serial} token={((r.Token.Length > 0) ? (r.Token.Length + " chars") : "none")} error={r.Error}");
		if (!r.Ok)
		{
			return 1;
		}
		string text = Path.Combine(Path.GetTempPath(), "printji_eb_selftest_" + Environment.ProcessId);
		try
		{
			LicenseInfo licenseInfo = new LicenseManager(text, "-----BEGIN PUBLIC KEY-----\nMIIBIjANBgkqhkiG9w0BAQEFAAOCAQ8AMIIBCgKCAQEA6imFyX/WyrtMvAumCbKB\nxFHnm2zk4Qob7Ng5j4UrE6KFsOedAbIFuBwIPqdKOo2EdtHopArT8Lu4ak3UzExQ\nznH/NtRfv7seF75dDQnXvmPAbdW0m92TWTAyEiSBFECk1aNtYQVPCZsGLUoKEneg\n0nPEajoaRhEqCTlm9g6Lei1RqhaO2XBGyAVLnZnq68hGnKJUQhC7DFt2ZaNbPilq\nEtzuNZiu5xE042eXJMPVyUnMqzxwVqJR/U9nSP8GTkA5EF4EuE3v6r9TGvDGEf3m\nQoed2B8Rp0ZYql+9oAT0/mOqVnEgqk/xZAWJcHdKNpplehLjCGyn3zC12ZtnxaLf\n8QIDAQAB\n-----END PUBLIC KEY-----\n", "Software\\SunderImpose_EarlyBirdSelfTest").ActivateWith((string _) => ServerResult.Success(r.Token));
			Console.WriteLine($"stored: state={licenseInfo.State} lifetime={licenseInfo.IsLifetime} plan={licenseInfo.Plan} modules={string.Join(",", licenseInfo.Modules)} expiry={licenseInfo.ExpiryUtc:yyyy-MM-dd} message={licenseInfo.Message}");
			return (licenseInfo.State != LicenseState.Active || !licenseInfo.IsLifetime) ? 1 : 0;
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
			try
			{
				Registry.CurrentUser.DeleteSubKeyTree("Software\\SunderImpose_EarlyBirdSelfTest", throwOnMissingSubKey: false);
			}
			catch
			{
			}
		}
	}
}
