using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>The choices of PDFIMPORT as the dialogs Import PDF and PDF Import Settings show them.</summary>
    internal sealed class PdfImportChoices : ObservableObject
    {
        private readonly PdfImportSettings _settings;

        public PdfImportChoices(PdfImportSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public bool Vector
        {
            get => _settings.Vector;
            set
            {
                _settings.Vector = value;
                Raise(nameof(Vector));
            }
        }

        public bool Fills
        {
            get => _settings.Fills;
            set => _settings.Fills = value;
        }

        public bool Text
        {
            get => _settings.Text;
            set => _settings.Text = value;
        }

        public bool Images
        {
            get => _settings.Images;
            set => _settings.Images = value;
        }

        public bool IsPdfLayers
        {
            get => _settings.Layers == PdfImportLayers.Pdf;
            set => Choose(value, PdfImportLayers.Pdf);
        }

        public bool IsKindLayers
        {
            get => _settings.Layers == PdfImportLayers.Kinds;
            set => Choose(value, PdfImportLayers.Kinds);
        }

        public bool IsCurrentLayer
        {
            get => _settings.Layers == PdfImportLayers.Current;
            set => Choose(value, PdfImportLayers.Current);
        }

        private void Choose(bool chosen, PdfImportLayers layers)
        {
            if (chosen)
            {
                _settings.Layers = layers;
            }
        }

        public bool AsBlock
        {
            get => _settings.AsBlock;
            set => _settings.AsBlock = value;
        }

        public bool Join
        {
            get => _settings.Join;
            set => _settings.Join = value;
        }

        public bool Hatches
        {
            get => _settings.Hatches;
            set => _settings.Hatches = value;
        }

        public bool Lineweights
        {
            get => _settings.Lineweights;
            set => _settings.Lineweights = value;
        }

        public bool Linetypes
        {
            get => _settings.Linetypes;
            set => _settings.Linetypes = value;
        }
    }

    /// <summary>The thumbnail of a page in the dialog Import PDF.</summary>
    internal sealed class PdfImportPageViewModel : ObservableObject
    {
        private ImageSource _thumbnail;

        public PdfImportPageViewModel(int number) => Number = number;

        public int Number { get; }

        public ImageSource Thumbnail
        {
            get => _thumbnail;
            set => Set(ref _thumbnail, value);
        }
    }

    /// <summary>What the dialog Import PDF shows of one page: its picture and the line under it.</summary>
    internal sealed class PdfImportPagePreview
    {
        public PdfImportPagePreview(ImageSource picture, string summary)
        {
            Picture = picture;
            Summary = summary;
        }

        public ImageSource Picture { get; }

        public string Summary { get; }
    }

    /// <summary>
    /// The logic of the dialog Import PDF: the file, its pages, the page chosen with what it holds, how it comes in and the
    /// choices. Pictures and counts are made on a thread of their own, one after another, so a large page does not hold the
    /// window.
    /// </summary>
    internal sealed class PdfImportViewModel : ObservableObject, IDisposable
    {
        private const int MostThumbnails = 200;

        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private CancellationTokenSource _thumbnails = new CancellationTokenSource();
        private CancellationTokenSource _preview = new CancellationTokenSource();
        private string _pageText = "1";
        private string _scaleText = "1";
        private string _rotationText = "0";
        private ImageSource _picture;
        private string _summary = string.Empty;

        public PdfImportViewModel(CadPdfImportRequest request)
        {
            Request = request ?? throw new ArgumentNullException(nameof(request));
            Choices = new PdfImportChoices(request.Settings);
            Pages = new List<PdfImportPageViewModel>();
        }

        public CadPdfImportRequest Request { get; }

        public PdfImportChoices Choices { get; }

        public string FileName => Request.FileName ?? string.Empty;

        public List<PdfImportPageViewModel> Pages { get; private set; }

        public bool HasPages => Pages.Count > 1;

        public int PageCount => Request.Pdf?.Pages.Count ?? 0;

        public string OfPages => CadTexts.Format("ui.pdf-import.of", PageCount.ToString(CultureInfo.InvariantCulture));

        /// <summary>Gets or sets the page as typed; a number of a page chooses it.</summary>
        public string PageText
        {
            get => _pageText;
            set
            {
                Set(ref _pageText, value);

                if (
                    int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int page)
                    && page >= 1
                    && page <= PageCount
                )
                {
                    if (page != Request.Page)
                    {
                        Request.Page = page;
                        Raise(nameof(Chosen));
                        ShowPage();
                    }
                }

                Check();
            }
        }

        public PdfImportPageViewModel Chosen
        {
            get => Request.Page >= 1 && Request.Page <= Pages.Count ? Pages[Request.Page - 1] : null;
            set
            {
                if (value != null)
                {
                    PageText = value.Number.ToString(CultureInfo.InvariantCulture);
                }
            }
        }

        public ImageSource Picture
        {
            get => _picture;
            private set => Set(ref _picture, value);
        }

        public string Summary
        {
            get => _summary;
            private set => Set(ref _summary, value);
        }

        public bool SpecifyPointOnScreen
        {
            get => Request.SpecifyPointOnScreen;
            set => Request.SpecifyPointOnScreen = value;
        }

        public string ScaleText
        {
            get => _scaleText;
            set
            {
                Set(ref _scaleText, value);
                Raise(nameof(ScaleNote));
                Check();
            }
        }

        /// <summary>
        /// Gets what a millimetre of paper becomes in the drawing at the scale typed: 0.0394 at scale 1, one unit to the
        /// inch.
        /// </summary>
        public string ScaleNote
        {
            get
            {
                if (!TryNumber(_scaleText, out double scale) || !(scale > 0.0))
                {
                    return string.Empty;
                }

                return CadTexts.Format(
                    "ui.pdf-import.1-mm-of-paper",
                    (scale / 25.4).ToString("0.####", CultureInfo.InvariantCulture)
                );
            }
        }

        public string RotationText
        {
            get => _rotationText;
            set
            {
                Set(ref _rotationText, value);
                Check();
            }
        }

        public string Error
        {
            get
            {
                if (Request.Error != null)
                {
                    return Request.Error;
                }

                if (Request.Pdf == null)
                {
                    return string.Empty;
                }

                if (
                    !int.TryParse(_pageText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int page)
                    || page < 1
                    || page > PageCount
                )
                {
                    return CadTexts.Get("ui.pdf-import.there-is-no-such-page");
                }

                if (!TryNumber(_scaleText, out double scale) || !(scale > 0.0))
                {
                    return CadTexts.Get("ui.pdf-import.value-must-be-positive-and-nonzero");
                }

                return TryNumber(_rotationText, out _)
                    ? string.Empty
                    : CadTexts.Get("ui.pdf-import.requires-valid-numeric-angle");
            }
        }

        public bool CanOk => Request.Pdf != null && Error.Length == 0;

        private static bool TryNumber(string text, out double value) =>
            double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && !double.IsNaN(value)
            && !double.IsInfinity(value);

        private void Check()
        {
            Raise(nameof(Error));
            Raise(nameof(CanOk));
        }

        /// <summary>Takes another file, or the first.</summary>
        public void Open(string fileName)
        {
            Request.Read(fileName);
            Pages = Enumerable
                .Range(1, Math.Min(PageCount, MostThumbnails))
                .Select(n => new PdfImportPageViewModel(n))
                .ToList();
            _pageText = "1";
            Raise(nameof(FileName));
            Raise(nameof(Pages));
            Raise(nameof(HasPages));
            Raise(nameof(OfPages));
            Raise(nameof(PageText));
            Raise(nameof(Chosen));
            Picture = null;
            Summary = string.Empty;
            Check();
            _thumbnails.Cancel();
            _thumbnails = new CancellationTokenSource();

            if (Request.Pdf != null)
            {
                ShowPage();

                if (HasPages)
                {
                    DrawThumbnails(fileName, Pages, _thumbnails.Token);
                }
            }
        }

        // One after another, each shown as it is made.
        private void DrawThumbnails(string file, List<PdfImportPageViewModel> pages, CancellationToken stop)
        {
            Background(() =>
            {
                foreach (PdfImportPageViewModel page in pages)
                {
                    if (stop.IsCancellationRequested)
                    {
                        return;
                    }

                    ImageSource picture = CadStylePreview.PdfPage(file, page.Number, 92, 66);
                    _dispatcher.BeginInvoke(new Action(() => page.Thumbnail = picture));
                }
            });
        }

        private void ShowPage()
        {
            _preview.Cancel();
            _preview = new CancellationTokenSource();
            CancellationToken stop = _preview.Token;
            PdfDocument pdf = Request.Pdf;
            string file = Request.FileName;
            int number = Request.Page;
            Picture = null;
            Summary = CadTexts.Get("ui.pdf-import.reading-the-page");
            Background(() =>
            {
                PdfImportPagePreview shown;

                try
                {
                    shown = Previewer(pdf, file, number, stop);
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Warn("PdfImportViewModel: page " + number + " could not be shown.", exception);
                    shown = new PdfImportPagePreview(null, CadTexts.Get("ui.pdf-import.the-page-could-not-be-read"));
                }
                _dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        if (!stop.IsCancellationRequested && shown != null)
                        {
                            Picture = shown.Picture;
                            Summary = shown.Summary;
                        }
                    })
                );
            });
        }

        /// <summary>What makes the picture and the line of a page: <see cref="Preview"/>, or what a test puts in its place.</summary>
        internal Func<PdfDocument, string, int, CancellationToken, PdfImportPagePreview> Previewer { get; set; } =
            Preview;

        private static void Background(Action work)
        {
            Task.Run(() =>
            {
                try
                {
                    work();
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    // A page that cannot be drawn leaves its picture empty; the command says why when it is imported.
                    GeometryHelperLog.Warn("PdfImportViewModel: a page could not be drawn.", exception);
                }
            });
        }

        /// <summary>The picture of a page and the line under it: its size on paper and what it holds.</summary>
        internal static PdfImportPagePreview Preview(PdfDocument pdf, string file, int number, CancellationToken stop)
        {
            PdfPage page = pdf.Pages[number - 1];
            PdfScene scene;

            try
            {
                scene = pdf.Interpret(page, true, stop);
            }
            catch (OperationCanceledException)
            {
                return null;
            }

            int lines = 0;
            int fills = 0;
            int texts = 0;
            int images = 0;

            foreach (PdfItem item in scene.Items)
            {
                switch (item)
                {
                    case PdfStroke stroke:
                        lines += stroke.Lines.Count;
                        break;
                    case PdfFill _:
                        fills++;
                        break;
                    case PdfWords _:
                        texts++;
                        break;
                    case PdfPicture _:
                        images++;
                        break;
                }
            }

            string summary = CadTexts.Format(
                "ui.pdf-import.page-summary",
                Millimetres(page.Width * page.UserUnit),
                Millimetres(page.Height * page.UserUnit),
                CadTexts.Plural("ui.pdf-import.lines", lines, Count(lines)),
                CadTexts.Plural("ui.pdf-import.texts", texts, Count(texts)),
                CadTexts.Plural("ui.pdf-import.images", images, Count(images))
            );

            if (images > 0 && lines == 0 && fills == 0 && texts == 0)
            {
                summary = CadTexts.Join(summary, ". ", CadTexts.Get("ui.pdf-import.a-scan"));
            }

            return new PdfImportPagePreview(CadStylePreview.PdfPage(file, number, 400, 260), summary);
        }

        private static string Millimetres(double points) =>
            (points * 25.4 / 72.0).ToString("0", CultureInfo.InvariantCulture);

        // A count with its thousands apart, as {1} of a counted text.
        private static string Count(int count) => count.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', ' ');

        /// <summary>Takes what is typed for the answer of the dialog; false where something typed is wrong.</summary>
        public bool Accept()
        {
            if (!CanOk)
            {
                return false;
            }

            TryNumber(_scaleText, out double scale);
            TryNumber(_rotationText, out double degrees);
            Request.Scale = scale;
            Request.Rotation = degrees * Math.PI / 180.0;
            Request.Accepted = true;
            return true;
        }

        public void Dispose()
        {
            _thumbnails.Cancel();
            _preview.Cancel();
        }
    }
}
