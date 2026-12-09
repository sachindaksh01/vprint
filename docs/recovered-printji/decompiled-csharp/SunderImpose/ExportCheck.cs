using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;

namespace SunderImpose;

public static class ExportCheck
{
	private readonly record struct M(double A, double B, double C, double D, double E, double F)
	{
		public static readonly M I = new M(1.0, 0.0, 0.0, 1.0, 0.0, 0.0);

		public M Times(M o)
		{
			return new M(A * o.A + B * o.C, A * o.B + B * o.D, C * o.A + D * o.C, C * o.B + D * o.D, E * o.A + F * o.C + o.E, E * o.B + F * o.D + o.F);
		}
	}

	public static ExportCheckSettings Current()
	{
		try
		{
			return AppSettingsStore.Load().ExportChecks ?? new ExportCheckSettings();
		}
		catch
		{
			return new ExportCheckSettings();
		}
	}

	private static string N(double v)
	{
		return v.ToString("0.#", CultureInfo.InvariantCulture);
	}

	private static string Size(double wMm, double hMm)
	{
		return N(wMm) + " × " + N(hMm) + " mm";
	}

	private static string Pages(IEnumerable<int> nos)
	{
		List<int> list = nos.ToList();
		return ((list.Count == 1) ? "page " : "pages ") + string.Join(", ", list.Take(4)) + ((list.Count > 4) ? " …" : "");
	}

	public static List<CheckFinding> Run(XPdfForm form, ImpositionSettings s, ExportCheckSettings c, string? original)
	{
		List<CheckFinding> list = new List<CheckFinding>();
		int num = Math.Min(form.PageCount, 3000);
		List<(double, double)> list2 = new List<(double, double)>(num);
		for (int i = 1; i <= num; i++)
		{
			form.PageNumber = i;
			list2.Add((Math.Round(Src.W(form) / 2.834645669291339 * 2.0) / 2.0, Math.Round(Src.H(form) / 2.834645669291339 * 2.0) / 2.0));
		}
		if (list2.Count == 0)
		{
			return list;
		}
		List<IGrouping<(double W, double H), ((double W, double H) z, int no)>> groups;
		if (c.Sizes)
		{
			groups = (from t in list2.Select(((double W, double H) z, int num4) => (z: z, no: num4 + 1))
				group t by t.z into g
				orderby g.Count() descending
				select g).ToList();
			if (groups.Count > 1)
			{
				list.Add(new CheckFinding("sizes", Problem: true, "Pages are " + groups.Count + " sizes: " + string.Join(", ", groups.Take(3).Select(Part)) + ((groups.Count > 3) ? " and more" : "") + "."));
			}
			else
			{
				list.Add(new CheckFinding("sizes", Problem: false, "Every page is " + Size(list2[0].Item1, list2[0].Item2) + "."));
			}
		}
		LayoutMode layoutMode = s.LayoutMode;
		bool flag = (uint)layoutMode <= 2u;
		bool flag2 = flag && !s.ResizeEnabled && s.ScaleMode != ScaleMode.FitToCell;
		if (c.Slot & flag2)
		{
			(double W, double H) slot = list2[0];
			List<((double, double), int)> list3 = (from t in list2.Select(((double W, double H) z, int num4) => (z: z, no: num4 + 1))
				where t.z.W > slot.W + 0.5 || t.z.H > slot.H + 0.5
				select t).ToList();
			if (list3.Count == 1)
			{
				((double, double), int) tuple = list3[0];
				double v = Math.Max(tuple.Item1.Item1 - slot.W, tuple.Item1.Item2 - slot.H) / 2.0;
				list.Add(new CheckFinding("slot", Problem: true, $"Page {tuple.Item2} is {Size(tuple.Item1.Item1, tuple.Item1.Item2)} in a {Size(slot.W, slot.H)} slot: it reaches {N(v)} mm into its neighbours."));
			}
			else if (list3.Count > 1)
			{
				list.Add(new CheckFinding("slot", Problem: true, $"{list3.Count} pages are bigger than their {Size(slot.W, slot.H)} slot ({Pages(list3.Select((((double W, double H) z, int no) t) => t.no))}): their edges reach into the neighbours."));
			}
			else
			{
				list.Add(new CheckFinding("slot", Problem: false, "Every page fits its slot."));
			}
		}
		if (c.OffSheet && s.LayoutMode != LayoutMode.GangUp)
		{
			(double OverWmm, double OverHmm, string? Error) tuple2 = ImpositionEngine.BlockOver(form, s);
			double item = tuple2.OverWmm;
			double item2 = tuple2.OverHmm;
			string item3 = tuple2.Error;
			string text = null;
			try
			{
				text = ImpositionEngine.BookletFitWarning(form, s);
			}
			catch
			{
			}
			if (text != null)
			{
				list.Add(new CheckFinding("off", Problem: true, text.TrimStart(new char[2] { '⚠', ' ' })));
			}
			else if (item3 != null)
			{
				list.Add(new CheckFinding("off", Problem: true, item3));
			}
			else if (item > 0.5 || item2 > 0.5)
			{
				list.Add(new CheckFinding("off", Problem: true, "The layout is " + ((item > 0.5) ? (N(item) + " mm too wide") : "") + ((item > 0.5 && item2 > 0.5) ? " and " : "") + ((item2 > 0.5) ? (N(item2) + " mm too tall") : "") + " for the sheet: it runs off the edge."));
			}
			else
			{
				list.Add(new CheckFinding("off", Problem: false, "Everything sits on the sheet."));
			}
		}
		if (c.Pictures)
		{
			List<SheetMark> markList = s.MarkList;
			if (markList != null && markList.Count > 0)
			{
				List<SheetMark> list4 = markList.Where((SheetMark m) => m.On && m.Kind == "pic" && (string.IsNullOrWhiteSpace(m.File) || !File.Exists(m.File))).ToList();
				if (list4.Count > 0)
				{
					list.Add(new CheckFinding("pictures", Problem: true, "The picture mark " + string.Join(", ", list4.Select((SheetMark m) => "“" + (string.IsNullOrWhiteSpace(m.Name) ? "Picture" : m.Name) + "”")) + ((list4.Count == 1) ? " has no file — it will not print." : " have no file — they will not print.")));
				}
				else if (markList.Any((SheetMark m) => m.On && m.Kind == "pic"))
				{
					list.Add(new CheckFinding("pictures", Problem: false, "The picture marks were found."));
				}
			}
		}
		if (original != null && File.Exists(original) && !EnginePdf.IsHuge(original) && (c.Forms || c.Rgb || c.LowDpi))
		{
			try
			{
				using PdfDocument pdfDocument = PdfReader.Open(original, PdfDocumentOpenMode.Import);
				if (c.Forms)
				{
					int num2 = 0;
					foreach (PdfPage item8 in pdfDocument.Pages.Cast<PdfPage>().Take(3000))
					{
						PdfArray array = item8.Elements.GetArray("/Annots");
						if (array == null)
						{
							continue;
						}
						foreach (PdfItem element in array.Elements)
						{
							switch (((element is PdfReference pdfReference) ? (pdfReference.Value as PdfDictionary) : (element as PdfDictionary))?.Elements.GetName("/Subtype") ?? "")
							{
							case "/Link":
							case "/Popup":
							case "/PrinterMark":
							case "/TrapNet":
								flag = true;
								break;
							default:
								flag = false;
								break;
							}
							if (!flag)
							{
								num2++;
							}
						}
					}
					int val = 0;
					try
					{
						val = (pdfDocument.Internals.Catalog.Elements.GetDictionary("/AcroForm")?.Elements.GetArray("/Fields")?.Elements.Count).GetValueOrDefault();
					}
					catch
					{
					}
					int num3 = Math.Max(num2, val);
					list.Add((num3 > 0) ? new CheckFinding("forms", Problem: true, $"The PDF has {num3} comment{((num3 == 1) ? "" : "s")} or form field{((num3 == 1) ? "" : "s")} — they are not printed on the sheets.") : new CheckFinding("forms", Problem: false, "No comments or form fields."));
				}
				if (c.Rgb || c.LowDpi)
				{
					(int Rgb, int Low, double Lowest, int Looked) tuple3 = Pictures(pdfDocument, Math.Max(50, c.MinDpi));
					int item4 = tuple3.Rgb;
					int item5 = tuple3.Low;
					double item6 = tuple3.Lowest;
					int item7 = tuple3.Looked;
					string text2 = ((item7 < pdfDocument.PageCount) ? $" (in the first {item7} pages)" : "");
					if (c.Rgb)
					{
						list.Add((item4 > 0) ? new CheckFinding("rgb", Problem: true, $"{item4} picture{((item4 == 1) ? " is" : "s are")} RGB{text2} — Press Check turns them into CMYK.") : new CheckFinding("rgb", Problem: false, "No RGB pictures" + text2 + "."));
					}
					if (c.LowDpi)
					{
						list.Add((item5 > 0) ? new CheckFinding("dpi", Problem: true, $"{item5} picture{((item5 == 1) ? " is" : "s are")} under {Math.Max(50, c.MinDpi)} dpi{text2} (the lowest {N(item6)} dpi) — it may print soft.") : new CheckFinding("dpi", Problem: false, $"Every picture is {Math.Max(50, c.MinDpi)} dpi or more{text2}."));
					}
				}
			}
			catch
			{
			}
		}
		return list;
		string Part(IGrouping<(double W, double H), ((double W, double H) z, int no)> g)
		{
			return g.Count() + " × " + Size(g.Key.W, g.Key.H) + ((g.Count() <= 3 && g != groups[0]) ? (" (" + Pages(g.Select((((double W, double H) z, int no) t) => t.no)) + ")") : "");
		}
	}

	private static double Num(CObject o)
	{
		if (!(o is CInteger cInteger))
		{
			if (!(o is CReal { Value: var value }))
			{
				return 0.0;
			}
			return value;
		}
		return cInteger.Value;
	}

	private static (int Rgb, int Low, double Lowest, int Looked) Pictures(PdfDocument doc, int minDpi)
	{
		int rgb = 0;
		int low = 0;
		double lowest = double.MaxValue;
		HashSet<PdfObject> seenRgb = new HashSet<PdfObject>();
		int num = Math.Min(doc.PageCount, 200);
		for (int i = 0; i < num; i++)
		{
			PdfPage pdfPage = doc.Pages[i];
			try
			{
				Walk(ContentReader.ReadContent(pdfPage), pdfPage.Resources, M.I, 0);
			}
			catch
			{
			}
		}
		return (Rgb: rgb, Low: low, Lowest: (low > 0) ? lowest : 0.0, Looked: num);
		void Walk(CSequence seq, PdfDictionary? res, M ctm, int depth)
		{
			Stack<M> stack = new Stack<M>();
			PdfDictionary pdfDictionary = res?.Elements.GetDictionary("/XObject");
			foreach (CObject item in Flatten(seq))
			{
				if (item is COperator cOperator)
				{
					PdfDictionary dictionary;
					M m;
					M m2;
					switch (cOperator.Name)
					{
					case "q":
						stack.Push(ctm);
						break;
					case "Q":
						if (stack.Count > 0)
						{
							ctm = stack.Pop();
						}
						break;
					case "cm":
						if (cOperator.Operands.Count == 6)
						{
							ctm = new M(Num(cOperator.Operands[0]), Num(cOperator.Operands[1]), Num(cOperator.Operands[2]), Num(cOperator.Operands[3]), Num(cOperator.Operands[4]), Num(cOperator.Operands[5])).Times(ctm);
						}
						break;
					case "Do":
						{
							if (cOperator.Operands.Count != 1 || !(cOperator.Operands[0] is CName cName) || pdfDictionary == null)
							{
								break;
							}
							dictionary = pdfDictionary.Elements.GetDictionary(cName.Name);
							if (dictionary == null)
							{
								break;
							}
							string name = dictionary.Elements.GetName("/Subtype");
							if (name == "/Image")
							{
								if (IsRgb(dictionary) && seenRgb.Add(dictionary))
								{
									rgb++;
								}
								double num2 = dictionary.Elements.GetInteger("/Width");
								double num3 = dictionary.Elements.GetInteger("/Height");
								double num4 = Math.Sqrt(ctm.A * ctm.A + ctm.B * ctm.B);
								double num5 = Math.Sqrt(ctm.C * ctm.C + ctm.D * ctm.D);
								if (num2 > 1.0 && num3 > 1.0 && num4 > 14.0 && num5 > 14.0)
								{
									double num6 = Math.Min(num2 / (num4 / 72.0), num3 / (num5 / 72.0));
									if (num6 < (double)minDpi)
									{
										low++;
										lowest = Math.Min(lowest, num6);
									}
								}
								break;
							}
							if (!(name == "/Form") || depth >= 3 || dictionary.Stream == null)
							{
								break;
							}
							PdfArray array = dictionary.Elements.GetArray("/Matrix");
							if (array != null)
							{
								PdfArray.ArrayElements elements = array.Elements;
								if (elements != null && elements.Count == 6)
								{
									m = new M(array.Elements.GetReal(0), array.Elements.GetReal(1), array.Elements.GetReal(2), array.Elements.GetReal(3), array.Elements.GetReal(4), array.Elements.GetReal(5));
									goto IL_0399;
								}
							}
							m = M.I;
							goto IL_0399;
						}
						IL_0399:
						m2 = m;
						try
						{
							Walk(ContentReader.ReadContent(dictionary.Stream.UnfilteredValue), dictionary.Elements.GetDictionary("/Resources") ?? res, m2.Times(ctm), depth + 1);
						}
						catch
						{
						}
						break;
					}
				}
			}
		}
	}

	private static IEnumerable<CObject> Flatten(CSequence seq)
	{
		foreach (CObject item in seq)
		{
			if (item is CSequence seq2)
			{
				foreach (CObject item2 in Flatten(seq2))
				{
					yield return item2;
				}
			}
			else
			{
				yield return item;
			}
		}
	}

	private static bool IsRgb(PdfDictionary img)
	{
		PdfItem pdfItem = img.Elements["/ColorSpace"];
		if (pdfItem is PdfReference pdfReference)
		{
			pdfItem = pdfReference.Value;
		}
		if (pdfItem is PdfName pdfName)
		{
			string value = pdfName.Value;
			if (value == "/DeviceRGB" || value == "/CalRGB")
			{
				return true;
			}
			return false;
		}
		if (pdfItem is PdfArray pdfArray && pdfArray.Elements.Count > 0)
		{
			string name = pdfArray.Elements.GetName(0);
			if (name == "/CalRGB")
			{
				return true;
			}
			if (name == "/ICCBased" && pdfArray.Elements.Count > 1)
			{
				PdfDictionary obj = ((pdfArray.Elements[1] is PdfReference pdfReference2) ? (pdfReference2.Value as PdfDictionary) : (pdfArray.Elements[1] as PdfDictionary));
				if (obj == null)
				{
					return false;
				}
				return obj.Elements.GetInteger("/N") == 3;
			}
			if (name == "/Indexed" && pdfArray.Elements.Count > 1)
			{
				if (((pdfArray.Elements[1] is PdfReference pdfReference3) ? pdfReference3.Value : pdfArray.Elements[1]) is PdfName pdfName2)
				{
					return pdfName2.Value == "/DeviceRGB";
				}
				return false;
			}
		}
		return false;
	}
}
