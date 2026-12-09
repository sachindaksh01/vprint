using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using PDFtoImage;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;
using SunderImpose.Estimate;
using SunderLicensing;
using Wpf.Ui.Controls;

namespace SunderImpose;

public partial class MainWindow : FluentWindow, IComponentConnector
{
	private readonly record struct PeTextLine(double X, double Y, double W, double H, double Size, string Text, string Color);

	private readonly record struct PeRect(double X, double Y, double W, double H);

	private sealed class PlateRow
	{
		public PlateDesign Design;

		public NumericBox W;

		public NumericBox H;

		public NumericBox Qty;

		public NumericBox BleedBox;

		public System.Windows.Controls.CheckBox HasBleed;

		public System.Windows.Controls.CheckBox Mirror;

		public System.Windows.Controls.ComboBox Turn;

		public System.Windows.Controls.TextBlock BackText;

		public DockPanel BackRow;

		public Border Root;
	}

	private sealed class ShrinkItem
	{
		public string Path = "";

		public long Bytes;

		public int Pages;

		public string Status = "";

		public string? OutPath;

		public System.Windows.Controls.TextBlock? StatusText;
	}

	private sealed class VdpGrip
	{
		public VdpRow Row;

		public string Id = "";
	}

	private sealed class VdpRow
	{
		public bool Back;

		public string Kind = "text";

		public NumericBox X;

		public NumericBox Y;

		public NumericBox W;

		public NumericBox H;

		public System.Windows.Controls.TextBox Content;

		public NumericBox? Size;

		public System.Windows.Controls.TextBox? Color;

		public System.Windows.Controls.CheckBox? Bold;

		public System.Windows.Controls.CheckBox? Italic;

		public System.Windows.Controls.CheckBox? Underline;

		public string AlignVal = "left";

		public string VAlignVal = "middle";

		public string FitVal = "";

		public int RotateVal;

		public string LevelVal = "M";

		public string ShapeVal = "rect";

		public Action<string>? SetAlign;

		public Action<string>? SetVAlign;

		public Action<string>? SetFit;

		public Action<string>? SetLevel;

		public Action<string>? SetShape;

		public Action<string>? SetSymbology;

		public Action<int>? SetRotate;

		public Action<bool>? SetLocked;

		public bool Locked;

		public bool ManualSize;

		public System.Windows.Controls.TextBox? Symbology;

		public System.Windows.Controls.ComboBox? Font;

		public System.Windows.Controls.TextBlock? PhotoDirLabel;

		public Border Root;

		public FrameworkElement Body;

		public bool IsText
		{
			get
			{
				string kind = Kind;
				if (kind == "text" || kind == "number")
				{
					return true;
				}
				return false;
			}
		}

		public string? FontFamily
		{
			get
			{
				System.Windows.Controls.ComboBox font = Font;
				if (font == null || font.SelectedIndex <= 0 || !(Font.SelectedItem is string result))
				{
					return null;
				}
				return result;
			}
		}

		public VdpField Build()
		{
			VdpField vdpField = new VdpField
			{
				Kind = Kind,
				X = X.Value,
				Y = Y.Value,
				W = W.Value,
				H = H.Value
			};
			string text = (Content.Text ?? "").Replace('\n', ' ').Replace("\r", "").Trim();
			if (text.Length > 28)
			{
				text = text.Substring(0, 27) + "…";
			}
			vdpField.Name = VdpKindLabel(Kind) + " “" + text + "”";
			if (IsText)
			{
				vdpField.Text = Content.Text;
				vdpField.Size = Size?.Value;
				string fontFamily = FontFamily;
				if (fontFamily != null)
				{
					(string, string)? tuple = VdpFace(fontFamily, Bold?.IsChecked.GetValueOrDefault() ?? false, Italic?.IsChecked.GetValueOrDefault() ?? false);
					if (tuple.HasValue)
					{
						(vdpField.Font, _) = tuple.GetValueOrDefault();
					}
				}
				System.Windows.Controls.CheckBox? bold = Bold;
				if (bold != null && bold.IsChecked == true)
				{
					vdpField.Bold = true;
				}
				System.Windows.Controls.CheckBox? italic = Italic;
				if (italic != null && italic.IsChecked == true)
				{
					vdpField.Italic = true;
				}
				System.Windows.Controls.CheckBox? underline = Underline;
				if (underline != null && underline.IsChecked == true)
				{
					vdpField.Underline = true;
				}
				if (AlignVal != "left")
				{
					vdpField.Align = AlignVal;
				}
				vdpField.Valign = VAlignVal;
				VdpField vdpField2 = vdpField;
				string fitVal = FitVal;
				bool flag = ((fitVal == "wrap" || fitVal == "none") ? true : false);
				vdpField2.Fit = (flag ? FitVal : "shrink");
				if (RotateVal != 0)
				{
					vdpField.Rotate = RotateVal;
				}
				if (!string.IsNullOrWhiteSpace(Color?.Text))
				{
					vdpField.Color = Color.Text.Trim();
				}
			}
			else if (Kind == "qr")
			{
				vdpField.Data = Content.Text;
				if (LevelVal != "M")
				{
					vdpField.Level = LevelVal;
				}
			}
			else if (Kind == "barcode")
			{
				vdpField.Data = Content.Text;
				vdpField.Symbology = (string.IsNullOrWhiteSpace(Symbology?.Text) ? "code128" : Symbology.Text.Trim());
			}
			else if (Kind == "image")
			{
				vdpField.Src = Content.Text;
				string fitVal = FitVal;
				if ((fitVal == "cover" || fitVal == "stretch") ? true : false)
				{
					vdpField.Fit = FitVal;
				}
				if (FitVal == "stretch")
				{
					vdpField.KeepProportion = false;
				}
				if (ShapeVal != "rect")
				{
					vdpField.Shape = ShapeVal;
				}
			}
			return vdpField;
		}
	}

	private sealed class VdpSelfTestProgress : IProgress<(int Done, int Total)>
	{
		private readonly Action<(int Done, int Total)> _on;

		public VdpSelfTestProgress(Action<(int Done, int Total)> on)
		{
			_on = on;
		}

		public void Report((int Done, int Total) value)
		{
			_on(value);
		}
	}

	private sealed class GangRow
	{
		public GangDesign Design;

		public NumericBox W;

		public NumericBox H;

		public NumericBox Qty;

		public Border Root;
	}

	private sealed record AfItem(string Path, int Page, string Label);

	private sealed record AfExtras(bool Deskew, bool Perspective, bool Dust, double Descreen, bool Cutout, string CutoutBg, double InkLimit, bool RichBlack, bool SkinGuard);

	private bool _bfMode;

	private readonly List<BorderFit.Item> _bfItems = new List<BorderFit.Item>();

	private readonly List<BorderFillSettings?> _bfOwn = new List<BorderFillSettings>();

	private BorderFitSettings _bfGlobal = new BorderFitSettings();

	private int _bfSelected = -1;

	private bool _bfScopeThis;

	private bool _bfSuppress;

	private int _bfPreviewSeq;

	private string? _bfPrevPng;

	private DispatcherTimer? _bfTimer;

	private int _bfPick;

	private BorderFit.Plan? _bfPlan;

	private BorderFit.EdgePalette? _bfPalette;

	private int _bfPaletteFor = -1;

	private bool _bfBusy;

	private static readonly SolidColorBrush BfInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 118, 110));

	private bool _estMode;

	private RateCard _estRates = new RateCard();

	private int _estSheetIndex;

	private List<QuoteLine> _estLines = new List<QuoteLine>();

	private readonly Dictionary<string, (double? Qty, double? Rate)> _estEdits = new Dictionary<string, (double?, double?)>();

	private readonly List<QuoteLine> _estExtra = new List<QuoteLine>();

	private readonly HashSet<string> _estRemoved = new HashSet<string>();

	private bool _estSuppress;

	private bool _estFrozen;

	private string _estLoadedQuoteId = "";

	private static readonly SolidColorBrush EstInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(29, 29, 31));

	private static readonly SolidColorBrush EstGrey = new SolidColorBrush(System.Windows.Media.Color.FromRgb(142, 142, 147));

	private static readonly SolidColorBrush EstAccent = new SolidColorBrush(System.Windows.Media.Color.FromRgb(194, 65, 12));

	private static readonly SolidColorBrush EstCardEdge = new SolidColorBrush(System.Windows.Media.Color.FromRgb(228, 231, 236));

	private static readonly string[] EstSections = new string[4] { "Cover Page", "Inner Pages", "Printing & Board", "Binding & Finishing" };

	private bool _ezMode = true;

	private int _ezStep;

	private int _ezProduct;

	private int _ezSize;

	private double _ezW = 210.0;

	private double _ezH = 297.0;

	private int _ezPages = 16;

	private int _ezCopies = 1000;

	private int _ezPaper = 1;

	private int _ezCover = 1;

	private bool _ezShine = true;

	private int _ezBind;

	private double _ezBoxW = 250.0;

	private double _ezBoxH = 180.0;

	private int _ezBoard = 1;

	private readonly Dictionary<string, bool> _ezBoxPh = new Dictionary<string, bool>
	{
		["print"] = true,
		["lam"] = true,
		["diemake"] = true,
		["diecut"] = true,
		["paste"] = true,
		["uv"] = false,
		["emboss"] = false,
		["leaf"] = false
	};

	private static readonly SolidColorBrush EzInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(29, 29, 31));

	private static readonly SolidColorBrush EzGrey = new SolidColorBrush(System.Windows.Media.Color.FromRgb(142, 142, 147));

	private static readonly SolidColorBrush EzAccent = new SolidColorBrush(System.Windows.Media.Color.FromRgb(194, 65, 12));

	private static readonly SolidColorBrush EzEdge = new SolidColorBrush(System.Windows.Media.Color.FromRgb(228, 231, 236));

	private static readonly string ThumbDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sunder Impose", "thumbs");

	private static readonly Dictionary<string, (BitmapSource Bmp, int Pages)> _homeThumbs = new Dictionary<string, (BitmapSource, int)>();

	private int _homeGen;

	private List<RecentProbe.Entry> _homeShown = new List<RecentProbe.Entry>();

	private bool _homeShownOn;

	private string _homeDropText = "Drop a PDF here";

	private int _placement;

	private int _blockTurn;

	private int _bkUp = 2;

	private bool _bkPerfect;

	private int _bkPrintAs;

	private int _creepMode;

	private bool _gapYLinked = true;

	private static readonly string[] Flows = new string[6] { "DRW", "DWR", "RDW", "RWD", "WDR", "WRD" };

	private List<SheetMark> _marks = LoadDefaultMarks();

	private static int _openFails;

	private List<PageStep> _steps = new List<PageStep>();

	private PageStep? _stepOpen;

	private string? _stepsPath;

	private int _rawPageCount;

	private int _stepsGen;

	private CancellationTokenSource? _stepsCts;

	private Task? _stepsTask;

	private DispatcherTimer? _stepsTimer;

	private string _stepsError = "";

	private readonly Dictionary<PageStep, (System.Windows.Controls.TextBlock Title, System.Windows.Controls.TextBlock Sub, FrameworkElement Text)> _stepRows = new Dictionary<PageStep, (System.Windows.Controls.TextBlock, System.Windows.Controls.TextBlock, FrameworkElement)>();

	private bool _peMode;

	private string? _pePath;

	private int _pePageCount;

	private int _pePage;

	private double _pePageWpt;

	private double _pePageHpt;

	private readonly List<PdfEditObj> _peObjs = new List<PdfEditObj>();

	private PdfEditObj? _peSel;

	private string _peTool = "select";

	private bool _peDragging;

	private bool _peResizing;

	private bool _peSuppressProps;

	private Point _peDragStart;

	private readonly Dictionary<int, List<PeTextLine>> _peTextMap = new Dictionary<int, List<PeTextLine>>();

	private readonly Dictionary<int, List<PeRect>> _peImgMap = new Dictionary<int, List<PeRect>>();

	private int _peMapToken;

	private bool _peMapLoading;

	private double _peObjStartX;

	private double _peObjStartY;

	private double _peObjStartW;

	private double _peObjStartH;

	private bool _pdfMode;

	private readonly List<PdfToolkit.SrcFile> _pdfFiles = new List<PdfToolkit.SrcFile>();

	private List<PdfToolkit.Pick>? _pdfPlan;

	private bool _plMode;

	private bool _plAuto;

	private bool _plGripLong = true;

	private bool _plShowBack;

	private PlateScheme _plScheme = PlateScheme.Sheetwise;

	private readonly List<PlateRow> _plRows = new List<PlateRow>();

	private List<PlateDesign> _plDesigns = new List<PlateDesign>();

	private PlateResult? _plResult;

	private string _plLastExport = "";

	private static readonly (string Key, double W, double H)[] PlatePapers = new (string, double, double)[11]
	{
		("max", 0.0, 0.0),
		("18x23", 457.2, 584.2),
		("18x25", 457.2, 635.0),
		("19x25", 482.6, 635.0),
		("19x26", 482.6, 660.4),
		("20x30", 508.0, 762.0),
		("23x36", 584.2, 914.4),
		("25x36", 635.0, 914.4),
		("A3", 297.0, 420.0),
		("A2", 420.0, 594.0),
		("custom", 0.0, 0.0)
	};

	private bool _pcMode;

	private string? _pcPath;

	private string _pcName = "";

	private string _pcDir = "";

	private int _pcPages;

	private int _pcPage;

	private double _pcPageWpt;

	private double _pcPageHpt;

	private PressCheck.Report? _pcReport;

	private PressCheck.View _pcView;

	private bool _pcShowPlates;

	private readonly Dictionary<int, PressEngine.Ink> _pcInk = new Dictionary<int, PressEngine.Ink>();

	private int _pcGen;

	private bool _pcBusy;

	private bool _pcFixing;

	private bool _pcEngineAsked;

	private static readonly System.Windows.Media.Brush PressStop = new SolidColorBrush(System.Windows.Media.Color.FromRgb(201, 52, 56));

	private static readonly System.Windows.Media.Brush PressWarn = new SolidColorBrush(System.Windows.Media.Color.FromRgb(200, 134, 0));

	private static readonly System.Windows.Media.Brush PressGood = new SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 142, 62));

	private static readonly System.Windows.Media.Brush PressMuted = new SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 140, 148));

	private List<SavedSheet> _savedSheets = new List<SavedSheet>();

	private bool _shMode;

	private readonly List<ShrinkItem> _shFiles = new List<ShrinkItem>();

	private bool _shRunning;

	private CancellationTokenSource? _shCts;

	private bool _shEngineAsked;

	private static readonly System.Windows.Media.Brush ShrinkInk = new SolidColorBrush(System.Windows.Media.Color.FromRgb(124, 74, 30));

	private static readonly System.Windows.Media.Brush ShrinkMuted = new SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 140, 148));

	private bool _sbMode;

	private readonly List<BorderFit.Item> _sbItems = new List<BorderFit.Item>();

	private SideBindSettings _sb = new SideBindSettings();

	private int _sbSel;

	private bool _sbSuppress;

	private int _sbGen;

	private string? _sbLastOut;

	private bool _sbBusy;

	private DispatcherTimer? _sbTimer;

	private static readonly Size Unbounded = new Size(double.PositiveInfinity, double.PositiveInfinity);

	private static Dictionary<string, string>? _vdpFontMap;

	private static readonly System.Windows.Media.Brush VdpAccent = new SolidColorBrush(System.Windows.Media.Color.FromRgb(242, 107, 29));

	private static readonly System.Windows.Media.Brush VdpGuideBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(byte.MaxValue, 45, 146));

	private static readonly System.Windows.Media.Brush VdpHairline = new SolidColorBrush(System.Windows.Media.Color.FromArgb(22, 0, 0, 0));

	private string? _vdpDataSrc;

	private string? _vdpPhotoDir;

	private string? _vdpJobPath;

	private double _vdpTplWmm;

	private double _vdpTplHmm;

	private readonly Dictionary<string, string> _vdpWidest = new Dictionary<string, string>(StringComparer.Ordinal);

	private static readonly Regex VdpPlaceholder = new Regex("\\{\\{|\\}\\}|\\{([^{}]+)\\}", RegexOptions.Compiled);

	private VdpRow? _vdpSelRow;

	private bool _vdpFieldDragging;

	private bool _vdpFieldResizing;

	private string _vdpGripId = "";

	private Point _vdpDragStart;

	private double _vdpStartXmm;

	private double _vdpStartYmm;

	private double _vdpStartWmm;

	private double _vdpStartHmm;

	private double? _vdpGuideX;

	private double? _vdpGuideY;

	private bool _vdpBack;

	private string? _vdpPrevPng;

	private string? _afPrevPng;

	private string? _dlPrevPng;

	private int _vdpPreviewRunning;

	private bool _vdpEngineBusy;

	private bool _vdpUpdateAsked;

	private int _vdpTemplatePages;

	private CancellationTokenSource? _vdpExportCts;

	private static readonly JsonSerializerOptions VdpJobJson = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	private static int _vdpFails;

	private const double RenderDpi = 120.0;

	private const double StripDpi = 70.0;

	private readonly DateTime _openedUtc = DateTime.UtcNow;

	private bool _ovShow = true;

	private double _ovScale = 1.4;

	private bool _stripMode;

	private double _stripScale = 1.0;

	private int _stripToken;

	private DispatcherTimer? _paramTimer;

	private readonly List<(FrameworkElement Cell, List<System.Windows.Controls.Image> Imgs)> _stripCells = new List<(FrameworkElement, List<System.Windows.Controls.Image>)>();

	private readonly Dictionary<int, ImageSource> _thumbCache = new Dictionary<int, ImageSource>();

	private readonly Dictionary<int, List<System.Windows.Controls.Image>> _thumbWaiters = new Dictionary<int, List<System.Windows.Controls.Image>>();

	private readonly Queue<int> _thumbQueue = new Queue<int>();

	private readonly HashSet<int> _thumbQueued = new HashSet<int>();

	private bool _thumbWorking;

	private int _previewTicket;

	private double _thumbDpi = 40.0;

	private DispatcherTimer? _stripScrollTimer;

	private static readonly System.Windows.Media.Brush PinkBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(236, 0, 140));

	private static readonly System.Windows.Media.Brush HighlightBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(102, byte.MaxValue, 224, 58));

	private static readonly System.Windows.Media.Brush LabelBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 110, 115));

	private LengthUnit _unit;

	private string? _inputPath;

	private string? _workPath;

	private bool _workIsCopy;

	private XPdfForm? _sourceForm;

	private int _pageCount;

	private bool _fitOnNextRender;

	private readonly string _previewPdf = TempFiles.In("SunderImpose_preview.pdf");

	private int _sheetCount;

	private int _viewCount;

	private int _currentView;

	private double _zoom = 1.0;

	private double _previewActualW;

	private double _previewActualH;

	private double _designWmm;

	private double _designHmm;

	private bool _landscape;

	private bool _duplex;

	private LayoutMode _mode;

	private bool _ready;

	private bool _suppress;

	private bool _gangMode;

	private bool _gangAuto;

	private readonly List<GangRow> _gangRows = new List<GangRow>();

	private GangRun.SheetResult? _gangResult;

	private List<GangDesign> _gangDesigns = new List<GangDesign>();

	private double _gangSheetWpt;

	private double _gangSheetHpt;

	private bool _vdpMode;

	private bool _vdpCsv;

	private string? _vdpCsvPath;

	private string? _vdpDataName;

	private DataTable.Table? _vdpTable;

	private string? _vdpTemplatePath;

	private readonly List<VdpRow> _vdpRows = new List<VdpRow>();

	private int _vdpPreviewSeq;

	private DispatcherTimer? _vdpTimer;

	private bool _dlMode;

	private bool _updatePrompted;

	private DateTime _updateAskedUtc = DateTime.MinValue;

	private bool _updateAsking;

	private List<DielineBox> _dlBoxes = new List<DielineBox>();

	private bool _dlSuppressCombo;

	private bool _dlUpdateAsked;

	private int _dlPreviewSeq;

	private DispatcherTimer? _dlTimer;

	private List<PlacedPage> _layout = new List<PlacedPage>();

	private double _canvasWpt;

	private double _canvasHpt;

	private int _highlightLink = -1;

	private bool _panning;

	private Point _panStart;

	private double _panStartH;

	private double _panStartV;

	private bool _dlDimSync;

	private bool _resizeOn;

	private double _resizeWmm = 85.0;

	private double _resizeHmm = 55.0;

	private bool _panCandidate;

	private readonly HashSet<string> _modulesSeen = new HashSet<string>();

	private bool _afMode;

	private string _afFitMode = "fill";

	private readonly List<AfItem> _afFiles = new List<AfItem>();

	private int _afSelected = -1;

	private int _afPreviewSeq;

	private DispatcherTimer? _afTimer;

	private static readonly (string Label, double W, double H)[] AfPresets = new (string, double, double)[10]
	{
		("Visiting card — 90 × 55 mm", 90.0, 55.0),
		("A6 — 105 × 148 mm", 105.0, 148.0),
		("A5 — 148 × 210 mm", 148.0, 210.0),
		("A4 — 210 × 297 mm", 210.0, 297.0),
		("A3 — 297 × 420 mm", 297.0, 420.0),
		("Photo 4 × 6 in", 101.6, 152.4),
		("Photo 8 × 10 in", 203.2, 254.0),
		("12 × 18 in", 304.8, 457.2),
		("13 × 19 in", 330.2, 482.6),
		("Poster 18 × 24 in", 457.2, 609.6)
	};

	private bool _afPresetSync;

	private string _afCutoutBg = "";

	private int _afCutoutLast;

	private readonly Dictionary<string, System.Windows.Controls.Image> _dlCardImages = new Dictionary<string, System.Windows.Controls.Image>();

	private bool _dlThumbsRunning;

	private int _srcGen;

	private readonly LatestOnly _previewQueue = new LatestOnly();

	private int _openTicket;

	private CancellationTokenSource? _openCts;

	private CancellationTokenSource? _longCts;

	private object? _exportLabel;

	private Rect _sheetRectPt;

	internal int PageCountForAudit => _pageCount;

	internal bool WorkIsCopyForAudit => _workIsCopy;

	private string? SourcePath => _stepsPath ?? _workPath ?? _inputPath;

	internal IReadOnlyList<PageStep> PageStepList => _steps;

	private System.Windows.Media.Brush Tertiary => (System.Windows.Media.Brush)FindResource("TextTertiary");

	private double PeScale
	{
		get
		{
			if (!(_pePageWpt > 0.0))
			{
				return 1.0;
			}
			return PreviewBox.Width / _pePageWpt;
		}
	}

	private double PressTac => PcTacBox.Value ?? 300.0;

	internal bool PressBusyForAudit
	{
		get
		{
			if (!_pcBusy)
			{
				return _pcFixing;
			}
			return true;
		}
	}

	internal string PressVerdictForAudit => _pcReport?.Verdict ?? "";

	internal bool PressPlateReadyForAudit
	{
		get
		{
			if (!_pcInk.ContainsKey(_pcPage))
			{
				return !PressEngine.Available;
			}
			return true;
		}
	}

	internal int CustomSheetIndex => SheetSizes.Presets.Length + _savedSheets.Count;

	internal bool ShrinkRunningForAudit => _shRunning;

	internal string? ShrinkFirstOutputForAudit => _shFiles.FirstOrDefault((ShrinkItem f) => f.OutPath != null)?.OutPath;

	internal string? SbLastOutputForAudit => _sbLastOut;

	private ToggleSwitch ResizeCheck => GlobalPanel.ResizeCheck;

	private StackPanel ResizePanel => GlobalPanel.ResizePanel;

	private System.Windows.Controls.TextBlock ResizeWLabel => GlobalPanel.ResizeWLabel;

	private System.Windows.Controls.TextBlock ResizeHLabel => GlobalPanel.ResizeHLabel;

	private NumericBox ResizeWBox => GlobalPanel.ResizeWBox;

	private NumericBox ResizeHBox => GlobalPanel.ResizeHBox;

	private Wpf.Ui.Controls.Button ApplyResizeBtn => GlobalPanel.ApplyResizeBtn;

	private ToggleSwitch OvShowCheck => GlobalPanel.OvShowCheck;

	private NumericBox OvScaleBox => GlobalPanel.OvScaleBox;

	private System.Windows.Controls.TextBox FnPrefixBox => GlobalPanel.FnPrefixBox;

	private System.Windows.Controls.TextBox FnSuffixBox => GlobalPanel.FnSuffixBox;

	private System.Windows.Controls.TextBlock FnExample => GlobalPanel.FnExample;

	internal ToggleSwitch DieMarksCheck => GlobalPanel.DieMarksCheck;

	private bool SideBySide
	{
		get
		{
			if (!_duplex || _mode == LayoutMode.SaddleStitch)
			{
				if (_mode == LayoutMode.SaddleStitch)
				{
					return _bkPrintAs == 0;
				}
				return false;
			}
			return true;
		}
	}

	private bool ImposeTab
	{
		get
		{
			if (!_gangMode && !_vdpMode && !_dlMode && !_afMode && !_bfMode && !_estMode && !_pdfMode && !_peMode && !_shMode && !_sbMode && !_plMode)
			{
				return !_pcMode;
			}
			return false;
		}
	}

	private static string DlThumbDir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sunder Impose", "engine", "thumbs");

	private bool StripActive
	{
		get
		{
			if (_stripMode && _sourceForm != null && _viewCount > 0)
			{
				return ImposeTab;
			}
			return false;
		}
	}

	private bool StripVisualOn => StripHost.Visibility == Visibility.Visible;

	private bool AfSideActive
	{
		get
		{
			if (_afMode && AfSideGrid.Visibility == Visibility.Visible)
			{
				if (AfFixedImage.Source == null)
				{
					return AfOrigImage.Source != null;
				}
				return true;
			}
			return false;
		}
	}

	internal bool LongJobRunning => _longCts != null;

	internal void SetPdfModeForAudit()
	{
		SetPdfMode(on: true);
	}

	internal void SetNupForAudit()
	{
		SetMode(LayoutMode.NUp);
	}

	internal void SetDielineModeForAudit()
	{
		SetDielineMode(on: true);
	}

	internal void SetEstimateModeForAudit()
	{
		SetEstimateMode(on: true);
	}

	internal void OpenForAudit(string pdf)
	{
		LoadPdfFile(pdf);
	}

	internal void CloseFileForAudit()
	{
		CloseFile();
	}

	internal string? VdpLiveProblem()
	{
		SetVdpMode(on: true);
		WindowAudit.Pump(600);
		if (!VdpEngine.IsAvailable)
		{
			return null;
		}
		VdpRow r = VdpAddField("number");
		try
		{
			WindowAudit.Pump(25000, () => PreviewImage.Source != null && OverlayCanvas.Children.Count > 0);
			if (PreviewImage.Source == null)
			{
				return "VDP: the engine sent no preview";
			}
			VdpSelect(r);
			int num = OverlayCanvas.Children.OfType<Border>().Count((Border b) => b.Tag is VdpGrip);
			if (num != 8)
			{
				return $"VDP: a selected field shows {num} handles, not 8";
			}
			Keyboard.Focus(OverlayCanvas);
			if (Keyboard.FocusedElement != OverlayCanvas)
			{
				return "VDP: the canvas does not take the keyboard after a click on a field";
			}
			PresentationSource presentationSource = PresentationSource.FromVisual(OverlayCanvas);
			if (presentationSource == null)
			{
				return "VDP: the canvas is not on the screen";
			}
			double valueOrDefault = r.X.Value.GetValueOrDefault();
			System.Windows.Input.KeyEventArgs e = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, presentationSource, 0, (Key)25)
			{
				RoutedEvent = Keyboard.PreviewKeyDownEvent
			};
			OverlayCanvas.RaiseEvent(e);
			if (!e.Handled || Math.Abs(r.X.Value.GetValueOrDefault() - valueOrDefault - 1.0) > 0.001)
			{
				return "VDP: the Right arrow did not nudge the selected field by 1 mm";
			}
			r.Content.Focus();
			System.Windows.Input.KeyEventArgs e2 = new System.Windows.Input.KeyEventArgs(Keyboard.PrimaryDevice, presentationSource, 0, (Key)23)
			{
				RoutedEvent = Keyboard.PreviewKeyDownEvent
			};
			r.Content.RaiseEvent(e2);
			if (e2.Handled || Math.Abs(r.X.Value.GetValueOrDefault() - valueOrDefault - 1.0) > 0.001)
			{
				return "VDP: an arrow key typed in a text box moved the field";
			}
			Border border = OverlayCanvas.Children.OfType<Border>().FirstOrDefault((Border b) => b.Tag == r);
			if (border == null)
			{
				return "VDP: the field has no box on the canvas";
			}
			double num2 = r.X.Value.GetValueOrDefault() / VdpPageWmm() * PreviewBox.ActualWidth;
			if (Math.Abs(Canvas.GetLeft(border) - num2) > 1.0)
			{
				return $"VDP: the field's box is drawn {Canvas.GetLeft(border):0.#} px in, its millimetres say {num2:0.#}";
			}
			return null;
		}
		finally
		{
			VdpRemoveRow(r);
		}
	}

	internal void ShowcaseNup(string pdf)
	{
		SetMode(LayoutMode.NUp);
		_suppress = true;
		RowsBox.Value = 3.0;
		ColsBox.Value = 2.0;
		GapBox.Value = 4.0;
		MarginBox.Value = 10.0;
		SetCropMarksOn();
		_suppress = false;
		LoadPdfFileSync(pdf);
	}

	internal void ShowcaseBorder(string pdf)
	{
		SetBorderMode(on: true);
		PreviewImage.Source = null;
		BfAddPaths(new string[1] { pdf });
	}

	internal static void GuideShots(string dir, string module, string[] files, int px, int py)
	{
		Directory.CreateDirectory(dir);
		MainWindow win = new MainWindow();
		UIElement element = (UIElement)win.Content;
		win.Content = null;
		Grid host = new Grid
		{
			Width = px,
			Height = py,
			Background = new LinearGradientBrush(System.Windows.Media.Color.FromRgb(244, 244, 248), System.Windows.Media.Color.FromRgb(236, 237, 242), 90.0)
		};
		host.Children.Add(element);
		switch (module)
		{
		case "nup":
			Lay();
			Save("s1_empty");
			win.LoadPdfFileSync(files[0]);
			Settle();
			Save("s2_loaded");
			win.FillSheet();
			Settle();
			Save("s3_fill");
			win.GapBox.Value = 3.0;
			win.MarginBox.Value = 8.0;
			win.SetCropMarksOn();
			win.Recompute();
			Settle();
			Save("s4_marks");
			break;
		case "cutstack":
			win.SetMode(LayoutMode.CutStack);
			Lay();
			Save("c1_empty");
			win.LoadPdfFileSync(files[0]);
			Settle();
			Save("c2_loaded");
			win.FillSheet();
			win.GapBox.Value = 3.0;
			win.MarginBox.Value = 8.0;
			win.SetCropMarksOn();
			win.Recompute();
			Settle();
			Save("c3_fill");
			break;
		case "booklet":
			win.SetMode(LayoutMode.SaddleStitch);
			Lay();
			Save("k1_empty");
			win.LoadPdfFileSync(files[0]);
			Settle();
			Save("k2_loaded");
			win.CreepBox.Value = 0.4;
			win.Recompute();
			Settle();
			Save("k3_creep");
			break;
		case "dutchcut":
			win.SetMode(LayoutMode.GangUp);
			Lay();
			Save("d1_empty");
			win.LoadPdfFileSync(files[0]);
			Settle();
			Save("d2_loaded");
			win.CopiesBox.Value = 600.0;
			win.GapBox.Value = 3.0;
			win.MarginBox.Value = 8.0;
			win.Recompute();
			Settle();
			Save("d3_copies");
			break;
		case "gangup":
			win.SetGangMode(on: true);
			Lay();
			Save("g1_empty");
			foreach (string path in files)
			{
				try
				{
					win.AddGangRow(GangDesign.Load(path));
				}
				catch (Exception ex)
				{
					Console.Error.WriteLine("gang add failed: " + ex.Message);
				}
			}
			win.GangRecompute();
			Settle();
			Save("g2_added");
			break;
		}
		try
		{
			win.Close();
		}
		catch
		{
		}
		void Lay()
		{
			//IL_0014: Unknown result type (might be due to invalid IL or missing references)
			//IL_0044: Unknown result type (might be due to invalid IL or missing references)
			host.Measure(new Size((double)px, (double)py));
			host.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
			host.UpdateLayout();
		}
		void Save(string name)
		{
			Lay();
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(px * 2, py * 2, 192.0, 192.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(host);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder
			{
				Frames = { BitmapFrame.Create(renderTargetBitmap) }
			};
			using FileStream stream = File.Create(System.IO.Path.Combine(dir, name + ".png"));
			pngBitmapEncoder.Save(stream);
		}
		void Settle()
		{
			WindowAudit.Pump(25000, () => win.PreviewImage.Source != null);
			WindowAudit.Pump(900);
		}
	}

	private static void OpenAllExpanders(DependencyObject d)
	{
		if (d is Expander expander)
		{
			expander.IsExpanded = true;
		}
		foreach (object child in LogicalTreeHelper.GetChildren(d))
		{
			DependencyObject val = (DependencyObject)((child is DependencyObject) ? child : null);
			if (val != null)
			{
				OpenAllExpanders(val);
			}
		}
	}

	internal static IEnumerable<WindowAudit.Case> AuditCases(string samplePdf)
	{
		(string, Action<MainWindow>)[] array = new (string, Action<MainWindow>)[34]
		{
			("nup", (MainWindow _) =>
			{
			}),
			("nup-file", (MainWindow w) =>
			{
				w.LoadPdfFileSync(samplePdf);
				WindowAudit.Pump(20000, () => w.PreviewImage.Source != null);
			}),
			("cutstack", (MainWindow w) =>
			{
				w.SetMode(LayoutMode.CutStack);
			}),
			("booklet", (MainWindow w) =>
			{
				w.SetMode(LayoutMode.SaddleStitch);
			}),
			("steps-open", (MainWindow w) =>
			{
				w.LoadPdfFileSync(samplePdf);
				w.SetPageSteps(new List<PageStep>
				{
					new PageStep
					{
						Kind = "keep",
						Pages = "1-end"
					},
					new PageStep
					{
						Kind = "size",
						CutFrom = 0,
						BleedFrom = 1,
						BleedMm = 2.0
					},
					new PageStep
					{
						Kind = "turn",
						Which = 2,
						Degrees = 90
					},
					new PageStep
					{
						Kind = "cback",
						CommonPage = 0
					}
				});
				w._stepOpen = w._steps[1];
				w.RefreshStepsCard();
				WindowAudit.Pump(20000, () => w._stepsPath != null && w.PreviewImage.Source != null);
			}),
			("steps-scale", (MainWindow w) =>
			{
				w.SetPageSteps(new List<PageStep>
				{
					new PageStep
					{
						Kind = "scale",
						ScaleBy = 1
					},
					new PageStep
					{
						Kind = "groups"
					},
					new PageStep
					{
						Kind = "slice"
					}
				});
				w._stepOpen = w._steps[0];
				w.RefreshStepsCard();
			}),
			("booklet-open", (MainWindow w) =>
			{
				w.SetMode(LayoutMode.SaddleStitch);
				w.SetBinding(perfect: true);
				w.SetBookletUp(8);
				OpenAllExpanders((DependencyObject)(object)w.SheetSection);
				OpenAllExpanders((DependencyObject)(object)w.LayoutCard);
			}),
			("booklet-32", (MainWindow w) =>
			{
				w.SetMode(LayoutMode.SaddleStitch);
				w.SetBinding(perfect: true);
				w.SetBookletUp(32);
				OpenAllExpanders((DependencyObject)(object)w.LayoutCard);
			}),
			("sheet-custom", (MainWindow w) =>
			{
				w.SheetCombo.SelectedIndex = w.CustomSheetIndex;
				w.SheetNameBox.Text = "Jaggi big 122 × 82";
			}),
			("sheet-saved", (MainWindow w) =>
			{
				w.SheetCombo.SelectedIndex = w.CustomSheetIndex;
				w.CustomWBox.Value = Units.FromMm(1220.0, w._unit);
				w.CustomHBox.Value = Units.FromMm(820.0, w._unit);
				w.SheetNameBox.Text = "Jaggi big 122 × 82 cm";
				w.SaveSheetSize();
			}),
			("nup-open", (MainWindow w) =>
			{
				w.SideMarginsCheck.IsChecked = true;
				w.SetSides(duplex: true);
				OpenAllExpanders((DependencyObject)(object)w.SheetSection);
				OpenAllExpanders((DependencyObject)(object)w.LayoutCard);
			}),
			("cutstack-open", (MainWindow w) =>
			{
				w.SetMode(LayoutMode.CutStack);
				OpenAllExpanders((DependencyObject)(object)w.LayoutCard);
			}),
			("dutchcut", (MainWindow w) =>
			{
				w.SetMode(LayoutMode.GangUp);
			}),
			("gangup", (MainWindow w) =>
			{
				w.SetGangMode(on: true);
			}),
			("plate", (MainWindow w) =>
			{
				w.SetPlateMode(on: true);
			}),
			("plate-jobs", (MainWindow w) =>
			{
				w.SetPlateMode(on: true);
				w.PlateAddPaths(new string[1] { samplePdf });
				w.PlateRecompute();
			}),
			("presscheck", (MainWindow w) =>
			{
				w.SetPressMode(on: true);
			}),
			("presscheck-file", (MainWindow w) =>
			{
				w.SetPressMode(on: true);
				w.PressOpen(samplePdf);
				WindowAudit.Pump(90000, () => !w.PressBusyForAudit && w.PreviewImage.Source != null);
			}),
			("presscheck-plate", (MainWindow w) =>
			{
				w.SetPressMode(on: true);
				w.PressOpen(samplePdf);
				WindowAudit.Pump(90000, () => !w.PressBusyForAudit && w.PreviewImage.Source != null);
				w.PressViewForAudit(plates: true, PressCheck.View.Black);
				WindowAudit.Pump(60000, () => w.PressPlateReadyForAudit);
			}),
			("vdp", (MainWindow w) =>
			{
				w.SetVdpMode(on: true);
			}),
			("dieline", (MainWindow w) =>
			{
				w.SetDielineMode(on: true);
				WindowAudit.Pump(8000, () => w._dlBoxes.Count > 0);
			}),
			("aifix", (MainWindow w) =>
			{
				w.SetAiFixMode(on: true);
			}),
			("aifix-open", (MainWindow w) =>
			{
				w.SetAiFixMode(on: true);
				OpenAll((DependencyObject)(object)w.AiFixPanel);
			}),
			("borderfit", (MainWindow w) =>
			{
				w.SetBorderMode(on: true);
			}),
			("borderfit-file", (MainWindow w) =>
			{
				w.SetBorderMode(on: true);
				w.BfAddPaths(new string[1] { samplePdf });
				WindowAudit.Pump(60000, () => w.PreviewImage.Source != null || w.BfReadout.Text.StartsWith("⚠"));
			}),
			("estimate", (MainWindow w) =>
			{
				w.SetEstimateMode(on: true);
			}),
			("estimate-expert", (MainWindow w) =>
			{
				w.SetEstimateMode(on: true);
				w.EstSetEasy(easy: false);
			}),
			("pdftools", (MainWindow w) =>
			{
				w.SetPdfMode(on: true);
			}),
			("shrink", (MainWindow w) =>
			{
				w.SetShrinkMode(on: true);
			}),
			("sidebind", (MainWindow w) =>
			{
				w.SetSideBindMode(on: true);
			}),
			("sidebind-file", (MainWindow w) =>
			{
				w.SetSideBindMode(on: true);
				w.SbAddPaths(new string[1] { samplePdf });
				WindowAudit.Pump(60000, () => w.PreviewImage.Source != null);
			}),
			("sidebind-duplex-pins", (MainWindow w) =>
			{
				w.SetSideBindMode(on: true);
				w.SbAddPaths(new string[1] { samplePdf });
				w.SbSetForAudit(new SideBindSettings
				{
					Duplex = true,
					Fill = "colour",
					Color = "#0F766E",
					PinMarks = true,
					Pins = 3
				});
				WindowAudit.Pump(60000, () => w.PreviewImage.Source != null);
			}),
			("shrink-files", (MainWindow w) =>
			{
				w.SetShrinkMode(on: true);
				w.ShrinkAddPaths(new string[1] { samplePdf });
			}),
			("editor", (MainWindow w) =>
			{
				w.SetPeMode(on: true);
			})
		};
		(string Name, Action<MainWindow> Go)[] array2 = array;
		for (int num = 0; num < array2.Length; num++)
		{
			string name;
			Action<MainWindow> go;
			(name, go) = array2[num];
			yield return new WindowAudit.Case("main-" + name, () => new MainWindow(), (Window win, Action layout) =>
			{
				go((MainWindow)win);
				layout();
			});
			yield return new WindowAudit.Case("main-" + name + "-max", () => new MainWindow(), (Window win, Action layout) =>
			{
				go((MainWindow)win);
				layout();
			}, Maximized: true);
		}
		yield return new WindowAudit.Case("presets", () => new PresetsWindow(new MainWindow()));
		static void OpenAll(DependencyObject d)
		{
			if (d is Expander expander)
			{
				expander.IsExpanded = true;
			}
			int childrenCount = VisualTreeHelper.GetChildrenCount(d);
			for (int i = 0; i < childrenCount; i++)
			{
				OpenAll(VisualTreeHelper.GetChild(d, i));
			}
		}
	}

	internal void SetBorderMode(bool on)
	{
		_bfMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			if (_bfItems.Count == 0)
			{
				PreviewBox.Width = double.NaN;
				PreviewBox.Height = double.NaN;
				PreviewHint.Visibility = Visibility.Visible;
				ExportBtn.IsEnabled = false;
			}
			SyncSheetShadow();
			_fitOnNextRender = true;
			BfSchedulePreview();
		}
		else
		{
			BfEndPick();
		}
	}

	private void BfLeave()
	{
		BfEndPick();
		if (_bfPrevPng != null)
		{
			try
			{
				File.Delete(_bfPrevPng);
			}
			catch
			{
			}
			_bfPrevPng = null;
		}
	}

	private void BfWire()
	{
		TabBorder.Click += (object _, RoutedEventArgs _) =>
		{
			SetBorderMode(on: true);
		};
		BfAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			BfAddFiles();
		};
		BorderFit.PageSize[] sizes = BorderFit.Sizes;
		foreach (BorderFit.PageSize pageSize in sizes)
		{
			BfSizeCombo.Items.Add(pageSize.Label);
		}
		BfSizeCombo.SelectedIndex = 1;
		BfSizeCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_bfSuppress)
			{
				BfReadGlobal();
				BfRefreshSizeUi();
				BfSchedulePreview(refit: true);
			}
		};
		BfWBox.ValueChanged += (object? _, EventArgs _) =>
		{
			BfGlobalEdited(refit: true);
		};
		BfHBox.ValueChanged += (object? _, EventArgs _) =>
		{
			BfGlobalEdited(refit: true);
		};
		BfBorderBox.ValueChanged += (object? _, EventArgs _) =>
		{
			BfGlobalEdited(refit: true);
		};
		BfOrientAuto.Click += (object _, RoutedEventArgs _) =>
		{
			BfSetOrientation("auto");
		};
		BfOrientPortrait.Click += (object _, RoutedEventArgs _) =>
		{
			BfSetOrientation("portrait");
		};
		BfOrientLandscape.Click += (object _, RoutedEventArgs _) =>
		{
			BfSetOrientation("landscape");
		};
		BfMarksCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			BfGlobalEdited(refit: false);
		};
		BfMarksCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			BfGlobalEdited(refit: false);
		};
		BfGuideCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			DrawOverlay();
		};
		BfGuideCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			DrawOverlay();
		};
		BfScopeAll.Click += (object _, RoutedEventArgs _) =>
		{
			BfSetScope(thisPage: false);
		};
		BfScopeThis.Click += (object _, RoutedEventArgs _) =>
		{
			BfSetScope(thisPage: true);
		};
		BfResetPageBtn.Click += (object _, RoutedEventArgs _) =>
		{
			BfResetPage();
		};
		BfFillCombo.SelectedIndex = 0;
		BfFillCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_bfSuppress)
			{
				BfReadFill();
				BfRefreshFillUi();
				BfSchedulePreview();
			}
		};
		BfSmoothSlider.ValueChanged += (object _, RoutedPropertyChangedEventArgs<double> _) =>
		{
			BfSmoothLabel.Text = ((int)Math.Round(BfSmoothSlider.Value)).ToString();
			if (!_bfSuppress)
			{
				BfReadFill();
				BfSchedulePreview();
			}
		};
		BfColor1Box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_bfSuppress)
			{
				BfReadFill();
				BfPaintSwatches();
				BfSchedulePreview();
			}
		};
		BfColor2Box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_bfSuppress)
			{
				BfReadFill();
				BfPaintSwatches();
				BfSchedulePreview();
			}
		};
		BfGradDirCombo.SelectedIndex = 0;
		BfGradDirCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_bfSuppress)
			{
				BfReadFill();
				BfSchedulePreview();
			}
		};
		BfPick1Btn.Click += (object _, RoutedEventArgs _) =>
		{
			BfStartPick(1);
		};
		BfPick2Btn.Click += (object _, RoutedEventArgs _) =>
		{
			BfStartPick(2);
		};
		BfTrimSameCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			BfTrimLayoutChanged();
		};
		BfTrimSameCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			BfTrimLayoutChanged();
		};
		NumericBox[] array = new NumericBox[5] { BfTrimAllBox, BfTrimTBox, BfTrimBBox, BfTrimLBox, BfTrimRBox };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].ValueChanged += (object? _, EventArgs _) =>
			{
				if (!_bfSuppress)
				{
					BfReadFill();
					BfPaletteFor(-1);
					BfSchedulePreview();
				}
			};
		}
		BfLoadUi();
	}

	private void BfAddFiles()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "Designs (PDF, JPG, PNG, TIFF)|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff|PDF (*.pdf)|*.pdf|Images (*.jpg;*.png;*.tif)|*.jpg;*.jpeg;*.png;*.tif;*.tiff",
			Title = "Add designs",
			Multiselect = true
		};
		if (openFileDialog.ShowDialog() == true)
		{
			BfAddPaths(openFileDialog.FileNames);
		}
	}

	internal void BfAddPaths(IEnumerable<string> paths)
	{
		List<string> list = paths.Where(BorderFit.Accepts).ToList();
		if (list.Count == 0)
		{
			StatusText.Text = "Drop PDF, JPG, PNG or TIFF designs here.";
			return;
		}
		List<BorderFit.Item> list2 = BorderFit.Expand(list, (string f, Exception ex) =>
		{
			StatusText.Text = "Could not open " + System.IO.Path.GetFileName(f) + ": " + ex.Message;
		});
		int num = -1;
		foreach (BorderFit.Item item in list2)
		{
			if (!_bfItems.Contains(item))
			{
				_bfItems.Add(item);
				_bfOwn.Add(null);
				if (num < 0)
				{
					num = _bfItems.Count - 1;
				}
			}
		}
		if (num >= 0)
		{
			_bfSelected = num;
		}
		else if (_bfSelected < 0 && _bfItems.Count > 0)
		{
			_bfSelected = 0;
		}
		BfRebuildList();
		BfPaletteFor(-1);
		_fitOnNextRender = true;
		BfSchedulePreview(refit: true);
	}

	private void BfRebuildList()
	{
		BfList.Children.Clear();
		BfEmptyHint.Visibility = ((_bfItems.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		for (int i = 0; i < _bfItems.Count; i++)
		{
			int idx = i;
			bool flag = idx == _bfSelected;
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = _bfItems[i].Label,
				Foreground = (flag ? BfInk : LabelBrush),
				FontWeight = (flag ? FontWeights.SemiBold : FontWeights.Normal),
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center
			};
			System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
			{
				Text = ((_bfOwn[i] == null) ? "" : "own rule"),
				Foreground = BfInk,
				FontSize = 10.0,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(6.0, 0.0, 6.0, 0.0),
				Visibility = ((_bfOwn[i] == null) ? Visibility.Collapsed : Visibility.Visible)
			};
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = "✕",
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(7.0, 1.0, 7.0, 1.0),
				FontSize = 11.0,
				ToolTip = "Remove this page from the job"
			};
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			Grid.SetColumn(element, 0);
			Grid.SetColumn(element2, 1);
			Grid.SetColumn(button, 2);
			grid.Children.Add(element);
			grid.Children.Add(element2);
			grid.Children.Add(button);
			Border border = new Border
			{
				Background = System.Windows.Media.Brushes.White,
				BorderBrush = new SolidColorBrush(flag ? System.Windows.Media.Color.FromArgb(102, 15, 118, 110) : System.Windows.Media.Color.FromArgb(22, 0, 0, 0)),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(9.0, 6.0, 6.0, 6.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 5.0),
				Cursor = System.Windows.Input.Cursors.Hand,
				Child = grid
			};
			border.MouseLeftButtonDown += (object _, MouseButtonEventArgs _) =>
			{
				BfSelect(idx);
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_bfItems.RemoveAt(idx);
				_bfOwn.RemoveAt(idx);
				_bfSelected = Math.Min(_bfSelected, _bfItems.Count - 1);
				if (_bfItems.Count == 0)
				{
					_bfScopeThis = false;
				}
				BfPaletteFor(-1);
				BfRebuildList();
				BfLoadFillUi();
				BfSchedulePreview(refit: true);
			};
			BfList.Children.Add(border);
		}
	}

	private void BfSelect(int idx)
	{
		if (_bfItems.Count != 0)
		{
			idx = Math.Clamp(idx, 0, _bfItems.Count - 1);
			if (idx != _bfSelected)
			{
				_bfSelected = idx;
				BfEndPick();
				BfRebuildList();
				BfLoadFillUi();
				BfSchedulePreview();
			}
		}
	}

	private BorderFillSettings BfActiveFill()
	{
		if (_bfScopeThis && _bfSelected >= 0 && _bfSelected < _bfOwn.Count)
		{
			List<BorderFillSettings> bfOwn = _bfOwn;
			int bfSelected = _bfSelected;
			return bfOwn[bfSelected] ?? (bfOwn[bfSelected] = _bfGlobal.Fill.Clone());
		}
		return _bfGlobal.Fill;
	}

	private BorderFillSettings BfFillFor(int i)
	{
		return ((i >= 0 && i < _bfOwn.Count) ? _bfOwn[i] : null) ?? _bfGlobal.Fill;
	}

	private double BfShow(double mm)
	{
		return Math.Round(Units.FromMm(mm, _unit), (_unit == LengthUnit.Inch) ? 3 : 2);
	}

	private double BfMm(double? shown)
	{
		return Units.ToMm(shown.GetValueOrDefault(), _unit);
	}

	private void BfLoadUi()
	{
		_bfSuppress = true;
		try
		{
			string text = Units.Suffix(_unit);
			BfWLabel.Text = "Width (" + text + ")";
			BfHLabel.Text = "Height (" + text + ")";
			BfBorderLabel.Text = "Border width (" + text + ")";
			BfTrimAllLabel.Text = "Trim (" + text + ")";
			System.Windows.Controls.TextBlock bfTrimUnitNote = BfTrimUnitNote;
			string text2;
			if (text == "in")
			{
				text2 = "inches";
			}
			else
			{
				text2 = ((text == "cm") ? "centimetres" : "millimetres");
			}
			bfTrimUnitNote.Text = "Trim values are in " + text2 + ".";
			BfTrimUnitNote.Visibility = ((_unit == LengthUnit.Millimeter) ? Visibility.Collapsed : Visibility.Visible);
			int num = Array.FindIndex(BorderFit.Sizes, (BorderFit.PageSize z) => z.Key == _bfGlobal.Size);
			BfSizeCombo.SelectedIndex = ((num < 0) ? 1 : num);
			BfWBox.Value = BfShow(_bfGlobal.CustomWMm);
			BfHBox.Value = BfShow(_bfGlobal.CustomHMm);
			BfBorderBox.Value = BfShow(_bfGlobal.BorderMm);
			BfMarksCheck.IsChecked = _bfGlobal.CutMarks;
			BfOrientAuto.Appearance = ((!(_bfGlobal.Orientation == "auto")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			BfOrientPortrait.Appearance = ((!(_bfGlobal.Orientation == "portrait")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			BfOrientLandscape.Appearance = ((!(_bfGlobal.Orientation == "landscape")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			BfRefreshSizeUi();
		}
		finally
		{
			_bfSuppress = false;
		}
		BfLoadFillUi();
	}

	private void BfRefreshSizeUi()
	{
		string key = BorderFit.Sizes[Math.Clamp(BfSizeCombo.SelectedIndex, 0, BorderFit.Sizes.Length - 1)].Key;
		BfCustomGrid.Visibility = ((!(key == "custom")) ? Visibility.Collapsed : Visibility.Visible);
		BfOrientRow.Visibility = ((key == "keep") ? Visibility.Collapsed : Visibility.Visible);
	}

	private void BfLoadFillUi()
	{
		BorderFillSettings borderFillSettings = BfActiveFill();
		_bfSuppress = true;
		try
		{
			BfScopeAll.Appearance = (_bfScopeThis ? ControlAppearance.Secondary : ControlAppearance.Primary);
			BfScopeThis.Appearance = ((!_bfScopeThis) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			BfScopeThis.IsEnabled = _bfItems.Count > 0;
			bool flag = _bfSelected >= 0 && _bfSelected < _bfOwn.Count && _bfOwn[_bfSelected] != null;
			BfScopeNote.Visibility = ((!(_bfScopeThis | flag)) ? Visibility.Collapsed : Visibility.Visible);
			BfScopeNote.Text = (_bfScopeThis ? $"Editing page {_bfSelected + 1} only — the border fill and trim below belong to this page." : $"Page {_bfSelected + 1} has its own border rule — pick “This page” to see it.");
			BfResetPageBtn.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			System.Windows.Controls.ComboBox bfFillCombo = BfFillCombo;
			bfFillCombo.SelectedIndex = borderFillSettings.Fill switch
			{
				"solid" => 1, 
				"gradient" => 2, 
				"mirror" => 3, 
				_ => 0, 
			};
			BfSmoothSlider.Value = Math.Clamp(borderFillSettings.Smooth, 0.0, 100.0);
			BfSmoothLabel.Text = ((int)Math.Round(borderFillSettings.Smooth)).ToString();
			BfColor1Box.Text = borderFillSettings.Color1;
			BfColor2Box.Text = borderFillSettings.Color2;
			BfGradDirCombo.SelectedIndex = Math.Clamp(borderFillSettings.GradientDir, 0, 2);
			bool flag2 = Math.Abs(borderFillSettings.TrimTopMm - borderFillSettings.TrimBottomMm) < 0.001 && Math.Abs(borderFillSettings.TrimTopMm - borderFillSettings.TrimLeftMm) < 0.001 && Math.Abs(borderFillSettings.TrimTopMm - borderFillSettings.TrimRightMm) < 0.001;
			BfTrimSameCheck.IsChecked = flag2;
			BfTrimAllBox.Value = BfShow(borderFillSettings.TrimTopMm);
			BfTrimTBox.Value = BfShow(borderFillSettings.TrimTopMm);
			BfTrimBBox.Value = BfShow(borderFillSettings.TrimBottomMm);
			BfTrimLBox.Value = BfShow(borderFillSettings.TrimLeftMm);
			BfTrimRBox.Value = BfShow(borderFillSettings.TrimRightMm);
			BfTrimOneGrid.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
			BfTrimFourGrid.Visibility = (flag2 ? Visibility.Collapsed : Visibility.Visible);
			BfRefreshFillUi();
			BfPaintSwatches();
		}
		finally
		{
			_bfSuppress = false;
		}
	}

	private void BfRefreshFillUi()
	{
		int selectedIndex = BfFillCombo.SelectedIndex;
		BfSmoothRow.Visibility = ((selectedIndex != 0) ? Visibility.Collapsed : Visibility.Visible);
		StackPanel bfColorRows = BfColorRows;
		bool flag = (uint)(selectedIndex - 1) <= 1u;
		bfColorRows.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		BfGradientRows.Visibility = ((selectedIndex != 2) ? Visibility.Collapsed : Visibility.Visible);
		if ((uint)(selectedIndex - 1) <= 1u)
		{
			BfEnsurePalette();
		}
	}

	private void BfReadGlobal()
	{
		_bfGlobal.Size = BorderFit.Sizes[Math.Clamp(BfSizeCombo.SelectedIndex, 0, BorderFit.Sizes.Length - 1)].Key;
		_bfGlobal.CustomWMm = Math.Clamp(BfMm(BfWBox.Value), 1.0, 5000.0);
		_bfGlobal.CustomHMm = Math.Clamp(BfMm(BfHBox.Value), 1.0, 5000.0);
		_bfGlobal.BorderMm = Math.Clamp(BfMm(BfBorderBox.Value), 0.0, 500.0);
		_bfGlobal.CutMarks = BfMarksCheck.IsChecked == true;
	}

	private void BfGlobalEdited(bool refit)
	{
		if (!_bfSuppress)
		{
			BfReadGlobal();
			BfSchedulePreview(refit);
		}
	}

	private void BfSetOrientation(string o)
	{
		_bfGlobal.Orientation = o;
		BfOrientAuto.Appearance = ((!(o == "auto")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		BfOrientPortrait.Appearance = ((!(o == "portrait")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		BfOrientLandscape.Appearance = ((!(o == "landscape")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		BfSchedulePreview(refit: true);
	}

	private void BfReadFill()
	{
		BorderFillSettings borderFillSettings = BfActiveFill();
		BorderFillSettings borderFillSettings2 = borderFillSettings;
		borderFillSettings2.Fill = BfFillCombo.SelectedIndex switch
		{
			1 => "solid", 
			2 => "gradient", 
			3 => "mirror", 
			_ => "match", 
		};
		borderFillSettings.Smooth = Math.Clamp(BfSmoothSlider.Value, 0.0, 100.0);
		borderFillSettings.Color1 = BfCleanHex(BfColor1Box.Text);
		borderFillSettings.Color2 = BfCleanHex(BfColor2Box.Text);
		borderFillSettings.GradientDir = Math.Clamp(BfGradDirCombo.SelectedIndex, 0, 2);
		if (BfTrimSameCheck.IsChecked == true)
		{
			double num = Math.Clamp(BfMm(BfTrimAllBox.Value), 0.0, 500.0);
			double num2 = (borderFillSettings.TrimRightMm = num);
			double num4 = (borderFillSettings.TrimLeftMm = num2);
			double trimTopMm = (borderFillSettings.TrimBottomMm = num4);
			borderFillSettings.TrimTopMm = trimTopMm;
		}
		else
		{
			borderFillSettings.TrimTopMm = Math.Clamp(BfMm(BfTrimTBox.Value), 0.0, 500.0);
			borderFillSettings.TrimBottomMm = Math.Clamp(BfMm(BfTrimBBox.Value), 0.0, 500.0);
			borderFillSettings.TrimLeftMm = Math.Clamp(BfMm(BfTrimLBox.Value), 0.0, 500.0);
			borderFillSettings.TrimRightMm = Math.Clamp(BfMm(BfTrimRBox.Value), 0.0, 500.0);
		}
		BfRebuildListTags();
	}

	private void BfResetPage()
	{
		if (_bfSelected >= 0 && _bfSelected < _bfOwn.Count)
		{
			_bfOwn[_bfSelected] = null;
			_bfScopeThis = false;
			BfLoadFillUi();
			BfRebuildListTags();
			BfSchedulePreview();
		}
	}

	private static string BfCleanHex(string? s)
	{
		s = (s ?? "").Trim();
		if (s.Length == 0)
		{
			return "";
		}
		if (!BorderFit.TryParseHex(s, out (float, float, float) c))
		{
			if (!s.StartsWith('#'))
			{
				return "#" + s;
			}
			return s;
		}
		return BorderFit.Hex(c);
	}

	private void BfRebuildListTags()
	{
		for (int i = 0; i < BfList.Children.Count && i < _bfOwn.Count; i++)
		{
			if (BfList.Children[i] is Border { Child: Grid child } && child.Children.Count > 1 && child.Children[1] is System.Windows.Controls.TextBlock textBlock)
			{
				textBlock.Text = ((_bfOwn[i] == null) ? "" : "own rule");
				textBlock.Visibility = ((_bfOwn[i] == null) ? Visibility.Collapsed : Visibility.Visible);
			}
		}
	}

	private void BfTrimLayoutChanged()
	{
		if (!_bfSuppress)
		{
			bool valueOrDefault = BfTrimSameCheck.IsChecked == true;
			_bfSuppress = true;
			if (valueOrDefault)
			{
				BfTrimAllBox.Value = BfTrimTBox.Value;
			}
			else
			{
				NumericBox bfTrimTBox = BfTrimTBox;
				NumericBox bfTrimBBox = BfTrimBBox;
				NumericBox bfTrimLBox = BfTrimLBox;
				double? num = (BfTrimRBox.Value = BfTrimAllBox.Value);
				double? num2 = (bfTrimLBox.Value = num);
				double? value2 = (bfTrimBBox.Value = num2);
				bfTrimTBox.Value = value2;
			}
			_bfSuppress = false;
			BfTrimOneGrid.Visibility = ((!valueOrDefault) ? Visibility.Collapsed : Visibility.Visible);
			BfTrimFourGrid.Visibility = (valueOrDefault ? Visibility.Collapsed : Visibility.Visible);
			BfReadFill();
			BfPaletteFor(-1);
			BfSchedulePreview();
		}
	}

	private void BfSetScope(bool thisPage)
	{
		if (thisPage && _bfSelected < 0)
		{
			return;
		}
		_bfScopeThis = thisPage;
		if (!thisPage && _bfSelected >= 0 && _bfSelected < _bfOwn.Count)
		{
			BorderFillSettings borderFillSettings = _bfOwn[_bfSelected];
			if (borderFillSettings != null && borderFillSettings.SameAs(_bfGlobal.Fill))
			{
				_bfOwn[_bfSelected] = null;
			}
		}
		BfLoadFillUi();
		BfRebuildListTags();
	}

	private void BfUnitChanged()
	{
		if (IsLoaded || _ready)
		{
			BfLoadUi();
		}
	}

	private void BfPaletteFor(int idx)
	{
		if (idx < 0)
		{
			_bfPalette = null;
			_bfPaletteFor = -1;
		}
	}

	private async void BfEnsurePalette()
	{
		if (_bfSelected < 0 || _bfSelected >= _bfItems.Count)
		{
			BfPaletteRow.Children.Clear();
			return;
		}
		if (_bfPalette != null && _bfPaletteFor == _bfSelected)
		{
			BfBuildPalette();
			return;
		}
		BorderFit.Item it = _bfItems[_bfSelected];
		BorderFillSettings f = BfActiveFill().Clone();
		int want = _bfSelected;
		try
		{
			BorderFit.EdgePalette bfPalette = await Task.Run(() => BorderFit.Sample(it, f));
			if (_bfMode && want == _bfSelected)
			{
				_bfPalette = bfPalette;
				_bfPaletteFor = want;
				BfBuildPalette();
			}
		}
		catch
		{
		}
	}

	private void BfBuildPalette()
	{
		BfPaletteRow.Children.Clear();
		if (_bfPalette == null)
		{
			return;
		}
		(string, string)[] array = new (string, string)[7]
		{
			(_bfPalette.Dominant, "Main edge colour"),
			(_bfPalette.Top, "Top edge"),
			(_bfPalette.Bottom, "Bottom edge"),
			(_bfPalette.Left, "Left edge"),
			(_bfPalette.Right, "Right edge"),
			("#FFFFFF", "White"),
			("#000000", "Black")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string, string) tuple = array[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			if (BorderFit.TryParseHex(item, out (float, float, float) c))
			{
				Border border = new Border
				{
					Width = 26.0,
					Height = 26.0,
					CornerRadius = new CornerRadius(7.0),
					Margin = new Thickness(0.0, 0.0, 6.0, 6.0),
					Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)c.Item1, (byte)c.Item2, (byte)c.Item3)),
					BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(51, 0, 0, 0)),
					BorderThickness = new Thickness(1.0),
					Cursor = System.Windows.Input.Cursors.Hand,
					ToolTip = item2 + "  " + item + "  —  click: first colour · right-click: second colour"
				};
				string h = item;
				border.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
				{
					BfColor1Box.Text = h;
					e.Handled = true;
				};
				border.MouseRightButtonDown += (object _, MouseButtonEventArgs e) =>
				{
					BfColor2Box.Text = h;
					e.Handled = true;
				};
				BfPaletteRow.Children.Add(border);
			}
		}
	}

	private void BfPaintSwatches()
	{
		BfSwatch1.Background = (BorderFit.TryParseHex(BfColor1Box.Text, out (float, float, float) c) ? new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)c.Item1, (byte)c.Item2, (byte)c.Item3)) : BfAutoBrush());
		BfSwatch2.Background = (BorderFit.TryParseHex(BfColor2Box.Text, out (float, float, float) c2) ? new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)c2.Item1, (byte)c2.Item2, (byte)c2.Item3)) : BfAutoBrush());
		BfSwatch1.ToolTip = ((BfColor1Box.Text.Trim().Length == 0) ? "Automatic — the design's main edge colour" : BfColor1Box.Text);
		BfSwatch2.ToolTip = ((BfColor2Box.Text.Trim().Length == 0) ? "Automatic — the opposite edge's colour" : BfColor2Box.Text);
	}

	private static System.Windows.Media.Brush BfAutoBrush()
	{
		return new LinearGradientBrush(System.Windows.Media.Color.FromRgb(224, 224, 230), System.Windows.Media.Color.FromRgb(byte.MaxValue, byte.MaxValue, byte.MaxValue), 45.0);
	}

	private void BfStartPick(int which)
	{
		if (PreviewImage.Source == null)
		{
			StatusText.Text = "Add a design first, then pick a colour from its preview.";
			return;
		}
		_bfPick = ((_bfPick != which) ? which : 0);
		PreviewScroll.Cursor = ((_bfPick != 0) ? System.Windows.Input.Cursors.Cross : null);
		BfPick1Btn.Appearance = ((_bfPick != 1) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		BfPick2Btn.Appearance = ((_bfPick != 2) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		StatusText.Text = ((_bfPick != 0) ? "Click anywhere on the preview to take that colour  ·  Esc cancels" : "");
	}

	private void BfEndPick()
	{
		if (_bfPick != 0)
		{
			_bfPick = 0;
			PreviewScroll.Cursor = null;
			BfPick1Btn.Appearance = ControlAppearance.Secondary;
			BfPick2Btn.Appearance = ControlAppearance.Secondary;
		}
	}

	private bool BfPickAt(MouseButtonEventArgs e)
	{
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_00f0: Unknown result type (might be due to invalid IL or missing references)
		if (_bfPick == 0 || !(PreviewImage.Source is BitmapSource bitmapSource))
		{
			return false;
		}
		Point position = e.GetPosition(PreviewImage);
		if (position.X < 0.0 || position.Y < 0.0 || position.X >= PreviewImage.ActualWidth || position.Y >= PreviewImage.ActualHeight)
		{
			return false;
		}
		int num = Math.Clamp((int)(position.X / PreviewImage.ActualWidth * (double)bitmapSource.PixelWidth), 0, bitmapSource.PixelWidth - 1);
		int num2 = Math.Clamp((int)(position.Y / PreviewImage.ActualHeight * (double)bitmapSource.PixelHeight), 0, bitmapSource.PixelHeight - 1);
		try
		{
			FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(bitmapSource, PixelFormats.Bgra32, null, 0.0);
			byte[] array = new byte[4];
			formatConvertedBitmap.CopyPixels(new Int32Rect(num, num2, 1, 1), array, 4, 0);
			string text = $"#{array[2]:X2}{array[1]:X2}{array[0]:X2}";
			if (_bfPick == 1)
			{
				BfColor1Box.Text = text;
			}
			else
			{
				BfColor2Box.Text = text;
			}
			StatusText.Text = "Picked " + text;
		}
		catch (Exception ex)
		{
			StatusText.Text = "Could not read that colour: " + ex.Message;
		}
		BfEndPick();
		return true;
	}

	private void BfSchedulePreview(bool refit = false)
	{
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0047: Expected Obj, but got Unknown
		if (refit)
		{
			_fitOnNextRender = true;
		}
		if (!_ready || _suppress || !_bfMode)
		{
			return;
		}
		if (_bfTimer == null)
		{
			_bfTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(320L)
			};
			_bfTimer.Tick += (object? _, EventArgs _) =>
			{
				_bfTimer.Stop();
				BfRenderPreview();
			};
		}
		_bfTimer.Stop();
		_bfTimer.Start();
	}

	private async void BfRenderPreview()
	{
		if (!_bfMode)
		{
			return;
		}
		if (_bfSelected < 0 || _bfSelected >= _bfItems.Count)
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			_bfPlan = null;
			PreviewBox.Width = double.NaN;
			PreviewBox.Height = double.NaN;
			PreviewHint.Visibility = Visibility.Visible;
			ExportBtn.IsEnabled = false;
			SyncSheetShadow();
			BfReadoutBox.Visibility = Visibility.Collapsed;
			StatusText.Text = "Border Fit — add designs";
			SheetLabel.Text = "—";
			Wpf.Ui.Controls.Button prevBtn = PrevBtn;
			bool isEnabled = (NextBtn.IsEnabled = false);
			prevBtn.IsEnabled = isEnabled;
			return;
		}
		BorderFit.Item it = _bfItems[_bfSelected];
		BorderFitSettings s = _bfGlobal.Clone();
		BorderFillSettings f = BfFillFor(_bfSelected).Clone();
		int seq = ++_bfPreviewSeq;
		string png = TempFiles.In($"sunder_bf_{seq}.png");
		TempPrev(ref _bfPrevPng, png);
		_bfBusy = true;
		StatusText.Text = "Border Fit — building the preview…";
		try
		{
			var (plan, text) = await Task.Run(() =>
			{
				try
				{
					BorderFit.Plan item = BorderFit.MakePlan(it, s, f);
					BorderFit.RenderPreviewPng(it, s, f, 110, png);
					return ((BorderFit.Plan, string))(item, null);
				}
				catch (Exception ex2)
				{
					return ((BorderFit.Plan, string))(null, ex2.Message);
				}
			});
			if (!_bfMode || seq != _bfPreviewSeq)
			{
				return;
			}
			if (plan == null || !File.Exists(png))
			{
				StatusText.Text = "Border Fit preview: " + (text ?? "no image");
				BfReadout.Text = "⚠ " + (text ?? "The page could not be built.");
				BfReadoutBox.Visibility = Visibility.Visible;
				ExportBtn.IsEnabled = false;
				return;
			}
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
			bitmapImage.UriSource = new Uri(png);
			bitmapImage.EndInit();
			((Freezable)bitmapImage).Freeze();
			PreviewImage.Source = bitmapImage;
			_previewActualW = (double)bitmapImage.PixelWidth * 96.0 / 110.0;
			_previewActualH = (double)bitmapImage.PixelHeight * 96.0 / 110.0;
			_layout = new List<PlacedPage>();
			_bfPlan = plan;
			PreviewHint.Visibility = Visibility.Collapsed;
			SyncSheetShadow();
			ApplyZoom();
			if (_fitOnNextRender)
			{
				_fitOnNextRender = false;
				ZoomToFit();
			}
			ExportBtn.IsEnabled = true;
			double designX = plan.DesignX;
			double designY = plan.DesignY;
			double num = plan.PageW - plan.DesignX - plan.DesignW;
			double num2 = plan.PageH - plan.DesignY - plan.DesignH;
			string value = Units.Suffix(_unit);
			string text2 = ((Math.Abs(designX - num) < 0.05 && Math.Abs(designY - num2) < 0.05 && Math.Abs(designX - designY) < 0.05) ? $"border {F(designX)} {value} all round" : $"border {F(designY)} top · {F(num2)} bottom · {F(designX)} left · {F(num)} right {value}");
			string text3 = ((_bfOwn[_bfSelected] == null) ? "" : "  ·  this page has its own rule");
			BfReadout.Text = $"{it.Label}\nPage {F(plan.PageW)} × {F(plan.PageH)} {value}  ·  design {F(plan.DesignW)} × {F(plan.DesignH)} {value}" + ((Math.Abs(plan.Scale - 1.0) > 0.0005) ? $" ({plan.Scale * 100.0:0.#} %)" : "") + "\n" + text2 + text3;
			BfReadoutBox.Visibility = Visibility.Visible;
			StatusText.Text = $"Border Fit  ·  {_bfItems.Count} page(s)  ·  the preview is the file";
			SheetLabel.Text = $"Page {_bfSelected + 1} of {_bfItems.Count}";
			PrevBtn.IsEnabled = _bfSelected > 0;
			NextBtn.IsEnabled = _bfSelected < _bfItems.Count - 1;
		}
		catch (Exception ex)
		{
			StatusText.Text = "Border Fit preview error: " + ex.Message;
		}
		finally
		{
			_bfBusy = false;
		}
		string F(double mm)
		{
			return Units.FromMm(mm, _unit).ToString((_unit == LengthUnit.Inch) ? "0.##" : "0.#");
		}
	}

	private void BfDrawGuide()
	{
		OverlayCanvas.Children.Clear();
		if (_bfPlan != null && PreviewImage.Source != null && BfGuideCheck.IsChecked == true)
		{
			double num = PreviewBox.Width / _bfPlan.PageW;
			double num2 = PreviewBox.Height / _bfPlan.PageH;
			if (!double.IsNaN(num) && !double.IsInfinity(num) && !(num <= 0.0))
			{
				Border border = new Border
				{
					Width = Math.Max(1.0, _bfPlan.DesignW * num),
					Height = Math.Max(1.0, _bfPlan.DesignH * num2),
					BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(204, 224, 30, 156)),
					BorderThickness = new Thickness(1.0),
					IsHitTestVisible = false
				};
				System.Windows.Shapes.Rectangle element = new System.Windows.Shapes.Rectangle
				{
					Width = border.Width,
					Height = border.Height,
					Stroke = new SolidColorBrush(System.Windows.Media.Color.FromArgb(byte.MaxValue, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
					StrokeThickness = 1.0,
					StrokeDashArray = new DoubleCollection { 4.0, 4.0 },
					IsHitTestVisible = false
				};
				Canvas.SetLeft(border, _bfPlan.DesignX * num);
				Canvas.SetTop(border, _bfPlan.DesignY * num2);
				Canvas.SetLeft(element, _bfPlan.DesignX * num);
				Canvas.SetTop(element, _bfPlan.DesignY * num2);
				OverlayCanvas.Children.Add(border);
				OverlayCanvas.Children.Add(element);
			}
		}
	}

	private async void BfExport()
	{
		if (_bfItems.Count == 0)
		{
			StatusText.Text = "Add designs first.";
			return;
		}
		AppSettings appSettings = AppSettingsStore.Load();
		string text = appSettings.FilePrefix + System.IO.Path.GetFileNameWithoutExtension(_bfItems[0].Path) + "_border" + appSettings.FileSuffix;
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			Filter = "PDF files (*.pdf)|*.pdf",
			Title = ((_bfItems.Count == 1) ? "Save the page" : $"Save {_bfItems.Count} pages as one PDF"),
			FileName = text + ".pdf"
		};
		saveFileDialog.Beside(_bfItems[0].Path);
		if (!OutputFile.Pick(this, saveFileDialog))
		{
			return;
		}
		string outPath = saveFileDialog.FileName;
		List<BorderFit.Item> items = _bfItems.ToList();
		List<BorderFillSettings> fills = _bfOwn.Select((BorderFillSettings o, int i) => (o ?? _bfGlobal.Fill).Clone()).ToList();
		BorderFitSettings s = _bfGlobal.Clone();
		ExportBtn.IsEnabled = false;
		Progress<string> busy = new Progress<string>((string t) =>
		{
			StatusText.Text = "Border Fit — " + t;
		});
		JobMeter job = JobMeter.Start("borderfit", "export", null, items.Count);
		try
		{
			await Task.Run(() =>
			{
				job.Describe(FileProps.Of(items[0].Path));
				BorderFit.Export(items, s, (int i) => fills[i], outPath, busy);
				Watermark.ApplyPdfIfDemo(outPath);
			});
			StatusText.Text = $"Border Fit done · {items.Count} page(s) → {outPath}";
			Telemetry.Log("export", "borderfit", $"{items.Count} pages · {s.Size} · border {s.BorderMm:0.#} · {s.Fill.Fill}");
			job.Finish(ok: true, "", items.Count, SizeMbOf(outPath), $"{s.Size} · border {s.BorderMm:0.#}");
			try
			{
				Process.Start(new ProcessStartInfo(outPath)
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = ((ex is OutOfMemoryException) ? Machine.OutOfMemoryText("making the pages") : OutputFile.Explain(ex, "Border Fit failed: "));
			Telemetry.Error("borderfit", "export: " + ex.Message);
			job.Finish(ok: false, ex.Message);
		}
		finally
		{
			ExportBtn.IsEnabled = true;
		}
	}

	private Preset BfCapturePreset(string name)
	{
		BfReadGlobal();
		return new Preset
		{
			Name = name,
			Kind = "border",
			Border = _bfGlobal.Clone(),
			Unit = (int)_unit
		};
	}

	internal void BfApplyPreset(Preset p)
	{
		if (!_bfMode)
		{
			SetBorderMode(on: true);
		}
		_bfGlobal = (p.Border ?? new BorderFitSettings()).Clone();
		_bfScopeThis = false;
		BfPaletteFor(-1);
		BfLoadUi();
		BfSchedulePreview(refit: true);
	}

	private bool CloseModuleFiles()
	{
		if (ImposeTab)
		{
			return false;
		}
		if (_sbMode)
		{
			if (_sbBusy)
			{
				StatusText.Text = "Side Binding is saving — close when it has finished.";
				return true;
			}
			_sbItems.Clear();
			_sbSel = 0;
			_sbLastOut = null;
			_sbGen++;
			SbRecompute();
			SbSchedulePreview(now: true);
			StatusText.Text = "Side Binding — closed. Add the next book.";
		}
		else if (_bfMode)
		{
			_bfItems.Clear();
			_bfOwn.Clear();
			_bfSelected = -1;
			_bfScopeThis = false;
			BfRebuildList();
			BfPaletteFor(-1);
			BfSchedulePreview(refit: true);
			StatusText.Text = "Border Fit — closed. Add the next design.";
		}
		else if (_afMode)
		{
			_afFiles.Clear();
			_afSelected = -1;
			AfRebuildList();
			AfSchedulePreview();
			StatusText.Text = "AI Fix — closed. Add the next design.";
		}
		else if (_shMode)
		{
			if (_shRunning)
			{
				StatusText.Text = "Shrink is running — cancel it first, or close when it has finished.";
				return true;
			}
			_shFiles.Clear();
			ShrinkRebuildList();
			ShrinkRecompute();
		}
		else if (_pdfMode)
		{
			_pdfFiles.Clear();
			PdfRebuildList();
			PdfRecompute();
			StatusText.Text = "PDF Tools — closed. Add the next files.";
		}
		else if (_plMode)
		{
			_plRows.Clear();
			PlateList.Children.Clear();
			PlateRecompute();
		}
		else if (_gangMode)
		{
			_gangRows.Clear();
			GangList.Children.Clear();
			GangRecompute();
		}
		else if (_peMode)
		{
			_pePath = null;
			_pePageCount = 0;
			_pePage = 0;
			_peObjs.Clear();
			_peTextMap.Clear();
			_peImgMap.Clear();
			_peMapToken++;
			PeSelect(null);
			PeRefresh();
			StatusText.Text = "PDF Editor — closed. Open the next PDF.";
		}
		else if (_pcMode)
		{
			if (_pcFixing)
			{
				StatusText.Text = "Press Check is saving the press-ready copy — close when it has finished.";
				return true;
			}
			_pcPath = null;
			_pcPages = 0;
			_pcPage = 0;
			_pcReport = null;
			_pcInk.Clear();
			_pcGen++;
			PressRefresh();
		}
		else
		{
			if (!_vdpMode)
			{
				return true;
			}
			VdpClearTemplate();
		}
		return true;
	}

	internal int OpenCountForAudit()
	{
		if (!_sbMode)
		{
			if (!_bfMode)
			{
				if (!_afMode)
				{
					if (!_shMode)
					{
						if (!_pdfMode)
						{
							if (!_plMode)
							{
								if (!_gangMode)
								{
									if (!_peMode)
									{
										if (!_pcMode)
										{
											if (!_vdpMode)
											{
												return (_sourceForm != null) ? 1 : 0;
											}
											return (_vdpTemplatePath != null) ? 1 : 0;
										}
										return (_pcPath != null) ? 1 : 0;
									}
									return (_pePath != null) ? 1 : 0;
								}
								return _gangRows.Count;
							}
							return _plRows.Count;
						}
						return _pdfFiles.Count;
					}
					return _shFiles.Count;
				}
				return _afFiles.Count;
			}
			return _bfItems.Count;
		}
		return _sbItems.Count;
	}

	private void SetEstimateMode(bool on)
	{
		_estMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			_estRates = EstimateStore.LoadRates();
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			PreviewBox.Width = double.NaN;
			PreviewBox.Height = double.NaN;
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Collapsed;
			EstView.Visibility = Visibility.Visible;
			EstReloadHistory();
			EstSetEasy(_ezMode);
		}
	}

	private void EstScheduleRecompute()
	{
		if (_ready && !_estSuppress && _estMode)
		{
			_estFrozen = false;
			_estEdits.Clear();
			_estRemoved.Clear();
			EstRecompute();
		}
	}

	private void EstRecompute()
	{
		if (!_estMode || !_ready)
		{
			return;
		}
		bool flag = EstProdBox.Appearance == ControlAppearance.Primary;
		if (!_ezMode)
		{
			EstCatInputs.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
			EstBoxInputs.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		}
		List<SheetSizeIn> list = EstSheetChoices();
		EstBuildSheetCards(list, flag);
		if (_estSheetIndex >= list.Count)
		{
			_estSheetIndex = 0;
		}
		SheetSizeIn sheet = ((list.Count > 0) ? list[_estSheetIndex] : new SheetSizeIn(18.0, 23.0));
		if (_estFrozen)
		{
			EstRenderLines();
			return;
		}
		List<QuoteLine> list2 = (flag ? EstBoxLines(sheet) : EstBookLines(sheet));
		foreach (QuoteLine item in list2)
		{
			if (_estEdits.TryGetValue(item.Key, out (double?, double?) value))
			{
				double? num;
				(num, _) = value;
				if (num.HasValue)
				{
					double valueOrDefault = num.GetValueOrDefault();
					item.Qty = valueOrDefault;
					item.Overridden = true;
				}
				num = value.Item2;
				if (num.HasValue)
				{
					double valueOrDefault2 = num.GetValueOrDefault();
					item.Rate = valueOrDefault2;
					item.Overridden = true;
				}
			}
			item.Amount = Math.Round(item.Qty * item.Rate, 0);
		}
		_estLines = list2.Where((QuoteLine l) => !_estRemoved.Contains(l.Key)).ToList();
		_estLines.AddRange(_estExtra);
		EstRenderLines();
	}

	private List<SheetSizeIn> EstSheetChoices()
	{
		List<SheetSizeIn> list = EstimateMath.MachineSheets.Select(((SheetSizeIn Sheet, string Parent, int Cut) m) => m.Sheet).ToList();
		if (double.TryParse(EstCustomW.Text, out var result) && double.TryParse(EstCustomH.Text, out var result2) && result >= 5.0 && result2 >= 5.0 && result <= 60.0 && result2 <= 60.0)
		{
			list.Add(new SheetSizeIn(result, result2));
		}
		return list;
	}

	private static QuoteLine L(string section, string key, string label, double qty, double rate, string detail = "")
	{
		return new QuoteLine
		{
			Section = section,
			Key = key,
			Label = label,
			Qty = qty,
			Rate = rate,
			Detail = detail,
			Amount = Math.Round(qty * rate, 0)
		};
	}

	private List<QuoteLine> EstBookLines(SheetSizeIn sheet)
	{
		List<QuoteLine> list = new List<QuoteLine>();
		(double W, double H) tuple = EstPageSizeMm();
		double item = tuple.W;
		double item2 = tuple.H;
		int pages = (int)(EstPagesBox.Value ?? 16.0);
		int num = Math.Max(1, (int)(EstQtyBox.Value ?? 1000.0));
		int num2 = ((EstCol2.Appearance == ControlAppearance.Primary) ? 2 : ((EstCol1.Appearance == ControlAppearance.Primary) ? 1 : 4));
		int num3 = (int)(EstWastageBox.Value ?? ((double)_estRates.DefaultWastageSheets));
		bool flag = EstBindPerfect.Appearance == ControlAppearance.Primary;
		bool flag2 = EstCoverCombo.SelectedIndex == 1;
		string text = (EstInnerBrand.SelectedItem as string) ?? "Sunshine";
		string text2 = (EstCoverBrand.SelectedItem as string) ?? "Art Paper";
		EstimateMath.BookletPlan bookletPlan = EstimateMath.PlanBooklet(item, item2, pages, num, sheet);
		if (!bookletPlan.Fits)
		{
			list.Add(L("Inner Pages", "err", "Page does not fit this sheet — pick a bigger sheet", 0.0, 0.0));
			return list;
		}
		int num4 = bookletPlan.Forms * 2 * num2;
		list.Add(L("Inner Pages", "in:plates", "Plates (CTP)", num4, _estRates.PlateEach, $"{bookletPlan.Forms} forms × 2 sides × {num2} colour"));
		int num5 = bookletPlan.Forms * 2;
		double rate = Math.Max(_estRates.PrintMinimum, (double)EstimateMath.BilledThousands(num) * _estRates.PrintRate(num2));
		list.Add(L("Inner Pages", "in:print", $"Printing — {num2} colour", num5, rate, $"{EstimateMath.BilledThousands(num)} × 1000 imp @ ₹{_estRates.PrintRate(num2):0.##}/1000 per pass (min ₹{_estRates.PrintMinimum:0}, wastage free)"));
		PaperRow paperRow = EstimateMath.PickPaper(_estRates.Papers, text, EstGsm(), sheet);
		double rate2 = ((paperRow == null) ? 0.0 : EstimateMath.MachineSheetRate(paperRow, sheet));
		list.Add(L("Inner Pages", "in:paper", $"Paper — {text} {paperRow?.Gsm ?? EstGsm():0} GSM", bookletPlan.JobSheets + num3, rate2, (paperRow == null) ? "no matching row in the paper price list" : $"{bookletPlan.JobSheets} + {num3} wastage · from {paperRow.Parent} parent ₹{paperRow.PerParentSheetGst:0.00} (GST incl)"));
		if (EstLamCheck.IsChecked == true)
		{
			list.Add(L("Inner Pages", "in:lam", "Lamination — inner", bookletPlan.JobSheets, _estRates.LamPerSheet.TryGetValue(sheet.Key, out var value) ? value : 1.5, "per sheet, one side"));
		}
		if (flag2)
		{
			int num6 = Math.Max(1, EstimateMath.UpsOnSheet(item * 2.0, item2, sheet));
			int num7 = (int)Math.Ceiling((double)num / (double)num6);
			int num8 = Math.Max(50, num3 / 2);
			list.Add(L("Cover Page", "cv:plates", "Plates (CTP)", num2, _estRates.PlateEach, "1 set, work & turn"));
			double rate3 = Math.Max(_estRates.PrintMinimum, (double)EstimateMath.BilledThousands(num7) * _estRates.PrintRate(num2));
			list.Add(L("Cover Page", "cv:print", $"Printing — {num2} colour", 1.0, rate3, $"{EstimateMath.BilledThousands(num7)} × 1000 imp @ ₹{_estRates.PrintRate(num2):0.##}/1000"));
			PaperRow paperRow2 = EstimateMath.PickPaper(_estRates.Papers, text2, EstCoverGsmVal(), sheet);
			double rate4 = ((paperRow2 == null) ? 0.0 : EstimateMath.MachineSheetRate(paperRow2, sheet));
			list.Add(L("Cover Page", "cv:paper", $"Paper — {text2} {paperRow2?.Gsm ?? EstCoverGsmVal():0} GSM", num7 + num8, rate4, (paperRow2 == null) ? "no matching row in the paper price list" : $"{num7} + {num8} wastage · {num6} covers/sheet · from {paperRow2.Parent} ₹{paperRow2.PerParentSheetGst:0.00}"));
			if (EstCoverLam.IsChecked == true)
			{
				list.Add(L("Cover Page", "cv:lam", "Lamination — cover", num7, _estRates.LamPerSheet.TryGetValue(sheet.Key, out var value2) ? value2 : 1.5, "per sheet, one side"));
			}
		}
		list.Add(L("Binding & Finishing", "fin:bind", flag ? "Perfect binding" : "Centre-pin binding", num, flag ? _estRates.PerfectPerBook : _estRates.CentrePinPerBook, "per book"));
		EstAddDesignLine(list);
		return list;
	}

	private (double W, double H) EstPageSizeMm()
	{
		return EstCatSize.SelectedIndex switch
		{
			0 => (W: 210.0, H: 297.0), 
			1 => (W: 148.0, H: 210.0), 
			2 => (W: 216.0, H: 279.0), 
			_ => (W: Math.Max(30.0, EstPageW.Value ?? 210.0), H: Math.Max(30.0, EstPageH.Value ?? 297.0)), 
		};
	}

	private double EstGsm()
	{
		if (!double.TryParse((EstGsmCombo.SelectedItem as string) ?? "90", out var result))
		{
			return 90.0;
		}
		return result;
	}

	private double EstCoverGsmVal()
	{
		if (!double.TryParse((EstCoverGsm.SelectedItem as string) ?? "300", out var result))
		{
			return 300.0;
		}
		return result;
	}

	private List<QuoteLine> EstBoxLines(SheetSizeIn sheet)
	{
		List<QuoteLine> list = new List<QuoteLine>();
		double blankWmm = EstBlankW.Value ?? 200.0;
		double blankHmm = EstBlankH.Value ?? 150.0;
		int num = Math.Max(1, (int)(EstBoxQty.Value ?? 1000.0));
		double num2 = (double.TryParse((EstBoxGsm.SelectedItem as string) ?? "300", out var result) ? result : 300.0);
		int num3 = (int)(EstBoxWastage.Value ?? ((double)_estRates.DefaultWastageSheets));
		(int Ups, int JobSheets, bool Fits) tuple = EstimateMath.PlanBox(blankWmm, blankHmm, num, sheet);
		var (value, num4, _) = tuple;
		if (!tuple.Fits)
		{
			list.Add(L("Printing & Board", "err", "Blank does not fit this sheet — pick a bigger sheet", 0.0, 0.0));
			return list;
		}
		PaperRow paperRow = EstimateMath.PickPaper(_estRates.Papers, "Art Card", num2, sheet) ?? EstimateMath.PickPaper(_estRates.Papers, "Art Paper", num2, sheet);
		double rate = ((paperRow == null) ? 0.0 : EstimateMath.MachineSheetRate(paperRow, sheet));
		list.Add(L("Printing & Board", "bx:board", $"Board — {num2:0} GSM", num4 + num3, rate, (paperRow == null) ? "no matching row in the paper price list" : $"{num4} + {num3} wastage · {value} ups · from {paperRow.Brand} {paperRow.Parent} ₹{paperRow.PerParentSheetGst:0.00}"));
		if (EstPhPrint.IsChecked == true)
		{
			list.Add(L("Printing & Board", "bx:plates", "Plates (CTP)", 4.0, _estRates.PlateEach, "4-colour set"));
			double rate2 = Math.Max(_estRates.PrintMinimum, (double)EstimateMath.BilledThousands(num4) * _estRates.Print4CPer1000);
			list.Add(L("Printing & Board", "bx:print", "Printing — 4 colour", 1.0, rate2, $"{EstimateMath.BilledThousands(num4)} × 1000 imp @ ₹{_estRates.Print4CPer1000:0.##}/1000"));
		}
		if (EstPhLam.IsChecked == true)
		{
			list.Add(L("Binding & Finishing", "bx:lam", "Lamination", num4, _estRates.LamPerSheet.TryGetValue(sheet.Key, out var value2) ? value2 : 1.5, "per sheet"));
		}
		if (EstPhCoat.IsChecked == true)
		{
			list.Add(L("Binding & Finishing", "bx:uv", "UV coating", num4, _estRates.UvPerSheet.TryGetValue(sheet.Key, out var value3) ? value3 : 1.2, "per sheet"));
		}
		if (EstPhEmboss.IsChecked == true)
		{
			list.Add(L("Binding & Finishing", "bx:emboss", "Embossing", EstimateMath.BilledThousands(num4), _estRates.EmbossPer1000, "per 1000 sheets"));
		}
		if (EstPhLeaf.IsChecked == true)
		{
			list.Add(L("Binding & Finishing", "bx:leaf", "Foil leafing", EstimateMath.BilledThousands(num4), _estRates.LeafPer1000, "per 1000 sheets"));
		}
		if (EstPhDieMake.IsChecked == true)
		{
			list.Add(L("Binding & Finishing", "bx:diemake", "Die making", 1.0, _estRates.DieRate, "one-time die"));
		}
		if (EstPhDieCut.IsChecked == true)
		{
			list.Add(L("Binding & Finishing", "bx:diecut", "Die cutting", EstimateMath.BilledThousands(num4), _estRates.DieCutPer1000, "per 1000 sheets"));
		}
		if (EstPhPaste.IsChecked == true)
		{
			list.Add(L("Binding & Finishing", "bx:paste", "Pasting", EstimateMath.BilledThousands(num), _estRates.PastePer1000, "per 1000 boxes"));
		}
		EstAddDesignLine(list);
		return list;
	}

	private void EstAddDesignLine(List<QuoteLine> lines)
	{
		double valueOrDefault = EstDesignBox.Value.GetValueOrDefault();
		if (valueOrDefault > 0.0)
		{
			lines.Add(L("Binding & Finishing", "fin:design", "Design charges", 1.0, valueOrDefault, string.IsNullOrWhiteSpace(EstDesignNote.Text) ? "" : EstDesignNote.Text.Trim()));
		}
	}

	private void EstBuildSheetCards(List<SheetSizeIn> sheets, bool box)
	{
		EstSheetWrap.Children.Clear();
		for (int i = 0; i < sheets.Count; i++)
		{
			int idx = i;
			SheetSizeIn sheet = sheets[i];
			string text;
			if (box)
			{
				(int Ups, int JobSheets, bool Fits) tuple = EstimateMath.PlanBox(EstBlankW.Value ?? 200.0, EstBlankH.Value ?? 150.0, (int)(EstBoxQty.Value ?? 1000.0), sheet);
				int item = tuple.Ups;
				int item2 = tuple.JobSheets;
				text = (tuple.Fits ? $"{item} ups · {item2} sheets" : "does not fit");
			}
			else
			{
				(double W, double H) tuple2 = EstPageSizeMm();
				double item3 = tuple2.W;
				double item4 = tuple2.H;
				EstimateMath.BookletPlan bookletPlan = EstimateMath.PlanBooklet(item3, item4, (int)(EstPagesBox.Value ?? 16.0), (int)(EstQtyBox.Value ?? 1000.0), sheet);
				text = (bookletPlan.Fits ? $"{bookletPlan.UpsPerSide} ups/plate · {bookletPlan.PagesPerSheet} pages/sheet\n{bookletPlan.Forms} forms · {bookletPlan.JobSheets} sheets" : "does not fit");
			}
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(12.0, 9.0, 12.0, 9.0)
			};
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = sheet.ToString(),
				FontSize = 13.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = EstInk
			});
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 11.0,
				Foreground = EstGrey,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
			Border border = new Border
			{
				Background = System.Windows.Media.Brushes.White,
				CornerRadius = new CornerRadius(11.0),
				BorderThickness = new Thickness((i != _estSheetIndex) ? 1 : 2),
				BorderBrush = ((i == _estSheetIndex) ? EstAccent : EstCardEdge),
				Margin = new Thickness(0.0, 0.0, 10.0, 10.0),
				Cursor = System.Windows.Input.Cursors.Hand,
				Child = stackPanel
			};
			border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				_estSheetIndex = idx;
				EstRecompute();
			};
			EstSheetWrap.Children.Add(border);
		}
	}

	private void EstRenderLines()
	{
		EstLinesPanel.Children.Clear();
		string[] estSections = EstSections;
		foreach (string section in estSections)
		{
			List<QuoteLine> list = _estLines.Where((QuoteLine l) => l.Section == section).ToList();
			bool flag = list.Count == 0;
			if (flag)
			{
				string text = section;
				bool flag2 = ((text == "Cover Page" || text == "Printing & Board") ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				continue;
			}
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 12.0, 0.0, 4.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = section.ToUpperInvariant(),
				FontSize = 11.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = EstGrey
			};
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = "+ Add line",
				FontSize = 11.5,
				Foreground = EstAccent,
				Cursor = System.Windows.Input.Cursors.Hand
			};
			string sec = section;
			textBlock.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				EstAddExtraLine(sec);
			};
			Grid.SetColumn(element, 0);
			Grid.SetColumn(textBlock, 1);
			grid.Children.Add(element);
			grid.Children.Add(textBlock);
			EstLinesPanel.Children.Add(grid);
			EstLinesPanel.Children.Add(EstColumnCaptions());
			foreach (QuoteLine item in list)
			{
				EstLinesPanel.Children.Add(EstRow(item));
			}
		}
		EstUpdateTotal();
		ExportBtn.IsEnabled = _estLines.Any((QuoteLine x) => x.Amount > 0.0);
		StatusText.Text = "Estimate ready — qty and rate are both yours to change; + Add line for anything extra.";
	}

	private FrameworkElement EstColumnCaptions()
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 2.0),
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(84.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(16.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(84.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(96.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(26.0)
				}
			}
		};
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = "QTY",
			FontSize = 9.5,
			Foreground = EstGrey,
			TextAlignment = TextAlignment.Right
		};
		System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
		{
			Text = "RATE ₹",
			FontSize = 9.5,
			Foreground = EstGrey,
			TextAlignment = TextAlignment.Right
		};
		System.Windows.Controls.TextBlock element3 = new System.Windows.Controls.TextBlock
		{
			Text = "AMOUNT ₹",
			FontSize = 9.5,
			Foreground = EstGrey,
			TextAlignment = TextAlignment.Right
		};
		Grid.SetColumn(element, 1);
		Grid.SetColumn(element2, 3);
		Grid.SetColumn(element3, 4);
		grid.Children.Add(element);
		grid.Children.Add(element2);
		grid.Children.Add(element3);
		return grid;
	}

	private FrameworkElement EstRow(QuoteLine line)
	{
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 4.0, 0.0, 2.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(84.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(16.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(84.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(96.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(26.0)
		});
		bool extra = _estExtra.Contains(line);
		FrameworkElement element;
		if (extra)
		{
			System.Windows.Controls.TextBox nameBox = new System.Windows.Controls.TextBox
			{
				Text = line.Label,
				FontSize = 12.5,
				Padding = new Thickness(4.0, 2.0, 4.0, 2.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			nameBox.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				line.Label = nameBox.Text;
			};
			element = nameBox;
		}
		else
		{
			element = new System.Windows.Controls.TextBlock
			{
				Text = line.Label,
				FontSize = 13.0,
				FontWeight = FontWeights.Medium,
				Foreground = EstInk,
				VerticalAlignment = VerticalAlignment.Center
			};
		}
		System.Windows.Controls.TextBlock amt = new System.Windows.Controls.TextBlock
		{
			Text = (line.Qty * line.Rate).ToString("#,##0"),
			FontSize = 13.0,
			FontWeight = FontWeights.SemiBold,
			Foreground = EstInk,
			TextAlignment = TextAlignment.Right,
			VerticalAlignment = VerticalAlignment.Center
		};
		System.Windows.Controls.TextBox element2 = EstCell(line.Qty, (double v) =>
		{
			line.Qty = v;
			Edited(v, null);
		});
		System.Windows.Controls.TextBox element3 = EstCell(line.Rate, (double v) =>
		{
			line.Rate = v;
			Edited(null, v);
		});
		line.Amount = Math.Round(line.Qty * line.Rate, 0);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = "✕",
			FontSize = 12.0,
			Foreground = EstGrey,
			Cursor = System.Windows.Input.Cursors.Hand,
			TextAlignment = TextAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		textBlock.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			if (extra)
			{
				_estExtra.Remove(line);
			}
			else
			{
				_estRemoved.Add(line.Key);
			}
			EstRecompute();
		};
		System.Windows.Controls.TextBlock element4 = new System.Windows.Controls.TextBlock
		{
			Text = "×",
			FontSize = 11.0,
			Foreground = EstGrey,
			TextAlignment = TextAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid.SetColumn(element, 0);
		Grid.SetColumn(element2, 1);
		Grid.SetColumn(element4, 2);
		Grid.SetColumn(element3, 3);
		Grid.SetColumn(amt, 4);
		Grid.SetColumn(textBlock, 5);
		grid.Children.Add(element);
		grid.Children.Add(element2);
		grid.Children.Add(element4);
		grid.Children.Add(element3);
		grid.Children.Add(amt);
		grid.Children.Add(textBlock);
		stackPanel.Children.Add(grid);
		if (!string.IsNullOrWhiteSpace(line.Detail))
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = line.Detail,
				FontSize = 10.5,
				Foreground = EstGrey,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(2.0, 0.0, 0.0, 2.0)
			});
		}
		stackPanel.Children.Add(new Border
		{
			Height = 1.0,
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(238, 239, 243)),
			Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
		});
		return stackPanel;
		void Edited(double? q, double? r)
		{
			EstCellEdited(line, q, r);
			amt.Text = (line.Qty * line.Rate).ToString("#,##0");
		}
	}

	private System.Windows.Controls.TextBox EstCell(double value, Action<double> onChange)
	{
		System.Windows.Controls.TextBox box = new System.Windows.Controls.TextBox
		{
			Text = ((value % 1.0 == 0.0) ? value.ToString("0") : value.ToString("0.##")),
			FontSize = 12.5,
			TextAlignment = TextAlignment.Right,
			Padding = new Thickness(4.0, 2.0, 4.0, 2.0),
			VerticalAlignment = VerticalAlignment.Center
		};
		box.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_estSuppress && double.TryParse(box.Text, out var result))
			{
				onChange(result);
			}
		};
		return box;
	}

	private void EstCellEdited(QuoteLine line, double? qty = null, double? rate = null)
	{
		line.Overridden = true;
		if (!_estExtra.Contains(line))
		{
			(double?, double?) tuple = (_estEdits.TryGetValue(line.Key, out (double?, double?) value) ? value : (null, null));
			Dictionary<string, (double? Qty, double? Rate)> estEdits = _estEdits;
			string key = line.Key;
			double? num = qty;
			double? item;
			if (!num.HasValue)
			{
				(item, _) = tuple;
			}
			else
			{
				item = num;
			}
			estEdits[key] = (item, rate ?? tuple.Item2);
		}
		line.Amount = Math.Round(line.Qty * line.Rate, 0);
		EstUpdateTotal();
	}

	private void EstAddExtraLine(string section)
	{
		System.Windows.Controls.ContextMenu menu = new System.Windows.Controls.ContextMenu();
		SheetSizeIn sheetSizeIn = EstSheetChoices()[Math.Min(_estSheetIndex, EstSheetChoices().Count - 1)];
		Item("Custom line", 0.0);
		Item("UV — per sheet", _estRates.UvPerSheet.TryGetValue(sheetSizeIn.Key, out var value) ? value : 1.2);
		Item("Lamination — per sheet", _estRates.LamPerSheet.TryGetValue(sheetSizeIn.Key, out var value2) ? value2 : 1.5);
		Item("Gumming — per sheet", _estRates.GumPerSheet.TryGetValue(sheetSizeIn.Key, out var value3) ? value3 : 7.5);
		Item("BOPP", _estRates.Bopp);
		Item("Matt", _estRates.Matt);
		Item("Thermal", _estRates.Thermal);
		Item("Drip-off", _estRates.DripOff);
		Item("Aquash", _estRates.Aquash);
		Item("Spot UV", _estRates.SpotUv);
		Item("Full UV", _estRates.FullUv);
		Item("Die", _estRates.DieRate);
		menu.IsOpen = true;
		void Item(string label, double rate)
		{
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = label
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				_estExtra.Add(new QuoteLine
				{
					Section = section,
					Key = "extra:" + Guid.NewGuid().ToString("N").Substring(0, 6),
					Label = label,
					Qty = 1.0,
					Rate = rate,
					Overridden = true
				});
				EstRecompute();
			};
			menu.Items.Add(menuItem);
		}
	}

	private void EstUpdateTotal()
	{
		double num = _estLines.Sum((QuoteLine x) => Math.Round(x.Qty * x.Rate, 0));
		EstTotalText.Text = "₹ " + num.ToString("#,##0");
		bool flag = EstProdBox.Appearance == ControlAppearance.Primary;
		double num2 = Math.Max(1.0, flag ? (EstBoxQty.Value ?? 1.0) : (EstQtyBox.Value ?? 1.0));
		EstPerPieceText.Text = $"₹ {num / num2:0.00} per {(flag ? "box" : "book")}  ·  {num2:0} {(flag ? "boxes" : "books")}";
	}

	private Quote EstBuildQuote()
	{
		bool flag = EstProdBox.Appearance == ControlAppearance.Primary;
		List<SheetSizeIn> list = EstSheetChoices();
		SheetSizeIn sheetSizeIn = list[Math.Min(_estSheetIndex, list.Count - 1)];
		int num = Math.Max(1, (int)(flag ? (EstBoxQty.Value ?? 1.0) : (EstQtyBox.Value ?? 1.0)));
		double num2 = _estLines.Sum((QuoteLine x) => Math.Round(x.Qty * x.Rate, 0));
		Quote quote = new Quote
		{
			Id = (string.IsNullOrEmpty(_estLoadedQuoteId) ? EstimateStore.NewQuoteId() : _estLoadedQuoteId),
			CreatedUtc = DateTime.UtcNow,
			Product = (flag ? "box" : "book"),
			Customer = EstCustomerBox.Text.Trim(),
			Notes = EstNotesBox.Text.Trim(),
			Books = num,
			Lines = _estLines.Select((QuoteLine x) => new QuoteLine
			{
				Key = x.Key,
				Section = x.Section,
				Label = x.Label,
				Detail = x.Detail,
				Qty = x.Qty,
				Rate = x.Rate,
				Amount = Math.Round(x.Qty * x.Rate, 0),
				Overridden = x.Overridden
			}).ToList(),
			Total = num2,
			PerBook = Math.Round(num2 / (double)num, 2)
		};
		quote.Inputs["s:sheet"] = "Sheet " + sheetSizeIn;
		if (flag)
		{
			quote.Inputs["s:job"] = $"Monocarton box · blank {EstBlankW.Value:0}×{EstBlankH.Value:0} mm · {num} boxes";
		}
		else
		{
			(double W, double H) tuple = EstPageSizeMm();
			double item = tuple.W;
			double item2 = tuple.H;
			bool flag2 = EstBindPerfect.Appearance == ControlAppearance.Primary;
			quote.Inputs["s:job"] = $"Book {item:0}×{item2:0} mm · {EstPagesBox.Value:0} pages · {num} books · {(flag2 ? "perfect" : "centre pin")}";
		}
		quote.Inputs["s:per"] = $"₹{quote.PerBook:0.00} per {(flag ? "box" : "book")}";
		return quote;
	}

	private void EstSaveQuote()
	{
		if (_estLines.Count != 0)
		{
			Quote quote = EstBuildQuote();
			EstimateStore.SaveQuote(quote);
			_estLoadedQuoteId = quote.Id;
			EstReloadHistory();
			StatusText.Text = $"Quote {quote.Id} saved · ₹{quote.PerBook:0.00} per {((quote.Product == "box") ? "box" : "book")} (cloud backup automatic).";
		}
	}

	private void EstExportPdf()
	{
		if (_estLines.Count == 0)
		{
			StatusText.Text = "Nothing to export yet.";
			return;
		}
		Quote quote = EstBuildQuote();
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			Filter = "PDF quotation (*.pdf)|*.pdf",
			FileName = quote.Id + (string.IsNullOrEmpty(quote.Customer) ? "" : ("_" + quote.Customer.Replace(' ', '_'))) + ".pdf",
			Title = "Export quotation"
		};
		if (!OutputFile.Pick(this, saveFileDialog))
		{
			return;
		}
		try
		{
			QuotePdf.Save(quote, saveFileDialog.FileName, _estRates.FirmName, _estRates.FirmContact);
			EstimateStore.SaveQuote(quote);
			_estLoadedQuoteId = quote.Id;
			EstReloadHistory();
			StatusText.Text = "Quotation exported: " + System.IO.Path.GetFileName(saveFileDialog.FileName);
			Telemetry.Log("export", "estimate", quote.Product);
		}
		catch (Exception ex)
		{
			StatusText.Text = OutputFile.Explain(ex, "PDF export failed: ");
			Telemetry.Error("estimate", "export: " + ex.Message);
		}
	}

	private void EstReloadHistory()
	{
		List<Quote> source = EstimateStore.LoadQuotes();
		_estSuppress = true;
		EstHistoryCombo.Items.Clear();
		foreach (Quote item in source.Take(500))
		{
			EstHistoryCombo.Items.Add($"{item.Id} · {(string.IsNullOrEmpty(item.Customer) ? item.Product : item.Customer)} · ₹{item.Total:#,##0}");
		}
		_estSuppress = false;
	}

	private void EstLoadSelectedQuote()
	{
		int selectedIndex = EstHistoryCombo.SelectedIndex;
		List<Quote> list = EstimateStore.LoadQuotes();
		if (selectedIndex >= 0 && selectedIndex < list.Count)
		{
			Quote quote = list[selectedIndex];
			_estLoadedQuoteId = quote.Id;
			EstCustomerBox.Text = quote.Customer;
			EstNotesBox.Text = quote.Notes;
			_estEdits.Clear();
			_estRemoved.Clear();
			_estExtra.Clear();
			_estLines = quote.Lines.Select((QuoteLine x, int n) => new QuoteLine
			{
				Key = "loaded:" + n,
				Section = (string.IsNullOrEmpty(x.Section) ? "Binding & Finishing" : x.Section),
				Label = x.Label,
				Detail = x.Detail,
				Qty = ((x.Qty > 0.0) ? x.Qty : 1.0),
				Rate = ((x.Rate > 0.0) ? x.Rate : x.Amount),
				Amount = x.Amount,
				Overridden = x.Overridden
			}).ToList();
			_estExtra.AddRange(_estLines);
			_estFrozen = true;
			EstRenderLines();
			StatusText.Text = $"Loaded {quote.Id} as saved · ₹{quote.PerBook:0.00} per {((quote.Product == "box") ? "box" : "book")} — edit cells freely; changing an input re-plans fresh.";
		}
	}

	private async void EstRestoreCloud()
	{
		StatusText.Text = "Restoring from the cloud…";
		(bool, string) tuple = await EstimateStore.CloudRestoreAsync();
		StatusText.Text = tuple.Item2;
		if (tuple.Item1)
		{
			_estRates = EstimateStore.LoadRates();
			EstReloadHistory();
			EstRecompute();
		}
	}

	private void EstSetEasy(bool easy)
	{
		_ezMode = easy;
		EstModeEasy.Appearance = ((!easy) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		EstModeExpert.Appearance = (easy ? ControlAppearance.Secondary : ControlAppearance.Primary);
		EstWizardHost.Visibility = ((!easy) ? Visibility.Collapsed : Visibility.Visible);
		EstExpertHost.Visibility = (easy ? Visibility.Collapsed : Visibility.Visible);
		EstProdSeg.Visibility = (easy ? Visibility.Collapsed : Visibility.Visible);
		EstCatInputs.Visibility = (easy ? Visibility.Collapsed : Visibility.Visible);
		EstBoxInputs.Visibility = (easy ? Visibility.Collapsed : Visibility.Visible);
		EstViewTitle.Text = (easy ? "What is the rate?" : "Price estimate");
		EstViewSub.Text = (easy ? "Answer a few taps — the rate comes out by itself." : "Pick a sheet — every qty and rate is yours to change.");
		if (easy)
		{
			_ezStep = 0;
			EzRender();
		}
		else
		{
			EstRecompute();
		}
	}

	private void EzRender()
	{
		EstWizardHost.Children.Clear();
		if (!_ezMode)
		{
			return;
		}
		string[] array = ((_ezProduct != 0) ? new string[6] { "What are you making?", "Open size of the box?", "How many boxes?", "Board thickness?", "What work on it?", "Your rate" } : new string[9] { "What are you making?", "What size?", "How many pages?", "How many copies?", "Which paper?", "Cover?", "Shine on cover?", "Binding?", "Your rate" });
		int num = array.Length - 1;
		_ezStep = Math.Min(_ezStep, num);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		for (int i = 0; i <= num; i++)
		{
			stackPanel.Children.Add(new Border
			{
				Width = ((i == _ezStep) ? 22 : 8),
				Height = 8.0,
				CornerRadius = new CornerRadius(4.0),
				Background = ((i <= _ezStep) ? EzAccent : EzEdge),
				Margin = new Thickness(3.0, 0.0, 3.0, 0.0)
			});
		}
		EstWizardHost.Children.Add(stackPanel);
		EstWizardHost.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = array[_ezStep],
			FontSize = 24.0,
			FontWeight = FontWeights.Bold,
			Foreground = EzInk,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
		});
		if (_ezStep == num)
		{
			EzRenderResult();
			return;
		}
		StackPanel stackPanel2 = new StackPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		EstWizardHost.Children.Add(stackPanel2);
		if (_ezProduct == 0)
		{
			switch (_ezStep)
			{
			case 0:
				EzProductCards(stackPanel2);
				break;
			case 1:
				EzSizeCards(stackPanel2);
				break;
			case 2:
				EzNumberChips(stackPanel2, new int[7] { 8, 16, 24, 32, 48, 64, 96 }, () => _ezPages, (int v) =>
				{
					_ezPages = v;
				}, "pages", 4);
				break;
			case 3:
				EzNumberChips(stackPanel2, new int[6] { 100, 250, 500, 1000, 2000, 5000 }, () => _ezCopies, (int v) =>
				{
					_ezCopies = v;
				}, "copies", 100);
				break;
			case 4:
				EzChoiceCards(stackPanel2, new (string, string, string)[3]
				{
					("\ud83d\udcc4", "Thin", "everyday paper"),
					("\ud83d\udcc4", "Normal", "good magazine paper"),
					("\ud83d\udcc4", "Thick", "premium feel")
				}, () => _ezPaper, (int v) =>
				{
					_ezPaper = v;
				});
				break;
			case 5:
				EzChoiceCards(stackPanel2, new (string, string, string)[2]
				{
					("\ud83d\udcd6", "Same paper", "cover = inside paper"),
					("\ud83d\udcd5", "Thick cover", "stiff card cover")
				}, () => _ezCover, (int v) =>
				{
					_ezCover = v;
				});
				break;
			case 6:
				EzChoiceCards(stackPanel2, new (string, string, string)[2]
				{
					("⬜", "No shine", "plain cover"),
					("✨", "Shine", "glossy lamination")
				}, () => _ezShine ? 1 : 0, (int v) =>
				{
					_ezShine = v == 1;
				});
				break;
			case 7:
				EzChoiceCards(stackPanel2, new (string, string, string)[2]
				{
					("\ud83d\udcce", "Pin binding", "stapled at the fold"),
					("\ud83d\udcda", "Glue binding", "flat spine, like a novel")
				}, () => _ezBind, (int v) =>
				{
					_ezBind = v;
				});
				break;
			}
		}
		else
		{
			switch (_ezStep)
			{
			case 0:
				EzProductCards(stackPanel2);
				break;
			case 1:
				EzBoxSize(stackPanel2);
				break;
			case 2:
				EzNumberChips(stackPanel2, new int[6] { 500, 1000, 2000, 3000, 5000, 10000 }, () => _ezCopies, (int v) =>
				{
					_ezCopies = v;
				}, "boxes", 100);
				break;
			case 3:
				EzChoiceCards(stackPanel2, new (string, string, string)[3]
				{
					("\ud83c\udccf", "Normal", "300 GSM"),
					("\ud83c\udccf", "Thick", "350 GSM"),
					("\ud83c\udccf", "Extra thick", "400 GSM")
				}, () => _ezBoard, (int v) =>
				{
					_ezBoard = v;
				});
				break;
			case 4:
				EzBoxWork(stackPanel2);
				break;
			}
		}
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 26.0, 0.0, 0.0),
			MaxWidth = 560.0
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		if (_ezStep > 0)
		{
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = "‹  Back",
				FontSize = 15.0,
				Foreground = EzGrey,
				Cursor = System.Windows.Input.Cursors.Hand,
				VerticalAlignment = VerticalAlignment.Center
			};
			textBlock.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				_ezStep--;
				EzRender();
			};
			Grid.SetColumn(textBlock, 0);
			grid.Children.Add(textBlock);
		}
		Border border = new Border
		{
			Background = EzAccent,
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(44.0, 12.0, 44.0, 12.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
			Cursor = System.Windows.Input.Cursors.Hand,
			Child = new System.Windows.Controls.TextBlock
			{
				Text = ((_ezStep == num - 1) ? "See the rate  ›" : "Next  ›"),
				FontSize = 16.0,
				FontWeight = FontWeights.SemiBold,
				Foreground = System.Windows.Media.Brushes.White
			}
		};
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			_ezStep++;
			EzRender();
		};
		Grid.SetColumn(border, 1);
		grid.Children.Add(border);
		EstWizardHost.Children.Add(grid);
	}

	private Border EzCard(string emoji, string title, string sub, bool selected, Action onPick, double w = 168.0)
	{
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(10.0, 16.0, 10.0, 14.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = emoji,
			FontSize = 34.0,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = title,
			FontSize = 15.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = EzInk,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			TextAlignment = TextAlignment.Center
		});
		if (!string.IsNullOrEmpty(sub))
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = sub,
				FontSize = 11.5,
				Foreground = EzGrey,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				TextAlignment = TextAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
		}
		Border border = new Border();
		border.Width = w;
		border.Background = System.Windows.Media.Brushes.White;
		border.CornerRadius = new CornerRadius(16.0);
		border.BorderThickness = new Thickness(selected ? 2.4 : 1.0);
		border.BorderBrush = (selected ? EzAccent : EzEdge);
		border.Margin = new Thickness(7.0);
		border.Cursor = System.Windows.Input.Cursors.Hand;
		border.Child = stackPanel;
		border.Effect = new DropShadowEffect
		{
			BlurRadius = 8.0,
			ShadowDepth = 1.0,
			Opacity = 0.06,
			Color = Colors.Black
		};
		border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			onPick();
		};
		return border;
	}

	private void EzProductCards(StackPanel body)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		wrapPanel.Children.Add(EzCard("\ud83d\udcd6", "Book / Copy", "magazine, catalogue, copies", _ezProduct == 0, () =>
		{
			_ezProduct = 0;
			_ezStep = 1;
			EzRender();
		}, 200.0));
		wrapPanel.Children.Add(EzCard("\ud83d\udce6", "Box", "printed carton (dabba)", _ezProduct == 1, () =>
		{
			_ezProduct = 1;
			_ezStep = 1;
			EzRender();
		}, 200.0));
		body.Children.Add(wrapPanel);
	}

	private void EzSizeCards(StackPanel body)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		wrapPanel.Children.Add(EzCard("\ud83d\udcc4", "A4", "big — 210 × 297", _ezSize == 0, () =>
		{
			_ezSize = 0;
			_ezStep++;
			EzRender();
		}));
		wrapPanel.Children.Add(EzCard("\ud83d\udcc4", "A5", "half of A4", _ezSize == 1, () =>
		{
			_ezSize = 1;
			_ezStep++;
			EzRender();
		}));
		wrapPanel.Children.Add(EzCard("✏\ufe0f", "Other size", "type it yourself", _ezSize == 2, () =>
		{
			_ezSize = 2;
			EzRender();
		}));
		body.Children.Add(wrapPanel);
		if (_ezSize == 2)
		{
			body.Children.Add(EzWhPicker(() => (W: _ezW, H: _ezH), (double w, double h) =>
			{
				_ezW = w;
				_ezH = h;
			}, "mm"));
		}
	}

	private void EzBoxSize(StackPanel body)
	{
		body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "The box opened FLAT — length × width",
			FontSize = 13.0,
			Foreground = EzGrey,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		body.Children.Add(EzWhPicker(() => (W: _ezBoxW, H: _ezBoxH), (double w, double h) =>
		{
			_ezBoxW = w;
			_ezBoxH = h;
		}, "mm"));
	}

	private FrameworkElement EzWhPicker(Func<(double W, double H)> get, Action<double, double> set, string unit)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		(double, double) tuple = get();
		double item = tuple.Item1;
		double item2 = tuple.Item2;
		System.Windows.Controls.TextBox wb = Big(item);
		System.Windows.Controls.TextBox hb = Big(item2);
		wb.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Push();
		};
		hb.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Push();
		};
		stackPanel.Children.Add(wb);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "×",
			FontSize = 20.0,
			Foreground = EzGrey,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(12.0, 0.0, 12.0, 0.0)
		});
		stackPanel.Children.Add(hb);
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "  " + unit,
			FontSize = 14.0,
			Foreground = EzGrey,
			VerticalAlignment = VerticalAlignment.Center
		});
		return stackPanel;
		static System.Windows.Controls.TextBox Big(double v)
		{
			return new System.Windows.Controls.TextBox
			{
				Text = v.ToString("0"),
				Width = 96.0,
				FontSize = 22.0,
				FontWeight = FontWeights.SemiBold,
				TextAlignment = TextAlignment.Center,
				Padding = new Thickness(4.0, 8.0, 4.0, 8.0),
				VerticalContentAlignment = VerticalAlignment.Center
			};
		}
		void Push()
		{
			if (double.TryParse(wb.Text, out var result) && double.TryParse(hb.Text, out var result2) && result > 10.0 && result2 > 10.0)
			{
				set(result, result2);
			}
		}
	}

	private void EzNumberChips(StackPanel body, int[] presets, Func<int> get, Action<int> set, string unit, int stepBy)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		for (int i = 0; i < presets.Length; i++)
		{
			int num = presets[i];
			int val = num;
			bool flag = get() == num;
			Border border = new Border
			{
				Background = (flag ? EzAccent : System.Windows.Media.Brushes.White),
				CornerRadius = new CornerRadius(12.0),
				BorderThickness = new Thickness(1.0),
				BorderBrush = (flag ? EzAccent : EzEdge),
				Padding = new Thickness(22.0, 12.0, 22.0, 12.0),
				Margin = new Thickness(6.0),
				Cursor = System.Windows.Input.Cursors.Hand,
				Child = new System.Windows.Controls.TextBlock
				{
					Text = num.ToString("#,##0"),
					FontSize = 17.0,
					FontWeight = FontWeights.SemiBold,
					Foreground = (flag ? System.Windows.Media.Brushes.White : EzInk)
				}
			};
			border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				set(val);
				EzRender();
			};
			wrapPanel.Children.Add(border);
		}
		body.Children.Add(wrapPanel);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		System.Windows.Controls.TextBlock valText = new System.Windows.Controls.TextBlock
		{
			Text = get().ToString("#,##0") + "  " + unit,
			FontSize = 21.0,
			FontWeight = FontWeights.Bold,
			Foreground = EzInk,
			MinWidth = 170.0,
			TextAlignment = TextAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		stackPanel.Children.Add(BigBtn("−", () =>
		{
			set(Math.Max(stepBy, get() - stepBy));
			valText.Text = get().ToString("#,##0") + "  " + unit;
		}));
		stackPanel.Children.Add(valText);
		stackPanel.Children.Add(BigBtn("+", () =>
		{
			set(get() + stepBy);
			valText.Text = get().ToString("#,##0") + "  " + unit;
		}));
		body.Children.Add(stackPanel);
		static Border BigBtn(string t, Action a)
		{
			Border border2 = new Border();
			border2.Width = 56.0;
			border2.Height = 56.0;
			border2.Background = System.Windows.Media.Brushes.White;
			border2.CornerRadius = new CornerRadius(28.0);
			border2.BorderThickness = new Thickness(1.0);
			border2.BorderBrush = EzEdge;
			border2.Cursor = System.Windows.Input.Cursors.Hand;
			border2.Child = new System.Windows.Controls.TextBlock
			{
				Text = t,
				FontSize = 26.0,
				Foreground = EzInk,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			border2.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				a();
			};
			return border2;
		}
	}

	private void EzChoiceCards(StackPanel body, (string Emoji, string Title, string Sub)[] options, Func<int> get, Action<int> set)
	{
		WrapPanel wrapPanel = new WrapPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		for (int i = 0; i < options.Length; i++)
		{
			int idx = i;
			(string, string, string) tuple = options[i];
			wrapPanel.Children.Add(EzCard(tuple.Item1, tuple.Item2, tuple.Item3, get() == i, () =>
			{
				set(idx);
				_ezStep++;
				EzRender();
			}, 176.0));
		}
		body.Children.Add(wrapPanel);
	}

	private void EzBoxWork(StackPanel body)
	{
		body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Tap to switch each one on or off",
			FontSize = 13.0,
			Foreground = EzGrey,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
		WrapPanel wrapPanel = new WrapPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			MaxWidth = 640.0
		};
		(string, string, string)[] array = new (string, string, string)[8]
		{
			("print", "\ud83d\udda8\ufe0f", "Printing"),
			("lam", "✨", "Shine (lamination)"),
			("uv", "\ud83d\udca1", "UV coating"),
			("emboss", "\ud83d\udd32", "Embossing"),
			("leaf", "\ud83c\udfc5", "Gold / silver foil"),
			("diemake", "\ud83d\udd2a", "New die"),
			("diecut", "✂\ufe0f", "Die cutting"),
			("paste", "\ud83e\ude79", "Pasting")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(string key, string emoji, string label) it = array[i];
			bool flag = _ezBoxPh[it.key];
			Border element = EzCard(it.emoji, it.label, flag ? "YES" : "no", flag, () =>
			{
				_ezBoxPh[it.key] = !_ezBoxPh[it.key];
				EzRender();
			}, 148.0);
			wrapPanel.Children.Add(element);
		}
		body.Children.Add(wrapPanel);
	}

	private void EzRenderResult()
	{
		EzApplyToInputs();
		List<SheetSizeIn> list = EstSheetChoices();
		double num = double.MaxValue;
		int num2 = 0;
		for (int i = 0; i < list.Count; i++)
		{
			_estSheetIndex = i;
			List<QuoteLine> source = ((_ezProduct == 1) ? EstBoxLines(list[i]) : EstBookLines(list[i]));
			if (!source.Any((QuoteLine l) => l.Key == "err"))
			{
				double num3 = source.Sum((QuoteLine l) => Math.Round(l.Qty * l.Rate, 0));
				if (num3 > 0.0 && num3 < num)
				{
					num = num3;
					num2 = i;
				}
			}
		}
		_estSheetIndex = num2;
		SheetSizeIn sheet = list[num2];
		_estEdits.Clear();
		_estRemoved.Clear();
		_estExtra.Clear();
		_estFrozen = false;
		_estLines = ((_ezProduct == 1) ? EstBoxLines(sheet) : EstBookLines(sheet));
		foreach (QuoteLine estLine in _estLines)
		{
			estLine.Amount = Math.Round(estLine.Qty * estLine.Rate, 0);
		}
		double num4 = _estLines.Sum((QuoteLine l) => l.Amount);
		double num5 = num4 / (double)Math.Max(1, _ezCopies);
		Border border = new Border
		{
			Background = System.Windows.Media.Brushes.White,
			CornerRadius = new CornerRadius(20.0),
			BorderThickness = new Thickness(1.0),
			BorderBrush = EzEdge,
			Padding = new Thickness(34.0, 26.0, 34.0, 26.0),
			MaxWidth = 560.0,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Effect = new DropShadowEffect
			{
				BlurRadius = 14.0,
				ShadowDepth = 2.0,
				Opacity = 0.08,
				Color = Colors.Black
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "₹ " + num5.ToString((num5 < 10.0) ? "0.00" : "#,##0.00"),
			FontSize = 46.0,
			FontWeight = FontWeights.Bold,
			Foreground = EzAccent,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = ((_ezProduct == 1) ? "per box" : "per book"),
			FontSize = 15.0,
			Foreground = EzGrey,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 2.0, 0.0, 10.0)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = $"{_ezCopies:#,##0} {((_ezProduct == 1) ? "boxes" : "books")}  =  ₹ {num4:#,##0} total",
			FontSize = 15.5,
			FontWeight = FontWeights.SemiBold,
			Foreground = EzInk,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = EzSummary(sheet),
			FontSize = 12.0,
			Foreground = EzGrey,
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		});
		border.Child = stackPanel;
		EstWizardHost.Children.Add(border);
		StackPanel stackPanel2 = new StackPanel
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 18.0, 0.0, 0.0)
		};
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Customer name (optional)",
			FontSize = 11.5,
			Foreground = EzGrey,
			Margin = new Thickness(2.0, 0.0, 0.0, 3.0)
		});
		System.Windows.Controls.TextBox cust = new System.Windows.Controls.TextBox
		{
			Width = 340.0,
			FontSize = 14.0,
			Padding = new Thickness(10.0, 8.0, 10.0, 8.0),
			Text = EstCustomerBox.Text
		};
		cust.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			EstCustomerBox.Text = cust.Text;
		};
		stackPanel2.Children.Add(cust);
		StackPanel stackPanel3 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			Margin = new Thickness(0.0, 12.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(Action("\ud83d\udcbe  Save", primary: false, EstSaveQuote));
		stackPanel3.Children.Add(Action("\ud83d\udcc4  PDF quotation", primary: true, EstExportPdf));
		stackPanel3.Children.Add(Action("\ud83d\udd01  New rate", primary: false, () =>
		{
			_ezStep = 0;
			EzRender();
		}));
		stackPanel2.Children.Add(stackPanel3);
		EstWizardHost.Children.Add(stackPanel2);
		Expander expander = new Expander
		{
			Header = "See how this price is made (for the boss)",
			FontSize = 12.5,
			Foreground = EzGrey,
			Margin = new Thickness(0.0, 18.0, 0.0, 0.0),
			MaxWidth = 720.0,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center
		};
		StackPanel stackPanel4 = new StackPanel
		{
			Margin = new Thickness(10.0)
		};
		foreach (QuoteLine estLine2 in _estLines)
		{
			stackPanel4.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = $"{estLine2.Label}   —   {estLine2.Qty:#,##0.##} × ₹{estLine2.Rate:#,##0.##} = ₹{estLine2.Amount:#,##0}",
				FontSize = 12.5,
				Foreground = EzInk
			});
			if (!string.IsNullOrWhiteSpace(estLine2.Detail))
			{
				stackPanel4.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = "      " + estLine2.Detail,
					FontSize = 11.0,
					Foreground = EzGrey,
					Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
				});
			}
		}
		stackPanel4.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Fine-tune any number in Expert mode (top right).",
			FontSize = 11.5,
			Foreground = EzGrey,
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		});
		expander.Content = stackPanel4;
		EstWizardHost.Children.Add(expander);
		StatusText.Text = $"Rate ready — ₹{num5:0.00} per {((_ezProduct == 1) ? "box" : "book")}.";
		ExportBtn.IsEnabled = true;
		static Border Action(string text, bool primary, Action a)
		{
			Border border2 = new Border();
			border2.Background = (primary ? EzAccent : System.Windows.Media.Brushes.White);
			border2.BorderThickness = new Thickness(1.0);
			border2.BorderBrush = (primary ? EzAccent : EzEdge);
			border2.CornerRadius = new CornerRadius(12.0);
			border2.Padding = new Thickness(26.0, 11.0, 26.0, 11.0);
			border2.Margin = new Thickness(6.0, 0.0, 6.0, 0.0);
			border2.Cursor = System.Windows.Input.Cursors.Hand;
			border2.Child = new System.Windows.Controls.TextBlock
			{
				Text = text,
				FontSize = 14.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = (primary ? System.Windows.Media.Brushes.White : EzInk)
			};
			border2.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				a();
			};
			return border2;
		}
	}

	private string EzSummary(SheetSizeIn sheet)
	{
		if (_ezProduct != 1)
		{
			string value;
			if (_ezSize != 0)
			{
				value = ((_ezSize == 1) ? "A5" : $"{_ezW:0}×{_ezH:0} mm");
			}
			else
			{
				value = "A4";
			}
			return $"{value} · {_ezPages} pages · {((_ezPaper == 0) ? "thin" : ((_ezPaper == 1) ? "normal" : "thick"))} paper{((_ezCover == 1) ? " · thick cover" : "")}{(_ezShine ? " · shine" : "")} · {((_ezBind == 0) ? "pin" : "glue")} binding · best sheet {sheet}";
		}
		return $"Box {_ezBoxW:0}×{_ezBoxH:0} mm · board {((_ezBoard == 0) ? 300 : ((_ezBoard == 1) ? 350 : 400))} GSM · best sheet {sheet}";
	}

	private void EzApplyToInputs()
	{
		_estSuppress = true;
		if (_ezProduct == 1)
		{
			EstProdBox.Appearance = ControlAppearance.Primary;
			EstProdCat.Appearance = ControlAppearance.Secondary;
			EstBlankW.Value = _ezBoxW;
			EstBlankH.Value = _ezBoxH;
			EstBoxQty.Value = _ezCopies;
			System.Windows.Controls.ComboBox estBoxGsm = EstBoxGsm;
			string selectedItem;
			if (_ezBoard != 0)
			{
				selectedItem = ((_ezBoard == 1) ? "350" : "400");
			}
			else
			{
				selectedItem = "300";
			}
			estBoxGsm.SelectedItem = selectedItem;
			EstPhPrint.IsChecked = _ezBoxPh["print"];
			EstPhLam.IsChecked = _ezBoxPh["lam"];
			EstPhCoat.IsChecked = _ezBoxPh["uv"];
			EstPhEmboss.IsChecked = _ezBoxPh["emboss"];
			EstPhLeaf.IsChecked = _ezBoxPh["leaf"];
			EstPhDieMake.IsChecked = _ezBoxPh["diemake"];
			EstPhDieCut.IsChecked = _ezBoxPh["diecut"];
			EstPhPaste.IsChecked = _ezBoxPh["paste"];
		}
		else
		{
			EstProdCat.Appearance = ControlAppearance.Primary;
			EstProdBox.Appearance = ControlAppearance.Secondary;
			EstCatSize.SelectedIndex = ((_ezSize != 0) ? ((_ezSize == 1) ? 1 : 3) : 0);
			if (_ezSize == 2)
			{
				EstPageW.Value = _ezW;
				EstPageH.Value = _ezH;
			}
			EstPagesBox.Value = Math.Max(4, _ezPages);
			EstQtyBox.Value = _ezCopies;
			EstCol4.Appearance = ControlAppearance.Primary;
			EstCol2.Appearance = ControlAppearance.Secondary;
			EstCol1.Appearance = ControlAppearance.Secondary;
			var (selectedItem2, selectedItem3) = _ezPaper switch
			{
				0 => ("Sunshine", "90"), 
				2 => ("Art Paper", "170"), 
				_ => ("Art Paper", "130"), 
			};
			EstInnerBrand.SelectedItem = selectedItem2;
			EstGsmCombo.SelectedItem = selectedItem3;
			EstCoverCombo.SelectedIndex = ((_ezCover == 1) ? 1 : 0);
			EstCoverBrand.SelectedItem = "Art Paper";
			EstCoverGsm.SelectedItem = "300";
			EstCoverLam.IsChecked = _ezShine;
			EstLamCheck.IsChecked = false;
			EstBindPin.Appearance = ((_ezBind != 0) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			EstBindPerfect.Appearance = ((_ezBind != 1) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		}
		EstWastageBox.Value = _estRates.DefaultWastageSheets;
		_estSuppress = false;
	}

	internal void SetQuietStatus(string text)
	{
		string text2 = StatusText.Text ?? "";
		if (text2.Length == 0 || text2 == "Ready" || text2.StartsWith("Getting the print engine", StringComparison.Ordinal) || text2.StartsWith("Connecting", StringComparison.Ordinal) || text2.StartsWith("Downloading the print engine", StringComparison.Ordinal) || text2.StartsWith("Installing the print engine", StringComparison.Ordinal) || text2.StartsWith("The print engine", StringComparison.Ordinal))
		{
			StatusText.Text = text;
		}
	}

	private void HomeWire()
	{
		HomeOpenBtn.Click += (object _, RoutedEventArgs _) =>
		{
			OpenPdf();
		};
		HomeDrop.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			if (!(e.OriginalSource is System.Windows.Controls.Button))
			{
				OpenPdf();
			}
		};
		HomeRecentClear.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.RecentFiles.Clear();
			AppSettingsStore.Save(appSettings);
			RefreshRecentMenu();
		};
		PreviewDragEnter += (object _, System.Windows.DragEventArgs e) =>
		{
			if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop))
			{
				HomeDropHot(hot: true);
			}
		};
		PreviewDragLeave += (object _, System.Windows.DragEventArgs _) =>
		{
			HomeDropHot(hot: false);
		};
		PreviewDrop += (object _, System.Windows.DragEventArgs _) =>
		{
			HomeDropHot(hot: false);
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			if (!PromptWindow.Headless && PreviewHint.Visibility == Visibility.Visible)
			{
				TranslateTransform translateTransform = new TranslateTransform(0.0, 16.0);
				PreviewHint.RenderTransform = translateTransform;
				CubicEase easingFunction = new CubicEase
				{
					EasingMode = EasingMode.EaseOut
				};
				PreviewHint.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(420L))
				{
					EasingFunction = easingFunction
				});
				translateTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16.0, 0.0, TimeSpan.FromMilliseconds(520L))
				{
					EasingFunction = easingFunction
				});
			}
		};
	}

	private void HomeDropHot(bool hot)
	{
		HomeDropDash.Stroke = new SolidColorBrush(hot ? System.Windows.Media.Color.FromRgb(242, 107, 29) : System.Windows.Media.Color.FromArgb(90, 242, 107, 29));
		HomeDropDash.StrokeThickness = (hot ? 2.0 : 1.5);
		HomeDropDash.Fill = new SolidColorBrush(hot ? System.Windows.Media.Color.FromArgb(31, 242, 107, 29) : System.Windows.Media.Color.FromArgb(184, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		HomeDropTitle.Text = (hot ? "Let go to open" : _homeDropText);
	}

	private void HomeApplyModule(string dockBrush, string dropText, string openLabel, bool takesFiles)
	{
		System.Windows.Media.Brush brush = (System.Windows.Media.Brush)FindResource(dockBrush);
		HomeTile.Background = brush;
		if (brush is LinearGradientBrush linearGradientBrush && linearGradientBrush.GradientStops.Count > 0 && HomeTile.Effect is DropShadowEffect dropShadowEffect)
		{
			GradientStopCollection gradientStops = linearGradientBrush.GradientStops;
			dropShadowEffect.Color = gradientStops[gradientStops.Count - 1].Color;
		}
		_homeDropText = dropText;
		HomeDropTitle.Text = dropText;
		HomeOpenLabel.Text = openLabel;
		HomeDrop.Visibility = ((!takesFiles) ? Visibility.Collapsed : Visibility.Visible);
		string text = Environment.GetEnvironmentVariable("SUNDER_SHOT_FIRM") ?? App.License?.Customer?.Trim() ?? "";
		HomeGreeting.Text = ((text.Length == 0) ? "" : (HomeGreetingWord() + "  ·  " + text.ToUpperInvariant()));
		HomeGreeting.Visibility = ((text.Length == 0) ? Visibility.Collapsed : Visibility.Visible);
		HomeRefreshRecent();
	}

	private static string HomeGreetingWord()
	{
		int hour = DateTime.Now.Hour;
		if (hour >= 12)
		{
			if (hour >= 17)
			{
				return "GOOD EVENING";
			}
			return "GOOD AFTERNOON";
		}
		return "GOOD MORNING";
	}

	private void HomeRefreshRecent()
	{
		List<RecentProbe.Entry> list;
		try
		{
			List<string> recentFiles = AppSettingsStore.Load().RecentFiles;
			RecentProbe.Refresh(recentFiles, ((DispatcherObject)this).Dispatcher, RefreshRecentMenu);
			list = RecentProbe.Known(recentFiles).Take(4).ToList();
		}
		catch
		{
			list = new List<RecentProbe.Entry>();
		}
		bool flag = list.Count > 0 && HomeDrop.Visibility == Visibility.Visible;
		if (flag == _homeShownOn && list.SequenceEqual(_homeShown) && HomeRecentList.Children.Count == (flag ? list.Count : 0))
		{
			return;
		}
		_homeShown = list;
		_homeShownOn = flag;
		HomeRecentList.Children.Clear();
		HomeRecent.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (!flag)
		{
			return;
		}
		int gen = ++_homeGen;
		foreach (RecentProbe.Entry item in list)
		{
			HomeRecentList.Children.Add(HomeRecentCard(item, gen));
		}
	}

	private FrameworkElement HomeRecentCard(RecentProbe.Entry fi, int gen)
	{
		string path = fi.Path;
		System.Windows.Controls.Image image = new System.Windows.Controls.Image
		{
			Stretch = Stretch.Uniform,
			Margin = new Thickness(5.0)
		};
		System.Windows.Media.RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.HighQuality);
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = "\ue8a5",
			FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 26.0,
			Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(197, 200, 210)),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		Grid grid = new Grid();
		grid.Children.Add(textBlock);
		grid.Children.Add(image);
		Border element = new Border
		{
			Width = 112.0,
			Height = 84.0,
			CornerRadius = new CornerRadius(8.0),
			Background = System.Windows.Media.Brushes.White,
			ClipToBounds = true,
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(28, 0, 0, 0)),
			BorderThickness = new Thickness(1.0),
			Child = grid,
			Effect = new DropShadowEffect
			{
				BlurRadius = 12.0,
				ShadowDepth = 2.0,
				Direction = 270.0,
				Opacity = 0.1,
				Color = Colors.Black
			}
		};
		System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
		{
			Text = System.IO.Path.GetFileName(path),
			FontSize = 11.5,
			FontWeight = FontWeights.SemiBold,
			Margin = new Thickness(1.0, 8.0, 1.0, 0.0),
			Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary"),
			TextTrimming = TextTrimming.CharacterEllipsis,
			ToolTip = path
		};
		System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
		{
			Text = EnginePdf.Size(fi.Length) + " · " + HomeAgo(fi.Written),
			FontSize = 10.5,
			Margin = new Thickness(1.0, 1.0, 1.0, 0.0),
			Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary"),
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(element);
		stackPanel.Children.Add(element2);
		stackPanel.Children.Add(textBlock2);
		Border card = new Border
		{
			Width = 128.0,
			Padding = new Thickness(8.0, 8.0, 8.0, 9.0),
			CornerRadius = new CornerRadius(12.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
			Background = System.Windows.Media.Brushes.Transparent,
			Cursor = System.Windows.Input.Cursors.Hand,
			Child = stackPanel,
			ToolTip = "Open " + System.IO.Path.GetFileName(path)
		};
		card.MouseEnter += (object _, System.Windows.Input.MouseEventArgs _) =>
		{
			card.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(140, byte.MaxValue, byte.MaxValue, byte.MaxValue));
		};
		card.MouseLeave += (object _, System.Windows.Input.MouseEventArgs _) =>
		{
			card.Background = System.Windows.Media.Brushes.Transparent;
		};
		bool asking = false;
		card.MouseLeftButtonUp += async (object _, MouseButtonEventArgs e) =>
		{
			e.Handled = true;
			if (asking)
			{
				return;
			}
			asking = true;
			try
			{
				if (!(await Task.Run(() => File.Exists(path))))
				{
					RecentProbe.Forget(path);
					StatusText.Text = "That file has been moved or deleted.";
					RefreshRecentMenu();
				}
				else
				{
					OpenFiles(new string[1] { path });
				}
			}
			finally
			{
				asking = false;
			}
		};
		HomeThumbAsync(path, fi, gen, image, textBlock, textBlock2);
		return card;
	}

	private void HomeThumbAsync(string path, RecentProbe.Entry fi, int gen, System.Windows.Controls.Image img, System.Windows.Controls.TextBlock glyph, System.Windows.Controls.TextBlock meta)
	{
		string key = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant() + "|" + fi.Length + "|" + fi.WrittenUtc.Ticks))).Substring(0, 24);
		if (_homeThumbs.TryGetValue(key, out (BitmapSource, int) value))
		{
			Show(value.Item1, value.Item2);
			return;
		}
		bool inline = PromptWindow.Headless;
		if (inline)
		{
			Work();
		}
		else
		{
			Task.Run((Action)Work);
		}
		void Show(BitmapSource bmp, int pages)
		{
			img.Source = bmp;
			glyph.Visibility = Visibility.Collapsed;
			meta.Text = ((pages > 0) ? (pages + ((pages == 1) ? " page" : " pages")) : EnginePdf.Size(fi.Length)) + " · " + HomeAgo(fi.Written);
		}
		void Work()
		{
			try
			{
				int pages = 0;
				string text = System.IO.Path.Combine(ThumbDir, key + ".png");
				bool flag = path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
				if (flag)
				{
					using FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
					pages = Conversion.GetPageCount(fileStream, leaveOpen: true);
					if (!File.Exists(text))
					{
						fileStream.Position = 0L;
						using SKBitmap bitmap = Conversion.ToImage(fileStream, 0, leaveOpen: true, null, new PDFtoImage.RenderOptions(300, 224, null, WithAnnotations: false, WithFormFill: false, WithAspectRatio: true));
						Directory.CreateDirectory(ThumbDir);
						using SKImage sKImage = SKImage.FromBitmap(bitmap);
						using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Png, 90);
						using FileStream target = File.Create(text);
						sKData.SaveTo(target);
					}
				}
				BitmapImage bi = new BitmapImage();
				bi.BeginInit();
				bi.CacheOption = BitmapCacheOption.OnLoad;
				bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
				bi.DecodePixelWidth = 224;
				bi.UriSource = new Uri(flag ? text : path);
				bi.EndInit();
				((Freezable)bi).Freeze();
				if (inline)
				{
					Land();
				}
				else
				{
					((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(Land), Array.Empty<object>());
				}
				void Land()
				{
					_homeThumbs[key] = (bi, pages);
					if (gen == _homeGen)
					{
						Show(bi, pages);
					}
				}
			}
			catch
			{
			}
		}
	}

	private static string HomeAgo(DateTime local)
	{
		TimeSpan timeSpan = DateTime.Now - local;
		if (timeSpan.TotalMinutes < 2.0)
		{
			return "just now";
		}
		if (timeSpan.TotalHours < 1.0)
		{
			return (int)timeSpan.TotalMinutes + " min ago";
		}
		if (timeSpan.TotalHours < 24.0 && local.Date == DateTime.Today)
		{
			return (int)timeSpan.TotalHours + " h ago";
		}
		if (local.Date == DateTime.Today.AddDays(-1.0))
		{
			return "yesterday";
		}
		return local.ToString("d MMM");
	}

	private List<Wpf.Ui.Controls.Button> DockTiles()
	{
		return (from b in DockStrip.Children.OfType<Wpf.Ui.Controls.Button>()
			where b.Visibility == Visibility.Visible && b.IsEnabled
			select b).ToList();
	}

	private bool ModuleKey(System.Windows.Input.KeyEventArgs e)
	{
		//IL_0000: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_0009: Unknown result type (might be due to invalid IL or missing references)
		//IL_000f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0014: Unknown result type (might be due to invalid IL or missing references)
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Invalid comparison between Unknown and I4
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Invalid comparison between Unknown and I4
		//IL_0046: Unknown result type (might be due to invalid IL or missing references)
		//IL_004b: Unknown result type (might be due to invalid IL or missing references)
		//IL_004c: Unknown result type (might be due to invalid IL or missing references)
		//IL_004f: Invalid comparison between Unknown and I4
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		//IL_005c: Unknown result type (might be due to invalid IL or missing references)
		//IL_005d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Invalid comparison between Unknown and I4
		//IL_0051: Unknown result type (might be due to invalid IL or missing references)
		//IL_0054: Invalid comparison between Unknown and I4
		//IL_0062: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Invalid comparison between Unknown and I4
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_007d: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		if ((Keyboard.Modifiers & 2) == 0 || (Keyboard.Modifiers & 1) != 0)
		{
			return false;
		}
		bool flag = (Keyboard.Modifiers & 4) > 0;
		if (DockTiles().Count == 0)
		{
			return false;
		}
		if ((int)e.Key == 3)
		{
			return StepModule((!flag) ? 1 : (-1));
		}
		Key key = e.Key;
		int num;
		if ((int)key >= 35 && (int)key <= 43)
		{
			num = e.Key - 35;
		}
		else
		{
			key = e.Key;
			num = (((int)key >= 75 && (int)key <= 83) ? (e.Key - 75) : (-1));
		}
		int n = num;
		if (!flag)
		{
			return OpenModuleAt(n);
		}
		return false;
	}

	internal bool StepModule(int dir)
	{
		List<Wpf.Ui.Controls.Button> list = (from t in DockTiles()
			where t != TabChat && t != TabPrintDesk
			select t).ToList();
		if (list.Count == 0)
		{
			return false;
		}
		int num = list.FindIndex((Wpf.Ui.Controls.Button t) => t.Appearance == ControlAppearance.Primary);
		int index = (((num >= 0) ? (num + dir) : 0) + list.Count) % list.Count;
		list[index].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
		return true;
	}

	internal bool OpenModuleAt(int n)
	{
		List<Wpf.Ui.Controls.Button> list = DockTiles();
		if (n < 0 || n >= list.Count)
		{
			return false;
		}
		list[n].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
		return true;
	}

	internal string? ModuleKeysProblem()
	{
		List<Wpf.Ui.Controls.Button> list = (from t in DockTiles()
			where t != TabChat && t != TabPrintDesk
			select t).ToList();
		if (list.Count < 3)
		{
			return null;
		}
		OpenModuleAt(0);
		if (list[0].Appearance != ControlAppearance.Primary)
		{
			return "Ctrl+1 did not open the first module of the dock";
		}
		StepModule(1);
		if (list[1].Appearance != ControlAppearance.Primary)
		{
			return "Ctrl+Tab did not go to the second module";
		}
		StepModule(-1);
		StepModule(-1);
		if (list[list.Count - 1].Appearance != ControlAppearance.Primary)
		{
			return "Ctrl+Shift+Tab from the first module did not wrap to the last";
		}
		OpenModuleAt(0);
		List<string> list2 = (from t in DockTiles().Take(9)
			select (t.ToolTip as string) ?? "").ToList();
		for (int num = 0; num < list2.Count; num++)
		{
			if (!list2[num].EndsWith("Ctrl+" + (num + 1), StringComparison.Ordinal))
			{
				return $"the tile at place {num + 1} does not show its key (tooltip: “{list2[num]}”)";
			}
		}
		return null;
	}

	private void PaintModuleKeyHints()
	{
		List<Wpf.Ui.Controls.Button> list = DockTiles();
		for (int i = 0; i < list.Count; i++)
		{
			string text = list[i].ToolTip as string;
			if (text != null)
			{
				int num = text.IndexOf("   ·   Ctrl+", StringComparison.Ordinal);
				if (num >= 0)
				{
					text = text.Substring(0, num);
				}
				list[i].ToolTip = ((i < 9) ? (text + "   ·   Ctrl+" + (i + 1)) : text);
			}
		}
	}

	private void WireLayout84()
	{
		UnitPt.Click += (object _, RoutedEventArgs _) =>
		{
			ChangeUnit(LengthUnit.Point);
		};
		PlaceCentre.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlacement(0);
		};
		PlaceTopLeft.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlacement(1);
		};
		PlaceTrim.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlacement(2);
		};
		SideMarginsCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			SideMarginsShown();
			Recompute();
		};
		SideMarginsCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			SideMarginsShown();
			Recompute();
		};
		NumericBox[] array = new NumericBox[8] { MarginTBox, MarginBBox, MarginLBox, MarginRBox, LayCopiesXBox, LayCopiesYBox, BkSigBox, CreepTotalBox };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].ValueChanged += (object? _, EventArgs _) =>
			{
				ScheduleRecompute();
			};
		}
		Turn0.Click += (object _, RoutedEventArgs _) =>
		{
			SetTurn(0);
		};
		Turn90.Click += (object _, RoutedEventArgs _) =>
		{
			SetTurn(90);
		};
		Turn180.Click += (object _, RoutedEventArgs _) =>
		{
			SetTurn(180);
		};
		TrimBoxCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		TrimBoxCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		GapBox.ValueChanged += (object? _, EventArgs _) =>
		{
			if (_gapYLinked && !_suppress)
			{
				_suppress = true;
				GapYBox.Value = GapBox.Value;
				_suppress = false;
			}
		};
		GapYBox.ValueChanged += (object? _, EventArgs _) =>
		{
			if (!_suppress)
			{
				_gapYLinked = Math.Abs(GapYBox.Value.GetValueOrDefault() - GapBox.Value.GetValueOrDefault()) < 1E-09;
				ScheduleRecompute();
			}
		};
		CutFlowCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Recompute();
		};
		System.Windows.Controls.CheckBox[] array2 = new System.Windows.Controls.CheckBox[6] { CutRtlCheck, CutBtuCheck, BkEvenCheck, BkCollateCheck, BkRtlCheck, BkMiddleCheck };
		foreach (System.Windows.Controls.CheckBox obj in array2)
		{
			obj.Checked += (object _, RoutedEventArgs _) =>
			{
				Recompute();
			};
			obj.Unchecked += (object _, RoutedEventArgs _) =>
			{
				Recompute();
			};
		}
		System.Windows.Controls.TextBox[] array3 = new System.Windows.Controls.TextBox[3] { GapListBox, FlipBox, ShuffleBox };
		for (int num = 0; num < array3.Length; num++)
		{
			array3[num].TextChanged += (object _, TextChangedEventArgs _) =>
			{
				ScheduleRecompute();
			};
		}
		SheetOrderCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_suppress)
			{
				StatusText.Text = "Sheet order applies to the exported PDF.";
			}
		};
		Bk2.Click += (object _, RoutedEventArgs _) =>
		{
			SetBookletUp(2);
		};
		Bk4.Click += (object _, RoutedEventArgs _) =>
		{
			SetBookletUp(4);
		};
		Bk8.Click += (object _, RoutedEventArgs _) =>
		{
			SetBookletUp(8);
		};
		Bk16.Click += (object _, RoutedEventArgs _) =>
		{
			SetBookletUp(16);
		};
		Bk32.Click += (object _, RoutedEventArgs _) =>
		{
			SetBookletUp(32);
		};
		BkSaddle.Click += (object _, RoutedEventArgs _) =>
		{
			SetBinding(perfect: false);
		};
		BkPerfect.Click += (object _, RoutedEventArgs _) =>
		{
			SetBinding(perfect: true);
		};
		BkSheetwise.Click += (object _, RoutedEventArgs _) =>
		{
			SetPrintAs(0);
		};
		BkTurn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPrintAs(1);
		};
		BkTumble.Click += (object _, RoutedEventArgs _) =>
		{
			SetPrintAs(2);
		};
		CreepIn.Click += (object _, RoutedEventArgs _) =>
		{
			SetCreepMode(0);
		};
		CreepOut.Click += (object _, RoutedEventArgs _) =>
		{
			SetCreepMode(1);
		};
		CreepBoth.Click += (object _, RoutedEventArgs _) =>
		{
			SetCreepMode(2);
		};
		Sync84Buttons();
	}

	private static void Seg(Wpf.Ui.Controls.Button b, bool on)
	{
		b.Appearance = ((!on) ? ControlAppearance.Secondary : ControlAppearance.Primary);
	}

	private void Sync84Buttons()
	{
		Seg(PlaceCentre, _placement == 0);
		Seg(PlaceTopLeft, _placement == 1);
		Seg(PlaceTrim, _placement == 2);
		Seg(Turn0, _blockTurn == 0);
		Seg(Turn90, _blockTurn == 90);
		Seg(Turn180, _blockTurn == 180);
		Seg(Bk2, _bkUp == 2);
		Seg(Bk4, _bkUp == 4);
		Seg(Bk8, _bkUp == 8);
		Seg(Bk16, _bkUp == 16);
		Seg(Bk32, _bkUp == 32);
		Seg(BkSaddle, !_bkPerfect);
		Seg(BkPerfect, _bkPerfect);
		Seg(BkSheetwise, _bkPrintAs == 0);
		Seg(BkTurn, _bkPrintAs == 1);
		Seg(BkTumble, _bkPrintAs == 2);
		Seg(CreepIn, _creepMode == 0);
		Seg(CreepOut, _creepMode == 1);
		Seg(CreepBoth, _creepMode == 2);
		BkSigPanel.Visibility = ((!_bkPerfect) ? Visibility.Collapsed : Visibility.Visible);
		SideMarginsShown();
	}

	private void SideMarginsShown()
	{
		bool valueOrDefault = SideMarginsCheck.IsChecked == true;
		if (valueOrDefault && !SideMarginsGrid.IsVisible && MarginTBox.Value.GetValueOrDefault() == 0.0 && MarginBBox.Value.GetValueOrDefault() == 0.0 && MarginLBox.Value.GetValueOrDefault() == 0.0 && MarginRBox.Value.GetValueOrDefault() == 0.0)
		{
			_suppress = true;
			NumericBox marginTBox = MarginTBox;
			NumericBox marginBBox = MarginBBox;
			NumericBox marginLBox = MarginLBox;
			double? num = (MarginRBox.Value = MarginBox.Value.GetValueOrDefault());
			double? num3 = (marginLBox.Value = num);
			double? value = (marginBBox.Value = num3);
			marginTBox.Value = value;
			_suppress = false;
		}
		SideMarginsGrid.Visibility = ((!valueOrDefault) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void SetPlacement(int v)
	{
		_placement = v;
		Sync84Buttons();
		_fitOnNextRender = true;
		Recompute();
	}

	private void SetTurn(int v)
	{
		_blockTurn = v;
		Sync84Buttons();
		Recompute();
	}

	private void SetBookletUp(int v)
	{
		_bkUp = v;
		Sync84Buttons();
		_fitOnNextRender = true;
		Recompute();
	}

	private void SetBinding(bool perfect)
	{
		_bkPerfect = perfect;
		Sync84Buttons();
		Recompute();
	}

	private void SetCreepMode(int v)
	{
		_creepMode = v;
		Sync84Buttons();
		Recompute();
	}

	private void SetPrintAs(int v)
	{
		_bkPrintAs = v;
		Sync84Buttons();
		_fitOnNextRender = true;
		_currentView = 0;
		Recompute();
	}

	private void Read84(ImpositionSettings s)
	{
		s.GapYMm = (_gapYLinked ? double.NaN : Units.ToMm(GapYBox.Value.GetValueOrDefault(), _unit));
		s.GapList = GapListBox.Text ?? "";
		s.SideMargins = SideMarginsCheck.IsChecked == true;
		s.MarginTopMm = Units.ToMm(MarginTBox.Value.GetValueOrDefault(), _unit);
		s.MarginBottomMm = Units.ToMm(MarginBBox.Value.GetValueOrDefault(), _unit);
		s.MarginLeftMm = Units.ToMm(MarginLBox.Value.GetValueOrDefault(), _unit);
		s.MarginRightMm = Units.ToMm(MarginRBox.Value.GetValueOrDefault(), _unit);
		s.Placement = _placement;
		s.BlockTurn = _blockTurn;
		s.TrimBox = TrimBoxCheck.IsChecked == true;
		s.CutFlow = Flows[Math.Clamp(CutFlowCombo.SelectedIndex, 0, Flows.Length - 1)];
		s.CutRightToLeft = CutRtlCheck.IsChecked == true;
		s.CutBottomToTop = CutBtuCheck.IsChecked == true;
		s.FlipRule = FlipBox.Text ?? "";
		s.ShuffleRule = ((_mode == LayoutMode.NUp) ? (ShuffleBox.Text ?? "") : "");
		s.LayoutCopiesX = (int)Math.Round(LayCopiesXBox.Value ?? 1.0);
		s.LayoutCopiesY = (int)Math.Round(LayCopiesYBox.Value ?? 1.0);
		s.SheetOrder = Math.Clamp(SheetOrderCombo.SelectedIndex, 0, 3);
		s.BookletUp = _bkUp;
		s.PerfectBound = _bkPerfect;
		s.SheetsPerSignature = (int)Math.Round(BkSigBox.Value ?? 1.0);
		s.EvenSignatures = BkEvenCheck.IsChecked == true;
		s.CollatingMarks = BkCollateCheck.IsChecked == true;
		s.BookletPrintAs = _bkPrintAs;
		s.RightToLeft = BkRtlCheck.IsChecked == true;
		s.BlanksInMiddle = BkMiddleCheck.IsChecked == true;
		s.CreepMode = _creepMode;
		s.CreepTotalMm = CreepTotalBox.Value.GetValueOrDefault();
	}

	private void UpdatePanel84(bool single, bool booklet, bool dutch, bool cut)
	{
		BookletPanel.Visibility = ((!booklet) ? Visibility.Collapsed : Visibility.Visible);
		PlaceExpander.Visibility = ((!single || dutch) ? Visibility.Collapsed : Visibility.Visible);
		System.Windows.Controls.TextBlock gapYLabel = GapYLabel;
		Visibility visibility = (GapYBox.Visibility = ((!single || dutch) ? Visibility.Collapsed : Visibility.Visible));
		gapYLabel.Visibility = visibility;
		CutFlowPanel.Visibility = ((!(single & cut)) ? Visibility.Collapsed : Visibility.Visible);
		MoreLayoutPanel.Visibility = ((!single || booklet || dutch) ? Visibility.Collapsed : Visibility.Visible);
		ShufflePanel.Visibility = ((!single || cut || booklet || dutch) ? Visibility.Collapsed : Visibility.Visible);
		SheetOrderPanel.Visibility = ((!single || booklet || !_duplex) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void BookletStatusText(ImpositionSettings s)
	{
		try
		{
			(int, int, int, int, int, int, string, int) tuple = ImpositionEngine.BookletSummary(_pageCount, s);
			string value = ((tuple.Item2 > 0) ? $" (+{tuple.Item2} blank{((tuple.Item2 == 1) ? "" : "s")}{(s.BlanksInMiddle ? " in the middle" : "")})" : "");
			string value2 = (s.PerfectBound ? $"{tuple.Item4} signature(s) of {tuple.Item5} sheet(s)" : $"{tuple.Item3} nested sheet(s)");
			string value3 = ((s.BookletPrintAs == 0) ? $"{tuple.Item3} sheet(s), front and back" : $"{tuple.Item3} plate(s), each printed both sides and cut in two");
			string text = ((_sourceForm == null) ? null : ImpositionEngine.BookletFitWarning(_sourceForm, s));
			BookletFitWarn.Text = text ?? "";
			BookletFitWarn.Visibility = ((text == null) ? Visibility.Collapsed : Visibility.Visible);
			BookletStatus.Text = $"{_pageCount} pages → {tuple.Item1}{value}  ·  {value2}  ·  {value3}  ·  {tuple.Item6} pages a sheet: {tuple.Item7}";
			double valueOrDefault = CreepBox.Value.GetValueOrDefault();
			System.Windows.Controls.TextBlock creepHint = CreepHint;
			string text2;
			if (s.CreepTotalMm > 0.0)
			{
				text2 = $"The innermost sheet's pages move {s.CreepTotalMm:0.##} mm; the others in steps toward the outside.";
			}
			else
			{
				text2 = ((valueOrDefault > 0.0) ? $"From the paper: about {valueOrDefault * (double)Math.Max(0, tuple.Item5 - 1):0.##} mm for {tuple.Item5} nested sheet(s)." : "Inner pages shift toward the spine so margins stay even after the fore-edge trim. Leave 0 for thin booklets.");
			}
			creepHint.Text = text2;
		}
		catch
		{
		}
	}

	private static List<SheetMark> LoadDefaultMarks()
	{
		try
		{
			List<SheetMark> marksDefault = AppSettingsStore.Load().MarksDefault;
			if (marksDefault != null)
			{
				return MarkSet.Clone(marksDefault);
			}
		}
		catch
		{
		}
		return MarkSet.Default();
	}

	private void WireMarks()
	{
		MarksBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ToggleMarksPopup();
		};
		MarksEditBtn.Click += (object _, RoutedEventArgs _) =>
		{
			OpenMarks(null);
		};
		MarksAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			OpenMarks(null, showAdd: true);
		};
		MarksPanel.CloseRequested += () =>
		{
			MarksPopup.IsOpen = false;
		};
		MarksPanel.Changed += OnMarksChanged;
		MarksPanel.DefaultRequested += () =>
		{
			try
			{
				AppSettings appSettings = AppSettingsStore.Load();
				appSettings.MarksDefault = MarkSet.Clone(_marks);
				AppSettingsStore.Save(appSettings);
			}
			catch
			{
			}
		};
		MarksPanel.PickFile = PickMarkFile;
		MarksPanel.Load(_marks);
		RefreshMarksCard();
		UpdateMarksPill();
	}

	private void OnMarksChanged()
	{
		RefreshMarksCard();
		UpdateMarksPill();
		ScheduleRecompute();
	}

	private void SetMarks(List<SheetMark> list)
	{
		_marks = list;
		MarksPanel.Load(_marks);
		RefreshMarksCard();
		UpdateMarksPill();
	}

	internal void SetCropMarksOn()
	{
		SheetMark sheetMark = _marks.FirstOrDefault((SheetMark m) => m.Kind == "crop");
		if (sheetMark == null)
		{
			sheetMark = MarkKinds.New("crop");
			sheetMark.Where = 0;
			_marks.Insert(0, sheetMark);
		}
		sheetMark.On = true;
		MarksPanel.Load(_marks, sheetMark);
		RefreshMarksCard();
		UpdateMarksPill();
	}

	private void ToggleMarksPopup()
	{
		if (MarksPopup.IsOpen)
		{
			MarksPopup.IsOpen = false;
		}
		else
		{
			OpenMarks(null);
		}
	}

	private void OpenMarks(SheetMark? select, bool showAdd = false)
	{
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		//IL_003f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0044: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_007b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		//IL_0068: Unknown result type (might be due to invalid IL or missing references)
		//IL_0069: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		GlobalPopup.IsOpen = false;
		double topDip = 120.0;
		try
		{
			Point val = MarksBtn.PointToScreen(new Point(0.0, MarksBtn.ActualHeight + 10.0));
			PresentationSource presentationSource = PresentationSource.FromVisual(this);
			if (presentationSource?.CompositionTarget != null)
			{
				Matrix transformFromDevice = presentationSource.CompositionTarget.TransformFromDevice;
				val = transformFromDevice.Transform(val);
			}
			double y = val.Y;
			Rect workArea = SystemParameters.WorkArea;
			topDip = y - workArea.Top;
		}
		catch
		{
		}
		MarksPanel.PrepareToOpen(topDip);
		if (select != null)
		{
			MarksPanel.Select(select);
		}
		MarksPopup.IsOpen = true;
		if (showAdd)
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				MarksPanel.ShowAddMenu(MarksPanel.AddBtn);
			}), (DispatcherPriority)6, Array.Empty<object>());
		}
	}

	private void UpdateMarksPill()
	{
		int num = Enumerable.Count(_marks, (SheetMark m) => m.On);
		MarksBtn.Content = ((num > 0) ? $"Marks · {num} on ▾" : "Marks ▾");
		FitToolbar();
	}

	private void RefreshMarksCard()
	{
		MarksCardRows.Children.Clear();
		if (_marks.Count == 0)
		{
			MarksCardRows.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "No marks on this job.",
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary"),
				FontSize = 11.5,
				Margin = new Thickness(1.0, 0.0, 0.0, 0.0)
			});
		}
		foreach (SheetMark item in _marks.Take(5))
		{
			SheetMark mark = item;
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = (string.IsNullOrWhiteSpace(item.Name) ? MarkKinds.Of(item.Kind).Title : item.Name),
				FontSize = 12.5,
				TextTrimming = TextTrimming.CharacterEllipsis
			};
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = MarkSet.Summary(item),
				FontSize = 10.5,
				TextTrimming = TextTrimming.CharacterEllipsis,
				Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary")
			};
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(8.0, 0.0, 6.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center,
				Opacity = (item.On ? 1.0 : 0.55)
			};
			stackPanel.Children.Add(textBlock);
			stackPanel.Children.Add(element);
			ToggleSwitch sw = new ToggleSwitch
			{
				IsChecked = item.On,
				VerticalAlignment = VerticalAlignment.Center
			};
			AutomationProperties.SetName((DependencyObject)(object)sw, textBlock.Text + " on or off");
			sw.Checked += (object _, RoutedEventArgs _) =>
			{
				mark.On = true;
				MarksPanel.RefreshList();
				OnMarksChanged();
			};
			sw.Unchecked += (object _, RoutedEventArgs _) =>
			{
				mark.On = false;
				MarksPanel.RefreshList();
				OnMarksChanged();
			};
			Border border = MarksPanel.Tile(item.Kind, 22.0);
			border.Opacity = (item.On ? 1.0 : 0.55);
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 3.0, 0.0, 3.0),
				Background = System.Windows.Media.Brushes.Transparent,
				Cursor = System.Windows.Input.Cursors.Hand,
				ToolTip = "Open this mark's settings"
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.Children.Add(border);
			Grid.SetColumn(stackPanel, 1);
			grid.Children.Add(stackPanel);
			Grid.SetColumn(sw, 2);
			grid.Children.Add(sw);
			grid.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
			{
				object originalSource = e.OriginalSource;
				for (DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null); val != null; val = VisualTreeHelper.GetParent(val))
				{
					if ((object)val == sw)
					{
						return;
					}
				}
				OpenMarks(mark);
			};
			MarksCardRows.Children.Add(grid);
		}
		int num = _marks.Count - 5;
		MarksCardMore.Text = ((num > 0) ? $"+ {num} more in the list" : "");
		MarksCardMore.Visibility = ((num <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private string? PickMarkFile()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Title = "Picture or PDF for the mark",
			Filter = "Pictures and PDF (*.png;*.jpg;*.jpeg;*.pdf)|*.png;*.jpg;*.jpeg;*.pdf|All files (*.*)|*.*"
		};
		bool staysOpen = MarksPopup.StaysOpen;
		MarksPopup.StaysOpen = true;
		try
		{
			return (openFileDialog.ShowDialog(this) == true) ? openFileDialog.FileName : null;
		}
		finally
		{
			MarksPopup.StaysOpen = staysOpen;
			MarksPopup.IsOpen = true;
		}
	}

	private static string MarksNote(MarkReport? r)
	{
		if (r == null)
		{
			return "";
		}
		if (r.Skipped > 0)
		{
			string text = r.Notes.FirstOrDefault() ?? "";
			return $"  ·  ⚠ {r.Skipped} mark part(s) left out — they would touch artwork or another mark (red in the preview)" + ((text.Length > 0) ? (" · " + text) : "");
		}
		if (r.Notes.Count <= 0)
		{
			return "";
		}
		return "  ·  " + r.Notes[0];
	}

	private static void OpenCheck(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_openFails++;
		}
	}

	private static string OpenBook(string dir, string name, int pages, byte r, byte g, byte b, double wMm = 100.0, double hMm = 150.0)
	{
		string text = System.IO.Path.Combine(dir, name);
		using PdfDocument pdfDocument = new PdfDocument();
		for (int i = 0; i < pages; i++)
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(wMm);
			pdfPage.Height = XUnit.FromMillimeter(hMm);
			using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
			xGraphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(r, g, b)), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
		}
		pdfDocument.Save(text);
		return text;
	}

	private static char Hue(ImageSource? src)
	{
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		if (!(src is BitmapSource { PixelWidth: >=4, PixelHeight: >=4 } bitmapSource))
		{
			return '-';
		}
		FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(bitmapSource, PixelFormats.Bgra32, null, 0.0);
		int pixelWidth = formatConvertedBitmap.PixelWidth;
		int pixelHeight = formatConvertedBitmap.PixelHeight;
		long num = 0L;
		long num2 = 0L;
		long num3 = 0L;
		int num4 = 0;
		byte[] array = new byte[4];
		for (int i = 1; i < 8; i++)
		{
			for (int j = 1; j < 8; j++)
			{
				formatConvertedBitmap.CopyPixels(new Int32Rect(pixelWidth * j / 8, pixelHeight * i / 8, 1, 1), array, 4, 0);
				if ((array[2] <= 235 || array[1] <= 235 || array[0] <= 235) && (Math.Abs(array[2] - array[1]) >= 25 || Math.Abs(array[1] - array[0]) >= 25))
				{
					num += array[2];
					num2 += array[1];
					num3 += array[0];
					num4++;
				}
			}
		}
		if (num4 == 0)
		{
			return '-';
		}
		if (num <= num2 || num <= num3)
		{
			if (num2 <= num3)
			{
				return 'B';
			}
			return 'G';
		}
		return 'R';
	}

	internal static int RunOpenSelfTest()
	{
		_openFails = 0;
		string text = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SunderAI-open-selftest-" + Environment.ProcessId);
		Directory.CreateDirectory(text);
		try
		{
			string red = OpenBook(text, "red.pdf", 6, 208, 32, 32);
			string blue = OpenBook(text, "blue.pdf", 4, 32, 48, 208);
			string green = OpenBook(text, "green.pdf", 9, 32, 160, 48, 90.0, 54.0);
			var (ok, text2) = TempPlace.SelfCheck();
			OpenCheck(ok, "9.5.4 temp places: " + text2);
			bool[] array = new bool[2] { true, false };
			int num = 0;
			while (num < array.Length)
			{
				bool flag = array[num];
				string how = (flag ? "(drawn at once)" : "(drawn beside the window, as on a customer's PC)");
				PromptWindow.Headless = flag;
				MainWindow win = new MainWindow();
				UIElement element = (UIElement)win.Content;
				win.Content = null;
				Grid host = new Grid
				{
					Width = 1400.0,
					Height = 900.0,
					Background = System.Windows.Media.Brushes.White
				};
				host.Children.Add(element);
				Lay();
				win.SetMode(LayoutMode.NUp);
				win.LoadPdfFile(red);
				OpenCheck(Shown('R') == 'R' && win._pageCount == 6 && win._inputPath == red, "a first file opens " + how, $"{Hue(win.PreviewImage.Source)} {win._pageCount}");
				win.LoadPdfFile(blue);
				OpenCheck(Shown('B') == 'B' && win._pageCount == 4 && win._inputPath == blue, "a second file opened over it replaces it " + how, $"{Hue(win.PreviewImage.Source)} {win._pageCount} {System.IO.Path.GetFileName(win._inputPath)}");
				win.OpenFiles(new string[1] { green });
				OpenCheck(Shown('G') == 'G' && win._pageCount == 9, "a third, dropped on the window, replaces that " + how, $"{Hue(win.PreviewImage.Source)} {win._pageCount}");
				win.CloseFile();
				WindowAudit.Pump(600);
				OpenCheck(win._sourceForm == null && win._inputPath == null && win.PreviewImage.Source == null, "Close file leaves nothing open and nothing on the canvas " + how, Hue(win.PreviewImage.Source));
				win.LoadPdfFile(blue);
				OpenCheck(Shown('B') == 'B' && win._pageCount == 4, "after Close file, another file opens — not the one that was there " + how, $"{Hue(win.PreviewImage.Source)} {win._pageCount}");
				win.LoadPdfFile(red);
				win.LoadPdfFile(green);
				win.LoadPdfFile(blue);
				win.LoadPdfFile(red);
				OpenCheck(Shown('R') == 'R' && win._pageCount == 6 && win._inputPath == red, "four files opened in one breath: the last one is shown " + how, $"{Hue(win.PreviewImage.Source)} {win._pageCount}");
				string text3 = System.IO.Path.Combine(text, flag ? "job_h.pdf" : "job.pdf");
				File.Copy(red, text3, overwrite: true);
				win.LoadPdfFile(text3);
				OpenCheck(Shown('R') == 'R' && win._pageCount == 6, "a job file opens " + how);
				bool ok2 = true;
				try
				{
					File.Copy(blue, text3, overwrite: true);
				}
				catch (Exception ex)
				{
					ok2 = false;
					Console.WriteLine("      (" + ex.Message + ")");
				}
				OpenCheck(ok2, "the open file can be saved over by the program that made it (PrintJi does not hold it locked) " + how);
				win.LoadPdfFile(text3);
				OpenCheck(Shown('B') == 'B' && win._pageCount == 4, "opened again under the same name, the NEW contents show — not the old pages " + how, $"{Hue(win.PreviewImage.Source)} {win._pageCount}");
				win.CloseFile();
				try
				{
					File.Copy(green, text3, overwrite: true);
				}
				catch
				{
				}
				win.LoadPdfFile(text3);
				OpenCheck(Shown('G') == 'G' && win._pageCount == 9, "…and again after Close file " + how, $"{Hue(win.PreviewImage.Source)} {win._pageCount}");
				string workPath;
				int ok3;
				if (!flag)
				{
					string text4 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Temp7_zzopenselftest.zip");
					Directory.CreateDirectory(text4);
					string text5 = System.IO.Path.Combine(text4, "card.pdf");
					File.Copy(red, text5, overwrite: true);
					win.LoadPdfFile(text5);
					bool flag2 = Shown('R') == 'R';
					workPath = win._workPath;
					OpenCheck(flag2 && win._inputPath == text5 && workPath != null && !string.Equals(workPath, text5, StringComparison.OrdinalIgnoreCase) && File.Exists(workPath), "a file opened from inside a ZIP is worked from PrintJi's own copy, its own name kept " + how, workPath);
					try
					{
						Directory.Delete(text4, recursive: true);
					}
					catch
					{
					}
					if (!File.Exists(text5))
					{
						string sourcePath = win.SourcePath;
						if (sourcePath != null && File.Exists(sourcePath))
						{
							ok3 = ((win._pageCount == 6) ? 1 : 0);
							goto IL_08f6;
						}
					}
					ok3 = 0;
					goto IL_08f6;
				}
				goto IL_0a21;
				IL_0a21:
				win.SetPreviewStrip(all: true);
				win.LoadPdfFile(red);
				WindowAudit.Pump(15000, () => win._thumbCache.Count >= 1);
				OpenCheck(win._thumbCache.Count >= 1 && win._thumbCache.Values.All((ImageSource t) => Hue(t) == 'R'), "all sheets: the strip is drawn from the open file " + how, win._thumbCache.Count);
				win.LoadPdfFile(green);
				WindowAudit.Pump(20000, () => win._inputPath == green && win._thumbCache.Count >= 2 && !win._thumbWorking);
				WindowAudit.Pump(600);
				OpenCheck(win._inputPath == green && win._thumbCache.Count >= 1 && win._thumbCache.Values.All((ImageSource t) => Hue(t) == 'G'), "all sheets: another file opened while the strip is still drawing — every picture is from the NEW file " + how, string.Join("", win._thumbCache.Values.Select(Hue)));
				win.LoadPdfFile(red);
				win.LoadPdfFile(blue);
				WindowAudit.Pump(20000, () => win._inputPath == blue && win._thumbCache.Count >= 2 && !win._thumbWorking);
				WindowAudit.Pump(600);
				OpenCheck(win._inputPath == blue && win._thumbCache.Count >= 1 && win._thumbCache.Values.All((ImageSource t) => Hue(t) == 'B'), "all sheets: two files in one breath — the strip shows only the last " + how, string.Join("", win._thumbCache.Values.Select(Hue)));
				win.CloseFile();
				WindowAudit.Pump(600);
				OpenCheck(win._thumbCache.Count == 0 && win._thumbQueue.Count == 0, "all sheets: Close file empties the strip " + how, win._thumbCache.Count);
				win.SetPreviewStrip(all: false);
				win.LoadPdfFile(green);
				OpenCheck(Shown('G') == 'G', "back to one sheet at a time, the next file opens " + how, Hue(win.PreviewImage.Source));
				win.CloseFile();
				WindowAudit.Pump(300);
				if (!flag)
				{
					win.CloseFile();
					WindowAudit.Pump(300);
				}
				else
				{
					Module("Side Binding", () =>
					{
						win.SetSideBindMode(on: true);
					}, (string f) =>
					{
						win.SbAddPaths(new string[1] { f });
					}, replaces: true, picture: true);
					Module("Border Fit", () =>
					{
						win.SetBorderMode(on: true);
					}, (string f) =>
					{
						win.BfAddPaths(new string[1] { f });
					}, replaces: false, picture: true);
					Module("PDF Editor", () =>
					{
						win.SetPeMode(on: true);
					}, (string f) =>
					{
						win.PeLoad(f);
					}, replaces: true, picture: true);
					Module("Press Check", () =>
					{
						win.SetPressMode(on: true);
					}, (string f) =>
					{
						win.PressOpen(f);
					}, replaces: true, picture: true);
					Module("PDF Tools", () =>
					{
						win.SetPdfMode(on: true);
					}, (string f) =>
					{
						win.PdfAddPaths(new string[1] { f });
					}, replaces: false, picture: false);
					Module("Plate", () =>
					{
						win.SetPlateMode(on: true);
					}, (string f) =>
					{
						win.PlateAddPaths(new string[1] { f });
					}, replaces: false, picture: false);
					Module("Gang up", () =>
					{
						win.SetGangMode(on: true);
					}, (string f) =>
					{
						win.OpenFiles(new string[1] { f });
					}, replaces: false, picture: false);
					Module("Shrink", () =>
					{
						win.SetShrinkMode(on: true);
					}, (string f) =>
					{
						win.ShrinkAddPaths(new string[1] { f });
					}, replaces: false, picture: false);
					Module("VDP", () =>
					{
						win.SetVdpMode(on: true);
					}, (string f) =>
					{
						win.VdpSetTemplate(f);
					}, replaces: true, picture: false);
					win.SetBorderMode(on: true);
					win.BfAddPaths(new string[1] { red });
					win.SetMode(LayoutMode.NUp);
					win.LoadPdfFile(blue);
					OpenCheck(Shown('B') == 'B', "N-up with a file, Border Fit with another " + how);
					win.CloseFile();
					WindowAudit.Pump(400);
					win.SetBorderMode(on: true);
					OpenCheck(win.OpenCountForAudit() == 6, "Close file in N-up leaves Border Fit's pages alone " + how, win.OpenCountForAudit());
					win.CloseFile();
					win.SetMode(LayoutMode.NUp);
					WindowAudit.Pump(300);
				}
				num++;
				continue;
				IL_08f6:
				OpenCheck((byte)ok3 != 0, "…Windows empties the ZIP's folder: the copy the export reads is still there " + how);
				OpenCheck(SourceGoneText("card.pdf").Contains("no longer where it was opened from"), "a file gone without a copy is told in plain words, not PdfSharp's");
				win.CloseFile();
				WindowAudit.Pump(300);
				OpenCheck(workPath == null || !File.Exists(workPath), "Close file removes PrintJi's copy " + how);
				string text6 = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "zz-open-selftest-" + Environment.ProcessId + ".pdf");
				File.Copy(blue, text6, overwrite: true);
				win.LoadPdfFile(text6);
				OpenCheck(Shown('B') == 'B' && string.Equals(win._workPath, text6, StringComparison.OrdinalIgnoreCase), "a file in an ordinary folder is read as it is (no copy) " + how, win._workPath);
				win.CloseFile();
				WindowAudit.Pump(300);
				try
				{
					File.Delete(text6);
				}
				catch
				{
				}
				goto IL_0a21;
				void Lay()
				{
					//IL_0018: Unknown result type (might be due to invalid IL or missing references)
					//IL_004c: Unknown result type (might be due to invalid IL or missing references)
					host.Measure(new Size(1400.0, 900.0));
					host.Arrange(new Rect(0.0, 0.0, 1400.0, 900.0));
					host.UpdateLayout();
				}
				void Module(string name, Action on, Action<string> open, bool replaces, bool picture)
				{
					on();
					Lay();
					open(red);
					WindowAudit.Pump(20000, () => win.OpenCountForAudit() > 0 && (!picture || Hue(win.PreviewImage.Source) == 'R'));
					int n1 = win.OpenCountForAudit();
					OpenCheck(n1 > 0 && (!picture || Hue(win.PreviewImage.Source) == 'R'), name + ": a first file opens " + how, $"{n1} {Hue(win.PreviewImage.Source)}");
					open(blue);
					WindowAudit.Pump(20000, () => ((!picture || Hue(win.PreviewImage.Source) == 'B') && win.OpenCountForAudit() != n1) || (replaces && Hue(win.PreviewImage.Source) == 'B'));
					WindowAudit.Pump(500);
					int num2 = win.OpenCountForAudit();
					bool num3;
					if (!replaces)
					{
						num3 = num2 > n1;
					}
					else
					{
						if (num2 <= 0)
						{
							goto IL_0170;
						}
						num3 = num2 != 0;
					}
					if (!num3)
					{
						goto IL_0170;
					}
					int ok4 = ((!picture || Hue(win.PreviewImage.Source) == 'B') ? 1 : 0);
					goto IL_0171;
					IL_0171:
					OpenCheck((byte)ok4 != 0, $"{name}: a second file {(replaces ? "replaces the first" : "joins the list")}{(picture ? " and is the one on the canvas" : "")} {how}", $"{n1}->{num2} {Hue(win.PreviewImage.Source)}");
					win.CloseFile();
					WindowAudit.Pump(900);
					Lay();
					OpenCheck(win.OpenCountForAudit() == 0 && (!picture || Hue(win.PreviewImage.Source) == '-'), name + ": Close file empties it — nothing of the old file is left on the canvas " + how, $"{win.OpenCountForAudit()} {Hue(win.PreviewImage.Source)}");
					open(green);
					WindowAudit.Pump(20000, () => win.OpenCountForAudit() > 0 && (!picture || Hue(win.PreviewImage.Source) == 'G'));
					WindowAudit.Pump(400);
					OpenCheck(win.OpenCountForAudit() > 0 && (!picture || Hue(win.PreviewImage.Source) == 'G'), name + ": the next file opens — and it is that one " + how, $"{win.OpenCountForAudit()} {Hue(win.PreviewImage.Source)}");
					win.CloseFile();
					WindowAudit.Pump(400);
					return;
					IL_0170:
					ok4 = 0;
					goto IL_0171;
				}
				char Shown(char want)
				{
					WindowAudit.Pump(15000, () => Hue(win.PreviewImage.Source) == want);
					WindowAudit.Pump(400);
					Lay();
					return Hue(win.PreviewImage.Source);
				}
			}
		}
		catch (Exception ex2)
		{
			OpenCheck(ok: false, "the test ran to its end", ex2.GetType().Name + ": " + ex2.Message + " @ " + ex2.StackTrace?.Split('\n').FirstOrDefault()?.Trim());
		}
		finally
		{
			PromptWindow.Headless = true;
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
		Console.WriteLine((_openFails == 0) ? "OPEN SELFTEST PASS" : (_openFails + " OPEN CHECK(S) FAILED"));
		return (_openFails != 0) ? 1 : 0;
	}

	private void WirePageSteps()
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0006: Unknown result type (might be due to invalid IL or missing references)
		//IL_001c: Expected Obj, but got Unknown
		_stepsTimer = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(400L)
		};
		_stepsTimer.Tick += (object? _, EventArgs _) =>
		{
			_stepsTimer.Stop();
			RunStepsNow();
		};
		StepsAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShowStepsAddMenu();
		};
		Closed += (object? _, EventArgs _) =>
		{
			try
			{
				_stepsCts?.Cancel();
			}
			catch
			{
			}
			DropStepsCopy();
		};
		RefreshStepsCard();
	}

	private void OpenBatch()
	{
		Telemetry.Log("module", "batch");
		BatchWindow.Open(this);
	}

	private void OpenHotFolders()
	{
		HotFoldersWindow hotFoldersWindow = new HotFoldersWindow();
		hotFoldersWindow.Owner = this;
		hotFoldersWindow.ShowDialog();
		GlobalPanel.RefreshHotLine();
	}

	internal void SetPageSteps(List<PageStep>? steps)
	{
		_steps = PageSteps.CloneList(steps);
		_stepOpen = null;
		RefreshStepsCard();
		StepsChanged(now: true);
	}

	private void StepsChanged(bool now = false)
	{
		RefreshStepsSummaries();
		if (_inputPath == null)
		{
			return;
		}
		DispatcherTimer? stepsTimer = _stepsTimer;
		if (stepsTimer != null)
		{
			stepsTimer.Stop();
		}
		if (now)
		{
			RunStepsNow();
			return;
		}
		DispatcherTimer? stepsTimer2 = _stepsTimer;
		if (stepsTimer2 != null)
		{
			stepsTimer2.Start();
		}
	}

	private Task RunStepsNow()
	{
		DispatcherTimer? stepsTimer = _stepsTimer;
		if (stepsTimer != null)
		{
			stepsTimer.Stop();
		}
		string raw = _workPath ?? _inputPath;
		if (raw == null)
		{
			return Task.CompletedTask;
		}
		int gen = ++_stepsGen;
		try
		{
			_stepsCts?.Cancel();
		}
		catch
		{
		}
		if (!PageSteps.Any(_steps))
		{
			_stepsError = "";
			if (_stepsPath != null)
			{
				SwapSource(null);
			}
			RefreshStepsNote();
			return Task.CompletedTask;
		}
		CancellationTokenSource cts = new CancellationTokenSource();
		_stepsCts = cts;
		List<PageStep> snap = PageSteps.CloneList(_steps);
		string dst = TempFiles.Work("steps_", ".pdf");
		StepsNote.Text = "Running the page steps…";
		StepsNote.Foreground = (System.Windows.Media.Brush)FindResource("TextTertiary");
		StepsNote.Visibility = Visibility.Visible;
		_stepsTask = Task.Run(() => PageSteps.Apply(raw, snap, dst, cts.Token), cts.Token).ContinueWith((Task<int> t) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (gen != _stepsGen || t.IsCanceled)
				{
					try
					{
						File.Delete(dst);
						return;
					}
					catch
					{
						return;
					}
				}
				if (t.IsFaulted)
				{
					try
					{
						File.Delete(dst);
					}
					catch
					{
					}
					Exception ex = t.Exception?.GetBaseException();
					_stepsError = ((ex is InvalidOperationException) ? ex.Message : ("The page steps could not run: " + ex?.Message));
					if (_stepsPath != null)
					{
						SwapSource(null);
					}
					StatusText.Text = _stepsError;
					RefreshStepsNote();
				}
				else
				{
					_stepsError = "";
					SwapSource(dst);
				}
			}), Array.Empty<object>());
		}, TaskScheduler.Default);
		return _stepsTask;
	}

	private async Task EnsureStepsReady()
	{
		DispatcherTimer? stepsTimer = _stepsTimer;
		if (stepsTimer != null && stepsTimer.IsEnabled)
		{
			_stepsTimer.Stop();
			await RunStepsNow();
		}
		Task stepsTask = _stepsTask;
		if (stepsTask != null && !stepsTask.IsCompleted)
		{
			try
			{
				await stepsTask;
			}
			catch
			{
			}
		}
		await ((DispatcherObject)this).Dispatcher.InvokeAsync((Action)(() =>
		{
		}), (DispatcherPriority)4);
	}

	private void SwapSource(string? stepped)
	{
		string text = _workPath ?? _inputPath;
		if (text == null)
		{
			return;
		}
		string stepsPath = _stepsPath;
		try
		{
			XPdfForm sourceForm = XPdfForm.FromFile(stepped ?? text);
			_sourceForm?.Dispose();
			_sourceForm = sourceForm;
			_stepsPath = stepped;
		}
		catch (Exception ex)
		{
			StatusText.Text = "Could not open the stepped pages: " + ex.Message;
			if (stepped != null)
			{
				try
				{
					File.Delete(stepped);
					return;
				}
				catch
				{
					return;
				}
			}
			return;
		}
		if (stepsPath != null && !string.Equals(stepsPath, stepped, StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				File.Delete(stepsPath);
			}
			catch
			{
			}
		}
		ThumbsForget();
		_pageCount = _sourceForm.PageCount;
		_currentView = 0;
		_fitOnNextRender = true;
		ReadDesignSize();
		RefreshStepsNote();
		Recompute();
	}

	private void ForgetSteps()
	{
		_stepsGen++;
		try
		{
			_stepsCts?.Cancel();
		}
		catch
		{
		}
		DispatcherTimer? stepsTimer = _stepsTimer;
		if (stepsTimer != null)
		{
			stepsTimer.Stop();
		}
		DropStepsCopy();
	}

	private void DropStepsCopy()
	{
		if (_stepsPath != null)
		{
			try
			{
				File.Delete(_stepsPath);
			}
			catch
			{
			}
		}
		_stepsPath = null;
		_stepsError = "";
	}

	private void RefreshStepsNote()
	{
		if (_stepsError.Length > 0)
		{
			StepsNote.Text = _stepsError;
			StepsNote.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(194, 52, 46));
			StepsNote.Visibility = Visibility.Visible;
		}
		else if (_stepsPath != null && _inputPath != null)
		{
			StepsNote.Text = $"{_rawPageCount} page{((_rawPageCount == 1) ? "" : "s")} in → {_pageCount} page{((_pageCount == 1) ? "" : "s")} out";
			StepsNote.Foreground = Tertiary;
			StepsNote.Visibility = Visibility.Visible;
		}
		else
		{
			StepsNote.Visibility = Visibility.Collapsed;
		}
	}

	private void RefreshStepsCard()
	{
		StepsRows.Children.Clear();
		_stepRows.Clear();
		if (_steps.Count == 0)
		{
			StepsRows.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "No steps: the file goes to the layout as it is.",
				Foreground = Tertiary,
				FontSize = 11.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(1.0, 0.0, 0.0, 0.0)
			});
		}
		for (int i = 0; i < _steps.Count; i++)
		{
			StepsRows.Children.Add(StepRow(_steps[i], i));
		}
		RefreshStepsNote();
	}

	private void RefreshStepsSummaries()
	{
		foreach (var (pageStep2, tuple2) in _stepRows)
		{
			tuple2.Item2.Text = PageSteps.Summary(pageStep2);
			tuple2.Item3.Opacity = (pageStep2.On ? 1.0 : 0.55);
		}
	}

	private FrameworkElement StepRow(PageStep s, int index)
	{
		PageStep step = s;
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
		{
			Text = PageSteps.Title(s.Kind),
			FontSize = 12.5,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		System.Windows.Controls.TextBlock textBlock2 = new System.Windows.Controls.TextBlock
		{
			Text = PageSteps.Summary(s),
			FontSize = 10.5,
			Foreground = Tertiary,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(7.0, 0.0, 4.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center,
			Opacity = (s.On ? 1.0 : 0.55)
		};
		stackPanel.Children.Add(textBlock);
		stackPanel.Children.Add(textBlock2);
		Border border = new Border
		{
			Width = 18.0,
			Height = 18.0,
			CornerRadius = new CornerRadius(9.0),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(232, 232, 238)),
			VerticalAlignment = VerticalAlignment.Center,
			Child = new System.Windows.Controls.TextBlock
			{
				Text = (index + 1).ToString(),
				FontSize = 10.5,
				FontWeight = FontWeights.SemiBold,
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(85, 85, 91)),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			}
		};
		ToggleSwitch sw = new ToggleSwitch
		{
			IsChecked = s.On,
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = "Run this step (switch off to keep it in the list unused)"
		};
		AutomationProperties.SetName((DependencyObject)(object)sw, PageSteps.Title(s.Kind) + " on or off");
		sw.Checked += (object _, RoutedEventArgs _) =>
		{
			step.On = true;
			StepsChanged();
		};
		sw.Unchecked += (object _, RoutedEventArgs _) =>
		{
			step.On = false;
			StepsChanged();
		};
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = ((s == _stepOpen) ? "\ue70e" : "\ue70d"),
			FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 10.0,
			Foreground = Tertiary,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(2.0, 0.0, 2.0, 0.0)
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.Children.Add(sw);
		Grid.SetColumn(border, 1);
		border.Margin = new Thickness(6.0, 0.0, 0.0, 0.0);
		grid.Children.Add(border);
		Grid.SetColumn(stackPanel, 2);
		grid.Children.Add(stackPanel);
		Grid.SetColumn(element, 3);
		grid.Children.Add(element);
		Border headBox = new Border
		{
			Child = grid,
			Padding = new Thickness(6.0, 5.0, 6.0, 5.0),
			Background = System.Windows.Media.Brushes.Transparent,
			Cursor = System.Windows.Input.Cursors.Hand,
			Focusable = true,
			ToolTip = "Show this step's settings",
			FocusVisualStyle = null
		};
		AutomationProperties.SetName((DependencyObject)(object)headBox, PageSteps.Title(s.Kind) + " settings");
		headBox.MouseLeftButtonUp += (object _, MouseButtonEventArgs e) =>
		{
			object originalSource = e.OriginalSource;
			for (DependencyObject val = (DependencyObject)((originalSource is DependencyObject) ? originalSource : null); val != null; val = VisualTreeHelper.GetParent(val))
			{
				if ((object)val == sw)
				{
					return;
				}
			}
			Toggle();
		};
		headBox.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0006: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Unknown result type (might be due to invalid IL or missing references)
			//IL_0009: Invalid comparison between Unknown and I4
			//IL_000b: Unknown result type (might be due to invalid IL or missing references)
			//IL_000e: Invalid comparison between Unknown and I4
			Key key = e.Key;
			if (((int)key == 6 || (int)key == 18) ? true : false)
			{
				Toggle();
				e.Handled = true;
			}
		};
		headBox.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			headBox.Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 242, 107, 29));
		};
		headBox.LostKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			headBox.Background = System.Windows.Media.Brushes.Transparent;
		};
		Border border2 = new Border
		{
			BorderBrush = (System.Windows.Media.Brush)FindResource("HairLine"),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(9.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0),
			Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 251, 253))
		};
		StackPanel stackPanel2 = new StackPanel
		{
			Children = { (UIElement)headBox }
		};
		if (s == _stepOpen)
		{
			StackPanel stackPanel3 = new StackPanel
			{
				Margin = new Thickness(10.0, 2.0, 10.0, 10.0)
			};
			StepEditor(stackPanel3, s);
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
			};
			wrapPanel.Children.Add(SmallStepBtn("↑ Up", index > 0, () =>
			{
				MoveStep(step, -1);
			}, "Move this step up"));
			wrapPanel.Children.Add(SmallStepBtn("↓ Down", index < _steps.Count - 1, () =>
			{
				MoveStep(step, 1);
			}, "Move this step down"));
			wrapPanel.Children.Add(SmallStepBtn("Remove", enabled: true, () =>
			{
				RemoveStep(step);
			}, "Remove this step"));
			stackPanel3.Children.Add(wrapPanel);
			stackPanel2.Children.Add(new Border
			{
				Height = 1.0,
				Background = (System.Windows.Media.Brush)FindResource("HairLine")
			});
			stackPanel2.Children.Add(stackPanel3);
		}
		border2.Child = stackPanel2;
		_stepRows[s] = (textBlock, textBlock2, stackPanel);
		return border2;
		void Toggle()
		{
			_stepOpen = ((_stepOpen == step) ? null : step);
			RefreshStepsCard();
		}
	}

	private static Wpf.Ui.Controls.Button SmallStepBtn(string label, bool enabled, Action go, string name)
	{
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = label,
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(9.0, 3.0, 9.0, 3.0),
			FontSize = 12.0,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0),
			IsEnabled = enabled
		};
		AutomationProperties.SetName((DependencyObject)(object)button, name);
		button.ToolTip = name;
		button.Click += (object _, RoutedEventArgs _) =>
		{
			go();
		};
		return button;
	}

	private void MoveStep(PageStep s, int dir)
	{
		int num = _steps.IndexOf(s);
		int num2 = num + dir;
		if (num >= 0 && num2 >= 0 && num2 < _steps.Count)
		{
			List<PageStep> steps = _steps;
			int index = num;
			List<PageStep> steps2 = _steps;
			int index2 = num2;
			PageStep value = _steps[num2];
			PageStep value2 = _steps[num];
			steps[index] = value;
			steps2[index2] = value2;
			RefreshStepsCard();
			StepsChanged();
		}
	}

	private void RemoveStep(PageStep s)
	{
		_steps.Remove(s);
		if (_stepOpen == s)
		{
			_stepOpen = null;
		}
		RefreshStepsCard();
		StepsChanged();
	}

	private void ShowStepsAddMenu()
	{
		System.Windows.Controls.ContextMenu contextMenu = new System.Windows.Controls.ContextMenu
		{
			PlacementTarget = StepsAddBtn,
			Placement = PlacementMode.Bottom
		};
		(string, string)[] kinds = PageSteps.Kinds;
		for (int i = 0; i < kinds.Length; i++)
		{
			(string, string) tuple = kinds[i];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			string kind = item;
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = item2
			};
			menuItem.Click += (object _, RoutedEventArgs _) =>
			{
				AddStep(kind);
			};
			contextMenu.Items.Add(menuItem);
		}
		contextMenu.IsOpen = true;
	}

	internal void AddStep(string kind)
	{
		PageStep pageStep = PageSteps.New(kind);
		_steps.Add(pageStep);
		_stepOpen = pageStep;
		RefreshStepsCard();
		StepsChanged();
	}

	private void StepEditor(StackPanel body, PageStep s)
	{
		string kind = s.Kind;
		if (kind == null)
		{
			return;
		}
		switch (kind.Length)
		{
		case 4:
			switch (kind[1])
			{
			case 'e':
				if (kind == "keep")
				{
					Label(body, "Pages");
					body.Children.Add(StepText(s.Pages, (string v) =>
					{
						s.Pages = v;
					}, "Pages to use"));
					Hint(body, "1-4, 9, 12-end · end-1 = the page before the last");
					body.Children.Add(StepCheck("Leave these out instead", s.Invert, (bool v) =>
					{
						s.Invert = v;
					}));
				}
				break;
			case 'i':
				if (kind == "size")
				{
					Label(body, "Cut size");
					body.Children.Add(StepCombo(new string[2] { "The file's trim box", "The whole page" }, s.CutFrom, (int v) =>
					{
						s.CutFrom = v;
					}, "Cut size"));
					Label(body, "Bleed");
					FrameworkElement bleedBox = StepNum(s.BleedMm, 0.0, 20.0, 0.5, (double v) =>
					{
						s.BleedMm = v;
					}, "Bleed in mm", "mm each side");
					body.Children.Add(StepCombo(new string[3] { "From the file", "Mirror the edges", "None" }, s.BleedFrom, (int v) =>
					{
						s.BleedFrom = v;
						bleedBox.Visibility = ((v == 2) ? Visibility.Collapsed : Visibility.Visible);
					}, "Bleed"));
					bleedBox.Visibility = ((s.BleedFrom == 2) ? Visibility.Collapsed : Visibility.Visible);
					bleedBox.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
					body.Children.Add(bleedBox);
					Hint(body, "No trim box in the file: the whole page is the cut size.");
				}
				break;
			case 'a':
				if (kind == "same")
				{
					Label(body, "Every page (mm)");
					body.Children.Add(TwoNums(s.WidthMm, s.HeightMm, (double v) =>
					{
						s.WidthMm = v;
					}, (double v) =>
					{
						s.HeightMm = v;
					}));
					Hint(body, "Centred. The art is cut or padded, never stretched.");
				}
				break;
			case 'u':
				if (kind == "turn")
				{
					Label(body, "Which pages");
					body.Children.Add(StepCombo(new string[5] { "All pages", "Landscape pages", "Portrait pages", "Odd pages", "Even pages" }, s.Which, (int v) =>
					{
						s.Which = v;
					}, "Which pages"));
					Label(body, "By");
					int selected = s.Degrees switch
					{
						180 => 1, 
						270 => 2, 
						_ => 0, 
					};
					body.Children.Add(StepCombo(new string[3] { "90° clockwise", "180°", "270° (90° the other way)" }, selected, (int v) =>
					{
						PageStep pageStep = s;
						pageStep.Degrees = v switch
						{
							1 => 180, 
							2 => 270, 
							_ => 90, 
						};
					}, "Turn by"));
				}
				break;
			}
			break;
		case 5:
			switch (kind[1])
			{
			case 'c':
				if (kind == "scale")
				{
					FrameworkElement pct = StepNum(s.Percent, 1.0, 1000.0, 5.0, (double v) =>
					{
						s.Percent = v;
					}, "Percent", "%");
					FrameworkElement size = TwoNums(s.WidthMm, s.HeightMm, (double v) =>
					{
						s.WidthMm = v;
					}, (double v) =>
					{
						s.HeightMm = v;
					});
					body.Children.Add(StepCombo(new string[2] { "By percent", "To fit a size" }, s.ScaleBy, (int v) =>
					{
						s.ScaleBy = v;
						pct.Visibility = ((v != 0) ? Visibility.Collapsed : Visibility.Visible);
						size.Visibility = ((v != 1) ? Visibility.Collapsed : Visibility.Visible);
					}, "Scale"));
					pct.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
					size.Margin = new Thickness(0.0, 6.0, 0.0, 0.0);
					pct.Visibility = ((s.ScaleBy != 0) ? Visibility.Collapsed : Visibility.Visible);
					size.Visibility = ((s.ScaleBy != 1) ? Visibility.Collapsed : Visibility.Visible);
					body.Children.Add(pct);
					body.Children.Add(size);
					Hint(body, "Keeps the proportions.");
				}
				break;
			case 'l':
				if (!(kind == "clone"))
				{
					if (kind == "slice")
					{
						Label(body, "Rows × columns");
						body.Children.Add(TwoNums(s.Rows, s.Columns, (double v) =>
						{
							s.Rows = (int)Math.Round(v);
						}, (double v) =>
						{
							s.Columns = (int)Math.Round(v);
						}, integer: true, ""));
						Hint(body, "For an already imposed file: every sheet becomes its single pages again.");
					}
				}
				else
				{
					Label(body, "Copies of page 1, 2, 3 …");
					body.Children.Add(StepText(s.Pattern, (string v) =>
					{
						s.Pattern = v;
					}, "Copies pattern"));
					Hint(body, "2 1 3 = two of page 1, one of page 2, three of page 3, then again from the start. 0 leaves a page out.");
				}
				break;
			case 'b':
				if (kind == "cback")
				{
					Label(body, "Which page");
					body.Children.Add(StepCombo(new string[2] { "The last page", "The first page" }, s.CommonPage, (int v) =>
					{
						s.CommonPage = v;
					}, "Common page"));
					Label(body, "Goes as");
					body.Children.Add(StepCombo(new string[2] { "The back of every page", "The front of every page" }, s.AsFront ? 1 : 0, (int v) =>
					{
						s.AsFront = v == 1;
					}, "Back or front"));
				}
				break;
			}
			break;
		case 6:
			if (kind == "groups")
			{
				Label(body, "Pages in each group");
				body.Children.Add(StepNum(s.GroupSize, 1.0, 64.0, 1.0, (double v) =>
				{
					s.GroupSize = (int)Math.Round(v);
				}, "Group size", "pages", integer: true));
				Label(body, "New order");
				body.Children.Add(StepText(s.GroupOrder, (string v) =>
				{
					s.GroupOrder = v;
				}, "Order inside each group"));
				Hint(body, "Groups of 4, order 4 1 2 3 = the last page of every four comes first.");
			}
			break;
		}
	}

	private void Label(StackPanel body, string text)
	{
		body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			Foreground = (System.Windows.Media.Brush)FindResource("TextSecondary"),
			Margin = new Thickness(0.0, 8.0, 0.0, 3.0),
			FontSize = 12.0
		});
	}

	private void Hint(StackPanel body, string text)
	{
		body.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			Foreground = Tertiary,
			FontSize = 11.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(1.0, 5.0, 0.0, 0.0)
		});
	}

	private System.Windows.Controls.TextBox StepText(string value, Action<string> set, string name)
	{
		System.Windows.Controls.TextBox tb = new System.Windows.Controls.TextBox
		{
			Text = (value ?? ""),
			Style = (Style)FindResource("FieldBox")
		};
		AutomationProperties.SetName((DependencyObject)(object)tb, name);
		tb.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			set(tb.Text);
			StepsChanged();
		};
		return tb;
	}

	private System.Windows.Controls.ComboBox StepCombo(string[] options, int selected, Action<int> set, string name)
	{
		System.Windows.Controls.ComboBox cb = new System.Windows.Controls.ComboBox
		{
			HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch
		};
		foreach (string content in options)
		{
			cb.Items.Add(new ComboBoxItem
			{
				Content = content
			});
		}
		cb.SelectedIndex = Math.Clamp(selected, 0, options.Length - 1);
		AutomationProperties.SetName((DependencyObject)(object)cb, name);
		cb.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (cb.SelectedIndex >= 0)
			{
				set(cb.SelectedIndex);
				StepsChanged();
			}
		};
		return cb;
	}

	private System.Windows.Controls.CheckBox StepCheck(string label, bool value, Action<bool> set)
	{
		System.Windows.Controls.CheckBox checkBox = new System.Windows.Controls.CheckBox();
		checkBox.Content = new System.Windows.Controls.TextBlock
		{
			Text = label,
			TextWrapping = TextWrapping.Wrap
		};
		checkBox.IsChecked = value;
		checkBox.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		checkBox.Checked += (object _, RoutedEventArgs _) =>
		{
			set(obj: true);
			StepsChanged();
		};
		checkBox.Unchecked += (object _, RoutedEventArgs _) =>
		{
			set(obj: false);
			StepsChanged();
		};
		return checkBox;
	}

	private FrameworkElement StepNum(double value, double min, double max, double step, Action<double> set, string name, string unit, bool integer = false)
	{
		NumericBox nb = new NumericBox
		{
			Minimum = min,
			Maximum = max,
			SmallChange = step,
			Value = Math.Clamp(value, min, max),
			IsInteger = integer,
			Width = 120.0
		};
		AutomationProperties.SetName((DependencyObject)(object)nb, name);
		nb.ValueChanged += (object? _, EventArgs _) =>
		{
			double? value2 = nb.Value;
			if (value2.HasValue)
			{
				double valueOrDefault = value2.GetValueOrDefault();
				set(Math.Clamp(valueOrDefault, min, max));
				StepsChanged();
			}
		};
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal
		};
		stackPanel.Children.Add(nb);
		if (unit.Length > 0)
		{
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = unit,
				Foreground = Tertiary,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
			});
		}
		return stackPanel;
	}

	private FrameworkElement TwoNums(double a, double b, Action<double> setA, Action<double> setB, bool integer = false, string unit = "mm")
	{
		Grid grid = new Grid
		{
			ColumnDefinitions = 
			{
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				},
				new ColumnDefinition
				{
					Width = new GridLength(8.0)
				},
				new ColumnDefinition
				{
					Width = new GridLength(1.0, GridUnitType.Star)
				}
			}
		};
		NumericBox element = Nb(a, setA, integer ? "Rows" : ("Width (" + unit + ")"));
		NumericBox element2 = Nb(b, setB, integer ? "Columns" : ("Height (" + unit + ")"));
		grid.Children.Add(element);
		Grid.SetColumn(element2, 2);
		grid.Children.Add(element2);
		return grid;
		NumericBox Nb(double v, Action<double> set, string name)
		{
			double min = (integer ? 1 : 1);
			double max = (integer ? 50 : 3000);
			NumericBox nb = new NumericBox
			{
				Minimum = min,
				Maximum = max,
				SmallChange = 1.0,
				Value = Math.Clamp(v, min, max),
				IsInteger = integer
			};
			AutomationProperties.SetName((DependencyObject)(object)nb, name);
			nb.ValueChanged += (object? _, EventArgs _) =>
			{
				double? value = nb.Value;
				if (value.HasValue)
				{
					double valueOrDefault = value.GetValueOrDefault();
					set(Math.Clamp(valueOrDefault, min, max));
					StepsChanged();
				}
			};
			return nb;
		}
	}

	private void SetPeMode(bool on)
	{
		_peMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		UpdatePanelForMode();
		if (on)
		{
			PeRefresh();
		}
		else
		{
			OverlayCanvas.Children.Clear();
		}
	}

	private void PeWire()
	{
		TabPdfEdit.Click += (object _, RoutedEventArgs _) =>
		{
			SetPeMode(on: true);
		};
		PeOpenBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PeOpen();
		};
		PeSaveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PeSave();
		};
		(Wpf.Ui.Controls.Button, string)[] array = new (Wpf.Ui.Controls.Button, string)[6]
		{
			(PeToolSelect, "select"),
			(PeToolText, "text"),
			(PeToolWhite, "white"),
			(PeToolBox, "box"),
			(PeToolLine, "line"),
			(PeToolImage, "image")
		};
		for (int num = 0; num < array.Length; num++)
		{
			var (button, tool) = array[num];
			button.Click += (object _, RoutedEventArgs _) =>
			{
				PeSetTool(tool);
			};
		}
		PeWatermarkBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PeAddWatermark();
		};
		PrevBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (_peMode)
			{
				PeGoPage(_pePage - 1);
			}
		};
		NextBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (_peMode)
			{
				PeGoPage(_pePage + 1);
			}
		};
		PePropText.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.Text = PePropText.Text;
			});
		};
		PePropSize.ValueChanged += (object? _, EventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.SizePt = PePropSize.Value ?? 14.0;
			});
		};
		PePropColor.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.ColorHex = PePropColor.Text.Trim();
			});
		};
		PePropFill.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.FillHex = PePropFill.Text.Trim();
			});
		};
		PePropStroke.ValueChanged += (object? _, EventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.StrokeW = PePropStroke.Value ?? 0.6;
			});
		};
		PePropBold.Checked += (object _, RoutedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.Bold = true;
			});
		};
		PePropBold.Unchecked += (object _, RoutedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.Bold = false;
			});
		};
		PePropAll.Checked += (object _, RoutedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.AllPages = true;
			});
		};
		PePropAll.Unchecked += (object _, RoutedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.AllPages = false;
			});
		};
		PePropRot.ValueChanged += (object? _, EventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.Rotation = (int)Math.Round(PePropRot.Value.GetValueOrDefault());
			});
		};
		PePropFont.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			PeProp((PdfEditObj o) =>
			{
				o.FontFamily = PePropFont.SelectedItem?.ToString() ?? "Arial";
			});
		};
		PePropDup.Click += (object _, RoutedEventArgs _) =>
		{
			if (_peSel != null)
			{
				PdfEditObj pdfEditObj = _peSel.Clone();
				pdfEditObj.Xmm += 4.0;
				pdfEditObj.Ymm += 4.0;
				_peObjs.Add(pdfEditObj);
				PeSelect(pdfEditObj);
				PeRedraw();
			}
		};
		PePropDel.Click += (object _, RoutedEventArgs _) =>
		{
			if (_peSel != null)
			{
				_peObjs.Remove(_peSel);
				PeSelect(null);
				PeRedraw();
			}
		};
		foreach (string item in from f in Fonts.SystemFontFamilies
			select f.Source into x
			orderby x
			select x)
		{
			PePropFont.Items.Add(item);
		}
	}

	private void PeProp(Action<PdfEditObj> set)
	{
		if (!_peSuppressProps && _peSel != null)
		{
			set(_peSel);
			PeRedraw();
		}
	}

	private void PeSetTool(string tool)
	{
		_peTool = tool;
		(Wpf.Ui.Controls.Button, string)[] array = new (Wpf.Ui.Controls.Button, string)[6]
		{
			(PeToolSelect, "select"),
			(PeToolText, "text"),
			(PeToolWhite, "white"),
			(PeToolBox, "box"),
			(PeToolLine, "line"),
			(PeToolImage, "image")
		};
		for (int i = 0; i < array.Length; i++)
		{
			(Wpf.Ui.Controls.Button, string) tuple = array[i];
			Wpf.Ui.Controls.Button item = tuple.Item1;
			string item2 = tuple.Item2;
			item.Appearance = ((!(item2 == tool)) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		}
		StatusText.Text = ((tool == "select") ? "Select — click an item to edit it, drag to move, use the corner square to resize." : ("Click on the page to place the " + tool + " item."));
	}

	private void PeOpen()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "PDF files (*.pdf)|*.pdf",
			Title = "Open a PDF to edit"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			PeLoad(openFileDialog.FileName);
		}
	}

	internal void PeLoad(string path)
	{
		int num = PdfToolkit.CountPages(path);
		if (num <= 0)
		{
			StatusText.Text = "Could not read that PDF.";
			return;
		}
		_pePath = path;
		_pePageCount = num;
		_pePage = 0;
		_peObjs.Clear();
		_peTextMap.Clear();
		_peImgMap.Clear();
		_peMapToken++;
		PeSelect(null);
		RecentAdd(path);
		PeRefresh();
	}

	private void PeRefresh()
	{
		if (!_peMode)
		{
			return;
		}
		if (_pePath == null || !File.Exists(_pePath))
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Visible;
			PeSaveBtn.IsEnabled = false;
			ExportBtn.IsEnabled = false;
			SheetLabel.Text = "—";
			Wpf.Ui.Controls.Button prevBtn = PrevBtn;
			bool isEnabled = (NextBtn.IsEnabled = false);
			prevBtn.IsEnabled = isEnabled;
			return;
		}
		try
		{
			using (PdfDocument pdfDocument = PdfReader.Open(_pePath, PdfDocumentOpenMode.Import))
			{
				PdfPage pdfPage = pdfDocument.Pages[Math.Clamp(_pePage, 0, pdfDocument.PageCount - 1)];
				_pePageWpt = pdfPage.Width.Point;
				_pePageHpt = pdfPage.Height.Point;
			}
			double dpi = Machine.PreviewDpi(_pePageWpt, _pePageHpt);
			using SKBitmap bmp = PdfRaster.PageSafe(_pePath, _pePage, dpi);
			BitmapImage source = ToBitmapImage(bmp);
			PreviewImage.Source = source;
			_previewActualW = _pePageWpt / 72.0 * 96.0;
			_previewActualH = _pePageHpt / 72.0 * 96.0;
			_layout = new List<PlacedPage>();
			PreviewHint.Visibility = Visibility.Collapsed;
			ApplyZoom();
			if (_fitOnNextRender)
			{
				_fitOnNextRender = false;
				ZoomToFit();
			}
			SheetLabel.Text = $"Page {_pePage + 1} of {_pePageCount}";
			PrevBtn.IsEnabled = _pePage > 0;
			NextBtn.IsEnabled = _pePage < _pePageCount - 1;
			PeSaveBtn.IsEnabled = true;
			ExportBtn.IsEnabled = true;
			StatusText.Text = $"PDF Editor — {System.IO.Path.GetFileName(_pePath)} · {_peObjs.Count} edit(s).  Tip: click any printed line to white-out and retype it.";
			PeRedraw();
			PeFetchTextMap(_pePage);
		}
		catch (Exception ex)
		{
			StatusText.Text = "Editor error: " + ex.Message;
		}
	}

	private async void PeFetchTextMap(int page)
	{
		if (_pePath == null || _peTextMap.ContainsKey(page) || _peMapLoading || !VdpEngine.IsAvailable)
		{
			return;
		}
		_peMapLoading = true;
		int token = _peMapToken;
		string path = _pePath;
		string text = await Task.Run(() => VdpEngine.RunRawJson($"--textmap \"{path}\" --page {page}"));
		_peMapLoading = false;
		if (token != _peMapToken || text == null)
		{
			return;
		}
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(text);
			List<PeTextLine> list = new List<PeTextLine>();
			if (jsonDocument.RootElement.TryGetProperty("lines", out var value))
			{
				foreach (JsonElement item in value.EnumerateArray())
				{
					list.Add(new PeTextLine(item.GetProperty("x").GetDouble(), item.GetProperty("y").GetDouble(), item.GetProperty("w").GetDouble(), item.GetProperty("h").GetDouble(), item.GetProperty("size").GetDouble(), item.GetProperty("text").GetString() ?? "", item.TryGetProperty("color", out var value2) ? (value2.GetString() ?? "#111111") : "#111111"));
				}
			}
			_peTextMap[page] = list;
			List<PeRect> list2 = new List<PeRect>();
			if (jsonDocument.RootElement.TryGetProperty("images", out var value3))
			{
				foreach (JsonElement item2 in value3.EnumerateArray())
				{
					list2.Add(new PeRect(item2.GetProperty("x").GetDouble(), item2.GetProperty("y").GetDouble(), item2.GetProperty("w").GetDouble(), item2.GetProperty("h").GetDouble()));
				}
			}
			_peImgMap[page] = list2;
		}
		catch
		{
		}
	}

	internal void PeGoPage(int page)
	{
		if (_pePath != null)
		{
			_pePage = Math.Clamp(page, 0, _pePageCount - 1);
			PeRefresh();
		}
	}

	private double MmToScr(double mm)
	{
		return Units.MmToPt(mm) * PeScale;
	}

	private double ScrToMm(double px)
	{
		return px / PeScale / 2.834645669291339;
	}

	private void PeRedraw()
	{
		//IL_03e8: Unknown result type (might be due to invalid IL or missing references)
		if (!_peMode)
		{
			return;
		}
		OverlayCanvas.Children.Clear();
		if (_pePath == null)
		{
			return;
		}
		foreach (PdfEditObj item in _peObjs.Where((PdfEditObj o) => o.AllPages || o.PageIndex == _pePage))
		{
			double num = MmToScr(item.Xmm);
			double num2 = MmToScr(item.Ymm);
			double num3 = Math.Max(6.0, MmToScr(item.Wmm));
			double num4 = Math.Max(6.0, MmToScr(item.Hmm));
			FrameworkElement frameworkElement = item.Kind switch
			{
				"white" => (FrameworkElement)new Border
				{
					Background = PeBrush(item.FillHex, item.Opacity)
				}, 
				"box" => new Border
				{
					Background = ((string.IsNullOrEmpty(item.FillHex) || item.FillHex == "none") ? System.Windows.Media.Brushes.Transparent : PeBrush(item.FillHex, item.Opacity)),
					BorderBrush = PeBrush(item.ColorHex, item.Opacity),
					BorderThickness = new Thickness(Math.Max(1.0, MmToScr(item.StrokeW)))
				}, 
				"line" => new Grid
				{
					Children = { (UIElement)new Line
					{
						X1 = 0.0,
						Y1 = 0.0,
						X2 = num3,
						Y2 = num4,
						Stroke = PeBrush(item.ColorHex, item.Opacity),
						StrokeThickness = Math.Max(1.0, MmToScr(item.StrokeW))
					} }
				}, 
				"image" => new System.Windows.Controls.Image
				{
					Source = PeTryImage(item.ImagePath),
					Stretch = Stretch.Fill
				}, 
				_ => new System.Windows.Controls.TextBlock
				{
					Text = item.Text,
					FontFamily = new System.Windows.Media.FontFamily(item.FontFamily + ", Nirmala UI, Segoe UI"),
					FontSize = Math.Max(4.0, item.SizePt * PeScale * 96.0 / 72.0 / (PreviewBox.Width / Math.Max(1.0, _previewActualW * _zoom)) * 1.0),
					FontWeight = (item.Bold ? FontWeights.Bold : FontWeights.Normal),
					Foreground = PeBrush(item.ColorHex, item.Opacity),
					TextWrapping = TextWrapping.Wrap
				}, 
			};
			if (item.Kind == "text")
			{
				((System.Windows.Controls.TextBlock)frameworkElement).FontSize = Math.Max(4.0, item.SizePt * 1.3333333333333333 * PeScale);
			}
			Border border = new Border
			{
				Width = num3,
				Height = num4,
				Child = frameworkElement,
				Background = System.Windows.Media.Brushes.Transparent,
				BorderBrush = ((item == _peSel) ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(242, 107, 29)) : System.Windows.Media.Brushes.Transparent),
				BorderThickness = new Thickness((item == _peSel) ? 1.5 : 1.0),
				Tag = item,
				Cursor = System.Windows.Input.Cursors.SizeAll,
				RenderTransformOrigin = new Point(0.5, 0.5),
				RenderTransform = ((item.Rotation != 0) ? new RotateTransform(item.Rotation) : null)
			};
			border.MouseLeftButtonDown += PeObjDown;
			Canvas.SetLeft(border, num);
			Canvas.SetTop(border, num2);
			OverlayCanvas.Children.Add(border);
			if (item == _peSel)
			{
				Border border2 = new Border
				{
					Width = 12.0,
					Height = 12.0,
					Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(242, 107, 29)),
					CornerRadius = new CornerRadius(2.0),
					Tag = item,
					Cursor = System.Windows.Input.Cursors.SizeNWSE
				};
				border2.MouseLeftButtonDown += PeGripDown;
				Canvas.SetLeft(border2, num + num3 - 6.0);
				Canvas.SetTop(border2, num2 + num4 - 6.0);
				OverlayCanvas.Children.Add(border2);
			}
		}
		OverlayCanvas.Background = System.Windows.Media.Brushes.Transparent;
		OverlayCanvas.MouseLeftButtonDown -= PeCanvasDown;
		OverlayCanvas.MouseLeftButtonDown += PeCanvasDown;
		OverlayCanvas.MouseMove -= PeCanvasMove;
		OverlayCanvas.MouseMove += PeCanvasMove;
		OverlayCanvas.MouseLeftButtonUp -= PeCanvasUp;
		OverlayCanvas.MouseLeftButtonUp += PeCanvasUp;
	}

	private static System.Windows.Media.Brush PeBrush(string hex, double op)
	{
		try
		{
			System.Windows.Media.Color color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
			return new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)Math.Round(op * 255.0), color.R, color.G, color.B));
		}
		catch
		{
			return System.Windows.Media.Brushes.Black;
		}
	}

	private static ImageSource? PeTryImage(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.UriSource = new Uri(path);
			bitmapImage.EndInit();
			return bitmapImage;
		}
		catch
		{
			return null;
		}
	}

	private void PeObjDown(object sender, MouseButtonEventArgs e)
	{
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Unknown result type (might be due to invalid IL or missing references)
		if (sender is Border { Tag: PdfEditObj tag })
		{
			PeSelect(tag);
			_peDragging = true;
			_peDragStart = e.GetPosition(OverlayCanvas);
			_peObjStartX = tag.Xmm;
			_peObjStartY = tag.Ymm;
			OverlayCanvas.CaptureMouse();
			e.Handled = true;
			PeRedraw();
		}
	}

	private void PeGripDown(object sender, MouseButtonEventArgs e)
	{
		//IL_0029: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Unknown result type (might be due to invalid IL or missing references)
		if (sender is Border { Tag: PdfEditObj tag })
		{
			_peResizing = true;
			_peDragStart = e.GetPosition(OverlayCanvas);
			_peObjStartW = tag.Wmm;
			_peObjStartH = tag.Hmm;
			OverlayCanvas.CaptureMouse();
			e.Handled = true;
		}
	}

	private void PeCanvasMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		//IL_0020: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		if (_peSel != null && (_peDragging || _peResizing))
		{
			Point position = e.GetPosition(OverlayCanvas);
			double num = ScrToMm(position.X - _peDragStart.X);
			double num2 = ScrToMm(position.Y - _peDragStart.Y);
			if (_peDragging)
			{
				_peSel.Xmm = _peObjStartX + num;
				_peSel.Ymm = _peObjStartY + num2;
			}
			else
			{
				_peSel.Wmm = Math.Max(2.0, _peObjStartW + num);
				_peSel.Hmm = Math.Max(2.0, _peObjStartH + num2);
			}
			PeRedraw();
		}
	}

	private void PeCanvasUp(object sender, MouseButtonEventArgs e)
	{
		if (_peDragging || _peResizing)
		{
			_peDragging = (_peResizing = false);
			OverlayCanvas.ReleaseMouseCapture();
			e.Handled = true;
		}
	}

	private void PeCanvasDown(object sender, MouseButtonEventArgs e)
	{
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0075: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Unknown result type (might be due to invalid IL or missing references)
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		if (!_peMode || _pePath == null || e.OriginalSource != OverlayCanvas)
		{
			return;
		}
		if (_peTool == "select")
		{
			Point position = e.GetPosition(OverlayCanvas);
			if (PeTapAt(ScrToMm(position.X), ScrToMm(position.Y)))
			{
				e.Handled = true;
			}
			return;
		}
		Point position2 = e.GetPosition(OverlayCanvas);
		PdfEditObj pdfEditObj = new PdfEditObj
		{
			Kind = _peTool,
			PageIndex = _pePage,
			Xmm = ScrToMm(position2.X),
			Ymm = ScrToMm(position2.Y)
		};
		switch (_peTool)
		{
		case "text":
			pdfEditObj.Wmm = 70.0;
			pdfEditObj.Hmm = 12.0;
			pdfEditObj.Text = "New text";
			break;
		case "white":
			pdfEditObj.Wmm = 50.0;
			pdfEditObj.Hmm = 14.0;
			pdfEditObj.FillHex = "#FFFFFF";
			break;
		case "box":
			pdfEditObj.Wmm = 50.0;
			pdfEditObj.Hmm = 30.0;
			pdfEditObj.FillHex = "none";
			pdfEditObj.ColorHex = "#111111";
			break;
		case "line":
			pdfEditObj.Wmm = 60.0;
			pdfEditObj.Hmm = 0.1;
			pdfEditObj.ColorHex = "#111111";
			break;
		case "image":
		{
			Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
			{
				Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",
				Title = "Place an image"
			};
			if (openFileDialog.ShowDialog() != true)
			{
				return;
			}
			pdfEditObj.ImagePath = openFileDialog.FileName;
			pdfEditObj.Wmm = 40.0;
			pdfEditObj.Hmm = 40.0;
			break;
		}
		}
		_peObjs.Add(pdfEditObj);
		PeSelect(pdfEditObj);
		PeSetTool("select");
		PeRedraw();
		e.Handled = true;
	}

	internal bool PeTapAt(double mmX, double mmY)
	{
		if (_peTextMap.TryGetValue(_pePage, out List<PeTextLine> value))
		{
			PeTextLine peTextLine = (from l in value
				where mmX >= l.X - 1.0 && mmX <= l.X + l.W + 1.0 && mmY >= l.Y - 1.0 && mmY <= l.Y + l.H + 1.0
				orderby l.W * l.H
				select l).FirstOrDefault();
			if (peTextLine.W > 0.0)
			{
				PdfEditObj item = new PdfEditObj
				{
					Kind = "white",
					PageIndex = _pePage,
					Xmm = peTextLine.X - 1.0,
					Ymm = peTextLine.Y - 1.0,
					Wmm = peTextLine.W + 2.0,
					Hmm = peTextLine.H + 2.0,
					FillHex = "#FFFFFF"
				};
				PdfEditObj pdfEditObj = new PdfEditObj
				{
					Kind = "text",
					PageIndex = _pePage,
					Xmm = peTextLine.X,
					Ymm = peTextLine.Y,
					Wmm = Math.Max(20.0, peTextLine.W + 6.0),
					Hmm = Math.Max(6.0, peTextLine.H + 2.0),
					Text = peTextLine.Text,
					SizePt = Math.Clamp(peTextLine.Size, 5.0, 200.0),
					ColorHex = (string.IsNullOrEmpty(peTextLine.Color) ? "#111111" : peTextLine.Color)
				};
				_peObjs.Add(item);
				_peObjs.Add(pdfEditObj);
				PeSelect(pdfEditObj);
				PeRedraw();
				StatusText.Text = "Line covered and copied — type the replacement in the panel on the left.";
				return true;
			}
		}
		if (_peImgMap.TryGetValue(_pePage, out List<PeRect> value2))
		{
			PeRect peRect = (from r in value2
				where mmX >= r.X - 1.0 && mmX <= r.X + r.W + 1.0 && mmY >= r.Y - 1.0 && mmY <= r.Y + r.H + 1.0
				orderby r.W * r.H
				select r).FirstOrDefault();
			if (peRect.W > 0.0)
			{
				string text = PeCropPagePng(peRect.X, peRect.Y, peRect.W, peRect.H);
				PdfEditObj pdfEditObj2 = new PdfEditObj
				{
					Kind = "white",
					PageIndex = _pePage,
					Xmm = peRect.X - 0.5,
					Ymm = peRect.Y - 0.5,
					Wmm = peRect.W + 1.0,
					Hmm = peRect.H + 1.0,
					FillHex = "#FFFFFF"
				};
				_peObjs.Add(pdfEditObj2);
				if (text != null)
				{
					PdfEditObj pdfEditObj3 = new PdfEditObj
					{
						Kind = "image",
						PageIndex = _pePage,
						Xmm = peRect.X,
						Ymm = peRect.Y,
						Wmm = peRect.W,
						Hmm = peRect.H,
						ImagePath = text
					};
					_peObjs.Add(pdfEditObj3);
					PeSelect(pdfEditObj3);
					StatusText.Text = "Image covered and copied — drag to move, use the corner to resize, or press Delete to remove it.";
				}
				else
				{
					PeSelect(pdfEditObj2);
					StatusText.Text = "Image covered with white — press Delete to undo, or place a new image on top.";
				}
				PeRedraw();
				return true;
			}
		}
		if (!_peTextMap.ContainsKey(_pePage))
		{
			System.Windows.Controls.TextBlock statusText = StatusText;
			string text2;
			if (_peMapLoading)
			{
				text2 = "Reading the page's text and images… one moment, then click again.";
			}
			else
			{
				text2 = (VdpEngine.IsAvailable ? "Reading the page's text and images… click again in a second." : "Tap-to-select needs the Sunder engine — it downloads automatically; check the internet connection and reopen the file.");
			}
			statusText.Text = text2;
			PeFetchTextMap(_pePage);
			return false;
		}
		PeSelect(null);
		PeRedraw();
		return false;
	}

	private string? PeCropPagePng(double xmm, double ymm, double wmm, double hmm)
	{
		//IL_00f7: Unknown result type (might be due to invalid IL or missing references)
		if (_pePath == null)
		{
			return null;
		}
		try
		{
			using SKBitmap bmp = PdfRaster.Page(_pePath, _pePage, 300.0);
			BitmapImage bitmapImage = ToBitmapImage(bmp);
			int value = (int)Math.Round(xmm / 25.4 * 300.0);
			int value2 = (int)Math.Round(ymm / 25.4 * 300.0);
			int value3 = (int)Math.Round(wmm / 25.4 * 300.0);
			int value4 = (int)Math.Round(hmm / 25.4 * 300.0);
			value = Math.Clamp(value, 0, Math.Max(0, bitmapImage.PixelWidth - 2));
			value2 = Math.Clamp(value2, 0, Math.Max(0, bitmapImage.PixelHeight - 2));
			value3 = Math.Clamp(value3, 1, bitmapImage.PixelWidth - value);
			value4 = Math.Clamp(value4, 1, bitmapImage.PixelHeight - value2);
			CroppedBitmap source = new CroppedBitmap(bitmapImage, new Int32Rect(value, value2, value3, value4));
			string text = TempFiles.In($"sunder_pe_img_{Guid.NewGuid():N}.png");
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(source));
			using FileStream stream = File.Create(text);
			pngBitmapEncoder.Save(stream);
			return text;
		}
		catch
		{
			return null;
		}
	}

	private void PeAddWatermark()
	{
		if (_pePath == null)
		{
			StatusText.Text = "Open a PDF first.";
			return;
		}
		PdfEditObj pdfEditObj = new PdfEditObj
		{
			Kind = "text",
			AllPages = true,
			Text = "ORIGINAL",
			Xmm = 20.0,
			Ymm = ScrToMm(PreviewBox.Height) / 2.0 - 20.0,
			Wmm = ScrToMm(PreviewBox.Width) - 40.0,
			Hmm = 40.0,
			SizePt = 64.0,
			Bold = true,
			ColorHex = "#B0B7C4",
			Opacity = 0.45,
			Rotation = -30
		};
		_peObjs.Add(pdfEditObj);
		PeSelect(pdfEditObj);
		PeRedraw();
	}

	private void PeSelect(PdfEditObj? o)
	{
		_peSel = o;
		_peSuppressProps = true;
		PePropCard.Visibility = ((o == null) ? Visibility.Collapsed : Visibility.Visible);
		if (o != null)
		{
			PePropText.Text = o.Text;
			PePropSize.Value = o.SizePt;
			PePropColor.Text = o.ColorHex;
			PePropFill.Text = o.FillHex;
			PePropStroke.Value = o.StrokeW;
			PePropBold.IsChecked = o.Bold;
			PePropAll.IsChecked = o.AllPages;
			PePropRot.Value = o.Rotation;
			PePropFont.SelectedItem = (PePropFont.Items.Contains(o.FontFamily) ? o.FontFamily : null);
			bool flag = o.Kind == "text";
			PePropTextRow.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			PePropFontRow.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			StackPanel pePropStrokeRow = PePropStrokeRow;
			string kind = o.Kind;
			bool flag2 = ((kind == "line" || kind == "box") ? true : false);
			pePropStrokeRow.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
			pePropStrokeRow = PePropFillRow;
			kind = o.Kind;
			flag2 = ((kind == "white" || kind == "box") ? true : false);
			pePropStrokeRow.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		}
		_peSuppressProps = false;
	}

	private async void PeSave()
	{
		if (_pePath == null || _peObjs.Count == 0)
		{
			StatusText.Text = ((_pePath == null) ? "Open a PDF first." : "Nothing to save — add some edits first.");
			return;
		}
		AppSettings appSettings = AppSettingsStore.Load();
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
		saveFileDialog.Filter = "PDF files (*.pdf)|*.pdf";
		saveFileDialog.Title = "Save the edited PDF";
		saveFileDialog.FileName = appSettings.FilePrefix + System.IO.Path.GetFileNameWithoutExtension(_pePath) + "_edited" + appSettings.FileSuffix + ".pdf";
		Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
		saveFileDialog2.Beside(_pePath);
		if (!OutputFile.Pick(this, saveFileDialog2))
		{
			return;
		}
		string src = _pePath;
		string outFile = saveFileDialog2.FileName;
		List<PdfEditObj> objs = _peObjs.ToList();
		JobMeter job = JobMeter.Start("pdfedit", "export", null, _pePageCount);
		ExportBtn.IsEnabled = false;
		PeSaveBtn.IsEnabled = false;
		try
		{
			StatusText.Text = "Writing…";
			int num = await Task.Run(() =>
			{
				job.Describe(FileProps.Of(src));
				int result = PdfEditEngine.Save(src, outFile, objs);
				Watermark.ApplyPdfIfDemo(outFile);
				return result;
			});
			StatusText.Text = $"Done — {num} pages written with {objs.Count} edit(s).";
			Telemetry.Log("export", "pdfedit", $"{objs.Count} edit(s)");
			job.Finish(ok: true, "", num, SizeMbOf(outFile), $"{objs.Count} edit(s)");
			App.OpenUrl(outFile);
		}
		catch (Exception ex)
		{
			StatusText.Text = ((ex is OutOfMemoryException) ? Machine.OutOfMemoryText("saving the PDF") : OutputFile.Explain(ex, "Save failed: "));
			Telemetry.Error("pdfedit", "save: " + ex.Message);
			job.Finish(ok: false, ex.Message);
		}
		finally
		{
			ExportBtn.IsEnabled = true;
			PeSaveBtn.IsEnabled = true;
		}
	}

	private void SetPdfMode(bool on)
	{
		_pdfMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		UpdatePanelForMode();
		if (on)
		{
			PdfRecompute();
		}
	}

	private void PdfWire()
	{
		TabPdf.Click += (object _, RoutedEventArgs _) =>
		{
			SetPdfMode(on: true);
		};
		PdfAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PdfAddFiles();
		};
		PdfSaveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PdfSave();
		};
		PdfOpCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			PdfSyncOptions();
			PdfRecompute();
		};
		PdfBackPos.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			PdfRecompute();
		};
		PdfRotWhich.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			PdfRecompute();
		};
		PdfRotAngle.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			PdfRecompute();
		};
		PdfNBox.ValueChanged += (object? _, EventArgs _) =>
		{
			PdfRecompute();
		};
		PdfOrderBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			PdfRecompute();
		};
		PdfSyncOptions();
	}

	private void PdfAddFiles()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "PDF files (*.pdf)|*.pdf",
			Multiselect = true,
			Title = "Add PDF files"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			PdfAddPaths(openFileDialog.FileNames);
		}
	}

	private void PdfAddPaths(IEnumerable<string> paths)
	{
		foreach (string path in paths)
		{
			int num = PdfToolkit.CountPages(path);
			if (num <= 0)
			{
				StatusText.Text = "Could not read " + System.IO.Path.GetFileName(path) + ".";
				continue;
			}
			_pdfFiles.Add(new PdfToolkit.SrcFile
			{
				Path = path,
				PageCount = num,
				Range = ""
			});
			RecentAdd(path);
		}
		PdfRebuildList();
		PdfRecompute();
	}

	private void PdfRebuildList()
	{
		PdfList.Children.Clear();
		PdfEmptyHint.Visibility = ((_pdfFiles.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		for (int i = 0; i < _pdfFiles.Count; i++)
		{
			PdfToolkit.SrcFile f = _pdfFiles[i];
			int idx = i;
			Border border = new Border
			{
				Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(byte.MaxValue, 250, 250, 252)),
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 0, 0, 0)),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(9.0, 7.0, 9.0, 7.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			StackPanel stackPanel = new StackPanel();
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = $"{idx + 1}.  {f.Name}",
				FontSize = 12.0,
				FontWeight = FontWeights.Medium,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = f.Path,
				VerticalAlignment = VerticalAlignment.Center
			};
			Grid.SetColumn(element, 0);
			grid.Children.Add(element);
			Wpf.Ui.Controls.Button button = Mini("▲", "Move up");
			button.Click += (object _, RoutedEventArgs _) =>
			{
				if (idx > 0)
				{
					List<PdfToolkit.SrcFile> pdfFiles = _pdfFiles;
					int index = idx - 1;
					List<PdfToolkit.SrcFile> pdfFiles2 = _pdfFiles;
					int index2 = idx;
					PdfToolkit.SrcFile value = _pdfFiles[idx];
					PdfToolkit.SrcFile value2 = _pdfFiles[idx - 1];
					pdfFiles[index] = value;
					pdfFiles2[index2] = value2;
					PdfRebuildList();
					PdfRecompute();
				}
			};
			Wpf.Ui.Controls.Button button2 = Mini("▼", "Move down");
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				if (idx < _pdfFiles.Count - 1)
				{
					List<PdfToolkit.SrcFile> pdfFiles = _pdfFiles;
					int index = idx + 1;
					List<PdfToolkit.SrcFile> pdfFiles2 = _pdfFiles;
					int index2 = idx;
					PdfToolkit.SrcFile value = _pdfFiles[idx];
					PdfToolkit.SrcFile value2 = _pdfFiles[idx + 1];
					pdfFiles[index] = value;
					pdfFiles2[index2] = value2;
					PdfRebuildList();
					PdfRecompute();
				}
			};
			Wpf.Ui.Controls.Button button3 = Mini("✕", "Remove");
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				_pdfFiles.RemoveAt(idx);
				PdfRebuildList();
				PdfRecompute();
			};
			Grid.SetColumn(button, 1);
			Grid.SetColumn(button2, 2);
			Grid.SetColumn(button3, 3);
			grid.Children.Add(button);
			grid.Children.Add(button2);
			grid.Children.Add(button3);
			stackPanel.Children.Add(grid);
			StackPanel stackPanel2 = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal,
				Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
			};
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = $"{f.PageCount} pages · use:",
				FontSize = 11.0,
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 140, 148)),
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
			});
			System.Windows.Controls.TextBox range = new System.Windows.Controls.TextBox
			{
				Text = (string.IsNullOrEmpty(f.Range) ? "all" : f.Range),
				Width = 110.0,
				Padding = new Thickness(5.0, 2.0, 5.0, 2.0),
				FontSize = 11.5
			};
			range.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				f.Range = range.Text;
				PdfRecompute();
			};
			stackPanel2.Children.Add(range);
			stackPanel.Children.Add(stackPanel2);
			border.Child = stackPanel;
			PdfList.Children.Add(border);
		}
		static Wpf.Ui.Controls.Button Mini(string text, string tip)
		{
			return new Wpf.Ui.Controls.Button
			{
				Content = text,
				Padding = new Thickness(7.0, 1.0, 7.0, 1.0),
				FontSize = 11.0,
				Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
				ToolTip = tip
			};
		}
	}

	private (PdfToolkit.Op Op, int N, bool BackFirst, string Order, int Rot, string RotWhich) PdfCurrentOp()
	{
		PdfToolkit.Op item = PdfOpCombo.SelectedIndex switch
		{
			1 => PdfToolkit.Op.CommonBack, 
			2 => PdfToolkit.Op.RepeatEachPage, 
			3 => PdfToolkit.Op.RepeatWholeFile, 
			4 => PdfToolkit.Op.Reverse, 
			5 => PdfToolkit.Op.OddPages, 
			6 => PdfToolkit.Op.EvenPages, 
			7 => PdfToolkit.Op.CustomOrder, 
			8 => PdfToolkit.Op.RotatePages, 
			9 => PdfToolkit.Op.SplitParts, 
			_ => PdfToolkit.Op.MergeOnly, 
		};
		int item2 = PdfRotAngle.SelectedIndex switch
		{
			0 => 90, 
			2 => 270, 
			_ => 180, 
		};
		string item3 = PdfRotWhich.SelectedIndex switch
		{
			1 => "odd", 
			2 => "even", 
			_ => "all", 
		};
		return (Op: item, N: (int)Math.Round(PdfNBox.Value ?? 2.0), BackFirst: PdfBackPos.SelectedIndex == 1, Order: PdfOrderBox.Text, Rot: item2, RotWhich: item3);
	}

	private void PdfSyncOptions()
	{
		PdfToolkit.Op item = PdfCurrentOp().Op;
		PdfOptBack.Visibility = ((item != PdfToolkit.Op.CommonBack) ? Visibility.Collapsed : Visibility.Visible);
		StackPanel pdfOptN = PdfOptN;
		bool flag = (((uint)(item - 2) <= 1u || item == PdfToolkit.Op.SplitParts) ? true : false);
		pdfOptN.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		System.Windows.Controls.TextBlock pdfNLabel = PdfNLabel;
		pdfNLabel.Text = item switch
		{
			PdfToolkit.Op.RepeatEachPage => "Copies of each page", 
			PdfToolkit.Op.RepeatWholeFile => "Times to repeat the file", 
			PdfToolkit.Op.SplitParts => "Pages per part", 
			_ => "N =", 
		};
		PdfOptOrder.Visibility = ((item != PdfToolkit.Op.CustomOrder) ? Visibility.Collapsed : Visibility.Visible);
		PdfOptRotate.Visibility = ((item != PdfToolkit.Op.RotatePages) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void PdfRecompute()
	{
		if (!_ready || !_pdfMode)
		{
			return;
		}
		_pdfPlan = null;
		try
		{
			if (_pdfFiles.Count == 0)
			{
				PdfReadout.Text = "Add files to see the result here.";
				PdfSaveBtn.IsEnabled = false;
				PdfPreview(null);
				StatusText.Text = "PDF Tools — add the job's PDF files.";
				return;
			}
			(PdfToolkit.Op Op, int N, bool BackFirst, string Order, int Rot, string RotWhich) tuple = PdfCurrentOp();
			PdfToolkit.Op item = tuple.Op;
			int item2 = tuple.N;
			bool item3 = tuple.BackFirst;
			string item4 = tuple.Order;
			int item5 = tuple.Rot;
			string item6 = tuple.RotWhich;
			List<PdfToolkit.Pick> list = (_pdfPlan = PdfToolkit.BuildPlan(item, _pdfFiles, item2, item3, item4, item5, item6));
			int value = _pdfFiles.Sum((PdfToolkit.SrcFile f) => f.PageCount);
			string text = item switch
			{
				PdfToolkit.Op.CommonBack => item3 ? "back before every front" : "back behind every front", 
				PdfToolkit.Op.SplitParts => $"{(list.Count + Math.Max(1, item2) - 1) / Math.Max(1, item2)} files of up to {Math.Max(1, item2)} pages", 
				PdfToolkit.Op.RotatePages => $"turn {item6} pages by {item5}°", 
				_ => "", 
			};
			PdfReadout.Text = $"IN: {_pdfFiles.Count} file(s), {value} pages   →   OUT: {list.Count} pages" + ((text.Length > 0) ? ("   ·   " + text) : "");
			PdfSaveBtn.IsEnabled = list.Count > 0;
			ExportBtn.IsEnabled = list.Count > 0;
			PdfPreview((list.Count > 0) ? new PdfToolkit.Pick?(list[0]) : ((PdfToolkit.Pick?)null));
			StatusText.Text = $"PDF Tools — output will have {list.Count} page(s).";
		}
		catch (Exception ex)
		{
			PdfReadout.Text = ex.Message;
			PdfSaveBtn.IsEnabled = false;
			ExportBtn.IsEnabled = false;
			PdfPreview(null);
		}
	}

	private void PdfPreview(PdfToolkit.Pick? pick)
	{
		if (!pick.HasValue)
		{
			PreviewImage.Source = null;
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Visible;
			return;
		}
		try
		{
			using SKBitmap bmp = PdfRaster.PageSafe(_pdfFiles[pick.Value.FileIndex].Path, pick.Value.PageIndex, 96.0);
			BitmapImage bitmapImage = ToBitmapImage(bmp);
			PreviewImage.Source = bitmapImage;
			_previewActualW = (double)bitmapImage.PixelWidth * 96.0 / 96.0;
			_previewActualH = (double)bitmapImage.PixelHeight * 96.0 / 96.0;
			_layout = new List<PlacedPage>();
			PreviewHint.Visibility = Visibility.Collapsed;
			ApplyZoom();
			ZoomToFit();
			SheetLabel.Text = "First page of the result";
		}
		catch
		{
		}
	}

	private async void PdfSave()
	{
		if (_pdfPlan == null || _pdfPlan.Count == 0 || _pdfFiles.Count == 0)
		{
			return;
		}
		AppSettings appSettings = AppSettingsStore.Load();
		(PdfToolkit.Op, int, bool, string, int, string) tuple = PdfCurrentOp();
		PdfToolkit.Op op = tuple.Item1;
		int n = tuple.Item2;
		string fileNameWithoutExtension = System.IO.Path.GetFileNameWithoutExtension(_pdfFiles[0].Path);
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
		saveFileDialog.Filter = "PDF files (*.pdf)|*.pdf";
		saveFileDialog.Title = "Save the result";
		saveFileDialog.FileName = appSettings.FilePrefix + fileNameWithoutExtension + "_pdftools" + appSettings.FileSuffix + ".pdf";
		Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
		saveFileDialog2.Beside(_pdfFiles[0].Path);
		if (!OutputFile.Pick(this, saveFileDialog2))
		{
			return;
		}
		List<PdfToolkit.SrcFile> files = _pdfFiles.ToList();
		List<PdfToolkit.Pick> plan = _pdfPlan;
		string outFile = saveFileDialog2.FileName;
		JobMeter job = JobMeter.Start("pdftool", op.ToString().ToLowerInvariant(), null, plan.Count);
		ExportBtn.IsEnabled = false;
		try
		{
			StatusText.Text = "Writing…";
			if (op == PdfToolkit.Op.SplitParts)
			{
				List<string> list = await Task.Run(() =>
				{
					job.Describe(FileProps.Of(files[0].Path));
					List<string> list2 = PdfToolkit.ExecuteSplit(files, plan, outFile, n);
					foreach (string item in list2)
					{
						Watermark.ApplyPdfIfDemo(item);
					}
					return list2;
				});
				StatusText.Text = $"Done — {list.Count} file(s) written.";
				Telemetry.Log("export", "pdftool", $"{op} · {list.Count} file(s)");
				job.Finish(ok: true, "", plan.Count, 0.0, $"{files.Count} file(s) in, {list.Count} out");
				App.OpenUrl(System.IO.Path.GetDirectoryName(outFile) ?? outFile);
			}
			else
			{
				int num = await Task.Run(() =>
				{
					job.Describe(FileProps.Of(files[0].Path));
					int result = PdfToolkit.Execute(files, plan, outFile);
					Watermark.ApplyPdfIfDemo(outFile);
					return result;
				});
				StatusText.Text = $"Done — {num} pages written.";
				Telemetry.Log("export", "pdftool", $"{op} · {num} pages");
				job.Finish(ok: true, "", num, SizeMbOf(outFile), $"{files.Count} file(s) in");
				App.OpenUrl(outFile);
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = ((ex is OutOfMemoryException) ? Machine.OutOfMemoryText("writing the PDF") : OutputFile.Explain(ex, "Save failed: "));
			Telemetry.Error("pdftool", "save: " + ex.Message);
			job.Finish(ok: false, ex.Message);
		}
		finally
		{
			ExportBtn.IsEnabled = true;
		}
	}

	private void PlateWire()
	{
		TabPlate.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateMode(on: true);
		};
		PlatePress[] presets = PlatePress.Presets;
		foreach (PlatePress platePress in presets)
		{
			PlatePressCombo.Items.Add(platePress.Name + ((platePress.SheetWmm > 0.0) ? $"  —  {platePress.SheetWmm:0} × {platePress.SheetHmm:0} mm" : ""));
		}
		PlatePressCombo.SelectedIndex = 3;
		PlatePressCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			PlatePress platePress2 = PlatePress.Presets[Math.Clamp(PlatePressCombo.SelectedIndex, 0, PlatePress.Presets.Length - 1)];
			PlateGripperBox.Value = platePress2.GripperMm;
			PlateCustomGrid.Visibility = ((!(platePress2.SheetWmm <= 0.0) || PlatePaperCombo.SelectedIndex != 0) ? PlateCustomGrid.Visibility : Visibility.Visible);
			PlateRecompute();
		};
		(string, double, double)[] platePapers = PlatePapers;
		for (int num = 0; num < platePapers.Length; num++)
		{
			string item = platePapers[num].Item1;
			ItemCollection items = PlatePaperCombo.Items;
			object newItem;
			if (item == "max")
			{
				newItem = "The press's biggest sheet";
			}
			else if (item == "custom")
			{
				newItem = "Custom size…";
			}
			else
			{
				newItem = (item.Contains('x') ? (item.Replace("x", " × ") + " in") : item);
			}
			items.Add(newItem);
		}
		PlatePaperCombo.SelectedIndex = 0;
		PlatePaperCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			bool flag = PlatePaperCombo.SelectedIndex == PlatePapers.Length - 1;
			PlateCustomGrid.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			PlateRecompute();
		};
		PlateGripperBox.ValueChanged += (object? _, EventArgs _) =>
		{
			PlateRecompute();
		};
		PlateWBox.ValueChanged += (object? _, EventArgs _) =>
		{
			PlateRecompute();
		};
		PlateHBox.ValueChanged += (object? _, EventArgs _) =>
		{
			PlateRecompute();
		};
		PlateGapBox.ValueChanged += (object? _, EventArgs _) =>
		{
			PlateRecompute();
		};
		PlateMarginBox.ValueChanged += (object? _, EventArgs _) =>
		{
			PlateRecompute();
		};
		PlateGripLongBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateGrip(longEdge: true);
		};
		PlateGripShortBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateGrip(longEdge: false);
		};
		PlateSingleBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateScheme(PlateScheme.Single);
		};
		PlateSheetwiseBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateScheme(PlateScheme.Sheetwise);
		};
		PlateTurnBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateScheme(PlateScheme.WorkAndTurn);
		};
		PlateTumbleBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateScheme(PlateScheme.WorkAndTumble);
		};
		PlateBackRotCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			PlateRecompute();
		};
		PlateBackRotCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			PlateRecompute();
		};
		PlateManualBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateAuto(auto: false);
		};
		PlateAutoBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPlateAuto(auto: true);
		};
		PlateAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PlateAddDesigns();
		};
		PlateRotateCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			PlateRecompute();
		};
		PlateRotateCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			PlateRecompute();
		};
		System.Windows.Controls.CheckBox[] array = new System.Windows.Controls.CheckBox[6] { PlateRegCheck, PlateBarCheck, PlateCentreCheck, PlateTicksCheck, PlateSlugCheck, PlateLayCheck };
		foreach (System.Windows.Controls.CheckBox obj in array)
		{
			obj.Checked += (object _, RoutedEventArgs _) =>
			{
				PlateRecompute();
			};
			obj.Unchecked += (object _, RoutedEventArgs _) =>
			{
				PlateRecompute();
			};
		}
		PlateJobBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			PlateRecompute();
		};
		PlateFrontBtn.Click += (object _, RoutedEventArgs _) =>
		{
			_plShowBack = false;
			PaintPlateSide();
			PlateRecompute();
		};
		PlateBackBtn.Click += (object _, RoutedEventArgs _) =>
		{
			_plShowBack = true;
			PaintPlateSide();
			PlateRecompute();
		};
		SetPlateScheme(PlateScheme.Sheetwise, recompute: false);
		SetPlateGrip(longEdge: true, recompute: false);
	}

	internal void SetPlateMode(bool on)
	{
		_plMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			_fitOnNextRender = true;
			PlateRecompute();
		}
	}

	private void SetPlateGrip(bool longEdge, bool recompute = true)
	{
		_plGripLong = longEdge;
		PlateGripLongBtn.Appearance = ((!longEdge) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		PlateGripShortBtn.Appearance = (longEdge ? ControlAppearance.Secondary : ControlAppearance.Primary);
		if (recompute)
		{
			PlateRecompute();
		}
	}

	private void SetPlateScheme(PlateScheme s, bool recompute = true)
	{
		_plScheme = s;
		PlateSingleBtn.Appearance = ((s != PlateScheme.Single) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		PlateSheetwiseBtn.Appearance = ((s != PlateScheme.Sheetwise) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		PlateTurnBtn.Appearance = ((s != PlateScheme.WorkAndTurn) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		PlateTumbleBtn.Appearance = ((s != PlateScheme.WorkAndTumble) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		System.Windows.Controls.TextBlock plateSchemeHint = PlateSchemeHint;
		plateSchemeHint.Text = s switch
		{
			PlateScheme.Single => "One side only — every piece once, no backs.", 
			PlateScheme.Sheetwise => "Two plates: a front plate and a back plate. The sheet turns side to side for the second pass, the gripper edge stays.", 
			PlateScheme.WorkAndTurn => "One plate, both sides on it. The sheet turns side to side (the side lot-pit): gripper stays, side lay changes. Fronts on one half, backs mirrored on the other.", 
			_ => "One plate, both sides on it. The sheet turns end over end (the gripper lot-pit): the gripper edge changes. Fronts by the gripper, backs mirrored above.", 
		};
		PlateBackRotCheck.IsChecked = s == PlateScheme.WorkAndTumble;
		PlateBackRotCheck.Visibility = ((s == PlateScheme.Single) ? Visibility.Collapsed : Visibility.Visible);
		PlateSideBox.Visibility = ((s != PlateScheme.Sheetwise) ? Visibility.Collapsed : Visibility.Visible);
		if (s != PlateScheme.Sheetwise)
		{
			_plShowBack = false;
		}
		PaintPlateSide();
		foreach (PlateRow plRow in _plRows)
		{
			plRow.BackRow.Visibility = ((s == PlateScheme.Single) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (recompute)
		{
			PlateRecompute();
		}
	}

	private void PaintPlateSide()
	{
		PlateFrontBtn.Appearance = (_plShowBack ? ControlAppearance.Secondary : ControlAppearance.Primary);
		PlateBackBtn.Appearance = ((!_plShowBack) ? ControlAppearance.Secondary : ControlAppearance.Primary);
	}

	private void SetPlateAuto(bool auto)
	{
		_plAuto = auto;
		PlateManualBtn.Appearance = (auto ? ControlAppearance.Secondary : ControlAppearance.Primary);
		PlateAutoBtn.Appearance = ((!auto) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		PlateModeHint.Text = (auto ? "Auto: type the final quantity wanted of each job; the plate fills in proportion and the run length follows." : "Manual: how many of each job sit on the plate.");
		PlateRecompute();
	}

	private void PlateAddDesigns()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "Designs (PDF, JPG, PNG, TIFF)|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff|PDF (*.pdf)|*.pdf|Pictures|*.jpg;*.jpeg;*.png;*.tif;*.tiff",
			Title = "Add jobs to the plate",
			Multiselect = true
		};
		if (openFileDialog.ShowDialog() == true)
		{
			PlateAddPaths(openFileDialog.FileNames);
		}
	}

	internal void PlateAddPaths(IEnumerable<string> files)
	{
		int num = 0;
		foreach (string file in files)
		{
			if (file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || ImagePages.IsImage(file))
			{
				try
				{
					AddPlateRow(PlateDesign.Load(file));
					num++;
				}
				catch (Exception ex)
				{
					StatusText.Text = "Could not add " + System.IO.Path.GetFileName(file) + ": " + ex.Message;
				}
			}
		}
		if (num > 0)
		{
			PlateRecompute();
		}
		else
		{
			StatusText.Text = "Drop PDF, JPG, PNG or TIFF designs here.";
		}
	}

	private void AddPlateRow(PlateDesign d)
	{
		NumericBox numericBox = new NumericBox
		{
			Value = Math.Round(d.TrimWmm, 1),
			Minimum = 1.0,
			Maximum = 10000.0,
			SmallChange = 1.0
		};
		NumericBox numericBox2 = new NumericBox
		{
			Value = Math.Round(d.TrimHmm, 1),
			Minimum = 1.0,
			Maximum = 10000.0,
			SmallChange = 1.0
		};
		NumericBox numericBox3 = new NumericBox
		{
			Value = ((!_plAuto) ? 1 : 1000),
			Minimum = 1.0,
			Maximum = 10000000.0,
			SmallChange = 1.0,
			IsInteger = true
		};
		NumericBox numericBox4 = new NumericBox
		{
			Value = 0.0,
			Minimum = 0.0,
			Maximum = 20.0,
			SmallChange = 1.0
		};
		System.Windows.Controls.CheckBox checkBox = new System.Windows.Controls.CheckBox
		{
			Content = "The file already has this bleed",
			FontSize = 11.0,
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0),
			ToolTip = "The page is trim + bleed: the trim is measured inside it"
		};
		System.Windows.Controls.CheckBox checkBox2 = new System.Windows.Controls.CheckBox
		{
			Content = "Mirror the edges outward to make the bleed",
			FontSize = 11.0,
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0),
			ToolTip = "The file has no bleed: the picture's edges are mirrored into the bleed strips — only when you ask"
		};
		System.Windows.Controls.ComboBox comboBox = new System.Windows.Controls.ComboBox
		{
			FontSize = 11.5,
			Height = 28.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
		};
		string[] array = new string[3] { "Turn if it fits more", "Upright", "Turned 90°" };
		foreach (string newItem in array)
		{
			comboBox.Items.Add(newItem);
		}
		comboBox.SelectedIndex = 0;
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = d.Name + (d.Front.IsImage ? "  (picture)" : "  (pdf)"),
			FontWeight = FontWeights.Medium,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "✕",
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(8.0, 2.0, 8.0, 2.0),
			ToolTip = "Take this job off the plate"
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Grid.SetColumn(element, 0);
		Grid.SetColumn(button, 1);
		grid.Children.Add(element);
		grid.Children.Add(button);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		for (int j = 0; j < 5; j++)
		{
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = ((j % 2 == 1) ? new GridLength(6.0) : new GridLength(1.0, GridUnitType.Star))
			});
		}
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(Label("Trim W (mm)"));
		stackPanel.Children.Add(numericBox);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(Label("Trim H (mm)"));
		stackPanel2.Children.Add(numericBox2);
		StackPanel stackPanel3 = new StackPanel();
		stackPanel3.Children.Add(Label("Bleed (mm)"));
		stackPanel3.Children.Add(numericBox4);
		Grid.SetColumn(stackPanel, 0);
		Grid.SetColumn(stackPanel2, 2);
		Grid.SetColumn(stackPanel3, 4);
		grid2.Children.Add(stackPanel);
		grid2.Children.Add(stackPanel2);
		grid2.Children.Add(stackPanel3);
		Grid grid3 = new Grid
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(6.0)
		});
		grid3.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.4, GridUnitType.Star)
		});
		StackPanel stackPanel4 = new StackPanel();
		stackPanel4.Children.Add(Label("Quantity"));
		stackPanel4.Children.Add(numericBox3);
		StackPanel stackPanel5 = new StackPanel();
		stackPanel5.Children.Add(Label("Orientation"));
		stackPanel5.Children.Add(comboBox);
		Grid.SetColumn(stackPanel4, 0);
		Grid.SetColumn(stackPanel5, 2);
		grid3.Children.Add(stackPanel4);
		grid3.Children.Add(stackPanel5);
		System.Windows.Controls.TextBlock backText = new System.Windows.Controls.TextBlock
		{
			Text = "Back: blank",
			FontSize = 11.0,
			Foreground = LabelBrush,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "Back…",
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(8.0, 1.0, 8.0, 2.0),
			FontSize = 11.0,
			Margin = new Thickness(6.0, 0.0, 0.0, 0.0),
			ToolTip = "The design for the back of this piece (a PDF page or a picture) — leave it for a blank back"
		};
		Wpf.Ui.Controls.Button button3 = new Wpf.Ui.Controls.Button
		{
			Content = "none",
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(6.0, 1.0, 6.0, 2.0),
			FontSize = 11.0,
			Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
			ToolTip = "Blank back"
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			Visibility = ((_plScheme == PlateScheme.Single) ? Visibility.Collapsed : Visibility.Visible)
		};
		DockPanel.SetDock(button3, Dock.Right);
		DockPanel.SetDock(button2, Dock.Right);
		dockPanel.Children.Add(button3);
		dockPanel.Children.Add(button2);
		dockPanel.Children.Add(backText);
		KeyboardNavigation.SetTabNavigation((DependencyObject)(object)dockPanel, KeyboardNavigationMode.Local);
		button2.TabIndex = 0;
		button3.TabIndex = 1;
		StackPanel stackPanel6 = new StackPanel();
		stackPanel6.Children.Add(grid);
		stackPanel6.Children.Add(grid2);
		stackPanel6.Children.Add(checkBox);
		stackPanel6.Children.Add(checkBox2);
		stackPanel6.Children.Add(grid3);
		stackPanel6.Children.Add(dockPanel);
		Border border = new Border
		{
			Background = System.Windows.Media.Brushes.White,
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(22, 0, 0, 0)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			Child = stackPanel6
		};
		PlateRow row = new PlateRow
		{
			Design = d,
			W = numericBox,
			H = numericBox2,
			Qty = numericBox3,
			BleedBox = numericBox4,
			HasBleed = checkBox,
			Mirror = checkBox2,
			Turn = comboBox,
			BackText = backText,
			BackRow = dockPanel,
			Root = border
		};
		numericBox.ValueChanged += (object? _, EventArgs _) =>
		{
			Changed();
		};
		numericBox2.ValueChanged += (object? _, EventArgs _) =>
		{
			Changed();
		};
		numericBox3.ValueChanged += (object? _, EventArgs _) =>
		{
			Changed();
		};
		numericBox4.ValueChanged += (object? _, EventArgs _) =>
		{
			Changed();
		};
		checkBox.Checked += (object _, RoutedEventArgs _) =>
		{
			Changed();
		};
		checkBox.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Changed();
		};
		checkBox2.Checked += (object _, RoutedEventArgs _) =>
		{
			Changed();
		};
		checkBox2.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Changed();
		};
		comboBox.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Changed();
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_plRows.Remove(row);
			PlateList.Children.Remove(border);
			PlateRecompute();
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
			{
				Filter = "Designs (PDF, JPG, PNG, TIFF)|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff",
				Title = "The back of " + d.Name
			};
			if (openFileDialog.ShowDialog() != true)
			{
				return;
			}
			try
			{
				d.Back = GangDesign.Load(openFileDialog.FileName, CtxOps.ReadablePathKept);
				backText.Text = "Back: " + d.Back.Name;
				PlateRecompute();
			}
			catch (Exception ex)
			{
				StatusText.Text = "Could not open the back: " + ex.Message;
			}
		};
		button3.Click += (object _, RoutedEventArgs _) =>
		{
			d.Back = null;
			backText.Text = "Back: blank";
			PlateRecompute();
		};
		_plRows.Add(row);
		PlateList.Children.Add(border);
		void Changed()
		{
			PlateRecompute();
		}
		static System.Windows.Controls.TextBlock Label(string t)
		{
			return new System.Windows.Controls.TextBlock
			{
				Text = t,
				Foreground = LabelBrush,
				Margin = new Thickness(0.0, 0.0, 0.0, 3.0),
				FontSize = 11.0
			};
		}
	}

	private (double Wmm, double Hmm, PlatePress Press) PlateSheet()
	{
		PlatePress platePress = PlatePress.Presets[Math.Clamp(PlatePressCombo.SelectedIndex, 0, PlatePress.Presets.Length - 1)];
		int num = Math.Clamp(PlatePaperCombo.SelectedIndex, 0, PlatePapers.Length - 1);
		double val;
		double val2;
		if (num == PlatePapers.Length - 1 || (num == 0 && platePress.SheetWmm <= 0.0))
		{
			val = PlateWBox.Value ?? 500.0;
			val2 = PlateHBox.Value ?? 700.0;
		}
		else if (num == 0)
		{
			val = platePress.SheetWmm;
			val2 = platePress.SheetHmm;
		}
		else
		{
			val = PlatePapers[num].W;
			val2 = PlatePapers[num].H;
		}
		double num2 = Math.Max(val, val2);
		double num3 = Math.Min(val, val2);
		if (!_plGripLong)
		{
			return (Wmm: num3, Hmm: num2, Press: platePress);
		}
		return (Wmm: num2, Hmm: num3, Press: platePress);
	}

	private PlateMarks PlateMarksNow(PlatePress press)
	{
		return new PlateMarks
		{
			Registration = (PlateRegCheck.IsChecked == true),
			ColourBar = (PlateBarCheck.IsChecked == true),
			Centre = (PlateCentreCheck.IsChecked == true),
			CutTicks = (PlateTicksCheck.IsChecked == true),
			Slug = (PlateSlugCheck.IsChecked == true),
			SideLay = (PlateLayCheck.IsChecked == true),
			Job = PlateJobBox.Text,
			Press = ((press.SheetWmm > 0.0) ? press.Name : "")
		};
	}

	internal void PlateRecompute()
	{
		if (!_ready || _suppress || !_plMode)
		{
			return;
		}
		PlateEmptyHint.Visibility = ((_plRows.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		var (num, num2, platePress) = PlateSheet();
		if (_plRows.Count == 0)
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			PreviewBox.Width = double.NaN;
			PreviewBox.Height = double.NaN;
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Visible;
			PlateReadoutBox.Visibility = Visibility.Collapsed;
			ExportBtn.IsEnabled = false;
			StatusText.Text = "Add the jobs for this plate";
			SheetLabel.Text = $"{num:0} × {num2:0} mm";
			return;
		}
		List<PlateDesign> list = new List<PlateDesign>();
		foreach (PlateRow plRow in _plRows)
		{
			PlateDesign design = plRow.Design;
			design.TrimWmm = plRow.W.Value ?? design.TrimWmm;
			design.TrimHmm = plRow.H.Value ?? design.TrimHmm;
			design.BleedMm = plRow.BleedBox.Value.GetValueOrDefault();
			design.FileHasBleed = plRow.HasBleed.IsChecked == true;
			design.MirrorEdges = plRow.Mirror.IsChecked == true;
			design.Qty = (int)Math.Round(plRow.Qty.Value ?? 1.0);
			PlateDesign plateDesign = design;
			plateDesign.Turn = plRow.Turn.SelectedIndex switch
			{
				1 => PlateTurn.Upright, 
				2 => PlateTurn.Turned, 
				_ => PlateTurn.Auto, 
			};
			list.Add(design);
		}
		double num3 = PlateGripperBox.Value ?? platePress.GripperMm;
		PlateResult result = PlateLayout.Compute(list, num, num2, num3, PlateMarginBox.Value ?? 3.0, PlateGapBox.Value ?? 3.0, _plScheme, _plAuto, PlateRotateCheck.IsChecked == true, PlateBackRotCheck.IsChecked == true);
		_plResult = result;
		_plDesigns = list;
		try
		{
			PlateRender.BuildPreview(list, result, PlateMarksNow(platePress), _previewPdf, _plShowBack && !result.OnePlate);
			_layout = new List<PlacedPage>();
			DisplayPreview();
			PreviewHint.Visibility = Visibility.Collapsed;
		}
		catch (Exception ex)
		{
			StatusText.Text = "Preview error: " + ex.Message;
		}
		PlateReadoutBox.Visibility = Visibility.Visible;
		int num4 = result.Overflow.Values.Sum();
		string value = string.Join("   ", list.Select((PlateDesign d, int i) => $"{Nm(i)} ×{result.Placed.GetValueOrDefault(i, 0)}"));
		string value2 = _plScheme switch
		{
			PlateScheme.Single => "single-sided", 
			PlateScheme.Sheetwise => "2 plates (front + back)", 
			PlateScheme.WorkAndTurn => "1 plate · work & turn", 
			_ => "1 plate · work & tumble", 
		};
		PlateReadout.Text = $"On the plate:  {value}\n{value2}  ·  waste {result.WasteFraction * 100.0:0} %" + (_plAuto ? $"\nPress run:  {result.RunLength} sheets" : "") + ((num4 > 0) ? $"\n{num4} piece(s) did not fit — a bigger sheet, fewer copies, or let them turn." : "");
		ExportBtn.IsEnabled = result.Pieces > 0;
		StatusText.Text = $"Plate  ·  {list.Count} job(s)  ·  {result.Pieces} on the plate  ·  {value2}";
		SheetLabel.Text = $"{num:0} × {num2:0} mm · gripper {num3:0} mm";
		string Nm(int i)
		{
			return System.IO.Path.GetFileNameWithoutExtension(_plRows[i].Design.Name);
		}
	}

	private async void PlateExport()
	{
		if (_plResult == null || _plResult.Pieces == 0)
		{
			StatusText.Text = "Add the jobs for this plate first.";
			return;
		}
		AppSettings appSettings = AppSettingsStore.Load();
		string baseName = ((_plDesigns.Count == 1) ? System.IO.Path.GetFileNameWithoutExtension(_plDesigns[0].Name) : "plate");
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
		saveFileDialog.Filter = "PDF files (*.pdf)|*.pdf";
		saveFileDialog.Title = "Export the plate";
		saveFileDialog.FileName = appSettings.FilePrefix + baseName + "_plate" + appSettings.FileSuffix + ".pdf";
		Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
		if (!OutputFile.Pick(this, saveFileDialog2, ".ppf"))
		{
			return;
		}
		PlatePress item = PlateSheet().Press;
		PlateMarks marks = PlateMarksNow(item);
		List<PlateDesign> designs = _plDesigns;
		PlateResult result = _plResult;
		bool cip3 = PlateCip3Check.IsChecked == true;
		bool inverted = PlateInvertCheck.IsChecked == true;
		bool pressFix = PlatePressFixCheck.IsChecked == true && PressEngine.Available;
		string outPath = saveFileDialog2.FileName;
		string ppf = System.IO.Path.ChangeExtension(outPath, ".ppf");
		StatusText.Text = "Exporting the plate…";
		ExportBtn.IsEnabled = false;
		JobMeter job = JobMeter.Start("plate", "export", null, result.Pieces);
		try
		{
			string text = await Task.Run(() =>
			{
				string text2 = "";
				int num;
				if (pressFix)
				{
					string text3 = TempFiles.Work("plate_", ".pdf");
					try
					{
						num = PlateRender.Export(designs, result, marks, text3);
						PressEngine.FixResult fixResult = PressEngine.Fix(text3, outPath, cmyk: true, kBlack: true, richText: true);
						if (fixResult.Ok && fixResult.Look.Count == 0)
						{
							text2 = ((fixResult.Summary() == "nothing needed changing") ? "" : fixResult.Summary());
						}
						else
						{
							File.Copy(text3, outPath, overwrite: true);
							text2 = (fixResult.Ok ? "colours left as the jobs have them — converting would have changed the picture" : "colours left as the jobs have them");
							Telemetry.Error("plate", "press colours: " + (fixResult.Ok ? "the plate changed more than its colours" : fixResult.Error));
						}
					}
					finally
					{
						try
						{
							File.Delete(text3);
						}
						catch
						{
						}
					}
				}
				else
				{
					num = PlateRender.Export(designs, result, marks, outPath);
				}
				Watermark.ApplyPdfIfDemo(outPath);
				PlateInk.Separations separations = PlateInk.Analyse(outPath, 0);
				PlateInk.Separations separations2 = ((num > 1) ? PlateInk.Analyse(outPath, 1) : null);
				if (cip3)
				{
					PlateInk.WritePpf(ppf, (marks.Job.Trim().Length > 0) ? marks.Job.Trim() : baseName, result.SheetWpt, result.SheetHpt, separations, separations2, inverted);
				}
				return ((text2.Length > 0) ? (text2 + "\n") : "") + "ink " + PlateInk.CoverageText(separations) + ((separations2 != null) ? ("  ·  back " + PlateInk.CoverageText(separations2)) : "") + ((separations.Exact && (separations2 == null || separations2.Exact)) ? "" : ("  (estimated — the print engine " + (PressEngine.Available ? "gave no answer" : "is not installed") + ")"));
			});
			_plLastExport = outPath;
			StatusText.Text = "Exported " + (result.OnePlate ? "the plate" : "front + back plates") + " → " + outPath + (cip3 ? ("  +  CIP3 " + System.IO.Path.GetFileName(ppf)) : "") + "   ·   " + text.Replace("\n", "   ·   ");
			PlateInkText.Text = text;
			Telemetry.Log("export", "plate", ExportInfo($"{result.Pieces} on plate · {_plScheme}" + (cip3 ? " · cip3" : "")));
			job.Finish(ok: true, "", result.OnePlate ? 1 : 2, SizeMbOf(outPath), $"{designs.Count} job(s), {_plScheme}" + (cip3 ? ", cip3" : ""));
			try
			{
				Process.Start(new ProcessStartInfo(outPath)
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = OutputFile.Explain(ex, "Export error: ");
			Telemetry.Error("plate", "export: " + ex.Message);
			job.Finish(ok: false, ex.Message);
		}
		finally
		{
			ExportBtn.IsEnabled = true;
		}
	}

	private void PressWire()
	{
		TabPressCheck.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressMode(on: true);
		};
		PcOpenBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PressOpenDialog();
		};
		PcViewPageBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressView(plates: false, PressCheck.View.All);
		};
		PcViewAllBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressView(plates: true, PressCheck.View.All);
		};
		PcViewCBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressView(plates: true, PressCheck.View.Cyan);
		};
		PcViewMBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressView(plates: true, PressCheck.View.Magenta);
		};
		PcViewYBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressView(plates: true, PressCheck.View.Yellow);
		};
		PcViewKBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressView(plates: true, PressCheck.View.Black);
		};
		PcViewHeavyBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPressView(plates: true, PressCheck.View.Heavy);
		};
		PcTacBox.ValueChanged += (object? _, EventArgs _) =>
		{
			if (_ready && _pcMode)
			{
				if (_pcReport != null)
				{
					PressCheck.Judge(_pcReport, PressTac);
					PressPaintReport(keepTicks: true);
				}
				if (_pcShowPlates && _pcView == PressCheck.View.Heavy)
				{
					PressShowPage();
				}
				PressPaintInk();
			}
		};
		System.Windows.Controls.CheckBox[] array = new System.Windows.Controls.CheckBox[4] { PcFixCmyk, PcFixK, PcFixRich, PcFixBleed };
		foreach (System.Windows.Controls.CheckBox obj in array)
		{
			obj.Checked += (object _, RoutedEventArgs _) =>
			{
				PressPaintFixButton();
			};
			obj.Unchecked += (object _, RoutedEventArgs _) =>
			{
				PressPaintFixButton();
			};
		}
		PcFixBtn.Click += (object _, RoutedEventArgs _) =>
		{
			PressFix();
		};
		PrevBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (_pcMode)
			{
				PressGoPage(_pcPage - 1);
			}
		};
		NextBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (_pcMode)
			{
				PressGoPage(_pcPage + 1);
			}
		};
	}

	internal void SetPressMode(bool on)
	{
		_pcMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			PressRefresh();
			if (!PressEngine.Available && !_pcEngineAsked && !PromptWindow.Headless)
			{
				_pcEngineAsked = true;
				EnsurePressEngine();
			}
		}
	}

	private async void EnsurePressEngine()
	{
		if (PressEngine.Available)
		{
			return;
		}
		if (!PromptWindow.Ask(this, "Press Check", "Press Check works through the print engine — a one-time download of about 33 MB.\n\nDownload it now?", "Download now", "Not now"))
		{
			StatusText.Text = "Press Check needs the print engine — About → AI Models & Engine → Download.";
			return;
		}
		(bool, string) tuple = await VdpEngine.EnsureEngineAsync(new Progress<string>((string s) =>
		{
			StatusText.Text = s;
		}));
		VdpEngine.ResetScriptVersion();
		StatusText.Text = (tuple.Item1 ? "Print engine ready." : ("Print engine download failed: " + tuple.Item2));
		if (tuple.Item1 && _pcPath != null)
		{
			PressAnalyse();
		}
	}

	private void PressOpenDialog()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "PDF or picture|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff|PDF files (*.pdf)|*.pdf|Pictures (JPG, PNG, TIFF)|*.jpg;*.jpeg;*.png;*.tif;*.tiff",
			Title = "Open the file to check"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			PressOpen(openFileDialog.FileName);
		}
	}

	internal void PressOpen(string path)
	{
		if (_pcFixing)
		{
			return;
		}
		try
		{
			if (File.Exists(path))
			{
				string text = path;
				if (ImagePages.IsImage(path))
				{
					text = ImagePages.Wrap(new string[1] { path });
				}
				else if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
				{
					StatusText.Text = "Press Check reads PDF, JPG, PNG and TIFF.";
					return;
				}
				int pageCount;
				using (FileStream pdfStream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
				{
					pageCount = Conversion.GetPageCount(pdfStream, leaveOpen: true);
				}
				if (pageCount <= 0)
				{
					StatusText.Text = "That file could not be read as a PDF.";
					return;
				}
				_pcPath = text;
				_pcName = System.IO.Path.GetFileName(path);
				_pcDir = System.IO.Path.GetDirectoryName(path) ?? "";
				_pcPages = pageCount;
				_pcPage = 0;
				_pcPageWpt = 0.0;
				PcReadoutBox.Visibility = Visibility.Collapsed;
				_pcInk.Clear();
				_pcReport = null;
				_pcGen++;
				RecentAdd(path);
				_fitOnNextRender = true;
				PressRefresh();
				PressAnalyse();
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = "Could not open the file: " + ex.Message;
			Telemetry.Error("presscheck", "open: " + ex.Message);
		}
	}

	private void PressRefresh()
	{
		if (!_ready || !_pcMode)
		{
			return;
		}
		bool flag = _pcPath != null;
		PcFileBox.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		PcEmptyHint.Visibility = (flag ? Visibility.Collapsed : Visibility.Visible);
		PcBody.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		if (!flag)
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			PreviewBox.Width = double.NaN;
			PreviewBox.Height = double.NaN;
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Visible;
			ExportBtn.IsEnabled = false;
			Wpf.Ui.Controls.Button prevBtn = PrevBtn;
			bool isEnabled = (NextBtn.IsEnabled = false);
			prevBtn.IsEnabled = isEnabled;
			StatusText.Text = "Press Check — open the file the customer sent.";
			SheetLabel.Text = "—";
			return;
		}
		long bytes = 0L;
		try
		{
			bytes = new FileInfo(_pcPath).Length;
		}
		catch
		{
		}
		PcFileName.Text = _pcName;
		PcFileName.ToolTip = _pcName;
		PcFileFacts.Text = $"{_pcPages} page{((_pcPages == 1) ? "" : "s")}  ·  {EnginePdf.Size(bytes)}";
		PressPaintView();
		PressPaintReport();
		PressShowPage();
	}

	private void PressGoPage(int page)
	{
		if (_pcPath != null)
		{
			page = Math.Clamp(page, 0, _pcPages - 1);
			if (page != _pcPage)
			{
				_pcPage = page;
				PressShowPage();
			}
		}
	}

	private void SetPressView(bool plates, PressCheck.View v)
	{
		_pcShowPlates = plates;
		_pcView = v;
		PressPaintView();
		PressShowPage();
	}

	private void PressPaintView()
	{
		On(PcViewPageBtn, !_pcShowPlates);
		On(PcViewAllBtn, _pcShowPlates && _pcView == PressCheck.View.All);
		On(PcViewCBtn, _pcShowPlates && _pcView == PressCheck.View.Cyan);
		On(PcViewMBtn, _pcShowPlates && _pcView == PressCheck.View.Magenta);
		On(PcViewYBtn, _pcShowPlates && _pcView == PressCheck.View.Yellow);
		On(PcViewKBtn, _pcShowPlates && _pcView == PressCheck.View.Black);
		On(PcViewHeavyBtn, _pcShowPlates && _pcView == PressCheck.View.Heavy);
		static void On(Wpf.Ui.Controls.Button b, bool on)
		{
			b.Appearance = ((!on) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		}
	}

	private async void PressShowPage()
	{
		if (!_pcMode || _pcPath == null)
		{
			return;
		}
		string path = _pcPath;
		int page = _pcPage;
		int gen = _pcGen;
		SheetLabel.Text = $"Page {page + 1} of {_pcPages}";
		PrevBtn.IsEnabled = page > 0;
		NextBtn.IsEnabled = page < _pcPages - 1;
		try
		{
			if (_pcPageWpt <= 0.0 || !_pcInk.ContainsKey(page) || !_pcShowPlates)
			{
				using FileStream pdfStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
				SizeF pageSize = Conversion.GetPageSize(pdfStream, page, leaveOpen: true);
				_pcPageWpt = pageSize.Width;
				_pcPageHpt = pageSize.Height;
			}
			if (!_pcShowPlates)
			{
				double dpi = Machine.PreviewDpi(_pcPageWpt, _pcPageHpt);
				using SKBitmap bmp = PdfRaster.PageSafe(path, page, dpi);
				PressPut(ToBitmapImage(bmp));
				PressPaintInk();
				return;
			}
			if (!_pcInk.TryGetValue(page, out PressEngine.Ink value))
			{
				if (!PressEngine.Available)
				{
					StatusText.Text = "The plates need the print engine — About → AI Models & Engine → Download.";
					return;
				}
				StatusText.Text = $"Separating page {page + 1}…";
				double val = Math.Max(_pcPageWpt, _pcPageHpt) / 72.0;
				double sepDpi = Math.Clamp(1500.0 / Math.Max(val, 0.1), 30.0, 200.0);
				double tac = PressTac;
				value = await Task.Run(() => PressEngine.Seps(path, page, sepDpi, tac));
				if (gen != _pcGen || !_pcMode)
				{
					return;
				}
				if (value == null)
				{
					StatusText.Text = "The plates of this page could not be made.";
					return;
				}
				_pcInk[page] = value;
				if (page != _pcPage || !_pcShowPlates)
				{
					PressPaintInk();
					return;
				}
			}
			PressPut(PressCheck.Picture(value.Seps, _pcView, PressTac));
			PressPaintInk();
			StatusText.Text = PressStatus();
		}
		catch (Exception ex)
		{
			StatusText.Text = "Preview error: " + ex.Message;
		}
	}

	private void PressPut(ImageSource img)
	{
		PreviewImage.Source = img;
		OverlayCanvas.Children.Clear();
		_previewActualW = _pcPageWpt / 72.0 * 96.0;
		_previewActualH = _pcPageHpt / 72.0 * 96.0;
		_layout = new List<PlacedPage>();
		PreviewHint.Visibility = Visibility.Collapsed;
		ApplyZoom();
		if (_fitOnNextRender)
		{
			_fitOnNextRender = false;
			ZoomToFit();
		}
	}

	private void PressPaintInk()
	{
		if (_pcPath == null)
		{
			PcInkText.Text = "";
			return;
		}
		double[] array = null;
		double num = 0.0;
		double num2 = 0.0;
		bool flag = false;
		if (_pcInk.TryGetValue(_pcPage, out PressEngine.Ink value))
		{
			array = value.Seps.Coverage;
			num = value.TacMax;
			flag = true;
		}
		PressEngine.PageFacts pageFacts = _pcReport?.Scan?.Pages.FirstOrDefault((PressEngine.PageFacts p) => p.N == _pcPage + 1);
		if (!flag)
		{
			double[] array2 = pageFacts?.Cov;
			if (array2 != null && array2.Length == 4)
			{
				array = array2;
				num = pageFacts.TacMax;
				flag = true;
			}
		}
		if (pageFacts != null)
		{
			num2 = pageFacts.TacOver;
		}
		if (!flag || array == null)
		{
			PcInkText.Text = (_pcBusy ? "Reading the ink…" : "");
			return;
		}
		PcInkText.Text = $"This page:  C {array[0] * 100.0:0} %  ·  M {array[1] * 100.0:0} %  ·  Y {array[2] * 100.0:0} %  ·  K {array[3] * 100.0:0} %\nHeaviest ink {num:0} %" + ((num > PressTac + 0.5) ? ($" — over the {PressTac:0} % limit" + ((num2 >= 0.05) ? $" on {num2:0.#} % of the page" : " in spots")) : $" — inside the {PressTac:0} % limit");
		PcInkText.Foreground = ((num > PressTac + 0.5 && num2 >= 0.5) ? PressWarn : ((System.Windows.Media.Brush)FindResource("TextSecondary")));
	}

	private string PressStatus()
	{
		if (_pcReport != null)
		{
			return "Press Check  ·  " + _pcName + "  ·  " + _pcReport.Verdict.ToLowerInvariant();
		}
		if (!_pcBusy)
		{
			return "Press Check  ·  " + _pcName;
		}
		return "Checking " + _pcName + "…";
	}

	private async void PressAnalyse()
	{
		if (_pcPath == null)
		{
			return;
		}
		if (!PressEngine.Available)
		{
			PressPaintReport();
			return;
		}
		string path = _pcPath;
		int gen = _pcGen;
		double tac = PressTac;
		_pcBusy = true;
		PressPaintReport();
		StatusText.Text = PressStatus();
		JobMeter job = JobMeter.Start("presscheck", "check", null, _pcPages, quietUnlessSlow: true);
		PressCheck.Report rep = null;
		try
		{
			rep = await Task.Run(() =>
			{
				job.Describe(FileProps.Of(path));
				return PressCheck.Analyse(path, tac);
			});
		}
		catch (Exception ex)
		{
			Telemetry.Error("presscheck", "check: " + ex.Message);
		}
		job.Finish(rep?.Read ?? false, (rep != null && rep.Read) ? "" : "unreadable", 0, 0.0, rep?.Verdict ?? "");
		if (gen == _pcGen)
		{
			_pcBusy = false;
			_pcReport = rep;
			PressPaintReport();
			PressPaintInk();
			StatusText.Text = PressStatus();
		}
	}

	private void PressPaintReport(bool keepTicks = false)
	{
		PcFindings.Children.Clear();
		PressCheck.Report pcReport = _pcReport;
		if (pcReport == null || !pcReport.Read)
		{
			bool available = PressEngine.Available;
			System.Windows.Controls.TextBlock pcVerdict = PcVerdict;
			string text;
			if (_pcBusy)
			{
				text = "Checking…";
			}
			else if (available)
			{
				text = ((_pcPath == null) ? "" : "Could not be read");
			}
			else
			{
				text = "Needs the print engine";
			}
			pcVerdict.Text = text;
			System.Windows.Controls.TextBlock pcVerdictSub = PcVerdictSub;
			string text2;
			if (_pcBusy)
			{
				text2 = "Colours, blacks, ink, pictures, bleed — every page.";
			}
			else
			{
				text2 = ((!available) ? "About → AI Models & Engine → Download, then open the file again." : "");
			}
			pcVerdictSub.Text = text2;
			PcVerdictBox.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(241, 242, 245));
			PcVerdict.Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary");
			PcFixBox.Visibility = Visibility.Collapsed;
			ExportBtn.IsEnabled = false;
			return;
		}
		bool flag = pcReport.Stop > 0;
		bool flag2 = pcReport.Check > 0;
		PcVerdict.Text = pcReport.Verdict;
		System.Windows.Controls.TextBlock pcVerdict2 = PcVerdict;
		System.Windows.Media.Brush foreground;
		if (flag)
		{
			foreground = PressStop;
		}
		else
		{
			foreground = (flag2 ? PressWarn : PressGood);
		}
		pcVerdict2.Foreground = foreground;
		Border pcVerdictBox = PcVerdictBox;
		System.Windows.Media.Color color;
		if (flag)
		{
			color = System.Windows.Media.Color.FromRgb(253, 236, 236);
		}
		else
		{
			color = (flag2 ? System.Windows.Media.Color.FromRgb(byte.MaxValue, 244, 221) : System.Windows.Media.Color.FromRgb(230, 245, 234));
		}
		pcVerdictBox.Background = new SolidColorBrush(color);
		System.Windows.Controls.TextBlock pcVerdictSub2 = PcVerdictSub;
		string text3;
		if (flag)
		{
			text3 = "These cost a reprint if they reach the plate.";
		}
		else
		{
			text3 = (flag2 ? "Nothing that stops the job — look before plating." : "Colours, blacks, ink, pictures and bleed are all in order.");
		}
		pcVerdictSub2.Text = text3;
		foreach (PressCheck.Finding finding in pcReport.Findings)
		{
			Grid grid = new Grid
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 7.0)
			};
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			Border element = new Border
			{
				Width = 8.0,
				Height = 8.0,
				CornerRadius = new CornerRadius(4.0),
				Margin = new Thickness(1.0, 5.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Top,
				Background = ((finding.Level == "stop") ? PressStop : ((finding.Level == "check") ? PressWarn : PressGood))
			};
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = finding.What,
				FontSize = 12.0,
				TextWrapping = TextWrapping.Wrap,
				Foreground = (System.Windows.Media.Brush)FindResource("TextPrimary")
			});
			string text4 = finding.Where + ((finding.Fix.Length > 0) ? (((finding.Where.Length > 0) ? "  ·  " : "") + "can be fixed below") : "");
			if (text4.Length > 0)
			{
				stackPanel.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = text4,
					FontSize = 11.0,
					TextWrapping = TextWrapping.Wrap,
					Foreground = PressMuted,
					Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
				});
			}
			Grid.SetColumn(element, 0);
			Grid.SetColumn(stackPanel, 1);
			grid.Children.Add(element);
			grid.Children.Add(stackPanel);
			PcFindings.Children.Add(grid);
		}
		PressEngine.ScanResult scan = pcReport.Scan;
		bool flag3 = scan?.AnyRgb ?? false;
		bool flag4 = scan?.AnyRich ?? false;
		bool flag5 = scan != null && scan.Sum((PressEngine.PageFacts p) => p.RgbBlackText) > 0;
		PcFixBox.Visibility = Visibility.Visible;
		PcFixCmyk.IsEnabled = flag3;
		PcFixK.IsEnabled = flag3;
		PcFixRich.IsEnabled = flag4 | flag3;
		System.Windows.Controls.CheckBox pcFixBleed = PcFixBleed;
		bool isEnabled = (PcBleedBox.IsEnabled = pcReport.NoBleed);
		pcFixBleed.IsEnabled = isEnabled;
		if (!keepTicks)
		{
			PcFixCmyk.IsChecked = flag3;
			PcFixK.IsChecked = flag3;
			PcFixRich.IsChecked = flag4 | flag5;
			PcFixBleed.IsChecked = false;
		}
		System.Windows.Controls.TextBlock pcProfileText = PcProfileText;
		string text5;
		if (scan != null)
		{
			string profile = scan.Profile;
			if (profile != null && profile.Length > 0)
			{
				text5 = "Press profile:  " + scan.Profile;
				goto IL_0584;
			}
		}
		text5 = "";
		goto IL_0584;
		IL_0584:
		pcProfileText.Text = text5;
		PressPaintFixButton();
	}

	private void PressPaintFixButton()
	{
		PressCheck.Report pcReport = _pcReport;
		bool isEnabled = pcReport != null && pcReport.Read && !_pcFixing && ((PcFixCmyk.IsEnabled && PcFixCmyk.IsChecked == true) || (PcFixK.IsEnabled && PcFixK.IsChecked == true) || (PcFixRich.IsEnabled && PcFixRich.IsChecked == true) || (PcFixBleed.IsEnabled && PcFixBleed.IsChecked == true));
		PcFixBtn.IsEnabled = isEnabled;
		ExportBtn.IsEnabled = isEnabled;
		System.Windows.Controls.TextBlock pcNothingText = PcNothingText;
		pcReport = _pcReport;
		pcNothingText.Visibility = ((pcReport == null || !pcReport.Read || PcFixCmyk.IsEnabled || PcFixRich.IsEnabled || PcFixBleed.IsEnabled) ? Visibility.Collapsed : Visibility.Visible);
	}

	private async void PressFix()
	{
		if (_pcPath == null)
		{
			return;
		}
		PressCheck.Report pcReport = _pcReport;
		if (pcReport == null || !pcReport.Read || _pcFixing)
		{
			return;
		}
		if (!PressEngine.Available)
		{
			EnsurePressEngine();
			return;
		}
		bool cmyk = PcFixCmyk.IsEnabled && PcFixCmyk.IsChecked == true;
		bool kBlack = PcFixK.IsEnabled && PcFixK.IsChecked == true;
		bool rich = PcFixRich.IsEnabled && PcFixRich.IsChecked == true;
		bool bleed = PcFixBleed.IsEnabled && PcFixBleed.IsChecked == true;
		double bleedMm = PcBleedBox.Value ?? 3.0;
		if (!cmyk && !kBlack && !rich && !bleed)
		{
			StatusText.Text = "Tick what to fix first.";
			return;
		}
		AppSettings appSettings = AppSettingsStore.Load();
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
		saveFileDialog.Filter = "PDF files (*.pdf)|*.pdf";
		saveFileDialog.Title = "Save the press-ready copy";
		saveFileDialog.FileName = appSettings.FilePrefix + System.IO.Path.GetFileNameWithoutExtension(_pcName) + "_press" + appSettings.FileSuffix + ".pdf";
		Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
		if (Directory.Exists(_pcDir))
		{
			saveFileDialog2.InitialDirectory = _pcDir;
		}
		if (!OutputFile.Pick(this, saveFileDialog2))
		{
			return;
		}
		string src = _pcPath;
		string outPath = saveFileDialog2.FileName;
		if (string.Equals(System.IO.Path.GetFullPath(src), System.IO.Path.GetFullPath(outPath), StringComparison.OrdinalIgnoreCase))
		{
			StatusText.Text = "Save the copy under another name — the customer's file is never overwritten.";
			return;
		}
		_pcFixing = true;
		PressPaintFixButton();
		PcOpenBtn.IsEnabled = false;
		StatusText.Text = "Making the press-ready copy…";
		JobMeter job = JobMeter.Start("presscheck", "fix", null, _pcPages);
		try
		{
			var (fixResult, text) = await Task.Run(() =>
			{
				job.Describe(FileProps.Of(src));
				string text4 = src;
				string text5 = null;
				try
				{
					if (bleed)
					{
						text5 = TempFiles.Work("bleed_", ".pdf");
						(bool, string) tuple2 = PressEngine.Bleed(src, text5, bleedMm);
						if (!tuple2.Item1)
						{
							return ((PressEngine.FixResult, string))(null, "The bleed could not be added: " + tuple2.Item2);
						}
						text4 = text5;
					}
					if (cmyk | kBlack | rich)
					{
						PressEngine.FixResult fixResult2 = PressEngine.Fix(text4, outPath, cmyk, kBlack, rich);
						if (!fixResult2.Ok)
						{
							return ((PressEngine.FixResult, string))(null, (fixResult2.Error.Length > 0) ? fixResult2.Error : "The engine gave no answer.");
						}
						Watermark.ApplyPdfIfDemo(outPath);
						return (fixResult2, "");
					}
					File.Copy(text4, outPath, overwrite: true);
					Watermark.ApplyPdfIfDemo(outPath);
					return (new PressEngine.FixResult
					{
						Ok = true,
						Pages = _pcPages
					}, "");
				}
				finally
				{
					if (text5 != null)
					{
						try
						{
							File.Delete(text5);
						}
						catch
						{
						}
					}
				}
			});
			if (fixResult == null)
			{
				StatusText.Text = "Press Check: " + text;
				Telemetry.Error("presscheck", "fix: " + text);
				job.Finish(ok: false, text);
				return;
			}
			string text2 = string.Join("  ·  ", new string[2]
			{
				bleed ? $"{bleedMm:0.#} mm bleed mirrored" : "",
				(cmyk | kBlack | rich) ? fixResult.Summary() : ""
			}.Where((string s) => s.Length > 0));
			Telemetry.Log("export", "presscheck", ExportInfo((cmyk ? "cmyk " : "") + (kBlack ? "k " : "") + (rich ? "rich " : "") + (bleed ? "bleed" : "")).Trim());
			job.Finish(ok: true, "", fixResult.Pages, SizeMbOf(outPath), (cmyk ? "cmyk " : "") + (kBlack ? "k " : "") + (rich ? "rich " : "") + (bleed ? "bleed" : ""));
			_pcFixing = false;
			PressOpen(outPath);
			PcReadoutBox.Visibility = Visibility.Visible;
			string text3 = ((fixResult.Look.Count == 0) ? "" : ("\nLook at page " + string.Join(", ", from l in fixResult.Look.Take(6)
				select l.N) + ((fixResult.Look.Count > 6) ? "…" : "") + " against the original before plating — " + ((fixResult.Look.Count == 1) ? "it changed" : "they changed") + " more than a colour conversion should."));
			bool flag = text3.Length > 0 || fixResult.Remaining("unsafe") > 0;
			PcReadoutBox.Background = new SolidColorBrush(flag ? System.Windows.Media.Color.FromRgb(byte.MaxValue, 244, 221) : System.Windows.Media.Color.FromRgb(230, 245, 234));
			PcReadout.Foreground = new SolidColorBrush(flag ? System.Windows.Media.Color.FromRgb(122, 82, 0) : System.Windows.Media.Color.FromRgb(23, 100, 58));
			PcReadout.Text = "Saved the press-ready copy.\n" + text2 + text3;
			StatusText.Text = "Saved → " + outPath;
		}
		catch (Exception ex)
		{
			StatusText.Text = OutputFile.Explain(ex, "Press Check error: ");
			Telemetry.Error("presscheck", "fix: " + ex.Message);
			job.Finish(ok: false, ex.Message);
		}
		finally
		{
			_pcFixing = false;
			PcOpenBtn.IsEnabled = true;
			PressPaintFixButton();
		}
	}

	internal void PressViewForAudit(bool plates, PressCheck.View v)
	{
		SetPressView(plates, v);
	}

	private bool IsCustomSelected()
	{
		return SheetCombo.SelectedIndex >= CustomSheetIndex;
	}

	private SavedSheet? SelectedSaved()
	{
		int num = SheetCombo.SelectedIndex - SheetSizes.Presets.Length;
		if (num < 0 || num >= _savedSheets.Count)
		{
			return null;
		}
		return _savedSheets[num];
	}

	private (double W, double H) SelectedSheetMm()
	{
		SavedSheet savedSheet = SelectedSaved();
		if (savedSheet != null)
		{
			return (W: savedSheet.WidthMm, H: savedSheet.HeightMm);
		}
		if (IsCustomSelected() || SheetCombo.SelectedIndex < 0)
		{
			return (W: Units.ToMm(CustomWBox.Value ?? 1.0, _unit), H: Units.ToMm(CustomHBox.Value ?? 1.0, _unit));
		}
		SheetSize sheetSize = SheetSizes.Presets[SheetCombo.SelectedIndex];
		return (W: sheetSize.WidthMm, H: sheetSize.HeightMm);
	}

	private void FillSheetCombo(int select)
	{
		try
		{
			_savedSheets = AppSettingsStore.Load().SavedSheets ?? new List<SavedSheet>();
		}
		catch
		{
			_savedSheets = new List<SavedSheet>();
		}
		_savedSheets = _savedSheets.Where((SavedSheet s) => !string.IsNullOrWhiteSpace(s.Name) && s.WidthMm > 0.0 && s.HeightMm > 0.0).ToList();
		SheetCombo.Items.Clear();
		SheetSize[] presets = SheetSizes.Presets;
		foreach (SheetSize sheetSize in presets)
		{
			SheetCombo.Items.Add(sheetSize.Name);
		}
		foreach (SavedSheet savedSheet in _savedSheets)
		{
			SheetCombo.Items.Add(savedSheet.Name);
		}
		SheetCombo.Items.Add("Custom size…");
		SheetCombo.SelectedIndex = Math.Clamp(select, 0, SheetCombo.Items.Count - 1);
	}

	private void SelectPresetSheet(int sheetIndex, string? sheetName)
	{
		if (sheetIndex >= 0 && sheetIndex < SheetSizes.Presets.Length)
		{
			SheetCombo.SelectedIndex = sheetIndex;
			return;
		}
		int num = (string.IsNullOrWhiteSpace(sheetName) ? (-1) : _savedSheets.FindIndex((SavedSheet s) => string.Equals(s.Name, sheetName, StringComparison.OrdinalIgnoreCase)));
		SheetCombo.SelectedIndex = ((num >= 0) ? (SheetSizes.Presets.Length + num) : CustomSheetIndex);
	}

	private void SaveSheetSize()
	{
		double num = Units.ToMm(CustomWBox.Value.GetValueOrDefault(), _unit);
		double num2 = Units.ToMm(CustomHBox.Value.GetValueOrDefault(), _unit);
		if (num < 1.0 || num2 < 1.0)
		{
			StatusText.Text = "Type the sheet's width and height first.";
			return;
		}
		string value = Units.Suffix(_unit);
		string name = (SheetNameBox.Text ?? "").Trim();
		if (name.Length == 0)
		{
			name = $"{CustomWBox.Value.GetValueOrDefault().ToString("0.##", CultureInfo.InvariantCulture)} × {CustomHBox.Value.GetValueOrDefault().ToString("0.##", CultureInfo.InvariantCulture)} {value}";
		}
		int num3;
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			AppSettings appSettings2 = appSettings;
			if (appSettings2.SavedSheets == null)
			{
				List<SavedSheet> list = (appSettings2.SavedSheets = new List<SavedSheet>());
			}
			num3 = appSettings.SavedSheets.FindIndex((SavedSheet s) => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
			SavedSheet savedSheet = new SavedSheet
			{
				Name = name,
				WidthMm = Math.Round(num, 2),
				HeightMm = Math.Round(num2, 2)
			};
			if (num3 >= 0)
			{
				appSettings.SavedSheets[num3] = savedSheet;
			}
			else
			{
				appSettings.SavedSheets.Add(savedSheet);
				num3 = appSettings.SavedSheets.Count - 1;
			}
			AppSettingsStore.Save(appSettings);
		}
		catch
		{
			StatusText.Text = "The size could not be saved — the settings file is busy. Try again.";
			return;
		}
		SheetNameBox.Text = "";
		FillSheetCombo(SheetSizes.Presets.Length + num3);
		StatusText.Text = "“" + name + "” is in the Sheet list now.";
	}

	private void RemoveSheetSize()
	{
		SavedSheet gone = SelectedSaved();
		if (gone == null)
		{
			return;
		}
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.SavedSheets?.RemoveAll((SavedSheet s) => string.Equals(s.Name, gone.Name, StringComparison.OrdinalIgnoreCase));
			AppSettingsStore.Save(appSettings);
		}
		catch
		{
			StatusText.Text = "The size could not be removed — the settings file is busy. Try again.";
			return;
		}
		CustomWBox.Value = Units.FromMm(gone.WidthMm, _unit);
		CustomHBox.Value = Units.FromMm(gone.HeightMm, _unit);
		FillSheetCombo(int.MaxValue);
		StatusText.Text = "“" + gone.Name + "” is out of the list; the job keeps that size as Custom.";
	}

	private void SetShrinkMode(bool on)
	{
		_shMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		UpdatePanelForMode();
		if (on)
		{
			ShrinkRecompute();
			if (!VdpEngine.IsAvailable && !_shEngineAsked)
			{
				_shEngineAsked = true;
				EnsureShrinkEngine();
			}
		}
	}

	private void ShrinkWire()
	{
		TabShrink.Click += (object _, RoutedEventArgs _) =>
		{
			SetShrinkMode(on: true);
		};
		ShrinkAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShrinkAddFiles();
		};
		ShrinkRunBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ShrinkRun();
		};
	}

	private async void EnsureShrinkEngine()
	{
		if (VdpEngine.IsAvailable)
		{
			return;
		}
		if (!PromptWindow.Ask(this, "Shrink PDF", "Shrink PDF works through the print engine — a one-time download of about 33 MB.\n\nDownload it now?", "Download now", "Not now"))
		{
			StatusText.Text = "Shrink PDF needs the print engine — About → AI Models & Engine → Download.";
			return;
		}
		(bool, string) tuple = await VdpEngine.EnsureEngineAsync(new Progress<string>((string s) =>
		{
			StatusText.Text = s;
		}));
		VdpEngine.ResetScriptVersion();
		StatusText.Text = (tuple.Item1 ? "Print engine ready." : ("Print engine download failed: " + tuple.Item2));
	}

	private void ShrinkAddFiles()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "PDF files (*.pdf)|*.pdf",
			Multiselect = true,
			Title = "Add the PDFs to shrink"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			ShrinkAddPaths(openFileDialog.FileNames);
		}
	}

	internal void ShrinkAddPaths(IEnumerable<string> paths)
	{
		ShrinkItem shrinkItem = null;
		foreach (string p in paths)
		{
			if (!p.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || !File.Exists(p) || _shFiles.Any((ShrinkItem f) => string.Equals(f.Path, p, StringComparison.OrdinalIgnoreCase)))
			{
				continue;
			}
			ShrinkItem shrinkItem2 = new ShrinkItem
			{
				Path = p,
				Bytes = new FileInfo(p).Length
			};
			try
			{
				using FileStream pdfStream = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
				shrinkItem2.Pages = Conversion.GetPageCount(pdfStream, leaveOpen: true);
			}
			catch
			{
				shrinkItem2.Pages = 0;
			}
			shrinkItem2.Status = ((shrinkItem2.Pages > 0) ? $"{EnginePdf.Size(shrinkItem2.Bytes)}  ·  {shrinkItem2.Pages} pages" : (EnginePdf.Size(shrinkItem2.Bytes) + "  ·  could not be read as a PDF"));
			_shFiles.Add(shrinkItem2);
			if (shrinkItem == null)
			{
				shrinkItem = shrinkItem2;
			}
			RecentAdd(p);
		}
		ShrinkRebuildList();
		ShrinkRecompute();
		if (shrinkItem != null)
		{
			ShrinkPreview(shrinkItem);
		}
	}

	private void ShrinkRebuildList()
	{
		ShrinkList.Children.Clear();
		ShrinkEmptyHint.Visibility = ((_shFiles.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		foreach (ShrinkItem shFile in _shFiles)
		{
			ShrinkItem it = shFile;
			Border border = new Border
			{
				Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(byte.MaxValue, 250, 250, 252)),
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 0, 0, 0)),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(9.0),
				Padding = new Thickness(9.0, 7.0, 9.0, 7.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
			};
			StackPanel stackPanel = new StackPanel();
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = System.IO.Path.GetFileName(it.Path),
				FontSize = 12.0,
				FontWeight = FontWeights.Medium,
				TextTrimming = TextTrimming.CharacterEllipsis,
				ToolTip = it.Path,
				VerticalAlignment = VerticalAlignment.Center
			};
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = "✕",
				Padding = new Thickness(7.0, 1.0, 7.0, 1.0),
				FontSize = 11.0,
				Margin = new Thickness(4.0, 0.0, 0.0, 0.0),
				ToolTip = "Remove from the list",
				IsEnabled = !_shRunning
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_shFiles.Remove(it);
				ShrinkRebuildList();
				ShrinkRecompute();
			};
			Grid.SetColumn(element, 0);
			Grid.SetColumn(button, 1);
			grid.Children.Add(element);
			grid.Children.Add(button);
			stackPanel.Children.Add(grid);
			System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
			{
				Text = it.Status,
				FontSize = 11.0,
				Foreground = ((it.OutPath == null) ? ShrinkMuted : ShrinkInk),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			it.StatusText = textBlock;
			stackPanel.Children.Add(textBlock);
			border.Child = stackPanel;
			ShrinkList.Children.Add(border);
		}
	}

	private void ShrinkRecompute()
	{
		if (!_ready || !_shMode)
		{
			return;
		}
		bool flag = _shFiles.Any((ShrinkItem f) => f.Pages > 0 && f.OutPath == null);
		ShrinkRunBtn.IsEnabled = (flag && !_shRunning) || _shRunning;
		ExportBtn.IsEnabled = flag && !_shRunning;
		if (_shFiles.Count == 0)
		{
			ShrinkReadout.Text = "Each file is saved beside the original as name_small.pdf. The pages stay exactly the same — every page's size and a few drawn pages are compared before the copy is accepted.";
			StatusText.Text = "Shrink PDF — add the files that came out too big.";
			if (!_shRunning)
			{
				PreviewImage.Source = null;
				SyncSheetShadow();
				PreviewHint.Visibility = Visibility.Visible;
			}
			return;
		}
		long bytes = _shFiles.Sum((ShrinkItem f) => f.Bytes);
		int value = _shFiles.Sum((ShrinkItem f) => f.Pages);
		ShrinkReadout.Text = $"{_shFiles.Count} file{((_shFiles.Count == 1) ? "" : "s")}  ·  {EnginePdf.Size(bytes)}  ·  {value} pages. " + "Each file is saved beside its original as name_small.pdf; the pages stay exactly the same.";
		StatusText.Text = $"Shrink PDF — {_shFiles.Count} file(s), {EnginePdf.Size(bytes)}.";
	}

	private void ShrinkPreview(ShrinkItem it)
	{
		try
		{
			using FileStream pdfStream = new FileStream(it.Path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
			using SKBitmap bmp = Conversion.ToImage(pdfStream, 0, leaveOpen: true, null, new PDFtoImage.RenderOptions(96));
			BitmapImage bitmapImage = ToBitmapImage(bmp);
			PreviewImage.Source = bitmapImage;
			_previewActualW = bitmapImage.PixelWidth;
			_previewActualH = bitmapImage.PixelHeight;
			_layout = new List<PlacedPage>();
			PreviewHint.Visibility = Visibility.Collapsed;
			ApplyZoom();
			ZoomToFit();
			SheetLabel.Text = "Page 1 of " + System.IO.Path.GetFileName(it.Path);
		}
		catch
		{
		}
	}

	private async void ShrinkRun()
	{
		if (_shRunning)
		{
			_shCts?.Cancel();
			StatusText.Text = "Stopping…";
			return;
		}
		if (!VdpEngine.IsAvailable)
		{
			EnsureShrinkEngine();
			return;
		}
		List<ShrinkItem> list = _shFiles.Where((ShrinkItem f) => f.Pages > 0 && f.OutPath == null).ToList();
		if (list.Count == 0)
		{
			StatusText.Text = "Add a PDF first.";
			return;
		}
		_shRunning = true;
		CancellationTokenSource cts = (_shCts = new CancellationTokenSource());
		object runLabel = ShrinkRunBtn.Content;
		ShrinkRunBtn.Content = "Cancel";
		ShrinkRunBtn.Appearance = ControlAppearance.Secondary;
		ShrinkAddBtn.IsEnabled = false;
		ExportBtn.IsEnabled = false;
		ShrinkRebuildList();
		long inTotal = 0L;
		long outTotal = 0L;
		int shrunk = 0;
		int same = 0;
		string firstOut = null;
		try
		{
			foreach (ShrinkItem item in list)
			{
				ShrinkItem it = item;
				if (cts.IsCancellationRequested)
				{
					break;
				}
				string name = System.IO.Path.GetFileName(it.Path);
				Say("reading…");
				Progress<double> prog = new Progress<double>((double f) =>
				{
					Say($"reading {f * 100.0:0} %");
				});
				string tmp = TempFiles.Work("fix_", ".pdf");
				JobMeter job = JobMeter.Start("shrink", "shrink", null, it.Pages);
				job.Cancel = cts.Cancel;
				EnginePdf.CompactResult compactResult = await Task.Run(() =>
				{
					job.Describe(FileProps.Of(it.Path));
					return EnginePdf.Compact(it.Path, tmp, prog, cts.Token);
				});
				JobMeter jobMeter = job;
				bool ok = compactResult.Ok || cts.IsCancellationRequested;
				string? err = (compactResult.Ok ? "" : compactResult.Why);
				int pages = compactResult.Pages;
				double outMb = (double)compactResult.DstBytes / 1048576.0;
				string detail;
				if (cts.IsCancellationRequested)
				{
					detail = "stopped";
				}
				else
				{
					detail = (compactResult.Ok ? $"{compactResult.Dups} shared" : "");
				}
				jobMeter.Finish(ok, err, pages, outMb, detail);
				if (cts.IsCancellationRequested)
				{
					try
					{
						File.Delete(tmp);
					}
					catch
					{
					}
					Say($"{EnginePdf.Size(it.Bytes)}  ·  {it.Pages} pages  ·  stopped");
					break;
				}
				if (!compactResult.Ok)
				{
					try
					{
						File.Delete(tmp);
					}
					catch
					{
					}
					Say("could not be shrunk — " + compactResult.Why);
					Telemetry.Error("shrink", compactResult.Why);
				}
				else if (compactResult.DstBytes > 0 && (double)compactResult.DstBytes < (double)compactResult.SrcBytes * 0.95)
				{
					string text = CtxOps.DedupePath(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(it.Path) ?? ".", System.IO.Path.GetFileNameWithoutExtension(it.Path) + "_small.pdf"));
					File.Move(tmp, text);
					Watermark.ApplyPdfIfDemo(text);
					it.OutPath = text;
					if (firstOut == null)
					{
						firstOut = text;
					}
					shrunk++;
					inTotal += compactResult.SrcBytes;
					outTotal += compactResult.DstBytes;
					Say($"{EnginePdf.Size(compactResult.SrcBytes)}  →  {EnginePdf.Size(compactResult.DstBytes)}  ·  {compactResult.Pages} pages  ·  {compactResult.Seconds:0} s  ·  saved as {System.IO.Path.GetFileName(text)}");
					if (it.StatusText != null)
					{
						it.StatusText.Foreground = ShrinkInk;
					}
				}
				else
				{
					try
					{
						File.Delete(tmp);
					}
					catch
					{
					}
					same++;
					Say($"{EnginePdf.Size(it.Bytes)}  ·  {it.Pages} pages  ·  nothing to shrink — nothing repeats from page to page");
				}
				void Say(string s)
				{
					it.Status = s;
					if (it.StatusText != null)
					{
						it.StatusText.Text = s;
					}
					StatusText.Text = "Shrinking " + name + " — " + s;
				}
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = "Shrink error: " + ex.Message;
			Telemetry.Error("shrink", ex.Message);
		}
		finally
		{
			_shRunning = false;
			_shCts = null;
			cts.Dispose();
			ShrinkRunBtn.Content = runLabel;
			ShrinkRunBtn.Appearance = ControlAppearance.Primary;
			ShrinkAddBtn.IsEnabled = true;
			ShrinkRebuildList();
			ShrinkRecompute();
		}
		if (shrunk > 0)
		{
			Telemetry.Log("export", "shrink", $"{shrunk} file(s): {inTotal / 1000000} MB -> {outTotal / 1000000} MB");
			string text2 = ((shrunk == 1) ? (EnginePdf.Size(inTotal) + " → " + EnginePdf.Size(outTotal)) : $"{shrunk} files, {EnginePdf.Size(inTotal)} → {EnginePdf.Size(outTotal)}");
			ShrinkReadout.Text = $"Done — {text2}. Saved beside the original{((shrunk == 1) ? "" : "s")} as name_small.pdf" + ((same > 0) ? $"; {same} had nothing to shrink." : ".");
			StatusText.Text = "Shrunk: " + text2 + ".";
			if (!PromptWindow.Headless)
			{
				App.OpenUrl(System.IO.Path.GetDirectoryName(firstOut) ?? firstOut);
			}
		}
		else if (!cts.IsCancellationRequested)
		{
			StatusText.Text = ((same > 0) ? "Nothing to shrink — nothing in these files repeats from page to page." : StatusText.Text);
		}
	}

	internal void ShrinkForAudit(string pdf)
	{
		SetShrinkMode(on: true);
		ShrinkAddPaths(new string[1] { pdf });
		ShrinkRun();
	}

	internal void ShrinkClearForAudit()
	{
		_shFiles.Clear();
		ShrinkRebuildList();
		ShrinkRecompute();
	}

	private void SetSideBindMode(bool on)
	{
		_sbMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
		}
		UpdateModeTabs();
		UpdatePanelForMode();
		if (on)
		{
			SbLoadUi();
			_fitOnNextRender = true;
			SbRecompute();
			SbSchedulePreview(now: true);
		}
	}

	private double SbShow(double mm)
	{
		return Math.Round(Units.FromMm(mm, _unit), (_unit == LengthUnit.Inch) ? 3 : 2);
	}

	private double SbMm(double? shown)
	{
		return Units.ToMm(shown.GetValueOrDefault(), _unit);
	}

	private void SideBindWire()
	{
		TabSideBind.Click += (object _, RoutedEventArgs _) =>
		{
			SetSideBindMode(on: true);
		};
		SbAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SbAddFiles();
		};
		SbClearBtn.Click += (object _, RoutedEventArgs _) =>
		{
			_sbItems.Clear();
			_sbSel = 0;
			_sbLastOut = null;
			SbRecompute();
			SbSchedulePreview(now: true);
		};
		(string, string)[] edges = SideBind.Edges;
		for (int num = 0; num < edges.Length; num++)
		{
			string item = edges[num].Item2;
			SbEdgeCombo.Items.Add(new ComboBoxItem
			{
				Content = item
			});
		}
		edges = SideBind.Fills;
		for (int num = 0; num < edges.Length; num++)
		{
			string item2 = edges[num].Item2;
			SbFillCombo.Items.Add(new ComboBoxItem
			{
				Content = item2
			});
		}
		SbSidesCombo.Items.Add(new ComboBoxItem
		{
			Content = "One side"
		});
		SbSidesCombo.Items.Add(new ComboBoxItem
		{
			Content = "Both sides (duplex)"
		});
		SbSidesCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!_sbSuppress)
			{
				SbReadUi();
				if (_sb.Duplex)
				{
					_sbSel -= _sbSel % 2;
				}
				SbRefreshRows();
				SbRecompute();
				SbSchedulePreview();
			}
		};
		SbEdgeCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Changed();
		};
		SbFillCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Changed();
		};
		SbStripBox.ValueChanged += (object? _, EventArgs _) =>
		{
			Changed();
		};
		SbSmoothSlider.ValueChanged += (object _, RoutedPropertyChangedEventArgs<double> _) =>
		{
			SbSmoothLabel.Text = ((int)Math.Round(SbSmoothSlider.Value)).ToString();
			Changed();
		};
		SbColorBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			Changed();
		};
		SbPinCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			Changed();
		};
		SbPinCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Changed();
		};
		SbPinsBox.ValueChanged += (object? _, EventArgs _) =>
		{
			Changed();
		};
		SbPinInsetBox.ValueChanged += (object? _, EventArgs _) =>
		{
			Changed();
		};
		SbExportBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SbExport();
		};
		SbImposeBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SbImpose();
		};
		SbLoadUi();
		void Changed()
		{
			if (!_sbSuppress)
			{
				SbReadUi();
				SbRefreshRows();
				SbRecompute();
				SbSchedulePreview();
			}
		}
	}

	private void SbLoadUi()
	{
		_sbSuppress = true;
		try
		{
			string text = Units.Suffix(_unit);
			SbStripLabel.Text = "Strip (" + text + ")";
			SbPinInsetLabel.Text = "From edge (" + text + ")";
			SbSidesCombo.SelectedIndex = (_sb.Duplex ? 1 : 0);
			SbEdgeCombo.SelectedIndex = Math.Max(0, Array.FindIndex(SideBind.Edges, ((string Key, string Label) e) => e.Key == _sb.Edge));
			SbFillCombo.SelectedIndex = Math.Max(0, Array.FindIndex(SideBind.Fills, ((string Key, string Label) f) => f.Key == _sb.Fill));
			SbStripBox.Value = SbShow(_sb.StripMm);
			SbSmoothSlider.Value = Math.Clamp(_sb.Smooth, 0.0, 100.0);
			SbSmoothLabel.Text = ((int)Math.Round(_sb.Smooth)).ToString();
			SbColorBox.Text = _sb.Color;
			SbPinCheck.IsChecked = _sb.PinMarks;
			SbPinsBox.Value = _sb.Pins;
			SbPinInsetBox.Value = SbShow(_sb.PinInsetMm);
		}
		finally
		{
			_sbSuppress = false;
		}
		SbRefreshRows();
	}

	private void SbReadUi()
	{
		_sb.Duplex = SbSidesCombo.SelectedIndex == 1;
		_sb.Edge = SideBind.Edges[Math.Clamp(SbEdgeCombo.SelectedIndex, 0, SideBind.Edges.Length - 1)].Key;
		_sb.Fill = SideBind.Fills[Math.Clamp(SbFillCombo.SelectedIndex, 0, SideBind.Fills.Length - 1)].Key;
		_sb.StripMm = Math.Clamp(SbMm(SbStripBox.Value), 0.0, 100.0);
		_sb.Smooth = Math.Clamp(SbSmoothSlider.Value, 0.0, 100.0);
		_sb.Color = BfCleanHex(SbColorBox.Text);
		_sb.PinMarks = SbPinCheck.IsChecked == true;
		_sb.Pins = (int)Math.Clamp(SbPinsBox.Value ?? 2.0, 1.0, 6.0);
		_sb.PinInsetMm = Math.Clamp(SbMm(SbPinInsetBox.Value), 1.0, 100.0);
	}

	private void SbRefreshRows()
	{
		SbSmoothRow.Visibility = ((!(_sb.Fill == "match")) ? Visibility.Collapsed : Visibility.Visible);
		SbColorRow.Visibility = ((!(_sb.Fill == "colour")) ? Visibility.Collapsed : Visibility.Visible);
		SbPinRow.Visibility = ((!_sb.PinMarks) ? Visibility.Collapsed : Visibility.Visible);
		if (_sb.Fill == "colour" && BorderFit.TryParseHex(_sb.Color, out (float, float, float) c))
		{
			SbSwatch.Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb((byte)c.Item1, (byte)c.Item2, (byte)c.Item3));
		}
		else
		{
			SbSwatch.Background = System.Windows.Media.Brushes.White;
		}
		string text = SideBind.EdgeOf(_sb, 1);
		System.Windows.Controls.TextBlock sbSideNote = SbSideNote;
		string text2;
		if (_sb.Duplex)
		{
			text2 = ((text != SideBind.EdgeOf(_sb, 0)) ? $"Printed on both sides: page 1, 3, 5 … get the strip on the {SideBind.EdgeOf(_sb, 0)}, page 2, 4, 6 … on the {text} — so front and back meet at the pins." : ("Printed on both sides, bound along the " + text + ": the sheet turns side to side, so the strip stays where it is."));
		}
		else
		{
			text2 = "Printed on one side: the strip is on the same side of every page.";
		}
		sbSideNote.Text = text2;
	}

	private void SbAddFiles()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "PDF and pictures (*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff)|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff",
			Multiselect = true,
			Title = "Open the book"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			SbAddPaths(openFileDialog.FileNames);
		}
	}

	internal void SbAddPaths(IEnumerable<string> paths)
	{
		List<string> list = paths.Where(BorderFit.Accepts).OrderBy((string p) => System.IO.Path.GetFileName(p), NaturalOrder.Instance).ToList();
		if (list.Count == 0)
		{
			StatusText.Text = "Drop the book here — a PDF, or JPG / PNG / TIFF pages.";
			return;
		}
		List<BorderFit.Item> list2 = BorderFit.Expand(list, (string f, Exception ex) =>
		{
			StatusText.Text = "Could not open " + System.IO.Path.GetFileName(f) + ": " + ex.Message;
		});
		if (list2.Count == 0)
		{
			return;
		}
		_sbItems.Clear();
		_sbItems.AddRange(list2);
		foreach (string item in list)
		{
			RecentAdd(item);
		}
		_sbSel = 0;
		_sbGen++;
		_sbLastOut = null;
		_fitOnNextRender = true;
		SbRecompute();
		SbSchedulePreview(now: true);
	}

	private void SbRecompute()
	{
		if (!_ready || !_sbMode)
		{
			return;
		}
		bool flag = _sbItems.Count > 0;
		SbExportBtn.IsEnabled = flag && !_sbBusy;
		ExportBtn.IsEnabled = flag && !_sbBusy;
		SbClearBtn.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		SbImposeBtn.Visibility = ((_sbLastOut == null || !File.Exists(_sbLastOut)) ? Visibility.Collapsed : Visibility.Visible);
		if (!flag)
		{
			SbFileText.Text = "No book yet — add the PDF, or drop it here.";
			SbReadout.Text = "Each page gets a strip for the pins on its binding side, in the page's own colours. Nothing of the design goes under the pins.";
			StatusText.Text = "Side Binding — add the book.";
			return;
		}
		List<string> list = _sbItems.Select((BorderFit.Item i) => i.Path).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		SbFileText.Text = ((list.Count == 1) ? $"{System.IO.Path.GetFileName(list[0])}  ·  {_sbItems.Count} page{((_sbItems.Count == 1) ? "" : "s")}" : $"{list.Count} files  ·  {_sbItems.Count} pages, in the order added");
		try
		{
			string text = SideBind.Describe(_sbItems, _sb);
			if (_sb.Duplex && _sbItems.Count % 2 == 1)
			{
				text += " · the last leaf has a blank back";
			}
			SbReadout.Text = text;
			StatusText.Text = "Side Binding — " + text;
		}
		catch (Exception ex)
		{
			SbReadout.Text = "⚠ " + ex.Message;
		}
	}

	private void SbSelect(int index)
	{
		if (_sbItems.Count != 0)
		{
			_ = _sb.Duplex;
			index = Math.Clamp(index, 0, _sbItems.Count - 1);
			if (_sb.Duplex)
			{
				index -= index % 2;
			}
			if (index != _sbSel)
			{
				_sbSel = index;
				SbSchedulePreview(now: true);
			}
		}
	}

	private void SbSchedulePreview(bool now = false)
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected Obj, but got Unknown
		if (_ready && _sbMode)
		{
			if (_sbTimer == null)
			{
				_sbTimer = new DispatcherTimer
				{
					Interval = TimeSpan.FromMilliseconds(260L)
				};
			}
			_sbTimer.Stop();
			_sbTimer.Tick -= SbTimerTick;
			_sbTimer.Tick += SbTimerTick;
			if (now)
			{
				SbPreview();
			}
			else
			{
				_sbTimer.Start();
			}
		}
	}

	private void SbTimerTick(object? sender, EventArgs e)
	{
		DispatcherTimer? sbTimer = _sbTimer;
		if (sbTimer != null)
		{
			sbTimer.Stop();
		}
		SbPreview();
	}

	private async void SbPreview()
	{
		if (!_sbMode)
		{
			return;
		}
		int gen = ++_sbGen;
		if (_sbItems.Count == 0)
		{
			PreviewImage.Source = null;
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Visible;
			Wpf.Ui.Controls.Button prevBtn = PrevBtn;
			bool isEnabled = (NextBtn.IsEnabled = false);
			prevBtn.IsEnabled = isEnabled;
			SheetLabel.Text = "";
			return;
		}
		int step = ((!_sb.Duplex) ? 1 : 2);
		_sbSel = Math.Clamp(_sbSel, 0, _sbItems.Count - 1);
		if (_sb.Duplex)
		{
			_sbSel -= _sbSel % 2;
		}
		int first = _sbSel;
		List<BorderFit.Item> pages = _sbItems.Skip(first).Take(step).ToList();
		SideBindSettings s = _sb.Clone();
		try
		{
			SKBitmap sKBitmap = await Task.Run(() => SbRender(pages, s, first));
			if (gen != _sbGen || !_sbMode)
			{
				sKBitmap.Dispose();
				return;
			}
			using (sKBitmap)
			{
				BitmapImage bitmapImage = ToBitmapImage(sKBitmap);
				PreviewImage.Source = bitmapImage;
				_previewActualW = bitmapImage.PixelWidth;
				_previewActualH = bitmapImage.PixelHeight;
			}
			_layout = new List<PlacedPage>();
			PreviewHint.Visibility = Visibility.Collapsed;
			ApplyZoom();
			if (_fitOnNextRender)
			{
				_fitOnNextRender = false;
				ZoomToFit();
			}
			int value = (_sbItems.Count + step - 1) / step;
			int value2 = first / step + 1;
			SheetLabel.Text = (_sb.Duplex ? $"Leaf {value2} of {value}  ·  pages {first + 1}{((pages.Count > 1) ? ("–" + (first + 2)) : "")}" : $"Page {value2} of {value}");
			PrevBtn.IsEnabled = first > 0;
			NextBtn.IsEnabled = first + step < _sbItems.Count;
		}
		catch (Exception ex)
		{
			if (gen == _sbGen)
			{
				StatusText.Text = "Side Binding preview: " + ex.Message;
			}
		}
	}

	internal static SKBitmap SbRender(IList<BorderFit.Item> pages, SideBindSettings s, int firstIndex)
	{
		string text = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SunderAI", "sidebind_prev_" + Guid.NewGuid().ToString("N") + ".pdf");
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(text));
		try
		{
			SideBind.Export(pages, s, text, null, firstIndex, preview: true);
			byte[] pdfAsByteArray = File.ReadAllBytes(text);
			List<(SKBitmap, string, string)> list = new List<(SKBitmap, string, string)>();
			for (int i = 0; i < pages.Count; i++)
			{
				SKBitmap item = Conversion.ToImage(pdfAsByteArray, i, null, new PDFtoImage.RenderOptions(110));
				bool flag = s.Duplex && (firstIndex + i) % 2 == 1;
				list.Add((item, SideBind.EdgeOf(s, firstIndex + i), s.Duplex ? ((flag ? "Back" : "Front") + $"  ·  page {firstIndex + i + 1}") : $"Page {firstIndex + i + 1}"));
			}
			float num = 4.3307085f;
			float num2 = 14f * num;
			float num3 = 8f * num;
			float num4 = 7f * num;
			float num5 = (float)list.Sum(((SKBitmap Bmp, string Edge, string Label) t) => t.Bmp.Width) + num2 * (float)(list.Count - 1) + 2f * num3;
			SKBitmap sKBitmap = new SKBitmap(height: (int)Math.Ceiling((float)list.Max(((SKBitmap Bmp, string Edge, string Label) t) => t.Bmp.Height) + 2f * num3 + num4), width: (int)Math.Ceiling(num5));
			using SKCanvas sKCanvas = new SKCanvas(sKBitmap);
			sKCanvas.Clear(new SKColor(238, 241, 245));
			using SKPaint paint = new SKPaint
			{
				Color = new SKColor(0, 0, 0, 40),
				Style = SKPaintStyle.Stroke,
				StrokeWidth = 1f
			};
			SKPaint sKPaint = new SKPaint();
			sKPaint.Color = new SKColor(232, 89, 12);
			sKPaint.Style = SKPaintStyle.Stroke;
			sKPaint.StrokeWidth = Math.Max(1.5f, 0.35f * num);
			sKPaint.IsAntialias = true;
			sKPaint.PathEffect = SKPathEffect.CreateDash(new float[2]
			{
				2.2f * num,
				1.6f * num
			}, 0f);
			using SKPaint paint2 = sKPaint;
			using SKPaint paint3 = new SKPaint
			{
				Color = new SKColor(74, 85, 104),
				IsAntialias = true
			};
			using SKFont font = new SKFont(SKTypeface.FromFamilyName("Segoe UI"), 4.2f * num);
			float num6 = (float)SideBind.Strip(s) * num;
			float num7 = num3;
			foreach (var item5 in list)
			{
				SKBitmap item2 = item5.Item1;
				string item3 = item5.Item2;
				string item4 = item5.Item3;
				float num8 = num3 + num4;
				sKCanvas.DrawBitmap(item2, num7, num8);
				sKCanvas.DrawRect(num7 - 0.5f, num8 - 0.5f, item2.Width + 1, item2.Height + 1, paint);
				if (num6 > 1f)
				{
					switch (item3)
					{
					case "left":
						sKCanvas.DrawLine(num7 + num6, num8, num7 + num6, num8 + (float)item2.Height, paint2);
						break;
					case "right":
						sKCanvas.DrawLine(num7 + (float)item2.Width - num6, num8, num7 + (float)item2.Width - num6, num8 + (float)item2.Height, paint2);
						break;
					case "top":
						sKCanvas.DrawLine(num7, num8 + num6, num7 + (float)item2.Width, num8 + num6, paint2);
						break;
					default:
						sKCanvas.DrawLine(num7, num8 + (float)item2.Height - num6, num7 + (float)item2.Width, num8 + (float)item2.Height - num6, paint2);
						break;
					}
				}
				sKCanvas.DrawText(item4 + "  ·  pins on the " + item3, num7, num3 + num4 - 2.2f * num, SKTextAlign.Left, font, paint3);
				num7 += (float)item2.Width + num2;
				item2.Dispose();
			}
			return sKBitmap;
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	private async void SbExport()
	{
		if (_sbItems.Count == 0)
		{
			StatusText.Text = "Add the book first.";
		}
		else
		{
			if (_sbBusy)
			{
				return;
			}
			SbReadUi();
			AppSettings appSettings = AppSettingsStore.Load();
			string text = appSettings.FilePrefix + System.IO.Path.GetFileNameWithoutExtension(_sbItems[0].Path) + "_sidebind" + appSettings.FileSuffix;
			Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
			{
				Filter = "PDF files (*.pdf)|*.pdf",
				Title = $"Save {_sbItems.Count} bound page(s) as one PDF",
				FileName = text + ".pdf"
			};
			saveFileDialog.Beside(_sbItems[0].Path);
			if (!OutputFile.Pick(this, saveFileDialog))
			{
				return;
			}
			string outPath = saveFileDialog.FileName;
			List<BorderFit.Item> items = _sbItems.ToList();
			SideBindSettings s = _sb.Clone();
			_sbBusy = true;
			SbRecompute();
			Progress<string> busy = new Progress<string>((string t) =>
			{
				StatusText.Text = "Side Binding — " + t;
			});
			JobMeter job = JobMeter.Start("sidebind", "export", null, items.Count);
			try
			{
				await Task.Run(() =>
				{
					job.Describe(FileProps.Of(items[0].Path));
					SideBind.Export(items, s, outPath, busy);
					Watermark.ApplyPdfIfDemo(outPath);
				});
				_sbLastOut = outPath;
				string text2 = $"{(s.Duplex ? "both sides" : "one side")} · {s.Edge} · strip {s.StripMm:0.#} · {s.Fill}{(s.PinMarks ? (" · pins " + s.Pins) : "")}";
				StatusText.Text = $"Side Binding done · {items.Count} page(s) → {outPath}";
				Telemetry.Log("export", "sidebind", $"{items.Count} pages · {text2}");
				job.Finish(ok: true, "", items.Count, SizeMbOf(outPath), text2);
				if (!PromptWindow.Headless)
				{
					try
					{
						Process.Start(new ProcessStartInfo(outPath)
						{
							UseShellExecute = true
						});
						return;
					}
					catch
					{
						return;
					}
				}
			}
			catch (Exception ex)
			{
				StatusText.Text = ((ex is OutOfMemoryException) ? Machine.OutOfMemoryText("making the pages") : OutputFile.Explain(ex, "Side Binding failed: "));
				Telemetry.Error("sidebind", "export: " + ex.Message);
				job.Finish(ok: false, ex.Message);
			}
			finally
			{
				_sbBusy = false;
				SbRecompute();
			}
		}
	}

	private void SbImpose()
	{
		if (_sbLastOut == null || !File.Exists(_sbLastOut))
		{
			StatusText.Text = "Save the bound pages first.";
			return;
		}
		string sbLastOut = _sbLastOut;
		SetMode(LayoutMode.NUp);
		OpenFiles(new string[1] { sbLastOut });
	}

	internal void SbSetForAudit(SideBindSettings s)
	{
		_sb = s.Clone();
		SbLoadUi();
		SbRecompute();
		SbSchedulePreview(now: true);
	}

	private void FitToolbar()
	{
		if (TopBar.ActualWidth <= 0.0)
		{
			return;
		}
		double num = TopBar.ActualWidth - 138.0 - 13.0 - 8.0 - 8.0 - 28.0 - 6.0;
		for (int i = 0; i <= 3; i++)
		{
			ToolbarLevel(i);
			double num2 = Want(ToolbarHeader) + Want(ToolbarActions);
			if (i == 3 || num2 <= num)
			{
				break;
			}
		}
		ToolbarHeader.InvalidateMeasure();
		ToolbarActions.InvalidateMeasure();
	}

	private static double Want(UIElement e)
	{
		//IL_0007: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		Dirty((DependencyObject)(object)e);
		e.Measure(Unbounded);
		Size desiredSize = e.DesiredSize;
		return desiredSize.Width;
		static void Dirty(DependencyObject d)
		{
			if (d is UIElement uIElement)
			{
				uIElement.InvalidateMeasure();
			}
			for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
			{
				Dirty(VisualTreeHelper.GetChild(d, i));
			}
		}
	}

	private void ToolbarLevel(int level)
	{
		GlobalBtn.Content = ((level >= 1) ? "Global ▾" : "Global settings ▾");
		if (OpenBtn.Content is System.Windows.Controls.Panel { Children: { Count: 2 } } panel && panel.Children[0] is FrameworkElement frameworkElement)
		{
			UIElement uIElement = panel.Children[1];
			if (uIElement != null)
			{
				uIElement.Visibility = ((level >= 2) ? Visibility.Collapsed : Visibility.Visible);
				frameworkElement.Margin = ((level >= 2) ? new Thickness(0.0) : new Thickness(0.0, 0.0, 6.0, 0.0));
			}
		}
		BrandText.Visibility = ((level >= 3) ? Visibility.Collapsed : Visibility.Visible);
		Thickness padding = ((level >= 3) ? new Thickness(7.0, 4.0, 7.0, 4.0) : new Thickness(11.0, 4.0, 11.0, 4.0));
		Wpf.Ui.Controls.Button[] array = new Wpf.Ui.Controls.Button[4] { UnitMm, UnitCm, UnitIn, UnitPt };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Padding = padding;
		}
	}

	private static Dictionary<string, string> VdpFonts()
	{
		if (_vdpFontMap != null)
		{
			return _vdpFontMap;
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts");
			if (registryKey != null)
			{
				string[] valueNames = registryKey.GetValueNames();
				foreach (string text in valueNames)
				{
					if (!(registryKey.GetValue(text) is string text2))
					{
						continue;
					}
					string text3 = System.IO.Path.GetExtension(text2).ToLowerInvariant();
					bool flag;
					switch (text3)
					{
					case ".ttf":
					case ".otf":
					case ".ttc":
						flag = true;
						break;
					default:
						flag = false;
						break;
					}
					if (!flag)
					{
						continue;
					}
					string text4 = (System.IO.Path.IsPathRooted(text2) ? text2 : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), text2));
					if (File.Exists(text4))
					{
						string text5 = text.Replace(" (TrueType)", "").Replace(" (OpenType)", "").Trim();
						if (text3 == ".ttc")
						{
							text5 = text5.Split('&')[0].Trim();
						}
						if (text5.Length > 0 && !dictionary.ContainsKey(text5))
						{
							dictionary[text5] = text4;
						}
					}
				}
			}
		}
		catch
		{
		}
		_vdpFontMap = dictionary;
		return dictionary;
	}

	private static (string Token, string Path)? VdpFace(string family, bool bold, bool italic)
	{
		Dictionary<string, string> dictionary = VdpFonts();
		string[] array;
		if (bold)
		{
			array = ((!italic) ? new string[1] { family + " Bold" } : new string[2]
			{
				family + " Bold Italic",
				family + " Bold Oblique"
			});
		}
		else
		{
			array = ((!italic) ? Array.Empty<string>() : new string[2]
			{
				family + " Italic",
				family + " Oblique"
			});
		}
		array = array;
		foreach (string text in array)
		{
			if (dictionary.TryGetValue(text, out var value))
			{
				return (VdpFontToken(text), value);
			}
		}
		if (!dictionary.TryGetValue(family, out var value2))
		{
			return null;
		}
		return (VdpFontToken(family), value2);
	}

	private static string VdpFontToken(string family)
	{
		StringBuilder stringBuilder = new StringBuilder("f_");
		string text = family.ToLowerInvariant();
		foreach (char c in text)
		{
			stringBuilder.Append(char.IsLetterOrDigit(c) ? c : '_');
		}
		return stringBuilder.ToString();
	}

	private double VdpPageWmm()
	{
		if (string.IsNullOrEmpty(_vdpTemplatePath) || !(_vdpTplWmm > 0.0))
		{
			return VdpPageWBox.Value ?? 148.0;
		}
		return _vdpTplWmm;
	}

	private double VdpPageHmm()
	{
		if (string.IsNullOrEmpty(_vdpTemplatePath) || !(_vdpTplHmm > 0.0))
		{
			return VdpPageHBox.Value ?? 105.0;
		}
		return _vdpTplHmm;
	}

	private NumericBox Nbox(double v, double min = -5000.0, double max = 10000.0)
	{
		return new NumericBox
		{
			Value = v,
			Minimum = min,
			Maximum = max,
			SmallChange = 1.0
		};
	}

	private static string VdpKindLabel(string k)
	{
		return k switch
		{
			"number" => "Number", 
			"qr" => "QR code", 
			"barcode" => "Barcode", 
			"image" => "Image", 
			_ => "Text", 
		};
	}

	private static System.Windows.Controls.TextBlock VdpLbl(string text, double top = 6.0)
	{
		return new System.Windows.Controls.TextBlock
		{
			Text = text,
			Foreground = LabelBrush,
			FontSize = 11.0,
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, top, 0.0, 2.0)
		};
	}

	private Grid VdpPosGrid(NumericBox x, NumericBox y, NumericBox w, NumericBox h)
	{
		Grid g = new Grid
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		g.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		g.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(8.0)
		});
		g.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		g.RowDefinitions.Add(new RowDefinition());
		g.RowDefinitions.Add(new RowDefinition());
		Cell(0, 0, "X (mm)", x);
		Cell(2, 0, "Y (mm)", y);
		Cell(0, 1, "Width (mm)", w);
		Cell(2, 1, "Height (mm)", h);
		return g;
		void Cell(int col, int rowIx, string label, NumericBox box)
		{
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(0.0, (rowIx == 1) ? 6 : 0, 0.0, 0.0)
			};
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = label,
				Foreground = LabelBrush,
				FontSize = 11.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
			});
			stackPanel.Children.Add(box);
			Grid.SetColumn(stackPanel, col);
			Grid.SetRow(stackPanel, rowIx);
			g.Children.Add(stackPanel);
		}
	}

	private static (StackPanel Panel, Action<string> Show) VdpSeg((string Label, string Val, string Tip)[] items, Action<string> pick)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		List<(Wpf.Ui.Controls.Button B, string Val)> btns = new List<(Wpf.Ui.Controls.Button, string)>();
		for (int i = 0; i < items.Length; i++)
		{
			(string Label, string Val, string Tip) tuple = items[i];
			string item = tuple.Label;
			string item2 = tuple.Val;
			string item3 = tuple.Tip;
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = item,
				ToolTip = item3,
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
				Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
			};
			string v = item2;
			button.Click += (object _, RoutedEventArgs _) =>
			{
				pick(v);
			};
			btns.Add((button, item2));
			stackPanel.Children.Add(button);
		}
		return (Panel: stackPanel, Show: Show);
		void Show(string cur)
		{
			foreach (var item6 in btns)
			{
				Wpf.Ui.Controls.Button item4 = item6.B;
				string item5 = item6.Val;
				item4.Appearance = ((!(item5 == cur)) ? ControlAppearance.Secondary : ControlAppearance.Primary);
			}
		}
	}

	private static (System.Windows.Controls.ComboBox Box, Action<string> Show) VdpCombo((string Label, string Val)[] items, string initial, Action<string> pick)
	{
		System.Windows.Controls.ComboBox box = new System.Windows.Controls.ComboBox();
		(string, string)[] array = items;
		for (int i = 0; i < array.Length; i++)
		{
			string item = array[i].Item1;
			box.Items.Add(item);
		}
		bool quiet = false;
		Show(initial);
		box.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (!quiet && box.SelectedIndex >= 0)
			{
				pick(items[box.SelectedIndex].Val);
			}
		};
		return (Box: box, Show: Show);
		void Show(string v)
		{
			quiet = true;
			int num = Array.FindIndex(items, ((string Label, string Val) it) => it.Val == v);
			box.SelectedIndex = ((num >= 0) ? num : 0);
			quiet = false;
		}
	}

	private static FrameworkElement VdpPlaceIcon(string which)
	{
		Canvas c = new Canvas
		{
			Width = 16.0,
			Height = 16.0,
			IsHitTestVisible = false
		};
		SolidColorBrush ink = new SolidColorBrush(System.Windows.Media.Color.FromRgb(58, 58, 60));
		switch (which)
		{
		case "l":
			Line(1.5, 1.0, 1.5, 15.0);
			Box(4.0, 5.0, 10.0, 6.0);
			break;
		case "c":
			Box(2.0, 5.0, 12.0, 6.0);
			Line(8.0, 1.0, 8.0, 15.0);
			break;
		case "r":
			Line(14.5, 1.0, 14.5, 15.0);
			Box(2.0, 5.0, 10.0, 6.0);
			break;
		case "t":
			Line(1.0, 1.5, 15.0, 1.5);
			Box(5.0, 4.0, 6.0, 10.0);
			break;
		case "m":
			Box(5.0, 2.0, 6.0, 12.0);
			Line(1.0, 8.0, 15.0, 8.0);
			break;
		default:
			Line(1.0, 14.5, 15.0, 14.5);
			Box(5.0, 2.0, 6.0, 10.0);
			break;
		}
		return c;
		void Box(double x, double y, double w, double h)
		{
			System.Windows.Shapes.Rectangle element = new System.Windows.Shapes.Rectangle
			{
				Width = w,
				Height = h,
				Fill = ink,
				RadiusX = 1.0,
				RadiusY = 1.0
			};
			Canvas.SetLeft(element, x);
			Canvas.SetTop(element, y);
			c.Children.Add(element);
		}
		void Line(double x1, double y1, double x2, double y2)
		{
			c.Children.Add(new Line
			{
				X1 = x1,
				Y1 = y1,
				X2 = x2,
				Y2 = y2,
				Stroke = VdpAccent,
				StrokeThickness = 1.6,
				SnapsToDevicePixels = true
			});
		}
	}

	private static bool VdpColorOk(string? text)
	{
		string text2 = (text ?? "").Trim();
		if (text2.Length == 0)
		{
			return true;
		}
		if (Regex.IsMatch(text2, "^#?([0-9a-fA-F]{6}|[0-9a-fA-F]{3})$"))
		{
			return true;
		}
		string[] array = text2.Split(',');
		if (array.Length == 4)
		{
			return array.All((string p) => double.TryParse(p.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var result) && result >= 0.0 && result <= 100.0);
		}
		return false;
	}

	private VdpRow VdpAddField(string kind)
	{
		(int, int, int, int, string) tuple = kind switch
		{
			"qr" => (110, 60, 28, 28, "https://sunder.in/{number}"), 
			"barcode" => (10, 78, 80, 18, "{num}"), 
			"image" => (10, 40, 30, 38, VdpDefaultPhotoName()), 
			"number" => (104, 12, 40, 14, "No. {n}"), 
			_ => (10, 12, 90, 12, "Sunder {n}"), 
		};
		(double, double, double, double, string) tuple2 = (tuple.Item1, tuple.Item2, tuple.Item3, tuple.Item4, tuple.Item5);
		double num = VdpPageWmm();
		double num2 = VdpPageHmm();
		tuple2.Item1 = Math.Round(Math.Max(0.0, Math.Min(tuple2.Item1, num - tuple2.Item3 - 2.0)), 1);
		tuple2.Item2 = Math.Round(Math.Max(0.0, Math.Min(tuple2.Item2, num2 - tuple2.Item4 - 2.0)), 1);
		NumericBox x = Nbox(tuple2.Item1);
		NumericBox y = Nbox(tuple2.Item2);
		NumericBox w = Nbox(tuple2.Item3, 1.0);
		NumericBox h = Nbox(tuple2.Item4, 1.0);
		NumericBox numericBox = x;
		NumericBox numericBox2 = y;
		NumericBox numericBox3 = w;
		double num3 = (h.SmallChange = 0.5);
		double num5 = (numericBox3.SmallChange = num3);
		double smallChange = (numericBox2.SmallChange = num5);
		numericBox.SmallChange = smallChange;
		System.Windows.Controls.TextBox content = new System.Windows.Controls.TextBox
		{
			Text = tuple2.Item5
		};
		if (kind == "qr")
		{
			content.AcceptsReturn = true;
			content.TextWrapping = TextWrapping.Wrap;
			content.MaxHeight = 110.0;
			content.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
		}
		VdpRow row = new VdpRow
		{
			Kind = kind,
			X = x,
			Y = y,
			W = w,
			H = h,
			Content = content
		};
		row.FitVal = ((kind == "image") ? "contain" : "shrink");
		StackPanel stackPanel = new StackPanel();
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = VdpKindLabel(kind),
			FontWeight = FontWeights.Medium,
			VerticalAlignment = VerticalAlignment.Center
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "⧉",
			ToolTip = "Duplicate this field (Ctrl+D)",
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(8.0, 2.0, 8.0, 2.0),
			Margin = new Thickness(0.0, 0.0, 4.0, 0.0)
		};
		Wpf.Ui.Controls.Button button2 = new Wpf.Ui.Controls.Button
		{
			Content = "✕",
			ToolTip = "Remove this field (Delete)",
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(8.0, 2.0, 8.0, 2.0)
		};
		Grid.SetColumn(element, 0);
		Grid.SetColumn(button, 1);
		Grid.SetColumn(button2, 2);
		grid.Children.Add(element);
		grid.Children.Add(button);
		grid.Children.Add(button2);
		button.Click += (object _, RoutedEventArgs _) =>
		{
			VdpDuplicateRow(row);
		};
		stackPanel.Children.Add(grid);
		UIElementCollection children = stackPanel.Children;
		System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock();
		System.Windows.Controls.TextBlock textBlock2 = textBlock;
		bool flag = ((kind == "qr" || kind == "barcode") ? true : false);
		System.Windows.Controls.TextBlock textBlock3 = textBlock2;
		string text;
		if (flag)
		{
			text = "Data";
		}
		else
		{
			text = ((kind == "image") ? "Photo — a file name from the data, or a full path" : "Text");
		}
		textBlock3.Text = text;
		textBlock.Foreground = LabelBrush;
		textBlock.TextWrapping = TextWrapping.Wrap;
		textBlock.Margin = new Thickness(0.0, 6.0, 0.0, 3.0);
		children.Add(textBlock);
		stackPanel.Children.Add(content);
		StackPanel stackPanel2 = new StackPanel();
		row.Body = stackPanel2;
		stackPanel.Children.Add(stackPanel2);
		stackPanel2.Children.Add(VdpPosGrid(x, y, w, h));
		stackPanel2.Children.Add(VdpLbl("Box on the page", 8.0));
		StackPanel place = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal
		};
		(string, string)[] array = new (string, string)[6]
		{
			("l", "Box to the left edge of the page"),
			("c", "Centre the box across the page"),
			("r", "Box to the right edge of the page"),
			("t", "Box to the top edge of the page"),
			("m", "Centre the box up-and-down on the page"),
			("b", "Box to the bottom edge of the page")
		};
		for (int num8 = 0; num8 < array.Length; num8++)
		{
			(string, string) tuple3 = array[num8];
			string item = tuple3.Item1;
			string item2 = tuple3.Item2;
			Wpf.Ui.Controls.Button button3 = new Wpf.Ui.Controls.Button
			{
				Content = VdpPlaceIcon(item),
				ToolTip = item2,
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(7.0, 5.0, 7.0, 5.0),
				Margin = new Thickness(0.0, 0.0, (item == "r") ? 10 : 4, 0.0)
			};
			string pid = item;
			button3.Click += (object _, RoutedEventArgs _) =>
			{
				VdpPlace(row, pid);
			};
			place.Children.Add(button3);
		}
		stackPanel2.Children.Add(place);
		System.Windows.Controls.CheckBox lockBox = new System.Windows.Controls.CheckBox
		{
			Content = "Lock position",
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0),
			ToolTip = "A locked field cannot be dragged, nudged or resized by accident."
		};
		row.SetLocked = ApplyLock;
		lockBox.Checked += (object _, RoutedEventArgs _) =>
		{
			ApplyLock(on: true);
		};
		lockBox.Unchecked += (object _, RoutedEventArgs _) =>
		{
			ApplyLock(on: false);
		};
		stackPanel2.Children.Add(lockBox);
		Action<string> showH;
		Action<string> showV;
		if (row.IsText)
		{
			NumericBox numericBox4 = Nbox((kind == "number") ? 16 : 12, 4.0, 400.0);
			System.Windows.Controls.TextBox color = new System.Windows.Controls.TextBox
			{
				Text = "#000000"
			};
			System.Windows.Controls.CheckBox checkBox = new System.Windows.Controls.CheckBox
			{
				Content = "Bold",
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			row.Size = numericBox4;
			row.Color = color;
			row.Bold = checkBox;
			System.Windows.Controls.ComboBox comboBox = new System.Windows.Controls.ComboBox
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
			};
			comboBox.Items.Add("(Default font)");
			foreach (string item8 in VdpFonts().Keys.OrderBy((string k) => k))
			{
				comboBox.Items.Add(item8);
			}
			comboBox.SelectedIndex = 0;
			row.Font = comboBox;
			stackPanel2.Children.Add(VdpLbl("Font (for ₹ / Hindi pick Nirmala UI)", 8.0));
			stackPanel2.Children.Add(comboBox);
			Grid grid2 = new Grid
			{
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(8.0)
			});
			grid2.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			StackPanel stackPanel3 = new StackPanel();
			stackPanel3.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Size (pt)",
				Foreground = LabelBrush,
				FontSize = 11.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0)
			});
			stackPanel3.Children.Add(numericBox4);
			StackPanel stackPanel4 = new StackPanel();
			stackPanel4.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "Colour",
				Foreground = LabelBrush,
				FontSize = 11.0,
				Margin = new Thickness(0.0, 0.0, 0.0, 2.0),
				ToolTip = "#RRGGBB, or C,M,Y,K in percent — e.g. 0,100,100,0 prints as real CMYK red. Black and greys always print as K only."
			});
			stackPanel4.Children.Add(color);
			Grid.SetColumn(stackPanel3, 0);
			Grid.SetColumn(stackPanel4, 2);
			grid2.Children.Add(stackPanel3);
			grid2.Children.Add(stackPanel4);
			stackPanel2.Children.Add(grid2);
			StackPanel stackPanel5 = new StackPanel
			{
				Orientation = System.Windows.Controls.Orientation.Horizontal,
				Margin = new Thickness(0.0, 5.0, 0.0, 0.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Right
			};
			(string, string, System.Windows.Media.Color)[] array2 = new (string, string, System.Windows.Media.Color)[5]
			{
				("Black — K only", "#000000", System.Windows.Media.Color.FromRgb(0, 0, 0)),
				("Red — C0 M100 Y100 K0", "0,100,100,0", System.Windows.Media.Color.FromRgb(227, 27, 35)),
				("Blue — C100 M75 Y0 K0", "100,75,0,0", System.Windows.Media.Color.FromRgb(0, 74, 159)),
				("Green — C85 M10 Y100 K0", "85,10,100,0", System.Windows.Media.Color.FromRgb(31, 157, 58)),
				("White (on a dark design)", "#FFFFFF", System.Windows.Media.Color.FromRgb(byte.MaxValue, byte.MaxValue, byte.MaxValue))
			};
			for (int num8 = 0; num8 < array2.Length; num8++)
			{
				(string, string, System.Windows.Media.Color) tuple4 = array2[num8];
				string item3 = tuple4.Item1;
				string item4 = tuple4.Item2;
				System.Windows.Media.Color item5 = tuple4.Item3;
				Border border = new Border
				{
					Width = 16.0,
					Height = 16.0,
					CornerRadius = new CornerRadius(8.0),
					Margin = new Thickness(5.0, 0.0, 0.0, 0.0),
					Background = new SolidColorBrush(item5),
					BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(64, 0, 0, 0)),
					BorderThickness = new Thickness(1.0),
					Cursor = System.Windows.Input.Cursors.Hand,
					ToolTip = item3
				};
				string sv = item4;
				border.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
				{
					color.Text = sv;
				};
				stackPanel5.Children.Add(border);
			}
			stackPanel2.Children.Add(stackPanel5);
			stackPanel2.Children.Add(VdpLbl("Text in the box", 8.0));
			StackPanel element2;
			(element2, showH) = VdpSeg(new (string, string, string)[3]
			{
				("Left", "left", "Every record starts at the left edge of the box"),
				("Centre", "center", "Every record is centred in the box — names on a certificate"),
				("Right", "right", "Every record ends at the right edge of the box — amounts, numbers")
			}, (string v) =>
			{
				row.SetAlign?.Invoke(v);
			});
			StackPanel element3;
			(element3, showV) = VdpSeg(new (string, string, string)[3]
			{
				("Top", "top", "The text sits at the top of the box"),
				("Middle", "middle", "The capital letters sit in the middle of the box — a number centred in a printed frame"),
				("Bottom", "bottom", "The text sits at the bottom of the box — on a printed line")
			}, (string v) =>
			{
				row.SetVAlign?.Invoke(v);
			});
			stackPanel2.Children.Add(element2);
			stackPanel2.Children.Add(element3);
			row.SetAlign = ApplyAlign;
			row.SetVAlign = ApplyVAlign;
			showH("left");
			showV("middle");
			stackPanel2.Children.Add(VdpLbl("When a record is too long for the box"));
			System.Windows.Controls.ComboBox element4;
			Action<string> showFit;
			(element4, showFit) = VdpCombo(new (string, string)[3]
			{
				("Shrink it to fit — one line", "shrink"),
				("Wrap onto more lines", "wrap"),
				("Keep the size (it may run over)", "none")
			}, "shrink", (string v) =>
			{
				row.SetFit?.Invoke(v);
			});
			stackPanel2.Children.Add(element4);
			row.SetFit = (string v) =>
			{
				VdpRow vdpRow = row;
				bool flag2 = ((v == "wrap" || v == "none") ? true : false);
				vdpRow.FitVal = (flag2 ? v : "shrink");
				showFit(row.FitVal);
				if (row.FitVal == "wrap")
				{
					row.ManualSize = true;
				}
				VdpDrawOverlay();
				VdpSchedulePreview();
			};
			stackPanel2.Children.Add(VdpLbl("Direction"));
			System.Windows.Controls.ComboBox element5;
			Action<string> showRot;
			(element5, showRot) = VdpCombo(new (string, string)[4]
			{
				("Normal", "0"),
				("Turned — reads upward (book spine)", "90"),
				("Upside down", "180"),
				("Turned — reads downward", "270")
			}, "0", (string v) =>
			{
				row.SetRotate?.Invoke(int.Parse(v));
			});
			stackPanel2.Children.Add(element5);
			row.SetRotate = (int deg) =>
			{
				bool flag2 = ((deg == 90 || deg == 180 || deg == 270) ? true : false);
				deg = (flag2 ? deg : 0);
				int rotateVal = row.RotateVal;
				flag2 = ((rotateVal == 0 || rotateVal == 180) ? true : false);
				bool flag3 = flag2;
				flag2 = ((deg == 0 || deg == 180) ? true : false);
				bool flag4 = flag2;
				row.RotateVal = deg;
				showRot(deg.ToString());
				if (flag3 != flag4 && row.ManualSize && !_suppress)
				{
					double num9 = row.X.Value.GetValueOrDefault() + row.W.Value.GetValueOrDefault() / 2.0;
					double num10 = row.Y.Value.GetValueOrDefault() + row.H.Value.GetValueOrDefault() / 2.0;
					double num11 = row.H.Value ?? 10.0;
					double num12 = row.W.Value ?? 10.0;
					_suppress = true;
					row.W.Value = num11;
					row.H.Value = num12;
					row.X.Value = Math.Round(num9 - num11 / 2.0, 2);
					row.Y.Value = Math.Round(num10 - num12 / 2.0, 2);
					_suppress = false;
				}
				if (!_suppress)
				{
					VdpAutoSize(row);
				}
				VdpDrawOverlay();
				VdpSchedulePreview();
			};
			System.Windows.Controls.CheckBox checkBox2 = new System.Windows.Controls.CheckBox
			{
				Content = "Italic",
				Margin = new Thickness(12.0, 4.0, 0.0, 0.0)
			};
			System.Windows.Controls.CheckBox checkBox3 = new System.Windows.Controls.CheckBox
			{
				Content = "Underline",
				Margin = new Thickness(12.0, 4.0, 0.0, 0.0)
			};
			row.Italic = checkBox2;
			row.Underline = checkBox3;
			WrapPanel wrapPanel = new WrapPanel
			{
				Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
			};
			wrapPanel.Children.Add(checkBox);
			wrapPanel.Children.Add(checkBox2);
			wrapPanel.Children.Add(checkBox3);
			stackPanel2.Children.Add(wrapPanel);
			numericBox4.ValueChanged += (object? _, EventArgs _) =>
			{
				Rehug();
				VdpSchedulePreview();
			};
			color.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				color.Foreground = (VdpColorOk(color.Text) ? System.Windows.Media.Brushes.Black : new SolidColorBrush(System.Windows.Media.Color.FromRgb(192, 30, 30)));
				VdpSchedulePreview();
			};
			checkBox.Checked += (object _, RoutedEventArgs _) =>
			{
				Rehug();
				VdpSchedulePreview();
			};
			checkBox.Unchecked += (object _, RoutedEventArgs _) =>
			{
				Rehug();
				VdpSchedulePreview();
			};
			checkBox2.Checked += (object _, RoutedEventArgs _) =>
			{
				Rehug();
				VdpSchedulePreview();
			};
			checkBox2.Unchecked += (object _, RoutedEventArgs _) =>
			{
				Rehug();
				VdpSchedulePreview();
			};
			checkBox3.Checked += (object _, RoutedEventArgs _) =>
			{
				VdpSchedulePreview();
			};
			checkBox3.Unchecked += (object _, RoutedEventArgs _) =>
			{
				VdpSchedulePreview();
			};
			comboBox.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				Rehug();
				VdpSchedulePreview();
			};
			content.TextChanged += (object _, TextChangedEventArgs _) =>
			{
				Rehug();
			};
		}
		if (kind == "qr")
		{
			stackPanel2.Children.Add(VdpLbl("Make a QR for…", 8.0));
			(string Label, string Data)[] presets = new (string, string)[6]
			{
				("(keep what is typed above)", ""),
				("A web link", "https://example.com/{n}"),
				("WhatsApp chat", "https://wa.me/91{Mobile}?text=Hello"),
				("UPI payment", "upi://pay?pa=yourname@upi&pn=Your%20Shop&am={Amount}&cu=INR"),
				("Contact card (vCard)", "BEGIN:VCARD\nVERSION:3.0\nFN:{Name}\nTEL:{Mobile}\nEND:VCARD"),
				("Phone call", "tel:+91{Mobile}")
			};
			System.Windows.Controls.ComboBox preBox = new System.Windows.Controls.ComboBox
			{
				ToolTip = "Fills the Data box with a ready pattern — then put your own column names inside the { }."
			};
			(string, string)[] array3 = presets;
			for (int num8 = 0; num8 < array3.Length; num8++)
			{
				string item6 = array3[num8].Item1;
				preBox.Items.Add(item6);
			}
			preBox.SelectedIndex = 0;
			preBox.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				if (preBox.SelectedIndex > 0)
				{
					content.Text = presets[preBox.SelectedIndex].Data;
					preBox.SelectedIndex = 0;
				}
			};
			stackPanel2.Children.Add(preBox);
			stackPanel2.Children.Add(VdpLbl("Strength"));
			System.Windows.Controls.ComboBox element6;
			Action<string> showLvl;
			(element6, showLvl) = VdpCombo(new (string, string)[4]
			{
				("Standard", "M"),
				("Light — the biggest squares, easiest to print small", "L"),
				("Strong — still scans when scuffed", "Q"),
				("Strongest — survives a logo on top", "H")
			}, "M", (string v) =>
			{
				row.SetLevel?.Invoke(v);
			});
			stackPanel2.Children.Add(element6);
			row.SetLevel = (string v) =>
			{
				VdpRow vdpRow = row;
				bool flag2;
				switch (v)
				{
				case "L":
				case "Q":
				case "H":
					flag2 = true;
					break;
				default:
					flag2 = false;
					break;
				}
				vdpRow.LevelVal = (flag2 ? v : "M");
				showLvl(row.LevelVal);
				VdpSchedulePreview();
			};
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "A QR always prints square, centred in its box, in K-only black.",
				Foreground = LabelBrush,
				FontSize = 10.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
		}
		if (kind == "barcode")
		{
			System.Windows.Controls.TextBox sym = new System.Windows.Controls.TextBox
			{
				Text = "code128",
				Visibility = Visibility.Collapsed
			};
			row.Symbology = sym;
			System.Windows.Controls.ComboBox pick = new System.Windows.Controls.ComboBox
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 0.0)
			};
			(string Label, string Code)[] kinds = new (string, string)[8]
			{
				("Code 128 — any text or number (most common)", "code128"),
				("EAN-13 — retail products, 12–13 digits", "ean13"),
				("EAN-8 — small packs, 7–8 digits", "ean8"),
				("UPC-A — retail, 11–12 digits", "upca"),
				("Code 39 — letters and digits, industrial", "code39"),
				("Code 93", "code93"),
				("ITF (Interleaved 2 of 5) — cartons, even digit count", "i2of5"),
				("ISBN — books", "isbn")
			};
			(string, string)[] array4 = kinds;
			for (int num8 = 0; num8 < array4.Length; num8++)
			{
				string item7 = array4[num8].Item1;
				pick.Items.Add(item7);
			}
			pick.SelectedIndex = 0;
			pick.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				if (pick.SelectedIndex >= 0)
				{
					sym.Text = kinds[pick.SelectedIndex].Code;
					VdpSchedulePreview();
				}
			};
			row.SetSymbology = (string code) =>
			{
				int num9 = Array.FindIndex(kinds, ((string Label, string Code) k) => k.Code == code);
				pick.SelectedIndex = ((num9 >= 0) ? num9 : 0);
			};
			stackPanel2.Children.Add(VdpLbl("Barcode type", 8.0));
			stackPanel2.Children.Add(pick);
			stackPanel2.Children.Add(sym);
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "EAN / UPC need the exact digit count — Code 128 takes anything, including {n} or a column.",
				Foreground = LabelBrush,
				FontSize = 10.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
		}
		if (kind == "image")
		{
			stackPanel2.Children.Add(VdpLbl("Photo folder", 8.0));
			DockPanel dockPanel = new DockPanel();
			Wpf.Ui.Controls.Button button4 = new Wpf.Ui.Controls.Button
			{
				Content = "Choose…",
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(10.0, 3.0, 10.0, 3.0),
				Margin = new Thickness(0.0, 0.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Top
			};
			DockPanel.SetDock(button4, Dock.Left);
			System.Windows.Controls.TextBlock textBlock4 = new System.Windows.Controls.TextBlock
			{
				Foreground = LabelBrush,
				FontSize = 11.0,
				TextWrapping = TextWrapping.Wrap,
				VerticalAlignment = VerticalAlignment.Center
			};
			row.PhotoDirLabel = textBlock4;
			button4.Click += (object _, RoutedEventArgs _) =>
			{
				VdpPickPhotoDir();
			};
			dockPanel.Children.Add(button4);
			dockPanel.Children.Add(textBlock4);
			stackPanel2.Children.Add(dockPanel);
			stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = "{Roll No} finds 1042.jpg, 1042.png… in that folder — spelling loose. Photos are turned upright, fitted and lightened to 300 dpi, so the PDF stays small.",
				Foreground = LabelBrush,
				FontSize = 10.5,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
			stackPanel2.Children.Add(VdpLbl("Photo in the box"));
			System.Windows.Controls.ComboBox element7;
			Action<string> showFit2;
			(element7, showFit2) = VdpCombo(new (string, string)[3]
			{
				("Fit inside — the whole photo", "contain"),
				("Fill the box — crop the edges", "cover"),
				("Stretch to the box", "stretch")
			}, "contain", (string v) =>
			{
				row.SetFit?.Invoke(v);
			});
			stackPanel2.Children.Add(element7);
			row.SetFit = (string v) =>
			{
				VdpRow vdpRow = row;
				bool flag2 = ((v == "cover" || v == "stretch") ? true : false);
				vdpRow.FitVal = (flag2 ? v : "contain");
				showFit2(row.FitVal);
				VdpSchedulePreview();
			};
			stackPanel2.Children.Add(VdpLbl("Shape"));
			System.Windows.Controls.ComboBox element8;
			Action<string> showShape;
			(element8, showShape) = VdpCombo(new (string, string)[3]
			{
				("Rectangle", "rect"),
				("Rounded corners", "round"),
				("Circle", "circle")
			}, "rect", (string v) =>
			{
				row.SetShape?.Invoke(v);
			});
			stackPanel2.Children.Add(element8);
			row.SetShape = (string v) =>
			{
				VdpRow vdpRow = row;
				bool flag2 = ((v == "round" || v == "circle") ? true : false);
				vdpRow.ShapeVal = (flag2 ? v : "rect");
				showShape(row.ShapeVal);
				VdpSchedulePreview();
			};
		}
		Border border2 = new Border
		{
			Background = System.Windows.Media.Brushes.White,
			BorderBrush = VdpHairline,
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			Child = stackPanel
		};
		row.Root = border2;
		row.Back = _vdpBack;
		border2.PreviewMouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
		{
			if (_vdpSelRow != row)
			{
				((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
				{
					if (_vdpRows.Contains(row))
					{
						VdpSelect(row);
					}
				}), (DispatcherPriority)4, Array.Empty<object>());
			}
		};
		content.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			if (_vdpSelRow != row && _vdpRows.Contains(row))
			{
				VdpSelect(row);
			}
		};
		x.ValueChanged += (object? _, EventArgs _) =>
		{
			if (!_suppress)
			{
				VdpDrawOverlay();
			}
			VdpSchedulePreview();
		};
		y.ValueChanged += (object? _, EventArgs _) =>
		{
			if (!_suppress)
			{
				VdpDrawOverlay();
			}
			VdpSchedulePreview();
		};
		w.ValueChanged += (object? _, EventArgs _) =>
		{
			if (!_suppress)
			{
				row.ManualSize = true;
				VdpDrawOverlay();
			}
			VdpSchedulePreview();
		};
		h.ValueChanged += (object? _, EventArgs _) =>
		{
			if (!_suppress)
			{
				row.ManualSize = true;
				VdpDrawOverlay();
			}
			VdpSchedulePreview();
		};
		content.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			if (!_suppress)
			{
				VdpDrawOverlay();
			}
			VdpSchedulePreview();
		};
		button2.Click += (object _, RoutedEventArgs _) =>
		{
			VdpRemoveRow(row);
		};
		_vdpRows.Add(row);
		VdpFieldList.Children.Add(border2);
		VdpAutoSize(row, keepAnchor: false);
		VdpRefreshPhotoDirLabels();
		VdpSelect(row);
		VdpSchedulePreview();
		return row;
		void ApplyAlign(string v)
		{
			VdpRow vdpRow = row;
			bool flag2 = ((v == "center" || v == "right") ? true : false);
			vdpRow.AlignVal = (flag2 ? v : "left");
			showH(row.AlignVal);
			VdpDrawOverlay();
			VdpSchedulePreview();
		}
		void ApplyLock(bool on)
		{
			row.Locked = on;
			if (lockBox.IsChecked != on)
			{
				lockBox.IsChecked = on;
			}
			NumericBox numericBox5 = x;
			NumericBox numericBox6 = y;
			NumericBox numericBox7 = w;
			bool flag2 = (h.IsEnabled = !on);
			bool flag4 = (numericBox7.IsEnabled = flag2);
			bool isEnabled = (numericBox6.IsEnabled = flag4);
			numericBox5.IsEnabled = isEnabled;
			place.IsEnabled = !on;
			VdpDrawOverlay();
		}
		void ApplyVAlign(string v)
		{
			VdpRow vdpRow = row;
			bool flag2 = ((v == "top" || v == "bottom") ? true : false);
			vdpRow.VAlignVal = (flag2 ? v : "middle");
			showV(row.VAlignVal);
			VdpDrawOverlay();
			VdpSchedulePreview();
		}
		void Rehug()
		{
			if (!_suppress)
			{
				VdpAutoSize(row);
				VdpDrawOverlay();
			}
		}
	}

	private string VdpDefaultPhotoName()
	{
		string text = ((!_vdpCsv) ? null : _vdpTable?.Headers.FirstOrDefault((string hd) => Regex.IsMatch(hd, "photo|image|picture|pic|file", RegexOptions.IgnoreCase)));
		if (text == null)
		{
			if (!_vdpCsv)
			{
				return "{n}";
			}
			return "{seq}";
		}
		return "{" + text + "}";
	}

	private void VdpRemoveRow(VdpRow row)
	{
		_vdpRows.Remove(row);
		VdpFieldList.Children.Remove(row.Root);
		if (_vdpSelRow == row)
		{
			_vdpSelRow = null;
		}
		VdpDrawOverlay();
		VdpSchedulePreview();
	}

	private void VdpSelect(VdpRow? row, bool reveal = false)
	{
		_vdpSelRow = row;
		foreach (VdpRow vdpRow in _vdpRows)
		{
			bool flag = vdpRow == row;
			vdpRow.Body.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			vdpRow.Root.BorderBrush = (flag ? VdpAccent : VdpHairline);
		}
		if (reveal)
		{
			row?.Root.BringIntoView();
		}
		VdpDrawOverlay();
	}

	private VdpRowState VdpCapture(VdpRow r)
	{
		return new VdpRowState
		{
			Kind = r.Kind,
			Back = r.Back,
			X = r.X.Value.GetValueOrDefault(),
			Y = r.Y.Value.GetValueOrDefault(),
			W = (r.W.Value ?? 10.0),
			H = (r.H.Value ?? 10.0),
			Content = (r.Content.Text ?? ""),
			Size = r.Size?.Value,
			Color = r.Color?.Text,
			Bold = (r.Bold?.IsChecked.GetValueOrDefault() ?? false),
			Italic = (r.Italic?.IsChecked.GetValueOrDefault() ?? false),
			Underline = (r.Underline?.IsChecked.GetValueOrDefault() ?? false),
			Align = r.AlignVal,
			VAlign = r.VAlignVal,
			Fit = r.FitVal,
			Rotate = r.RotateVal,
			Font = r.FontFamily,
			Symbology = r.Symbology?.Text,
			Level = r.LevelVal,
			Shape = r.ShapeVal,
			Locked = r.Locked,
			ManualSize = r.ManualSize
		};
	}

	private void VdpApply(VdpRow r, VdpRowState s)
	{
		bool suppress = _suppress;
		_suppress = true;
		try
		{
			r.Back = s.Back;
			r.Content.Text = s.Content ?? "";
			if (r.Size != null)
			{
				double? size = s.Size;
				if (size.HasValue)
				{
					double valueOrDefault = size.GetValueOrDefault();
					r.Size.Value = valueOrDefault;
				}
			}
			if (r.Color != null && s.Color != null)
			{
				r.Color.Text = s.Color;
			}
			if (r.Bold != null)
			{
				r.Bold.IsChecked = s.Bold;
			}
			if (r.Italic != null)
			{
				r.Italic.IsChecked = s.Italic;
			}
			if (r.Underline != null)
			{
				r.Underline.IsChecked = s.Underline;
			}
			if (r.Font != null)
			{
				int val = ((s.Font != null) ? r.Font.Items.IndexOf(s.Font) : 0);
				r.Font.SelectedIndex = Math.Max(0, val);
			}
			r.SetRotate?.Invoke(s.Rotate);
			r.SetFit?.Invoke(s.Fit ?? "");
			if (s.Symbology != null)
			{
				r.SetSymbology?.Invoke(s.Symbology);
			}
			if (s.Level != null)
			{
				r.SetLevel?.Invoke(s.Level);
			}
			if (s.Shape != null)
			{
				r.SetShape?.Invoke(s.Shape);
			}
			r.SetAlign?.Invoke(s.Align ?? "left");
			r.SetVAlign?.Invoke(s.VAlign ?? "middle");
			r.X.Value = s.X;
			r.Y.Value = s.Y;
			r.W.Value = Math.Max(1.0, s.W);
			r.H.Value = Math.Max(1.0, s.H);
		}
		finally
		{
			_suppress = suppress;
		}
		r.ManualSize = s.ManualSize;
		r.SetLocked?.Invoke(s.Locked);
	}

	private void VdpDuplicateRow(VdpRow src)
	{
		VdpRowState vdpRowState = VdpCapture(src);
		vdpRowState.X += 3.0;
		vdpRowState.Y += 3.0;
		vdpRowState.Locked = false;
		VdpRow vdpRow = VdpAddField(src.Kind);
		VdpApply(vdpRow, vdpRowState);
		SetVdpSide(_vdpBack);
		VdpSelect(vdpRow, reveal: true);
	}

	private VdpJob BuildVdpJob(string output)
	{
		VdpJob vdpJob = new VdpJob
		{
			Output = output,
			Units = "mm"
		};
		if (!string.IsNullOrEmpty(_vdpTemplatePath) && File.Exists(_vdpTemplatePath))
		{
			vdpJob.Template = _vdpTemplatePath;
		}
		else
		{
			vdpJob.Page = new double[2]
			{
				VdpPageWBox.Value ?? 148.0,
				VdpPageHBox.Value ?? 105.0
			};
		}
		if (_vdpCsv)
		{
			vdpJob.Data = new VdpData
			{
				Type = "csv",
				Path = _vdpCsvPath,
				AddSeq = true,
				SeqPad = (int)Math.Round(VdpPadBox.Value.GetValueOrDefault()),
				Repeat = (int)Math.Round(VdpRepeatBox.Value ?? 1.0)
			};
		}
		else
		{
			vdpJob.Data = new VdpData
			{
				Type = "number",
				Start = (int)Math.Round(VdpStartBox.Value ?? 1.0),
				Count = (int)Math.Round(VdpCountBox.Value ?? 1.0),
				Step = (int)Math.Round(VdpStepBox.Value ?? 1.0),
				Pad = (int)Math.Round(VdpPadBox.Value.GetValueOrDefault()),
				Prefix = (string.IsNullOrEmpty(VdpPrefixBox.Text) ? null : VdpPrefixBox.Text),
				Suffix = (string.IsNullOrEmpty(VdpSuffixBox.Text) ? null : VdpSuffixBox.Text),
				Repeat = (int)Math.Round(VdpRepeatBox.Value ?? 1.0)
			};
		}
		int num = (int)Math.Round(VdpFromBox.Value ?? 1.0);
		int num2 = (int)Math.Round(VdpToBox.Value.GetValueOrDefault());
		if (num > 1)
		{
			vdpJob.RecordFrom = num;
		}
		if (num2 > 0)
		{
			vdpJob.RecordTo = num2;
		}
		foreach (VdpRow vdpRow in _vdpRows)
		{
			string fontFamily = vdpRow.FontFamily;
			if (fontFamily == null)
			{
				continue;
			}
			(string, string)? tuple = VdpFace(fontFamily, vdpRow.Bold?.IsChecked.GetValueOrDefault() ?? false, vdpRow.Italic?.IsChecked.GetValueOrDefault() ?? false);
			if (tuple.HasValue)
			{
				(string, string) valueOrDefault = tuple.GetValueOrDefault();
				VdpJob vdpJob2 = vdpJob;
				if (vdpJob2.Fonts == null)
				{
					Dictionary<string, string> dictionary = (vdpJob2.Fonts = new Dictionary<string, string>());
				}
				vdpJob.Fonts[valueOrDefault.Item1] = valueOrDefault.Item2;
			}
		}
		if (!string.IsNullOrEmpty(_vdpPhotoDir) && Directory.Exists(_vdpPhotoDir) && _vdpRows.Any((VdpRow r) => r.Kind == "image"))
		{
			vdpJob.ImageDir = _vdpPhotoDir;
		}
		foreach (VdpRow item in _vdpRows.Where((VdpRow r) => !r.Back))
		{
			vdpJob.Front.Add(item.Build());
		}
		List<VdpField> list = (from r in _vdpRows
			where r.Back
			select r.Build()).ToList();
		if (list.Count > 0)
		{
			vdpJob.Back = list;
			vdpJob.Duplex = true;
		}
		if (_vdpTemplatePages == 2)
		{
			vdpJob.Duplex = true;
		}
		return vdpJob;
	}

	private static string VdpLoose(string s)
	{
		return new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
	}

	private string VdpWidestValue(string key)
	{
		int num = Math.Max(1, VdpDataCount());
		int val = (int)Math.Round(VdpPadBox.Value.GetValueOrDefault());
		string text = key;
		string text2 = "";
		int num2 = key.IndexOf(':');
		if (num2 > 0)
		{
			text = key.Substring(0, num2).Trim();
			text2 = key.Substring(num2 + 1).Trim();
		}
		string text3 = text.ToLowerInvariant();
		if (_vdpCsv && _vdpTable != null)
		{
			string want = VdpLoose(key);
			int num3 = _vdpTable.Headers.FindIndex((string hd) => hd == key);
			if (num3 < 0 && want.Length > 0)
			{
				num3 = _vdpTable.Headers.FindIndex((string hd) => VdpLoose(hd) == want);
			}
			if (num3 >= 0)
			{
				if (_vdpWidest.TryGetValue(_vdpTable.Headers[num3], out string value))
				{
					return value;
				}
				string text4 = "";
				foreach (string[] row in _vdpTable.Rows)
				{
					if (num3 < row.Length && row[num3].Length > text4.Length)
					{
						text4 = row[num3];
					}
				}
				return _vdpWidest[_vdpTable.Headers[num3]] = text4;
			}
		}
		long num4 = (_vdpCsv ? num : ((long)Math.Round(VdpStartBox.Value ?? 1.0) + (Math.Max(1, (int)Math.Round(VdpCountBox.Value ?? 1.0)) - 1) * (long)Math.Round(VdpStepBox.Value ?? 1.0)));
		string text6 = num4.ToString().PadLeft(Math.Max(0, val), '0');
		switch (text3)
		{
		case "n":
			return text6;
		case "num":
			return num4.ToString();
		case "seq":
			return num.ToString();
		case "number":
			return (_vdpCsv ? "" : VdpPrefixBox.Text) + text6 + (_vdpCsv ? "" : VdpSuffixBox.Text);
		case "total":
			return num.ToString();
		case "copy":
			return ((int)Math.Round(VdpRepeatBox.Value ?? 1.0)).ToString();
		case "book":
		case "leaf":
		{
			int num5 = ((int.TryParse(text2, out var result) && result > 0) ? result : 50);
			if (!(text3 == "leaf"))
			{
				return ((num + num5 - 1) / num5).ToString();
			}
			return num5.ToString();
		}
		case "date":
			try
			{
				return new DateTime(2028, 9, 28, 22, 58, 0).ToString((text2.Length > 0) ? text2 : "dd-MM-yyyy", CultureInfo.InvariantCulture);
			}
			catch
			{
				return "28-09-2028";
			}
		default:
			return "{" + key + "}";
		}
	}

	private string VdpWidestText(string template)
	{
		return VdpPlaceholder.Replace(template, (Match m) =>
		{
			if (m.Value == "{{")
			{
				return "{";
			}
			if (m.Value == "}}")
			{
				return "}";
			}
			string text = m.Groups[1].Value.Trim();
			string text2 = "";
			int num = text.IndexOf('|');
			if (num >= 0)
			{
				text2 = text.Substring(num + 1).Trim().ToLowerInvariant();
				text = text.Substring(0, num).Trim();
			}
			string text3 = VdpWidestValue(text);
			return text2 switch
			{
				"upper" => text3.ToUpperInvariant(), 
				"lower" => text3.ToLowerInvariant(), 
				"title" => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text3.ToLowerInvariant()), 
				_ => (text3.Length == 0 && text2.Length > 0) ? text2 : text3, 
			};
		});
	}

	private (double wmm, double hmm) VdpMeasureText(VdpRow r)
	{
		string text = VdpWidestText(string.IsNullOrEmpty(r.Content.Text) ? "Sample" : r.Content.Text);
		if (text.Trim().Length == 0)
		{
			text = "Sample";
		}
		double num = r.Size?.Value ?? 12.0;
		bool flag = text.Any((char ch) => ch > 'ɏ');
		string familyName = r.FontFamily ?? (flag ? "Nirmala UI" : "Arial");
		double num2 = num / 72.0 * 25.4 * 1.3;
		double value;
		int num4;
		try
		{
			System.Windows.Media.FontFamily fontFamily = new System.Windows.Media.FontFamily(familyName);
			System.Windows.Controls.CheckBox? italic = r.Italic;
			System.Windows.FontStyle style = ((italic != null && italic.IsChecked == true) ? FontStyles.Italic : FontStyles.Normal);
			System.Windows.Controls.CheckBox? bold = r.Bold;
			Typeface typeface = new Typeface(fontFamily, style, (bold != null && bold.IsChecked == true) ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
			double num3 = 0.0;
			string[] array = text.Split('\n');
			for (num4 = 0; num4 < array.Length; num4++)
			{
				FormattedText formattedText = new FormattedText(array[num4], CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, typeface, num * 96.0 / 72.0, System.Windows.Media.Brushes.Black, 1.0);
				num3 = Math.Max(num3, formattedText.WidthIncludingTrailingWhitespace);
			}
			value = num3 / 96.0 * 25.4 * 1.05 + 1.5;
			num2 *= (double)Math.Max(1, text.Split('\n').Length);
		}
		catch
		{
			value = 40.0;
		}
		num4 = r.RotateVal;
		bool flag2 = ((num4 == 90 || num4 == 270) ? true : false);
		double val = Math.Max(10.0, (flag2 ? VdpPageHmm() : VdpPageWmm()) - 4.0);
		value = Math.Min(Math.Max(8.0, Math.Round(value, 1)), val);
		num2 = Math.Max(3.0, Math.Round(num2, 1));
		num4 = r.RotateVal;
		if ((num4 != 90 && num4 != 270) || 1 == 0)
		{
			return (wmm: value, hmm: num2);
		}
		return (wmm: num2, hmm: value);
	}

	private static (double Fx, double Fy) VdpAnchorFractions(VdpRow r)
	{
		double num = ((r.AlignVal == "center") ? 0.5 : ((double)((r.AlignVal == "right") ? 1 : 0)));
		double num2;
		if (r.VAlignVal == "top")
		{
			num2 = 0.0;
		}
		else
		{
			num2 = ((r.VAlignVal == "bottom") ? 1.0 : 0.5);
		}
		return r.RotateVal switch
		{
			90 => (Fx: num2, Fy: 1.0 - num), 
			180 => (Fx: 1.0 - num, Fy: 1.0 - num2), 
			270 => (Fx: 1.0 - num2, Fy: num), 
			_ => (Fx: num, Fy: num2), 
		};
	}

	private static (double X, double Y) VdpAnchorPoint(VdpRow r)
	{
		var (num, num2) = VdpAnchorFractions(r);
		return (X: r.X.Value.GetValueOrDefault() + num * r.W.Value.GetValueOrDefault(), Y: r.Y.Value.GetValueOrDefault() + num2 * r.H.Value.GetValueOrDefault());
	}

	private void VdpAutoSize(VdpRow r, bool keepAnchor = true)
	{
		if (!r.ManualSize && r.IsText && !(r.FitVal == "wrap"))
		{
			(double wmm, double hmm) tuple = VdpMeasureText(r);
			double item = tuple.wmm;
			double item2 = tuple.hmm;
			(double X, double Y) tuple2 = VdpAnchorPoint(r);
			double item3 = tuple2.X;
			double item4 = tuple2.Y;
			(double Fx, double Fy) tuple3 = VdpAnchorFractions(r);
			double item5 = tuple3.Fx;
			double item6 = tuple3.Fy;
			bool suppress = _suppress;
			_suppress = true;
			r.W.Value = item;
			r.H.Value = item2;
			if (keepAnchor && !r.Locked)
			{
				r.X.Value = Math.Round(item3 - item5 * item, 2);
				r.Y.Value = Math.Round(item4 - item6 * item2, 2);
			}
			_suppress = suppress;
		}
	}

	private void VdpDataChanged()
	{
		_vdpWidest.Clear();
		if (!_suppress)
		{
			foreach (VdpRow vdpRow in _vdpRows)
			{
				VdpAutoSize(vdpRow);
			}
			VdpDrawOverlay();
		}
		VdpSchedulePreview();
	}

	private void VdpPlace(VdpRow r, string where)
	{
		if (!r.Locked)
		{
			double num = VdpPageWmm();
			double num2 = VdpPageHmm();
			double num3 = r.W.Value ?? 10.0;
			double num4 = r.H.Value ?? 10.0;
			string text = "";
			bool flag = where == "c" && r.IsText;
			if (flag)
			{
				int rotateVal = r.RotateVal;
				bool flag2 = ((rotateVal == 0 || rotateVal == 180) ? true : false);
				flag = flag2;
			}
			if (flag && r.AlignVal != "center")
			{
				r.SetAlign?.Invoke("center");
				text = " — text alignment set to Centre, so every record stays centred";
			}
			flag = where == "m" && r.IsText;
			if (flag)
			{
				int rotateVal = r.RotateVal;
				bool flag2 = ((rotateVal == 90 || rotateVal == 270) ? true : false);
				flag = flag2;
			}
			if (flag && r.AlignVal != "center")
			{
				r.SetAlign?.Invoke("center");
			}
			_suppress = true;
			switch (where)
			{
			case "l":
				r.X.Value = 0.0;
				break;
			case "c":
				r.X.Value = Math.Round((num - num3) / 2.0, 2);
				break;
			case "r":
				r.X.Value = Math.Round(num - num3, 2);
				break;
			case "t":
				r.Y.Value = 0.0;
				break;
			case "m":
				r.Y.Value = Math.Round((num2 - num4) / 2.0, 2);
				break;
			case "b":
				r.Y.Value = Math.Round(num2 - num4, 2);
				break;
			}
			_suppress = false;
			System.Windows.Controls.TextBlock statusText = StatusText;
			statusText.Text = where switch
			{
				"c" => "Centred across the page" + text + ".", 
				"m" => "Centred up-and-down on the page.", 
				"l" => "Box on the left edge of the page.", 
				"r" => "Box on the right edge of the page.", 
				"t" => "Box on the top edge of the page.", 
				_ => "Box on the bottom edge of the page.", 
			};
			VdpDrawOverlay();
			VdpSchedulePreview();
		}
	}

	private double VdpScale()
	{
		double num = Math.Max(1.0, VdpPageWmm() * 72.0 / 25.4);
		if (!(PreviewBox.Width > 0.0))
		{
			return 1.0;
		}
		return PreviewBox.Width / num;
	}

	private double VdpMm2Px(double mm)
	{
		return mm * 72.0 / 25.4 * VdpScale();
	}

	private double VdpPx2Mm(double px)
	{
		return px / VdpScale() * 25.4 / 72.0;
	}

	private void VdpDrawOverlay()
	{
		OverlayCanvas.Children.Clear();
		if (!_vdpMode || PreviewImage.Source == null)
		{
			return;
		}
		foreach (VdpRow item3 in _vdpRows.Where((VdpRow r) => r.Back == _vdpBack))
		{
			double num = VdpMm2Px(item3.X.Value.GetValueOrDefault());
			double num2 = VdpMm2Px(item3.Y.Value.GetValueOrDefault());
			double num3 = Math.Max(6.0, VdpMm2Px(item3.W.Value ?? 10.0));
			double num4 = Math.Max(6.0, VdpMm2Px(item3.H.Value ?? 8.0));
			bool flag = item3 == _vdpSelRow;
			string text = (item3.Content.Text ?? "").Replace('\n', ' ');
			if (text.Length > 20)
			{
				text = text.Substring(0, 20) + "…";
			}
			Border border = new Border
			{
				Width = num3,
				Height = num4,
				Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(flag ? 36 : 18), 242, 107, 29)),
				BorderBrush = (item3.Locked ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(176, 110, 110, 115)) : new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(flag ? byte.MaxValue : 144), 242, 107, 29))),
				BorderThickness = new Thickness(flag ? 1.6 : 1.0),
				CornerRadius = new CornerRadius(2.0),
				Tag = item3,
				Cursor = (item3.Locked ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.SizeAll)
			};
			border.MouseLeftButtonDown += VdpFieldDown;
			Canvas.SetLeft(border, num);
			Canvas.SetTop(border, num2);
			OverlayCanvas.Children.Add(border);
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = VdpKindLabel(item3.Kind) + " · " + text + (item3.Locked ? "  (locked)" : ""),
				FontSize = 10.0,
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(194, 65, 12)),
				Background = new SolidColorBrush(System.Windows.Media.Color.FromArgb(200, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				Padding = new Thickness(3.0, 1.0, 3.0, 1.0),
				IsHitTestVisible = false
			};
			Canvas.SetLeft(element, num);
			Canvas.SetTop(element, Math.Max(0.0, num2 - 17.0));
			OverlayCanvas.Children.Add(element);
			if (!flag)
			{
				continue;
			}
			if (item3.IsText)
			{
				(double Fx, double Fy) tuple = VdpAnchorFractions(item3);
				double item = tuple.Fx;
				double item2 = tuple.Fy;
				Ellipse element2 = new Ellipse
				{
					Width = 7.0,
					Height = 7.0,
					Fill = VdpGuideBrush,
					Stroke = System.Windows.Media.Brushes.White,
					StrokeThickness = 1.2,
					IsHitTestVisible = false,
					ToolTip = "Every record holds on to this point of the box"
				};
				Canvas.SetLeft(element2, num + item * num3 - 3.5);
				Canvas.SetTop(element2, num2 + item2 * num4 - 3.5);
				OverlayCanvas.Children.Add(element2);
			}
			if (item3.Locked)
			{
				continue;
			}
			bool flag2 = item3.Kind == "qr";
			(string, double, double, System.Windows.Input.Cursor)[] array = new (string, double, double, System.Windows.Input.Cursor)[8]
			{
				("nw", 0.0, 0.0, System.Windows.Input.Cursors.SizeNWSE),
				("n", 0.5, 0.0, System.Windows.Input.Cursors.SizeNS),
				("ne", 1.0, 0.0, System.Windows.Input.Cursors.SizeNESW),
				("e", 1.0, 0.5, System.Windows.Input.Cursors.SizeWE),
				("se", 1.0, 1.0, System.Windows.Input.Cursors.SizeNWSE),
				("s", 0.5, 1.0, System.Windows.Input.Cursors.SizeNS),
				("sw", 0.0, 1.0, System.Windows.Input.Cursors.SizeNESW),
				("w", 0.0, 0.5, System.Windows.Input.Cursors.SizeWE)
			};
			for (int num5 = 0; num5 < array.Length; num5++)
			{
				var (text2, num6, num7, cursor) = array[num5];
				if (!flag2 || text2.Length != 1)
				{
					bool flag3 = text2.Length == 1;
					if (flag3)
					{
						bool flag4 = ((text2 == "n" || text2 == "s") ? true : false);
						flag3 = (flag4 ? num3 : num4) < 22.0;
					}
					if (!flag3)
					{
						Border border2 = new Border
						{
							Width = 9.0,
							Height = 9.0,
							Background = System.Windows.Media.Brushes.White,
							BorderBrush = VdpAccent,
							BorderThickness = new Thickness(1.5),
							CornerRadius = new CornerRadius(2.0),
							Tag = new VdpGrip
							{
								Row = item3,
								Id = text2
							},
							Cursor = cursor
						};
						border2.MouseLeftButtonDown += VdpGripDown;
						Canvas.SetLeft(border2, num + num6 * num3 - 4.5);
						Canvas.SetTop(border2, num2 + num7 * num4 - 4.5);
						OverlayCanvas.Children.Add(border2);
					}
				}
			}
		}
		double width = PreviewBox.Width;
		double height = PreviewBox.Height;
		double? vdpGuideX = _vdpGuideX;
		if (vdpGuideX.HasValue)
		{
			double valueOrDefault = vdpGuideX.GetValueOrDefault();
			if (width > 0.0)
			{
				OverlayCanvas.Children.Add(new Line
				{
					X1 = VdpMm2Px(valueOrDefault),
					X2 = VdpMm2Px(valueOrDefault),
					Y1 = 0.0,
					Y2 = height,
					Stroke = VdpGuideBrush,
					StrokeThickness = 1.0,
					IsHitTestVisible = false,
					SnapsToDevicePixels = true
				});
			}
		}
		vdpGuideX = _vdpGuideY;
		if (vdpGuideX.HasValue)
		{
			double valueOrDefault2 = vdpGuideX.GetValueOrDefault();
			if (height > 0.0)
			{
				OverlayCanvas.Children.Add(new Line
				{
					Y1 = VdpMm2Px(valueOrDefault2),
					Y2 = VdpMm2Px(valueOrDefault2),
					X1 = 0.0,
					X2 = width,
					Stroke = VdpGuideBrush,
					StrokeThickness = 1.0,
					IsHitTestVisible = false,
					SnapsToDevicePixels = true
				});
			}
		}
		OverlayCanvas.Background = System.Windows.Media.Brushes.Transparent;
		OverlayCanvas.Focusable = true;
		OverlayCanvas.FocusVisualStyle = null;
		OverlayCanvas.MouseLeftButtonDown -= VdpCanvasDown;
		OverlayCanvas.MouseLeftButtonDown += VdpCanvasDown;
		OverlayCanvas.MouseMove -= VdpCanvasMove;
		OverlayCanvas.MouseMove += VdpCanvasMove;
		OverlayCanvas.MouseLeftButtonUp -= VdpCanvasUp;
		OverlayCanvas.MouseLeftButtonUp += VdpCanvasUp;
	}

	private void VdpFieldDown(object sender, MouseButtonEventArgs e)
	{
		//IL_0057: Unknown result type (might be due to invalid IL or missing references)
		if (sender is Border { Tag: VdpRow tag })
		{
			Keyboard.Focus(OverlayCanvas);
			e.Handled = true;
			if (tag.Locked)
			{
				VdpSelect(tag, reveal: true);
				StatusText.Text = "This field is locked — untick “Lock position” on its card to move it.";
			}
			else
			{
				VdpBeginDrag(tag, e.GetPosition(OverlayCanvas));
				VdpSelect(tag, reveal: true);
				OverlayCanvas.CaptureMouse();
			}
		}
	}

	private void VdpBeginDrag(VdpRow r, Point at)
	{
		//IL_0016: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		_vdpSelRow = r;
		_vdpFieldDragging = true;
		_vdpFieldResizing = false;
		_vdpDragStart = at;
		_vdpStartXmm = r.X.Value.GetValueOrDefault();
		_vdpStartYmm = r.Y.Value.GetValueOrDefault();
		_vdpStartWmm = r.W.Value ?? 10.0;
		_vdpStartHmm = r.H.Value ?? 10.0;
	}

	private void VdpBeginResize(VdpRow r, string gripId, Point at)
	{
		//IL_0024: Unknown result type (might be due to invalid IL or missing references)
		//IL_0025: Unknown result type (might be due to invalid IL or missing references)
		_vdpSelRow = r;
		r.ManualSize = true;
		_vdpFieldResizing = true;
		_vdpFieldDragging = false;
		_vdpGripId = gripId;
		_vdpDragStart = at;
		_vdpStartXmm = r.X.Value.GetValueOrDefault();
		_vdpStartYmm = r.Y.Value.GetValueOrDefault();
		_vdpStartWmm = r.W.Value ?? 10.0;
		_vdpStartHmm = r.H.Value ?? 10.0;
	}

	private void VdpEndDrag()
	{
		_vdpFieldDragging = (_vdpFieldResizing = false);
		_vdpGuideX = (_vdpGuideY = null);
	}

	private void VdpGripDown(object sender, MouseButtonEventArgs e)
	{
		//IL_003a: Unknown result type (might be due to invalid IL or missing references)
		if (sender is Border { Tag: VdpGrip tag })
		{
			Keyboard.Focus(OverlayCanvas);
			VdpBeginResize(tag.Row, tag.Id, e.GetPosition(OverlayCanvas));
			OverlayCanvas.CaptureMouse();
			e.Handled = true;
		}
	}

	private List<double> VdpSnapTargets(VdpRow self, bool horizontal)
	{
		double num = (horizontal ? VdpPageWmm() : VdpPageHmm());
		List<double> list = new List<double>
		{
			0.0,
			num / 2.0,
			num
		};
		foreach (VdpRow vdpRow in _vdpRows)
		{
			if (vdpRow != self && vdpRow.Back == _vdpBack)
			{
				double valueOrDefault = (horizontal ? vdpRow.X.Value : vdpRow.Y.Value).GetValueOrDefault();
				double valueOrDefault2 = (horizontal ? vdpRow.W.Value : vdpRow.H.Value).GetValueOrDefault();
				list.Add(valueOrDefault);
				list.Add(valueOrDefault + valueOrDefault2 / 2.0);
				list.Add(valueOrDefault + valueOrDefault2);
			}
		}
		return list;
	}

	private (double Shift, double? Guide) VdpSnap(VdpRow self, bool horizontal, params double[] lines)
	{
		double num = VdpPx2Mm(6.0);
		double num2 = double.MaxValue;
		double item = 0.0;
		double? item2 = null;
		foreach (double item3 in VdpSnapTargets(self, horizontal))
		{
			foreach (double num3 in lines)
			{
				double num4 = Math.Abs(item3 - num3);
				if (num4 < num && num4 < num2)
				{
					num2 = num4;
					item = item3 - num3;
					item2 = item3;
				}
			}
		}
		return (Shift: item, Guide: item2);
	}

	private void VdpCanvasMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Invalid comparison between Unknown and I4
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Unknown result type (might be due to invalid IL or missing references)
		//IL_0038: Invalid comparison between Unknown and I4
		if (_vdpSelRow != null && (_vdpFieldDragging || _vdpFieldResizing))
		{
			VdpDragTo(e.GetPosition(OverlayCanvas), (Keyboard.Modifiers & 2) > 0, (Keyboard.Modifiers & 4) > 0);
		}
	}

	private void VdpDragTo(Point p, bool free, bool straight)
	{
		if (_vdpSelRow == null || (!_vdpFieldDragging && !_vdpFieldResizing))
		{
			return;
		}
		VdpRow vdpSelRow = _vdpSelRow;
		double num = VdpPx2Mm(p.X - _vdpDragStart.X);
		double num2 = VdpPx2Mm(p.Y - _vdpDragStart.Y);
		double num3 = _vdpStartXmm;
		double num4 = _vdpStartYmm;
		double num5 = _vdpStartWmm;
		double num6 = _vdpStartHmm;
		_vdpGuideX = (_vdpGuideY = null);
		if (_vdpFieldDragging)
		{
			if (straight)
			{
				if (Math.Abs(num) >= Math.Abs(num2))
				{
					num2 = 0.0;
				}
				else
				{
					num = 0.0;
				}
			}
			num3 += num;
			num4 += num2;
			if (!free)
			{
				(double Shift, double? Guide) tuple = VdpSnap(vdpSelRow, true, num3, num3 + num5 / 2.0, num3 + num5);
				double item = tuple.Shift;
				double? item2 = tuple.Guide;
				(double Shift, double? Guide) tuple2 = VdpSnap(vdpSelRow, false, num4, num4 + num6 / 2.0, num4 + num6);
				double item3 = tuple2.Shift;
				double? item4 = tuple2.Guide;
				num3 += item;
				num4 += item3;
				_vdpGuideX = item2;
				_vdpGuideY = item4;
			}
		}
		else
		{
			string vdpGripId = _vdpGripId;
			if (vdpSelRow.Kind == "qr")
			{
				double num7 = vdpGripId switch
				{
					"se" => Math.Max(num, num2), 
					"nw" => Math.Max(0.0 - num, 0.0 - num2), 
					"ne" => Math.Max(num, 0.0 - num2), 
					_ => Math.Max(0.0 - num, num2), 
				};
				double num8 = Math.Max(2.0, _vdpStartWmm + num7);
				num5 = (num6 = num8);
				if ((vdpGripId == "nw" || vdpGripId == "sw") ? true : false)
				{
					num3 = _vdpStartXmm + _vdpStartWmm - num8;
				}
				if ((vdpGripId == "nw" || vdpGripId == "ne") ? true : false)
				{
					num4 = _vdpStartYmm + _vdpStartHmm - num8;
				}
			}
			else
			{
				if (vdpGripId.Contains('e'))
				{
					double num9 = _vdpStartXmm + _vdpStartWmm + num;
					if (!free)
					{
						(double Shift, double? Guide) tuple3 = VdpSnap(vdpSelRow, true, num9);
						double item5 = tuple3.Shift;
						double? item6 = tuple3.Guide;
						num9 += item5;
						_vdpGuideX = item6;
					}
					num5 = Math.Max(2.0, num9 - _vdpStartXmm);
				}
				if (vdpGripId.Contains('w'))
				{
					double num10 = _vdpStartXmm + num;
					if (!free)
					{
						(double Shift, double? Guide) tuple4 = VdpSnap(vdpSelRow, true, num10);
						double item7 = tuple4.Shift;
						double? item8 = tuple4.Guide;
						num10 += item7;
						_vdpGuideX = item8;
					}
					num10 = Math.Min(num10, _vdpStartXmm + _vdpStartWmm - 2.0);
					num3 = num10;
					num5 = _vdpStartXmm + _vdpStartWmm - num10;
				}
				if (vdpGripId.Contains('s'))
				{
					double num11 = _vdpStartYmm + _vdpStartHmm + num2;
					if (!free)
					{
						(double Shift, double? Guide) tuple5 = VdpSnap(vdpSelRow, false, num11);
						double item9 = tuple5.Shift;
						double? item10 = tuple5.Guide;
						num11 += item9;
						_vdpGuideY = item10;
					}
					num6 = Math.Max(2.0, num11 - _vdpStartYmm);
				}
				if (vdpGripId.Contains('n'))
				{
					double num12 = _vdpStartYmm + num2;
					if (!free)
					{
						(double Shift, double? Guide) tuple6 = VdpSnap(vdpSelRow, false, num12);
						double item11 = tuple6.Shift;
						double? item12 = tuple6.Guide;
						num12 += item11;
						_vdpGuideY = item12;
					}
					num12 = Math.Min(num12, _vdpStartYmm + _vdpStartHmm - 2.0);
					num4 = num12;
					num6 = _vdpStartYmm + _vdpStartHmm - num12;
				}
			}
		}
		_suppress = true;
		vdpSelRow.X.Value = Math.Round(num3, 2);
		vdpSelRow.Y.Value = Math.Round(num4, 2);
		if (_vdpFieldResizing)
		{
			vdpSelRow.W.Value = Math.Round(num5, 2);
			vdpSelRow.H.Value = Math.Round(num6, 2);
		}
		_suppress = false;
		VdpDrawOverlay();
		System.Windows.Controls.TextBlock statusText = StatusText;
		string text = $"X {vdpSelRow.X.Value:0.##} mm · Y {vdpSelRow.Y.Value:0.##} mm · {vdpSelRow.W.Value:0.##} × {vdpSelRow.H.Value:0.##} mm";
		double? vdpGuideX = _vdpGuideX;
		string text2;
		if (!vdpGuideX.HasValue)
		{
			vdpGuideX = _vdpGuideY;
			if (!vdpGuideX.HasValue)
			{
				text2 = "";
				goto IL_05a3;
			}
		}
		text2 = "  ·  snapped";
		goto IL_05a3;
		IL_05a3:
		statusText.Text = text + text2 + "   (Ctrl = no snapping" + (_vdpFieldDragging ? ", Shift = straight line)" : ")");
	}

	private void VdpCanvasUp(object sender, MouseButtonEventArgs e)
	{
		if (_vdpFieldDragging || _vdpFieldResizing)
		{
			VdpEndDrag();
			OverlayCanvas.ReleaseMouseCapture();
			e.Handled = true;
			VdpDrawOverlay();
			VdpSchedulePreview();
		}
	}

	private void VdpCanvasDown(object sender, MouseButtonEventArgs e)
	{
		if (_vdpMode && e.OriginalSource == OverlayCanvas && _vdpSelRow != null)
		{
			_vdpSelRow = null;
			VdpDrawOverlay();
		}
	}

	private bool VdpKey(System.Windows.Input.KeyEventArgs e)
	{
		//IL_0026: Unknown result type (might be due to invalid IL or missing references)
		//IL_002c: Unknown result type (might be due to invalid IL or missing references)
		//IL_002e: Invalid comparison between Unknown and I4
		//IL_0031: Unknown result type (might be due to invalid IL or missing references)
		//IL_0037: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Invalid comparison between Unknown and I4
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0070: Unknown result type (might be due to invalid IL or missing references)
		//IL_0072: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Invalid comparison between Unknown and I4
		//IL_009a: Unknown result type (might be due to invalid IL or missing references)
		//IL_009e: Invalid comparison between Unknown and I4
		//IL_0078: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Invalid comparison between Unknown and I4
		//IL_00a0: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a4: Invalid comparison between Unknown and I4
		//IL_007e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0082: Unknown result type (might be due to invalid IL or missing references)
		//IL_0098: Expected I4, but got Unknown
		if (!_vdpMode || _vdpSelRow == null || Keyboard.FocusedElement != OverlayCanvas)
		{
			return false;
		}
		VdpRow vdpSelRow = _vdpSelRow;
		bool flag = (Keyboard.Modifiers & 2) > 0;
		bool flag2 = (Keyboard.Modifiers & 4) > 0;
		double num = (flag ? 0.1 : ((double)((!flag2) ? 1 : 10)));
		double mx = 0.0;
		double my = 0.0;
		Key key = e.Key;
		if ((int)key <= 26)
		{
			if ((int)key == 13)
			{
				VdpSelect(null);
				return true;
			}
			switch (key - 23)
			{
			case 0:
				mx = 0.0 - num;
				goto IL_00ef;
			case 2:
				mx = num;
				goto IL_00ef;
			case 1:
				my = 0.0 - num;
				goto IL_00ef;
			case 3:
				{
					my = num;
					goto IL_00ef;
				}
				IL_00ef:
				VdpNudge(vdpSelRow, mx, my);
				return true;
			}
		}
		else
		{
			if ((int)key == 32)
			{
				VdpRemoveRow(vdpSelRow);
				StatusText.Text = "Field removed.";
				return true;
			}
			if ((int)key == 47 && flag)
			{
				VdpDuplicateRow(vdpSelRow);
				return true;
			}
		}
		return false;
	}

	private void VdpNudge(VdpRow r, double mx, double my)
	{
		if (r.Locked)
		{
			StatusText.Text = "This field is locked.";
			return;
		}
		_suppress = true;
		r.X.Value = Math.Round(r.X.Value.GetValueOrDefault() + mx, 2);
		r.Y.Value = Math.Round(r.Y.Value.GetValueOrDefault() + my, 2);
		_suppress = false;
		VdpDrawOverlay();
		VdpSchedulePreview();
		StatusText.Text = $"X {r.X.Value:0.##} mm · Y {r.Y.Value:0.##} mm   (arrows 1 mm · Shift 10 mm · Ctrl 0.1 mm)";
	}

	private void SetVdpSide(bool back)
	{
		_vdpBack = back;
		VdpSideFrontBtn.Appearance = (back ? ControlAppearance.Secondary : ControlAppearance.Primary);
		VdpSideBackBtn.Appearance = ((!back) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		foreach (VdpRow vdpRow in _vdpRows)
		{
			vdpRow.Root.Visibility = ((vdpRow.Back != back) ? Visibility.Collapsed : Visibility.Visible);
		}
		if (_vdpSelRow != null && _vdpSelRow.Back != back)
		{
			VdpSelect(null);
		}
		VdpSideHint.Text = (back ? "Back prints only when it has fields (duplex)." : "");
		VdpSchedulePreview();
	}

	private int VdpDataCount()
	{
		if (_vdpCsv)
		{
			return _vdpTable?.Count ?? 0;
		}
		return Math.Max(1, (int)Math.Round(VdpCountBox.Value ?? 1.0));
	}

	private bool VdpShowTemplateOnly()
	{
		if (string.IsNullOrEmpty(_vdpTemplatePath) || !File.Exists(_vdpTemplatePath))
		{
			return false;
		}
		try
		{
			int pageIndex = ((_vdpBack && _vdpTemplatePages == 2) ? 1 : 0);
			using SKBitmap bmp = PdfRaster.PageSafe(_vdpTemplatePath, pageIndex, 120.0);
			BitmapImage bitmapImage = ToBitmapImage(bmp);
			PreviewImage.Source = bitmapImage;
			OverlayCanvas.Children.Clear();
			_previewActualW = (double)bitmapImage.PixelWidth * 96.0 / 120.0;
			_previewActualH = (double)bitmapImage.PixelHeight * 96.0 / 120.0;
			_layout = new List<PlacedPage>();
			PreviewHint.Visibility = Visibility.Collapsed;
			SheetLabel.Text = $"{Math.Round(VdpPageWmm())}×{Math.Round(VdpPageHmm())} mm design";
			ApplyZoom();
			if (_fitOnNextRender)
			{
				_fitOnNextRender = false;
				ZoomToFit();
			}
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static void TempPrev(ref string? prev, string next)
	{
		try
		{
			if (prev != null && prev != next)
			{
				File.Delete(prev);
			}
		}
		catch
		{
		}
		prev = next;
	}

	private void VdpSchedulePreview()
	{
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Expected Obj, but got Unknown
		if (!_ready || _suppress || !_vdpMode)
		{
			return;
		}
		if (_vdpTimer == null)
		{
			_vdpTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(350L)
			};
			_vdpTimer.Tick += (object? _, EventArgs _) =>
			{
				_vdpTimer.Stop();
				VdpRenderPreview();
			};
		}
		_vdpTimer.Stop();
		_vdpTimer.Start();
	}

	private static string VdpRecordNote(VdpReport? rep)
	{
		if (rep == null)
		{
			return "";
		}
		List<string> list = new List<string>();
		List<VdpReportRow> shrunkSamples = rep.ShrunkSamples;
		if (shrunkSamples != null && shrunkSamples.Count > 0)
		{
			list.Add($"{shrunkSamples[0].Field} is printed at {shrunkSamples[0].To:0.#} pt instead of {shrunkSamples[0].From:0.#} on this record — its box is too narrow for it");
		}
		List<VdpReportRow> overflowSamples = rep.OverflowSamples;
		if (overflowSamples != null && overflowSamples.Count > 0)
		{
			list.Add(overflowSamples[0].Field + " runs over its box on this record");
		}
		List<VdpReportRow> missingSamples = rep.MissingSamples;
		if (missingSamples != null && missingSamples.Count > 0)
		{
			list.Add("photo not found: " + missingSamples[0].Src);
		}
		List<VdpReportRow> badCodeSamples = rep.BadCodeSamples;
		if (badCodeSamples != null && badCodeSamples.Count > 0)
		{
			list.Add($"{badCodeSamples[0].Field} cannot be made from “{badCodeSamples[0].Value}” — {badCodeSamples[0].Why}");
		}
		if (list.Count != 0)
		{
			return "\n⚠ " + string.Join("\n⚠ ", list) + ".";
		}
		return "";
	}

	private async void VdpRenderPreview()
	{
		if (!_vdpMode || _vdpEngineBusy)
		{
			return;
		}
		int total = VdpDataCount();
		if (_vdpRows.Count == 0 || total <= 0)
		{
			if (VdpShowTemplateOnly())
			{
				ExportBtn.IsEnabled = false;
				System.Windows.Controls.TextBlock vdpReadout = VdpReadout;
				string text;
				if (_vdpRows.Count != 0)
				{
					text = ((_vdpCsv && string.IsNullOrEmpty(_vdpCsvPath)) ? "Choose a CSV file." : "Set how many copies to make.");
				}
				else
				{
					text = ((_vdpCsv && !string.IsNullOrEmpty(_vdpCsvPath)) ? "Design + data loaded. Click a column button (under Data source) to place it on the design." : "Design loaded. Now add the changing fields — press “+ Text”, “+ Number” or “+ Barcode”.");
				}
				vdpReadout.Text = text;
				StatusText.Text = "VDP — design preview";
				return;
			}
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			PreviewHint.Visibility = Visibility.Visible;
			ExportBtn.IsEnabled = false;
			VdpReadout.Text = ((_vdpCsv && string.IsNullOrEmpty(_vdpCsvPath)) ? "Choose a CSV file." : "Add fields to design the record.");
			StatusText.Text = "VDP";
			SheetLabel.Text = "—";
			return;
		}
		int idx = Math.Clamp((int)Math.Round(VdpRecBox.Value ?? 1.0) - 1, 0, total - 1);
		int seq = ++_vdpPreviewSeq;
		string png = TempFiles.In($"sunder_vdp_preview_{seq}.png");
		TempPrev(ref _vdpPrevPng, png);
		VdpJob job = BuildVdpJob(TempFiles.In("sunder_vdp_out.pdf"));
		_vdpPreviewRunning++;
		try
		{
			bool backSide = _vdpBack;
			VdpResult vdpResult = await Task.Run(() =>
			{
				VdpResult result = VdpEngine.Preview(job, idx, png, backSide);
				_ = VdpEngine.ScriptVersion;
				return result;
			});
			if (!_vdpMode)
			{
				return;
			}
			if (seq != _vdpPreviewSeq)
			{
				try
				{
					File.Delete(png);
					return;
				}
				catch
				{
					return;
				}
			}
			if (!vdpResult.Ok || !File.Exists(png))
			{
				StatusText.Text = "VDP preview: " + (vdpResult.Error ?? "no image");
			}
			else
			{
				VdpShowRecord(png, idx, total, vdpResult.Report);
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = "VDP preview error: " + ex.Message;
		}
		finally
		{
			_vdpPreviewRunning--;
		}
	}

	private void VdpShowRecord(string png, int idx, int total, VdpReport? report)
	{
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
		bitmapImage.UriSource = new Uri(png);
		bitmapImage.EndInit();
		PreviewImage.Source = bitmapImage;
		_previewActualW = VdpPageWmm() / 25.4 * 96.0;
		_previewActualH = VdpPageHmm() / 25.4 * 96.0;
		_layout = new List<PlacedPage>();
		PreviewHint.Visibility = Visibility.Collapsed;
		ApplyZoom();
		if (_fitOnNextRender)
		{
			_fitOnNextRender = false;
			ZoomToFit();
		}
		if (_vdpExportCts == null)
		{
			ExportBtn.IsEnabled = true;
		}
		System.Windows.Controls.TextBlock vdpReadout = VdpReadout;
		string[] array = new string[5]
		{
			$"Record {idx + 1} of {total}.",
			_vdpBack ? "  ·  BACK side" : "",
			$"  Ready — press “Export all records” to write all {total} pages.",
			VdpRecordNote(report),
			null
		};
		int scriptVersionKnown = VdpEngine.ScriptVersionKnown;
		array[4] = ((scriptVersionKnown >= 0 && scriptVersionKnown < 33) ? "\n⚠ This PC still has the older print engine: text may print smaller and higher than its box shows, photo folders and “Check all records” do not work. Update it: About → AI Models & Engine → Print engine." : "");
		vdpReadout.Text = string.Concat(array);
		if (!_vdpFieldDragging && !_vdpFieldResizing)
		{
			StatusText.Text = $"VDP  ·  {total} record(s)  ·  {_vdpRows.Count} field(s)";
		}
		SheetLabel.Text = $"Record {idx + 1} / {total}";
		try
		{
			File.Delete(png);
		}
		catch
		{
		}
	}

	internal bool VdpPreviewNow(int idx = 0)
	{
		int num = VdpDataCount();
		if (_vdpRows.Count == 0 || num <= 0)
		{
			return false;
		}
		idx = Math.Clamp(idx, 0, num - 1);
		string text = TempFiles.In($"sunder_vdp_preview_now_{++_vdpPreviewSeq}.png");
		VdpResult vdpResult = VdpEngine.Preview(BuildVdpJob(TempFiles.In("sunder_vdp_out.pdf")), idx, text, _vdpBack);
		if (!vdpResult.Ok || !File.Exists(text))
		{
			StatusText.Text = "VDP preview: " + (vdpResult.Error ?? "no image");
			return false;
		}
		VdpShowRecord(text, idx, num, vdpResult.Report);
		return true;
	}

	private async void EnsureVdpEngine()
	{
		if (!VdpEngine.IsAvailable)
		{
			if (!PromptWindow.Ask(this, "VDP engine", "The VDP engine needs a one-time download (about 33 MB) before VDP can run.\n\nDownload it now?", "Download now", "Not now"))
			{
				StatusText.Text = "VDP engine not installed — download it to use VDP.";
				return;
			}
			(bool, string) tuple = await VdpEngine.EnsureEngineAsync(new Progress<string>((string s) =>
			{
				StatusText.Text = s;
			}));
			VdpEngine.ResetScriptVersion();
			_vdpUpdateAsked = true;
			StatusText.Text = (tuple.Item1 ? "VDP engine ready." : ("VDP engine download failed: " + tuple.Item2));
			if (tuple.Item1 && _vdpMode)
			{
				VdpSchedulePreview();
			}
		}
		else
		{
			if (_vdpUpdateAsked || !IsVisible || !VdpEngine.UsesInstalledEngine)
			{
				return;
			}
			_vdpUpdateAsked = true;
			Task<int> serverTask = VdpEngine.ServerVersionAsync();
			if (await Task.WhenAny(serverTask, Task.Delay(2500)) != serverTask)
			{
				return;
			}
			int result = serverTask.Result;
			if (!_vdpMode || result <= 0 || result <= VdpEngine.InstalledVersion)
			{
				return;
			}
			bool flag = VdpEngine.InstalledVersion < 33;
			if (!PromptWindow.Ask(this, "Print engine update", "A newer print engine is available (about 33 MB)." + (flag ? "\n\nIt is needed for exact placing in VDP: text keeps its size and sits where its box says, turned designs come in the right way up, and the export reports shrunk names and missing photos." : "") + "\n\nUpdate now?", "Update now", "Later"))
			{
				return;
			}
			_vdpEngineBusy = true;
			try
			{
				for (int i = 0; i < 50; i++)
				{
					if (_vdpPreviewRunning <= 0)
					{
						break;
					}
					await Task.Delay(100);
				}
				(bool, string) tuple2 = await VdpEngine.EnsureEngineAsync(new Progress<string>((string s) =>
				{
					StatusText.Text = s;
				}), force: true);
				VdpEngine.ResetScriptVersion();
				StatusText.Text = (tuple2.Item1 ? "Print engine updated." : ("Engine update failed: " + tuple2.Item2));
			}
			finally
			{
				_vdpEngineBusy = false;
			}
			if (_vdpMode)
			{
				VdpSchedulePreview();
			}
		}
	}

	private void VdpPickCsv()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "Excel or CSV (*.xlsx;*.xlsm;*.csv;*.txt)|*.xlsx;*.xlsm;*.csv;*.txt|Excel workbook (*.xlsx)|*.xlsx;*.xlsm|CSV / text (*.csv;*.txt)|*.csv;*.txt|All files|*.*",
			Title = "Choose the data list — Excel or CSV, first row = column names"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			VdpSetCsv(openFileDialog.FileName);
		}
	}

	private void VdpBuildColumnChips()
	{
		VdpColChips.Children.Clear();
		List<string> list = _vdpTable?.Headers ?? new List<string>();
		VdpColChipsLabel.Visibility = ((list.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		int num = 0;
		for (int ci = 0; ci < Math.Min(list.Count, 30); ci++)
		{
			string text = list[ci];
			string text2 = _vdpTable.Rows.Select((string[] r) => (ci >= r.Length) ? "" : r[ci]).FirstOrDefault((string v) => v.Length > 0) ?? "";
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button();
			button.Content = "+ " + text;
			button.Appearance = ControlAppearance.Secondary;
			button.Padding = new Thickness(9.0, 3.0, 9.0, 3.0);
			button.Margin = new Thickness(0.0, 0.0, 4.0, 4.0);
			button.ToolTip = "Adds a text field that prints the '" + text + "' column of every record" + ((text2.Length > 0) ? (" — e.g. \"" + text2 + "\"") : "") + ".";
			Wpf.Ui.Controls.Button button2 = button;
			int slot = num++;
			string colName = text;
			button2.Click += (object _, RoutedEventArgs _) =>
			{
				VdpRow vdpRow = VdpAddField("text");
				vdpRow.Content.Text = "{" + colName + "}";
				vdpRow.Y.Value = Math.Max(0.0, Math.Min(12 + slot * 9, VdpPageHmm() - (vdpRow.H.Value ?? 6.0) - 2.0));
				StatusText.Text = $"'{colName}' placed — its box is as wide as the longest {colName} in the list. Drag it on the design; size, font and alignment are on its card.";
				vdpRow.Root.BringIntoView();
			};
			VdpColChips.Children.Add(button2);
		}
	}

	private void VdpSetCsv(string path)
	{
		DataTable.Table table = DataTable.Load(path);
		if (table.Headers.Count == 0)
		{
			PromptWindow.Info(this, "Data list", "Nothing readable in \"" + System.IO.Path.GetFileName(path) + "\".\n\nThe first row must hold the column names (Name, Class, Roll No…), one record per row below it. Excel .xlsx or CSV both work.");
			return;
		}
		string text = TempFiles.In("sunder_vdp_data_" + Math.Abs(path.GetHashCode()) + ".csv");
		try
		{
			DataTable.WriteCsv(table, text);
		}
		catch (Exception ex)
		{
			PromptWindow.Info(this, "Data list", "Could not prepare the data: " + ex.Message);
			return;
		}
		_vdpTable = table;
		_vdpCsvPath = text;
		_vdpDataSrc = path;
		_vdpDataName = System.IO.Path.GetFileName(path);
		if (!_vdpCsv)
		{
			SetVdpSource(csv: true);
		}
		int num = VdpDataCount();
		string value = ((table.Sheet.Length > 0) ? ("  ·  sheet “" + table.Sheet + "”") : "");
		VdpCsvInfo.Text = $"{_vdpDataName} — {num} record{((num == 1) ? "" : "s")}, {table.Headers.Count} column{((table.Headers.Count == 1) ? "" : "s")}{value}.";
		StringBuilder stringBuilder = new StringBuilder();
		foreach (string[] r in table.Rows.Take(3))
		{
			stringBuilder.AppendLine(string.Join("  |  ", table.Headers.Select((string h, int i) => h + ": " + ((i < r.Length) ? r[i] : ""))));
		}
		VdpCsvInfo.ToolTip = ((stringBuilder.Length > 0) ? stringBuilder.ToString().TrimEnd() : null);
		VdpBuildColumnChips();
		StatusText.Text = $"Data loaded — {num} records. Click a column button to place it on the design.";
		VdpColChips.BringIntoView();
		VdpDataChanged();
	}

	private void VdpPickPhotoDir()
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = "The folder that holds the photos (1042.jpg, 1043.jpg…)"
		};
		if (!string.IsNullOrEmpty(_vdpPhotoDir) && Directory.Exists(_vdpPhotoDir))
		{
			openFolderDialog.InitialDirectory = _vdpPhotoDir;
		}
		if (openFolderDialog.ShowDialog() == true)
		{
			_vdpPhotoDir = openFolderDialog.FolderName;
			VdpRefreshPhotoDirLabels();
			VdpSchedulePreview();
		}
	}

	private void VdpRefreshPhotoDirLabels()
	{
		string text = "No folder — the box above must hold a full path.";
		if (!string.IsNullOrEmpty(_vdpPhotoDir))
		{
			int num = 0;
			try
			{
				num = Directory.EnumerateFiles(_vdpPhotoDir).Count((string f) =>
				{
					string text2 = System.IO.Path.GetExtension(f).ToLowerInvariant();
					if (text2 != null)
					{
						int length = text2.Length;
						if (length != 4)
						{
							if (length == 5)
							{
								switch (text2[2])
								{
								case 'p':
									break;
								case 'e':
									goto IL_00c8;
								case 'i':
									goto IL_00d7;
								case 'f':
									goto IL_00e6;
								default:
									goto IL_00f7;
								}
								if (text2 == ".jpeg")
								{
									goto IL_00f3;
								}
							}
						}
						else
						{
							char c = text2[1];
							if ((uint)c <= 106u)
							{
								if (c != 'b')
								{
									if (c == 'j' && text2 == ".jpg")
									{
										goto IL_00f3;
									}
								}
								else if (text2 == ".bmp")
								{
									goto IL_00f3;
								}
							}
							else if (c != 'p')
							{
								if (c == 't' && text2 == ".tif")
								{
									goto IL_00f3;
								}
							}
							else if (text2 == ".png")
							{
								goto IL_00f3;
							}
						}
					}
					goto IL_00f7;
					IL_00f7:
					return false;
					IL_00e6:
					if (text2 == ".jfif")
					{
						goto IL_00f3;
					}
					goto IL_00f7;
					IL_00c8:
					if (text2 == ".webp")
					{
						goto IL_00f3;
					}
					goto IL_00f7;
					IL_00f3:
					return true;
					IL_00d7:
					if (text2 == ".tiff")
					{
						goto IL_00f3;
					}
					goto IL_00f7;
				});
			}
			catch
			{
			}
			string fileName = System.IO.Path.GetFileName(_vdpPhotoDir.TrimEnd(new char[2] { '\\', '/' }));
			text = $"{((fileName.Length > 0) ? fileName : _vdpPhotoDir)}  ·  {num} photo{((num == 1) ? "" : "s")}";
		}
		foreach (VdpRow vdpRow in _vdpRows)
		{
			if (vdpRow.PhotoDirLabel != null)
			{
				vdpRow.PhotoDirLabel.Text = text;
				vdpRow.PhotoDirLabel.ToolTip = _vdpPhotoDir;
			}
		}
	}

	private void VdpPickTemplate()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "PDF design (*.pdf)|*.pdf",
			Title = "Open the design PDF — 1 page (single side) or 2 pages (front + back)"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			VdpSetTemplate(openFileDialog.FileName);
		}
	}

	private void VdpClearTemplate()
	{
		_vdpTemplatePath = null;
		_vdpTemplatePages = 0;
		_vdpTplWmm = (_vdpTplHmm = 0.0);
		NumericBox vdpPageWBox = VdpPageWBox;
		bool isEnabled = (VdpPageHBox.IsEnabled = true);
		vdpPageWBox.IsEnabled = isEnabled;
		VdpTemplateInfo.Text = "No design (blank page).";
		VdpSideHint.Text = "";
		VdpSchedulePreview();
	}

	private void VdpSetTemplate(string path)
	{
		try
		{
			int pageCount;
			SizeF pageSize;
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
			{
				pageCount = Conversion.GetPageCount(fileStream, leaveOpen: true);
				fileStream.Position = 0L;
				pageSize = Conversion.GetPageSize(fileStream, 0, leaveOpen: true);
			}
			double num = (double)pageSize.Width / 72.0 * 25.4;
			double num2 = (double)pageSize.Height / 72.0 * 25.4;
			_vdpTemplatePath = path;
			VdpUseTemplateSize(num, num2);
			_vdpTemplatePages = Math.Min(2, Math.Max(1, pageCount));
			string text = ((_vdpTemplatePages == 2) ? "2 pages — front + back (duplex)" : "1 page — single side");
			VdpTemplateInfo.Text = $"Design: {System.IO.Path.GetFileName(path)}  ·  {Math.Round(num, 1)}×{Math.Round(num2, 1)} mm  ·  {text}.";
			RecentAdd(path);
			StatusText.Text = "Design loaded — " + System.IO.Path.GetFileName(path);
			_fitOnNextRender = true;
			if (pageCount > 2)
			{
				PromptWindow.Info(this, "VDP design", $"A VDP design is 1 page (single side) or 2 pages (front + back).\n\nThis PDF has {pageCount} pages — only the first two will be used. To fix the file first, use PDF Tools.");
			}
			if (_vdpTemplatePages == 2)
			{
				VdpSideHint.Text = "Page 2 = back side. Use the Back button to place its fields.";
			}
			else
			{
				VdpSideHint.Text = "";
			}
			VdpConfirmTemplateSize(path, text);
		}
		catch (Exception ex)
		{
			VdpClearTemplate();
			VdpTemplateInfo.Text = "Could not read the design PDF.";
			bool flag = ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase);
			PromptWindow.Info(this, "Could not open this PDF", flag ? "This PDF is password-protected, so it cannot be used as a design.\n\nAsk for a copy without the password, then open that here." : "This PDF could not be read — it may be damaged or in an unusual format.\n\nTry re-saving it from the original program, or run it through PDF Tools (Merge) to write a clean copy, then open that here.");
		}
		VdpSchedulePreview();
	}

	private void VdpUseTemplateSize(double wmm, double hmm)
	{
		_vdpTplWmm = wmm;
		_vdpTplHmm = hmm;
		bool suppress = _suppress;
		_suppress = true;
		VdpPageWBox.Value = Math.Round(wmm, 1);
		VdpPageHBox.Value = Math.Round(hmm, 1);
		_suppress = suppress;
		NumericBox vdpPageWBox = VdpPageWBox;
		bool isEnabled = (VdpPageHBox.IsEnabled = false);
		vdpPageWBox.IsEnabled = isEnabled;
	}

	private async void VdpConfirmTemplateSize(string path, string side)
	{
		try
		{
			VdpPageInfo vdpPageInfo = await Task.Run(() => VdpEngine.PageInfo(path));
			if (vdpPageInfo != null && string.Equals(_vdpTemplatePath, path, StringComparison.OrdinalIgnoreCase) && (!(Math.Abs(vdpPageInfo.WMm - _vdpTplWmm) < 0.05) || !(Math.Abs(vdpPageInfo.HMm - _vdpTplHmm) < 0.05)))
			{
				VdpUseTemplateSize(vdpPageInfo.WMm, vdpPageInfo.HMm);
				VdpTemplateInfo.Text = $"Design: {System.IO.Path.GetFileName(path)}  ·  {Math.Round(vdpPageInfo.WMm, 1)}×{Math.Round(vdpPageInfo.HMm, 1)} mm  ·  {side}.";
				VdpDrawOverlay();
				VdpSchedulePreview();
			}
		}
		catch
		{
		}
	}

	private static string VdpReportText(VdpReport? rep)
	{
		if (rep == null || rep.Clean)
		{
			return "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		if (rep.Shrunk > 0)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder3 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(36, 2, stringBuilder2);
			handler.AppendLiteral("• ");
			handler.AppendFormatted(rep.Shrunk);
			handler.AppendLiteral(" text");
			handler.AppendFormatted((rep.Shrunk == 1) ? " was" : "s were");
			handler.AppendLiteral(" made smaller to fit the box:");
			stringBuilder3.AppendLine(ref handler);
			foreach (VdpReportRow item in (rep.ShrunkSamples ?? new List<VdpReportRow>()).OrderBy((VdpReportRow r) => r.To).Take(6))
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder4 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(23, 5, stringBuilder2);
				handler.AppendLiteral("      ");
				handler.AppendFormatted(Rec(item));
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(item.Field);
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(item.From, "0.#");
				handler.AppendLiteral(" → ");
				handler.AppendFormatted(item.To, "0.#");
				handler.AppendLiteral(" pt · “");
				handler.AppendFormatted(Cut(item.Text));
				handler.AppendLiteral("”");
				stringBuilder4.AppendLine(ref handler);
			}
			stringBuilder.AppendLine("   Widen the box, or choose “Wrap onto more lines” on the field.");
			stringBuilder.AppendLine();
		}
		if (rep.Overflow > 0)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder5 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(21, 2, stringBuilder2);
			handler.AppendLiteral("• ");
			handler.AppendFormatted(rep.Overflow);
			handler.AppendLiteral(" text");
			handler.AppendFormatted((rep.Overflow == 1) ? " runs" : "s run");
			handler.AppendLiteral(" over the box:");
			stringBuilder5.AppendLine(ref handler);
			foreach (VdpReportRow item2 in (rep.OverflowSamples ?? new List<VdpReportRow>()).Take(6))
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder6 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(14, 3, stringBuilder2);
				handler.AppendLiteral("      ");
				handler.AppendFormatted(Rec(item2));
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(item2.Field);
				handler.AppendLiteral(" · “");
				handler.AppendFormatted(Cut(item2.Text));
				handler.AppendLiteral("”");
				stringBuilder6.AppendLine(ref handler);
			}
			stringBuilder.AppendLine();
		}
		if (rep.MissingImages > 0)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder7 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(44, 2, stringBuilder2);
			handler.AppendLiteral("• ");
			handler.AppendFormatted(rep.MissingImages);
			handler.AppendLiteral(" photo");
			handler.AppendFormatted((rep.MissingImages == 1) ? " was" : "s were");
			handler.AppendLiteral(" not found — those boxes stay empty:");
			stringBuilder7.AppendLine(ref handler);
			foreach (VdpReportRow item3 in (rep.MissingSamples ?? new List<VdpReportRow>()).Take(8))
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder8 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(9, 2, stringBuilder2);
				handler.AppendLiteral("      ");
				handler.AppendFormatted(Rec(item3));
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(Cut(item3.Src, 60));
				stringBuilder8.AppendLine(ref handler);
			}
			stringBuilder.AppendLine();
		}
		if (rep.BadCodes > 0)
		{
			StringBuilder stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder9 = stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(34, 2, stringBuilder2);
			handler.AppendLiteral("• ");
			handler.AppendFormatted(rep.BadCodes);
			handler.AppendLiteral(" barcode");
			handler.AppendFormatted((rep.BadCodes == 1) ? "" : "s");
			handler.AppendLiteral(" / QR could not be made:");
			stringBuilder9.AppendLine(ref handler);
			foreach (VdpReportRow item4 in (rep.BadCodeSamples ?? new List<VdpReportRow>()).Take(6))
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder10 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(14, 3, stringBuilder2);
				handler.AppendLiteral("      ");
				handler.AppendFormatted(Rec(item4));
				handler.AppendLiteral(" · “");
				handler.AppendFormatted(Cut(item4.Value));
				handler.AppendLiteral("” — ");
				handler.AppendFormatted(item4.Why);
				stringBuilder10.AppendLine(ref handler);
			}
			stringBuilder.AppendLine();
		}
		Dictionary<string, VdpDupes> duplicates = rep.Duplicates;
		string key;
		if (duplicates != null && duplicates.Count > 0)
		{
			stringBuilder.AppendLine("• The same code or number is on more than one record:");
			foreach (KeyValuePair<string, VdpDupes> duplicate in rep.Duplicates)
			{
				duplicate.Deconstruct(out key, out var value);
				string value2 = key;
				VdpDupes vdpDupes = value;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder11 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(25, 4, stringBuilder2);
				handler.AppendLiteral("      ");
				handler.AppendFormatted(value2);
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(vdpDupes.Values);
				handler.AppendLiteral(" value");
				handler.AppendFormatted((vdpDupes.Values == 1) ? "" : "s");
				handler.AppendLiteral(" repeat — ");
				handler.AppendFormatted(string.Join(", ", (vdpDupes.Samples ?? new List<string>()).Take(5)));
				stringBuilder11.AppendLine(ref handler);
			}
			stringBuilder.AppendLine();
		}
		Dictionary<string, int> empty = rep.Empty;
		if (empty != null && empty.Count > 0)
		{
			stringBuilder.AppendLine("• Nothing to print (an empty cell):");
			foreach (KeyValuePair<string, int> item5 in rep.Empty)
			{
				item5.Deconstruct(out key, out var value3);
				string value4 = key;
				int num = value3;
				StringBuilder stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder12 = stringBuilder2;
				StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(14, 3, stringBuilder2);
				handler.AppendLiteral("      ");
				handler.AppendFormatted(value4);
				handler.AppendLiteral(" · ");
				handler.AppendFormatted(num);
				handler.AppendLiteral(" time");
				handler.AppendFormatted((num == 1) ? "" : "s");
				stringBuilder12.AppendLine(ref handler);
			}
		}
		return stringBuilder.ToString().TrimEnd();
		static string Cut(string? s, int n = 34)
		{
			s = (s ?? "").Replace('\n', ' ');
			if (s.Length <= n)
			{
				return s;
			}
			return s.Substring(0, n - 1) + "…";
		}
		static string Rec(VdpReportRow r)
		{
			return "record " + r.Record;
		}
	}

	private bool VdpNeedsNewEngine(string what)
	{
		if (VdpEngine.ScriptVersion >= 33)
		{
			return false;
		}
		PromptWindow.Info(this, what, "This needs the newer print engine.\n\nOpen About → AI Models & Engine and press Download / Repair on the print engine (about 33 MB), then try again.");
		return true;
	}

	private async void VdpCheckData()
	{
		if (_vdpRows.Count == 0)
		{
			StatusText.Text = "Add fields first.";
		}
		else if (VdpDataCount() <= 0)
		{
			StatusText.Text = (_vdpCsv ? "Choose a data file first." : "Set a count first.");
		}
		else
		{
			if (_vdpEngineBusy || _vdpExportCts != null || VdpNeedsNewEngine("Check data"))
			{
				return;
			}
			VdpCheckBtn.IsEnabled = false;
			StatusText.Text = "Checking every record…";
			try
			{
				VdpJob job = BuildVdpJob(TempFiles.In("sunder_vdp_out.pdf"));
				VdpResult vdpResult = await Task.Run(() => VdpEngine.Check(job));
				if (!vdpResult.Ok)
				{
					StatusText.Text = "Check failed: " + vdpResult.Error;
					return;
				}
				string text = VdpReportText(vdpResult.Report);
				StatusText.Text = ((text.Length == 0) ? $"Checked {vdpResult.Records} records — all clear." : $"Checked {vdpResult.Records} records — see the list.");
				PromptWindow.Info(this, (text.Length == 0) ? "All clear" : "Look at these before printing", (text.Length == 0) ? $"All {vdpResult.Records} records fit their boxes at full size. No photo is missing, every barcode can be made, no code repeats." : $"{vdpResult.Records} records checked.\n\n{text}");
			}
			catch (Exception ex)
			{
				StatusText.Text = "Check error: " + ex.Message;
			}
			finally
			{
				VdpCheckBtn.IsEnabled = true;
			}
		}
	}

	private async void VdpExport()
	{
		if (_vdpExportCts != null)
		{
			_vdpExportCts.Cancel();
			return;
		}
		if (_vdpRows.Count == 0)
		{
			StatusText.Text = "Add fields first.";
			return;
		}
		int total = VdpDataCount();
		if (total <= 0)
		{
			StatusText.Text = (_vdpCsv ? "Choose a CSV file first." : "Set a count first.");
		}
		else
		{
			if (_vdpEngineBusy)
			{
				return;
			}
			AppSettings appSettings = AppSettingsStore.Load();
			Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog
			{
				Filter = "PDF files (*.pdf)|*.pdf",
				Title = "Export VDP PDF",
				FileName = appSettings.FilePrefix + "vdp" + appSettings.FileSuffix + ".pdf"
			};
			if (!OutputFile.Pick(this, dlg))
			{
				return;
			}
			StatusText.Text = $"Generating VDP ({total} records)…";
			JobMeter vdpJob = JobMeter.Start("vdp", "export", FileProps.Of(_vdpTemplatePath), total);
			ExportBtn.IsEnabled = false;
			VdpCheckBtn.IsEnabled = false;
			object exportLabel = VdpExportBtn.Content;
			CancellationTokenSource cts = (_vdpExportCts = new CancellationTokenSource());
			vdpJob.Cancel = cts.Cancel;
			VdpExportBtn.Content = "Cancel";
			VdpExportBtn.Appearance = ControlAppearance.Secondary;
			try
			{
				string outFile = dlg.FileName;
				VdpJob job = BuildVdpJob(outFile);
				Progress<(int Done, int Total)> progress = new Progress<(int, int)>(((int Done, int Total) p) =>
				{
					if (!cts.IsCancellationRequested)
					{
						int value = ((p.Total > 0) ? ((int)Math.Round(100.0 * (double)p.Done / (double)p.Total)) : 0);
						StatusText.Text = ((p.Done >= p.Total) ? "Writing the PDF…" : $"Record {p.Done:N0} of {p.Total:N0}  ·  {value}%");
						VdpExportBtn.Content = $"Cancel  ·  {value}%";
					}
				});
				VdpResult vdpResult = await Task.Run(() =>
				{
					VdpResult vdpResult2 = VdpEngine.Build(job, progress, cts.Token);
					if (vdpResult2.Ok)
					{
						Watermark.ApplyPdfIfDemo(outFile);
					}
					return vdpResult2;
				});
				if (vdpResult.Cancelled)
				{
					StatusText.Text = "Export cancelled — nothing was written.";
				}
				else if (vdpResult.Ok)
				{
					StatusText.Text = $"VDP done · {vdpResult.Pages} page(s) → {dlg.FileName}";
					Telemetry.Log("export", "vdp", $"{vdpResult.Pages} page(s)");
					vdpJob.Finish(ok: true, "", vdpResult.Pages, SizeMbOf(dlg.FileName), $"{total} record(s)");
					VdpRememberRun(job);
					string text = VdpReportText(vdpResult.Report);
					if (text.Length > 0)
					{
						PromptWindow.Info(this, "Look at these before printing", $"The PDF is written — {vdpResult.Pages} page(s).\n\n{text}");
					}
					if (PromptWindow.Ask(this, "Records ready", $"{vdpResult.Pages} page(s) written.\n\nImpose them on a press sheet now? Cut stack keeps every pile in number order after the guillotine.", "Open in Cut stack", "Just open the PDF"))
					{
						SetMode(LayoutMode.CutStack);
						LoadPdfFile(outFile);
						return;
					}
					try
					{
						Process.Start(new ProcessStartInfo(dlg.FileName)
						{
							UseShellExecute = true
						});
					}
					catch
					{
					}
				}
				else
				{
					StatusText.Text = OutputFile.Explain(vdpResult.Error ?? "", "VDP failed: ");
					Telemetry.Error("vdp", "export: " + vdpResult.Error);
					vdpJob.Finish(ok: false, vdpResult.Error, 0, 0.0, $"{total} record(s)");
				}
			}
			catch (Exception ex)
			{
				StatusText.Text = OutputFile.Explain(ex, "VDP error: ");
				Telemetry.Error("vdp", "export: " + ex.Message);
				vdpJob.Finish(ok: false, ex.Message);
			}
			finally
			{
				_vdpExportCts = null;
				cts.Dispose();
				VdpExportBtn.Content = exportLabel;
				VdpExportBtn.Appearance = ControlAppearance.Primary;
				ExportBtn.IsEnabled = true;
				VdpCheckBtn.IsEnabled = true;
			}
		}
	}

	private VdpJobFile VdpCaptureJob()
	{
		return new VdpJobFile
		{
			DataFile = _vdpCsv,
			DataPath = _vdpDataSrc,
			Start = (int)Math.Round(VdpStartBox.Value ?? 1.0),
			Count = (int)Math.Round(VdpCountBox.Value ?? 1.0),
			Step = (int)Math.Round(VdpStepBox.Value ?? 1.0),
			Pad = (int)Math.Round(VdpPadBox.Value.GetValueOrDefault()),
			Prefix = VdpPrefixBox.Text,
			Suffix = VdpSuffixBox.Text,
			Repeat = (int)Math.Round(VdpRepeatBox.Value ?? 1.0),
			PageW = (VdpPageWBox.Value ?? 148.0),
			PageH = (VdpPageHBox.Value ?? 105.0),
			Template = _vdpTemplatePath,
			PhotoDir = _vdpPhotoDir,
			Fields = _vdpRows.Select(VdpCapture).ToList()
		};
	}

	private void VdpSaveJob()
	{
		if (_vdpRows.Count == 0)
		{
			StatusText.Text = "Add fields first — then the job is worth saving.";
			return;
		}
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			Filter = "Sunder VDP job (*.svdp)|*.svdp",
			Title = "Save this VDP job — design, data source and every field",
			FileName = ((_vdpJobPath != null) ? System.IO.Path.GetFileName(_vdpJobPath) : (((_vdpTemplatePath != null) ? System.IO.Path.GetFileNameWithoutExtension(_vdpTemplatePath) : "vdp job") + ".svdp"))
		};
		if (_vdpJobPath != null)
		{
			saveFileDialog.InitialDirectory = System.IO.Path.GetDirectoryName(_vdpJobPath);
		}
		if (!OutputFile.Pick(this, saveFileDialog))
		{
			return;
		}
		try
		{
			VdpJobFile vdpJobFile = VdpCaptureJob();
			if (_vdpJobPath != null && string.Equals(_vdpJobPath, saveFileDialog.FileName, StringComparison.OrdinalIgnoreCase))
			{
				vdpJobFile.NextStart = VdpReadJob(_vdpJobPath)?.NextStart ?? 0;
			}
			File.WriteAllText(saveFileDialog.FileName, JsonSerializer.Serialize(vdpJobFile, VdpJobJson));
			_vdpJobPath = saveFileDialog.FileName;
			StatusText.Text = "Job saved — " + System.IO.Path.GetFileName(saveFileDialog.FileName);
		}
		catch (Exception ex)
		{
			PromptWindow.Info(this, "Save job", OutputFile.Explain(ex, "Could not save the job: "));
		}
	}

	private static VdpJobFile? VdpReadJob(string path)
	{
		try
		{
			return JsonSerializer.Deserialize<VdpJobFile>(File.ReadAllText(path), VdpJobJson);
		}
		catch
		{
			return null;
		}
	}

	private void VdpPickJob()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "Sunder VDP job (*.svdp)|*.svdp",
			Title = "Open a saved VDP job"
		};
		if (openFileDialog.ShowDialog() == true)
		{
			VdpOpenJob(openFileDialog.FileName);
		}
	}

	private static string? VdpFindBeside(string? path, string jobPath)
	{
		if (string.IsNullOrEmpty(path))
		{
			return null;
		}
		if (File.Exists(path) || Directory.Exists(path))
		{
			return path;
		}
		string text = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(jobPath) ?? "", System.IO.Path.GetFileName(path.TrimEnd(new char[2] { '\\', '/' })));
		if (!File.Exists(text) && !Directory.Exists(text))
		{
			return null;
		}
		return text;
	}

	private void VdpOpenJob(string path)
	{
		VdpJobFile vdpJobFile = VdpReadJob(path);
		if (vdpJobFile == null)
		{
			PromptWindow.Info(this, "Open job", "This file is not a Sunder VDP job, or it is damaged.");
			return;
		}
		foreach (VdpRow item in _vdpRows.ToList())
		{
			_vdpRows.Remove(item);
			VdpFieldList.Children.Remove(item.Root);
		}
		_vdpSelRow = null;
		List<string> list = new List<string>();
		_suppress = true;
		try
		{
			VdpStartBox.Value = vdpJobFile.Start;
			VdpCountBox.Value = Math.Max(1, vdpJobFile.Count);
			VdpStepBox.Value = Math.Max(1, vdpJobFile.Step);
			VdpPadBox.Value = vdpJobFile.Pad;
			VdpPrefixBox.Text = vdpJobFile.Prefix ?? "";
			VdpSuffixBox.Text = vdpJobFile.Suffix ?? "";
			VdpRepeatBox.Value = Math.Max(1, vdpJobFile.Repeat);
		}
		finally
		{
			_suppress = false;
		}
		string text = VdpFindBeside(vdpJobFile.Template, path);
		if (text != null)
		{
			VdpSetTemplate(text);
		}
		else
		{
			if (!string.IsNullOrEmpty(vdpJobFile.Template))
			{
				list.Add("the design PDF — " + vdpJobFile.Template);
			}
			VdpClearTemplate();
			_suppress = true;
			VdpPageWBox.Value = vdpJobFile.PageW;
			VdpPageHBox.Value = vdpJobFile.PageH;
			_suppress = false;
		}
		if (vdpJobFile.DataFile)
		{
			string text2 = VdpFindBeside(vdpJobFile.DataPath, path);
			if (text2 != null)
			{
				VdpSetCsv(text2);
				goto IL_0226;
			}
		}
		if (vdpJobFile.DataFile && !string.IsNullOrEmpty(vdpJobFile.DataPath))
		{
			list.Add("the data list — " + vdpJobFile.DataPath);
		}
		SetVdpSource(vdpJobFile.DataFile);
		goto IL_0226;
		IL_0226:
		_vdpPhotoDir = VdpFindBeside(vdpJobFile.PhotoDir, path);
		if (_vdpPhotoDir == null && !string.IsNullOrEmpty(vdpJobFile.PhotoDir))
		{
			list.Add("the photo folder — " + vdpJobFile.PhotoDir);
		}
		_ = _vdpBack;
		foreach (VdpRowState field in vdpJobFile.Fields)
		{
			_vdpBack = field.Back;
			bool flag;
			switch (field.Kind)
			{
			case "number":
			case "qr":
			case "barcode":
			case "image":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			VdpRow r = VdpAddField(flag ? field.Kind : "text");
			VdpApply(r, field);
		}
		_vdpJobPath = path;
		VdpRefreshPhotoDirLabels();
		SetVdpSide(back: false);
		VdpSelect(null);
		_fitOnNextRender = true;
		StatusText.Text = $"Job opened — {System.IO.Path.GetFileName(path)}  ·  {vdpJobFile.Fields.Count} field(s)";
		if (list.Count > 0)
		{
			PromptWindow.Info(this, "Some files of this job were not found", "The job is open, but it could not find:\n\n• " + string.Join("\n• ", list) + "\n\nChoose them again with the buttons in the sidebar.");
		}
		if (!vdpJobFile.DataFile && vdpJobFile.NextStart > vdpJobFile.Start && PromptWindow.Ask(this, "Continue the numbering?", $"The last run of this job ended at {vdpJobFile.NextStart - Math.Max(1, vdpJobFile.Step)}.\n\nStart this run at {vdpJobFile.NextStart}?", $"Start at {vdpJobFile.NextStart}", $"Keep {vdpJobFile.Start}"))
		{
			VdpStartBox.Value = vdpJobFile.NextStart;
		}
		VdpDataChanged();
	}

	private void VdpRememberRun(VdpJob job)
	{
		try
		{
			if (_vdpJobPath != null && File.Exists(_vdpJobPath) && !_vdpCsv && !job.RecordFrom.HasValue && !job.RecordTo.HasValue)
			{
				VdpJobFile vdpJobFile = VdpReadJob(_vdpJobPath);
				if (vdpJobFile != null)
				{
					int num = job.Data.Start ?? 1;
					int num2 = job.Data.Count ?? 1;
					int num3 = Math.Max(1, job.Data.Step ?? 1);
					vdpJobFile.NextStart = num + num2 * num3;
					File.WriteAllText(_vdpJobPath, JsonSerializer.Serialize(vdpJobFile, VdpJobJson));
				}
			}
		}
		catch
		{
		}
	}

	private static void VdpCheck(bool ok, string what, object? detail = null)
	{
		Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + ((ok || detail == null) ? "" : ("   [" + detail?.ToString() + "]")));
		if (!ok)
		{
			_vdpFails++;
		}
	}

	public static int VdpSelfTest()
	{
		//IL_00a8: Unknown result type (might be due to invalid IL or missing references)
		//IL_00d7: Unknown result type (might be due to invalid IL or missing references)
		PromptWindow.Headless = true;
		string text = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "SunderAI-vdp-test-" + Guid.NewGuid().ToString("N").Substring(0, 6));
		Directory.CreateDirectory(text);
		try
		{
			VdpDataRules(text);
			MainWindow mainWindow = new MainWindow();
			UIElement element = (UIElement)mainWindow.Content;
			mainWindow.Content = null;
			Grid grid = new Grid();
			grid.Width = 1400.0;
			grid.Height = 900.0;
			grid.Background = System.Windows.Media.Brushes.White;
			grid.Children.Add(element);
			grid.Measure(new Size(1400.0, 900.0));
			grid.Arrange(new Rect(0.0, 0.0, 1400.0, 900.0));
			grid.UpdateLayout();
			mainWindow.SetVdpMode(on: true);
			grid.UpdateLayout();
			mainWindow.VdpBoxRules(text);
			mainWindow.VdpJobRules(text);
			mainWindow.VdpEngineRules(text);
		}
		catch (Exception ex)
		{
			Console.WriteLine("FAIL  threw: " + ex);
			_vdpFails++;
		}
		try
		{
			Directory.Delete(text, recursive: true);
		}
		catch
		{
		}
		Console.WriteLine((_vdpFails == 0) ? "\nALL VDP CHECKS PASSED" : $"\n{_vdpFails} CHECK(S) FAILED");
		return (_vdpFails != 0) ? 1 : 0;
	}

	private static void VdpDataRules(string root)
	{
		string text = System.IO.Path.Combine(root, "dates.xlsx");
		ZipArchive zip = ZipFile.Open(text, ZipArchiveMode.Create);
		try
		{
			Add("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets><sheet name=\"List\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
			Add("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"x\" Target=\"worksheets/sheet1.xml\"/></Relationships>");
			Add("xl/styles.xml", "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><numFmts count=\"2\"><numFmt numFmtId=\"164\" formatCode=\"dd\\-mmm\\-yy\"/><numFmt numFmtId=\"165\" formatCode=\"&quot;Rs&quot; #,##0.00\"/></numFmts><cellXfs count=\"5\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\"/><xf numFmtId=\"164\"/><xf numFmtId=\"165\"/><xf numFmtId=\"20\"/></cellXfs></styleSheet>");
			Add("xl/worksheets/sheet1.xml", "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\"><c r=\"A1\" t=\"inlineStr\"><is><t>Name</t></is></c><c r=\"B1\" t=\"inlineStr\"><is><t>DOB</t></is></c><c r=\"C1\" t=\"inlineStr\"><is><t>Joined</t></is></c><c r=\"D1\" t=\"inlineStr\"><is><t>Fee</t></is></c><c r=\"E1\" t=\"inlineStr\"><is><t>Roll</t></is></c><c r=\"F1\" t=\"inlineStr\"><is><t>Shift</t></is></c></row><row r=\"2\"><c r=\"A2\" t=\"inlineStr\"><is><t>Aarav</t></is></c><c r=\"B2\" s=\"1\"><v>41874</v></c><c r=\"C2\" s=\"2\"><v>45383</v></c><c r=\"D2\" s=\"3\"><v>1250.5</v></c><c r=\"E2\"><v>41874</v></c><c r=\"F2\" s=\"4\"><v>0.395833333</v></c></row></sheetData></worksheet>");
		}
		finally
		{
			if (zip != null)
			{
				((IDisposable)zip).Dispose();
			}
		}
		DataTable.Table table = DataTable.Load(text);
		string[] array = ((table.Rows.Count > 0) ? table.Rows[0] : Array.Empty<string>());
		VdpCheck(array.Length == 6 && array[1] == "23-08-2014", "Excel: a date of birth prints as 23-08-2014 — it used to print as 41874", string.Join(" | ", array));
		VdpCheck(array.Length == 6 && array[2] == "01-04-2024", "Excel: a custom date format (dd-mmm-yy) is a date too", string.Join(" | ", array));
		VdpCheck(array.Length == 6 && array[3] == "1250.5" && array[4] == "41874", "Excel: money and plain numbers stay numbers (a roll number 41874 is not a date)", string.Join(" | ", array));
		VdpCheck(array.Length == 6 && array[5] == "09:30", "Excel: a time prints as 09:30", string.Join(" | ", array));
		void Add(string name, string xml)
		{
			using StreamWriter streamWriter = new StreamWriter(zip.CreateEntry(name).Open());
			streamWriter.Write(xml);
		}
	}

	private void VdpBoxRules(string root)
	{
		//IL_0c56: Unknown result type (might be due to invalid IL or missing references)
		//IL_0c8d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0d53: Unknown result type (might be due to invalid IL or missing references)
		//IL_0e0c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0ef2: Unknown result type (might be due to invalid IL or missing references)
		//IL_0fa5: Unknown result type (might be due to invalid IL or missing references)
		//IL_0fdc: Unknown result type (might be due to invalid IL or missing references)
		//IL_10d7: Unknown result type (might be due to invalid IL or missing references)
		//IL_1203: Unknown result type (might be due to invalid IL or missing references)
		//IL_1226: Unknown result type (might be due to invalid IL or missing references)
		string path = System.IO.Path.Combine(root, "list.csv");
		File.WriteAllText(path, "Name,Roll No,Photo File\nAarav Sharma,1024,a1\nShri Venkateshwara Subramaniam Iyer,1025,a2\nDiya,1026,a3\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
		VdpSetCsv(path);
		VdpRow name = VdpAddField("text");
		name.Content.Text = "{Name}";
		double num = Width("Shri Venkateshwara Subramaniam Iyer", 12.0);
		double value = Width("{Name}", 12.0);
		VdpCheck(name.W.Value.GetValueOrDefault() >= num && name.W.Value.GetValueOrDefault() < num * 1.12 + 2.0, $"a column's box is as wide as its LONGEST record ({name.W.Value:0.#} mm for a {num:0.#} mm name) — it used to hug the placeholder ({value:0.#} mm) and every name was shrunk into it", name.W.Value);
		VdpCheck(Math.Abs(name.H.Value.GetValueOrDefault() - 5.503333333333332) < 0.11, "…and as tall as one line of its size", name.H.Value);
		VdpRow vdpRow = VdpAddField("text");
		vdpRow.Content.Text = "{roll no|upper}";
		VdpCheck(Math.Abs(vdpRow.W.Value.GetValueOrDefault() - (Width("1026", 12.0) * 1.05 + 1.5)) < 0.6 || vdpRow.W.Value.GetValueOrDefault() == 8.0, "placeholders are matched loosely ({roll no} = the “Roll No” column) when the box is measured", vdpRow.W.Value);
		VdpRow vdpRow2 = VdpAddField("number");
		vdpRow2.Content.Text = "Rs {Roll No}";
		vdpRow2.SetAlign("right");
		double num2 = vdpRow2.X.Value.GetValueOrDefault() + vdpRow2.W.Value.GetValueOrDefault();
		double valueOrDefault = vdpRow2.X.Value.GetValueOrDefault();
		vdpRow2.Size.Value = 28.0;
		double num3 = vdpRow2.X.Value.GetValueOrDefault() + vdpRow2.W.Value.GetValueOrDefault();
		VdpCheck(Math.Abs(num3 - num2) < 0.02 && vdpRow2.X.Value.GetValueOrDefault() < valueOrDefault - 1.0, $"right-aligned: a bigger size grows the box to the LEFT, its right edge stays at {num2:0.##} mm", num3);
		VdpRow vdpRow3 = VdpAddField("text");
		vdpRow3.Content.Text = "{Name}";
		double valueOrDefault2 = vdpRow3.X.Value.GetValueOrDefault();
		vdpRow3.SetAlign("center");
		VdpCheck(Math.Abs(vdpRow3.X.Value.GetValueOrDefault() - valueOrDefault2) < 0.001, "changing the alignment moves the text inside the box, never the box", vdpRow3.X.Value);
		double num4 = vdpRow3.X.Value.GetValueOrDefault() + vdpRow3.W.Value.GetValueOrDefault() / 2.0;
		double num5 = vdpRow3.Y.Value.GetValueOrDefault() + vdpRow3.H.Value.GetValueOrDefault() / 2.0;
		vdpRow3.Size.Value = 20.0;
		double num6 = vdpRow3.X.Value.GetValueOrDefault() + vdpRow3.W.Value.GetValueOrDefault() / 2.0;
		double num7 = vdpRow3.Y.Value.GetValueOrDefault() + vdpRow3.H.Value.GetValueOrDefault() / 2.0;
		VdpCheck(Math.Abs(num6 - num4) < 0.02 && Math.Abs(num7 - num5) < 0.02, "centred + middle: a bigger size grows the box around its centre", (num6, num7));
		SetVdpSource(csv: false);
		_suppress = true;
		VdpStartBox.Value = 1.0;
		VdpCountBox.Value = 100.0;
		VdpPadBox.Value = 0.0;
		_suppress = false;
		VdpRow vdpRow4 = VdpAddField("number");
		vdpRow4.Content.Text = "{n}";
		double valueOrDefault3 = vdpRow4.W.Value.GetValueOrDefault();
		VdpCountBox.Value = 100000.0;
		VdpCheck(vdpRow4.W.Value.GetValueOrDefault() > valueOrDefault3 + 3.0, $"numbering: the box grows with the count — 100 → 100000 needs {vdpRow4.W.Value:0.#} mm, not {valueOrDefault3:0.#}", vdpRow4.W.Value);
		VdpCheck(VdpWidestText("{number}") == "100000" && VdpWidestText("{book:50}") == "2000" && VdpWidestText("{leaf:50}") == "50" && VdpWidestText("{{x}}") == "{x}", "the widest value of {number}, {book:50}, {leaf:50} and a literal brace", VdpWidestText("{number}") + " " + VdpWidestText("{book:50}"));
		_suppress = true;
		VdpCountBox.Value = 100.0;
		_suppress = false;
		vdpRow4.W.Value = 55.0;
		vdpRow4.Size.Value = 30.0;
		VdpCheck(vdpRow4.ManualSize && Math.Abs(vdpRow4.W.Value.GetValueOrDefault() - 55.0) < 0.001, "a box resized by hand is never re-hugged", vdpRow4.W.Value);
		vdpRow4.H.Value = 12.0;
		vdpRow4.SetRotate(90);
		VdpCheck(Math.Abs(vdpRow4.W.Value.GetValueOrDefault() - 12.0) < 0.001 && Math.Abs(vdpRow4.H.Value.GetValueOrDefault() - 55.0) < 0.001, "turning the text turns a hand-made box with it (55 × 12 → 12 × 55)", (vdpRow4.W.Value, vdpRow4.H.Value));
		var (num8, num9) = VdpAnchorFractions(vdpRow4);
		VdpCheck(num8 == 0.5 && num9 == 1.0, "90° (reads upward), left + middle: the text holds on to the bottom-centre of its box", (num8, num9));
		_suppress = true;
		VdpPageWBox.Value = 148.0;
		VdpPageHBox.Value = 105.0;
		_suppress = false;
		VdpRow vdpRow5 = VdpAddField("text");
		vdpRow5.Content.Text = "CERTIFICATE";
		VdpPlace(vdpRow5, "c");
		VdpCheck(Math.Abs(vdpRow5.X.Value.GetValueOrDefault() + vdpRow5.W.Value.GetValueOrDefault() / 2.0 - 74.0) < 0.01 && vdpRow5.AlignVal == "center", "“centre across the page” centres the box AND sets the text to Centre — so every record is centred, not just the sample", (vdpRow5.X.Value, vdpRow5.AlignVal));
		VdpPlace(vdpRow5, "b");
		VdpCheck(Math.Abs(vdpRow5.Y.Value.GetValueOrDefault() + vdpRow5.H.Value.GetValueOrDefault() - 105.0) < 0.01, "“bottom edge” puts the box on the bottom of the page", vdpRow5.Y.Value);
		vdpRow5.SetLocked(obj: true);
		double valueOrDefault4 = vdpRow5.X.Value.GetValueOrDefault();
		VdpPlace(vdpRow5, "l");
		VdpCheck(Math.Abs(vdpRow5.X.Value.GetValueOrDefault() - valueOrDefault4) < 0.001 && !vdpRow5.X.IsEnabled, "a locked field does not move", vdpRow5.X.Value);
		vdpRow5.SetLocked(obj: false);
		var (num10, num11) = VdpSnap(vdpRow5, true, 73.2);
		VdpCheck(num11 == 74.0 && Math.Abs(num10 - 0.8) < 1E-09, "a box 0.8 mm off the page centre snaps onto it", (num10, num11));
		var (value2, num12) = VdpSnap(vdpRow5, true, 60.0);
		VdpCheck(VdpSnapTargets(vdpRow5, horizontal: true).Contains(name.X.Value ?? (-1.0)) && (!num12.HasValue || Math.Abs(value2) < VdpPx2Mm(6.0)), "…and other fields' edges are snap lines too", num12);
		PreviewBox.Width = 839.0551181102363;
		PreviewBox.Height = 595.2755905511812;
		double num13 = VdpMm2Px(1.0);
		VdpRow vdpRow6 = VdpAddField("text");
		vdpRow6.Content.Text = "Drag me";
		vdpRow6.X.Value = 10.0;
		vdpRow6.Y.Value = 50.0;
		vdpRow6.W.Value = 40.0;
		vdpRow6.H.Value = 10.0;
		VdpBeginDrag(vdpRow6, new Point(100.0, 100.0));
		VdpDragTo(new Point(100.0 + 7.3 * num13, 100.0 + 2.2 * num13), free: true, straight: false);
		VdpCheck(Math.Abs(vdpRow6.X.Value.GetValueOrDefault() - 17.3) < 0.02 && Math.Abs(vdpRow6.Y.Value.GetValueOrDefault() - 52.2) < 0.02, "dragging moves the box by exactly what the mouse moved (7.3 / 2.2 mm)", (vdpRow6.X.Value, vdpRow6.Y.Value));
		VdpDragTo(new Point(100.0 + 7.3 * num13, 100.0 + 2.2 * num13), free: true, straight: true);
		VdpCheck(Math.Abs(vdpRow6.X.Value.GetValueOrDefault() - 17.3) < 0.02 && Math.Abs(vdpRow6.Y.Value.GetValueOrDefault() - 50.0) < 0.02, "Shift keeps the move on one line (the bigger pull wins)", (vdpRow6.X.Value, vdpRow6.Y.Value));
		VdpDragTo(new Point(100.0 + 43.6 * num13, 100.0), free: false, straight: false);
		double valueOrDefault5 = vdpRow6.X.Value.GetValueOrDefault();
		double? vdpGuideX = _vdpGuideX;
		int ok;
		if (vdpGuideX.HasValue)
		{
			double gl = vdpGuideX.GetValueOrDefault();
			if (Math.Abs(valueOrDefault5 - 53.6) < VdpPx2Mm(6.0) + 0.011)
			{
				ok = (new double[3]
				{
					valueOrDefault5,
					valueOrDefault5 + 20.0,
					valueOrDefault5 + 40.0
				}.Any((double line) => Math.Abs(line - gl) < 0.011) ? 1 : 0);
				goto IL_0eb6;
			}
		}
		ok = 0;
		goto IL_0eb6;
		IL_0eb6:
		VdpCheck((byte)ok != 0, "near a snap line (the page centre, another field's edge) the box jumps onto it and the pink guide shows", (valueOrDefault5, _vdpGuideX));
		VdpDragTo(new Point(100.0 + 43.6 * num13, 100.0), free: true, straight: false);
		int ok2;
		if (Math.Abs(vdpRow6.X.Value.GetValueOrDefault() - 53.6) < 0.02)
		{
			vdpGuideX = _vdpGuideX;
			ok2 = ((!vdpGuideX.HasValue) ? 1 : 0);
		}
		else
		{
			ok2 = 0;
		}
		VdpCheck((byte)ok2 != 0, "Ctrl places freely — no snapping", vdpRow6.X.Value);
		VdpEndDrag();
		vdpRow6.X.Value = 10.0;
		vdpRow6.Y.Value = 50.0;
		VdpBeginResize(vdpRow6, "w", new Point(50.0, 50.0));
		VdpDragTo(new Point(50.0 + 6.0 * num13, 50.0 + 9.0 * num13), free: true, straight: false);
		VdpCheck(Math.Abs(vdpRow6.X.Value.GetValueOrDefault() - 16.0) < 0.02 && Math.Abs(vdpRow6.W.Value.GetValueOrDefault() - 34.0) < 0.02 && Math.Abs(vdpRow6.H.Value.GetValueOrDefault() - 10.0) < 0.001 && vdpRow6.ManualSize, "the left handle moves the left edge only: the right edge and the height stay", (vdpRow6.X.Value, vdpRow6.W.Value, vdpRow6.H.Value));
		VdpDragTo(new Point(50.0 + 500.0 * num13, 50.0), free: true, straight: false);
		VdpCheck(Math.Abs(vdpRow6.W.Value.GetValueOrDefault() - 2.0) < 0.001 && Math.Abs(vdpRow6.X.Value.GetValueOrDefault() + vdpRow6.W.Value.GetValueOrDefault() - 50.0) < 0.02, "a box never gets thinner than 2 mm, and never flips over", (vdpRow6.X.Value, vdpRow6.W.Value));
		VdpEndDrag();
		VdpRow vdpRow7 = VdpAddField("qr");
		vdpRow7.X.Value = 60.0;
		vdpRow7.Y.Value = 40.0;
		vdpRow7.W.Value = 20.0;
		vdpRow7.H.Value = 20.0;
		VdpBeginResize(vdpRow7, "nw", new Point(0.0, 0.0));
		VdpDragTo(new Point(-8.0 * num13, -3.0 * num13), free: true, straight: false);
		VdpCheck(Math.Abs(vdpRow7.W.Value.GetValueOrDefault() - 28.0) < 0.02 && Math.Abs(vdpRow7.H.Value.GetValueOrDefault() - 28.0) < 0.02 && Math.Abs(vdpRow7.X.Value.GetValueOrDefault() - 52.0) < 0.02 && Math.Abs(vdpRow7.Y.Value.GetValueOrDefault() - 32.0) < 0.02, "a QR stays square while it is resized, its opposite corner stays put", (vdpRow7.X.Value, vdpRow7.Y.Value, vdpRow7.W.Value, vdpRow7.H.Value));
		VdpEndDrag();
		VdpNudge(vdpRow6, -0.1, 10.0);
		VdpCheck(Math.Abs(vdpRow6.X.Value.GetValueOrDefault() - 47.9) < 0.001 && Math.Abs(vdpRow6.Y.Value.GetValueOrDefault() - 60.0) < 0.001, "arrow keys nudge: Ctrl 0.1 mm, Shift 10 mm", (vdpRow6.X.Value, vdpRow6.Y.Value));
		vdpRow6.SetLocked(obj: true);
		VdpNudge(vdpRow6, 5.0, 5.0);
		VdpCheck(Math.Abs(vdpRow6.X.Value.GetValueOrDefault() - 47.9) < 0.001, "…and a locked field ignores them", vdpRow6.X.Value);
		VdpRemoveRow(vdpRow6);
		VdpRemoveRow(vdpRow7);
		_suppress = true;
		VdpPageWBox.Value = 90.0;
		VdpPageHBox.Value = 54.0;
		_suppress = false;
		VdpRow vdpRow8 = VdpAddField("number");
		VdpCheck(vdpRow8.X.Value.GetValueOrDefault() + vdpRow8.W.Value.GetValueOrDefault() <= 90.0 && vdpRow8.Y.Value.GetValueOrDefault() + vdpRow8.H.Value.GetValueOrDefault() <= 54.0 && (vdpRow8.X.Value ?? (-1.0)) >= 0.0, "on a 90 × 54 mm card a new field lands ON the page (it used to land at X 104)", (vdpRow8.X.Value, vdpRow8.Y.Value));
		_suppress = true;
		VdpPageWBox.Value = 148.0;
		VdpPageHBox.Value = 105.0;
		_suppress = false;
		name.SetVAlign("bottom");
		name.SetFit("wrap");
		name.SetRotate(0);
		VdpField vdpField = name.Build();
		VdpCheck(vdpField.Valign == "bottom" && vdpField.Fit == "wrap" && vdpField.Color == "#000000" && !vdpField.Rotate.HasValue && vdpField.Name.Contains("{Name}"), "the job carries valign / fit, a pure-black default colour (K only on the press) and a name for the report", JsonSerializer.Serialize(vdpField));
		if (name.Font != null && name.Font.Items.Contains("Arial") && VdpFonts().ContainsKey("Arial Bold"))
		{
			name.Font.SelectedItem = "Arial";
			name.Bold.IsChecked = true;
			VdpJob vdpJob = BuildVdpJob(System.IO.Path.Combine(root, "x.pdf"));
			string text = name.Build().Font ?? "";
			VdpCheck(text == VdpFontToken("Arial Bold") && vdpJob.Fonts != null && vdpJob.Fonts.TryGetValue(text, out string value3) && value3.EndsWith("arialbd.ttf", StringComparison.OrdinalIgnoreCase), "Arial + Bold sends the real bold FILE (arialbd.ttf) — the engine never fakes a bold", text);
			name.Font.SelectedIndex = 0;
			name.Bold.IsChecked = false;
		}
		VdpRow vdpRow9 = VdpAddField("text");
		VdpField vdpField2 = vdpRow9.Build();
		VdpCheck(vdpField2 != null && vdpField2.Fit == "shrink" && vdpField2.Valign == "middle", "fit and valign are always said in the job — a silent job is read as one from an app before 7.1", JsonSerializer.Serialize(vdpRow9.Build()));
		VdpRemoveRow(vdpRow9);
		VdpRow vdpRow10 = VdpAddField("qr");
		vdpRow10.SetLevel("H");
		VdpRow vdpRow11 = VdpAddField("image");
		vdpRow11.SetFit("cover");
		vdpRow11.SetShape("circle");
		int ok3;
		if (vdpRow10.Build().Level == "H")
		{
			vdpField2 = vdpRow11.Build();
			ok3 = ((vdpField2 != null && vdpField2.Fit == "cover" && vdpField2.Shape == "circle") ? 1 : 0);
		}
		else
		{
			ok3 = 0;
		}
		VdpCheck((byte)ok3 != 0, "QR strength and photo fit / shape reach the job");
		VdpCheck(VdpColorOk("#0B5CAD") && VdpColorOk("0,100,100,0") && VdpColorOk("") && !VdpColorOk("red") && !VdpColorOk("0,100,100"), "a colour is #RRGGBB or C,M,Y,K — anything else is shown as not understood");
		VdpSelect(name);
		VdpCheck(name.Body.Visibility == Visibility.Visible && _vdpRows.Where((VdpRow r) => r != name).All((VdpRow r) => r.Body.Visibility == Visibility.Collapsed), "only the selected field's card is open — the others fold to their first lines");
		static double Width(string textToFormat, double pt, string fam = "Arial")
		{
			return new FormattedText(textToFormat, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, new Typeface(fam), pt * 96.0 / 72.0, System.Windows.Media.Brushes.Black, 1.0).WidthIncludingTrailingWhitespace / 96.0 * 25.4;
		}
	}

	private void VdpJobRules(string root)
	{
		string text = System.IO.Path.Combine(root, "bills.svdp");
		_suppress = true;
		VdpStartBox.Value = 501.0;
		VdpCountBox.Value = 100.0;
		VdpStepBox.Value = 1.0;
		VdpPrefixBox.Text = "SP-";
		_suppress = false;
		VdpDataChanged();
		List<VdpRowState> list = _vdpRows.Select(VdpCapture).ToList();
		_vdpPhotoDir = root;
		File.WriteAllText(text, JsonSerializer.Serialize(VdpCaptureJob(), VdpJobJson));
		_vdpJobPath = text;
		VdpRememberRun(BuildVdpJob(System.IO.Path.Combine(root, "run.pdf")));
		VdpJobFile? vdpJobFile = VdpReadJob(text);
		VdpCheck(vdpJobFile != null && vdpJobFile.NextStart == 601, "after a full numbering run the saved job notes where it ended (501 + 100 → next 601)", VdpReadJob(text)?.NextStart);
		VdpFromBox.Value = 10.0;
		VdpJobFile vdpJobFile2 = VdpReadJob(text);
		vdpJobFile2.NextStart = 0;
		File.WriteAllText(text, JsonSerializer.Serialize(vdpJobFile2, VdpJobJson));
		VdpRememberRun(BuildVdpJob(System.IO.Path.Combine(root, "run.pdf")));
		VdpJobFile? vdpJobFile3 = VdpReadJob(text);
		VdpCheck(vdpJobFile3 != null && vdpJobFile3.NextStart == 0, "…a reprint of a range does not move that mark", VdpReadJob(text)?.NextStart);
		VdpFromBox.Value = 1.0;
		VdpOpenJob(text);
		List<VdpRowState> value = _vdpRows.Select(VdpCapture).ToList();
		string text2 = JsonSerializer.Serialize(list);
		string text3 = JsonSerializer.Serialize(value);
		VdpCheck(text2 == text3, $"save → open brings back all {list.Count} fields exactly: place, size, text, font, alignment, fit, direction, lock", (text2 == text3) ? null : (text2 + "\n" + text3));
		VdpCheck(VdpPrefixBox.Text == "SP-" && (int)VdpStartBox.Value.GetValueOrDefault() == 501 && _vdpPhotoDir == root && _vdpJobPath == text, "…and the numbering, the photo folder and the job's own path", (VdpPrefixBox.Text, VdpStartBox.Value, _vdpPhotoDir));
		VdpCheck(VdpFindBeside("Z:\\gone\\list.csv", System.IO.Path.Combine(root, "bills.svdp")) == System.IO.Path.Combine(root, "list.csv"), "a job moved with its folder finds its data list beside it");
	}

	private void VdpEngineRules(string root)
	{
		if (!VdpEngine.IsAvailable)
		{
			Console.WriteLine("SKIP  no VDP engine on this PC — the engine checks did not run");
			return;
		}
		int scriptVersion = VdpEngine.ScriptVersion;
		Console.WriteLine($"      (engine {scriptVersion})");
		if (scriptVersion < 33)
		{
			Console.WriteLine("SKIP  the engine on this PC is older than 33 — set SUNDER_VDP_ENGINE_DIR to the checkout");
			return;
		}
		foreach (VdpRow item in _vdpRows.ToList())
		{
			VdpRemoveRow(item);
		}
		string path = System.IO.Path.Combine(root, "list.csv");
		VdpSetCsv(path);
		VdpRow vdpRow = VdpAddField("text");
		vdpRow.Content.Text = "{Name}";
		vdpRow.Size.Value = 16.0;
		vdpRow.W.Value = 40.0;
		vdpRow.H.Value = 8.0;
		VdpAddField("image").Content.Text = "{Photo File}";
		_vdpPhotoDir = root;
		VdpRecBox.Value = 2.0;
		VdpCheck(VdpPreviewNow(1) && VdpReadout.Text.Contains("instead of 16") && VdpReadout.Text.Contains("photo not found"), "the preview says what happened to THIS record: the long name is printed smaller, its photo was not found", VdpReadout.Text);
		VdpResult vdpResult = VdpEngine.Check(BuildVdpJob(System.IO.Path.Combine(root, "c.pdf")));
		int ok;
		if (vdpResult.Ok)
		{
			VdpReport report = vdpResult.Report;
			if (report != null && report.Shrunk == 1 && report.MissingImages == 3)
			{
				ok = ((!File.Exists(System.IO.Path.Combine(root, "c.pdf"))) ? 1 : 0);
				goto IL_01e6;
			}
		}
		ok = 0;
		goto IL_01e6;
		IL_01e6:
		VdpCheck((byte)ok != 0, "“Check all records” finds 1 shrunk name and 3 missing photos without writing a PDF", vdpResult.Error ?? JsonSerializer.Serialize(vdpResult.Report));
		string text = VdpReportText(vdpResult.Report);
		VdpCheck(text.Contains("record 2") && text.Contains("16 →") && text.Contains("3 photos were not found"), "…and the report reads like an operator's note", text);
		string text2 = System.IO.Path.Combine(root, "turned.pdf");
		using (PdfDocument pdfDocument = new PdfDocument())
		{
			PdfPage pdfPage = pdfDocument.AddPage();
			pdfPage.Width = XUnit.FromMillimeter(100.0);
			pdfPage.Height = XUnit.FromMillimeter(60.0);
			pdfPage.Rotate = 90;
			pdfDocument.Save(text2);
		}
		VdpPageInfo vdpPageInfo = VdpEngine.PageInfo(text2);
		VdpCheck(vdpPageInfo != null && Math.Abs(vdpPageInfo.WMm - 60.0) < 0.1 && Math.Abs(vdpPageInfo.HMm - 100.0) < 0.1 && vdpPageInfo.Rotation == 90, "a design saved as a turned page is 60 × 100 mm for the engine — the way every viewer shows it", (vdpPageInfo == null) ? "null" : $"{vdpPageInfo.WMm}×{vdpPageInfo.HMm}");
		SetVdpSource(csv: false);
		foreach (VdpRow item2 in _vdpRows.ToList())
		{
			VdpRemoveRow(item2);
		}
		VdpClearTemplate();
		_suppress = true;
		VdpStartBox.Value = 1.0;
		VdpCountBox.Value = 4000.0;
		_suppress = false;
		VdpAddField("number").Content.Text = "No. {n}";
		string text3 = System.IO.Path.Combine(root, "long.pdf");
		CancellationTokenSource cts = new CancellationTokenSource();
		try
		{
			int seen = 0;
			VdpSelfTestProgress progress = new VdpSelfTestProgress(((int Done, int Total) p) =>
			{
				seen++;
				if (p.Done >= 400)
				{
					cts.Cancel();
				}
			});
			Stopwatch stopwatch = Stopwatch.StartNew();
			VdpResult vdpResult2 = VdpEngine.Build(BuildVdpJob(text3), progress, cts.Token);
			VdpCheck(vdpResult2.Cancelled && seen >= 1 && !File.Exists(text3) && !File.Exists(text3 + ".part"), $"a 4000-record export was stopped after {seen} progress report(s) in {stopwatch.ElapsedMilliseconds} ms — no PDF and no half-file left", vdpResult2.Error);
			_suppress = true;
			VdpCountBox.Value = 300.0;
			_suppress = false;
			int last = 0;
			int total = 0;
			VdpResult vdpResult3 = VdpEngine.Build(BuildVdpJob(text3), new VdpSelfTestProgress(((int Done, int Total) p) =>
			{
				(last, total) = p;
			}));
			int ok2;
			if (vdpResult3.Ok && vdpResult3.Pages == 300 && last == 300 && total == 300)
			{
				VdpReport report = vdpResult3.Report;
				if (report != null && report.Clean)
				{
					ok2 = (File.Exists(text3) ? 1 : 0);
					goto IL_0580;
				}
			}
			ok2 = 0;
			goto IL_0580;
			IL_0580:
			VdpCheck((byte)ok2 != 0, "a 300-record run finishes: 300 pages, progress reached 300 of 300, a clean report", vdpResult3.Error ?? $"{last}/{total}");
		}
		finally
		{
			if (cts != null)
			{
				((IDisposable)cts).Dispose();
			}
		}
	}

	public MainWindow()
	{
		//IL_0485: Unknown result type (might be due to invalid IL or missing references)
		//IL_048f: Expected Obj, but got Unknown
		Phase("xaml", () =>
		{
			InitializeComponent();
			WindowFit.Apply(this);
		});
		GlobalFontSettings.UseWindowsFontsUnderWindows = true;
		FillSheetCombo(3);
		_landscape = true;
		Phase("wire", () =>
		{
			WireEvents();
			SetActiveUnit(LengthUnit.Millimeter);
			SetActiveOrientation(landscape: true);
			SetActiveSides(duplex: false);
			UpdateUnitLabels();
		});
		_ready = true;
		Phase("tabs", UpdateModeTabs);
		Phase("recent", RefreshRecentMenu);
		Phase("plate", PlateWire);
		Phase("press", PressWire);
		Phase("licence", ApplyEntitlements);
		App.LicenseChanged += () =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				using (UiActivity.Mark("licence.apply"))
				{
					ApplyEntitlements();
				}
			}), Array.Empty<object>());
		};
		IsVisibleChanged += (object _, DependencyPropertyChangedEventArgs _) =>
		{
			FreezeWatch.MainVisible = IsVisible;
		};
	}

	private static void Phase(string name, Action work)
	{
		UiActivity.Step("mw." + name, work);
	}

	private void UpdateLicensePill()
	{
		LicenseInfo license = App.License;
		int num = ((!(license.ExpiryUtc == default(DateTime))) ? Math.Max(0, (int)Math.Ceiling((license.ExpiryUtc - DateTime.UtcNow).TotalDays)) : 0);
		string text = null;
		bool danger = false;
		if (license.State == LicenseState.Demo)
		{
			if (num > 0)
			{
				text = "Trial — " + Day(num) + " left";
			}
			else
			{
				text = "License expired — Renew";
				danger = true;
			}
		}
		else if (license.State == LicenseState.Active && license.DaysLeft <= 7)
		{
			text = "Expires in " + Day(license.DaysLeft);
			danger = license.DaysLeft <= 2;
		}
		LicensePill.Visibility = ((text == null) ? Visibility.Collapsed : Visibility.Visible);
		if (text != null)
		{
			LicensePill.Content = text;
			PaintLicensePill(danger);
		}
		FitToolbar();
		static string Day(int n)
		{
			if (n != 1)
			{
				return n + " days";
			}
			return "1 day";
		}
	}

	private void PaintLicensePill(bool danger)
	{
		System.Windows.Media.Color color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(danger ? "#FBE7E7" : "#FDF3DF");
		System.Windows.Media.Color color2 = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(danger ? "#F0C8C8" : "#F0DDB4");
		System.Windows.Media.Color color3 = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(danger ? "#A32D2D" : "#854F0B");
		LicensePill.Background = new SolidColorBrush(color);
		LicensePill.BorderBrush = new SolidColorBrush(color2);
		LicensePill.Foreground = new SolidColorBrush(color3);
		LicensePill.FontWeight = FontWeights.Medium;
	}

	private void ApplyEntitlements()
	{
		UpdateLicensePill();
		LicenseInfo lic = App.License;
		Gate(TabNup, "nup");
		Gate(TabCut, "cutstack");
		Gate(TabBooklet, "booklet");
		Gate(TabGangUp, "dutchcut");
		Gate(TabGang, "gangup");
		Gate(TabVdp, "vdp");
		Gate(TabDieline, "dieline");
		Gate(TabAiFix, "aifix");
		Gate(TabBorder, "borderfit");
		Gate(TabEstimate, "estimate");
		Gate(TabPdf, "pdftool");
		Gate(TabShrink, "shrink");
		Gate(TabSideBind, "sidebind");
		Gate(TabPlate, "plate");
		Gate(TabPressCheck, "presscheck");
		Gate(TabPdfEdit, "pdfedit");
		LicenseState state = lic.State;
		bool flag = (uint)(state - 1) <= 1u;
		bool flag2 = !flag || lic.HasFeature("chat");
		TabChat.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		TabPrintDesk.Visibility = ((!PrintDesk.Allowed) ? Visibility.Collapsed : Visibility.Visible);
		if ((_vdpMode && TabVdp.Visibility != Visibility.Visible) || (_gangMode && TabGang.Visibility != Visibility.Visible) || (_dlMode && TabDieline.Visibility != Visibility.Visible) || (_afMode && TabAiFix.Visibility != Visibility.Visible) || (_bfMode && TabBorder.Visibility != Visibility.Visible) || (_estMode && TabEstimate.Visibility != Visibility.Visible) || (_pdfMode && TabPdf.Visibility != Visibility.Visible) || (_shMode && TabShrink.Visibility != Visibility.Visible) || (_sbMode && TabSideBind.Visibility != Visibility.Visible) || (_plMode && TabPlate.Visibility != Visibility.Visible) || (_pcMode && TabPressCheck.Visibility != Visibility.Visible) || (_peMode && TabPdfEdit.Visibility != Visibility.Visible) || (ImposeTab && CurrentSingleTab().Visibility != Visibility.Visible))
		{
			if (TabNup.Visibility == Visibility.Visible)
			{
				SetMode(LayoutMode.NUp);
			}
			else if (TabCut.Visibility == Visibility.Visible)
			{
				SetMode(LayoutMode.CutStack);
			}
			else if (TabBooklet.Visibility == Visibility.Visible)
			{
				SetMode(LayoutMode.SaddleStitch);
			}
			else if (TabGangUp.Visibility == Visibility.Visible)
			{
				SetMode(LayoutMode.GangUp);
			}
			else if (TabGang.Visibility == Visibility.Visible)
			{
				SetGangMode(on: true);
			}
			else if (TabVdp.Visibility == Visibility.Visible)
			{
				SetVdpMode(on: true);
			}
			else if (TabDieline.Visibility == Visibility.Visible)
			{
				SetDielineMode(on: true);
			}
			else if (TabAiFix.Visibility == Visibility.Visible)
			{
				SetAiFixMode(on: true);
			}
			else if (TabBorder.Visibility == Visibility.Visible)
			{
				SetBorderMode(on: true);
			}
			else if (TabEstimate.Visibility == Visibility.Visible)
			{
				SetEstimateMode(on: true);
			}
		}
		void Gate(FrameworkElement tab, string id)
		{
			tab.Visibility = ((!PresetRunner.LicenceAllows(lic, id)) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private FrameworkElement CurrentSingleTab()
	{
		return _mode switch
		{
			LayoutMode.CutStack => (FrameworkElement)TabCut, 
			LayoutMode.SaddleStitch => TabBooklet, 
			LayoutMode.GangUp => TabGangUp, 
			_ => TabNup, 
		};
	}

	private void WireEvents()
	{
		OpenBtn.Click += (object _, RoutedEventArgs _) =>
		{
			OpenPdf();
		};
		ExportBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ExportPdf();
		};
		PrevBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (_bfMode)
			{
				BfSelect(_bfSelected - 1);
			}
			else if (_sbMode)
			{
				SbSelect(_sbSel - ((!_sb.Duplex) ? 1 : 2));
			}
			else
			{
				ShowView(_currentView - 1);
			}
		};
		NextBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (_bfMode)
			{
				BfSelect(_bfSelected + 1);
			}
			else if (_sbMode)
			{
				SbSelect(_sbSel + ((!_sb.Duplex) ? 1 : 2));
			}
			else
			{
				ShowView(_currentView + 1);
			}
		};
		ZoomInBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetZoom(_zoom * 1.25);
		};
		ZoomOutBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetZoom(_zoom / 1.25);
		};
		FitBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ZoomToFit();
		};
		RowsBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		ColsBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		GapBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		MarginBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		CopiesBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		ResizeCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			OnResizeToggle();
		};
		ResizeCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			OnResizeToggle();
		};
		ApplyResizeBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ApplyResize();
		};
		KeyDown += OnKeyDown;
		PreviewScroll.PreviewMouseWheel += OnPreviewWheel;
		PreviewScroll.PreviewMouseDown += OnPreviewMouseDown;
		PreviewScroll.PreviewMouseMove += OnPreviewMouseMove;
		PreviewScroll.PreviewMouseUp += OnPreviewMouseUp;
		PreviewScroll.ScrollChanged += (object _, ScrollChangedEventArgs _) =>
		{
			StripOnScroll();
		};
		CustomWBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		CustomHBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		SheetCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			OnSheetSelectionChanged();
		};
		SaveSheetBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SaveSheetSize();
		};
		RemoveSheetBtn.Click += (object _, RoutedEventArgs _) =>
		{
			RemoveSheetSize();
		};
		SheetNameBox.KeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				SaveSheetSize();
				e.Handled = true;
			}
		};
		WireMarks();
		WireLayout84();
		WirePageSteps();
		try
		{
			DieMarksCheck.IsChecked = AppSettingsStore.Load().DieMarks;
		}
		catch
		{
		}
		DieMarksCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			DieMarksChanged();
		};
		DieMarksCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			DieMarksChanged();
		};
		CreepBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		TumbleCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		TumbleCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		PressXBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		PressYBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		PressRotBox.ValueChanged += (object? _, EventArgs _) =>
		{
			ScheduleRecompute();
		};
		PressTargetCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			Recompute();
		};
		ViewSingleBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPreviewStrip(all: false);
		};
		ViewAllBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetPreviewStrip(all: true);
		};
		AppSettings appSettings = AppSettingsStore.Load();
		_ovShow = appSettings.ShowPageNumbers;
		_ovScale = Math.Clamp(appSettings.PageNumberScale, 0.5, 3.0);
		_suppress = true;
		OvShowCheck.IsChecked = _ovShow;
		OvScaleBox.Value = Math.Round(_ovScale * 100.0);
		_suppress = false;
		OvShowCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			OverlayPrefsChanged();
		};
		OvShowCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			OverlayPrefsChanged();
		};
		OvScaleBox.ValueChanged += (object? _, EventArgs _) =>
		{
			OverlayPrefsChanged();
		};
		OrientPortrait.Click += (object _, RoutedEventArgs _) =>
		{
			SetOrientation(landscape: false);
		};
		OrientLandscape.Click += (object _, RoutedEventArgs _) =>
		{
			SetOrientation(landscape: true);
		};
		SidesSimplex.Click += (object _, RoutedEventArgs _) =>
		{
			SetSides(duplex: false);
		};
		SidesDuplex.Click += (object _, RoutedEventArgs _) =>
		{
			SetSides(duplex: true);
		};
		GlobalBtn.Click += (object _, RoutedEventArgs _) =>
		{
			ToggleGlobalPopup();
		};
		TopBar.SizeChanged += (object _, SizeChangedEventArgs _) =>
		{
			FitToolbar();
		};
		GlobalPanel.CloseRequested += () =>
		{
			GlobalPopup.IsOpen = false;
		};
		GlobalPanel.HotFoldersRequested += () =>
		{
			GlobalPopup.IsOpen = false;
			OpenHotFolders();
		};
		GlobalPanel.BatchRequested += () =>
		{
			GlobalPopup.IsOpen = false;
			OpenBatch();
		};
		GlobalPopup.Opened += (object? _, EventArgs _) =>
		{
			AppSettings appSettings2 = AppSettingsStore.Load();
			_suppress = true;
			FnPrefixBox.Text = appSettings2.FilePrefix;
			FnSuffixBox.Text = appSettings2.FileSuffix;
			_suppress = false;
			FnUpdateExample();
		};
		FnPrefixBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			FnSave();
		};
		FnSuffixBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			FnSave();
		};
		MenuOpen.Click += (object _, RoutedEventArgs _) =>
		{
			OpenPdf();
		};
		MenuExport.Click += (object _, RoutedEventArgs _) =>
		{
			ExportPdf();
		};
		MenuBatch.Click += (object _, RoutedEventArgs _) =>
		{
			OpenBatch();
		};
		MenuHotFolders.Click += (object _, RoutedEventArgs _) =>
		{
			OpenHotFolders();
		};
		MenuClose.Click += (object _, RoutedEventArgs _) =>
		{
			CloseFile();
		};
		MenuExit.Click += (object _, RoutedEventArgs _) =>
		{
			App.ExitNow();
		};
		StateChanged += (object? _, EventArgs _) =>
		{
			if (WindowState == WindowState.Minimized)
			{
				HideToTray();
			}
		};
		Closed += (object? _, EventArgs _) =>
		{
			DropWorkCopy();
		};
		Closing += (object? _, CancelEventArgs e) =>
		{
			if (!App.Exiting)
			{
				AppSettings appSettings2 = AppSettingsStore.Load();
				if (appSettings2.KeepInTray && appSettings2.ChatEnabled && ChatHub.Allowed)
				{
					e.Cancel = true;
					HideToTray();
				}
			}
		};
		MenuAboutApp.Click += (object _, RoutedEventArgs _) =>
		{
			AboutWindow aboutWindow = new AboutWindow();
			aboutWindow.Owner = this;
			aboutWindow.ShowDialog();
		};
		MenuAiPacks.Click += (object _, RoutedEventArgs _) =>
		{
			EnginePacksWindow enginePacksWindow = new EnginePacksWindow();
			enginePacksWindow.Owner = this;
			enginePacksWindow.ShowDialog();
		};
		MenuCheckUpdates.Click += (object _, RoutedEventArgs _) =>
		{
			UpdateWindow updateWindow = new UpdateWindow();
			updateWindow.Owner = this;
			updateWindow.ShowDialog();
		};
		MenuLicenseInfo.Click += (object _, RoutedEventArgs _) =>
		{
			LicenseWindow licenseWindow = new LicenseWindow();
			licenseWindow.Owner = this;
			licenseWindow.ShowDialog();
		};
		MenuMyAccount.Click += (object _, RoutedEventArgs _) =>
		{
			App.OpenUrl("https://printji.in/impose/portal/");
		};
		LicensePill.Click += (object _, RoutedEventArgs _) =>
		{
			LicenseWindow licenseWindow = new LicenseWindow();
			licenseWindow.Owner = this;
			licenseWindow.ShowDialog();
		};
		MenuHelp.Click += (object _, RoutedEventArgs _) =>
		{
			HelpWindow.Open(this, CurrentHelpTopic());
		};
		MenuGuide.Click += (object _, RoutedEventArgs _) =>
		{
			GuideWindow.Open(this, GuideSlug());
		};
		MenuHelpLang.IsChecked = HelpText.Hi;
		MenuHelpLang.Click += (object _, RoutedEventArgs _) =>
		{
			HelpText.Lang = (MenuHelpLang.IsChecked ? "hi" : "en");
		};
		Loaded += (object _, RoutedEventArgs _) =>
		{
			HelpText.ApplyTips((DependencyObject)(object)this, "main");
			PaintModuleKeyHints();
		};
		HelpText.LangChanged += () =>
		{
			MenuHelpLang.IsChecked = HelpText.Hi;
			HelpText.ApplyTips((DependencyObject)(object)this, "main");
			PaintModuleKeyHints();
		};
		MenuReportProblem.Click += (object _, RoutedEventArgs _) =>
		{
			FeedbackWindow feedbackWindow = new FeedbackWindow(CurrentModuleId());
			feedbackWindow.Owner = this;
			feedbackWindow.ShowDialog();
		};
		MenuWhatSent.Click += (object _, RoutedEventArgs _) =>
		{
			PrivacyWindow privacyWindow = new PrivacyWindow();
			privacyWindow.Owner = this;
			privacyWindow.ShowDialog();
		};
		MenuRepair.Click += (object _, RoutedEventArgs _) =>
		{
			RepairKit.Ask(this);
		};
		MenuPreferences.Click += (object _, RoutedEventArgs _) =>
		{
			PreferencesWindow preferencesWindow = new PreferencesWindow();
			preferencesWindow.Owner = this;
			preferencesWindow.ShowDialog();
		};
		MenuPresets.Click += (object _, RoutedEventArgs _) =>
		{
			PresetsWindow presetsWindow = new PresetsWindow(this);
			presetsWindow.Owner = this;
			presetsWindow.ShowDialog();
		};
		MenuOpen.Icon = MIcon("\ue8e5");
		MenuClose.Icon = MIcon("\ue8bb");
		MenuExport.Icon = MIcon("\ue898");
		MenuExit.Icon = MIcon("\ue7e8");
		MenuPreferences.Icon = MIcon("\ue713");
		MenuRepair.Icon = MIcon("\ue90f");
		MenuThemeLight.Icon = MIcon("\ue706");
		MenuThemeDark.Icon = MIcon("\ue708");
		MenuAboutApp.Icon = MIcon("\ue946");
		MenuCheckUpdates.Icon = MIcon("\ue895");
		MenuLicenseInfo.Icon = MIcon("\ue72e");
		MenuMyAccount.Icon = MIcon("\ue774");
		PreviewKeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0022: Unknown result type (might be due to invalid IL or missing references)
			//IL_0028: Unknown result type (might be due to invalid IL or missing references)
			//IL_002a: Invalid comparison between Unknown and I4
			//IL_0031: Unknown result type (might be due to invalid IL or missing references)
			//IL_0038: Invalid comparison between Unknown and I4
			//IL_004c: Unknown result type (might be due to invalid IL or missing references)
			//IL_0053: Invalid comparison between Unknown and I4
			//IL_007f: Unknown result type (might be due to invalid IL or missing references)
			//IL_0086: Invalid comparison between Unknown and I4
			//IL_0067: Unknown result type (might be due to invalid IL or missing references)
			//IL_006e: Invalid comparison between Unknown and I4
			//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
			//IL_00ad: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b0: Unknown result type (might be due to invalid IL or missing references)
			//IL_00b2: Invalid comparison between Unknown and I4
			//IL_00f3: Unknown result type (might be due to invalid IL or missing references)
			//IL_00fa: Invalid comparison between Unknown and I4
			//IL_00cf: Unknown result type (might be due to invalid IL or missing references)
			//IL_00d6: Invalid comparison between Unknown and I4
			//IL_0143: Unknown result type (might be due to invalid IL or missing references)
			//IL_0148: Unknown result type (might be due to invalid IL or missing references)
			//IL_0149: Unknown result type (might be due to invalid IL or missing references)
			//IL_014c: Unknown result type (might be due to invalid IL or missing references)
			//IL_014e: Invalid comparison between Unknown and I4
			//IL_01d2: Unknown result type (might be due to invalid IL or missing references)
			//IL_01d7: Unknown result type (might be due to invalid IL or missing references)
			//IL_01d8: Unknown result type (might be due to invalid IL or missing references)
			//IL_01db: Unknown result type (might be due to invalid IL or missing references)
			//IL_01dd: Invalid comparison between Unknown and I4
			//IL_01a2: Unknown result type (might be due to invalid IL or missing references)
			//IL_01a9: Invalid comparison between Unknown and I4
			//IL_017e: Unknown result type (might be due to invalid IL or missing references)
			//IL_0185: Invalid comparison between Unknown and I4
			//IL_0201: Unknown result type (might be due to invalid IL or missing references)
			//IL_0208: Invalid comparison between Unknown and I4
			if (VdpKey(e))
			{
				e.Handled = true;
			}
			else if (ModuleKey(e))
			{
				e.Handled = true;
			}
			else
			{
				bool flag = (Keyboard.Modifiers & 2) > 0;
				if (flag && (int)e.Key == 58)
				{
					OpenPdf();
					e.Handled = true;
				}
				else if (flag && (int)e.Key == 48)
				{
					ExportPdf();
					e.Handled = true;
				}
				else if (flag && (int)e.Key == 66)
				{
					CloseFile();
					e.Handled = true;
				}
				else if ((int)e.Key == 90)
				{
					HelpWindow.Open(this, CurrentHelpTopic());
					e.Handled = true;
				}
				else
				{
					bool flag2 = _peMode;
					if (flag2)
					{
						Key key = e.Key;
						bool flag3 = key - 19 <= 1;
						flag2 = flag3;
					}
					if (flag2 && _pePath != null)
					{
						PeGoPage(_pePage + (((int)e.Key == 20) ? 1 : (-1)));
						e.Handled = true;
					}
					else if (_peMode && (int)e.Key == 32 && _peSel != null && !(e.OriginalSource is System.Windows.Controls.TextBox))
					{
						_peObjs.Remove(_peSel);
						PeSelect(null);
						PeRedraw();
						e.Handled = true;
					}
					else
					{
						flag2 = _bfMode;
						if (flag2)
						{
							Key key = e.Key;
							bool flag3 = key - 19 <= 1;
							flag2 = flag3;
						}
						if (flag2 && _bfItems.Count > 0 && !(e.OriginalSource is System.Windows.Controls.TextBox))
						{
							BfSelect(_bfSelected + (((int)e.Key == 20) ? 1 : (-1)));
							e.Handled = true;
						}
						else if (_bfMode && (int)e.Key == 13 && _bfPick != 0)
						{
							BfEndPick();
							StatusText.Text = "";
							e.Handled = true;
						}
						else
						{
							Key key = e.Key;
							flag2 = key - 19 <= 1;
							if (flag2 && ImposeTab && _viewCount > 0)
							{
								ShowView(_currentView + (((int)e.Key == 20) ? 1 : (-1)));
								e.Handled = true;
							}
						}
					}
				}
			}
		};
		MenuThemeLight.Click += (object _, RoutedEventArgs _) =>
		{
			PromptWindow.Info(this, "Theme", "Light and dark themes are coming soon.");
		};
		MenuThemeDark.Click += (object _, RoutedEventArgs _) =>
		{
			PromptWindow.Info(this, "Theme", "Light and dark themes are coming soon.");
		};
		UnitMm.Click += (object _, RoutedEventArgs _) =>
		{
			ChangeUnit(LengthUnit.Millimeter);
		};
		UnitCm.Click += (object _, RoutedEventArgs _) =>
		{
			ChangeUnit(LengthUnit.Centimeter);
		};
		UnitIn.Click += (object _, RoutedEventArgs _) =>
		{
			ChangeUnit(LengthUnit.Inch);
		};
		TabNup.Click += (object _, RoutedEventArgs _) =>
		{
			SetMode(LayoutMode.NUp);
		};
		TabCut.Click += (object _, RoutedEventArgs _) =>
		{
			SetMode(LayoutMode.CutStack);
		};
		TabBooklet.Click += (object _, RoutedEventArgs _) =>
		{
			SetMode(LayoutMode.SaddleStitch);
		};
		TabGangUp.Click += (object _, RoutedEventArgs _) =>
		{
			SetMode(LayoutMode.GangUp);
		};
		TabGang.Click += (object _, RoutedEventArgs _) =>
		{
			SetGangMode(on: true);
		};
		TabChat.Click += (object _, RoutedEventArgs _) =>
		{
			ChatHub.Open(this);
		};
		TabPrintDesk.Click += (object _, RoutedEventArgs _) =>
		{
			PrintDeskWindow.Open(this);
		};
		GangRotateCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		GangRotateCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		GangManualBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetGangAuto(auto: false);
		};
		GangAutoBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetGangAuto(auto: true);
		};
		GangAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			GangAddDesigns();
		};
		TabVdp.Click += (object _, RoutedEventArgs _) =>
		{
			SetVdpMode(on: true);
		};
		VdpNumberBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetVdpSource(csv: false);
		};
		VdpCsvBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetVdpSource(csv: true);
		};
		VdpCsvPickBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpPickCsv();
		};
		VdpTemplateBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpPickTemplate();
		};
		VdpTemplateClearBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpClearTemplate();
		};
		VdpOpenJobBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpPickJob();
		};
		VdpSaveJobBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpSaveJob();
		};
		VdpCheckBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpCheckData();
		};
		VdpExportBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpExport();
		};
		VdpAddTextBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpAddField("text");
		};
		VdpAddNumberBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpAddField("number");
		};
		VdpAddQrBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpAddField("qr");
		};
		VdpAddBarcodeBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpAddField("barcode");
		};
		VdpAddImageBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpAddField("image");
		};
		VdpPrevRecBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpRecBox.Value = Math.Max(1.0, (VdpRecBox.Value ?? 1.0) - 1.0);
		};
		VdpNextRecBtn.Click += (object _, RoutedEventArgs _) =>
		{
			VdpRecBox.Value = (VdpRecBox.Value ?? 1.0) + 1.0;
		};
		VdpRecBox.ValueChanged += (object? _, EventArgs _) =>
		{
			VdpSchedulePreview();
		};
		NumericBox[] array = new NumericBox[4] { VdpStartBox, VdpCountBox, VdpPadBox, VdpStepBox };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].ValueChanged += (object? _, EventArgs _) =>
			{
				VdpDataChanged();
			};
		}
		array = new NumericBox[2] { VdpPageWBox, VdpPageHBox };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].ValueChanged += (object? _, EventArgs _) =>
			{
				if (!_suppress && _vdpMode)
				{
					VdpDrawOverlay();
				}
				VdpSchedulePreview();
			};
		}
		VdpPrefixBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			VdpDataChanged();
		};
		VdpSuffixBox.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			VdpDataChanged();
		};
		TabDieline.Click += (object _, RoutedEventArgs _) =>
		{
			SetDielineMode(on: true);
		};
		DlBoxCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			DlBoxChanged();
		};
		DlCatalogBtn.Click += (object _, RoutedEventArgs _) =>
		{
			DlShowCatalog();
		};
		DlCatalogClose.Click += (object _, RoutedEventArgs _) =>
		{
			DlCatalog.Visibility = Visibility.Collapsed;
		};
		DlBox1.ValueChanged += (object? _, EventArgs _) =>
		{
			DielineSchedulePreview();
		};
		DlBox2.ValueChanged += (object? _, EventArgs _) =>
		{
			DielineSchedulePreview();
		};
		DlBox3.ValueChanged += (object? _, EventArgs _) =>
		{
			DielineSchedulePreview();
		};
		DlBoardBox.ValueChanged += (object? _, EventArgs _) =>
		{
			DielineSchedulePreview();
		};
		VdpSideFrontBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetVdpSide(back: false);
		};
		VdpSideBackBtn.Click += (object _, RoutedEventArgs _) =>
		{
			SetVdpSide(back: true);
		};
		FillSheetBtn.Click += (object _, RoutedEventArgs _) =>
		{
			FillSheet();
		};
		RotatePagesCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		RotatePagesCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			Recompute();
		};
		UpdateService.UpdateReady += (string v, string[] _) =>
		{
			((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				if (App.ShuttingDown)
				{
					return;
				}
				using (UiActivity.Mark("update.ready"))
				{
					UpdatePill.Content = "⟳  Restart to update " + v;
					if (UpdatePill.Visibility != Visibility.Visible)
					{
						if (_updateAskedUtc == DateTime.MinValue)
						{
							_updateAskedUtc = DateTime.UtcNow;
						}
						UpdatePill.Visibility = Visibility.Visible;
						StatusText.Text = "Version " + v + " is downloaded and ready — click “Restart to update” (top right) whenever you like.";
					}
					FitToolbar();
					if (!_updatePrompted && (DateTime.UtcNow - _openedUtc).TotalSeconds < 120.0)
					{
						_updatePrompted = true;
						if (PromptWindow.Ask(this, "PrintJi " + v + " is ready", "The new version is downloaded and waiting.\n\nUpdate now? The app restarts in a few seconds. Choose Later to keep working — the “Restart to update” button stays in the toolbar, and the update applies on your next start anyway.", "Update now", "Later"))
						{
							UpdateService.RestartToUpdate();
						}
					}
				}
			}), Array.Empty<object>());
		};
		Activated += (object? _, EventArgs _) =>
		{
			if (!_updateAsking && !App.ShuttingDown && UpdatePill.Visibility == Visibility.Visible && !LongJobRunning && !((DateTime.UtcNow - _updateAskedUtc).TotalHours < 24.0))
			{
				_updateAsking = true;
				_updateAskedUtc = DateTime.UtcNow;
				((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
				{
					try
					{
						if (!App.ShuttingDown && IsVisible && !LongJobRunning && PromptWindow.Ask(this, "An update has been waiting since yesterday", "The new version of PrintJi is downloaded and ready.\n\nUpdate now? The app restarts in a few seconds. Choose Later to keep working — you will be asked again tomorrow.", "Update now", "Later"))
						{
							UpdateService.RestartToUpdate();
						}
					}
					finally
					{
						_updateAsking = false;
					}
				}), (DispatcherPriority)2, Array.Empty<object>());
			}
		};
		UpdatePill.Click += (object _, RoutedEventArgs _) =>
		{
			if (PromptWindow.Ask(this, "Update ready", "Restart PrintJi now to finish the update?\n\nThe app closes and reopens on the new version in a few seconds.", "Restart now", "Cancel"))
			{
				UpdateService.RestartToUpdate();
			}
		};
		TabAiFix.Click += (object _, RoutedEventArgs _) =>
		{
			SetAiFixMode(on: true);
		};
		PdfWire();
		ShrinkWire();
		SideBindWire();
		PeWire();
		VdpRepeatBox.ValueChanged += (object? _, EventArgs _) =>
		{
			VdpDataChanged();
		};
		VdpFromBox.ValueChanged += (object? _, EventArgs _) =>
		{
			VdpSchedulePreview();
		};
		VdpToBox.ValueChanged += (object? _, EventArgs _) =>
		{
			VdpSchedulePreview();
		};
		AfAddBtn.Click += (object _, RoutedEventArgs _) =>
		{
			AfAddFiles();
		};
		AfModeFill.Click += (object _, RoutedEventArgs _) =>
		{
			AfSetFitMode("fill");
		};
		AfModeFit.Click += (object _, RoutedEventArgs _) =>
		{
			AfSetFitMode("fit");
		};
		AfModeStretch.Click += (object _, RoutedEventArgs _) =>
		{
			AfSetFitMode("stretch");
		};
		(string, double, double)[] afPresets = AfPresets;
		for (int num = 0; num < afPresets.Length; num++)
		{
			(string, double, double) tuple = afPresets[num];
			AfPresetCombo.Items.Add(tuple.Item1);
		}
		AfPresetCombo.Items.Add("Custom size");
		AfPresetCombo.SelectedIndex = 3;
		AfPresetCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			AfApplyPreset();
		};
		AfSwapBtn.Click += (object _, RoutedEventArgs _) =>
		{
			AfSwapSize();
		};
		AfWBox.ValueChanged += (object? _, EventArgs _) =>
		{
			AfSizeEdited();
		};
		AfHBox.ValueChanged += (object? _, EventArgs _) =>
		{
			AfSizeEdited();
		};
		AfBleedBox.ValueChanged += (object? _, EventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfDpiBox.ValueChanged += (object? _, EventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfSharpenCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			System.Windows.Controls.CheckBox afDenoiseCheck = AfDenoiseCheck;
			bool? isChecked = (AfCrispCheck.IsChecked = true);
			afDenoiseCheck.IsChecked = isChecked;
			AfSchedulePreview();
		};
		AfSharpenCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			System.Windows.Controls.CheckBox afDenoiseCheck = AfDenoiseCheck;
			bool? isChecked = (AfCrispCheck.IsChecked = false);
			afDenoiseCheck.IsChecked = isChecked;
			AfSchedulePreview();
		};
		AfDenoiseCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfDenoiseCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfCleanCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfAutoColorCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfAutoColorCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfFaceCheck.Checked += async (object _, RoutedEventArgs _) =>
		{
			if (!AiFixEngine.FaceAvailable)
			{
				if (!PromptWindow.Ask(this, "Face restore — one-time download", "The AI face-restore pack (~300 MB) downloads once and then works offline.\n\nBlurred ID, passport and wedding photos get clean, natural faces.\n\nDownload now?", "Download", "Not now"))
				{
					AfFaceCheck.IsChecked = false;
					return;
				}
				AfFaceCheck.IsEnabled = false;
				(bool, string) tuple2 = await AiFixEngine.EnsureFaceAsync(new Progress<string>((string s) =>
				{
					StatusText.Text = s;
				}));
				AfFaceCheck.IsEnabled = true;
				if (!tuple2.Item1)
				{
					AfFaceCheck.IsChecked = false;
					StatusText.Text = "Face pack: " + tuple2.Item2;
					return;
				}
				StatusText.Text = "Face restore ready — it now runs on every photo with this box ticked.";
			}
			AfSchedulePreview();
		};
		AfFaceCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfSrCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			EnsureSrTool();
		};
		AfSrModelCombo.Items.Add("Auto — smart pick per image (recommended)");
		AfSrModelCombo.Items.Add("Photo — photographic detail");
		AfSrModelCombo.Items.Add("Poster / flat art — razor-crisp edges");
		AfSrModelCombo.SelectedIndex = 0;
		AfCmykCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfCmykCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfProofCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfProofCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfAddFolderBtn.Click += (object _, RoutedEventArgs _) =>
		{
			AfAddFolder();
		};
		System.Windows.Controls.CheckBox[] array2 = new System.Windows.Controls.CheckBox[7] { AfDeskewCheck, AfPerspectiveCheck, AfDustCheck, AfDescreenCheck, AfCutoutCheck, AfRichBlackCheck, AfSkinGuardCheck };
		foreach (System.Windows.Controls.CheckBox obj2 in array2)
		{
			obj2.Checked += (object _, RoutedEventArgs _) =>
			{
				AfSchedulePreview();
			};
			obj2.Unchecked += (object _, RoutedEventArgs _) =>
			{
				AfSchedulePreview();
			};
		}
		AfDescreenCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			if (AfDescreenCheck.IsChecked == true)
			{
				AfSchedulePreview();
			}
		};
		AfInkCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			AfSchedulePreview();
		};
		AfCutoutCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			AfCutoutBgPicked();
		};
		AfPaletteCheck.Checked += (object _, RoutedEventArgs _) =>
		{
			UpdatePaletteVisibility();
		};
		AfPaletteCheck.Unchecked += (object _, RoutedEventArgs _) =>
		{
			UpdatePaletteVisibility();
		};
		AllowDrop = true;
		PreviewDragOver += (object _, System.Windows.DragEventArgs e) =>
		{
			e.Effects = (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) ? System.Windows.DragDropEffects.Copy : System.Windows.DragDropEffects.None);
			e.Handled = true;
		};
		Drop += OnFileDrop;
		HomeWire();
		BfWire();
		Dl3DBtn.Click += (object _, RoutedEventArgs _) =>
		{
			OpenBox3D();
		};
		DlStudioBtn.Click += (object _, RoutedEventArgs _) =>
		{
			OpenStudio();
		};
		HookDimChip(DlDim1, DlBox1);
		HookDimChip(DlDim2, DlBox2);
		HookDimChip(DlDim3, DlBox3);
		TabEstimate.Click += (object _, RoutedEventArgs _) =>
		{
			SetEstimateMode(on: true);
		};
		double[] gsmOptions = EstimateMath.GsmOptions;
		for (int num = 0; num < gsmOptions.Length; num++)
		{
			double num2 = gsmOptions[num];
			EstGsmCombo.Items.Add(num2.ToString("0"));
			EstCoverGsm.Items.Add(num2.ToString("0"));
			EstBoxGsm.Items.Add(num2.ToString("0"));
		}
		EstGsmCombo.SelectedItem = "130";
		EstCoverGsm.SelectedItem = "300";
		EstBoxGsm.SelectedItem = "300";
		EstProdCat.Click += (object _, RoutedEventArgs _) =>
		{
			EstSeg(EstProdCat, new Wpf.Ui.Controls.Button[1] { EstProdBox });
		};
		EstProdBox.Click += (object _, RoutedEventArgs _) =>
		{
			EstSeg(EstProdBox, new Wpf.Ui.Controls.Button[1] { EstProdCat });
		};
		EstCol4.Click += (object _, RoutedEventArgs _) =>
		{
			EstSeg(EstCol4, new Wpf.Ui.Controls.Button[2] { EstCol2, EstCol1 });
		};
		EstCol2.Click += (object _, RoutedEventArgs _) =>
		{
			EstSeg(EstCol2, new Wpf.Ui.Controls.Button[2] { EstCol4, EstCol1 });
		};
		EstCol1.Click += (object _, RoutedEventArgs _) =>
		{
			EstSeg(EstCol1, new Wpf.Ui.Controls.Button[2] { EstCol4, EstCol2 });
		};
		EstBindPin.Click += (object _, RoutedEventArgs _) =>
		{
			EstSeg(EstBindPin, new Wpf.Ui.Controls.Button[1] { EstBindPerfect });
		};
		EstBindPerfect.Click += (object _, RoutedEventArgs _) =>
		{
			EstSeg(EstBindPerfect, new Wpf.Ui.Controls.Button[1] { EstBindPin });
		};
		EstCatSize.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			EstPageCustom.Visibility = ((EstCatSize.SelectedIndex != 3) ? Visibility.Collapsed : Visibility.Visible);
			EstScheduleRecompute();
		};
		EstCoverCombo.SelectionChanged += (object _, SelectionChangedEventArgs _) =>
		{
			EstCoverPanel.Visibility = ((EstCoverCombo.SelectedIndex != 1) ? Visibility.Collapsed : Visibility.Visible);
			EstScheduleRecompute();
		};
		string[] array3 = new string[3] { "Art Paper", "Sunshine", "Art Card" };
		foreach (string newItem in array3)
		{
			EstInnerBrand.Items.Add(newItem);
			EstCoverBrand.Items.Add(newItem);
		}
		EstInnerBrand.SelectedItem = "Sunshine";
		EstCoverBrand.SelectedItem = "Art Paper";
		array = new NumericBox[10] { EstPageW, EstPageH, EstPagesBox, EstQtyBox, EstWastageBox, EstBlankW, EstBlankH, EstBoxQty, EstBoxWastage, EstDesignBox };
		for (int num = 0; num < array.Length; num++)
		{
			array[num].ValueChanged += (object? _, EventArgs _) =>
			{
				EstScheduleRecompute();
			};
		}
		System.Windows.Controls.ComboBox[] array4 = new System.Windows.Controls.ComboBox[5] { EstGsmCombo, EstCoverGsm, EstBoxGsm, EstInnerBrand, EstCoverBrand };
		for (int num = 0; num < array4.Length; num++)
		{
			array4[num].SelectionChanged += (object _, SelectionChangedEventArgs _) =>
			{
				EstScheduleRecompute();
			};
		}
		array2 = new System.Windows.Controls.CheckBox[10] { EstCoverLam, EstLamCheck, EstPhPrint, EstPhLam, EstPhCoat, EstPhEmboss, EstPhLeaf, EstPhDieMake, EstPhDieCut, EstPhPaste };
		foreach (System.Windows.Controls.CheckBox obj3 in array2)
		{
			obj3.Checked += (object _, RoutedEventArgs _) =>
			{
				EstScheduleRecompute();
			};
			obj3.Unchecked += (object _, RoutedEventArgs _) =>
			{
				EstScheduleRecompute();
			};
		}
		EstDesignNote.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			EstScheduleRecompute();
		};
		EstCustomW.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			EstScheduleRecompute();
		};
		EstCustomH.TextChanged += (object _, TextChangedEventArgs _) =>
		{
			EstScheduleRecompute();
		};
		EstSaveBtn.Click += (object _, RoutedEventArgs _) =>
		{
			EstSaveQuote();
		};
		EstLoadBtn.Click += (object _, RoutedEventArgs _) =>
		{
			EstSetEasy(easy: false);
			EstLoadSelectedQuote();
		};
		EstRestoreBtn.Click += (object _, RoutedEventArgs _) =>
		{
			EstRestoreCloud();
		};
		EstModeEasy.Click += (object _, RoutedEventArgs _) =>
		{
			EstSetEasy(easy: true);
		};
		EstModeExpert.Click += (object _, RoutedEventArgs _) =>
		{
			EstSetEasy(easy: false);
		};
		EstRatesBtn.Click += (object _, RoutedEventArgs _) =>
		{
			if (new RatesWindow(_estRates)
			{
				Owner = this
			}.ShowDialog() == true)
			{
				_estRates = EstimateStore.LoadRates();
				EstScheduleRecompute();
			}
		};
		void EstSeg(Wpf.Ui.Controls.Button on, params Wpf.Ui.Controls.Button[] off)
		{
			on.Appearance = ControlAppearance.Primary;
			for (int i = 0; i < off.Length; i++)
			{
				off[i].Appearance = ControlAppearance.Secondary;
			}
			EstScheduleRecompute();
		}
		void FnSave()
		{
			if (!_suppress)
			{
				AppSettings appSettings2 = AppSettingsStore.Load();
				appSettings2.FilePrefix = FnClean(FnPrefixBox.Text);
				appSettings2.FileSuffix = FnClean(FnSuffixBox.Text);
				AppSettingsStore.Save(appSettings2);
				FnUpdateExample();
			}
		}
		static System.Windows.Controls.TextBlock MIcon(string glyph)
		{
			return new System.Windows.Controls.TextBlock
			{
				Text = glyph,
				FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
				FontSize = 13.5,
				VerticalAlignment = VerticalAlignment.Center
			};
		}
	}

	private void OpenStudio()
	{
		int selectedIndex = DlBoxCombo.SelectedIndex;
		if (selectedIndex >= 0 && selectedIndex < _dlBoxes.Count)
		{
			DielineBox dielineBox = _dlBoxes[selectedIndex];
			StudioWindow studioWindow = new StudioWindow(dielineBox.Key, dielineBox.Label, DlBox1.Value ?? 100.0, DlBox2.Value ?? 100.0, DlBox3.Value ?? 100.0, dielineBox.Labels, DlBoard());
			studioWindow.Owner = this;
			studioWindow.Show();
		}
	}

	private void OpenBox3D()
	{
		double lengthMm = DlBox1.Value ?? 100.0;
		double widthMm = DlBox2.Value ?? 100.0;
		double heightMm = DlBox3.Value ?? 100.0;
		int selectedIndex = DlBoxCombo.SelectedIndex;
		DielineBox dielineBox = ((selectedIndex >= 0 && selectedIndex < _dlBoxes.Count) ? _dlBoxes[selectedIndex] : null);
		Box3DWindow box3DWindow = new Box3DWindow(dielineBox?.Key ?? "", dielineBox?.Label ?? "", dielineBox?.Tag ?? "", lengthMm, widthMm, heightMm);
		box3DWindow.Owner = this;
		box3DWindow.Show();
	}

	private void DieMarksChanged()
	{
		bool valueOrDefault = DieMarksCheck.IsChecked == true;
		if (!PromptWindow.Headless)
		{
			try
			{
				AppSettings appSettings = AppSettingsStore.Load();
				if (appSettings.DieMarks != valueOrDefault)
				{
					appSettings.DieMarks = valueOrDefault;
					AppSettingsStore.Save(appSettings);
				}
			}
			catch
			{
			}
		}
		Recompute();
	}

	private void FillSheet()
	{
		if (_sourceForm == null)
		{
			StatusText.Text = "Open a PDF first.";
			return;
		}
		ImpositionSettings impositionSettings = BuildSettings();
		if (impositionSettings.DieCutMarks && (_mode == LayoutMode.NUp || _mode == LayoutMode.CutStack))
		{
			(int, int, bool, int) tuple = ImpositionEngine.BestDieGrid(_sourceForm, impositionSettings);
			if (tuple.Item4 == 0)
			{
				StatusText.Text = "Nothing fits — the page is larger than the sheet.";
				return;
			}
			_suppress = true;
			RowsBox.Value = tuple.Item1;
			ColsBox.Value = tuple.Item2;
			RotatePagesCheck.IsChecked = tuple.Item3;
			if (_pageCount > 0 && _pageCount <= 2)
			{
				CopiesBox.Value = tuple.Item4;
			}
			_suppress = false;
			int num = tuple.Item1 * tuple.Item2 - tuple.Item4;
			StatusText.Text = $"Fill sheet: {tuple.Item1} × {tuple.Item2} = {tuple.Item4}-up" + (tuple.Item3 ? "  (pages turned 90°)" : "") + ((num > 0) ? $"  ·  {num} corner slot(s) left empty for the die-cutter marks" : "");
			Recompute();
			return;
		}
		double num2 = Units.MmToPt(impositionSettings.SheetWidthMm);
		double num3 = Units.MmToPt(impositionSettings.SheetHeightMm);
		if (impositionSettings.Landscape && num2 < num3)
		{
			double num4 = num3;
			num3 = num2;
			num2 = num4;
		}
		double gap = Units.MmToPt(impositionSettings.GapMm);
		double num5 = Units.MmToPt(impositionSettings.MarginMm);
		_sourceForm.PageNumber = 1;
		double num6 = (impositionSettings.ResizeEnabled ? Units.MmToPt(impositionSettings.ResizeWidthMm) : Src.W(_sourceForm));
		double num7 = (impositionSettings.ResizeEnabled ? Units.MmToPt(impositionSettings.ResizeHeightMm) : Src.H(_sourceForm));
		double uw = Math.Max(0.0, num2 - 2.0 * num5);
		double uh = Math.Max(0.0, num3 - 2.0 * num5);
		(int, int) tuple2 = Fit(num6, num7);
		(int, int) tuple3 = Fit(num7, num6);
		int num8 = Math.Max(0, tuple2.Item1) * Math.Max(0, tuple2.Item2);
		int num9 = Math.Max(0, tuple3.Item1) * Math.Max(0, tuple3.Item2);
		if (num8 == 0 && num9 == 0)
		{
			StatusText.Text = "Nothing fits — the page is larger than the sheet.";
			return;
		}
		bool flag = num9 > num8;
		(int, int) tuple4 = (flag ? tuple3 : tuple2);
		_suppress = true;
		RowsBox.Value = Math.Max(1, tuple4.Item1);
		ColsBox.Value = Math.Max(1, tuple4.Item2);
		RotatePagesCheck.IsChecked = flag;
		if (_pageCount > 0 && _pageCount <= 2)
		{
			CopiesBox.Value = Math.Max(1, tuple4.Item1) * Math.Max(1, tuple4.Item2);
		}
		_suppress = false;
		StatusText.Text = $"Fill sheet: {tuple4.Item1} × {tuple4.Item2} = {Math.Max(num8, num9)}-up" + (flag ? "  (pages turned 90°)" : "");
		Recompute();
		(int Rows, int Cols) Fit(double w, double h)
		{
			return (Rows: (int)Math.Floor((uh + gap) / (h + gap)), Cols: (int)Math.Floor((uw + gap) / (w + gap)));
		}
	}

	private void HookDimChip(System.Windows.Controls.TextBox tb, NumericBox target)
	{
		tb.GotKeyboardFocus += (object _, KeyboardFocusChangedEventArgs _) =>
		{
			tb.SelectAll();
		};
		tb.LostFocus += (object _, RoutedEventArgs _) =>
		{
			CommitDimChip(tb, target);
		};
		tb.PreviewKeyDown += (object _, System.Windows.Input.KeyEventArgs e) =>
		{
			//IL_0001: Unknown result type (might be due to invalid IL or missing references)
			//IL_0007: Invalid comparison between Unknown and I4
			//IL_0029: Unknown result type (might be due to invalid IL or missing references)
			//IL_0030: Invalid comparison between Unknown and I4
			if ((int)e.Key == 6)
			{
				CommitDimChip(tb, target);
				e.Handled = true;
			}
			else if ((int)e.Key == 13)
			{
				RefreshDielineDimBar();
				Keyboard.ClearFocus();
				e.Handled = true;
			}
		};
		tb.PreviewTextInput += (object _, TextCompositionEventArgs e) =>
		{
			string text = e.Text;
			foreach (char c in text)
			{
				if (!char.IsDigit(c) && (c != '.' || tb.Text.Contains('.')))
				{
					e.Handled = true;
					break;
				}
			}
		};
	}

	private void CommitDimChip(System.Windows.Controls.TextBox tb, NumericBox target)
	{
		if (_dlDimSync)
		{
			return;
		}
		if (double.TryParse(tb.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out var result))
		{
			result = Math.Max(target.Minimum, Math.Min(target.Maximum, result));
			if (!target.Value.HasValue || Math.Abs(target.Value.Value - result) > 1E-09)
			{
				target.Value = result;
			}
		}
		_dlDimSync = true;
		tb.Text = (target.Value ?? target.Minimum).ToString("0.##", CultureInfo.InvariantCulture);
		_dlDimSync = false;
	}

	private void RefreshDielineDimBar()
	{
		_dlDimSync = true;
		DlDimLabel1.Text = DlLabel1.Text.Replace(" (mm)", "");
		DlDimLabel2.Text = DlLabel2.Text.Replace(" (mm)", "");
		DlDimLabel3.Text = DlLabel3.Text.Replace(" (mm)", "");
		if (!DlDim1.IsKeyboardFocused)
		{
			DlDim1.Text = fmt(DlBox1.Value);
		}
		if (!DlDim2.IsKeyboardFocused)
		{
			DlDim2.Text = fmt(DlBox2.Value);
		}
		if (!DlDim3.IsKeyboardFocused)
		{
			DlDim3.Text = fmt(DlBox3.Value);
		}
		_dlDimSync = false;
		static string fmt(double? d)
		{
			return d.GetValueOrDefault().ToString("0.##", CultureInfo.InvariantCulture);
		}
	}

	private void OnSheetSelectionChanged()
	{
		CustomPanel.Visibility = ((!IsCustomSelected()) ? Visibility.Collapsed : Visibility.Visible);
		RemoveSheetBtn.Visibility = ((SelectedSaved() == null) ? Visibility.Collapsed : Visibility.Visible);
		_fitOnNextRender = true;
		Recompute();
	}

	private void ToggleGlobalPopup()
	{
		//IL_0048: Unknown result type (might be due to invalid IL or missing references)
		//IL_004d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0052: Unknown result type (might be due to invalid IL or missing references)
		//IL_0084: Unknown result type (might be due to invalid IL or missing references)
		//IL_0089: Unknown result type (might be due to invalid IL or missing references)
		//IL_006e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0073: Unknown result type (might be due to invalid IL or missing references)
		//IL_0076: Unknown result type (might be due to invalid IL or missing references)
		//IL_0077: Unknown result type (might be due to invalid IL or missing references)
		//IL_007c: Unknown result type (might be due to invalid IL or missing references)
		if (GlobalPopup.IsOpen)
		{
			GlobalPopup.IsOpen = false;
			return;
		}
		double topDip = 120.0;
		try
		{
			Point val = GlobalBtn.PointToScreen(new Point(0.0, GlobalBtn.ActualHeight + 10.0));
			PresentationSource presentationSource = PresentationSource.FromVisual(this);
			if (presentationSource?.CompositionTarget != null)
			{
				Matrix transformFromDevice = presentationSource.CompositionTarget.TransformFromDevice;
				val = transformFromDevice.Transform(val);
			}
			double y = val.Y;
			Rect workArea = SystemParameters.WorkArea;
			topDip = y - workArea.Top;
		}
		catch
		{
		}
		GlobalPanel.PrepareToOpen(topDip);
		GlobalPopup.IsOpen = true;
	}

	private void OnResizeToggle()
	{
		bool valueOrDefault = ResizeCheck.IsChecked == true;
		ResizePanel.Visibility = ((!valueOrDefault) ? Visibility.Collapsed : Visibility.Visible);
		if (!valueOrDefault)
		{
			_resizeOn = false;
			Recompute();
		}
	}

	private void ApplyResize()
	{
		_resizeOn = ResizeCheck.IsChecked == true;
		_resizeWmm = Units.ToMm(ResizeWBox.Value ?? 1.0, _unit);
		_resizeHmm = Units.ToMm(ResizeHBox.Value ?? 1.0, _unit);
		Recompute();
	}

	private void OnKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
	{
		//IL_0001: Unknown result type (might be due to invalid IL or missing references)
		//IL_0008: Invalid comparison between Unknown and I4
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Invalid comparison between Unknown and I4
		if ((int)e.Key == 20)
		{
			ShowView(_currentView + 1);
			e.Handled = true;
		}
		else if ((int)e.Key == 19)
		{
			ShowView(_currentView - 1);
			e.Handled = true;
		}
	}

	private void OnPreviewWheel(object sender, MouseWheelEventArgs e)
	{
		//IL_000e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0013: Unknown result type (might be due to invalid IL or missing references)
		e.Handled = true;
		Point position = e.GetPosition(PreviewScroll);
		double zoom = _zoom;
		SetZoom(_zoom * ((e.Delta > 0) ? 1.15 : 0.8695652173913044));
		if (!(Math.Abs(_zoom - zoom) < 1E-09))
		{
			double num = _zoom / zoom;
			PreviewScroll.ScrollToHorizontalOffset(Math.Max(0.0, (PreviewScroll.HorizontalOffset + position.X) * num - position.X));
			PreviewScroll.ScrollToVerticalOffset(Math.Max(0.0, (PreviewScroll.VerticalOffset + position.Y) * num - position.Y));
		}
	}

	private static bool PanAllowedFrom(object src)
	{
		for (DependencyObject val = (DependencyObject)((src is DependencyObject) ? src : null); val != null; val = VisualTreeHelper.GetParent(val))
		{
			if (val is System.Windows.Controls.Primitives.ScrollBar)
			{
				return false;
			}
			if (val is System.Windows.Controls.CheckBox || val is Slider || val is System.Windows.Controls.TextBox || val is RepeatButton || val is Wpf.Ui.Controls.Button)
			{
				return false;
			}
			if (val is Border border && border.Tag is int)
			{
				return false;
			}
			if (val is FrameworkElement frameworkElement && frameworkElement.Tag is PdfEditObj)
			{
				return false;
			}
			FrameworkElement frameworkElement2 = val as FrameworkElement;
			bool flag = frameworkElement2 != null;
			if (flag)
			{
				object tag = frameworkElement2.Tag;
				bool flag2 = ((tag is VdpRow || tag is VdpGrip) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				return false;
			}
			if (!(val is Visual) && !(val is Visual3D))
			{
				break;
			}
		}
		return true;
	}

	private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
	{
		//IL_0060: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Unknown result type (might be due to invalid IL or missing references)
		bool flag = e.MiddleButton == MouseButtonState.Pressed;
		bool flag2 = e.ChangedButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed;
		if (!flag && !flag2)
		{
			return;
		}
		if (flag2 && _bfMode && _bfPick != 0 && BfPickAt(e))
		{
			e.Handled = true;
		}
		else if (PanAllowedFrom(e.OriginalSource))
		{
			_panStart = e.GetPosition(PreviewScroll);
			_panStartH = PreviewScroll.HorizontalOffset;
			_panStartV = PreviewScroll.VerticalOffset;
			if (flag)
			{
				_panning = true;
				PreviewScroll.Cursor = System.Windows.Input.Cursors.ScrollAll;
				PreviewScroll.CaptureMouse();
				e.Handled = true;
			}
			else
			{
				_panCandidate = true;
			}
		}
	}

	private void OnPreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
	{
		//IL_00a2: Unknown result type (might be due to invalid IL or missing references)
		//IL_00a7: Unknown result type (might be due to invalid IL or missing references)
		//IL_0023: Unknown result type (might be due to invalid IL or missing references)
		//IL_0028: Unknown result type (might be due to invalid IL or missing references)
		if (_panCandidate && !_panning && e.LeftButton == MouseButtonState.Pressed)
		{
			Point position = e.GetPosition(PreviewScroll);
			if (Math.Abs(position.X - _panStart.X) > 5.0 || Math.Abs(position.Y - _panStart.Y) > 5.0)
			{
				_panning = true;
				PreviewScroll.Cursor = System.Windows.Input.Cursors.Hand;
				PreviewScroll.CaptureMouse();
			}
		}
		if (_panning)
		{
			Point position2 = e.GetPosition(PreviewScroll);
			PreviewScroll.ScrollToHorizontalOffset(_panStartH - (position2.X - _panStart.X));
			PreviewScroll.ScrollToVerticalOffset(_panStartV - (position2.Y - _panStart.Y));
		}
	}

	private void OnPreviewMouseUp(object sender, MouseButtonEventArgs e)
	{
		_panCandidate = false;
		if (_panning && e.MiddleButton == MouseButtonState.Released && e.LeftButton == MouseButtonState.Released)
		{
			_panning = false;
			PreviewScroll.ReleaseMouseCapture();
			PreviewScroll.Cursor = System.Windows.Input.Cursors.Arrow;
		}
	}

	private void OnPageBoxClick(object sender, MouseButtonEventArgs e)
	{
		if (sender is Border { Tag: var tag } && tag is int num)
		{
			_highlightLink = ((_highlightLink == num) ? (-1) : num);
			DrawOverlay();
			e.Handled = true;
		}
	}

	private void UpdateModeTabs()
	{
		bool imposeTab = ImposeTab;
		if (_ready && _modulesSeen.Add(CurrentModuleId()))
		{
			Telemetry.Log("module", CurrentModuleId());
		}
		SetTab(TabNup, imposeTab && _mode == LayoutMode.NUp);
		SetTab(TabBooklet, imposeTab && _mode == LayoutMode.SaddleStitch);
		SetTab(TabCut, imposeTab && _mode == LayoutMode.CutStack);
		SetTab(TabGangUp, imposeTab && _mode == LayoutMode.GangUp);
		SetTab(TabGang, _gangMode);
		SetTab(TabVdp, _vdpMode);
		SetTab(TabDieline, _dlMode);
		SetTab(TabAiFix, _afMode);
		SetTab(TabBorder, _bfMode);
		SetTab(TabShrink, _shMode);
		SetTab(TabSideBind, _sbMode);
		SetTab(TabPlate, _plMode);
		SetTab(TabPressCheck, _pcMode);
		SetTab(TabEstimate, _estMode);
		SetTab(TabPdf, _pdfMode);
		SetTab(TabPdfEdit, _peMode);
		UpdatePanelForMode();
	}

	internal void HideToTray()
	{
		TrayIcon.Ensure();
		Hide();
		ShowInTaskbar = false;
		TrayIcon.ExplainOnce();
	}

	internal void PrepareTrayStart()
	{
		ShowInTaskbar = false;
		WindowState = WindowState.Normal;
	}

	internal void RestoreFromTray()
	{
		if (App.TrySetShutdownMode(ShutdownMode.OnMainWindowClose))
		{
			ShowInTaskbar = true;
			Show();
			if (WindowState == WindowState.Minimized)
			{
				WindowState = WindowState.Normal;
			}
			Activate();
			Topmost = true;
			Topmost = false;
		}
	}

	private static void SetTab(Wpf.Ui.Controls.Button b, bool selected)
	{
		b.Appearance = ((!selected) ? ControlAppearance.Secondary : ControlAppearance.Primary);
	}

	private void UpdatePanelForMode()
	{
		bool vdpMode = _vdpMode;
		bool gangMode = _gangMode;
		bool dlMode = _dlMode;
		bool afMode = _afMode;
		bool bfMode = _bfMode;
		bool estMode = _estMode;
		bool pdfMode = _pdfMode;
		bool peMode = _peMode;
		bool shMode = _shMode;
		bool sbMode = _sbMode;
		bool plMode = _plMode;
		bool pcMode = _pcMode;
		bool imposeTab = ImposeTab;
		bool flag = imposeTab && _mode == LayoutMode.SaddleStitch;
		bool flag2 = imposeTab && _mode == LayoutMode.GangUp;
		bool cut = imposeTab && _mode == LayoutMode.CutStack;
		bool flag3 = vdpMode | dlMode | afMode | bfMode | estMode | pdfMode | peMode | shMode | sbMode | plMode | pcMode;
		BorderPanel.Visibility = ((!bfMode) ? Visibility.Collapsed : Visibility.Visible);
		if (!bfMode)
		{
			BfLeave();
		}
		EstimatePanel.Visibility = ((!estMode) ? Visibility.Collapsed : Visibility.Visible);
		PdfPanel.Visibility = ((!pdfMode) ? Visibility.Collapsed : Visibility.Visible);
		ShrinkPanel.Visibility = ((!shMode) ? Visibility.Collapsed : Visibility.Visible);
		SideBindPanel.Visibility = ((!sbMode) ? Visibility.Collapsed : Visibility.Visible);
		PlatePanel.Visibility = ((!plMode) ? Visibility.Collapsed : Visibility.Visible);
		PcPanel.Visibility = ((!pcMode) ? Visibility.Collapsed : Visibility.Visible);
		PdfEditPanel.Visibility = ((!peMode) ? Visibility.Collapsed : Visibility.Visible);
		if (!peMode && !_peMode && OverlayCanvas.Background != null && !gangMode && !vdpMode)
		{
			OverlayCanvas.Background = null;
		}
		if (!estMode)
		{
			EstView.Visibility = Visibility.Collapsed;
		}
		SheetSection.Visibility = (flag3 ? Visibility.Collapsed : Visibility.Visible);
		LayoutCard.Visibility = (flag3 ? Visibility.Collapsed : Visibility.Visible);
		LayoutHeader.Visibility = (flag3 ? Visibility.Collapsed : Visibility.Visible);
		GapMarginGrid.Visibility = (flag3 ? Visibility.Collapsed : Visibility.Visible);
		DielinePanel.Visibility = ((!dlMode) ? Visibility.Collapsed : Visibility.Visible);
		AiFixPanel.Visibility = ((!afMode) ? Visibility.Collapsed : Visibility.Visible);
		if (!afMode)
		{
			AfHud.Visibility = Visibility.Collapsed;
			AfPaletteBar.Visibility = Visibility.Collapsed;
			AfSideGrid.Visibility = Visibility.Collapsed;
			AfOrigImage.Source = null;
			AfFixedImage.Source = null;
			AfSetBusy(on: false);
		}
		DlDimBar.Visibility = ((!dlMode || PreviewImage.Source == null) ? Visibility.Collapsed : Visibility.Visible);
		if (!dlMode)
		{
			DlCatalog.Visibility = Visibility.Collapsed;
		}
		VdpPanel.Visibility = ((!vdpMode) ? Visibility.Collapsed : Visibility.Visible);
		GangPanel.Visibility = ((!gangMode) ? Visibility.Collapsed : Visibility.Visible);
		BookletInfo.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		BookletAdvanced.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		GangUpInfo.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		LayoutGrid.Visibility = ((!imposeTab || flag2) ? Visibility.Collapsed : Visibility.Visible);
		FillPanel.Visibility = ((!imposeTab || flag2 || flag) ? Visibility.Collapsed : Visibility.Visible);
		CopiesPanel.Visibility = ((!imposeTab || flag) ? Visibility.Collapsed : Visibility.Visible);
		CopiesLabel.Text = "Copies";
		GangFitHint.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		SidesDivider.Visibility = ((!imposeTab || flag) ? Visibility.Collapsed : Visibility.Visible);
		SidesPanel.Visibility = ((!imposeTab || flag) ? Visibility.Collapsed : Visibility.Visible);
		PressPanel.Visibility = ((!imposeTab) ? Visibility.Collapsed : Visibility.Visible);
		MarksCardPanel.Visibility = ((!(imposeTab | gangMode)) ? Visibility.Collapsed : Visibility.Visible);
		StepsCardPanel.Visibility = ((!imposeTab) ? Visibility.Collapsed : Visibility.Visible);
		MarksBtn.Visibility = MarksCardPanel.Visibility;
		FitToolbar();
		if (MarksBtn.Visibility != Visibility.Visible)
		{
			MarksPopup.IsOpen = false;
		}
		PressTargetCombo.IsEnabled = _duplex | flag;
		if (!_duplex && !flag && PressTargetCombo.SelectedIndex != 0)
		{
			PressTargetCombo.SelectedIndex = 0;
		}
		GangRotateCheck.Visibility = ((!flag2 || !_duplex) ? Visibility.Collapsed : Visibility.Visible);
		TumbleCheck.Visibility = ((!imposeTab || flag || flag2 || !_duplex) ? Visibility.Collapsed : Visibility.Visible);
		ViewModeBox.Visibility = ((!imposeTab) ? Visibility.Collapsed : Visibility.Visible);
		if (!imposeTab && StripVisualOn)
		{
			StripExitVisual();
		}
		if (!flag2)
		{
			CopiesBox.Maximum = 1000.0;
		}
		UpdatePanel84(imposeTab, flag, flag2, cut);
		Wpf.Ui.Controls.Button openBtn = OpenBtn;
		string glyph = ((afMode | bfMode | gangMode | pdfMode | plMode) ? "\ue710" : "\ue8e5");
		string text;
		if (afMode | bfMode)
		{
			text = "Add designs";
		}
		else if (gangMode)
		{
			text = "Add design";
		}
		else if (plMode)
		{
			text = "Add job";
		}
		else if (pdfMode)
		{
			text = "Add PDFs";
		}
		else if (peMode)
		{
			text = "Open PDF to edit";
		}
		else
		{
			text = (pcMode ? "Open file" : "Open PDF");
		}
		SetIconButton(openBtn, glyph, text);
		FitToolbar();
		UpdateEmptyHint();
	}

	private void UpdateEmptyHint()
	{
		string text;
		string text2;
		string text3;
		string[] array;
		if (_pcMode)
		{
			text = "\ue9d5";
			text2 = "Press Check — ready for plates?";
			text3 = "What costs a reprint, found before the plate is made — and the four plates as pictures.";
			array = new string[3] { "Open the file the customer sent — PDF, JPG, PNG or TIFF", "Read the verdict; look at the page plate by plate, and where the ink runs heavy", "Tick the fixes you want — a press-ready copy is saved beside the original" };
		}
		else if (_plMode)
		{
			text = "\ue80a";
			text2 = "Plate — offset imposition for CTP";
			text3 = "Several jobs on the press sheet, front and back the way the sheet turns; the plate PDF and the CIP3 ink file.";
			array = new string[3] { "Pick the press and the sheet; set the gripper edge", "Add the jobs (PDF, JPG, PNG, TIFF): trim, the bleed YOU choose, how many, the back", "Sheetwise, work & turn or tumble — then Export: the plate, plus the CIP3 file for the console" };
		}
		else if (_gangMode)
		{
			text = "\uf0e2";
			text2 = "Gang up — different designs, one sheet";
			text3 = "Made for offset: one plate, straight guillotine cuts, no design sliced.";
			array = new string[3] { "Click “+ Add design” and pick PDF, JPG or PNG files", "Type the quantity you need of each design", "Export — the sheet arranges itself" };
		}
		else if (_vdpMode)
		{
			text = "\ue8ec";
			text2 = "VDP — numbering & variable data";
			text3 = "Tickets, coupons, cards — every page gets its own number, QR or data.";
			array = new string[3] { "Choose Numbering — or pick a CSV data file", "Add fields with + Number, + QR, + Barcode…", "The preview shows record 1 live — then Export" };
		}
		else if (_afMode)
		{
			text = "\ue945";
			text2 = "AI Design Fix — rescue customer files";
			text3 = "A WhatsApp JPG becomes a clean, press-ready file automatically.";
			array = new string[3] { "Add the image — or simply drag & drop it here", "Pick the final print size", "Export — DPI, CMYK, bleed and marks are automatic" };
		}
		else if (_bfMode)
		{
			text = "\ue7a8";
			text2 = "Border Fit — edge-to-edge designs made printable";
			text3 = "The design's own colours continue into a border; messy edges trimmed; centred on your page.";
			array = new string[3] { "Add the PDF or JPG — or simply drag & drop it here", "Pick the page size and the border width; trim 1–3 mm if the edges are odd", "Export — one PDF, every page, ready to print and cut" };
		}
		else if (_dlMode)
		{
			text = "\ue7b8";
			text2 = "Dieline Studio";
			text3 = "Parametric packaging dielines — die-maker ready.";
			array = new string[3] { "Pick a box style from the catalogue", "Set the size — sidebar or the chips below", "Export PDF + SVG + DXF, or watch it fold in 3D" };
		}
		else if (_peMode)
		{
			text = "\ue70f";
			text2 = "PDF Editor";
			text3 = "Whiteout the old, type the new, stamp a logo or watermark - then save.";
			array = new string[3] { "Open the PDF you want to fix", "Pick a tool and click on the page - drag to move, corner to resize", "Save - every edit burns into the file" };
		}
		else if (_sbMode)
		{
			text = "\ue718";
			text2 = "Side Binding — a strip for the pins, in the page's own colours";
			text3 = "A book of single leaves pinned through the side: every page grows on its binding side, so nothing of the design goes under the pins.";
			array = new string[3] { "Add the book — a PDF, or simply drag & drop it here", "Say whether it prints on one side or both, and how wide the strip is", "Save — fronts get the strip on the left, backs on the right" };
		}
		else if (_shMode)
		{
			text = "\ue73f";
			text2 = "Shrink PDF — the same pages, a fraction of the size";
			text3 = "A print merge or an album that came out in gigabytes: every repeated picture, font and profile kept once.";
			array = new string[3] { "Add the PDF — or simply drag & drop it here", "Press Shrink — the file is read once, every page checked", "The small copy lands beside the original, ready for N-up or the RIP" };
		}
		else if (_pdfMode)
		{
			text = "\ue8f1";
			text2 = "PDF Tools";
			text3 = "Merge, common backs, repeats, passes, order, rotate, split.";
			array = new string[3] { "Add the job's PDF files, in order", "Pick the operation - e.g. Common back behind every page", "Check the OUT count, then Save PDF" };
		}
		else if (_estMode)
		{
			text = "\ue8ef";
			text2 = "Estimate";
			text3 = "";
			array = Array.Empty<string>();
		}
		else
		{
			switch (_mode)
			{
			case LayoutMode.CutStack:
				text = "\ue8c8";
				text2 = "Cut stack";
				text3 = "Print, stack, cut — every pile comes out already in page order.";
				array = new string[3] { "Open your PDF (or drag & drop it here)", "Set Rows × Columns for your sheet", "Export — cut piles run 1, 2, 3… by themselves" };
				break;
			case LayoutMode.SaddleStitch:
				text = "\ue736";
				text2 = "Booklet — stitched or glued";
				text3 = "Pages fold into ready signatures — 4, 8, 16, 32 or 64 pages a sheet.";
				array = new string[3] { "Open your PDF — any page count works", "Pick pages on each side and the binding", "Export — the line under the note says how to fold" };
				break;
			case LayoutMode.GangUp:
				text = "\ue8c6";
				text2 = "Dutch cut — maximum pieces";
				text3 = "One design, auto-arranged (some rotated) for the best sheet yield.";
				array = new string[3] { "Open your PDF", "Type the number of copies you need", "Export — dashed lines show every straight cut" };
				break;
			default:
				text = "\ue80a";
				text2 = "N-up imposition";
				text3 = "Repeat one design across the sheet, ready to print and cut.";
				array = new string[3] { "Open your PDF (or drag & drop it here)", "Press “Fill sheet — auto” — or set Rows × Columns", "Export the print-ready sheet" };
				break;
			}
		}
		HintIcon.Text = text;
		HintTitle.Text = text2;
		HintSub.Text = text3;
		HintSub.Visibility = ((text3.Length == 0) ? Visibility.Collapsed : Visibility.Visible);
		HintSteps.Children.Clear();
		for (int i = 0; i < array.Length; i++)
		{
			Border border = new Border
			{
				Width = 176.0,
				CornerRadius = new CornerRadius(14.0),
				Padding = new Thickness(12.0, 11.0, 12.0, 12.0),
				Margin = new Thickness((i != 0) ? 8 : 0, 0.0, 0.0, 0.0),
				VerticalAlignment = VerticalAlignment.Stretch,
				Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#B8FFFFFF")),
				BorderBrush = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#14000000")),
				BorderThickness = new Thickness(1.0)
			};
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(new Border
			{
				Width = 22.0,
				Height = 22.0,
				CornerRadius = new CornerRadius(11.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
				Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#1AF26B1D")),
				Child = new System.Windows.Controls.TextBlock
				{
					Text = (i + 1).ToString(),
					FontSize = 11.5,
					FontWeight = FontWeights.SemiBold,
					Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#C2410C")),
					HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
					VerticalAlignment = VerticalAlignment.Center
				}
			});
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = array[i],
				FontSize = 12.0,
				LineHeight = 17.0,
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
				Foreground = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#4A4B52"))
			});
			border.Child = stackPanel;
			HintSteps.Children.Add(border);
		}
		HintSteps.Visibility = ((array.Length == 0) ? Visibility.Collapsed : Visibility.Visible);
		if (_gangMode)
		{
			HomeApplyModule("DockGang", "Drop PDF, JPG or PNG designs here", "Add design", takesFiles: true);
			return;
		}
		if (_plMode)
		{
			HomeApplyModule("DockPlate", "Drop the jobs here — PDF, JPG, PNG, TIFF", "Add job", takesFiles: true);
			return;
		}
		if (_pcMode)
		{
			HomeApplyModule("DockPressCheck", "Drop the customer's file here — PDF, JPG, PNG, TIFF", "Open file", takesFiles: true);
			return;
		}
		if (_vdpMode)
		{
			HomeApplyModule("DockVdp", "Drop the design PDF here", "Open PDF", takesFiles: true);
			return;
		}
		if (_afMode)
		{
			HomeApplyModule("DockAiFix", "Drop a JPG, PNG or PDF here", "Add image", takesFiles: true);
			return;
		}
		if (_bfMode)
		{
			HomeApplyModule("DockBorder", "Drop a PDF or JPG here", "Add file", takesFiles: true);
			return;
		}
		if (_dlMode)
		{
			HomeApplyModule("DockDieline", "", "", takesFiles: false);
			return;
		}
		if (_peMode)
		{
			HomeApplyModule("DockEdit", "Drop the PDF to edit here", "Open PDF", takesFiles: true);
			return;
		}
		if (_shMode)
		{
			HomeApplyModule("DockShrink", "Drop the big PDF here", "Add files", takesFiles: true);
			return;
		}
		if (_sbMode)
		{
			HomeApplyModule("DockSideBind", "Drop the book here — a PDF", "Add book", takesFiles: true);
			return;
		}
		if (_pdfMode)
		{
			HomeApplyModule("DockPdf", "Drop the PDFs here", "Add files", takesFiles: true);
			return;
		}
		if (_estMode)
		{
			HomeApplyModule("DockEstimate", "", "", takesFiles: false);
			return;
		}
		HomeApplyModule(_mode switch
		{
			LayoutMode.CutStack => "DockCut", 
			LayoutMode.SaddleStitch => "DockBooklet", 
			LayoutMode.GangUp => "DockDutch", 
			_ => "DockNup", 
		}, "Drop a PDF here", "Open PDF", takesFiles: true);
	}

	private static void SetIconButton(Wpf.Ui.Controls.Button btn, string glyph, string text)
	{
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = glyph,
			FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
			FontSize = 13.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 6.0, 0.0)
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = text,
			VerticalAlignment = VerticalAlignment.Center
		});
		btn.Content = stackPanel;
	}

	private string CurrentHelpTopic()
	{
		if (_peMode)
		{
			return "pdfedit";
		}
		if (_pdfMode)
		{
			return "pdftools";
		}
		if (_shMode)
		{
			return "shrink";
		}
		if (_sbMode)
		{
			return "sidebind";
		}
		if (_plMode)
		{
			return "plate";
		}
		if (_pcMode)
		{
			return "presscheck";
		}
		if (_gangMode)
		{
			return "gang";
		}
		if (_vdpMode)
		{
			return "vdp";
		}
		if (_dlMode)
		{
			return "dieline";
		}
		if (_afMode)
		{
			return "aifix";
		}
		if (_estMode)
		{
			return "estimate";
		}
		return _mode switch
		{
			LayoutMode.SaddleStitch => "booklet", 
			LayoutMode.CutStack => "cut", 
			LayoutMode.GangUp => "dutch", 
			_ => "nup", 
		};
	}

	private void SetMode(LayoutMode mode)
	{
		_peMode = false;
		_pdfMode = false;
		_gangMode = false;
		_vdpMode = false;
		_dlMode = false;
		_afMode = false;
		_bfMode = false;
		_estMode = false;
		_shMode = false;
		_sbMode = false;
		_plMode = false;
		_pcMode = false;
		_mode = mode;
		HelpDot layoutHelp = LayoutHelp;
		layoutHelp.Topic = mode switch
		{
			LayoutMode.SaddleStitch => "booklet", 
			LayoutMode.CutStack => "cut", 
			LayoutMode.GangUp => "dutch", 
			_ => "nup", 
		};
		UpdateModeTabs();
		Recompute();
	}

	private void SetGangMode(bool on)
	{
		_gangMode = on;
		if (on)
		{
			_vdpMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			_fitOnNextRender = true;
			GangRecompute();
		}
	}

	private void SetVdpMode(bool on)
	{
		_vdpMode = on;
		if (on)
		{
			_gangMode = false;
			_dlMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			_fitOnNextRender = true;
			EnsureVdpEngine();
			VdpSchedulePreview();
		}
	}

	private void SetDielineMode(bool on)
	{
		_dlMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_afMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			_fitOnNextRender = true;
			EnsureDielineEngine();
			if (DlBoxCombo.SelectedIndex < 0)
			{
				DlCatalog.Visibility = Visibility.Visible;
			}
		}
		else
		{
			DlCatalog.Visibility = Visibility.Collapsed;
		}
	}

	private void SetAiFixMode(bool on)
	{
		_afMode = on;
		if (on)
		{
			_gangMode = false;
			_vdpMode = false;
			_dlMode = false;
			_bfMode = false;
			_estMode = false;
			_pdfMode = false;
			_peMode = false;
			_shMode = false;
			_plMode = false;
			_pcMode = false;
			_sbMode = false;
		}
		UpdateModeTabs();
		if (on)
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			if (_afFiles.Count == 0)
			{
				PreviewBox.Width = double.NaN;
				PreviewBox.Height = double.NaN;
				PreviewHint.Visibility = Visibility.Visible;
			}
			SyncSheetShadow();
			_fitOnNextRender = true;
			EnsureAiFixEngine();
			AfSchedulePreview();
		}
	}

	private async void EnsureAiFixEngine()
	{
		if (AiFixEngine.IsAvailable)
		{
			return;
		}
		if (!PromptWindow.Ask(this, "AI Design Fix", "AI Design Fix needs the one-time engine download (about 33 MB).\n\nDownload it now?", "Download now", "Not now"))
		{
			StatusText.Text = "Engine not installed — download it to use AI Fix.";
			return;
		}
		(bool, string) tuple = await AiFixEngine.EnsureEngineAsync(new Progress<string>((string s) =>
		{
			StatusText.Text = s;
		}));
		StatusText.Text = (tuple.Item1 ? "Engine ready." : ("Engine download failed: " + tuple.Item2));
		if (tuple.Item1 && _afMode)
		{
			AfSchedulePreview();
		}
	}

	private void AfApplyPreset()
	{
		if (!_afPresetSync)
		{
			int selectedIndex = AfPresetCombo.SelectedIndex;
			if (selectedIndex >= 0 && selectedIndex < AfPresets.Length)
			{
				_afPresetSync = true;
				AfWBox.Value = AfPresets[selectedIndex].W;
				AfHBox.Value = AfPresets[selectedIndex].H;
				_afPresetSync = false;
				_fitOnNextRender = true;
				AfSchedulePreview();
			}
		}
	}

	private void AfSizeEdited()
	{
		if (!_afPresetSync)
		{
			_afPresetSync = true;
			AfPresetCombo.SelectedIndex = AfPresets.Length;
			_afPresetSync = false;
			_fitOnNextRender = true;
			AfSchedulePreview();
		}
	}

	private void AfSwapSize()
	{
		_afPresetSync = true;
		double value = AfWBox.Value ?? 210.0;
		double value2 = AfHBox.Value ?? 297.0;
		AfWBox.Value = value2;
		AfHBox.Value = value;
		AfPresetCombo.SelectedIndex = AfPresets.Length;
		_afPresetSync = false;
		_fitOnNextRender = true;
		AfSchedulePreview();
	}

	private async void EnsureSrTool()
	{
		if (AiFixEngine.SrAvailable)
		{
			return;
		}
		if (!PromptWindow.Ask(this, "AI upscale", "The AI upscaler (Real-ESRGAN) regenerates REAL detail when enlarging — a one-time 37 MB download.\n\nDownload it now?", "Download now", "Not now"))
		{
			AfSrCheck.IsChecked = false;
			return;
		}
		(bool, string) tuple = await AiFixEngine.EnsureSrAsync(new Progress<string>((string s) =>
		{
			StatusText.Text = s;
		}));
		if (!tuple.Item1)
		{
			AfSrCheck.IsChecked = false;
			StatusText.Text = "AI upscaler download failed: " + tuple.Item2;
		}
		else
		{
			StatusText.Text = "AI upscaler ready — it will be used on export.";
		}
	}

	private void AfAddFiles()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "Designs (JPG, PNG, PDF)|*.jpg;*.jpeg;*.png;*.pdf|Images (*.jpg;*.png)|*.jpg;*.jpeg;*.png|PDF (*.pdf)|*.pdf",
			Title = "Add customer designs",
			Multiselect = true
		};
		if (openFileDialog.ShowDialog() == true)
		{
			AfAddPaths(openFileDialog.FileNames);
		}
	}

	private void AfAutoSizeFrom(AfItem it)
	{
		string text;
		double value;
		double value2;
		try
		{
			if (it.Path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
			{
				using XPdfForm xPdfForm = XPdfForm.FromFile(it.Path);
				xPdfForm.PageNumber = it.Page + 1;
				value = Src.W(xPdfForm) / 72.0 * 25.4;
				value2 = Src.H(xPdfForm) / 72.0 * 25.4;
				text = $"Original page: {value:0.#} × {value2:0.#} mm";
			}
			else
			{
				ImageResize.Physical physical = ImageResize.Measure(it.Path);
				value = physical.WMm;
				value2 = physical.HMm;
				text = $"Original: {physical.PxW} × {physical.PxH} px · {physical.Dpi:0} dpi · {value:0.#} × {value2:0.#} mm" + (physical.AssumedDpi ? "  (no print size stored in the file — taken at 300 dpi)" : "");
			}
		}
		catch
		{
			return;
		}
		value = Math.Clamp(Math.Round(value, 1), 5.0, 2000.0);
		value2 = Math.Clamp(Math.Round(value2, 1), 5.0, 2000.0);
		_afPresetSync = true;
		AfWBox.Value = value;
		AfHBox.Value = value2;
		AfPresetCombo.SelectedIndex = AfPresets.Length;
		_afPresetSync = false;
		AfSourceInfo.Text = text;
		AfSourceInfo.Visibility = Visibility.Visible;
		_fitOnNextRender = true;
	}

	private void AfAddPaths(IEnumerable<string> paths)
	{
		AfItem afItem = null;
		foreach (string path in paths)
		{
			if (path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
			{
				int num = 1;
				try
				{
					using XPdfForm xPdfForm = XPdfForm.FromFile(path);
					num = Math.Max(1, xPdfForm.PageCount);
				}
				catch (Exception ex)
				{
					StatusText.Text = "Could not open " + System.IO.Path.GetFileName(path) + ": " + ex.Message;
					continue;
				}
				string fileName = System.IO.Path.GetFileName(path);
				for (int i = 0; i < num; i++)
				{
					AfItem afItem2 = new AfItem(path, i, (num == 1) ? fileName : $"{fileName}  ·  page {i + 1}");
					if (!_afFiles.Contains(afItem2))
					{
						_afFiles.Add(afItem2);
						if ((object)afItem == null)
						{
							afItem = afItem2;
						}
					}
				}
				continue;
			}
			AfItem afItem3 = new AfItem(path, 0, System.IO.Path.GetFileName(path));
			if (!_afFiles.Contains(afItem3))
			{
				_afFiles.Add(afItem3);
				if ((object)afItem == null)
				{
					afItem = afItem3;
				}
			}
		}
		_afSelected = _afFiles.Count - 1;
		AfRebuildList();
		if ((object)afItem != null)
		{
			AfAutoSizeFrom(afItem);
		}
		AfSchedulePreview();
	}

	private void OnFileDrop(object sender, System.Windows.DragEventArgs e)
	{
		if (e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop) && e.Data.GetData(System.Windows.DataFormats.FileDrop) is string[] array && array.Length != 0)
		{
			OpenFiles(array);
		}
	}

	internal void ApplyPendingOpen()
	{
		string pendingOpenModule = App.PendingOpenModule;
		string pendingOpenFile = App.PendingOpenFile;
		App.PendingOpenModule = (App.PendingOpenFile = null);
		if (pendingOpenModule != null && pendingOpenFile != null && File.Exists(pendingOpenFile))
		{
			switch (pendingOpenModule)
			{
			case "pdfedit":
				SetPeMode(on: true);
				break;
			case "pdftool":
				SetPdfMode(on: true);
				break;
			case "shrink":
				SetShrinkMode(on: true);
				break;
			case "sidebind":
				SetSideBindMode(on: true);
				break;
			case "vdp":
				SetVdpMode(on: true);
				break;
			case "aifix":
				SetAiFixMode(on: true);
				break;
			case "borderfit":
				SetBorderMode(on: true);
				break;
			case "plate":
				SetPlateMode(on: true);
				break;
			case "presscheck":
				SetPressMode(on: true);
				break;
			default:
				SetMode(LayoutMode.NUp);
				break;
			}
			OpenFiles(new string[1] { pendingOpenFile });
		}
	}

	private void OpenFiles(string[] files)
	{
		if (_peMode)
		{
			string text = files.FirstOrDefault(IsPdf);
			if (text == null)
			{
				StatusText.Text = "Drop a PDF here to edit it.";
			}
			else
			{
				PeLoad(text);
			}
			return;
		}
		if (_pdfMode)
		{
			List<string> list = files.Where(IsPdf).ToList();
			if (list.Count == 0)
			{
				StatusText.Text = "Drop PDF files here.";
			}
			else
			{
				PdfAddPaths(list);
			}
			return;
		}
		if (_sbMode)
		{
			SbAddPaths(files);
			return;
		}
		if (_shMode)
		{
			List<string> list2 = files.Where(IsPdf).ToList();
			if (list2.Count == 0)
			{
				StatusText.Text = "Drop PDF files here to shrink them.";
			}
			else
			{
				ShrinkAddPaths(list2);
			}
			return;
		}
		if (_afMode)
		{
			List<string> list3 = files.Where((string f) => IsImg(f) || IsPdf(f)).ToList();
			if (list3.Count == 0)
			{
				StatusText.Text = "Drop JPG, PNG or PDF designs here.";
			}
			else
			{
				AfAddPaths(list3);
			}
			return;
		}
		if (_bfMode)
		{
			BfAddPaths(files);
			return;
		}
		if (_plMode)
		{
			PlateAddPaths(files);
			return;
		}
		if (_pcMode)
		{
			string text2 = files.FirstOrDefault((string f) => IsPdf(f) || ImagePages.IsImage(f));
			if (text2 == null)
			{
				StatusText.Text = "Drop a PDF or a picture here to check it.";
			}
			else
			{
				PressOpen(text2);
			}
			return;
		}
		if (_gangMode)
		{
			int num = 0;
			foreach (string item in files.Where((string f) => IsPdf(f) || IsImg(f)))
			{
				try
				{
					AddGangRow(GangDesign.Load(item, CtxOps.ReadablePathKept));
					num++;
				}
				catch (Exception ex)
				{
					StatusText.Text = "Could not add " + System.IO.Path.GetFileName(item) + ": " + ex.Message;
				}
			}
			if (num > 0)
			{
				GangRecompute();
			}
			else
			{
				StatusText.Text = "Drop PDF, JPG or PNG designs here.";
			}
			return;
		}
		if (_vdpMode)
		{
			string text3 = files.FirstOrDefault(IsCsv);
			string text4 = files.FirstOrDefault(IsPdf);
			if (text3 != null)
			{
				VdpSetCsv(text3);
			}
			if (text4 != null)
			{
				VdpSetTemplate(text4);
			}
			if (text3 == null && text4 == null)
			{
				StatusText.Text = "Drop a CSV (data file) or a PDF (template) here.";
			}
			return;
		}
		if (_dlMode)
		{
			StatusText.Text = "Dieline draws its own box — nothing to drop here.";
			return;
		}
		string text5 = files.FirstOrDefault(IsPdf);
		if (text5 != null)
		{
			LoadPdfFile(text5);
			return;
		}
		List<string> list4 = files.Where(ImagePages.IsImage).ToList();
		if (list4.Count > 0)
		{
			try
			{
				LoadPdfFile(ImagePages.Wrap(list4));
				return;
			}
			catch (Exception ex2)
			{
				StatusText.Text = "Could not open the picture: " + ex2.Message;
				return;
			}
		}
		StatusText.Text = "Drop a PDF or a picture here to open it.";
		static bool IsCsv(string f)
		{
			if (!f.EndsWith(".csv", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
			{
				return f.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
		static bool IsImg(string f)
		{
			string text6 = f.ToLowerInvariant();
			if (!text6.EndsWith(".jpg") && !text6.EndsWith(".jpeg"))
			{
				return text6.EndsWith(".png");
			}
			return true;
		}
		static bool IsPdf(string f)
		{
			return f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
		}
	}

	private void AfRebuildList()
	{
		AfList.Children.Clear();
		AfEmptyHint.Visibility = ((_afFiles.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		for (int i = 0; i < _afFiles.Count; i++)
		{
			int idx = i;
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = _afFiles[i].Label,
				Foreground = ((idx == _afSelected) ? new SolidColorBrush(System.Windows.Media.Color.FromRgb(194, 65, 12)) : LabelBrush),
				FontWeight = ((idx == _afSelected) ? FontWeights.SemiBold : FontWeights.Normal),
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center
			};
			Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
			{
				Content = "✕",
				Appearance = ControlAppearance.Secondary,
				Padding = new Thickness(7.0, 1.0, 7.0, 1.0),
				FontSize = 11.0,
				ToolTip = "Remove this design"
			};
			Grid grid = new Grid();
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = new GridLength(1.0, GridUnitType.Star)
			});
			grid.ColumnDefinitions.Add(new ColumnDefinition
			{
				Width = GridLength.Auto
			});
			Grid.SetColumn(element, 0);
			Grid.SetColumn(button, 1);
			grid.Children.Add(element);
			grid.Children.Add(button);
			Border border = new Border
			{
				Background = System.Windows.Media.Brushes.White,
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(22, 0, 0, 0)),
				BorderThickness = new Thickness(1.0),
				CornerRadius = new CornerRadius(10.0),
				Padding = new Thickness(9.0, 6.0, 6.0, 6.0),
				Margin = new Thickness(0.0, 0.0, 0.0, 5.0),
				Cursor = System.Windows.Input.Cursors.Hand,
				Child = grid
			};
			border.MouseLeftButtonDown += (object _, MouseButtonEventArgs _) =>
			{
				_afSelected = idx;
				AfRebuildList();
				AfSchedulePreview();
			};
			button.Click += (object _, RoutedEventArgs _) =>
			{
				_afFiles.RemoveAt(idx);
				_afSelected = Math.Min(_afSelected, _afFiles.Count - 1);
				AfRebuildList();
				AfSchedulePreview();
			};
			AfList.Children.Add(border);
		}
	}

	private void AfSetFitMode(string mode)
	{
		_afFitMode = mode;
		AfModeFill.Appearance = ((!(mode == "fill")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		AfModeFit.Appearance = ((!(mode == "fit")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		AfModeStretch.Appearance = ((!(mode == "stretch")) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		System.Windows.Controls.TextBlock afModeHint = AfModeHint;
		string text;
		if (mode == "fit")
		{
			text = "Fit: the whole image stays visible — white borders if the shape differs.";
		}
		else
		{
			text = ((!(mode == "stretch")) ? "Fill: covers the full size, extra is cropped into the bleed — best for edge-to-edge designs." : "Stretch: forced to the exact size — proportions can distort.");
		}
		afModeHint.Text = text;
		AfSchedulePreview();
	}

	private void AfSchedulePreview()
	{
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Expected Obj, but got Unknown
		if (!_ready || _suppress || !_afMode)
		{
			return;
		}
		if (_afTimer == null)
		{
			_afTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(350L)
			};
			_afTimer.Tick += (object? _, EventArgs _) =>
			{
				_afTimer.Stop();
				AfRenderPreview();
			};
		}
		_afTimer.Stop();
		_afTimer.Start();
	}

	private double AfCleanValue()
	{
		return AfCleanCombo.SelectedIndex switch
		{
			0 => 0.0, 
			1 => 0.3, 
			3 => 1.0, 
			_ => 0.6, 
		};
	}

	private AfExtras AfReadExtras()
	{
		bool valueOrDefault = AfDeskewCheck.IsChecked == true;
		bool valueOrDefault2 = AfPerspectiveCheck.IsChecked == true;
		bool valueOrDefault3 = AfDustCheck.IsChecked == true;
		double descreen = ((AfDescreenCheck.IsChecked != true) ? 0.0 : (AfDescreenCombo.SelectedIndex switch
		{
			0 => 0.4, 
			2 => 0.85, 
			_ => 0.6, 
		}));
		bool valueOrDefault4 = AfCutoutCheck.IsChecked == true;
		string afCutoutBg = _afCutoutBg;
		return new AfExtras(valueOrDefault, valueOrDefault2, valueOrDefault3, descreen, valueOrDefault4, afCutoutBg, AfInkCombo.SelectedIndex switch
		{
			1 => 270.0, 
			2 => 240.0, 
			3 => 0.0, 
			_ => 300.0, 
		}, AfRichBlackCheck.IsChecked == true, AfSkinGuardCheck.IsChecked == true);
	}

	private void AfCutoutBgPicked()
	{
		int selectedIndex = AfCutoutCombo.SelectedIndex;
		if (selectedIndex == 3)
		{
			using ColorDialog colorDialog = new ColorDialog
			{
				FullOpen = true,
				AnyColor = true
			};
			if (colorDialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
			{
				AfCutoutCombo.SelectedIndex = _afCutoutLast;
				return;
			}
			_afCutoutBg = $"#{colorDialog.Color.R:X2}{colorDialog.Color.G:X2}{colorDialog.Color.B:X2}";
		}
		else
		{
			_afCutoutBg = selectedIndex switch
			{
				1 => "#FFFFFF", 
				2 => "#000000", 
				_ => "", 
			};
		}
		_afCutoutLast = selectedIndex;
		AfCutoutSwatch.Visibility = ((_afCutoutBg.Length <= 0) ? Visibility.Collapsed : Visibility.Visible);
		if (_afCutoutBg.Length > 0)
		{
			try
			{
				AfCutoutSwatch.Background = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(_afCutoutBg));
			}
			catch
			{
			}
		}
		if (AfCutoutCheck.IsChecked == true)
		{
			AfSchedulePreview();
		}
	}

	private void AfAddFolder()
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = "Add every design in a folder"
		};
		if (openFolderDialog.ShowDialog(this) == true)
		{
			string[] wanted = new string[8] { ".jpg", ".jpeg", ".png", ".webp", ".bmp", ".tif", ".tiff", ".pdf" };
			string[] array = (from f in Directory.EnumerateFiles(openFolderDialog.FolderName)
				where wanted.Contains(System.IO.Path.GetExtension(f).ToLowerInvariant())
				select f).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToArray();
			if (array.Length == 0)
			{
				PromptWindow.Info(this, "Nothing to add", "That folder holds no JPG, PNG or PDF files.");
			}
			else if (array.Length <= 60 || PromptWindow.Ask(this, $"{array.Length} files", $"That folder holds {array.Length} designs. They are all added to the list and fixed together — it can take a while.\n\nAdd them all?", "Add all", "Cancel"))
			{
				AfAddPaths(array);
			}
		}
	}

	private static BitmapImage AfLoadImage(string path, int decodeWidth = 0)
	{
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
		if (decodeWidth > 0)
		{
			bitmapImage.DecodePixelWidth = decodeWidth;
		}
		bitmapImage.UriSource = new Uri(path);
		bitmapImage.EndInit();
		return bitmapImage;
	}

	private void AfSetBusy(bool on, string text = "Processing…")
	{
		AfBusyText.Text = text;
		AfBusy.Visibility = ((!on) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void AfBlurIn()
	{
		AfSideGrid.Effect = new BlurEffect
		{
			Radius = 22.0
		};
	}

	private void AfBlurOut()
	{
		if (AfSideGrid.Effect is BlurEffect blurEffect)
		{
			DoubleAnimation doubleAnimation = new DoubleAnimation(blurEffect.Radius, 0.0, TimeSpan.FromMilliseconds(340L));
			doubleAnimation.Completed += (object? _, EventArgs _) =>
			{
				AfSideGrid.Effect = null;
			};
			blurEffect.BeginAnimation(BlurEffect.RadiusProperty, doubleAnimation);
		}
	}

	private async void AfRenderPreview()
	{
		if (!_afMode)
		{
			return;
		}
		if (_afSelected < 0 || _afSelected >= _afFiles.Count)
		{
			AfSideGrid.Visibility = Visibility.Collapsed;
			AfOrigImage.Source = null;
			AfFixedImage.Source = null;
			OverlayCanvas.Children.Clear();
			PreviewHint.Visibility = Visibility.Visible;
			ExportBtn.IsEnabled = false;
			StatusText.Text = "AI Design Fix — add images";
			SheetLabel.Text = "—";
			AfReadoutBox.Visibility = Visibility.Collapsed;
			AfHud.Visibility = Visibility.Collapsed;
			AfPaletteBar.Visibility = Visibility.Collapsed;
			AfSetBusy(on: false);
			return;
		}
		AfItem sel = _afFiles[_afSelected];
		string src = sel.Path;
		double w = AfWBox.Value ?? 210.0;
		double h = AfHBox.Value ?? 297.0;
		double bleed = AfBleedBox.Value ?? 3.0;
		int dpi = (int)Math.Round(AfDpiBox.Value ?? 300.0);
		string mode = _afFitMode;
		bool sharpen = AfSharpenCheck.IsChecked == true;
		bool denoise = AfDenoiseCheck.IsChecked == true;
		bool proof = AfProofCheck.IsChecked == true && AfCmykCheck.IsChecked == true;
		bool afCmyk = AfCmykCheck.IsChecked == true;
		bool trimWhite = AfTrimWhiteCheck.IsChecked == true;
		double cleanVal = AfCleanValue();
		bool afAutoColor = AfAutoColorCheck.IsChecked == true;
		bool afFace = AfFaceCheck.IsChecked == true && AiFixEngine.FaceAvailable;
		AfExtras afx = AfReadExtras();
		int seq = ++_afPreviewSeq;
		string png = TempFiles.In($"sunder_aifix_{seq}.png");
		TempPrev(ref _afPrevPng, png);
		try
		{
			PreviewImage.Source = null;
			AfSideGrid.Visibility = Visibility.Visible;
			PreviewHint.Visibility = Visibility.Collapsed;
			try
			{
				if (src.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
				{
					using SKBitmap bmp = PdfRaster.PageSafe(src, sel.Page, 96.0);
					BitmapImage source = ToBitmapImage(bmp);
					AfOrigImage.Source = source;
					if (AfFixedImage.Source == null)
					{
						AfFixedImage.Source = source;
					}
				}
				else
				{
					BitmapImage source2 = AfLoadImage(src, 1600);
					AfOrigImage.Source = source2;
					if (AfFixedImage.Source == null)
					{
						AfFixedImage.Source = source2;
					}
				}
			}
			catch
			{
			}
			AfBlurIn();
			AfSetBusy(on: true, "Processing preview…");
			_previewActualW = 2.0 * ((w + 2.0 * bleed) / 25.4 * 96.0);
			_previewActualH = (h + 2.0 * bleed) / 25.4 * 96.0;
			ApplyZoom();
			if (_fitOnNextRender)
			{
				_fitOnNextRender = false;
				ZoomToFit();
			}
			AiFixResult aiFixResult = await Task.Run(() => AiFixEngine.Fix(src, w, h, bleed, dpi, mode, sharpen, denoise, marks: false, null, null, png, demoWm: false, aiUpscale: false, afCmyk, crisp: true, proof, null, sel.Page, trimWhite, "auto", cleanVal, afAutoColor, afFace, afx.InkLimit, afx.RichBlack, afx.SkinGuard, afx.Deskew, afx.Descreen, afx.Dust, afx.Perspective, afx.Cutout, afx.CutoutBg));
			if (!_afMode || seq != _afPreviewSeq)
			{
				return;
			}
			if (!aiFixResult.Ok || !File.Exists(png))
			{
				AfSetBusy(on: false);
				AfBlurOut();
				StatusText.Text = "AI Fix preview: " + (aiFixResult.Error ?? "no image");
				return;
			}
			AfFixedImage.Source = AfLoadImage(png);
			_layout = new List<PlacedPage>();
			AfBlurOut();
			AfSetBusy(on: false);
			AfBuildPaletteBar(aiFixResult.Palette);
			AfHud.Visibility = Visibility.Visible;
			ExportBtn.IsEnabled = true;
			string value;
			if (aiFixResult.DpiBefore >= 280)
			{
				value = "good";
			}
			else
			{
				value = ((aiFixResult.DpiBefore >= 200) ? "acceptable" : "LOW quality");
			}
			string text;
			if (!src.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
			{
				DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(43, 5);
				int[]? srcPx = aiFixResult.SrcPx;
				defaultInterpolatedStringHandler.AppendFormatted((srcPx != null) ? new int?(srcPx[0]) : ((int?)null));
				defaultInterpolatedStringHandler.AppendLiteral("×");
				int[]? srcPx2 = aiFixResult.SrcPx;
				defaultInterpolatedStringHandler.AppendFormatted((srcPx2 != null) ? new int?(srcPx2[1]) : ((int?)null));
				defaultInterpolatedStringHandler.AppendLiteral(" px = ");
				defaultInterpolatedStringHandler.AppendFormatted(aiFixResult.DpiBefore);
				defaultInterpolatedStringHandler.AppendLiteral(" DPI at this size (");
				defaultInterpolatedStringHandler.AppendFormatted(value);
				defaultInterpolatedStringHandler.AppendLiteral(") → fixed to ");
				defaultInterpolatedStringHandler.AppendFormatted(aiFixResult.DpiAfter);
				defaultInterpolatedStringHandler.AppendLiteral(" DPI");
				text = defaultInterpolatedStringHandler.ToStringAndClear();
			}
			else
			{
				text = $"PDF page rendered at {aiFixResult.DpiAfter} DPI — vector-sharp";
			}
			string value2 = text;
			AfReadout.Text = $"{sel.Label}  ·  {value2}, {bleed:0.#} mm bleed." + ((aiFixResult.Repairs.Length != 0) ? ("\nRepaired: " + string.Join("  ·  ", aiFixResult.Repairs)) : "") + ((afCmyk && !string.IsNullOrEmpty(aiFixResult.CmykProfile)) ? ("\nPress CMYK: " + aiFixResult.CmykProfile + " · black and greys on K only") : "") + ((afCmyk && aiFixResult.InkMax > 0.0) ? ($" · heaviest ink {aiFixResult.InkMax:0}%" + ((aiFixResult.InkLimit > 0.0) ? $" of {aiFixResult.InkLimit:0}%" : "")) : "") + ((aiFixResult.Warnings.Length != 0) ? ("\n⚠ " + string.Join("  ·  ", aiFixResult.Warnings)) : "");
			AfReadoutBox.Visibility = Visibility.Visible;
			StatusText.Text = $"AI Design Fix  ·  {_afFiles.Count} file(s)  ·  original vs press-ready, side by side  ·  red dashes = trim";
			SheetLabel.Text = $"{w:0.#} × {h:0.#} mm";
			try
			{
				File.Delete(png);
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			AfSetBusy(on: false);
			AfBlurOut();
			StatusText.Text = "AI Fix preview error: " + ex.Message;
		}
	}

	private void UpdatePaletteVisibility()
	{
		AfPaletteBar.Visibility = ((!_afMode || AfPaletteCheck.IsChecked != true || AfPaletteRow.Children.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void AfBuildPaletteBar(List<AiFixPaletteEntry> palette)
	{
		AfPaletteRow.Children.Clear();
		foreach (AiFixPaletteEntry item in palette)
		{
			System.Windows.Media.Color color;
			try
			{
				color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(item.Hex);
			}
			catch
			{
				continue;
			}
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(6.0, 0.0, 6.0, 0.0)
			};
			stackPanel.Children.Add(new Border
			{
				Width = 34.0,
				Height = 20.0,
				CornerRadius = new CornerRadius(5.0),
				Background = new SolidColorBrush(color),
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(85, byte.MaxValue, byte.MaxValue, byte.MaxValue)),
				BorderThickness = new Thickness(1.0),
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center
			});
			stackPanel.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = $"C{item.C} M{item.M}\nY{item.Y} K{item.K}",
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(221, 230, 238)),
				FontSize = 9.0,
				TextAlignment = TextAlignment.Center,
				Margin = new Thickness(0.0, 3.0, 0.0, 0.0)
			});
			AfPaletteRow.Children.Add(stackPanel);
		}
		UpdatePaletteVisibility();
	}

	private async void AiFixExport()
	{
		if (_afFiles.Count == 0)
		{
			StatusText.Text = "Add images first.";
			return;
		}
		if (AfSrCheck.IsChecked == true && !AiFixEngine.SrAvailable)
		{
			if (PromptWindow.Ask(this, "AI upscale", "AI upscale regenerates REAL detail when enlarging — a one-time 37 MB download.\n\nDownload now?  (No = export without AI upscale)", "Download now", "Not now"))
			{
				if (!(await AiFixEngine.EnsureSrAsync(new Progress<string>((string s) =>
				{
					StatusText.Text = s;
				}))).Item1)
				{
					AfSrCheck.IsChecked = false;
					StatusText.Text = "AI upscaler unavailable — exporting without it.";
				}
			}
			else
			{
				AfSrCheck.IsChecked = false;
			}
		}
		AppSettings appSettings = AppSettingsStore.Load();
		string text = appSettings.FilePrefix + System.IO.Path.GetFileNameWithoutExtension(_afFiles[0].Path) + "_print" + appSettings.FileSuffix;
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			Filter = "TIFF — press quality, lossless (*.tif)|*.tif|JPEG image (*.jpg)|*.jpg|PNG image (*.png)|*.png|Print-ready PDF (*.pdf)|*.pdf|Before & after sheet for the customer (*.pdf)|*.pdf",
			Title = ((_afFiles.Count == 1) ? "Save the print-ready file" : $"Save {_afFiles.Count} print-ready files (PDF = ONE multi-page file)"),
			FileName = text + ".tif"
		};
		saveFileDialog.Beside(_afFiles[0].Path);
		if (!OutputFile.Pick(this, saveFileDialog))
		{
			return;
		}
		string chosen = saveFileDialog.FileName;
		string ext = System.IO.Path.GetExtension(chosen).ToLowerInvariant();
		string outDir = System.IO.Path.GetDirectoryName(chosen) ?? "";
		bool sheetMode = saveFileDialog.FilterIndex == 5;
		double w = AfWBox.Value ?? 210.0;
		double h = AfHBox.Value ?? 297.0;
		double bleed = AfBleedBox.Value ?? 3.0;
		int dpi = (int)Math.Round(AfDpiBox.Value ?? 300.0);
		string mode = _afFitMode;
		bool sharpen = AfSharpenCheck.IsChecked == true;
		bool denoise = AfDenoiseCheck.IsChecked == true;
		bool marks = AfMarksCheck.IsChecked == true;
		bool demo = Watermark.ShouldApply;
		bool sr = AfSrCheck.IsChecked == true && AiFixEngine.SrAvailable;
		bool valueOrDefault = AfCmykCheck.IsChecked == true;
		bool flag;
		switch (ext)
		{
		case ".pdf":
		case ".tif":
		case ".tiff":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		bool cmykThis = (flag ? valueOrDefault : (valueOrDefault && AfCmykJpgCheck.IsChecked == true && ext == ".jpg"));
		bool crispText = AfCrispCheck.IsChecked == true;
		bool trimWhite = AfTrimWhiteCheck.IsChecked == true;
		string srModel = AfSrModelCombo.SelectedIndex switch
		{
			1 => "photo", 
			2 => "art", 
			_ => "auto", 
		};
		double cleanVal = AfCleanValue();
		bool autoCol = AfAutoColorCheck.IsChecked == true;
		bool fixFace = AfFaceCheck.IsChecked == true && AiFixEngine.FaceAvailable;
		AfExtras afx = AfReadExtras();
		RateCard rateCard = EstimateStore.LoadRates();
		string sheetTitle = ((rateCard.FirmName.Trim().Length > 0) ? (rateCard.FirmName.Trim() + " — before & after") : "Before & after — print check");
		string sheetNote = string.Join("  ·  ", new string[2]
		{
			rateCard.FirmName.Trim(),
			rateCard.FirmContact.Trim()
		}.Where((string x) => x.Length > 0));
		List<AfItem> files = _afFiles.ToList();
		bool combinePdf = ext == ".pdf" && files.Count > 1;
		ExportBtn.IsEnabled = false;
		AfBlurIn();
		AfSetBusy(on: true, (files.Count == 1) ? "Processing 1 file…" : $"Processing 1 of {files.Count}…");
		Progress<string> busy = new Progress<string>((string t) =>
		{
			AfBusyText.Text = t;
			StatusText.Text = t;
		});
		JobMeter afJob = JobMeter.Start("aifix", "export", FileProps.Of(files.FirstOrDefault()?.Path), files.Count);
		try
		{
			int ok = 0;
			List<string> errors = new List<string>();
			List<string> partPdfs = new List<string>();
			await Task.Run(() =>
			{
				for (int i = 0; i < files.Count; i++)
				{
					AfItem it = files[i];
					((IProgress<string>)busy).Report($"Processing {i + 1} of {files.Count} — {it.Label}" + (sr ? "  ·  AI upscaling…" : ""));
					string text5 = ((it.Page > 0 || files.Any((AfItem x) => x.Path == it.Path && x.Page != it.Page)) ? $"_p{it.Page + 1}" : "");
					string text6 = (combinePdf ? TempFiles.In($"sunder_afpart_{i}.pdf") : ((i == 0) ? chosen : System.IO.Path.Combine(outDir, appSettings.FilePrefix + System.IO.Path.GetFileNameWithoutExtension(it.Path) + text5 + "_print" + appSettings.FileSuffix + ext)));
					string text7 = (sheetMode ? null : ((ext == ".pdf") ? text6 : null));
					string text8 = (sheetMode ? null : ((ext == ".pdf") ? null : text6));
					AiFixResult aiFixResult = AiFixEngine.Fix(it.Path, w, h, bleed, dpi, mode, sharpen, denoise, marks, text7, text8, null, demo && text8 != null, sr, cmykThis, crispText, proof: false, null, it.Page, trimWhite, srModel, cleanVal, autoCol, fixFace, afx.InkLimit, afx.RichBlack, afx.SkinGuard, afx.Deskew, afx.Descreen, afx.Dust, afx.Perspective, afx.Cutout, afx.CutoutBg, sheetMode ? text6 : null, sheetMode ? sheetTitle : null, sheetMode ? sheetNote : null);
					if (aiFixResult.Ok)
					{
						ok++;
						if (sheetMode & combinePdf)
						{
							partPdfs.Add(text6);
						}
						else if ((text7 != null) & combinePdf)
						{
							partPdfs.Add(text7);
						}
						else if (text7 != null)
						{
							Watermark.ApplyPdfIfDemo(text7);
						}
					}
					else
					{
						errors.Add(it.Label + ": " + (aiFixResult.Error ?? "failed"));
					}
				}
				if (combinePdf && partPdfs.Count > 0)
				{
					((IProgress<string>)busy).Report($"Combining {partPdfs.Count} pages into one PDF…");
					using PdfDocument pdfDocument = new PdfDocument();
					foreach (string item in partPdfs)
					{
						using PdfDocument pdfDocument2 = PdfReader.Open(item, PdfDocumentOpenMode.Import);
						foreach (PdfPage page in pdfDocument2.Pages)
						{
							pdfDocument.AddPage(page);
						}
					}
					pdfDocument.Save(chosen);
					Watermark.ApplyPdfIfDemo(chosen);
					foreach (string item2 in partPdfs)
					{
						try
						{
							File.Delete(item2);
						}
						catch
						{
						}
					}
				}
			});
			if (ok > 0)
			{
				string text2 = $"{ok} of {files.Count}";
				string text3;
				if (sheetMode)
				{
					text3 = " · before/after sheet";
				}
				else
				{
					text3 = (combinePdf ? " · one PDF" : "");
				}
				Telemetry.Log("export", "aifix", text2 + text3);
			}
			afJob.Finish(errors.Count == 0, (errors.Count > 0) ? errors[0] : "", ok, 0.0, $"{ok} of {files.Count}");
			if (errors.Count > 0)
			{
				Telemetry.Error("aifix", "export: " + errors[0]);
			}
			System.Windows.Controls.TextBlock statusText = StatusText;
			string text4;
			if (errors.Count != 0)
			{
				text4 = $"AI Fix: {ok} done, {errors.Count} failed — {errors[0]}";
			}
			else if (sheetMode)
			{
				text4 = $"Before & after sheet for {ok} design(s) → {chosen}";
			}
			else if (combinePdf)
			{
				text4 = $"AI Fix done · {ok} pages in one PDF → {chosen}";
			}
			else
			{
				text4 = ((files.Count == 1) ? ("AI Fix done → " + chosen) : $"AI Fix done · {ok} file(s) ({ext}) → {outDir}");
			}
			statusText.Text = text4;
			if (ok > 0 && files.Count > 1 && !combinePdf)
			{
				try
				{
					Process.Start(new ProcessStartInfo(outDir)
					{
						UseShellExecute = true
					});
				}
				catch
				{
				}
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = ((ex is OutOfMemoryException) ? Machine.OutOfMemoryText("fixing the images") : OutputFile.Explain(ex, "AI Fix error: "));
			Telemetry.Error("aifix", "export: " + ex.Message);
			afJob.Finish(ok: false, ex.Message);
		}
		finally
		{
			ExportBtn.IsEnabled = true;
			AfSetBusy(on: false);
			AfBlurOut();
		}
	}

	private async void EnsureDielineEngine()
	{
		if (!DielineEngine.IsAvailable)
		{
			if (!PromptWindow.Ask(this, "Dieline engine", "The packaging (dieline) engine needs a one-time download (about 33 MB).\n\nDownload it now?", "Download now", "Not now"))
			{
				StatusText.Text = "Dieline engine not installed.";
				return;
			}
			(bool, string) tuple = await DielineEngine.EnsureEngineAsync(new Progress<string>((string s) =>
			{
				StatusText.Text = s;
			}));
			if (!tuple.Item1)
			{
				StatusText.Text = "Dieline engine download failed: " + tuple.Item2;
				return;
			}
			StatusText.Text = "Dieline engine ready.";
			_dlUpdateAsked = true;
		}
		else if (!_dlUpdateAsked && _dlBoxes.Count == 0 && IsVisible && DielineEngine.UsesInstalledEngine)
		{
			DlReadout.Text = "Loading box styles…";
			Task<int> serverTask = VdpEngine.ServerVersionAsync();
			if (await Task.WhenAny(serverTask, Task.Delay(2500)) == serverTask)
			{
				_dlUpdateAsked = true;
				int result = serverTask.Result;
				if (_dlMode && result > 0 && result > VdpEngine.InstalledVersion && PromptWindow.Ask(this, "Print engine update", "A newer print engine is available (about 33 MB).\n\nUpdate now to get the latest box styles and dieline fixes?", "Update now", "Later"))
				{
					(bool, string) tuple2 = await VdpEngine.EnsureEngineAsync(new Progress<string>((string s) =>
					{
						StatusText.Text = s;
					}), force: true);
					StatusText.Text = (tuple2.Item1 ? "Print engine updated." : ("Engine update failed: " + tuple2.Item2));
					if (!DielineEngine.IsAvailable)
					{
						DlReadout.Text = "⚠ The engine is not installed — " + tuple2.Item2;
						return;
					}
				}
			}
		}
		if (_dlMode)
		{
			if (_dlBoxes.Count == 0)
			{
				DielineLoadCatalog();
			}
			else
			{
				DielineSchedulePreview();
			}
		}
	}

	private async void DielineLoadCatalog()
	{
		DlReadout.Text = "Loading box styles…";
		List<DielineBox> list = (_dlBoxes = await Task.Run(() => DielineEngine.Catalog()));
		DlExportNote.Text = ((DielineEngine.Look >= 3) ? "Export gives a 1:1 PDF with CutContour, Crease and Bleed spot colours on their own layers, plus an SVG and a DXF of the same name." : "Export gives a 1:1 PDF plus an SVG and a DXF of the same name.");
		_dlSuppressCombo = true;
		DlBoxCombo.Items.Clear();
		foreach (DielineBox item in list)
		{
			DlBoxCombo.Items.Add(item.Label);
		}
		_dlSuppressCombo = false;
		if (list.Count > 0)
		{
			DlBuildCatalogCards();
			DlBoxCombo.SelectedIndex = 0;
			DlShowCatalog();
		}
		else
		{
			DlReadout.Text = "Could not load box styles. Is the engine installed?";
		}
	}

	private static string DlThumbPath(DielineBox b)
	{
		double value = ((b.Defaults.Length != 0) ? b.Defaults[0] : 0.0);
		double value2 = ((b.Defaults.Length > 1) ? b.Defaults[1] : 0.0);
		double value3 = ((b.Defaults.Length > 2) ? b.Defaults[2] : 0.0);
		return System.IO.Path.Combine(DlThumbDir, $"{b.Key}_{value:0}x{value2:0}x{value3:0}_v{DielineEngine.Look}.png");
	}

	private void DlShowCatalog()
	{
		if (_dlBoxes.Count != 0)
		{
			DlCatalog.Visibility = Visibility.Visible;
			DlFillThumbsAsync();
		}
	}

	private void DlBuildCatalogCards()
	{
		DlCatalogWrap.Children.Clear();
		_dlCardImages.Clear();
		for (int i = 0; i < _dlBoxes.Count; i++)
		{
			DielineBox dielineBox = _dlBoxes[i];
			int idx = i;
			System.Windows.Controls.Image image = new System.Windows.Controls.Image
			{
				Height = 118.0,
				Stretch = Stretch.Uniform,
				Margin = new Thickness(6.0, 8.0, 6.0, 6.0)
			};
			System.Windows.Media.RenderOptions.SetBitmapScalingMode((DependencyObject)(object)image, BitmapScalingMode.HighQuality);
			string text = DlThumbPath(dielineBox);
			if (File.Exists(text))
			{
				try
				{
					BitmapImage bitmapImage = new BitmapImage();
					bitmapImage.BeginInit();
					bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
					bitmapImage.DecodePixelWidth = 512;
					bitmapImage.UriSource = new Uri(text);
					bitmapImage.EndInit();
					image.Source = bitmapImage;
				}
				catch
				{
				}
			}
			_dlCardImages[dielineBox.Key] = image;
			System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
			{
				Text = dielineBox.Label,
				FontSize = 12.8,
				FontWeight = FontWeights.Medium,
				TextWrapping = TextWrapping.Wrap,
				TextAlignment = TextAlignment.Center,
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(28, 28, 30)),
				Margin = new Thickness(10.0, 0.0, 10.0, 2.0),
				MinHeight = 32.0
			};
			System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
			{
				Text = dielineBox.Tag,
				FontSize = 10.5,
				TextAlignment = TextAlignment.Center,
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(142, 142, 147)),
				Margin = new Thickness(10.0, 0.0, 10.0, 10.0)
			};
			StackPanel stackPanel = new StackPanel();
			stackPanel.Children.Add(image);
			stackPanel.Children.Add(element);
			stackPanel.Children.Add(element2);
			Border card = new Border
			{
				Width = 205.0,
				Margin = new Thickness(8.0),
				Background = System.Windows.Media.Brushes.White,
				CornerRadius = new CornerRadius(14.0),
				BorderThickness = new Thickness(1.0),
				BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(228, 231, 236)),
				Cursor = System.Windows.Input.Cursors.Hand,
				Child = stackPanel
			};
			SolidColorBrush accent = new SolidColorBrush(System.Windows.Media.Color.FromRgb(242, 107, 29));
			card.MouseEnter += (object _, System.Windows.Input.MouseEventArgs _) =>
			{
				card.BorderBrush = accent;
				card.BorderThickness = new Thickness(1.6);
			};
			card.MouseLeave += (object _, System.Windows.Input.MouseEventArgs _) =>
			{
				card.BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(228, 231, 236));
				card.BorderThickness = new Thickness(1.0);
			};
			card.MouseLeftButtonUp += (object _, MouseButtonEventArgs _) =>
			{
				DlPickFromCatalog(idx);
			};
			DlCatalogWrap.Children.Add(card);
		}
	}

	private void DlPickFromCatalog(int idx)
	{
		DlCatalog.Visibility = Visibility.Collapsed;
		if (idx >= 0 && idx < _dlBoxes.Count)
		{
			if (DlBoxCombo.SelectedIndex == idx)
			{
				_fitOnNextRender = true;
				DielineSchedulePreview();
			}
			else
			{
				DlBoxCombo.SelectedIndex = idx;
			}
		}
	}

	private async Task DlFillThumbsAsync()
	{
		if (_dlThumbsRunning)
		{
			return;
		}
		_dlThumbsRunning = true;
		try
		{
			Directory.CreateDirectory(DlThumbDir);
			foreach (DielineBox b in _dlBoxes.ToList())
			{
				string thumb = DlThumbPath(b);
				if (File.Exists(thumb))
				{
					continue;
				}
				double d0 = ((b.Defaults.Length != 0) ? b.Defaults[0] : 100.0);
				double d1 = ((b.Defaults.Length > 1) ? b.Defaults[1] : 100.0);
				double d2 = ((b.Defaults.Length > 2) ? b.Defaults[2] : 100.0);
				if ((await Task.Run(() => DielineEngine.Preview(b.Key, d0, d1, d2, thumb, 2.0, card: true))).Ok && File.Exists(thumb) && _dlCardImages.TryGetValue(b.Key, out System.Windows.Controls.Image value))
				{
					try
					{
						BitmapImage bitmapImage = new BitmapImage();
						bitmapImage.BeginInit();
						bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
						bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
						bitmapImage.DecodePixelWidth = 512;
						bitmapImage.UriSource = new Uri(thumb);
						bitmapImage.EndInit();
						value.Source = bitmapImage;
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
		finally
		{
			_dlThumbsRunning = false;
		}
	}

	private void DlBoxChanged()
	{
		if (_dlSuppressCombo)
		{
			return;
		}
		int selectedIndex = DlBoxCombo.SelectedIndex;
		if (selectedIndex >= 0 && selectedIndex < _dlBoxes.Count)
		{
			DielineBox dielineBox = _dlBoxes[selectedIndex];
			_suppress = true;
			if (dielineBox.Defaults.Length >= 3)
			{
				DlBox1.Value = dielineBox.Defaults[0];
				DlBox2.Value = dielineBox.Defaults[1];
				DlBox3.Value = dielineBox.Defaults[2];
			}
			if (dielineBox.Labels.Length >= 3)
			{
				DlLabel1.Text = dielineBox.Labels[0] + " (mm)";
				DlLabel2.Text = dielineBox.Labels[1] + " (mm)";
				DlLabel3.Text = dielineBox.Labels[2] + " (mm)";
			}
			DlStudioBtn.Visibility = ((!StudioWindow.Offers(dielineBox.Key) || !StudioWindow.Available) ? Visibility.Collapsed : Visibility.Visible);
			Dl3DBtn.Visibility = ((dielineBox.ThicknessMin > 0.0 && dielineBox.ThicknessMax <= dielineBox.ThicknessMin) ? Visibility.Collapsed : Visibility.Visible);
			bool flag = dielineBox.Thickness > 0.0 && dielineBox.ThicknessMax > dielineBox.ThicknessMin;
			DlBoardRow.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
			if (flag)
			{
				DlBoardBox.Minimum = dielineBox.ThicknessMin;
				DlBoardBox.Maximum = dielineBox.ThicknessMax;
				DlBoardBox.SmallChange = ((dielineBox.ThicknessMax > 2.0) ? 0.5 : 0.1);
				DlBoardBox.Value = dielineBox.Thickness;
			}
			_suppress = false;
			RefreshDielineDimBar();
			_fitOnNextRender = true;
			DielineSchedulePreview();
		}
	}

	private double DlBoard()
	{
		if (DlBoardRow.Visibility != Visibility.Visible)
		{
			return 0.0;
		}
		return DlBoardBox.Value.GetValueOrDefault();
	}

	private void DielineSchedulePreview()
	{
		//IL_0022: Unknown result type (might be due to invalid IL or missing references)
		//IL_0027: Unknown result type (might be due to invalid IL or missing references)
		//IL_003d: Expected Obj, but got Unknown
		if (!_ready || _suppress || !_dlMode)
		{
			return;
		}
		if (_dlTimer == null)
		{
			_dlTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(300L)
			};
			_dlTimer.Tick += (object? _, EventArgs _) =>
			{
				_dlTimer.Stop();
				DielineRenderPreview();
			};
		}
		_dlTimer.Stop();
		_dlTimer.Start();
	}

	private async void DielineRenderPreview()
	{
		if (!_dlMode || _dlBoxes.Count == 0)
		{
			return;
		}
		int selectedIndex = DlBoxCombo.SelectedIndex;
		if (selectedIndex < 0 || selectedIndex >= _dlBoxes.Count)
		{
			return;
		}
		DielineBox box = _dlBoxes[selectedIndex];
		double l = DlBox1.Value.GetValueOrDefault();
		double w = DlBox2.Value.GetValueOrDefault();
		double d = DlBox3.Value.GetValueOrDefault();
		double t = DlBoard();
		string png = TempFiles.In($"sunder_dl_{++_dlPreviewSeq}.png");
		TempPrev(ref _dlPrevPng, png);
		try
		{
			DielineResult dielineResult = await Task.Run(() => DielineEngine.Preview(box.Key, l, w, d, png, 1.6, card: false, t));
			if (!_dlMode)
			{
				return;
			}
			if (!dielineResult.Ok || !File.Exists(png))
			{
				string text = dielineResult.Error ?? "no image";
				StatusText.Text = "Dieline: " + text;
				DlReadout.Text = "⚠ " + text;
				ExportBtn.IsEnabled = false;
				return;
			}
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
			bitmapImage.UriSource = new Uri(png);
			bitmapImage.EndInit();
			PreviewImage.Source = bitmapImage;
			_previewActualW = bitmapImage.PixelWidth;
			_previewActualH = bitmapImage.PixelHeight;
			_layout = new List<PlacedPage>();
			PreviewHint.Visibility = Visibility.Collapsed;
			ApplyZoom();
			DlDimBar.Visibility = Visibility.Visible;
			if (_fitOnNextRender)
			{
				_fitOnNextRender = false;
				ZoomToFit();
			}
			ExportBtn.IsEnabled = true;
			if (!dielineResult.Checked)
			{
				DlReadout.Text = $"{box.Label}  ·  {l:0.#} × {w:0.#} × {d:0.#} mm  ·  1:1 die-maker ready (blue cut, red fold, green bleed).";
			}
			else
			{
				double[] sizeMm = dielineResult.SizeMm;
				string value = ((sizeMm != null && sizeMm.Length >= 2) ? $"\nDie size {dielineResult.SizeMm[0]:0.#} × {dielineResult.SizeMm[1]:0.#} mm" : "");
				bool flag = box.ThicknessMin > 0.0 && box.ThicknessMax <= box.ThicknessMin;
				string value2 = ((dielineResult.Thickness > 0.0 && !flag && box.Key != "pillow" && box.Key != "bag") ? $"  ·  board {dielineResult.Thickness:0.##} mm" : "");
				sizeMm = dielineResult.CreaseMm;
				string value3 = ((sizeMm != null && sizeMm.Length >= 3) ? $"\nCrease to crease {dielineResult.CreaseMm[0]:0.##} × {dielineResult.CreaseMm[1]:0.##} × {dielineResult.CreaseMm[2]:0.##} mm" : "");
				DlReadout.Text = $"{box.Label}\n{(flag ? "Finished" : "Inside")} {l:0.#} × {w:0.#} × {d:0.#} mm{value2}{value3}{value}\n" + (dielineResult.DieClean ? "✓ Die check passed  ·  1:1 with a 3 mm bleed" : ("⚠ " + dielineResult.CheckText() + " — check the drawing before it goes to the die maker."));
			}
			StatusText.Text = "Dieline  ·  " + box.Label;
			SheetLabel.Text = box.Label;
			RefreshDielineDimBar();
			DlDimBar.Visibility = Visibility.Visible;
			try
			{
				File.Delete(png);
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = "Dieline preview error: " + ex.Message;
		}
	}

	private async void DielineExport()
	{
		if (_dlBoxes.Count == 0 || DlBoxCombo.SelectedIndex < 0)
		{
			StatusText.Text = "Pick a box style first.";
			return;
		}
		DielineBox box = _dlBoxes[DlBoxCombo.SelectedIndex];
		double l = DlBox1.Value.GetValueOrDefault();
		double w = DlBox2.Value.GetValueOrDefault();
		double d = DlBox3.Value.GetValueOrDefault();
		AppSettings appSettings = AppSettingsStore.Load();
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog();
		saveFileDialog.Filter = "PDF files (*.pdf)|*.pdf";
		saveFileDialog.Title = "Export dieline (PDF + SVG + DXF)";
		saveFileDialog.FileName = appSettings.FilePrefix + box.Key + "_dieline" + appSettings.FileSuffix + ".pdf";
		Microsoft.Win32.SaveFileDialog saveFileDialog2 = saveFileDialog;
		if (!OutputFile.Pick(this, saveFileDialog2, ".svg", ".dxf"))
		{
			return;
		}
		string pdf = saveFileDialog2.FileName;
		string svg = System.IO.Path.ChangeExtension(pdf, ".svg");
		string dxf = System.IO.Path.ChangeExtension(pdf, ".dxf");
		StatusText.Text = "Generating dieline…";
		ExportBtn.IsEnabled = false;
		double tBoard = DlBoard();
		JobMeter dlJob = JobMeter.Start("dieline", "export");
		try
		{
			DielineResult dielineResult = await Task.Run(() =>
			{
				DielineResult dielineResult2 = DielineEngine.Generate(box.Key, l, w, d, pdf, svg, dxf, tBoard);
				if (dielineResult2.Ok)
				{
					Watermark.ApplyPdfIfDemo(pdf);
					Watermark.ApplySvgIfDemo(svg);
				}
				return dielineResult2;
			});
			if (dielineResult.Ok)
			{
				double[] sizeMm = dielineResult.SizeMm;
				string text = ((sizeMm != null && sizeMm.Length >= 2) ? $"die {dielineResult.SizeMm[0]:0.#} × {dielineResult.SizeMm[1]:0.#} mm · " : "");
				sizeMm = dielineResult.PageMm;
				if (sizeMm != null && sizeMm.Length >= 2)
				{
					text += $"page {dielineResult.PageMm[0]:0.#} × {dielineResult.PageMm[1]:0.#} mm · ";
				}
				StatusText.Text = "Dieline done · " + text + "PDF + SVG + DXF → " + pdf;
				Telemetry.Log("export", "dieline", box.Key);
				string key = box.Key;
				string text2 = $"{l:0.#}x{w:0.#}x{d:0.#} mm";
				sizeMm = dielineResult.SizeMm;
				Telemetry.Log("dieline", key, text2 + ((sizeMm != null && sizeMm.Length >= 2) ? $" die {dielineResult.SizeMm[0]:0.#}x{dielineResult.SizeMm[1]:0.#}" : "") + (dielineResult.DieClean ? "" : $" CHECK open={dielineResult.OpenKnifeEnds} cross={dielineResult.CreaseThroughKnife}"));
				dlJob.Finish(ok: true, "", 1, SizeMbOf(pdf), $"{box.Key} {l:0.#}x{w:0.#}x{d:0.#} mm" + (dielineResult.DieClean ? "" : " check failed"));
				if (!dielineResult.DieClean)
				{
					StatusText.Text = "Dieline saved — but " + dielineResult.CheckText() + ". Check the PDF before it goes to the die maker.";
					PromptWindow.Info(this, "Check the die", "The die was saved, but the die check found that " + dielineResult.CheckText() + ".\n\nLook at the PDF closely before it goes to the die maker.");
				}
				try
				{
					Process.Start(new ProcessStartInfo(pdf)
					{
						UseShellExecute = true
					});
					return;
				}
				catch
				{
					return;
				}
			}
			StatusText.Text = OutputFile.Explain(dielineResult.Error ?? "", "Dieline failed: ");
			Telemetry.Error("dieline", "export: " + dielineResult.Error);
			dlJob.Finish(ok: false, dielineResult.Error, 0, 0.0, box.Key);
		}
		catch (Exception ex)
		{
			StatusText.Text = OutputFile.Explain(ex, "Dieline error: ");
			Telemetry.Error("dieline", "export: " + ex.Message);
			dlJob.Finish(ok: false, ex.Message, 0, 0.0, box.Key);
		}
		finally
		{
			ExportBtn.IsEnabled = true;
		}
	}

	private void SetVdpSource(bool csv)
	{
		_vdpCsv = csv;
		VdpNumberBtn.Appearance = (csv ? ControlAppearance.Secondary : ControlAppearance.Primary);
		VdpCsvBtn.Appearance = ((!csv) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		VdpNumberPanel.Visibility = (csv ? Visibility.Collapsed : Visibility.Visible);
		VdpCsvPanel.Visibility = ((!csv) ? Visibility.Collapsed : Visibility.Visible);
		VdpDataChanged();
	}

	private void SetGangAuto(bool auto)
	{
		_gangAuto = auto;
		GangManualBtn.Appearance = (auto ? ControlAppearance.Secondary : ControlAppearance.Primary);
		GangAutoBtn.Appearance = ((!auto) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		GangModeHint.Text = (auto ? "Auto: enter the final quantity you need for each design. The app fills one sheet in the right proportion and tells you the press run." : "Manual: set how many of each design go on the sheet (the press run is up to you).");
		GangRecompute();
	}

	private void GangAddDesigns()
	{
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "Designs (PDF, JPG, PNG)|*.pdf;*.jpg;*.jpeg;*.png|PDF (*.pdf)|*.pdf|Images (*.jpg, *.png)|*.jpg;*.jpeg;*.png",
			Title = "Add designs to gang up",
			Multiselect = true
		};
		if (openFileDialog.ShowDialog() != true)
		{
			return;
		}
		string[] fileNames = openFileDialog.FileNames;
		foreach (string path in fileNames)
		{
			try
			{
				AddGangRow(GangDesign.Load(path, CtxOps.ReadablePathKept));
			}
			catch (Exception ex)
			{
				StatusText.Text = "Could not add " + System.IO.Path.GetFileName(path) + ": " + ex.Message;
			}
		}
		GangRecompute();
	}

	private void AddGangRow(GangDesign d)
	{
		NumericBox numericBox = new NumericBox
		{
			Value = Math.Round(d.Wmm, 1),
			Minimum = 1.0,
			Maximum = 10000.0,
			SmallChange = 1.0
		};
		NumericBox numericBox2 = new NumericBox
		{
			Value = Math.Round(d.Hmm, 1),
			Minimum = 1.0,
			Maximum = 10000.0,
			SmallChange = 1.0
		};
		NumericBox numericBox3 = new NumericBox
		{
			Value = (_gangAuto ? 1000 : 10),
			Minimum = 1.0,
			Maximum = 10000000.0,
			SmallChange = 1.0,
			IsInteger = true
		};
		System.Windows.Controls.TextBlock element = new System.Windows.Controls.TextBlock
		{
			Text = d.Name + (d.IsImage ? "  (image)" : "  (pdf)"),
			FontWeight = FontWeights.Medium,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center
		};
		Wpf.Ui.Controls.Button button = new Wpf.Ui.Controls.Button
		{
			Content = "✕",
			Appearance = ControlAppearance.Secondary,
			Padding = new Thickness(8.0, 2.0, 8.0, 2.0)
		};
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		Grid.SetColumn(element, 0);
		Grid.SetColumn(button, 1);
		grid.Children.Add(element);
		grid.Children.Add(button);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(8.0)
		});
		grid2.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Width (mm)",
			Foreground = LabelBrush,
			Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
		});
		stackPanel.Children.Add(numericBox);
		StackPanel stackPanel2 = new StackPanel();
		stackPanel2.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Height (mm)",
			Foreground = LabelBrush,
			Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
		});
		stackPanel2.Children.Add(numericBox2);
		Grid.SetColumn(stackPanel, 0);
		Grid.SetColumn(stackPanel2, 2);
		grid2.Children.Add(stackPanel);
		grid2.Children.Add(stackPanel2);
		StackPanel stackPanel3 = new StackPanel
		{
			Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
		};
		stackPanel3.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Quantity",
			Foreground = LabelBrush,
			Margin = new Thickness(0.0, 0.0, 0.0, 3.0)
		});
		stackPanel3.Children.Add(numericBox3);
		StackPanel stackPanel4 = new StackPanel();
		stackPanel4.Children.Add(grid);
		stackPanel4.Children.Add(grid2);
		stackPanel4.Children.Add(stackPanel3);
		Border border = new Border
		{
			Background = System.Windows.Media.Brushes.White,
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(22, 0, 0, 0)),
			BorderThickness = new Thickness(1.0),
			CornerRadius = new CornerRadius(10.0),
			Padding = new Thickness(10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			Child = stackPanel4
		};
		GangRow row = new GangRow
		{
			Design = d,
			W = numericBox,
			H = numericBox2,
			Qty = numericBox3,
			Root = border
		};
		numericBox.ValueChanged += (object? _, EventArgs _) =>
		{
			GangRecompute();
		};
		numericBox2.ValueChanged += (object? _, EventArgs _) =>
		{
			GangRecompute();
		};
		numericBox3.ValueChanged += (object? _, EventArgs _) =>
		{
			GangRecompute();
		};
		button.Click += (object _, RoutedEventArgs _) =>
		{
			_gangRows.Remove(row);
			GangList.Children.Remove(border);
			GangRecompute();
		};
		_gangRows.Add(row);
		GangList.Children.Add(border);
	}

	private (double Wpt, double Hpt) GangSheetSize()
	{
		var (num, num2) = SelectedSheetMm();
		if (_landscape && num < num2)
		{
			double num3 = num2;
			num2 = num;
			num = num3;
		}
		return (Wpt: Units.MmToPt(num), Hpt: Units.MmToPt(num2));
	}

	private void GangRecompute()
	{
		if (!_ready || _suppress)
		{
			return;
		}
		GangEmptyHint.Visibility = ((_gangRows.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
		if (_gangRows.Count == 0)
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			PreviewBox.Width = double.NaN;
			PreviewBox.Height = double.NaN;
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Visible;
			GangReadoutBox.Visibility = Visibility.Collapsed;
			ExportBtn.IsEnabled = false;
			StatusText.Text = "Add designs to gang up";
			SheetLabel.Text = "—";
			return;
		}
		List<GangDesign> list = new List<GangDesign>();
		List<GangInput> list2 = new List<GangInput>();
		for (int i = 0; i < _gangRows.Count; i++)
		{
			GangRow gangRow = _gangRows[i];
			gangRow.Design.Wmm = gangRow.W.Value ?? gangRow.Design.Wmm;
			gangRow.Design.Hmm = gangRow.H.Value ?? gangRow.Design.Hmm;
			int val = (int)Math.Round(gangRow.Qty.Value ?? 1.0);
			list.Add(gangRow.Design);
			list2.Add(new GangInput(i, Units.MmToPt(gangRow.Design.Wmm), Units.MmToPt(gangRow.Design.Hmm), Math.Max(0, val)));
		}
		(double Wpt, double Hpt) tuple = GangSheetSize();
		double item = tuple.Wpt;
		double item2 = tuple.Hpt;
		double gapPt = Units.MmToPt(Units.ToMm(GapBox.Value.GetValueOrDefault(), _unit));
		double marginPt = Units.MmToPt(Units.ToMm(MarginBox.Value.GetValueOrDefault(), _unit));
		bool valueOrDefault = DieMarksCheck.IsChecked == true;
		double cornerPt = (valueOrDefault ? DieMarks.KeepPt : 0.0);
		GangRun.SheetResult result = (_gangAuto ? GangRun.OptimizeOneSheet(list2, item, item2, gapPt, marginPt, allowRotate: true, cornerPt) : GangRun.PackOneSheet(list2, item, item2, gapPt, marginPt, allowRotate: true, cornerPt));
		_gangResult = result;
		_gangDesigns = list;
		_gangSheetWpt = item;
		_gangSheetHpt = item2;
		try
		{
			GangRender.BuildPreview(list, result, item, item2, _previewPdf, regMarks: false, colorBar: false, valueOrDefault, MarkSet.Clone(_marks), "gangup");
			_layout = new List<PlacedPage>();
			DisplayPreview();
			PreviewHint.Visibility = Visibility.Collapsed;
		}
		catch (Exception ex)
		{
			StatusText.Text = "Preview error: " + ex.Message;
		}
		GangReadoutBox.Visibility = Visibility.Visible;
		if (_gangAuto)
		{
			string value = string.Join("   ", _gangRows.Select((GangRow r, int num2) => $"{Nm(num2)} ×{result.SheetCounts.GetValueOrDefault(num2, 0)}"));
			string value2 = string.Join(",  ", _gangRows.Select((GangRow r, int num2) => $"{Nm(num2)} {result.SheetCounts.GetValueOrDefault(num2, 0) * result.RunLength}"));
			GangReadout.Text = $"On the plate:  {value}\nPress run:  {result.RunLength} sheets\nProduces:  {value2}";
		}
		else
		{
			int num = result.Overflow.Values.Sum();
			GangReadout.Text = ((num > 0) ? $"Placed {result.Placements.Count} on the sheet. {num} did not fit — reduce quantities or use a bigger sheet." : $"All {result.Placements.Count} pieces fit on one sheet.");
		}
		ExportBtn.IsEnabled = result.Placements.Count > 0;
		StatusText.Text = $"Gang up  ·  {list.Count} design(s)  ·  {result.Placements.Count} on plate" + (_gangAuto ? $"  ·  run {result.RunLength}" : "") + MarksNote(GangRender.LastPreviewMarks);
		SheetLabel.Text = "Single plate";
		string Nm(int index)
		{
			return System.IO.Path.GetFileNameWithoutExtension(_gangRows[index].Design.Name);
		}
	}

	private void DisplayPreview()
	{
		byte[] array = File.ReadAllBytes(_previewPdf);
		SizeF pageSize = Conversion.GetPageSize(array, 0);
		double dpi = Machine.PreviewDpi(pageSize.Width, pageSize.Height);
		using SKBitmap bmp = PdfRaster.Bytes(array, 0, dpi);
		BitmapImage source = ToBitmapImage(bmp);
		PreviewImage.Source = source;
		_previewActualW = (double)pageSize.Width / 72.0 * 96.0;
		_previewActualH = (double)pageSize.Height / 72.0 * 96.0;
		ApplyZoom();
		if (_fitOnNextRender)
		{
			_fitOnNextRender = false;
			ZoomToFit();
		}
	}

	private void GangExport()
	{
		if (_gangResult == null || _gangResult.Placements.Count == 0)
		{
			StatusText.Text = "Add designs first.";
			return;
		}
		AppSettings appSettings = AppSettingsStore.Load();
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			Filter = "PDF files (*.pdf)|*.pdf",
			Title = "Export gang-up plate",
			FileName = appSettings.FilePrefix + "gangup" + appSettings.FileSuffix + ".pdf"
		};
		saveFileDialog.Beside(_gangRows.FirstOrDefault()?.Design.Path);
		if (!OutputFile.Pick(this, saveFileDialog))
		{
			return;
		}
		JobMeter jobMeter = JobMeter.Start("gangup", "export", null, _gangResult.Placements.Count);
		try
		{
			GangRender.Export(_gangDesigns, _gangResult, _gangSheetWpt, _gangSheetHpt, saveFileDialog.FileName, cropTicks: true, regMarks: false, colorBar: false, DieMarksCheck.IsChecked == true, MarkSet.Clone(_marks), System.IO.Path.GetFileName(saveFileDialog.FileName));
			Watermark.ApplyPdfIfDemo(saveFileDialog.FileName);
			StatusText.Text = "Exported gang-up plate → " + saveFileDialog.FileName + (_gangAuto ? $"  (press run {_gangResult.RunLength} sheets)" : "");
			Telemetry.Log("export", "gangup", ExportInfo($"{_gangResult.Placements.Count} on plate" + (_gangAuto ? $", run {_gangResult.RunLength}" : "")));
			jobMeter.Finish(ok: true, "", 1, SizeMbOf(saveFileDialog.FileName), $"{_gangDesigns.Count} design(s), {_gangResult.Placements.Count} on plate");
			try
			{
				Process.Start(new ProcessStartInfo(saveFileDialog.FileName)
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = ((ex is OutOfMemoryException) ? Machine.OutOfMemoryText("exporting the plate") : OutputFile.Explain(ex, "Export error: "));
			Telemetry.Error("gangup", "export: " + ex.Message);
			jobMeter.Finish(ok: false, ex.Message);
		}
	}

	public Preset CapturePreset(string name)
	{
		if (_bfMode)
		{
			return BfCapturePreset(name);
		}
		Preset preset = new Preset
		{
			Name = name,
			Kind = "",
			Mode = (int)_mode,
			Rows = (RowsBox.Value ?? 1.0),
			Columns = (ColsBox.Value ?? 1.0),
			Gap = GapBox.Value.GetValueOrDefault(),
			Margin = MarginBox.Value.GetValueOrDefault(),
			Copies = (CopiesBox.Value ?? 1.0),
			Unit = (int)_unit,
			SheetIndex = ((SelectedSaved() == null) ? Math.Min(SheetCombo.SelectedIndex, SheetSizes.Presets.Length) : SheetSizes.Presets.Length),
			SheetName = (SelectedSaved()?.Name ?? "")
		};
		SavedSheet savedSheet = SelectedSaved();
		preset.CustomW = ((savedSheet != null) ? Units.FromMm(savedSheet.WidthMm, _unit) : CustomWBox.Value.GetValueOrDefault());
		SavedSheet savedSheet2 = SelectedSaved();
		preset.CustomH = ((savedSheet2 != null) ? Units.FromMm(savedSheet2.HeightMm, _unit) : CustomHBox.Value.GetValueOrDefault());
		preset.Landscape = _landscape;
		preset.Duplex = _duplex;
		preset.GangBackRotate = GangRotateCheck.IsChecked == true;
		preset.ResizeEnabled = ResizeCheck.IsChecked == true;
		preset.ResizeW = ResizeWBox.Value.GetValueOrDefault();
		preset.ResizeH = ResizeHBox.Value.GetValueOrDefault();
		preset.DieMarks = DieMarksCheck.IsChecked == true;
		preset.CreepMm = CreepBox.Value.GetValueOrDefault();
		preset.RotatePages = RotatePagesCheck.IsChecked == true;
		preset.TumbleBack = TumbleCheck.IsChecked == true;
		preset.PressX = PressXBox.Value.GetValueOrDefault();
		preset.PressY = PressYBox.Value.GetValueOrDefault();
		preset.PressRot = PressRotBox.Value.GetValueOrDefault();
		preset.PressTarget = Math.Clamp(PressTargetCombo.SelectedIndex, 0, 2);
		MarkSet.ToPreset(preset, _marks);
		preset.GapY = (_gapYLinked ? ((double?)null) : new double?(GapYBox.Value.GetValueOrDefault()));
		preset.GapList = GapListBox.Text ?? "";
		preset.SideMargins = SideMarginsCheck.IsChecked == true;
		preset.MarginTop = MarginTBox.Value.GetValueOrDefault();
		preset.MarginBottom = MarginBBox.Value.GetValueOrDefault();
		preset.MarginLeft = MarginLBox.Value.GetValueOrDefault();
		preset.MarginRight = MarginRBox.Value.GetValueOrDefault();
		preset.Placement = _placement;
		preset.BlockTurn = _blockTurn;
		preset.TrimBox = TrimBoxCheck.IsChecked == true;
		preset.CutFlow = Flows[Math.Clamp(CutFlowCombo.SelectedIndex, 0, Flows.Length - 1)];
		preset.CutRightToLeft = CutRtlCheck.IsChecked == true;
		preset.CutBottomToTop = CutBtuCheck.IsChecked == true;
		preset.FlipRule = FlipBox.Text ?? "";
		preset.ShuffleRule = ShuffleBox.Text ?? "";
		preset.LayoutCopiesX = (int)Math.Round(LayCopiesXBox.Value ?? 1.0);
		preset.LayoutCopiesY = (int)Math.Round(LayCopiesYBox.Value ?? 1.0);
		preset.SheetOrder = Math.Clamp(SheetOrderCombo.SelectedIndex, 0, 3);
		preset.BookletUp = _bkUp;
		preset.PerfectBound = _bkPerfect;
		preset.SheetsPerSignature = (int)Math.Round(BkSigBox.Value ?? 1.0);
		preset.EvenSignatures = BkEvenCheck.IsChecked == true;
		preset.CollatingMarks = BkCollateCheck.IsChecked == true;
		preset.BookletPrintAs = _bkPrintAs;
		preset.RightToLeft = BkRtlCheck.IsChecked == true;
		preset.BlanksInMiddle = BkMiddleCheck.IsChecked == true;
		preset.CreepMode = _creepMode;
		preset.CreepTotalMm = CreepTotalBox.Value.GetValueOrDefault();
		preset.PageSteps = ((_steps.Count > 0) ? PageSteps.CloneList(_steps) : null);
		return preset;
	}

	public void ApplyPreset(Preset p)
	{
		if (p.Kind == "border")
		{
			BfApplyPreset(p);
			return;
		}
		_suppress = true;
		_unit = (LengthUnit)p.Unit;
		SetActiveUnit(_unit);
		UpdateUnitLabels();
		RowsBox.Value = p.Rows;
		ColsBox.Value = p.Columns;
		GapBox.Value = p.Gap;
		MarginBox.Value = p.Margin;
		CopiesBox.Value = p.Copies;
		CustomWBox.Value = p.CustomW;
		CustomHBox.Value = p.CustomH;
		SelectPresetSheet(p.SheetIndex, p.SheetName);
		CustomPanel.Visibility = ((!IsCustomSelected()) ? Visibility.Collapsed : Visibility.Visible);
		RemoveSheetBtn.Visibility = ((SelectedSaved() == null) ? Visibility.Collapsed : Visibility.Visible);
		_landscape = p.Landscape;
		SetActiveOrientation(_landscape);
		_duplex = p.Duplex;
		SetActiveSides(_duplex);
		GangRotateCheck.IsChecked = p.GangBackRotate;
		_mode = (LayoutMode)p.Mode;
		UpdateModeTabs();
		ResizeCheck.IsChecked = p.ResizeEnabled;
		ResizePanel.Visibility = ((!p.ResizeEnabled) ? Visibility.Collapsed : Visibility.Visible);
		ResizeWBox.Value = p.ResizeW;
		ResizeHBox.Value = p.ResizeH;
		_resizeOn = p.ResizeEnabled;
		_resizeWmm = Units.ToMm(p.ResizeW, _unit);
		_resizeHmm = Units.ToMm(p.ResizeH, _unit);
		bool? dieMarks = p.DieMarks;
		if (dieMarks.HasValue)
		{
			bool valueOrDefault = dieMarks == true;
			DieMarksCheck.IsChecked = valueOrDefault;
		}
		CreepBox.Value = p.CreepMm;
		RotatePagesCheck.IsChecked = p.RotatePages;
		TumbleCheck.IsChecked = p.TumbleBack;
		PressXBox.Value = p.PressX;
		PressYBox.Value = p.PressY;
		PressRotBox.Value = p.PressRot;
		PressTargetCombo.SelectedIndex = Math.Clamp(p.PressTarget, 0, 2);
		SetMarks(MarkSet.FromPreset(p));
		SetPageSteps(p.PageSteps);
		_gapYLinked = !p.GapY.HasValue;
		GapYBox.Value = p.GapY ?? p.Gap;
		GapListBox.Text = p.GapList ?? "";
		SideMarginsCheck.IsChecked = p.SideMargins;
		MarginTBox.Value = p.MarginTop;
		MarginBBox.Value = p.MarginBottom;
		MarginLBox.Value = p.MarginLeft;
		MarginRBox.Value = p.MarginRight;
		_placement = Math.Clamp(p.Placement, 0, 2);
		int blockTurn = p.BlockTurn;
		bool flag = ((blockTurn == 90 || blockTurn == 180) ? true : false);
		_blockTurn = (flag ? p.BlockTurn : 0);
		TrimBoxCheck.IsChecked = p.TrimBox;
		CutFlowCombo.SelectedIndex = Math.Max(0, Array.IndexOf(Flows, ImpositionEngine.NormaliseFlow(p.CutFlow)));
		CutRtlCheck.IsChecked = p.CutRightToLeft;
		CutBtuCheck.IsChecked = p.CutBottomToTop;
		FlipBox.Text = p.FlipRule ?? "";
		ShuffleBox.Text = p.ShuffleRule ?? "";
		LayCopiesXBox.Value = Math.Max(1, p.LayoutCopiesX);
		LayCopiesYBox.Value = Math.Max(1, p.LayoutCopiesY);
		SheetOrderCombo.SelectedIndex = Math.Clamp(p.SheetOrder, 0, 3);
		switch (p.BookletUp)
		{
		case 4:
		case 8:
		case 16:
		case 32:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		_bkUp = (flag ? p.BookletUp : 2);
		_bkPerfect = p.PerfectBound;
		BkSigBox.Value = Math.Max(1, p.SheetsPerSignature);
		BkEvenCheck.IsChecked = p.EvenSignatures;
		BkCollateCheck.IsChecked = p.CollatingMarks;
		_bkPrintAs = Math.Clamp(p.BookletPrintAs, 0, 2);
		BkRtlCheck.IsChecked = p.RightToLeft;
		BkMiddleCheck.IsChecked = p.BlanksInMiddle;
		_creepMode = Math.Clamp(p.CreepMode, 0, 2);
		CreepTotalBox.Value = p.CreepTotalMm;
		Sync84Buttons();
		UpdatePanelForMode();
		_suppress = false;
		Recompute();
	}

	private void SetOrientation(bool landscape)
	{
		_landscape = landscape;
		SetActiveOrientation(landscape);
		Recompute();
	}

	private void SetSides(bool duplex)
	{
		_duplex = duplex;
		SetActiveSides(duplex);
		UpdatePanelForMode();
		_fitOnNextRender = true;
		Recompute();
	}

	private void ScheduleRecompute()
	{
		//IL_001a: Unknown result type (might be due to invalid IL or missing references)
		//IL_001f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0035: Expected Obj, but got Unknown
		if (!_ready || _suppress)
		{
			return;
		}
		if (_paramTimer == null)
		{
			_paramTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(200L)
			};
			_paramTimer.Tick += (object? _, EventArgs _) =>
			{
				_paramTimer.Stop();
				Recompute();
			};
		}
		_paramTimer.Stop();
		_paramTimer.Start();
	}

	internal static string FnClean(string? s)
	{
		if (s == null)
		{
			s = "";
		}
		char[] invalidFileNameChars = System.IO.Path.GetInvalidFileNameChars();
		foreach (char c in invalidFileNameChars)
		{
			s = s.Replace(c.ToString(), "");
		}
		if (s.Length <= 40)
		{
			return s;
		}
		return s.Substring(0, 40);
	}

	private void FnUpdateExample()
	{
		AppSettings appSettings = AppSettingsStore.Load();
		FnExample.Text = $"Example:  {appSettings.FilePrefix}card_24up{appSettings.FileSuffix}.pdf   (applies to app exports and right-click outputs)";
	}

	private void OverlayPrefsChanged()
	{
		if (!_suppress)
		{
			_ovShow = OvShowCheck.IsChecked == true;
			_ovScale = Math.Clamp((OvScaleBox.Value ?? 140.0) / 100.0, 0.5, 3.0);
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.ShowPageNumbers = _ovShow;
			appSettings.PageNumberScale = _ovScale;
			AppSettingsStore.Save(appSettings);
			ApplyZoom();
			if (StripActive)
			{
				ShowView(_currentView);
			}
		}
	}

	private ImpositionSettings BuildSettings()
	{
		ImpositionSettings impositionSettings = new ImpositionSettings
		{
			LayoutMode = _mode,
			Rows = (int)Math.Round(RowsBox.Value ?? 1.0),
			Columns = (int)Math.Round(ColsBox.Value ?? 1.0),
			GapMm = Units.ToMm(GapBox.Value.GetValueOrDefault(), _unit),
			MarginMm = Units.ToMm(MarginBox.Value.GetValueOrDefault(), _unit),
			Landscape = _landscape,
			Duplex = _duplex,
			DieCutMarks = (DieMarksCheck.IsChecked == true),
			CreepMm = CreepBox.Value.GetValueOrDefault(),
			RotatePages = (RotatePagesCheck.IsChecked == true),
			Copies = (int)Math.Round(CopiesBox.Value ?? 1.0),
			GangBackRotate = (GangRotateCheck.IsChecked == true),
			TumbleBack = (TumbleCheck.IsChecked == true),
			PressOffsetXMm = PressXBox.Value.GetValueOrDefault(),
			PressOffsetYMm = PressYBox.Value.GetValueOrDefault(),
			PressRotateDeg = PressRotBox.Value.GetValueOrDefault(),
			PressTarget = Math.Clamp(PressTargetCombo.SelectedIndex, 0, 2),
			ResizeEnabled = _resizeOn,
			ResizeWidthMm = _resizeWmm,
			ResizeHeightMm = _resizeHmm,
			ScaleMode = ScaleMode.ActualSize,
			FileName = ((_inputPath == null) ? "" : System.IO.Path.GetFileName(_inputPath)),
			MarkList = MarkSet.Clone(_marks),
			SpotInks = (MarkSet.NeedsSpotInks(_marks) ? SpotInks.Scan(_inputPath) : null)
		};
		Read84(impositionSettings);
		(impositionSettings.SheetWidthMm, impositionSettings.SheetHeightMm) = SelectedSheetMm();
		return impositionSettings;
	}

	private void Recompute()
	{
		if (!_ready || _suppress)
		{
			return;
		}
		if (ImposeTab && _pageCount > 0 && _pageCount <= 2 && (_mode == LayoutMode.NUp || _mode == LayoutMode.CutStack))
		{
			int num = Math.Max(1, (int)(RowsBox.Value ?? 1.0)) * Math.Max(1, (int)(ColsBox.Value ?? 1.0));
			if (DieMarksCheck.IsChecked == true && _sourceForm != null)
			{
				num = ImpositionEngine.PerSheet(_sourceForm, BuildSettings());
			}
			if ((int)(CopiesBox.Value ?? 1.0) != num)
			{
				_suppress = true;
				CopiesBox.Value = num;
				_suppress = false;
			}
		}
		if (_peMode)
		{
			PeRefresh();
			return;
		}
		if (_pdfMode)
		{
			PdfRecompute();
			return;
		}
		if (_gangMode)
		{
			GangRecompute();
			return;
		}
		if (_vdpMode)
		{
			VdpSchedulePreview();
			return;
		}
		if (_dlMode)
		{
			DielineSchedulePreview();
			return;
		}
		if (_estMode)
		{
			EstRecompute();
			return;
		}
		if (_sourceForm == null)
		{
			PreviewImage.Source = null;
			OverlayCanvas.Children.Clear();
			PreviewBox.Width = double.NaN;
			PreviewBox.Height = double.NaN;
			SyncSheetShadow();
			PreviewHint.Visibility = Visibility.Visible;
			ExportBtn.IsEnabled = false;
			StatusText.Text = "Open a PDF to begin";
			SheetLabel.Text = "—";
			return;
		}
		try
		{
			ImpositionSettings s = BuildSettings();
			_sheetCount = ImpositionEngine.CountSheets(_pageCount, s, _sourceForm);
			_viewCount = (SideBySide ? Math.Max(1, _sheetCount / 2) : _sheetCount);
			if (_mode == LayoutMode.SaddleStitch)
			{
				BookletStatusText(s);
			}
			if (_mode == LayoutMode.GangUp)
			{
				(int, int, int, int) tuple = ImpositionEngine.GangFit(_sourceForm, s);
				CopiesBox.Maximum = Math.Max(1, tuple.Item1);
				string value = ((tuple.Item4 > 0) ? $"  ·  {tuple.Item3} upright + {tuple.Item4} rotated" : "");
				GangFitHint.Text = ((tuple.Item2 >= tuple.Item1) ? $"Sheet is full — up to {tuple.Item1} fit on this sheet{value}." : $"Placing {tuple.Item2} of up to {tuple.Item1} that fit on this sheet{value}.");
			}
			ExportBtn.IsEnabled = true;
			ShowView(Math.Clamp(_currentView, 0, _viewCount - 1));
		}
		catch (Exception ex)
		{
			StatusText.Text = "Error: " + ex.Message;
		}
	}

	private void SetPreviewStrip(bool all)
	{
		_stripMode = all;
		ViewSingleBtn.Appearance = (all ? ControlAppearance.Secondary : ControlAppearance.Primary);
		ViewAllBtn.Appearance = ((!all) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		if (_sourceForm != null)
		{
			if (all)
			{
				ShowView(_currentView);
				return;
			}
			StripExitVisual();
			ShowView(_currentView);
		}
	}

	private void StripExitVisual()
	{
		_stripToken++;
		StripHost.Children.Clear();
		_stripCells.Clear();
		_thumbWaiters.Clear();
		_thumbQueue.Clear();
		_thumbQueued.Clear();
		StripHost.Visibility = Visibility.Collapsed;
		PreviewBox.Visibility = Visibility.Visible;
	}

	private void StripBuild()
	{
		_stripToken++;
		StripHost.Children.Clear();
		_stripCells.Clear();
		_thumbWaiters.Clear();
		_thumbQueue.Clear();
		_thumbQueued.Clear();
		PreviewBox.Visibility = Visibility.Collapsed;
		PreviewImage.Source = null;
		SyncSheetShadow();
		PreviewHint.Visibility = Visibility.Collapsed;
		StripHost.Visibility = Visibility.Visible;
		if (_sourceForm == null)
		{
			return;
		}
		ImpositionSettings settings = BuildSettings();
		int viewCount = _viewCount;
		int num = Math.Min(viewCount, 400);
		double faceW = Math.Clamp(((PreviewScroll.ViewportWidth <= 0.0) ? 900.0 : PreviewScroll.ViewportWidth) - 170.0, 320.0, 1300.0) * _stripScale;
		_sourceForm.PageNumber = 1;
		double num2 = Math.Max(Src.W(_sourceForm), Src.H(_sourceForm));
		_thumbDpi = Math.Clamp(200.0 / (num2 / 72.0), 18.0, 110.0);
		for (int i = 0; i < num; i++)
		{
			List<System.Windows.Controls.Image> list = new List<System.Windows.Controls.Image>();
			FrameworkElement element;
			try
			{
				element = (SideBySide ? StripPairFace(settings, i, faceW, list) : StripSheetFace(settings, i, faceW, list));
			}
			catch
			{
				continue;
			}
			System.Windows.Controls.TextBlock element2 = new System.Windows.Controls.TextBlock
			{
				Text = (SideBySide ? "Front + back " : "Sheet ") + (i + 1) + " of " + viewCount,
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(110, 110, 115)),
				FontSize = 12.0,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 6.0, 0.0, 0.0)
			};
			StackPanel stackPanel = new StackPanel
			{
				Margin = new Thickness(0.0, 0.0, 0.0, 22.0),
				Cursor = System.Windows.Input.Cursors.Hand,
				Tag = i
			};
			stackPanel.Children.Add(element);
			stackPanel.Children.Add(element2);
			int captured = i;
			stackPanel.MouseLeftButtonDown += (object _, MouseButtonEventArgs e) =>
			{
				SetPreviewStrip(all: false);
				ShowView(captured);
				e.Handled = true;
			};
			StripHost.Children.Add(stackPanel);
			_stripCells.Add((stackPanel, list));
		}
		if (num < viewCount)
		{
			StripHost.Children.Add(new System.Windows.Controls.TextBlock
			{
				Text = $"Showing the first {num} of {viewCount} - use Single view to walk the rest.",
				Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 140, 148)),
				FontSize = 12.5,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				Margin = new Thickness(0.0, 4.0, 0.0, 10.0)
			});
		}
		SheetLabel.Text = $"All · {num} of {viewCount}";
		Wpf.Ui.Controls.Button prevBtn = PrevBtn;
		bool isEnabled = (NextBtn.IsEnabled = num > 1);
		prevBtn.IsEnabled = isEnabled;
		((DispatcherObject)this).Dispatcher.BeginInvoke((DispatcherPriority)6, (Delegate)new Action(StripSyncVisible));
	}

	private FrameworkElement StripSheetFace(ImpositionSettings settings, int sheetIndex, double faceW, List<System.Windows.Controls.Image> imgs)
	{
		//IL_02a4: Unknown result type (might be due to invalid IL or missing references)
		//IL_02b6: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bb: Unknown result type (might be due to invalid IL or missing references)
		//IL_02dd: Unknown result type (might be due to invalid IL or missing references)
		//IL_02e2: Unknown result type (might be due to invalid IL or missing references)
		(double SheetWidthPt, double SheetHeightPt, List<PlacedPage> Pages) tuple = ImpositionEngine.Layout(_sourceForm, _pageCount, settings, sheetIndex);
		double item = tuple.SheetWidthPt;
		double item2 = tuple.SheetHeightPt;
		List<PlacedPage> item3 = tuple.Pages;
		double num = faceW / item;
		Canvas canvas = new Canvas
		{
			Width = faceW,
			Height = item2 * num,
			Background = System.Windows.Media.Brushes.White
		};
		foreach (PlacedPage item4 in item3)
		{
			double num2 = item4.XPt * num;
			double num3 = item4.YPt * num;
			double num4 = item4.WidthPt * num;
			double num5 = item4.HeightPt * num;
			if (!(num4 < 2.0) && !(num5 < 2.0))
			{
				int num6 = ((int)Math.Round(item4.Rotation) % 360 + 360) % 360;
				bool flag = ((num6 == 90 || num6 == 270) ? true : false);
				double num7 = (flag ? num5 : num4);
				flag = ((num6 == 90 || num6 == 270) ? true : false);
				double num8 = (flag ? num4 : num5);
				System.Windows.Controls.Image image = new System.Windows.Controls.Image
				{
					Width = num7,
					Height = num8,
					Stretch = Stretch.Fill,
					Tag = item4.PageNumber
				};
				if (num6 != 0)
				{
					image.RenderTransform = new RotateTransform(num6, num7 / 2.0, num8 / 2.0);
				}
				Canvas.SetLeft(image, num2 + (num4 - num7) / 2.0);
				Canvas.SetTop(image, num3 + (num5 - num8) / 2.0);
				canvas.Children.Add(image);
				imgs.Add(image);
				Border element = new Border
				{
					Width = num4,
					Height = num5,
					BorderBrush = PinkBrush,
					BorderThickness = new Thickness(0.8),
					IsHitTestVisible = false
				};
				Canvas.SetLeft(element, num2);
				Canvas.SetTop(element, num3);
				canvas.Children.Add(element);
				if (_ovShow)
				{
					System.Windows.Controls.TextBlock textBlock = new System.Windows.Controls.TextBlock
					{
						Text = item4.PageNumber.ToString(),
						Foreground = PinkBrush,
						FontWeight = FontWeights.SemiBold,
						FontSize = Math.Clamp(Math.Min(num4, num5) * 0.26 * _ovScale, 8.0, 70.0),
						IsHitTestVisible = false
					};
					textBlock.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
					Size desiredSize = textBlock.DesiredSize;
					Canvas.SetLeft(textBlock, num2 + (num4 - desiredSize.Width) / 2.0);
					desiredSize = textBlock.DesiredSize;
					Canvas.SetTop(textBlock, num3 + (num5 - desiredSize.Height) / 2.0);
					canvas.Children.Add(textBlock);
				}
			}
		}
		return new Border
		{
			Child = canvas,
			Background = System.Windows.Media.Brushes.White,
			BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(201, 203, 209)),
			BorderThickness = new Thickness(1.0),
			Effect = new DropShadowEffect
			{
				BlurRadius = 16.0,
				ShadowDepth = 3.0,
				Opacity = 0.2,
				Color = Colors.Black
			}
		};
	}

	private FrameworkElement StripPairFace(ImpositionSettings settings, int pairIndex, double faceW, List<System.Windows.Controls.Image> imgs)
	{
		double faceW2 = Math.Max(160.0, (faceW - 18.0) / 2.0);
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			Children = { (UIElement)StripSheetFace(settings, pairIndex * 2, faceW2, imgs) }
		};
		FrameworkElement frameworkElement = StripSheetFace(settings, pairIndex * 2 + 1, faceW2, imgs);
		frameworkElement.Margin = new Thickness(18.0, 0.0, 0.0, 0.0);
		stackPanel.Children.Add(frameworkElement);
		return stackPanel;
	}

	private void StripOnScroll()
	{
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Expected Obj, but got Unknown
		if (!StripVisualOn)
		{
			return;
		}
		if (_stripScrollTimer == null)
		{
			_stripScrollTimer = new DispatcherTimer
			{
				Interval = TimeSpan.FromMilliseconds(120L)
			};
			_stripScrollTimer.Tick += (object? _, EventArgs _) =>
			{
				_stripScrollTimer.Stop();
				StripSyncVisible();
			};
		}
		_stripScrollTimer.Stop();
		_stripScrollTimer.Start();
	}

	private void StripSyncVisible()
	{
		//IL_005b: Unknown result type (might be due to invalid IL or missing references)
		//IL_0066: Unknown result type (might be due to invalid IL or missing references)
		//IL_006b: Unknown result type (might be due to invalid IL or missing references)
		if (!StripVisualOn)
		{
			return;
		}
		double num = Math.Max(200.0, PreviewScroll.ViewportHeight);
		foreach (var (frameworkElement, list) in _stripCells)
		{
			double y;
			try
			{
				Point val = frameworkElement.TranslatePoint(new Point(0.0, 0.0), PreviewScroll);
				y = val.Y;
			}
			catch
			{
				continue;
			}
			bool flag = y + frameworkElement.ActualHeight > (0.0 - num) * 1.5 && y < num * 2.5;
			foreach (System.Windows.Controls.Image item in list)
			{
				if (flag)
				{
					if (item.Source == null && item.Tag is int page)
					{
						RequestThumb(page, item);
					}
				}
				else if (item.Source != null)
				{
					item.Source = null;
				}
			}
		}
	}

	private void RequestThumb(int page, System.Windows.Controls.Image img)
	{
		if (_thumbCache.TryGetValue(page, out ImageSource value))
		{
			img.Source = value;
			return;
		}
		if (!_thumbWaiters.TryGetValue(page, out List<System.Windows.Controls.Image> value2))
		{
			value2 = new List<System.Windows.Controls.Image>();
			_thumbWaiters[page] = value2;
		}
		if (!value2.Contains(img))
		{
			value2.Add(img);
		}
		if (_thumbQueued.Add(page))
		{
			_thumbQueue.Enqueue(page);
		}
		PumpThumbs();
	}

	private void ThumbsForget()
	{
		_srcGen++;
		_thumbCache.Clear();
		_thumbQueue.Clear();
		_thumbQueued.Clear();
		_thumbWaiters.Clear();
	}

	private async void PumpThumbs()
	{
		if (_thumbWorking)
		{
			return;
		}
		_thumbWorking = true;
		try
		{
			while (_thumbQueue.Count > 0 && StripVisualOn)
			{
				string thumbSrc = SourcePath;
				int gen = _srcGen;
				if (thumbSrc == null)
				{
					break;
				}
				int page = _thumbQueue.Dequeue();
				_thumbQueued.Remove(page);
				if (_thumbCache.ContainsKey(page))
				{
					DeliverThumb(page);
					continue;
				}
				double dpi = (Machine.IsTight ? Math.Max(18.0, _thumbDpi * 0.75) : _thumbDpi);
				ImageSource made = null;
				await Task.Run(() =>
				{
					try
					{
						using SKBitmap bmp = PdfRaster.Page(thumbSrc, page - 1, dpi);
						BitmapImage bitmapImage = ToBitmapImage(bmp);
						if (((Freezable)bitmapImage).CanFreeze)
						{
							((Freezable)bitmapImage).Freeze();
						}
						made = bitmapImage;
					}
					catch
					{
					}
				});
				if (gen != _srcGen)
				{
					continue;
				}
				if (made != null)
				{
					if (_thumbCache.Count > Machine.ThumbCacheMax)
					{
						EvictThumbs();
					}
					_thumbCache[page] = made;
				}
				DeliverThumb(page);
			}
		}
		finally
		{
			_thumbWorking = false;
		}
	}

	private void DeliverThumb(int page)
	{
		if (!_thumbWaiters.TryGetValue(page, out List<System.Windows.Controls.Image> value))
		{
			return;
		}
		_thumbWaiters.Remove(page);
		if (!_thumbCache.TryGetValue(page, out ImageSource value2))
		{
			return;
		}
		foreach (System.Windows.Controls.Image item in value)
		{
			if (item.Source == null)
			{
				item.Source = value2;
			}
		}
	}

	private void EvictThumbs()
	{
		List<int> list = new List<int>();
		foreach (int key in _thumbCache.Keys)
		{
			if (!_thumbWaiters.ContainsKey(key))
			{
				list.Add(key);
				if (list.Count >= 80)
				{
					break;
				}
			}
		}
		foreach (int item in list)
		{
			_thumbCache.Remove(item);
		}
	}

	private void StripScrollTo(int index)
	{
		_currentView = Math.Clamp(index, 0, _viewCount - 1);
		int count = StripHost.Children.Count;
		if (_currentView < count && StripHost.Children[_currentView] is FrameworkElement frameworkElement)
		{
			frameworkElement.BringIntoView();
		}
		SheetLabel.Text = (SideBySide ? "Pair " : "Sheet ") + (_currentView + 1) + " of " + _viewCount;
		PrevBtn.IsEnabled = _currentView > 0;
		NextBtn.IsEnabled = _currentView < _viewCount - 1;
	}

	private void ShowView(int index)
	{
		//IL_0112: Unknown result type (might be due to invalid IL or missing references)
		//IL_0117: Unknown result type (might be due to invalid IL or missing references)
		if (_sourceForm == null || _viewCount <= 0)
		{
			return;
		}
		if (StripActive)
		{
			if (!StripVisualOn)
			{
				StripBuild();
			}
			else
			{
				if (index != _currentView)
				{
					StripScrollTo(index);
					return;
				}
				StripBuild();
			}
			_currentView = Math.Clamp(index, 0, _viewCount - 1);
			return;
		}
		_currentView = Math.Clamp(index, 0, _viewCount - 1);
		_highlightLink = -1;
		double cw;
		double ch;
		int ticket;
		try
		{
			ImpositionSettings s = BuildSettings();
			PreviewInfo previewInfo = (SideBySide ? ImpositionEngine.RenderDuplexPreview(_sourceForm, _pageCount, _previewPdf, s, _currentView) : ImpositionEngine.RenderPreview(_sourceForm, _pageCount, _previewPdf, s, _currentView));
			_canvasWpt = previewInfo.CanvasWpt;
			_canvasHpt = previewInfo.CanvasHpt;
			_layout = previewInfo.Pages;
			_sheetRectPt = new Rect(previewInfo.SheetXPt, previewInfo.SheetYPt, previewInfo.SheetWpt, previewInfo.SheetHpt);
			byte[] bytes = File.ReadAllBytes(_previewPdf);
			double dpi = Machine.PreviewDpi(previewInfo.CanvasWpt, previewInfo.CanvasHpt);
			cw = previewInfo.CanvasWpt;
			ch = previewInfo.CanvasHpt;
			ticket = ++_previewTicket;
			string module;
			int pages;
			if (PromptWindow.Headless)
			{
				using SKBitmap bmp = PdfRaster.Bytes(bytes, 0, dpi);
				Show(ToBitmapImage(bmp));
			}
			else
			{
				module = CurrentModuleId();
				pages = _pageCount;
				PreviewDraw(Draw);
			}
			System.Windows.Controls.TextBlock statusText = StatusText;
			statusText.Text = _mode switch
			{
				LayoutMode.SaddleStitch => $"{_pageCount} page(s)  ·  {BookletPlan.For(_pageCount, s).Physical} folded sheet(s)", 
				LayoutMode.GangUp => $"{ImpositionEngine.GangFit(_sourceForm, s).Placed} up  ·  Dutch cut  ·  {(_duplex ? "front + back" : "single side")}", 
				_ => PressSummary(s), 
			} + DieNote(s) + MarksNote(ImpositionEngine.LastPreviewMarks);
			SheetLabel.Text = (SideBySide ? $"Front + back  ·  {_currentView + 1} of {_viewCount}" : $"Sheet {_currentView + 1} of {_viewCount}");
			PrevBtn.IsEnabled = _currentView > 0;
			NextBtn.IsEnabled = _currentView < _viewCount - 1;
			void Draw()
			{
				JobMeter job = JobMeter.Start(module, "preview", null, pages, quietUnlessSlow: true);
				Task.Run(() =>
				{
					try
					{
						using SKBitmap bmp2 = PdfRaster.Bytes(bytes, 0, dpi);
						BitmapImage bi = ToBitmapImage(bmp2);
						((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
						{
							Show(bi);
							job.Finish(ok: true);
						}), Array.Empty<object>());
					}
					catch (Exception ex2)
					{
						Exception ex3 = ex2;
						Exception rex = ex3;
						((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
						{
							job.Finish(ok: false, rex.Message);
							if (ticket == _previewTicket)
							{
								StatusText.Text = ((rex is OutOfMemoryException) ? Machine.OutOfMemoryText("drawing the preview") : ("Preview error: " + rex.Message));
							}
						}), Array.Empty<object>());
					}
					finally
					{
						((DispatcherObject)this).Dispatcher.BeginInvoke((Delegate)new Action(PreviewDrawn), Array.Empty<object>());
					}
				});
			}
		}
		catch (Exception ex)
		{
			StatusText.Text = "Preview error: " + ex.Message;
		}
		void Show(BitmapImage bi)
		{
			if (ticket == _previewTicket)
			{
				PreviewImage.Source = bi;
				_previewActualW = cw / 72.0 * 96.0;
				_previewActualH = ch / 72.0 * 96.0;
				PreviewHint.Visibility = Visibility.Collapsed;
				ApplyZoom();
				if (_fitOnNextRender)
				{
					_fitOnNextRender = false;
					ZoomToFit();
				}
			}
		}
	}

	private void PreviewDraw(Action draw)
	{
		_previewQueue.Ask(draw);
	}

	private void PreviewDrawn()
	{
		_previewQueue.Done();
	}

	private void ApplyZoom()
	{
		bool afSideActive = AfSideActive;
		if ((PreviewImage.Source == null && !afSideActive) || _previewActualW <= 0.0)
		{
			SyncSheetShadow();
			return;
		}
		PreviewBox.Width = _previewActualW * _zoom + (double)(afSideActive ? 16 : 0);
		PreviewBox.Height = _previewActualH * _zoom;
		ZoomLabel.Text = Math.Round(_zoom * 100.0) + "%";
		DrawOverlay();
		SyncSheetShadow();
	}

	private void SyncSheetShadow()
	{
		SheetShadow.Visibility = ((PreviewImage.Source == null && AfSideGrid.Visibility != Visibility.Visible) ? Visibility.Collapsed : Visibility.Visible);
	}

	private void DrawOverlay()
	{
		if (_peMode)
		{
			PeRedraw();
			return;
		}
		if (_vdpMode)
		{
			VdpDrawOverlay();
			return;
		}
		if (_bfMode)
		{
			BfDrawGuide();
			return;
		}
		OverlayCanvas.Children.Clear();
		if (_layout.Count == 0 || _canvasWpt <= 0.0 || _canvasHpt <= 0.0)
		{
			return;
		}
		double width = PreviewBox.Width;
		double height = PreviewBox.Height;
		double num = width / _canvasWpt;
		double num2 = height / _canvasHpt;
		foreach (PlacedPage item in _layout)
		{
			double length = item.XPt * num;
			double length2 = item.YPt * num2;
			double num3 = item.WidthPt * num;
			double num4 = item.HeightPt * num2;
			if (num3 < 4.0 || num4 < 4.0)
			{
				continue;
			}
			double mm = item.WidthPt / 2.834645669291339;
			double mm2 = item.HeightPt / 2.834645669291339;
			string text = $"{Math.Round(Units.FromMm(mm, _unit), 1)} × {Math.Round(Units.FromMm(mm2, _unit), 1)} {Units.Suffix(_unit)}";
			StackPanel stackPanel = new StackPanel
			{
				HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
				VerticalAlignment = VerticalAlignment.Center
			};
			if (_ovShow)
			{
				stackPanel.Children.Add(new System.Windows.Controls.TextBlock
				{
					Text = item.PageNumber.ToString(),
					Foreground = PinkBrush,
					FontWeight = FontWeights.SemiBold,
					FontSize = Math.Clamp(Math.Min(num3, num4) * 0.22 * _ovScale, 12.0, 110.0),
					HorizontalAlignment = System.Windows.HorizontalAlignment.Center
				});
				if (Math.Min(num3, num4) > 60.0)
				{
					stackPanel.Children.Add(new System.Windows.Controls.TextBlock
					{
						Text = text,
						Foreground = PinkBrush,
						FontSize = Math.Clamp(12.0 * _ovScale, 10.0, 30.0),
						HorizontalAlignment = System.Windows.HorizontalAlignment.Center
					});
				}
			}
			bool flag = item.LinkId == _highlightLink;
			Border border = new Border
			{
				Width = num3,
				Height = num4,
				BorderBrush = PinkBrush,
				BorderThickness = new Thickness(flag ? 3.0 : 1.5),
				Background = (flag ? HighlightBrush : System.Windows.Media.Brushes.Transparent),
				Tag = item.LinkId,
				Cursor = System.Windows.Input.Cursors.Hand,
				Child = new Viewbox
				{
					Child = stackPanel,
					Stretch = Stretch.Uniform,
					StretchDirection = StretchDirection.DownOnly,
					Margin = new Thickness(3.0)
				}
			};
			border.MouseLeftButtonDown += OnPageBoxClick;
			Canvas.SetLeft(border, length);
			Canvas.SetTop(border, length2);
			OverlayCanvas.Children.Add(border);
		}
	}

	private void SetZoom(double zoom)
	{
		if (StripActive && StripVisualOn)
		{
			_stripScale = Math.Clamp(_stripScale * ((zoom > _zoom) ? 1.25 : 0.8), 0.35, 2.5);
			ZoomLabel.Text = Math.Round(_stripScale * 100.0) + "%";
			StripBuild();
		}
		else
		{
			_zoom = Math.Clamp(zoom, 0.05, 8.0);
			ApplyZoom();
		}
	}

	private void ZoomToFit()
	{
		if (StripActive && StripVisualOn)
		{
			_stripScale = 1.0;
			ZoomLabel.Text = "100%";
			StripBuild();
		}
		else if (!(_previewActualW <= 0.0) && !(_previewActualH <= 0.0))
		{
			double num = PreviewScroll.ViewportWidth - 64.0 - (double)(AfSideActive ? 16 : 0);
			double num2 = PreviewScroll.ViewportHeight - 64.0;
			if (DlDimBar.Visibility == Visibility.Visible)
			{
				num2 = PreviewScroll.ViewportHeight - 2.0 * (Math.Max(DlDimBar.ActualHeight, 54.0) + 26.0);
			}
			if (!(num <= 0.0) && !(num2 <= 0.0))
			{
				SetZoom(Math.Min(num / _previewActualW, num2 / _previewActualH));
			}
		}
	}

	private void CloseFile()
	{
		if (!CloseModuleFiles())
		{
			StripExitVisual();
			ThumbsForget();
			_sourceForm?.Dispose();
			_sourceForm = null;
			ForgetSteps();
			_inputPath = null;
			DropWorkCopy();
			RefreshStepsNote();
			_designWmm = (_designHmm = 0.0);
			UpdateDesignSize();
			Recompute();
		}
	}

	private void ShowAbout()
	{
		AboutWindow aboutWindow = new AboutWindow();
		aboutWindow.Owner = this;
		aboutWindow.ShowDialog();
	}

	private void RecentAdd(string path)
	{
		try
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.RecentFiles.RemoveAll((string p) => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
			appSettings.RecentFiles.Insert(0, path);
			if (appSettings.RecentFiles.Count > 10)
			{
				appSettings.RecentFiles.RemoveRange(10, appSettings.RecentFiles.Count - 10);
			}
			AppSettingsStore.Save(appSettings);
			RecentProbe.Forget(path);
			RefreshRecentMenu();
		}
		catch
		{
		}
	}

	private void RefreshRecentMenu()
	{
		HomeRefreshRecent();
		MenuRecent.Items.Clear();
		List<string> list = (from e in RecentProbe.Known(AppSettingsStore.Load().RecentFiles)
			select e.Path).ToList();
		if (list.Count == 0)
		{
			MenuRecent.Items.Add(new System.Windows.Controls.MenuItem
			{
				Header = new System.Windows.Controls.TextBlock
				{
					Text = "No recent files"
				},
				IsEnabled = false
			});
			return;
		}
		foreach (string item in list)
		{
			System.Windows.Controls.MenuItem menuItem = new System.Windows.Controls.MenuItem
			{
				Header = new System.Windows.Controls.TextBlock
				{
					Text = System.IO.Path.GetFileName(item)
				},
				ToolTip = item
			};
			string p = item;
			menuItem.Click += async (object _, RoutedEventArgs _) =>
			{
				if (!(await Task.Run(() => File.Exists(p))))
				{
					RecentProbe.Forget(p);
					StatusText.Text = "That file has been moved or deleted.";
					RefreshRecentMenu();
				}
				else
				{
					OpenFiles(new string[1] { p });
				}
			};
			MenuRecent.Items.Add(menuItem);
		}
		MenuRecent.Items.Add(new Separator());
		System.Windows.Controls.MenuItem menuItem2 = new System.Windows.Controls.MenuItem
		{
			Header = new System.Windows.Controls.TextBlock
			{
				Text = "Clear list"
			}
		};
		menuItem2.Click += (object _, RoutedEventArgs _) =>
		{
			AppSettings appSettings = AppSettingsStore.Load();
			appSettings.RecentFiles.Clear();
			AppSettingsStore.Save(appSettings);
			RefreshRecentMenu();
		};
		MenuRecent.Items.Add(menuItem2);
	}

	private void OpenPdf()
	{
		if (_gangMode)
		{
			GangAddDesigns();
			return;
		}
		if (_afMode)
		{
			AfAddFiles();
			return;
		}
		if (_bfMode)
		{
			BfAddFiles();
			return;
		}
		if (_pdfMode)
		{
			PdfAddFiles();
			return;
		}
		if (_sbMode)
		{
			SbAddFiles();
			return;
		}
		if (_shMode)
		{
			ShrinkAddFiles();
			return;
		}
		if (_peMode)
		{
			PeOpen();
			return;
		}
		if (_vdpMode)
		{
			VdpPickTemplate();
			return;
		}
		if (_plMode)
		{
			PlateAddDesigns();
			return;
		}
		if (_pcMode)
		{
			PressOpenDialog();
			return;
		}
		Microsoft.Win32.OpenFileDialog openFileDialog = new Microsoft.Win32.OpenFileDialog
		{
			Filter = "PDF or picture|*.pdf;*.jpg;*.jpeg;*.png;*.tif;*.tiff|PDF files (*.pdf)|*.pdf|Pictures (JPG, PNG, TIFF)|*.jpg;*.jpeg;*.png;*.tif;*.tiff",
			Title = "Open a PDF or a picture",
			Multiselect = true
		};
		if (openFileDialog.ShowDialog() != true)
		{
			return;
		}
		List<string> list = openFileDialog.FileNames.Where((string f) => f.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)).ToList();
		if (list.Count > 0)
		{
			LoadPdfFile(list[0]);
			return;
		}
		try
		{
			LoadPdfFile(ImagePages.Wrap(openFileDialog.FileNames));
		}
		catch (Exception ex)
		{
			StatusText.Text = "Could not open the picture: " + ex.Message;
		}
	}

	private async void LoadPdfFile(string path)
	{
		int ticket = ++_openTicket;
		JobMeter job = JobMeter.Start(CurrentModuleId(), "open");
		string name = System.IO.Path.GetFileName(path);
		string size = EnginePdf.Size(new FileInfo(path).Length);
		if (!EnginePdf.IsHuge(path))
		{
			if (PromptWindow.Headless)
			{
				job.Describe(FileProps.Of(path));
				LoadPdfFileCore(path, path, null);
				job.Finish(_sourceForm != null && _inputPath == path, (_sourceForm == null) ? StatusText.Text : "");
				return;
			}
			StatusText.Text = $"Opening {name} ({size})…";
			ExportBtn.IsEnabled = false;
			XPdfForm form = null;
			string err = "";
			bool oom = false;
			string kept = null;
			await Task.Run(() =>
			{
				job.Describe(FileProps.Of(path));
				kept = TempPlace.KeepCopy(path);
				try
				{
					form = XPdfForm.FromFile(kept ?? path);
				}
				catch (OutOfMemoryException)
				{
					oom = true;
					GC.Collect();
				}
				catch (Exception ex4)
				{
					err = ex4.Message;
				}
			});
			if (form == null && kept != null)
			{
				try
				{
					File.Delete(kept);
				}
				catch
				{
				}
				kept = null;
			}
			if (ticket != _openTicket)
			{
				form?.Dispose();
				if (kept != null)
				{
					try
					{
						File.Delete(kept);
					}
					catch
					{
					}
				}
				job.Finish(ok: true, "", 0, 0.0, "replaced by a newer file");
			}
			else if (form == null)
			{
				StatusText.Text = (oom ? Machine.OutOfMemoryText("opening " + name) : ("Could not open PDF: " + err));
				ExportBtn.IsEnabled = _sourceForm != null;
				job.Finish(ok: false, oom ? "out of memory" : err);
			}
			else
			{
				LoadPdfFileCore(path, kept ?? path, null, form);
				job.Finish(_sourceForm != null, (_sourceForm == null) ? StatusText.Text : "", 0, 0.0, (kept != null) ? "temp place: own copy" : "");
			}
			return;
		}
		StatusText.Text = $"Preparing {name} ({size})…";
		_openCts?.Cancel();
		CancellationTokenSource openCts = (_openCts = new CancellationTokenSource());
		ExportAsCancel(openCts);
		job.Cancel = openCts.Cancel;
		Progress<string> prog = new Progress<string>((string s) =>
		{
			StatusText.Text = $"Preparing {name} ({size}) — {s}";
		});
		CtxOps.Opened opened;
		try
		{
			opened = await Task.Run(() =>
			{
				job.Describe(FileProps.Of(path));
				return CtxOps.Open(path, keep: true, prog, openCts.Token);
			});
		}
		catch (OperationCanceledException)
		{
			if (ticket == _openTicket)
			{
				ExportAsExport();
				StatusText.Text = "Opening " + name + " was cancelled.";
				ExportBtn.IsEnabled = _sourceForm != null;
			}
			job.Finish(ok: false, "cancelled");
			return;
		}
		catch (Exception ex2)
		{
			if (ticket == _openTicket)
			{
				ExportAsExport();
				StatusText.Text = ((ex2 is OutOfMemoryException) ? Machine.OutOfMemoryText("preparing " + name) : ("Could not open PDF: " + ex2.Message));
				ExportBtn.IsEnabled = _sourceForm != null;
			}
			job.Finish(ok: false, ex2.Message);
			return;
		}
		if (ticket != _openTicket)
		{
			job.Finish(ok: true, "", 0, 0.0, "replaced by a newer file");
			return;
		}
		ExportAsExport();
		LoadPdfFileCore(path, opened.Path, opened.Compacted);
		JobMeter jobMeter = job;
		bool ok = _sourceForm != null;
		string err2 = ((_sourceForm == null) ? StatusText.Text : "");
		EnginePdf.CompactResult compacted = opened.Compacted;
		jobMeter.Finish(ok, err2, 0, 0.0, ((object)compacted != null && compacted.DstBytes > 0) ? ("working copy " + EnginePdf.Size(compacted.DstBytes)) : "");
	}

	internal void LoadPdfFileSync(string path)
	{
		try
		{
			CtxOps.Opened opened = (EnginePdf.IsHuge(path) ? CtxOps.Open(path, keep: true, null) : new CtxOps.Opened(path, null));
			LoadPdfFileCore(path, opened.Path, opened.Compacted);
		}
		catch (Exception ex)
		{
			_sourceForm = null;
			StatusText.Text = "Could not open PDF: " + ex.Message;
		}
	}

	private void LoadPdfFileCore(string path, string work, EnginePdf.CompactResult? compacted, XPdfForm? opened = null)
	{
		try
		{
			_sourceForm?.Dispose();
			_sourceForm = null;
			ForgetSteps();
			DropWorkCopy();
			_inputPath = path;
			_workPath = work;
			_workIsCopy = !string.Equals(work, path, StringComparison.OrdinalIgnoreCase);
			_sourceForm = opened ?? XPdfForm.FromFile(work);
			RecentAdd(path);
			ThumbsForget();
			_pageCount = _sourceForm.PageCount;
			_rawPageCount = _pageCount;
			_currentView = 0;
			_fitOnNextRender = true;
			ReadDesignSize();
			ExportBtn.IsEnabled = true;
			Recompute();
			if (PageSteps.Any(_steps))
			{
				RunStepsNow();
			}
			else
			{
				RefreshStepsNote();
			}
			if ((object)compacted != null && compacted.DstBytes > 0)
			{
				StatusText.Text = $"Opened {System.IO.Path.GetFileName(path)} — {compacted.Pages} pages. The file is {EnginePdf.Size(compacted.SrcBytes)} because the same pictures are written on every page; PrintJi works from a {EnginePdf.Size(compacted.DstBytes)} copy that holds the same pages.";
			}
		}
		catch (Exception ex)
		{
			_sourceForm = null;
			if (ex is OutOfMemoryException)
			{
				GC.Collect();
			}
			StatusText.Text = ((ex is OutOfMemoryException) ? Machine.OutOfMemoryText("opening " + System.IO.Path.GetFileName(path)) : ("Could not open PDF: " + ex.Message));
		}
	}

	private void DropWorkCopy()
	{
		if (_workIsCopy && _workPath != null)
		{
			try
			{
				File.Delete(_workPath);
			}
			catch
			{
			}
		}
		_workIsCopy = false;
		_workPath = null;
	}

	private void ReadDesignSize()
	{
		if (_sourceForm == null)
		{
			_designWmm = (_designHmm = 0.0);
		}
		else
		{
			_sourceForm.PageNumber = 1;
			_designWmm = Src.W(_sourceForm) / 2.834645669291339;
			_designHmm = Src.H(_sourceForm) / 2.834645669291339;
		}
		UpdateDesignSize();
	}

	private void UpdateDesignSize()
	{
		if (_designWmm <= 0.0)
		{
			DesignSizeText.Text = "—";
			DesignStrip.Visibility = Visibility.Collapsed;
			return;
		}
		double value = Units.FromMm(_designWmm, _unit);
		double value2 = Units.FromMm(_designHmm, _unit);
		DesignSizeText.Text = $"{Math.Round(value, 1)} × {Math.Round(value2, 1)} {Units.Suffix(_unit)}";
		DesignStrip.Visibility = Visibility.Visible;
	}

	private string CurrentModuleId()
	{
		if (_gangMode)
		{
			return "gangup";
		}
		string result;
		if (_vdpMode)
		{
			result = "vdp";
		}
		else
		{
			string text;
			if (_dlMode)
			{
				text = "dieline";
			}
			else
			{
				string text2;
				if (_afMode)
				{
					text2 = "aifix";
				}
				else
				{
					string text3;
					if (_bfMode)
					{
						text3 = "borderfit";
					}
					else
					{
						string text4;
						if (_estMode)
						{
							text4 = "estimate";
						}
						else
						{
							string text5;
							if (_pdfMode)
							{
								text5 = "pdftool";
							}
							else
							{
								string text6;
								if (_sbMode)
								{
									text6 = "sidebind";
								}
								else
								{
									string text7;
									if (_shMode)
									{
										text7 = "shrink";
									}
									else
									{
										string text8;
										if (_plMode)
										{
											text8 = "plate";
										}
										else
										{
											string text9;
											if (_pcMode)
											{
												text9 = "presscheck";
											}
											else
											{
												string text10 = ((!_peMode) ? (_mode switch
												{
													LayoutMode.CutStack => "cutstack", 
													LayoutMode.SaddleStitch => "booklet", 
													LayoutMode.GangUp => "dutchcut", 
													_ => "nup", 
												}) : "pdfedit");
												text9 = text10;
											}
											text8 = text9;
										}
										text7 = text8;
									}
									text6 = text7;
								}
								text5 = text6;
							}
							text4 = text5;
						}
						text3 = text4;
					}
					text2 = text3;
				}
				text = text2;
			}
			result = text;
		}
		return result;
	}

	private string ExportInfo(string detail)
	{
		string text = detail + ((DieMarksCheck.IsChecked == true) ? (((detail.Length > 0) ? " · " : "") + "die-marks") : "");
		int num = Enumerable.Count(_marks, (SheetMark m) => m.On);
		if (num <= 0)
		{
			return text;
		}
		return text + ((text.Length > 0) ? " · " : "") + "marks:" + num;
	}

	private void ExportAsCancel(CancellationTokenSource cts)
	{
		_longCts = cts;
		if (_exportLabel == null)
		{
			_exportLabel = ExportBtn.Content;
		}
		StackPanel stackPanel = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal
		};
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Style = (Style)FindResource("SegGlyph"),
			Text = "\ue711"
		});
		stackPanel.Children.Add(new System.Windows.Controls.TextBlock
		{
			Text = "Cancel"
		});
		ExportBtn.Content = stackPanel;
		ExportBtn.Appearance = ControlAppearance.Secondary;
		ExportBtn.IsEnabled = true;
	}

	private void ExportAsExport()
	{
		_longCts = null;
		if (_exportLabel != null)
		{
			ExportBtn.Content = _exportLabel;
		}
		ExportBtn.Appearance = ControlAppearance.Primary;
	}

	private async void ExportPdf()
	{
		if (_longCts != null)
		{
			_longCts.Cancel();
			StatusText.Text = "Stopping…";
			ExportBtn.IsEnabled = false;
			return;
		}
		if (_plMode)
		{
			PlateExport();
			return;
		}
		if (_pcMode)
		{
			PressFix();
			return;
		}
		if (_gangMode)
		{
			GangExport();
			return;
		}
		if (_vdpMode)
		{
			VdpExport();
			return;
		}
		if (_estMode)
		{
			EstExportPdf();
			return;
		}
		if (_peMode)
		{
			PeSave();
			return;
		}
		if (_pdfMode)
		{
			PdfSave();
			return;
		}
		if (_shMode)
		{
			ShrinkRun();
			return;
		}
		if (_sbMode)
		{
			SbExport();
			return;
		}
		if (_dlMode)
		{
			DielineExport();
			return;
		}
		if (_afMode)
		{
			AiFixExport();
			return;
		}
		if (_bfMode)
		{
			BfExport();
			return;
		}
		if (_inputPath == null)
		{
			StatusText.Text = "Open a PDF first.";
			return;
		}
		await EnsureStepsReady();
		if (_stepsError.Length > 0)
		{
			StatusText.Text = "Fix the page steps first — " + _stepsError;
			return;
		}
		if (_sourceForm != null && !_gangMode)
		{
			List<CheckFinding> found;
			try
			{
				found = ExportCheck.Run(_sourceForm, BuildSettings(), ExportCheck.Current(), _inputPath);
			}
			catch
			{
				found = new List<CheckFinding>();
			}
			if (!ExportCheckWindow.Ask(this, System.IO.Path.GetFileName(_inputPath), found))
			{
				StatusText.Text = "Export stopped — back to the layout.";
				return;
			}
		}
		AppSettings appSettings = AppSettingsStore.Load();
		string fileNameWithoutExtension = System.IO.Path.GetFileNameWithoutExtension(_inputPath);
		Microsoft.Win32.SaveFileDialog saveFileDialog = new Microsoft.Win32.SaveFileDialog
		{
			Filter = "PDF files (*.pdf)|*.pdf",
			Title = "Export imposed PDF",
			FileName = appSettings.FilePrefix + fileNameWithoutExtension + appSettings.FileSuffix + ".pdf"
		};
		saveFileDialog.Beside(_inputPath);
		bool vulcan = BuildSettings().DieCutMarks;
		if (!(vulcan ? OutputFile.Pick(this, saveFileDialog, ".plt") : OutputFile.Pick(this, saveFileDialog)))
		{
			return;
		}
		ImpositionSettings settings = BuildSettings();
		string plt;
		string noPlt;
		if (vulcan)
		{
			(plt, noPlt) = VulcanCutFile(settings);
		}
		else
		{
			plt = null;
			noPlt = "";
		}
		string src = SourcePath ?? _inputPath;
		string outPath = saveFileDialog.FileName;
		string moduleId = CurrentModuleId();
		if (!(await Task.Run(() => File.Exists(src))))
		{
			StatusText.Text = SourceGoneText(System.IO.Path.GetFileName(_inputPath));
			Telemetry.Error(moduleId, "export: the opened file is no longer on the disk");
			return;
		}
		StatusText.Text = "Exporting…";
		CancellationTokenSource cts = new CancellationTokenSource();
		ExportAsCancel(cts);
		JobMeter job = JobMeter.Start(moduleId, "export");
		job.Cancel = cts.Cancel;
		string sheetText = $"{settings.SheetWidthMm:0}x{settings.SheetHeightMm:0} mm {settings.Rows}x{settings.Columns}";
		try
		{
			int num = await Task.Run(() =>
			{
				job.Describe(FileProps.Of(_inputPath));
				int result = CtxOps.WithRepairedRetry(src, moduleId, (string from) =>
				{
					using XPdfForm xPdfForm = XPdfForm.FromFile(from);
					cts.Token.ThrowIfCancellationRequested();
					return ImpositionEngine.Impose(xPdfForm, xPdfForm.PageCount, outPath, settings, cts.Token);
				}, cts.Token);
				Watermark.ApplyPdfIfDemo(outPath);
				return result;
			});
			StatusText.Text = $"Exported {num} sheet(s) → {outPath}";
			if (plt != null)
			{
				string path = System.IO.Path.ChangeExtension(outPath, ".plt");
				File.WriteAllText(path, plt, Encoding.ASCII);
				System.Windows.Controls.TextBlock statusText = StatusText;
				statusText.Text = statusText.Text + "  ·  Vulcan cut file → " + System.IO.Path.GetFileName(path);
			}
			else if (vulcan)
			{
				System.Windows.Controls.TextBlock statusText2 = StatusText;
				statusText2.Text = statusText2.Text + "  ·  no Vulcan cut file: " + noPlt;
			}
			Telemetry.Log("export", moduleId, ExportInfo($"{num} sheet(s)" + settings.UsageTags() + PageSteps.UsageTag(_steps)));
			job.Finish(ok: true, "", num, SizeMbOf(outPath), ExportInfo(sheetText + settings.UsageTags() + PageSteps.UsageTag(_steps)));
			try
			{
				Process.Start(new ProcessStartInfo(outPath)
				{
					UseShellExecute = true
				});
			}
			catch
			{
			}
		}
		catch (OperationCanceledException)
		{
			StatusText.Text = "Export cancelled — nothing was written.";
			job.Finish(ok: false, "cancelled", 0, 0.0, sheetText);
		}
		catch (Exception ex2)
		{
			if (ex2 is OutOfMemoryException)
			{
				GC.Collect();
			}
			StatusText.Text = ((ex2 is OutOfMemoryException) ? Machine.OutOfMemoryText("exporting") : OutputFile.Explain(ex2, "Export error: "));
			Telemetry.Error(CurrentModuleId(), "export: " + ex2.Message);
			job.Finish(ok: false, ex2.Message, 0, 0.0, sheetText);
		}
		finally
		{
			ExportAsExport();
			ExportBtn.IsEnabled = true;
		}
	}

	internal static string SourceGoneText(string name)
	{
		return "“" + name + "” is no longer where it was opened from — it was moved, renamed or deleted. Open it again from where it is saved now, then export.";
	}

	private (string? Plt, string Why) VulcanCutFile(ImpositionSettings s)
	{
		//IL_0008: Unknown result type (might be due to invalid IL or missing references)
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		Rect r = _sheetRectPt;
		List<(double, double, double, double)> pieces = (from p in _layout
			where p.XPt >= r.X - 0.5 && p.XPt + p.WidthPt <= r.Right + 0.5 && p.YPt >= r.Y - 0.5 && p.YPt + p.HeightPt <= r.Bottom + 0.5
			select ((p.XPt - r.X) / 2.834645669291339, (p.YPt - r.Y) / 2.834645669291339, p.WidthPt / 2.834645669291339, p.HeightPt / 2.834645669291339)).ToList();
		return VulcanPlt.Build(s.SheetWidthMm, s.SheetHeightMm, pieces);
	}

	internal static double SizeMbOf(string? path)
	{
		try
		{
			return (path != null && File.Exists(path)) ? ((double)new FileInfo(path).Length / 1048576.0) : 0.0;
		}
		catch
		{
			return 0.0;
		}
	}

	private void ChangeUnit(LengthUnit unit)
	{
		if (unit != _unit)
		{
			_suppress = true;
			ConvertField(GapBox, unit);
			ConvertField(GapYBox, unit);
			ConvertField(MarginBox, unit);
			ConvertField(MarginTBox, unit);
			ConvertField(MarginBBox, unit);
			ConvertField(MarginLBox, unit);
			ConvertField(MarginRBox, unit);
			ConvertField(CustomWBox, unit);
			ConvertField(CustomHBox, unit);
			ConvertField(ResizeWBox, unit);
			ConvertField(ResizeHBox, unit);
			_unit = unit;
			_suppress = false;
			SetActiveUnit(unit);
			UpdateUnitLabels();
			UpdateDesignSize();
			BfUnitChanged();
			if (_ready)
			{
				SbLoadUi();
			}
			Recompute();
		}
	}

	private void ConvertField(NumericBox box, LengthUnit newUnit)
	{
		double mm = Units.ToMm(box.Value.GetValueOrDefault(), _unit);
		box.Value = Math.Round(Units.FromMm(mm, newUnit), 2);
	}

	private void SetActiveUnit(LengthUnit unit)
	{
		UnitMm.Appearance = ((unit != LengthUnit.Millimeter) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		UnitCm.Appearance = ((unit != LengthUnit.Centimeter) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		UnitIn.Appearance = ((unit != LengthUnit.Inch) ? ControlAppearance.Secondary : ControlAppearance.Primary);
		UnitPt.Appearance = ((unit != LengthUnit.Point) ? ControlAppearance.Secondary : ControlAppearance.Primary);
	}

	private void SetActiveOrientation(bool landscape)
	{
		OrientPortrait.Appearance = (landscape ? ControlAppearance.Secondary : ControlAppearance.Primary);
		OrientLandscape.Appearance = ((!landscape) ? ControlAppearance.Secondary : ControlAppearance.Primary);
	}

	private void SetActiveSides(bool duplex)
	{
		SidesSimplex.Appearance = (duplex ? ControlAppearance.Secondary : ControlAppearance.Primary);
		SidesDuplex.Appearance = ((!duplex) ? ControlAppearance.Secondary : ControlAppearance.Primary);
	}

	private string? GuideSlug()
	{
		if (_gangMode)
		{
			return "gangup";
		}
		if (_vdpMode || _dlMode || _bfMode || _estMode || _peMode || _pdfMode || _afMode || _shMode || _sbMode || _plMode || _pcMode)
		{
			return null;
		}
		return _mode switch
		{
			LayoutMode.NUp => "nup", 
			LayoutMode.CutStack => "cutstack", 
			LayoutMode.SaddleStitch => "booklet", 
			LayoutMode.GangUp => "dutchcut", 
			_ => null, 
		};
	}

	private string DieNote(ImpositionSettings s)
	{
		if (!s.DieCutMarks || _sourceForm == null)
		{
			return "";
		}
		try
		{
			int sheetIndex = (SideBySide ? (_currentView * 2) : _currentView);
			int num = ImpositionEngine.DieConflicts(_sourceForm, _pageCount, s, sheetIndex);
			if (num > 0)
			{
				return $"  ·  ⚠ {num} piece(s) sit on the die-cutter marks (shown in red) — lower Rows/Columns or press Fill sheet";
			}
			LayoutMode layoutMode = s.LayoutMode;
			if ((uint)layoutMode <= 1u)
			{
				int num2 = Math.Max(1, s.Rows) * Math.Max(1, s.Columns) - ImpositionEngine.PerSheet(_sourceForm, s);
				if (num2 > 0)
				{
					return $"  ·  {num2} corner slot(s) empty for the die-cutter marks";
				}
			}
			return "  ·  die-cutter marks on";
		}
		catch
		{
			return "";
		}
	}

	private string PressSummary(ImpositionSettings s)
	{
		string result = $"{_pageCount} page(s)  ·  {_sheetCount} sheet(s)";
		try
		{
			if (_sourceForm == null)
			{
				return result;
			}
			int num = ImpositionEngine.PerSheet(_sourceForm, s);
			double num2 = Units.MmToPt(s.SheetWidthMm);
			double num3 = Units.MmToPt(s.SheetHeightMm);
			if (s.Landscape && num2 < num3)
			{
				double num4 = num3;
				num3 = num2;
				num2 = num4;
			}
			double num5 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeWidthMm) : Src.W(_sourceForm));
			double num6 = (s.ResizeEnabled ? Units.MmToPt(s.ResizeHeightMm) : Src.H(_sourceForm));
			if (num2 <= 0.0 || num3 <= 0.0 || num5 <= 0.0 || num6 <= 0.0)
			{
				return result;
			}
			int num7 = (int)Math.Round((double)(100 * num) * num5 * num6 / (num2 * num3));
			if ((num7 < 1 || num7 > 100) ? true : false)
			{
				return result;
			}
			return $"{num}-up  ·  {_sheetCount} sheet(s)  ·  {num7}% of the sheet used";
		}
		catch
		{
			return result;
		}
	}

	private void UpdateUnitLabels()
	{
		string text = Units.Suffix(_unit);
		GapLabel.Text = "Space across (" + text + ")";
		GapYLabel.Text = "Space down (" + text + ")";
		MarginLabel.Text = "Edge margin (" + text + ")";
		MarginTLabel.Text = "Top (" + text + ")";
		MarginBLabel.Text = "Bottom (" + text + ")";
		MarginLLabel.Text = "Left (" + text + ")";
		MarginRLabel.Text = "Right (" + text + ")";
		CustomWLabel.Text = "Width (" + text + ")";
		CustomHLabel.Text = "Height (" + text + ")";
		ResizeWLabel.Text = "Width (" + text + ")";
		ResizeHLabel.Text = "Height (" + text + ")";
	}

	internal static BitmapImage ToBitmapImage(SKBitmap bmp)
	{
		using SKImage sKImage = SKImage.FromBitmap(bmp);
		using SKData sKData = sKImage.Encode(SKEncodedImageFormat.Png, 100);
		MemoryStream memoryStream = new MemoryStream();
		sKData.SaveTo(memoryStream);
		memoryStream.Position = 0L;
		BitmapImage bitmapImage = new BitmapImage();
		bitmapImage.BeginInit();
		bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
		bitmapImage.StreamSource = memoryStream;
		bitmapImage.EndInit();
		((Freezable)bitmapImage).Freeze();
		return bitmapImage;
	}

	public static void RenderUiShot(string outPng, int px = 1280, int py = 800, string? samplePdf = null)
	{
		//IL_0079: Unknown result type (might be due to invalid IL or missing references)
		//IL_009b: Unknown result type (might be due to invalid IL or missing references)
		//IL_03ed: Unknown result type (might be due to invalid IL or missing references)
		//IL_040f: Unknown result type (might be due to invalid IL or missing references)
		//IL_016e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0190: Unknown result type (might be due to invalid IL or missing references)
		//IL_063c: Unknown result type (might be due to invalid IL or missing references)
		//IL_065d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0518: Unknown result type (might be due to invalid IL or missing references)
		//IL_053a: Unknown result type (might be due to invalid IL or missing references)
		//IL_029b: Unknown result type (might be due to invalid IL or missing references)
		//IL_02bd: Unknown result type (might be due to invalid IL or missing references)
		//IL_1c16: Unknown result type (might be due to invalid IL or missing references)
		//IL_1c45: Unknown result type (might be due to invalid IL or missing references)
		//IL_1c86: Unknown result type (might be due to invalid IL or missing references)
		bool flag;
		switch (samplePdf)
		{
		case "UPD":
		{
			PromptWindow promptWindow = new PromptWindow("PrintJi 3.5 is ready", "The new version is downloaded and waiting.\n\nUpdate now? The app restarts in a few seconds. Choose Later to keep working — the “Restart to update” button stays in the toolbar, and the update applies on your next start anyway.", "Update now", "Later");
			UIElement element2 = (UIElement)promptWindow.Content;
			promptWindow.Content = null;
			Grid grid2 = new Grid
			{
				Width = px,
				Height = py,
				Background = System.Windows.Media.Brushes.Transparent
			};
			grid2.Children.Add(element2);
			grid2.Measure(new Size((double)px, (double)py));
			grid2.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
			grid2.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap2 = new RenderTargetBitmap(px, py, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap2.Render(grid2);
			PngBitmapEncoder pngBitmapEncoder2 = new PngBitmapEncoder();
			pngBitmapEncoder2.Frames.Add(BitmapFrame.Create(renderTargetBitmap2));
			using FileStream stream2 = File.Create(outPng);
			pngBitmapEncoder2.Save(stream2);
			return;
		}
		case "INTRO":
		{
			IntroWindow introWindow = new IntroWindow();
			UIElement element = (UIElement)introWindow.Content;
			introWindow.Content = null;
			Grid grid = new Grid
			{
				Width = px,
				Height = py,
				Background = System.Windows.Media.Brushes.Transparent
			};
			grid.Children.Add(element);
			grid.Measure(new Size((double)px, (double)py));
			grid.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
			grid.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(px, py, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap.Render(grid);
			PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
			pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
			using FileStream stream = File.Create(outPng);
			pngBitmapEncoder.Save(stream);
			return;
		}
		case "HELP":
		case "HELPHI":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			HelpWindow helpWindow = new HelpWindow();
			helpWindow.ForceLang((samplePdf == "HELPHI") ? "hi" : "en");
			UIElement element3 = (UIElement)helpWindow.Content;
			helpWindow.Content = null;
			Grid grid3 = new Grid
			{
				Width = px,
				Height = py,
				Background = System.Windows.Media.Brushes.White
			};
			grid3.Children.Add(element3);
			grid3.Measure(new Size((double)px, (double)py));
			grid3.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
			grid3.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap3 = new RenderTargetBitmap(px, py, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap3.Render(grid3);
			PngBitmapEncoder pngBitmapEncoder3 = new PngBitmapEncoder();
			pngBitmapEncoder3.Frames.Add(BitmapFrame.Create(renderTargetBitmap3));
			using FileStream stream3 = File.Create(outPng);
			pngBitmapEncoder3.Save(stream3);
			return;
		}
		if (samplePdf == "PACKS")
		{
			EnginePacksWindow enginePacksWindow = new EnginePacksWindow();
			try
			{
				((object)enginePacksWindow).GetType().GetMethod("RefreshAsync", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(enginePacksWindow, null);
			}
			catch
			{
			}
			UIElement element4 = (UIElement)enginePacksWindow.Content;
			enginePacksWindow.Content = null;
			Grid grid4 = new Grid
			{
				Width = px,
				Height = py,
				Background = new LinearGradientBrush(System.Windows.Media.Color.FromRgb(244, 244, 248), System.Windows.Media.Color.FromRgb(236, 237, 242), 90.0)
			};
			grid4.Children.Add(element4);
			grid4.Measure(new Size((double)px, (double)py));
			grid4.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
			grid4.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap4 = new RenderTargetBitmap(px, py, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap4.Render(grid4);
			PngBitmapEncoder pngBitmapEncoder4 = new PngBitmapEncoder();
			pngBitmapEncoder4.Frames.Add(BitmapFrame.Create(renderTargetBitmap4));
			using FileStream stream4 = File.Create(outPng);
			pngBitmapEncoder4.Save(stream4);
			return;
		}
		if (samplePdf == "PRESETS")
		{
			PresetsWindow presetsWindow = new PresetsWindow(new MainWindow());
			UIElement element5 = (UIElement)presetsWindow.Content;
			presetsWindow.Content = null;
			Grid grid5 = new Grid
			{
				Width = px,
				Height = py,
				Background = new LinearGradientBrush(System.Windows.Media.Color.FromRgb(244, 244, 248), System.Windows.Media.Color.FromRgb(236, 237, 242), 90.0)
			};
			grid5.Children.Add(element5);
			grid5.Measure(new Size((double)px, (double)py));
			grid5.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
			grid5.UpdateLayout();
			RenderTargetBitmap renderTargetBitmap5 = new RenderTargetBitmap(px, py, 96.0, 96.0, PixelFormats.Pbgra32);
			renderTargetBitmap5.Render(grid5);
			PngBitmapEncoder pngBitmapEncoder5 = new PngBitmapEncoder();
			pngBitmapEncoder5.Frames.Add(BitmapFrame.Create(renderTargetBitmap5));
			using FileStream stream5 = File.Create(outPng);
			pngBitmapEncoder5.Save(stream5);
			return;
		}
		MainWindow win = new MainWindow();
		UIElement element6 = (UIElement)win.Content;
		win.Content = null;
		LinearGradientBrush background = new LinearGradientBrush(System.Windows.Media.Color.FromRgb(244, 244, 248), System.Windows.Media.Color.FromRgb(236, 237, 242), 90.0);
		Grid grid6 = new Grid
		{
			Width = px,
			Height = py,
			Background = background
		};
		grid6.Children.Add(element6);
		grid6.Measure(new Size((double)px, (double)py));
		grid6.Arrange(new Rect(0.0, 0.0, (double)px, (double)py));
		grid6.UpdateLayout();
		switch (samplePdf)
		{
		case "EST":
			win.SetEstimateMode(on: true);
			grid6.UpdateLayout();
			break;
		case "EZR":
			win.SetEstimateMode(on: true);
			win._ezStep = 99;
			win.EzRender();
			grid6.UpdateLayout();
			break;
		case "DL":
			try
			{
				win.SetDielineMode(on: true);
			}
			catch
			{
			}
			grid6.UpdateLayout();
			break;
		default:
			if (!samplePdf.StartsWith("BF:"))
			{
				goto case null;
			}
			goto case "BF";
		case null:
			if (samplePdf == null || !samplePdf.StartsWith("BFX:"))
			{
				if (samplePdf != null && samplePdf.StartsWith("PC:"))
				{
					string[] array = samplePdf.Substring(3).Split('|');
					win.SetPressMode(on: true);
					grid6.UpdateLayout();
					win.PressOpen(array[0]);
					WindowAudit.Pump(120000, () => !win.PressBusyForAudit && win.PreviewImage.Source != null);
					if (array.Length > 1 && array[1] != "page")
					{
						MainWindow mainWindow = win;
						mainWindow.PressViewForAudit(plates: true, array[1] switch
						{
							"c" => PressCheck.View.Cyan, 
							"m" => PressCheck.View.Magenta, 
							"y" => PressCheck.View.Yellow, 
							"k" => PressCheck.View.Black, 
							"heavy" => PressCheck.View.Heavy, 
							_ => PressCheck.View.All, 
						});
						WindowAudit.Pump(60000, () => win.PressPlateReadyForAudit);
					}
					WindowAudit.Pump(500);
					grid6.UpdateLayout();
					break;
				}
				if (samplePdf != null && samplePdf.StartsWith("L84:"))
				{
					string[] array2 = samplePdf.Substring(4).Split('|');
					string text = ((array2.Length > 1) ? array2[1] : "bk8");
					win.SetMode(text.StartsWith("bk") ? LayoutMode.SaddleStitch : ((text == "cut") ? LayoutMode.CutStack : LayoutMode.NUp));
					win.LoadPdfFileSync(array2[0]);
					grid6.UpdateLayout();
					WindowAudit.Pump(30000, () => win.PreviewImage.Source != null);
					switch (text)
					{
					case "bk8":
						Sheet(450.0, 320.0);
						win.SetBookletUp(8);
						win.SetBinding(perfect: true);
						win.BkSigBox.Value = 2.0;
						break;
					case "bkturn":
						Sheet(450.0, 320.0);
						win.SetBookletUp(2);
						win.SetPrintAs(1);
						break;
					case "nup":
						win.RowsBox.Value = 4.0;
						win.ColsBox.Value = 3.0;
						win.SideMarginsCheck.IsChecked = true;
						win.MarginTBox.Value = Units.FromMm(12.0, win._unit);
						win.MarginLBox.Value = Units.FromMm(20.0, win._unit);
						win.SetPlacement(1);
						OpenAllExpanders((DependencyObject)(object)win.SheetSection);
						break;
					case "cut":
						win.RowsBox.Value = 3.0;
						win.ColsBox.Value = 2.0;
						win.CutFlowCombo.SelectedIndex = 2;
						break;
					case "steps":
						win.RowsBox.Value = 4.0;
						win.ColsBox.Value = 3.0;
						win.SetPageSteps(new List<PageStep>
						{
							new PageStep
							{
								Kind = "keep",
								Pages = "2-end"
							},
							new PageStep
							{
								Kind = "turn",
								Which = 2,
								Degrees = 90
							},
							new PageStep
							{
								Kind = "size",
								CutFrom = 0,
								BleedFrom = 0,
								BleedMm = 2.0
							},
							new PageStep
							{
								Kind = "cback",
								CommonPage = 0
							}
						});
						win._stepOpen = win._steps[2];
						win.RefreshStepsCard();
						win.SetSides(duplex: true);
						break;
					}
					win.Recompute();
					WindowAudit.Pump(1500);
					if (text == "steps")
					{
						WindowAudit.Pump(30000, () => win._stepsPath != null);
					}
					WindowAudit.Pump(30000, () => win.PreviewImage.Source != null);
					grid6.UpdateLayout();
					break;
				}
				if (samplePdf != null && samplePdf.StartsWith("PL:"))
				{
					win.SetPlateMode(on: true);
					grid6.UpdateLayout();
					win.PlateAddPaths(samplePdf.Substring(3).Split(';', StringSplitOptions.RemoveEmptyEntries));
					win.PlateRecompute();
					WindowAudit.Pump(500);
					grid6.UpdateLayout();
					break;
				}
				if (samplePdf == "DLCAT" || (samplePdf != null && samplePdf.StartsWith("DL:")))
				{
					win.SetDielineMode(on: true);
					grid6.UpdateLayout();
					PumpUntil(() => win._dlBoxes.Count > 0, 30000);
					if (samplePdf == "DLCAT")
					{
						PumpUntil(() => win._dlCardImages.Count > 0 && win._dlCardImages.Values.All((System.Windows.Controls.Image i) => i.Source != null), 180000);
					}
					else
					{
						string[] parts = samplePdf.Split(':');
						int num = win._dlBoxes.FindIndex((DielineBox b) => b.Key == parts[1]);
						win.DlCatalog.Visibility = Visibility.Collapsed;
						if (num >= 0)
						{
							if (win.DlBoxCombo.SelectedIndex == num)
							{
								win.DielineSchedulePreview();
							}
							else
							{
								win.DlBoxCombo.SelectedIndex = num;
							}
							if (parts.Length >= 5)
							{
								CultureInfo invariantCulture = CultureInfo.InvariantCulture;
								win.DlBox1.Value = double.Parse(parts[2], invariantCulture);
								win.DlBox2.Value = double.Parse(parts[3], invariantCulture);
								win.DlBox3.Value = double.Parse(parts[4], invariantCulture);
							}
							win.PreviewImage.Source = null;
							grid6.UpdateLayout();
							PumpUntil(() => win.PreviewImage.Source != null || win.DlReadout.Text.StartsWith("⚠"), 60000);
							PumpUntil(() => false, 400);
						}
					}
					grid6.UpdateLayout();
					break;
				}
				switch (samplePdf)
				{
				case "ESTX":
					win.SetEstimateMode(on: true);
					win.EstSetEasy(easy: false);
					grid6.UpdateLayout();
					break;
				case "PDFT":
					win.SetPdfMode(on: true);
					grid6.UpdateLayout();
					break;
				case "SHRINK":
					win.SetShrinkMode(on: true);
					grid6.UpdateLayout();
					break;
				case "SIDEBIND":
					win.SetSideBindMode(on: true);
					grid6.UpdateLayout();
					break;
				default:
					if (samplePdf.StartsWith("SIDEBIND|"))
					{
						string[] array3 = samplePdf.Split('|');
						win.SetSideBindMode(on: true);
						win.SbAddPaths(new string[1] { array3[1] });
						win.SbSetForAudit(new SideBindSettings
						{
							Duplex = (array3.Length <= 2 || !(array3[2] == "one")),
							PinMarks = true
						});
						WindowAudit.Pump(60000, () => win.PreviewImage.Source != null);
						grid6.UpdateLayout();
						break;
					}
					goto case null;
				case null:
					switch (samplePdf)
					{
					case "PEDIT":
						win.SetPeMode(on: true);
						grid6.UpdateLayout();
						break;
					case "PEDITTAP":
					{
						win.SetPeMode(on: true);
						string path5 = TempFiles.In("sunder_shot_pedit.pdf");
						using (PdfDocument pdfDocument3 = new PdfDocument())
						{
							PdfPage pdfPage3 = pdfDocument3.AddPage();
							pdfPage3.Width = XUnit.FromMillimeter(148.0);
							pdfPage3.Height = XUnit.FromMillimeter(105.0);
							using XGraphics xGraphics3 = XGraphics.FromPdfPage(pdfPage3);
							xGraphics3.DrawRectangle(new XSolidBrush(XColors.White), 0.0, 0.0, pdfPage3.Width.Point, pdfPage3.Height.Point);
							xGraphics3.DrawRectangle(new XSolidBrush(XColors.SteelBlue), XUnit.FromMillimeter(90.0).Point, XUnit.FromMillimeter(20.0).Point, XUnit.FromMillimeter(40.0).Point, XUnit.FromMillimeter(30.0).Point);
							xGraphics3.DrawRectangle(new XSolidBrush(XColors.DarkSlateGray), XUnit.FromMillimeter(15.0).Point, XUnit.FromMillimeter(24.0).Point, XUnit.FromMillimeter(60.0).Point, XUnit.FromMillimeter(6.0).Point);
							pdfDocument3.Save(path5);
						}
						win.PeLoad(path5);
						win._peTextMap[0] = new List<PeTextLine>
						{
							new PeTextLine(15.0, 24.0, 60.0, 6.0, 12.0, "SUNDER PRINTING PRESS", "#22333B")
						};
						win._peImgMap[0] = new List<PeRect>
						{
							new PeRect(90.0, 20.0, 40.0, 30.0)
						};
						win.PeTapAt(45.0, 27.0);
						win.PeTapAt(110.0, 35.0);
						grid6.UpdateLayout();
						break;
					}
					case "VDP":
						win.SetVdpMode(on: true);
						grid6.UpdateLayout();
						break;
					case "VDPFLOW":
					{
						win.SetVdpMode(on: true);
						string path3 = TempFiles.In("sunder_shot_vdp.csv");
						File.WriteAllText(path3, "Name,Class,RollNo\nAarav Sharma,10-B,1024\nDiya Patel,10-B,1025\n");
						win.VdpSetCsv(path3);
						string path4 = TempFiles.In("sunder_shot_vdpflow_tpl.pdf");
						using (PdfDocument pdfDocument2 = new PdfDocument())
						{
							PdfPage pdfPage2 = pdfDocument2.AddPage();
							pdfPage2.Width = XUnit.FromMillimeter(148.0);
							pdfPage2.Height = XUnit.FromMillimeter(105.0);
							using XGraphics xGraphics2 = XGraphics.FromPdfPage(pdfPage2);
							xGraphics2.DrawRectangle(new XSolidBrush(XColors.White), 0.0, 0.0, pdfPage2.Width.Point, pdfPage2.Height.Point);
							xGraphics2.DrawRectangle(new XPen(XColors.LightSteelBlue, 2.0), 8.0, 8.0, pdfPage2.Width.Point - 16.0, pdfPage2.Height.Point - 16.0);
							pdfDocument2.Save(path4);
						}
						win.VdpAddField("text");
						List<VdpRow> vdpRows = win._vdpRows;
						VdpRow vdpRow9 = vdpRows[vdpRows.Count - 1];
						vdpRow9.Content.Text = "{Name}";
						vdpRow9.SetAlign?.Invoke("center");
						if (vdpRow9.Underline != null)
						{
							vdpRow9.Underline.IsChecked = true;
						}
						win.VdpAddField("text");
						List<VdpRow> vdpRows2 = win._vdpRows;
						vdpRows2[vdpRows2.Count - 1].Content.Text = "{Class}";
						List<VdpRow> vdpRows3 = win._vdpRows;
						vdpRows3[vdpRows3.Count - 1].Y.Value = 40.0;
						win.VdpSelect(vdpRow9);
						win.VdpSetTemplate(path4);
						win.VdpShowTemplateOnly();
						win.VdpDrawOverlay();
						grid6.UpdateLayout();
						break;
					}
					default:
						if (samplePdf.StartsWith("VDPPOS:"))
						{
							goto case "VDPPOS";
						}
						goto case null;
					case "VDPPOS":
					{
						win.SetVdpMode(on: true);
						string path = TempFiles.In("sunder_shot_vdppos.csv");
						File.WriteAllText(path, "Name,RollNo,Amount\nAarav Sharma,1024,500\nShri Venkateshwara Subramaniam Iyer Charitable Trust,1025,12500\nस\u0941\u0902दर प\u094dर\u093f\u0902ट\u093f\u0902ग प\u094dर\u0947स,1026,75\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
						win.VdpSetCsv(path);
						string path2 = TempFiles.In("sunder_shot_vdppos_tpl.pdf");
						using (PdfDocument pdfDocument = new PdfDocument())
						{
							PdfPage pdfPage = pdfDocument.AddPage();
							pdfPage.Width = XUnit.FromMillimeter(148.0);
							pdfPage.Height = XUnit.FromMillimeter(105.0);
							using XGraphics xGraphics = XGraphics.FromPdfPage(pdfPage);
							double num2 = 2.834645669291339;
							XPen pen = new XPen(XColors.SteelBlue, 0.8);
							xGraphics.DrawRectangle(new XSolidBrush(XColors.White), 0.0, 0.0, pdfPage.Width.Point, pdfPage.Height.Point);
							xGraphics.DrawRectangle(pen, 20.0 * num2, 15.0 * num2, 108.0 * num2, 12.0 * num2);
							xGraphics.DrawRectangle(pen, 100.0 * num2, 35.0 * num2, 38.0 * num2, 10.0 * num2);
							xGraphics.DrawLine(pen, 20.0 * num2, 70.0 * num2, 90.0 * num2, 70.0 * num2);
							xGraphics.DrawRectangle(pen, 8.0 * num2, 30.0 * num2, 8.0 * num2, 60.0 * num2);
							xGraphics.DrawRectangle(pen, 105.0 * num2, 55.0 * num2, 30.0 * num2, 30.0 * num2);
							pdfDocument.Save(path2);
						}
						win.VdpSetTemplate(path2);
						VdpRow vdpRow = win.VdpAddField("text");
						vdpRow.Content.Text = "{Name}";
						vdpRow.Size.Value = 16.0;
						vdpRow.SetAlign("center");
						Put(vdpRow, 20.0, 15.0, 108.0, 12.0);
						VdpRow vdpRow2 = win.VdpAddField("number");
						vdpRow2.Content.Text = "Rs {Amount}";
						vdpRow2.Size.Value = 14.0;
						vdpRow2.SetAlign("right");
						Put(vdpRow2, 100.0, 35.0, 38.0, 10.0);
						VdpRow vdpRow3 = win.VdpAddField("text");
						vdpRow3.Content.Text = "Roll {RollNo}";
						vdpRow3.Size.Value = 12.0;
						vdpRow3.SetVAlign("bottom");
						Put(vdpRow3, 20.0, 62.0, 70.0, 8.0);
						VdpRow vdpRow4 = win.VdpAddField("text");
						vdpRow4.Content.Text = "{RollNo}";
						vdpRow4.Size.Value = 14.0;
						vdpRow4.SetRotate(90);
						vdpRow4.SetAlign("center");
						Put(vdpRow4, 8.0, 30.0, 8.0, 60.0);
						VdpRow vdpRow5 = win.VdpAddField("qr");
						vdpRow5.Content.Text = "https://sunderprinting.press/{RollNo}";
						Put(vdpRow5, 105.0, 55.0, 30.0, 30.0);
						VdpRow vdpRow6 = win.VdpAddField("text");
						vdpRow6.Content.Text = "{Name|upper}";
						vdpRow6.Size.Value = 9.0;
						vdpRow6.X.Value = 20.0;
						vdpRow6.Y.Value = 80.0;
						string text2 = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sunder_shot_vdppos_photos");
						Directory.CreateDirectory(text2);
						(string, System.Windows.Media.Color)[] array4 = new (string, System.Windows.Media.Color)[3]
						{
							("1024", Colors.SteelBlue),
							("1025", Colors.IndianRed),
							("1026", Colors.SeaGreen)
						};
						for (int num3 = 0; num3 < array4.Length; num3++)
						{
							(string, System.Windows.Media.Color) tuple = array4[num3];
							string item = tuple.Item1;
							System.Windows.Media.Color item2 = tuple.Item2;
							DrawingVisual drawingVisual = new DrawingVisual();
							using (DrawingContext drawingContext = drawingVisual.RenderOpen())
							{
								drawingContext.DrawRectangle(new LinearGradientBrush(item2, Colors.White, 90.0), null, new Rect(0.0, 0.0, 300.0, 400.0));
								drawingContext.DrawEllipse(new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 51, 56)), null, new Point(150.0, 150.0), 70.0, 80.0);
								drawingContext.DrawEllipse(new SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 51, 56)), null, new Point(150.0, 400.0), 130.0, 150.0);
							}
							RenderTargetBitmap renderTargetBitmap6 = new RenderTargetBitmap(300, 400, 96.0, 96.0, PixelFormats.Pbgra32);
							renderTargetBitmap6.Render(drawingVisual);
							PngBitmapEncoder pngBitmapEncoder6 = new PngBitmapEncoder();
							pngBitmapEncoder6.Frames.Add(BitmapFrame.Create(renderTargetBitmap6));
							using FileStream stream6 = File.Create(System.IO.Path.Combine(text2, item + ".png"));
							pngBitmapEncoder6.Save(stream6);
						}
						win._vdpPhotoDir = text2;
						VdpRow vdpRow7 = win.VdpAddField("image");
						vdpRow7.Content.Text = "{RollNo}";
						vdpRow7.SetFit("cover");
						vdpRow7.SetShape("circle");
						Put(vdpRow7, 60.0, 35.0, 24.0, 24.0);
						VdpRow vdpRow8 = win.VdpAddField("barcode");
						vdpRow8.Content.Text = "{RollNo}";
						Put(vdpRow8, 20.0, 90.0, 50.0, 12.0);
						win.VdpRefreshPhotoDirLabels();
						string[] array5 = samplePdf.Split(':');
						int num4 = ((array5.Length <= 1 || !int.TryParse(array5[1], out var result)) ? 1 : result);
						VdpRow[] array6 = new VdpRow[8] { vdpRow, vdpRow2, vdpRow3, vdpRow4, vdpRow5, vdpRow6, vdpRow7, vdpRow8 };
						win.VdpSelect((array5.Length > 2 && int.TryParse(array5[2], out var result2) && result2 >= 1 && result2 <= array6.Length) ? array6[result2 - 1] : vdpRow, reveal: true);
						win._fitOnNextRender = true;
						win.VdpPreviewNow(num4 - 1);
						win.VdpDrawOverlay();
						grid6.UpdateLayout();
						break;
					}
					case null:
						switch (samplePdf)
						{
						case "VDPTPL":
						{
							win.SetVdpMode(on: true);
							string path6 = TempFiles.In("sunder_shot_vdp_tpl.pdf");
							using (PdfDocument pdfDocument4 = new PdfDocument())
							{
								for (int num5 = 0; num5 < 2; num5++)
								{
									PdfPage pdfPage4 = pdfDocument4.AddPage();
									pdfPage4.Width = XUnit.FromMillimeter(90.0);
									pdfPage4.Height = XUnit.FromMillimeter(54.0);
									using XGraphics xGraphics4 = XGraphics.FromPdfPage(pdfPage4);
									xGraphics4.DrawRectangle(new XSolidBrush((num5 == 0) ? XColors.LightSteelBlue : XColors.MistyRose), 0.0, 0.0, pdfPage4.Width.Point, pdfPage4.Height.Point);
									xGraphics4.DrawRectangle(new XPen(XColors.SteelBlue, 3.0), 8.0, 8.0, pdfPage4.Width.Point - 16.0, pdfPage4.Height.Point - 16.0);
								}
								pdfDocument4.Save(path6);
							}
							win.VdpSetTemplate(path6);
							win.VdpShowTemplateOnly();
							grid6.UpdateLayout();
							break;
						}
						case "GANG":
							win.SetGangMode(on: true);
							grid6.UpdateLayout();
							break;
						case "AF":
							win.SetAiFixMode(on: true);
							grid6.UpdateLayout();
							break;
						case "AFOPEN":
							win.SetAiFixMode(on: true);
							grid6.UpdateLayout();
							OpenAll((DependencyObject)(object)win.AiFixPanel);
							grid6.UpdateLayout();
							break;
						case "CUT":
							win.SetMode(LayoutMode.CutStack);
							grid6.UpdateLayout();
							break;
						case "BOOK":
							win.SetMode(LayoutMode.SaddleStitch);
							grid6.UpdateLayout();
							break;
						case "DUTCH":
							win.SetMode(LayoutMode.GangUp);
							grid6.UpdateLayout();
							break;
						case "LIC":
							win.LicensePill.Content = "Trial — 3 days left";
							win.PaintLicensePill(danger: false);
							win.LicensePill.Visibility = Visibility.Visible;
							grid6.UpdateLayout();
							break;
						case "STALE":
							win._dlMode = true;
							win.PreviewBox.Width = 620.0;
							win.PreviewBox.Height = 440.0;
							win.PreviewImage.Source = new RenderTargetBitmap(64, 64, 96.0, 96.0, PixelFormats.Pbgra32);
							win.SheetShadow.Visibility = Visibility.Visible;
							win.PreviewHint.Visibility = Visibility.Collapsed;
							win.DlCatalog.Visibility = Visibility.Visible;
							win.DlDimBar.Visibility = Visibility.Visible;
							win.SetMode(LayoutMode.NUp);
							grid6.UpdateLayout();
							break;
						default:
						{
							if (!File.Exists(samplePdf))
							{
								break;
							}
							bool flag2 = Environment.GetEnvironmentVariable("SUNDER_SHOT_DIE") == "1";
							win._suppress = true;
							win.RowsBox.Value = 2.0;
							win.ColsBox.Value = 3.0;
							win.GapBox.Value = ((!flag2) ? 4 : 0);
							win.MarginBox.Value = ((!flag2) ? 10 : 0);
							win.SetCropMarksOn();
							if (Environment.GetEnvironmentVariable("SUNDER_SHOT_MARKS") == "offset")
							{
								List<SheetMark> list = MarkSet.Starter(0);
								SheetMark sheetMark = MarkKinds.New("code");
								sheetMark.FromBlock = true;
								list.Add(sheetMark);
								win.SetMarks(list);
							}
							if (flag2)
							{
								win.DieMarksCheck.IsChecked = true;
							}
							if (Environment.GetEnvironmentVariable("SUNDER_SHOT_PORTRAIT") == "1")
							{
								win.SetOrientation(landscape: false);
							}
							win._suppress = false;
							win.LoadPdfFileSync(samplePdf);
							if (flag2)
							{
								win.FillSheet();
							}
							string environmentVariable = Environment.GetEnvironmentVariable("SUNDER_SHOT_GRID");
							if (environmentVariable != null && environmentVariable.Length > 2)
							{
								string[] array7 = environmentVariable.Split('x');
								if (array7 != null && array7.Length == 2)
								{
									string s = array7[0];
									string s2 = array7[1];
									if (int.TryParse(s, out var result3) && int.TryParse(s2, out var result4))
									{
										win._suppress = true;
										win.RowsBox.Value = result3;
										win.ColsBox.Value = result4;
										win.CopiesBox.Value = result3 * result4;
										win._suppress = false;
										win.Recompute();
									}
								}
							}
							grid6.UpdateLayout();
							string environmentVariable2 = Environment.GetEnvironmentVariable("SUNDER_SHOT_PLT");
							if (environmentVariable2 != null && environmentVariable2.Length > 0)
							{
								var (text3, text4) = win.VulcanCutFile(win.BuildSettings());
								File.WriteAllText(environmentVariable2, text3 ?? ("NO PLT: " + text4), Encoding.ASCII);
							}
							break;
						}
						case null:
							break;
						}
						break;
					}
					break;
				}
				break;
			}
			goto case "BF";
		case "BF":
		{
			bool flag3 = samplePdf.StartsWith("BFX:");
			string text5;
			if (flag3)
			{
				text5 = samplePdf.Substring(4);
			}
			else
			{
				text5 = ((samplePdf.Length > 3) ? samplePdf.Substring(3) : "");
			}
			if (flag3)
			{
				string text6 = text5.Split(';', StringSplitOptions.RemoveEmptyEntries)[0];
				if (text6.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
				{
					win.SetMode(LayoutMode.NUp);
					win.LoadPdfFileSync(text6);
					grid6.UpdateLayout();
					Pump(() => win.PreviewImage.Source != null, 30000);
					win.SetZoom(1.8);
					win.PreviewScroll.ScrollToHorizontalOffset(400.0);
					win.PreviewScroll.ScrollToVerticalOffset(300.0);
					grid6.UpdateLayout();
				}
				win.SetAiFixMode(on: true);
				grid6.UpdateLayout();
				Pump(() => false, 300);
			}
			win.SetBorderMode(on: true);
			grid6.UpdateLayout();
			if (text5.Length > 0)
			{
				win.BfAddPaths(text5.Split(';', StringSplitOptions.RemoveEmptyEntries));
				grid6.UpdateLayout();
				Pump(() => win.PreviewImage.Source != null || win.BfReadout.Text.StartsWith("⚠"), 90000);
				Pump(() => false, 500);
			}
			grid6.UpdateLayout();
			break;
		}
		}
		RenderTargetBitmap renderTargetBitmap7 = new RenderTargetBitmap(px, py, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap7.Render(grid6);
		PngBitmapEncoder pngBitmapEncoder7 = new PngBitmapEncoder();
		pngBitmapEncoder7.Frames.Add(BitmapFrame.Create(renderTargetBitmap7));
		using (FileStream stream7 = File.Create(outPng))
		{
			pngBitmapEncoder7.Save(stream7);
		}
		static void OpenAll(DependencyObject d)
		{
			if (d is Expander expander)
			{
				expander.IsExpanded = true;
			}
			int childrenCount = VisualTreeHelper.GetChildrenCount(d);
			for (int i = 0; i < childrenCount; i++)
			{
				OpenAll(VisualTreeHelper.GetChild(d, i));
			}
		}
		static void Pump(Func<bool> done, int timeoutMs)
		{
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_0023: Expected Obj, but got Unknown
			DateTime dateTime = DateTime.UtcNow.AddMilliseconds(timeoutMs);
			while (DateTime.UtcNow < dateTime)
			{
				DispatcherFrame frame = new DispatcherFrame();
				Dispatcher.CurrentDispatcher.BeginInvoke((DispatcherPriority)4, (Delegate)(Action)(() =>
				{
					frame.Continue = false;
				}));
				Dispatcher.PushFrame(frame);
				if (done())
				{
					break;
				}
				Thread.Sleep(40);
			}
		}
		static void PumpUntil(Func<bool> done, int timeoutMs)
		{
			//IL_0019: Unknown result type (might be due to invalid IL or missing references)
			//IL_0023: Expected Obj, but got Unknown
			DateTime dateTime = DateTime.UtcNow.AddMilliseconds(timeoutMs);
			while (DateTime.UtcNow < dateTime)
			{
				DispatcherFrame frame = new DispatcherFrame();
				Dispatcher.CurrentDispatcher.BeginInvoke((DispatcherPriority)4, (Delegate)(Action)(() =>
				{
					frame.Continue = false;
				}));
				Dispatcher.PushFrame(frame);
				if (done())
				{
					break;
				}
				Thread.Sleep(40);
			}
		}
		static void Put(VdpRow r, double x, double y, double w, double h)
		{
			r.X.Value = x;
			r.Y.Value = y;
			r.W.Value = w;
			r.H.Value = h;
		}
		void Sheet(double wMm, double hMm)
		{
			win.SheetCombo.SelectedIndex = win.CustomSheetIndex;
			win.CustomWBox.Value = Units.FromMm(wMm, win._unit);
			win.CustomHBox.Value = Units.FromMm(hMm, win._unit);
		}
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "10.0.8.0")]
	internal Delegate _CreateDelegate(Type delegateType, string handler)
	{
		return Delegate.CreateDelegate(delegateType, this, handler);
	}

	static MainWindow()
	{
		//IL_03ae: Unknown result type (might be due to invalid IL or missing references)
		//IL_03b3: Unknown result type (might be due to invalid IL or missing references)
	}
}
