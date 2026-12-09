using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SunderImpose;

internal static class Preflight
{
	public sealed class Img
	{
		[JsonPropertyName("dpi")]
		public double Dpi { get; set; }

		[JsonPropertyName("cs")]
		public string Cs { get; set; } = "";

		[JsonPropertyName("px")]
		public string Px { get; set; } = "";
	}

	public sealed class PageInfo
	{
		[JsonPropertyName("n")]
		public int N { get; set; }

		[JsonPropertyName("w_mm")]
		public double WMm { get; set; }

		[JsonPropertyName("h_mm")]
		public double HMm { get; set; }

		[JsonPropertyName("rot")]
		public int Rot { get; set; }

		[JsonPropertyName("landscape")]
		public bool Landscape { get; set; }

		[JsonPropertyName("has_trim")]
		public bool HasTrim { get; set; }

		[JsonPropertyName("bleed_mm")]
		public double BleedMm { get; set; }

		[JsonPropertyName("edge_mm")]
		public double EdgeMm { get; set; }

		[JsonPropertyName("images")]
		public List<Img> Images { get; set; } = new List<Img>();

		[JsonPropertyName("fonts_missing")]
		public List<string> FontsMissing { get; set; } = new List<string>();

		[JsonPropertyName("empty")]
		public bool Empty { get; set; }

		[JsonPropertyName("k_only")]
		public int KOnly { get; set; }

		[JsonPropertyName("rich_black")]
		public int RichBlack { get; set; }

		[JsonPropertyName("rgb_black")]
		public int RgbBlack { get; set; }
	}

	public sealed class Result
	{
		[JsonPropertyName("ok")]
		public bool Ok { get; set; }

		[JsonPropertyName("error")]
		public string Error { get; set; } = "";

		[JsonPropertyName("pages")]
		public List<PageInfo> Pages { get; set; } = new List<PageInfo>();

		[JsonPropertyName("pdf_version")]
		public string PdfVersion { get; set; } = "";

		[JsonPropertyName("encrypted")]
		public bool Encrypted { get; set; }

		[JsonPropertyName("repaired")]
		public bool Repaired { get; set; }
	}

	private sealed class Finding
	{
		public string Level = "";

		public string What = "";

		public string Where = "";
	}

	private const string Script = "\nimport sys, json, re, fitz\ntry:\n    fitz.TOOLS.mupdf_display_errors(False)   # MuPDF prints its errors to STDOUT — keep it off our JSON\nexcept Exception:\n    pass\n\n# ── black text, the way a plate sees it ────────────────────────────────────────\n# The colour a viewer SHOWS is useless here: CMYK 0/0/0/100 and CMYK 75/68/67/90\n# both look black on screen. Only the ink operators in the content stream tell the\n# truth, so we read those: 'k' (CMYK), 'rg' (RGB), 'g' (grey), 'sc/scn' under a\n# named space — tracking q/Q like the renderer does — and look at what was set\n# when text was actually drawn.\n_STR = re.compile(r'\\((?:\\\\.|[^\\\\()])*\\)', re.S)\n_HEX = re.compile(r'<[0-9A-Fa-f\\s]*>')\n_TOK = re.compile(r'((?:[-\\d.]+\\s+)+)(k|rg|g|sc|scn)\\b|\\b(Tj|TJ)\\b|\\b(q|Q)\\b|/([^\\s/]+)\\s+cs\\b')\n\ndef _nums(s):\n    out = []\n    for t in s.split():\n        try:\n            out.append(float(t))\n        except ValueError:\n            pass\n    return out\n\ndef text_ink(page):\n    # -> (k_only, rich_black, rgb_black) counts of dark text drawn on this page\n    try:\n        raw = page.read_contents()\n    except Exception:\n        return (0, 0, 0)\n    if not raw:\n        return (0, 0, 0)\n    s = raw.decode('latin-1', 'replace')\n    s = _HEX.sub(' <> ', _STR.sub(' () ', s))\n\n    fill = ('none', ())\n    stack = []\n    k_only = rich = rgbk = 0\n\n    for m in _TOK.finditer(s):\n        if m.group(2):\n            v = _nums(m.group(1))\n            op = m.group(2)\n            if op == 'k' and len(v) >= 4:\n                fill = ('cmyk', tuple(v[-4:]))\n            elif op == 'rg' and len(v) >= 3:\n                fill = ('rgb', tuple(v[-3:]))\n            elif op == 'g' and len(v) >= 1:\n                fill = ('gray', (v[-1],))\n            elif op in ('sc', 'scn'):\n                if len(v) >= 4:\n                    fill = ('cmyk', tuple(v[-4:]))\n                elif len(v) == 3:\n                    fill = ('rgb', tuple(v))\n                elif len(v) == 1:\n                    fill = ('gray', (v[0],))\n        elif m.group(3):          # text was drawn with whatever fill is current\n            kind, v = fill\n            if kind == 'cmyk' and len(v) == 4:\n                c, mm_, y, k = v\n                if k >= 0.5:\n                    if (c + mm_ + y) > 0.05:\n                        rich += 1\n                    else:\n                        k_only += 1\n            elif kind == 'rgb' and len(v) == 3 and max(v) <= 0.2:\n                rgbk += 1\n            elif kind == 'gray' and len(v) == 1 and v[0] <= 0.2:\n                k_only += 1\n        elif m.group(4) == 'q':\n            stack.append(fill)\n        elif m.group(4) == 'Q':\n            if stack:\n                fill = stack.pop()\n    return (k_only, rich, rgbk)\n\n\nsrc = sys.argv[1]\ndoc = fitz.open(src)\nout = {'ok': True, 'pages': [], 'pdf_version': '', 'encrypted': bool(doc.needs_pass), 'repaired': bool(doc.is_repaired)}\ntry:\n    out['pdf_version'] = doc.pdf_version() if callable(getattr(doc, 'pdf_version', None)) else ''\nexcept Exception:\n    pass\n\nMM = 25.4 / 72.0\n\nfor i in range(doc.page_count):\n    p = doc.load_page(i)\n    r = p.rect\n    rot = p.rotation\n    w, h = r.width, r.height\n    if rot % 180:\n        w, h = h, w\n\n    # trim / bleed: how much paper is there outside the finished size?\n    has_trim = False\n    bleed = 0.0\n    try:\n        tb = p.trimbox\n        mb = p.mediabox\n        if tb and mb and (abs(tb.width - mb.width) > 0.5 or abs(tb.height - mb.height) > 0.5):\n            has_trim = True\n            bleed = min(abs(tb.x0 - mb.x0), abs(mb.x1 - tb.x1),\n                        abs(tb.y0 - mb.y0), abs(mb.y1 - tb.y1)) * MM\n    except Exception:\n        pass\n\n    # how close does anything printable sit to the edge that will be cut?\n    box = None\n    def grow(b):\n        global box\n        if b is None:\n            return\n        b = fitz.Rect(b)\n        if b.is_empty or b.is_infinite:\n            return\n        box = b if box is None else (box | b)\n    try:\n        for blk in p.get_text('blocks'):\n            grow(fitz.Rect(blk[:4]))\n    except Exception:\n        pass\n    try:\n        for d in p.get_drawings():\n            grow(d.get('rect'))\n    except Exception:\n        pass\n    imgs = []\n    try:\n        for info in p.get_image_info(xrefs=True):\n            bb = fitz.Rect(info['bbox'])\n            grow(bb)\n            wpt = max(1.0, bb.width)\n            hpt = max(1.0, bb.height)\n            dpi = min(info['width'] / (wpt / 72.0), info['height'] / (hpt / 72.0))\n            cs = (info.get('cs-name') or info.get('colorspace') or '')\n            if isinstance(cs, int):\n                cs = {1: 'Gray', 3: 'RGB', 4: 'CMYK'}.get(cs, str(cs))\n            imgs.append({'dpi': round(dpi, 1), 'cs': str(cs), 'px': '%dx%d' % (info['width'], info['height'])})\n    except Exception:\n        pass\n\n    edge = 99.0\n    if box is not None:\n        edge = min(box.x0 - r.x0, r.x1 - box.x1, box.y0 - r.y0, r.y1 - box.y1) * MM\n\n    missing = []\n    try:\n        for f in p.get_fonts(full=False):\n            # (xref, ext, type, basefont, name, encoding) — ext 'n/a' means the font is NOT embedded\n            if len(f) > 1 and str(f[1]).lower() in ('n/a', ''):\n                nm = str(f[3]) if len(f) > 3 else '?'\n                if nm not in missing:\n                    missing.append(nm)\n    except Exception:\n        pass\n\n    k_only, rich_black, rgb_black = text_ink(p)\n\n    out['pages'].append({\n        'k_only': k_only,\n        'rich_black': rich_black,\n        'rgb_black': rgb_black,\n        'n': i + 1,\n        'w_mm': round(w * MM, 1),\n        'h_mm': round(h * MM, 1),\n        'rot': rot,\n        'landscape': w > h,\n        'has_trim': has_trim,\n        'bleed_mm': round(bleed, 2),\n        'edge_mm': round(edge, 2),\n        'images': imgs,\n        'fonts_missing': missing,\n        'empty': box is None,\n    })\n\ndoc.close()\nprint(json.dumps(out))\n";

	private const double LowDpi = 150.0;

	private const double WarnDpi = 250.0;

	private const double SafeEdgeMm = 3.0;

	private static readonly XColor Ink = XColor.FromArgb(29, 29, 31);

	private static readonly XColor Muted = XColor.FromArgb(110, 110, 115);

	private static readonly XColor Line = XColor.FromArgb(228, 231, 236);

	private static readonly XColor Stop = XColor.FromArgb(201, 52, 56);

	private static readonly XColor Check = XColor.FromArgb(200, 134, 0);

	private static readonly XColor Good = XColor.FromArgb(30, 142, 62);

	private static readonly XColor Accent = XColor.FromArgb(37, 99, 235);

	public static Result? Analyse(string file, int timeoutMs = 1200000)
	{
		try
		{
			string text = VdpEngine.PythonExe();
			if (text == null)
			{
				return null;
			}
			string text2 = TempFiles.In($"plan_{Environment.ProcessId}_preflight.py");
			File.WriteAllText(text2, "\nimport sys, json, re, fitz\ntry:\n    fitz.TOOLS.mupdf_display_errors(False)   # MuPDF prints its errors to STDOUT — keep it off our JSON\nexcept Exception:\n    pass\n\n# ── black text, the way a plate sees it ────────────────────────────────────────\n# The colour a viewer SHOWS is useless here: CMYK 0/0/0/100 and CMYK 75/68/67/90\n# both look black on screen. Only the ink operators in the content stream tell the\n# truth, so we read those: 'k' (CMYK), 'rg' (RGB), 'g' (grey), 'sc/scn' under a\n# named space — tracking q/Q like the renderer does — and look at what was set\n# when text was actually drawn.\n_STR = re.compile(r'\\((?:\\\\.|[^\\\\()])*\\)', re.S)\n_HEX = re.compile(r'<[0-9A-Fa-f\\s]*>')\n_TOK = re.compile(r'((?:[-\\d.]+\\s+)+)(k|rg|g|sc|scn)\\b|\\b(Tj|TJ)\\b|\\b(q|Q)\\b|/([^\\s/]+)\\s+cs\\b')\n\ndef _nums(s):\n    out = []\n    for t in s.split():\n        try:\n            out.append(float(t))\n        except ValueError:\n            pass\n    return out\n\ndef text_ink(page):\n    # -> (k_only, rich_black, rgb_black) counts of dark text drawn on this page\n    try:\n        raw = page.read_contents()\n    except Exception:\n        return (0, 0, 0)\n    if not raw:\n        return (0, 0, 0)\n    s = raw.decode('latin-1', 'replace')\n    s = _HEX.sub(' <> ', _STR.sub(' () ', s))\n\n    fill = ('none', ())\n    stack = []\n    k_only = rich = rgbk = 0\n\n    for m in _TOK.finditer(s):\n        if m.group(2):\n            v = _nums(m.group(1))\n            op = m.group(2)\n            if op == 'k' and len(v) >= 4:\n                fill = ('cmyk', tuple(v[-4:]))\n            elif op == 'rg' and len(v) >= 3:\n                fill = ('rgb', tuple(v[-3:]))\n            elif op == 'g' and len(v) >= 1:\n                fill = ('gray', (v[-1],))\n            elif op in ('sc', 'scn'):\n                if len(v) >= 4:\n                    fill = ('cmyk', tuple(v[-4:]))\n                elif len(v) == 3:\n                    fill = ('rgb', tuple(v))\n                elif len(v) == 1:\n                    fill = ('gray', (v[0],))\n        elif m.group(3):          # text was drawn with whatever fill is current\n            kind, v = fill\n            if kind == 'cmyk' and len(v) == 4:\n                c, mm_, y, k = v\n                if k >= 0.5:\n                    if (c + mm_ + y) > 0.05:\n                        rich += 1\n                    else:\n                        k_only += 1\n            elif kind == 'rgb' and len(v) == 3 and max(v) <= 0.2:\n                rgbk += 1\n            elif kind == 'gray' and len(v) == 1 and v[0] <= 0.2:\n                k_only += 1\n        elif m.group(4) == 'q':\n            stack.append(fill)\n        elif m.group(4) == 'Q':\n            if stack:\n                fill = stack.pop()\n    return (k_only, rich, rgbk)\n\n\nsrc = sys.argv[1]\ndoc = fitz.open(src)\nout = {'ok': True, 'pages': [], 'pdf_version': '', 'encrypted': bool(doc.needs_pass), 'repaired': bool(doc.is_repaired)}\ntry:\n    out['pdf_version'] = doc.pdf_version() if callable(getattr(doc, 'pdf_version', None)) else ''\nexcept Exception:\n    pass\n\nMM = 25.4 / 72.0\n\nfor i in range(doc.page_count):\n    p = doc.load_page(i)\n    r = p.rect\n    rot = p.rotation\n    w, h = r.width, r.height\n    if rot % 180:\n        w, h = h, w\n\n    # trim / bleed: how much paper is there outside the finished size?\n    has_trim = False\n    bleed = 0.0\n    try:\n        tb = p.trimbox\n        mb = p.mediabox\n        if tb and mb and (abs(tb.width - mb.width) > 0.5 or abs(tb.height - mb.height) > 0.5):\n            has_trim = True\n            bleed = min(abs(tb.x0 - mb.x0), abs(mb.x1 - tb.x1),\n                        abs(tb.y0 - mb.y0), abs(mb.y1 - tb.y1)) * MM\n    except Exception:\n        pass\n\n    # how close does anything printable sit to the edge that will be cut?\n    box = None\n    def grow(b):\n        global box\n        if b is None:\n            return\n        b = fitz.Rect(b)\n        if b.is_empty or b.is_infinite:\n            return\n        box = b if box is None else (box | b)\n    try:\n        for blk in p.get_text('blocks'):\n            grow(fitz.Rect(blk[:4]))\n    except Exception:\n        pass\n    try:\n        for d in p.get_drawings():\n            grow(d.get('rect'))\n    except Exception:\n        pass\n    imgs = []\n    try:\n        for info in p.get_image_info(xrefs=True):\n            bb = fitz.Rect(info['bbox'])\n            grow(bb)\n            wpt = max(1.0, bb.width)\n            hpt = max(1.0, bb.height)\n            dpi = min(info['width'] / (wpt / 72.0), info['height'] / (hpt / 72.0))\n            cs = (info.get('cs-name') or info.get('colorspace') or '')\n            if isinstance(cs, int):\n                cs = {1: 'Gray', 3: 'RGB', 4: 'CMYK'}.get(cs, str(cs))\n            imgs.append({'dpi': round(dpi, 1), 'cs': str(cs), 'px': '%dx%d' % (info['width'], info['height'])})\n    except Exception:\n        pass\n\n    edge = 99.0\n    if box is not None:\n        edge = min(box.x0 - r.x0, r.x1 - box.x1, box.y0 - r.y0, r.y1 - box.y1) * MM\n\n    missing = []\n    try:\n        for f in p.get_fonts(full=False):\n            # (xref, ext, type, basefont, name, encoding) — ext 'n/a' means the font is NOT embedded\n            if len(f) > 1 and str(f[1]).lower() in ('n/a', ''):\n                nm = str(f[3]) if len(f) > 3 else '?'\n                if nm not in missing:\n                    missing.append(nm)\n    except Exception:\n        pass\n\n    k_only, rich_black, rgb_black = text_ink(p)\n\n    out['pages'].append({\n        'k_only': k_only,\n        'rich_black': rich_black,\n        'rgb_black': rgb_black,\n        'n': i + 1,\n        'w_mm': round(w * MM, 1),\n        'h_mm': round(h * MM, 1),\n        'rot': rot,\n        'landscape': w > h,\n        'has_trim': has_trim,\n        'bleed_mm': round(bleed, 2),\n        'edge_mm': round(edge, 2),\n        'images': imgs,\n        'fonts_missing': missing,\n        'empty': box is None,\n    })\n\ndoc.close()\nprint(json.dumps(out))\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			(int ExitCode, string StdOut, string StdErr) tuple = Proc.Run(text, $"\"{text2}\" \"{EnginePdf.LongSafe(file)}\"", timeoutMs);
			int item = tuple.ExitCode;
			string item2 = tuple.StdOut;
			string item3 = tuple.StdErr;
			string text3 = (from l in item2.Split('\n')
				select l.Trim()).LastOrDefault((string l) => l.StartsWith('{')) ?? "";
			if (item != 0 || text3.Length == 0)
			{
				Telemetry.Error("pdftool", "preflight: " + ((item3.Length > 140) ? item3.Substring(0, 140) : item3));
				return null;
			}
			return JsonSerializer.Deserialize<Result>(text3);
		}
		catch (Exception ex)
		{
			Telemetry.Error("pdftool", "preflight: " + ex.Message);
			return null;
		}
	}

	private static string ShortCs(string cs)
	{
		if (string.IsNullOrWhiteSpace(cs))
		{
			return "?";
		}
		if (cs.Contains("CMYK", StringComparison.OrdinalIgnoreCase))
		{
			return "CMYK";
		}
		if (cs.Contains("RGB", StringComparison.OrdinalIgnoreCase))
		{
			return "RGB";
		}
		if (cs.Contains("Gray", StringComparison.OrdinalIgnoreCase) || cs.Contains("Grey", StringComparison.OrdinalIgnoreCase))
		{
			return "Gray";
		}
		if (cs.Contains("Indexed", StringComparison.OrdinalIgnoreCase))
		{
			return "Indexed";
		}
		if (cs.Contains("Separation", StringComparison.OrdinalIgnoreCase))
		{
			return "Spot";
		}
		if (cs.Length <= 8)
		{
			return cs;
		}
		return cs.Substring(0, 8);
	}

	private static string Clip(XGraphics g, string text, XFont font, double widthPt)
	{
		if (g.MeasureString(text, font).Width <= widthPt)
		{
			return text;
		}
		for (int num = text.Length - 1; num > 3; num--)
		{
			string text2 = text.Substring(0, num) + "…";
			if (g.MeasureString(text2, font).Width <= widthPt)
			{
				return text2;
			}
		}
		return text;
	}

	private static List<Finding> Judge(Result r, out int stop, out int check)
	{
		List<Finding> list = new List<Finding>();
		int stops = 0;
		int checks = 0;
		if (r.Encrypted)
		{
			Add("stop", "The PDF is password-protected — a RIP may refuse it", "whole file");
		}
		if (r.Repaired)
		{
			Add("check", "The file was damaged and had to be repaired to read it", "whole file");
		}
		List<string> list2 = r.Pages.Select((PageInfo p) => $"{p.WMm:0.#}×{p.HMm:0.#}").Distinct().ToList();
		if (list2.Count > 1)
		{
			Add("check", $"Pages are not all the same size ({list2.Count} different sizes)", string.Join(" · ", list2.Take(4)));
		}
		List<(int N, Img i)> source = (from x in r.Pages.SelectMany((PageInfo p) => p.Images.Select((Img i) => (N: p.N, i: i)))
			where x.i.Dpi > 0.0
			orderby x.i.Dpi
			select x).ToList();
		List<(int, Img)> list3 = source.Where(((int N, Img i) x) => x.i.Dpi < 150.0).ToList();
		List<(int, Img)> list4 = source.Where(((int N, Img i) x) => x.i.Dpi >= 150.0 && x.i.Dpi < 250.0).ToList();
		if (list3.Count > 0)
		{
			Add("stop", $"{list3.Count} image(s) below {150.0:0} dpi — these will print soft", "worst " + list3[0].Item2.Dpi.ToString("0") + " dpi on page " + list3[0].Item1);
		}
		if (list4.Count > 0)
		{
			Add("check", $"{list4.Count} image(s) under {250.0:0} dpi — fine for flex, soft for offset", "e.g. page " + list4[0].Item1);
		}
		List<(int, Img)> list5 = (from x in r.Pages.SelectMany((PageInfo p) => p.Images.Select((Img i) => (N: p.N, i: i)))
			where x.i.Cs.Contains("RGB", StringComparison.OrdinalIgnoreCase)
			select x).ToList();
		if (list5.Count > 0)
		{
			Add("check", $"{list5.Count} image(s) are RGB — convert to CMYK before plate making", "e.g. page " + list5[0].Item1);
		}
		List<PageInfo> list6 = r.Pages.Where((PageInfo p) => !p.Empty && p.EdgeMm < 3.0 && p.BleedMm < 1.0).ToList();
		if (list6.Count > 0)
		{
			Add("stop", $"{list6.Count} page(s) have ink within {3.0:0} mm of the cut with no bleed", "e.g. page " + list6[0].N + " (" + list6[0].EdgeMm.ToString("0.#") + " mm)");
		}
		if (Enumerable.Count(r.Pages, (PageInfo p) => !p.HasTrim) == r.Pages.Count && r.Pages.Count > 0)
		{
			Add("check", "No trim box — the finished size is guessed from the page size", "whole file");
		}
		List<PageInfo> list7 = r.Pages.Where((PageInfo p) => p.RichBlack > 0).ToList();
		if (list7.Count > 0)
		{
			Add("stop", $"{list7.Count} page(s) have BLACK TEXT BUILT FROM ALL FOUR INKS — set it to black (K) only", "e.g. page " + list7[0].N + " (" + list7[0].RichBlack + " place(s))");
		}
		List<PageInfo> list8 = r.Pages.Where((PageInfo p) => p.RgbBlack > 0).ToList();
		if (list8.Count > 0)
		{
			Add("stop", $"{list8.Count} page(s) have RGB black text — the RIP turns it into 4-colour black", "e.g. page " + list8[0].N);
		}
		List<(int, string)> list9 = r.Pages.SelectMany((PageInfo p) => p.FontsMissing.Select((string f) => (N: p.N, f: f))).ToList();
		if (list9.Count > 0)
		{
			Add("stop", $"{list9.Select(((int N, string f) f) => f.f).Distinct().Count()} font(s) are not embedded — text may reflow", string.Join(", ", list9.Select(((int N, string f) f) => f.f).Distinct().Take(3)));
		}
		int num = Enumerable.Count(r.Pages, (PageInfo p) => p.Empty);
		if (num > 0)
		{
			Add("check", $"{num} page(s) are blank", "");
		}
		if (list.Count == 0)
		{
			Add("ok", "No problems found — this file is press-ready", "");
		}
		stop = stops;
		check = checks;
		return list;
		void Add(string level, string what, string where)
		{
			list.Add(new Finding
			{
				Level = level,
				What = what,
				Where = where
			});
			if (level == "stop")
			{
				stops++;
			}
			else if (level == "check")
			{
				checks++;
			}
		}
	}

	public static (bool Ok, string Message, string OutPath) Report(string file)
	{
		Result result = Analyse(file);
		if (result == null)
		{
			return (Ok: false, Message: Path.GetFileName(file) + ": could not be read for preflight.", OutPath: "");
		}
		List<Finding> findings = Judge(result, out var stop, out var check);
		string text;
		try
		{
			(string Pre, string Suf) tuple = CtxOps.Fixes();
			string item = tuple.Pre;
			string item2 = tuple.Suf;
			text = Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + "_preflight" + item2 + ".pdf");
			int num = 2;
			while (File.Exists(text) && num < 100)
			{
				text = Path.Combine(Path.GetDirectoryName(file), item + Path.GetFileNameWithoutExtension(file) + $"_preflight({num})" + item2 + ".pdf");
				num++;
			}
			Draw(file, result, findings, stop, check, text);
		}
		catch (Exception ex)
		{
			return (Ok: false, Message: ex.Message, OutPath: "");
		}
		string value;
		if (stop > 0)
		{
			value = $"{stop} problem(s) to fix";
		}
		else
		{
			value = ((check > 0) ? $"{check} thing(s) to check" : "press-ready");
		}
		return (Ok: true, Message: $"{result.Pages.Count} pages checked — {value}", OutPath: text);
	}

	private static void Draw(string src, Result r, List<Finding> findings, int stop, int check, string outPath)
	{
		PdfDocument doc = new PdfDocument();
		double W = XUnit.FromMillimeter(210.0).Point;
		double H = XUnit.FromMillimeter(297.0).Point;
		double M = XUnit.FromMillimeter(14.0).Point;
		XFont font = new XFont("Arial", 20.0, XFontStyleEx.Bold);
		XFont font2 = new XFont("Arial", 11.0, XFontStyleEx.Bold);
		XFont xFont = new XFont("Arial", 8.5, XFontStyleEx.Regular);
		XFont f = new XFont("Arial", 8.5, XFontStyleEx.Bold);
		XFont small = new XFont("Arial", 7.5, XFontStyleEx.Regular);
		PdfPage page = null;
		XGraphics g = null;
		double y = 0.0;
		int sheet = 0;
		double c1 = 0.0;
		double w1 = 30.0;
		double c2 = 32.0;
		double w2 = 86.0;
		double c3 = 120.0;
		double w3 = 60.0;
		double c4 = 182.0;
		double w4 = 96.0;
		double c5 = 280.0;
		double w5 = W - 2.0 * M - 280.0;
		NewPage();
		g.DrawString("Preflight report", font, new XSolidBrush(Ink), new XRect(M, y, W - 2.0 * M, 26.0), XStringFormats.TopLeft);
		y += 26.0;
		long num = 0L;
		try
		{
			num = new FileInfo(src).Length;
		}
		catch
		{
		}
		string value;
		if (num > 1073741824)
		{
			value = ((double)num / 1073741824.0).ToString("0.0") + " GB";
		}
		else
		{
			value = ((num > 1048576) ? (((double)num / 1048576.0).ToString("0.0") + " MB") : (Math.Max(1L, num / 1024) + " KB"));
		}
		g.DrawString($"{Path.GetFileName(src)}  ·  {r.Pages.Count} pages  ·  {value}  ·  checked {DateTime.Now:dd-MM-yyyy HH:mm}", xFont, new XSolidBrush(Muted), new XRect(M, y, W - 2.0 * M, 14.0), XStringFormats.TopLeft);
		y += 20.0;
		XColor color;
		if (stop > 0)
		{
			color = Stop;
		}
		else
		{
			color = ((check > 0) ? Check : Good);
		}
		string text;
		if (stop > 0)
		{
			text = $"{stop} problem(s) to fix before printing";
		}
		else
		{
			text = ((check > 0) ? $"{check} thing(s) worth checking" : "Press-ready — nothing to fix");
		}
		g.DrawRectangle(new XSolidBrush(XColor.FromArgb(28, color.R, color.G, color.B)), M, y, W - 2.0 * M, 26.0);
		g.DrawString(text, font2, new XSolidBrush(color), new XRect(M + 10.0, y + 7.0, W - 2.0 * M - 20.0, 14.0), XStringFormats.TopLeft);
		y += 36.0;
		g.DrawString("What the check found", font2, new XSolidBrush(Ink), new XRect(M, y, W - 2.0 * M, 14.0), XStringFormats.TopLeft);
		y += 18.0;
		foreach (Finding finding in findings)
		{
			XColor color2;
			if (finding.Level == "stop")
			{
				color2 = Stop;
			}
			else
			{
				color2 = ((finding.Level == "check") ? Check : Good);
			}
			g.DrawEllipse(new XSolidBrush(color2), M + 1.0, y + 3.0, 5.0, 5.0);
			g.DrawString(finding.What, xFont, new XSolidBrush(Ink), new XRect(M + 12.0, y, W - 2.0 * M - 130.0, 12.0), XStringFormats.TopLeft);
			if (finding.Where.Length > 0)
			{
				g.DrawString(finding.Where, small, new XSolidBrush(Muted), new XRect(W - M - 150.0, y + 1.0, 150.0, 12.0), XStringFormats.TopRight);
			}
			y += 14.0;
			if (y > H - M - 60.0)
			{
				NewPage();
			}
		}
		y += 10.0;
		if (y > H - M - 80.0)
		{
			NewPage();
		}
		g.DrawString("Page by page", font2, new XSolidBrush(Ink), new XRect(M, y, W - 2.0 * M, 14.0), XStringFormats.TopLeft);
		y += 18.0;
		Row("Page", "Size (mm)", "Facing", "Lowest image", "Notes", Muted, f);
		g.DrawLine(new XPen(XColor.FromArgb(Line.R, Line.G, Line.B), 0.6), M, y - 1.0, W - M, y - 1.0);
		y += 2.0;
		foreach (PageInfo page2 in r.Pages)
		{
			if (y > H - M - 24.0)
			{
				NewPage();
				Row("Page", "Size (mm)", "Facing", "Lowest image", "Notes", Muted, f);
				g.DrawLine(new XPen(XColor.FromArgb(Line.R, Line.G, Line.B), 0.6), M, y - 1.0, W - M, y - 1.0);
				y += 2.0;
			}
			List<string> list = new List<string>();
			XColor colour = Ink;
			double num2 = ((page2.Images.Count > 0) ? page2.Images.Min((Img i) => i.Dpi) : 0.0);
			string d = ((page2.Images.Count == 0) ? "—" : $"{num2:0} dpi · {string.Join("/", page2.Images.Select((Img i) => ShortCs(i.Cs)).Distinct().Take(2))}");
			if (num2 > 0.0 && num2 < 150.0)
			{
				list.Add("low-res image");
				colour = Stop;
			}
			else if (num2 > 0.0 && num2 < 250.0)
			{
				list.Add("soft image");
				if (colour.Equals(Ink))
				{
					colour = Check;
				}
			}
			if (page2.Images.Any((Img i) => i.Cs.Contains("RGB", StringComparison.OrdinalIgnoreCase)))
			{
				list.Add("RGB");
				if (colour.Equals(Ink))
				{
					colour = Check;
				}
			}
			if (page2.Empty)
			{
				list.Add("blank");
			}
			else if (page2.EdgeMm < 3.0 && page2.BleedMm < 1.0)
			{
				list.Add($"ink {page2.EdgeMm:0.#} mm from cut");
				colour = Stop;
			}
			else if (page2.BleedMm >= 1.0)
			{
				list.Add($"bleed {page2.BleedMm:0.#} mm");
			}
			if (page2.RichBlack > 0)
			{
				list.Add("4-colour black text");
				colour = Stop;
			}
			if (page2.RgbBlack > 0)
			{
				list.Add("RGB black text");
				colour = Stop;
			}
			if (page2.FontsMissing.Count > 0)
			{
				list.Add("font not embedded");
				colour = Stop;
			}
			if (page2.Rot != 0)
			{
				list.Add($"rotated {page2.Rot}°");
			}
			Row(page2.N.ToString(), $"{page2.WMm:0.#} × {page2.HMm:0.#}", page2.Landscape ? "Landscape" : "Portrait", d, (list.Count == 0) ? "ok" : string.Join(", ", list), colour, xFont);
		}
		g.Dispose();
		doc.Save(outPath);
		doc.Dispose();
		Watermark.ApplyPdfIfDemo(outPath);
		void NewPage()
		{
			g?.Dispose();
			page = doc.AddPage();
			page.Width = XUnit.FromPoint(W);
			page.Height = XUnit.FromPoint(H);
			g = XGraphics.FromPdfPage(page);
			sheet++;
			y = M;
			g.DrawString("PrintJi · Preflight report", small, new XSolidBrush(Muted), new XRect(M, H - M + 4.0, W - 2.0 * M, 12.0), XStringFormats.TopLeft);
			g.DrawString("Page " + sheet, small, new XSolidBrush(Muted), new XRect(M, H - M + 4.0, W - 2.0 * M, 12.0), XStringFormats.TopRight);
		}
		void Row(string a, string b, string text2, string text3, string e, XColor color3, XFont font3)
		{
			XSolidBrush brush = new XSolidBrush(color3);
			g.DrawString(Clip(g, a, font3, w1), font3, brush, new XRect(M + c1, y, w1, 12.0), XStringFormats.TopLeft);
			g.DrawString(Clip(g, b, font3, w2), font3, brush, new XRect(M + c2, y, w2, 12.0), XStringFormats.TopLeft);
			g.DrawString(Clip(g, text2, font3, w3), font3, brush, new XRect(M + c3, y, w3, 12.0), XStringFormats.TopLeft);
			g.DrawString(Clip(g, text3, font3, w4), font3, brush, new XRect(M + c4, y, w4, 12.0), XStringFormats.TopLeft);
			g.DrawString(Clip(g, e, font3, w5), font3, brush, new XRect(M + c5, y, w5, 12.0), XStringFormats.TopLeft);
			y += 12.5;
		}
	}
}
