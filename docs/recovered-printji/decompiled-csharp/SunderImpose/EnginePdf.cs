using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace SunderImpose;

internal static class EnginePdf
{
	public readonly record struct Step(int File, int Page, int Rotate);

	public sealed record CompactResult(bool Ok, string? Why, int Pages, int Dups, long SrcBytes, long DstBytes, double Seconds);

	internal static long? HugeMbOverride;

	internal static long PdfSharpLimit = 2147483647L;

	private const string Script = "\nimport sys, json, fitz\ntry:\n    fitz.TOOLS.mupdf_display_errors(False)   # MuPDF prints errors to STDOUT — keep our output clean\nexcept Exception:\n    pass\n\ndef W(p):\n    # \\\\?\\ form works on every machine - a PLAIN path over ~250 chars only works when the\n    # customer's Windows has long paths enabled, and by default it does not (deep OneDrive\n    # folders get there easily). Network shares need the UNC spelling of the prefix.\n    if len(p) < 248 or p.startswith('\\\\\\\\?\\\\'):\n        return p\n    return '\\\\\\\\?\\\\UNC' + p[1:] if p.startswith('\\\\\\\\') else '\\\\\\\\?\\\\' + p\n\njob = json.load(open(sys.argv[1], encoding='utf-8'))\nsrcs = [fitz.open(W(p)) for p in job['files']]\nout = fitz.open()\n\n# Consecutive pages of the same file with the same rotation are copied in ONE call — a plain\n# 1-500 split becomes a single streamed insert instead of 500 of them.\nrun_f = run_a = run_b = run_r = None\ndef flush():\n    global run_f\n    if run_f is None:\n        return\n    if run_r:\n        # A rotation step is a DELTA on whatever the page already carries. insert_pdf's rotate=\n        # SETS the absolute value, so each page gets its own computed target — a book whose pages\n        # already sit at /Rotate 90 must come out at 180, not stay at 90.\n        for pg in range(run_a, run_b + 1):\n            out.insert_pdf(srcs[run_f], from_page=pg, to_page=pg,\n                           rotate=(srcs[run_f][pg].rotation + run_r) % 360)\n    else:\n        out.insert_pdf(srcs[run_f], from_page=run_a, to_page=run_b)\n    run_f = None\n\nfor f, p, r in job['plan']:\n    if run_f == f and p == run_b + 1 and r == run_r:\n        run_b = p\n        continue\n    flush()\n    run_f, run_a, run_b, run_r = f, p, p, r\nflush()\n\nout.save(W(job['out']), garbage=3, deflate=True)\nn = out.page_count\nout.close()\nfor s in srcs:\n    s.close()\nprint(n)\n";

	private const string CompactScript = "import sys, json, hashlib, re, time, os\nimport fitz\ntry:\n    fitz.TOOLS.mupdf_display_errors(False)   # MuPDF prints errors to STDOUT - keep our output clean\nexcept Exception:\n    pass\n\n\ndef W(p):\n    if len(p) < 248 or p.startswith('\\\\\\\\?\\\\'):\n        return p\n    return '\\\\\\\\?\\\\UNC' + p[1:] if p.startswith('\\\\\\\\') else '\\\\\\\\?\\\\' + p\n\n\ndef progress(done, total):\n    try:\n        print(json.dumps({'progress': done, 'total': total}), file=sys.stderr, flush=True)\n    except Exception:\n        pass\n\n\ndef fail(why):\n    print(json.dumps({'ok': False, 'why': why}))\n    sys.exit(1)\n\n\nsrc, dst = sys.argv[1], sys.argv[2]\nt0 = time.time()\ndoc = fitz.open(W(src))\nif not doc.is_pdf or doc.needs_pass:\n    fail('not a PDF that can be opened' if not doc.is_pdf else 'password-protected')\nn = doc.xref_length()\npages = doc.page_count\nsizes_before = [(round(p.rect.width, 2), round(p.rect.height, 2), p.rotation) for p in doc]\n\nREF = re.compile(r'\\b(\\d+) 0 R\\b')\nNAME = re.compile(r'/Name\\s*/[^\\s/<>\\[\\]()]+')      # /Name /Im18: an obsolete label, different on every page, means nothing\n# objects whose IDENTITY matters stay their own: the page tree, annotations, form fields, layers, structure,\n# and the file's own machinery. Everything else (pictures, drawings, fonts, colour spaces, graphics states,\n# resource lists, plain values) is the same thing when it reads the same.\nKEEP = re.compile(r'/Type\\s*/(Page|Pages|Catalog|Annot|StructElem|StructTreeRoot|ObjStm|XRef|OCG|OCMD|Outlines|Outline|Metadata|Sig)\\b|/FT\\s*/|/Kids\\b|/Parent\\b|/Subtype\\s*/Widget\\b')\n\n# 1) one pass over the file: every stream's bytes hashed ONCE (the whole file is read exactly one time), every\n#    object's words kept\nraw_hash, dict_text, bytes_read, step = {}, {}, 0, max(1, n // 50)\nfor xref in range(1, n):\n    try:\n        text = doc.xref_object(xref, compressed=True)\n    except Exception:\n        text = None\n    if text and not KEEP.search(text):\n        dict_text[xref] = NAME.sub('', text)\n        try:\n            if doc.xref_is_stream(xref):\n                raw = doc.xref_stream_raw(xref)\n                if raw is None:\n                    dict_text.pop(xref, None)\n                else:\n                    bytes_read += len(raw)\n                    raw_hash[xref] = hashlib.sha1(raw).digest()\n        except Exception:\n            dict_text.pop(xref, None)\n    if xref % step == 0:\n        progress(xref, n)\n\n# 2) two objects are the same thing when their bytes AND their words are the same, once every reference inside\n#    the words is read through what is already known to be the same: pictures and profiles first, then the\n#    drawings and colour spaces that hold them, then whatever holds those - until nothing new turns up\nremap = {}\n\n\ndef mapped(text):\n    return REF.sub(lambda m: '%d 0 R' % remap.get(int(m.group(1)), int(m.group(1))), text)\n\n\nwhile True:\n    seen, new = {}, 0\n    for xref, text in dict_text.items():\n        if xref in remap:\n            continue\n        key = (raw_hash.get(xref, b''), hashlib.sha1(mapped(text).encode('utf-8', 'replace')).digest())\n        first = seen.setdefault(key, xref)\n        if first != xref:\n            remap[xref] = first\n            new += 1\n    if new == 0:\n        break\ndups = len(remap)\nif dups == 0:\n    print(json.dumps({'ok': True, 'pages': pages, 'dups': 0, 'src_bytes': os.path.getsize(src), 'dst_bytes': 0,\n                      'seconds': round(time.time() - t0, 1)}))\n    sys.exit(0)\n\n# 3) everything that survives points at the surviving copies. A plain object is rewritten; a stream object keeps its\n#    bytes (update_object would drop them) - each key of its words that holds a reference is set again, as PDF text\n#    with the references read through the map.\nrepointed, rewritten = 0, 0\nfor xref in range(1, n):\n    if xref in remap:\n        continue\n    try:\n        obj = doc.xref_object(xref, compressed=True)\n    except Exception:\n        continue\n    if ' 0 R' not in obj:\n        continue\n    new_obj = mapped(obj)\n    if new_obj == obj:\n        continue\n    if not doc.xref_is_stream(xref):\n        doc.update_object(xref, new_obj)\n        repointed += 1\n        continue\n    done = False\n    try:\n        for key in doc.xref_get_keys(xref):\n            t, val = doc.xref_get_key(xref, key)\n            if ' 0 R' not in val:\n                continue\n            nv = mapped(val)\n            if nv != val:\n                doc.xref_set_key(xref, key, nv)\n        done = mapped(doc.xref_object(xref, compressed=True)) == doc.xref_object(xref, compressed=True) and doc.xref_is_stream(xref)\n    except Exception:\n        done = False\n    if not done:\n        # the slow, always-right way: the decoded bytes go back in under the new words\n        data = doc.xref_stream(xref)\n        doc.update_object(xref, new_obj)\n        doc.update_stream(xref, data, compress=1)\n        rewritten += 1\n    repointed += 1\n\ndoc.save(W(dst), garbage=2, deflate=True)\ndoc.close()\n\n# 4) the copy must be the same pages: count, every page's size and turn, and a few pages drawn and compared\na, b = fitz.open(W(src)), fitz.open(W(dst))\nif b.page_count != pages:\n    fail('the copy has %d pages, the file %d' % (b.page_count, pages))\nsizes_after = [(round(p.rect.width, 2), round(p.rect.height, 2), p.rotation) for p in b]\nif sizes_after != sizes_before:\n    fail('a page size changed in the copy')\nfor pno in sorted({0, pages // 2, pages - 1}):\n    pa = a[pno].get_pixmap(dpi=36, colorspace=fitz.csRGB)\n    pb = b[pno].get_pixmap(dpi=36, colorspace=fitz.csRGB)\n    if pa.samples != pb.samples:\n        fail('page %d does not look the same in the copy' % (pno + 1))\nprint(json.dumps({'ok': True, 'pages': pages, 'dups': dups, 'distinct': len(dict_text) - dups, 'repointed': repointed, 'rewritten': rewritten,\n                  'src_bytes': os.path.getsize(src), 'dst_bytes': os.path.getsize(dst), 'seconds': round(time.time() - t0, 1)}))\n";

	public static bool Available => VdpEngine.PythonExe() != null;

	private static long ThresholdMb
	{
		get
		{
			long? hugeMbOverride = HugeMbOverride;
			if (!hugeMbOverride.HasValue)
			{
				if (!long.TryParse(Environment.GetEnvironmentVariable("SUNDERAI_HUGE_MB"), out var result) || result <= 0)
				{
					return 500L;
				}
				return result;
			}
			return hugeMbOverride.GetValueOrDefault();
		}
	}

	public static string? LastError { get; private set; }

	public static string Size(long bytes)
	{
		if (bytes < 1000000000)
		{
			if (bytes >= 1000000)
			{
				return $"{(double)bytes / 1000000.0:0} MB";
			}
			return $"{Math.Max(1L, bytes / 1000)} KB";
		}
		return $"{(double)bytes / 1000000000.0:0.0} GB";
	}

	public static bool IsHuge(string path)
	{
		try
		{
			return new FileInfo(path).Length > ThresholdMb * 1024 * 1024;
		}
		catch
		{
			return false;
		}
	}

	public static bool AnyHuge(IEnumerable<string> files)
	{
		foreach (string file in files)
		{
			if (IsHuge(file))
			{
				return true;
			}
		}
		return false;
	}

	public static CompactResult Compact(string src, string dst, IProgress<double>? progress = null, CancellationToken ct = default(CancellationToken), int timeoutMs = 1200000)
	{
		long num = 0L;
		try
		{
			num = new FileInfo(src).Length;
		}
		catch
		{
		}
		try
		{
			string text = VdpEngine.PythonExe();
			if (text == null)
			{
				return new CompactResult(Ok: false, "the print engine is not installed", 0, 0, num, 0L, 0.0);
			}
			string text2 = TempFiles.In($"plan_{Environment.ProcessId}_compact.py");
			File.WriteAllText(text2, "import sys, json, hashlib, re, time, os\nimport fitz\ntry:\n    fitz.TOOLS.mupdf_display_errors(False)   # MuPDF prints errors to STDOUT - keep our output clean\nexcept Exception:\n    pass\n\n\ndef W(p):\n    if len(p) < 248 or p.startswith('\\\\\\\\?\\\\'):\n        return p\n    return '\\\\\\\\?\\\\UNC' + p[1:] if p.startswith('\\\\\\\\') else '\\\\\\\\?\\\\' + p\n\n\ndef progress(done, total):\n    try:\n        print(json.dumps({'progress': done, 'total': total}), file=sys.stderr, flush=True)\n    except Exception:\n        pass\n\n\ndef fail(why):\n    print(json.dumps({'ok': False, 'why': why}))\n    sys.exit(1)\n\n\nsrc, dst = sys.argv[1], sys.argv[2]\nt0 = time.time()\ndoc = fitz.open(W(src))\nif not doc.is_pdf or doc.needs_pass:\n    fail('not a PDF that can be opened' if not doc.is_pdf else 'password-protected')\nn = doc.xref_length()\npages = doc.page_count\nsizes_before = [(round(p.rect.width, 2), round(p.rect.height, 2), p.rotation) for p in doc]\n\nREF = re.compile(r'\\b(\\d+) 0 R\\b')\nNAME = re.compile(r'/Name\\s*/[^\\s/<>\\[\\]()]+')      # /Name /Im18: an obsolete label, different on every page, means nothing\n# objects whose IDENTITY matters stay their own: the page tree, annotations, form fields, layers, structure,\n# and the file's own machinery. Everything else (pictures, drawings, fonts, colour spaces, graphics states,\n# resource lists, plain values) is the same thing when it reads the same.\nKEEP = re.compile(r'/Type\\s*/(Page|Pages|Catalog|Annot|StructElem|StructTreeRoot|ObjStm|XRef|OCG|OCMD|Outlines|Outline|Metadata|Sig)\\b|/FT\\s*/|/Kids\\b|/Parent\\b|/Subtype\\s*/Widget\\b')\n\n# 1) one pass over the file: every stream's bytes hashed ONCE (the whole file is read exactly one time), every\n#    object's words kept\nraw_hash, dict_text, bytes_read, step = {}, {}, 0, max(1, n // 50)\nfor xref in range(1, n):\n    try:\n        text = doc.xref_object(xref, compressed=True)\n    except Exception:\n        text = None\n    if text and not KEEP.search(text):\n        dict_text[xref] = NAME.sub('', text)\n        try:\n            if doc.xref_is_stream(xref):\n                raw = doc.xref_stream_raw(xref)\n                if raw is None:\n                    dict_text.pop(xref, None)\n                else:\n                    bytes_read += len(raw)\n                    raw_hash[xref] = hashlib.sha1(raw).digest()\n        except Exception:\n            dict_text.pop(xref, None)\n    if xref % step == 0:\n        progress(xref, n)\n\n# 2) two objects are the same thing when their bytes AND their words are the same, once every reference inside\n#    the words is read through what is already known to be the same: pictures and profiles first, then the\n#    drawings and colour spaces that hold them, then whatever holds those - until nothing new turns up\nremap = {}\n\n\ndef mapped(text):\n    return REF.sub(lambda m: '%d 0 R' % remap.get(int(m.group(1)), int(m.group(1))), text)\n\n\nwhile True:\n    seen, new = {}, 0\n    for xref, text in dict_text.items():\n        if xref in remap:\n            continue\n        key = (raw_hash.get(xref, b''), hashlib.sha1(mapped(text).encode('utf-8', 'replace')).digest())\n        first = seen.setdefault(key, xref)\n        if first != xref:\n            remap[xref] = first\n            new += 1\n    if new == 0:\n        break\ndups = len(remap)\nif dups == 0:\n    print(json.dumps({'ok': True, 'pages': pages, 'dups': 0, 'src_bytes': os.path.getsize(src), 'dst_bytes': 0,\n                      'seconds': round(time.time() - t0, 1)}))\n    sys.exit(0)\n\n# 3) everything that survives points at the surviving copies. A plain object is rewritten; a stream object keeps its\n#    bytes (update_object would drop them) - each key of its words that holds a reference is set again, as PDF text\n#    with the references read through the map.\nrepointed, rewritten = 0, 0\nfor xref in range(1, n):\n    if xref in remap:\n        continue\n    try:\n        obj = doc.xref_object(xref, compressed=True)\n    except Exception:\n        continue\n    if ' 0 R' not in obj:\n        continue\n    new_obj = mapped(obj)\n    if new_obj == obj:\n        continue\n    if not doc.xref_is_stream(xref):\n        doc.update_object(xref, new_obj)\n        repointed += 1\n        continue\n    done = False\n    try:\n        for key in doc.xref_get_keys(xref):\n            t, val = doc.xref_get_key(xref, key)\n            if ' 0 R' not in val:\n                continue\n            nv = mapped(val)\n            if nv != val:\n                doc.xref_set_key(xref, key, nv)\n        done = mapped(doc.xref_object(xref, compressed=True)) == doc.xref_object(xref, compressed=True) and doc.xref_is_stream(xref)\n    except Exception:\n        done = False\n    if not done:\n        # the slow, always-right way: the decoded bytes go back in under the new words\n        data = doc.xref_stream(xref)\n        doc.update_object(xref, new_obj)\n        doc.update_stream(xref, data, compress=1)\n        rewritten += 1\n    repointed += 1\n\ndoc.save(W(dst), garbage=2, deflate=True)\ndoc.close()\n\n# 4) the copy must be the same pages: count, every page's size and turn, and a few pages drawn and compared\na, b = fitz.open(W(src)), fitz.open(W(dst))\nif b.page_count != pages:\n    fail('the copy has %d pages, the file %d' % (b.page_count, pages))\nsizes_after = [(round(p.rect.width, 2), round(p.rect.height, 2), p.rotation) for p in b]\nif sizes_after != sizes_before:\n    fail('a page size changed in the copy')\nfor pno in sorted({0, pages // 2, pages - 1}):\n    pa = a[pno].get_pixmap(dpi=36, colorspace=fitz.csRGB)\n    pb = b[pno].get_pixmap(dpi=36, colorspace=fitz.csRGB)\n    if pa.samples != pb.samples:\n        fail('page %d does not look the same in the copy' % (pno + 1))\nprint(json.dumps({'ok': True, 'pages': pages, 'dups': dups, 'distinct': len(dict_text) - dups, 'repointed': repointed, 'rewritten': rewritten,\n                  'src_bytes': os.path.getsize(src), 'dst_bytes': os.path.getsize(dst), 'seconds': round(time.time() - t0, 1)}))\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			Stopwatch stopwatch = Stopwatch.StartNew();
			var (num2, text3, text4) = Proc.RunWatching(text, $"\"{text2}\" \"{LongSafe(src)}\" \"{LongSafe(dst)}\"", timeoutMs, (string line) =>
			{
				if (progress == null || !line.StartsWith("{\"progress\"", StringComparison.Ordinal))
				{
					return;
				}
				try
				{
					using JsonDocument jsonDocument2 = JsonDocument.Parse(line);
					progress.Report(jsonDocument2.RootElement.GetProperty("progress").GetDouble() / Math.Max(1.0, jsonDocument2.RootElement.GetProperty("total").GetDouble()));
				}
				catch
				{
				}
			}, ct);
			if (ct.IsCancellationRequested)
			{
				try
				{
					File.Delete(dst);
				}
				catch
				{
				}
				return new CompactResult(Ok: false, "cancelled", 0, 0, num, 0L, stopwatch.Elapsed.TotalSeconds);
			}
			string text5 = null;
			string[] array = text3.Split('\n');
			for (int num3 = 0; num3 < array.Length; num3++)
			{
				string text6 = array[num3].Trim();
				if (text6.StartsWith("{"))
				{
					text5 = text6;
				}
			}
			if (text5 == null)
			{
				try
				{
					File.Delete(dst);
				}
				catch
				{
				}
				string text7 = ((num2 == -1) ? text4.Trim() : "");
				array = text4.Split('\n');
				for (int num3 = 0; num3 < array.Length; num3++)
				{
					string text8 = array[num3].Trim();
					if (text8.Length > 0 && !text8.StartsWith("{"))
					{
						text7 = text8;
					}
				}
				string? why;
				if (text7.Length <= 0)
				{
					why = "the engine gave no answer";
				}
				else
				{
					why = ((text7.Length > 160) ? text7.Substring(0, 160) : text7);
				}
				return new CompactResult(Ok: false, why, 0, 0, num, 0L, stopwatch.Elapsed.TotalSeconds);
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(text5);
			JsonElement rootElement = jsonDocument.RootElement;
			if (!rootElement.TryGetProperty("ok", out var value) || !value.GetBoolean())
			{
				try
				{
					File.Delete(dst);
				}
				catch
				{
				}
				JsonElement value2;
				return new CompactResult(Ok: false, rootElement.TryGetProperty("why", out value2) ? value2.GetString() : "the engine said no", 0, 0, num, 0L, stopwatch.Elapsed.TotalSeconds);
			}
			long num4 = (rootElement.TryGetProperty("dst_bytes", out var value3) ? value3.GetInt64() : 0);
			if (num4 > 0 && !File.Exists(dst))
			{
				return new CompactResult(Ok: false, "the copy was not written", 0, 0, num, 0L, stopwatch.Elapsed.TotalSeconds);
			}
			JsonElement value4;
			JsonElement value5;
			JsonElement value6;
			JsonElement value7;
			return new CompactResult(Ok: true, null, rootElement.TryGetProperty("pages", out value4) ? value4.GetInt32() : 0, rootElement.TryGetProperty("dups", out value5) ? value5.GetInt32() : 0, rootElement.TryGetProperty("src_bytes", out value6) ? value6.GetInt64() : num, num4, rootElement.TryGetProperty("seconds", out value7) ? value7.GetDouble() : stopwatch.Elapsed.TotalSeconds);
		}
		catch (Exception ex)
		{
			try
			{
				File.Delete(dst);
			}
			catch
			{
			}
			return new CompactResult(Ok: false, ex.Message, 0, 0, num, 0L, 0.0);
		}
	}

	public static string FailReason()
	{
		return LastError ?? "please contact Sunder AI Labs.";
	}

	public static string LongSafe(string p)
	{
		if (p.Length >= 248 && !p.StartsWith("\\\\?\\", StringComparison.Ordinal))
		{
			if (!p.StartsWith("\\\\", StringComparison.Ordinal))
			{
				return "\\\\?\\" + p;
			}
			return "\\\\?\\UNC" + p.Substring(1);
		}
		return p;
	}

	public static int Run(IReadOnlyList<string> files, IReadOnlyList<Step> plan, string outPath, int timeoutMs = 1800000)
	{
		try
		{
			string text = VdpEngine.PythonExe();
			if (text == null || plan.Count == 0)
			{
				return -1;
			}
			LastError = null;
			try
			{
				long num = 0L;
				foreach (string file in files)
				{
					try
					{
						num += new FileInfo(file).Length;
					}
					catch
					{
					}
				}
				string pathRoot = Path.GetPathRoot(Path.GetFullPath(outPath));
				if (pathRoot != null && !pathRoot.StartsWith("\\\\", StringComparison.Ordinal) && num > 0)
				{
					DriveInfo driveInfo = new DriveInfo(pathRoot);
					if (driveInfo.AvailableFreeSpace < num / 2)
					{
						LastError = $"drive {pathRoot.TrimEnd('\\')} has only {(double)driveInfo.AvailableFreeSpace / 1073741824.0:0.0} GB free and this job needs roughly {(double)num / 1073741824.0:0.0} GB. Free some space and try again.";
						Telemetry.Error("pdftool", "engine-route: " + LastError);
						return -1;
					}
				}
			}
			catch
			{
			}
			string text2 = TempFiles.In($"plan_{Environment.ProcessId}_script.py");
			File.WriteAllText(text2, "\nimport sys, json, fitz\ntry:\n    fitz.TOOLS.mupdf_display_errors(False)   # MuPDF prints errors to STDOUT — keep our output clean\nexcept Exception:\n    pass\n\ndef W(p):\n    # \\\\?\\ form works on every machine - a PLAIN path over ~250 chars only works when the\n    # customer's Windows has long paths enabled, and by default it does not (deep OneDrive\n    # folders get there easily). Network shares need the UNC spelling of the prefix.\n    if len(p) < 248 or p.startswith('\\\\\\\\?\\\\'):\n        return p\n    return '\\\\\\\\?\\\\UNC' + p[1:] if p.startswith('\\\\\\\\') else '\\\\\\\\?\\\\' + p\n\njob = json.load(open(sys.argv[1], encoding='utf-8'))\nsrcs = [fitz.open(W(p)) for p in job['files']]\nout = fitz.open()\n\n# Consecutive pages of the same file with the same rotation are copied in ONE call — a plain\n# 1-500 split becomes a single streamed insert instead of 500 of them.\nrun_f = run_a = run_b = run_r = None\ndef flush():\n    global run_f\n    if run_f is None:\n        return\n    if run_r:\n        # A rotation step is a DELTA on whatever the page already carries. insert_pdf's rotate=\n        # SETS the absolute value, so each page gets its own computed target — a book whose pages\n        # already sit at /Rotate 90 must come out at 180, not stay at 90.\n        for pg in range(run_a, run_b + 1):\n            out.insert_pdf(srcs[run_f], from_page=pg, to_page=pg,\n                           rotate=(srcs[run_f][pg].rotation + run_r) % 360)\n    else:\n        out.insert_pdf(srcs[run_f], from_page=run_a, to_page=run_b)\n    run_f = None\n\nfor f, p, r in job['plan']:\n    if run_f == f and p == run_b + 1 and r == run_r:\n        run_b = p\n        continue\n    flush()\n    run_f, run_a, run_b, run_r = f, p, p, r\nflush()\n\nout.save(W(job['out']), garbage=3, deflate=True)\nn = out.page_count\nout.close()\nfor s in srcs:\n    s.close()\nprint(n)\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			List<int[]> list = new List<int[]>(plan.Count);
			foreach (Step item in plan)
			{
				list.Add(new int[3] { item.File, item.Page, item.Rotate });
			}
			string text3 = TempFiles.Work("plan_", ".json");
			File.WriteAllText(text3, JsonSerializer.Serialize(new
			{
				files = files,
				plan = list,
				@out = outPath
			}));
			var (num2, text4, text5) = Proc.Run(text, $"\"{text2}\" \"{text3}\"", timeoutMs);
			try
			{
				File.Delete(text3);
			}
			catch
			{
			}
			TempFiles.PurgeWorkFiles();
			if (num2 != 0 || !File.Exists(outPath))
			{
				string text6 = (from l in text5.Split('\n')
					select l.Trim()).LastOrDefault((string l) => l.Length > 0) ?? "";
				LastError = ((text6.Length > 0) ? ("the engine reported: " + ((text6.Length > 160) ? text6.Substring(0, 160) : text6)) : null);
				Telemetry.Error("pdftool", "engine-route: " + ((text5.Length > 140) ? text5.Substring(0, 140) : text5));
				return -1;
			}
			int result;
			return int.TryParse((from l in text4.Split('\n')
				select l.Trim()).LastOrDefault((string l) => l.Length > 0 && l.All(char.IsDigit)) ?? "", out result) ? result : plan.Count;
		}
		catch (Exception ex)
		{
			LastError = ex.Message;
			Telemetry.Error("pdftool", "engine-route: " + ex.Message);
			return -1;
		}
	}
}
