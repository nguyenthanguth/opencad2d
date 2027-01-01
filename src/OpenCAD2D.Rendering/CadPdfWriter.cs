using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using SkiaSharp;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The presenter's plotter, OpenCAD2D PDF: writes a plot as one page of a PDF through SkiaSharp's
    /// <c>SKDocument.CreatePdf</c>, in vectors, from the display list the canvas draws. Lines keep their lineweights, hatches
    /// and solids are filled, and the text of a TrueType font is written as text with its font embedded, cut to the glyphs
    /// used, so that a reader finds and copies it; the text of an SHX font is its strokes, as the canvas draws it, and is not found unless the
    /// settings carry PDFSHX (<see cref="CadPlotSettings.PdfShx"/>), which writes the words again over the strokes in letters
    /// no eye sees. A plot stamp the settings carry (<see cref="CadPlotSettings.PlotStamp"/>) is drawn in a corner of the sheet
    /// as text, and its line added to the stamp's log file. Several plots, as EXPORTPDF's All layouts, are written as one
    /// PDF of a page each (<see cref="WritePages(string, CadDocument, IReadOnlyList{CadPlotJob})"/>), and those of several
    /// drawings, as PUBLISH writes them, by <see cref="WritePages(string, IReadOnlyList{CadDocument}, IReadOnlyList{CadPlotJob})"/>.
    /// Settings that carry <see cref="CadPlotSettings.PdfHyperlinks"/> make the
    /// first hyperlink of each object plotted a link of the page over the object's box.
    /// </summary>
    /// <remarks>
    /// The page is the sheet as it lies, to a ten-thousandth of a point: ISO A3 on its side is 1 190.5512 by 841.8898 points
    /// (420 by 297 mm), where SkiaSharp alone writes 1 191 by 842. A plot whose area is empty writes no file.
    /// </remarks>
    public static class CadPdfWriter
    {
        private static readonly object Writing = new object();

        /// <summary>
        /// The dots an inch the pictures of a PDF are made at where the plot makes them itself (an OLE metafile played into a
        /// bitmap): 288, four times the 72 of a point. A frame 100 millimetres across covers 1 134 pixels at 288 and 283 at 72,
        /// and its metafile is played at 2 048 pixels across and 512. SkiaSharp's own raster dpi (<see cref="SKDocumentPdfMetadata"/>,
        /// for what it rasterises itself) stays at its default of 72: a higher one makes it expand each dash of a dashed line at
        /// that resolution, and a sheet of 3 000 dashed lines wrote twice the file in 1.9 times the time.
        /// </summary>
        private const float PictureDpi = 288f;

        /// <summary>Writes a plot of a space to a PDF file of one page, replacing a file of the name in one piece: the PDF is written beside it and the file replaced when it is whole, so a write that fails halfway (a full disk) leaves the old PDF as it was.</summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space plotted.</param>
        /// <param name="settings">How it is plotted.</param>
        /// <param name="display">What the view shows, in drawing units, for a plot of the display; empty for the extents.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when there is nothing to plot.</exception>
        public static CadPlotPage Write(
            string path,
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            document?.ThrowIfDryRun();

            using CadPlotListening.Told told =
                document == null || space == null || settings == null
                    ? null
                    : CadPlotListening.File(
                        new[] { document },
                        new[] { new CadPlotJob(space, settings, display, path) },
                        path
                    );
            told?.Page(0);
            byte[] pdf = Make(
                document,
                space,
                settings,
                display,
                out CadPlotPage page,
                out IReadOnlyList<string> stamped
            );
            // A plot stopped writes nothing: a file of the name stays as it was.
            CadProgressMeter.Current?.ThrowIfCancelled();
            CadSettingsFile.ReplacingBytes(path, pdf);
            LogStamp(settings.PlotStamp, stamped, path);

            if (told != null)
            {
                told.Written = true;
            }

            GeometryHelperLog.Info(
                "CadPdfWriter: "
                    + space.Name
                    + " plotted to "
                    + path
                    + ", "
                    + Mm(page.SheetWidth)
                    + " by "
                    + Mm(page.SheetHeight)
                    + " mm at 1:"
                    + (1.0 / page.Scale).ToString("0.####", CultureInfo.InvariantCulture)
                    + "."
            );
            return page;
        }

        /// <summary>Writes a plot of a space as a PDF of one page to a stream.</summary>
        /// <param name="stream">The stream, written from where it stands.</param>
        /// <param name="document">The document.</param>
        /// <param name="space">The space plotted.</param>
        /// <param name="settings">How it is plotted.</param>
        /// <param name="display">What the view shows, in drawing units, for a plot of the display; empty for the extents.</param>
        /// <returns>The plot as it was laid on its sheet.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when there is nothing to plot.</exception>
        public static CadPlotPage Write(
            Stream stream,
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display
        )
        {
            if (stream == null)
            {
                throw new ArgumentNullException(nameof(stream));
            }

            byte[] pdf = Make(document, space, settings, display, out CadPlotPage page, out _);
            stream.Write(pdf, 0, pdf.Length);
            return page;
        }

        /// <summary>
        /// The words of the plot stamp added to its log file, a line each, where the stamp writes one; a log that cannot be
        /// written is logged and does not fail the plot.
        /// </summary>
        internal static void LogStamp(CadPlotStamp stamp, IReadOnlyList<string> stamped, string plotFile)
        {
            if (stamp == null || !stamp.WriteLog || stamped.Count == 0)
            {
                return;
            }

            string log = null;

            try
            {
                log = stamp.LogPath(plotFile);
                string full = CadSettingsFile.LongIfNeeded(Path.GetFullPath(log));
                File.AppendAllText(full, CadPlotStamp.LogLine(stamped) + "\n");
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                GeometryHelperLog.Warn(
                    "CadPdfWriter: the plot stamp was not written to " + (log ?? stamp.LogFile ?? string.Empty) + ".",
                    exception
                );
            }
        }

        /// <summary>
        /// Writes plots of several spaces to one PDF file of a page each, in their order, replacing a file of the name in one piece (the old file stays whole until the new one is), as
        /// EXPORTPDF writes All layouts: each page the size of its own sheet, stamped by its own settings, the stamp's lines
        /// added to its log once for each page.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="document">The document.</param>
        /// <param name="pages">The plot of each page: its space, its settings and the display it was asked with.</param>
        /// <returns>The plots as they were laid on their sheets, in the order of the pages.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        /// <exception cref="ArgumentException">Thrown when there is no page or a page is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a page has nothing to plot.</exception>
        public static IReadOnlyList<CadPlotPage> WritePages(
            string path,
            CadDocument document,
            IReadOnlyList<CadPlotJob> pages
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (pages == null)
            {
                throw new ArgumentNullException(nameof(pages));
            }

            if (pages.Count == 0)
            {
                throw new ArgumentException("A PDF has a page at least.", nameof(pages));
            }

            return WritePages(path, Same(document, pages.Count), pages);
        }

        /// <summary>
        /// Writes plots of spaces of several drawings to one PDF file of a page each, in their order, replacing a file of the
        /// name, as PUBLISH writes a multi-sheet PDF: the page of each plot is the size of its own sheet, its plot drawn from its
        /// own drawing, and stamped by its own settings. Three sheets, the model of one drawing and a layout on ISO A3 and one on
        /// ISO A1 of another, are a PDF of three pages.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="documents">The drawing of each page, as many as there are pages; the same drawing may stand for several.</param>
        /// <param name="pages">The plot of each page: its space (of the drawing of the same place in <paramref name="documents"/>), its settings and the display it was asked with.</param>
        /// <returns>The plots as they were laid on their sheets, in the order of the pages.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        /// <exception cref="ArgumentException">Thrown when there is no page, a page is null, or the drawings are not as many as the pages.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a page has nothing to plot.</exception>
        public static IReadOnlyList<CadPlotPage> WritePages(
            string path,
            IReadOnlyList<CadDocument> documents,
            IReadOnlyList<CadPlotJob> pages
        ) => WritePages(path, documents, pages, null, null);

        /// <summary>
        /// Writes plots of spaces of several drawings to one PDF file as
        /// <see cref="WritePages(string, IReadOnlyList{CadDocument}, IReadOnlyList{CadPlotJob})"/> does, with an outline of
        /// bookmarks, and tells before each page is drawn. A published sheet set's PDF has one bookmark, <c>Sheets and Views</c>,
        /// and under it a bookmark for each page.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <param name="documents">The drawing of each page, as many as there are pages.</param>
        /// <param name="pages">The plot of each page.</param>
        /// <param name="bookmarks">The top bookmarks of the outline, each with those under it; null or empty for a PDF with no outline.</param>
        /// <param name="beforePage">Called with the index of each page, from 0, before it is drawn; it may throw <see cref="OperationCanceledException"/> to stop, which writes no file. Null for none.</param>
        /// <returns>The plots as they were laid on their sheets, in the order of the pages.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the path, the drawings or the pages are null.</exception>
        /// <exception cref="ArgumentException">Thrown when there is no page, a page is null, the drawings are not as many as the pages, or a bookmark goes to a page the PDF has not.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a page has nothing to plot.</exception>
        /// <exception cref="OperationCanceledException">Thrown when <paramref name="beforePage"/> stops the writing.</exception>
        public static IReadOnlyList<CadPlotPage> WritePages(
            string path,
            IReadOnlyList<CadDocument> documents,
            IReadOnlyList<CadPlotJob> pages,
            IReadOnlyList<CadPdfBookmark> bookmarks,
            Action<int> beforePage
        )
        {
            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            if (documents == null)
            {
                throw new ArgumentNullException(nameof(documents));
            }

            if (pages == null)
            {
                throw new ArgumentNullException(nameof(pages));
            }

            if (pages.Count == 0)
            {
                throw new ArgumentException("A PDF has a page at least.", nameof(pages));
            }

            if (pages.Any(p => p == null))
            {
                throw new ArgumentException("A page is null.", nameof(pages));
            }

            foreach (CadDocument doc in documents)
            {
                doc?.ThrowIfDryRun();
            }

            if (documents.Count != pages.Count)
            {
                throw new ArgumentException("Each page has a drawing.", nameof(documents));
            }

            using CadPlotListening.Told told = documents.Any(d => d == null)
                ? null
                : CadPlotListening.File(documents, pages, path);
            byte[] pdf = Make(
                documents,
                pages,
                bookmarks,
                told == null
                    ? beforePage
                    : i =>
                    {
                        // Ended first: a handler that hears it and cancels stops the pages after it.
                        told.End();
                        beforePage?.Invoke(i);
                        told.Page(i);
                    },
                out IReadOnlyList<CadPlotPage> laid,
                out var stamped
            );
            // A plot stopped writes nothing: a file of the name stays as it was.
            CadProgressMeter.Current?.ThrowIfCancelled();
            CadSettingsFile.ReplacingBytes(path, pdf);

            for (int i = 0; i < pages.Count; i++)
            {
                LogStamp(pages[i].Settings.PlotStamp, stamped[i], path);
            }

            if (told != null)
            {
                told.Written = true;
            }

            GeometryHelperLog.Info(
                "CadPdfWriter: "
                    + pages.Count.ToString(CultureInfo.InvariantCulture)
                    + " pages plotted to "
                    + path
                    + "."
            );
            return laid;
        }

        /// <summary>
        /// Writes the PDF of the steps of a publish, the file and the events as
        /// <see cref="WritePages(string, IReadOnlyList{CadDocument}, IReadOnlyList{CadPlotJob}, IReadOnlyList{CadPdfBookmark}, Action{int})"/>
        /// writes them, but each page laid and drawn in its turn: the drawing of a page is asked for as the page comes and
        /// kept no longer, so that a list of many large drawings need not hold them together.
        /// </summary>
        internal static void WritePublished(
            string path,
            IReadOnlyList<CadPublishStep> steps,
            IReadOnlyList<CadPdfBookmark> bookmarks,
            Action<int> beforePage
        )
        {
            foreach (CadPublishStep step in steps)
            {
                step.Sheet.Held?.ThrowIfDryRun();
            }

            var turns = new Turns(path, steps);
            using CadPlotListening.Told told = CadPlotListening.File(new Turned<CadDocument>(steps.Count, i =>
                {
                    turns.Take(i);
                    return turns.Document;
                }), new Turned<CadPlotJob>(steps.Count, turns.Take), path);
            var holds = new Dictionary<CadDocument, IDisposable>();
            byte[] pdf;
            IReadOnlyList<IReadOnlyList<string>> stamped;

            try
            {
                using var book = new Book();
                CadDocument last = null;

                for (int i = 0; i < steps.Count; i++)
                {
                    // Ended first: a handler that hears it and cancels stops the pages after it.
                    told?.End();
                    beforePage?.Invoke(i);

                    // A drawing the list read is put down before the page of another asks for that one, so that the list
                    // can let it go first: the two are then not held together.
                    if (last != null && steps[i - 1].Sheet.Source is { } before && steps[i].Sheet.Source != before)
                    {
                        turns.Leave();
                        book.Leave(last);
                        holds[last].Dispose();
                        holds.Remove(last);
                        last = null;
                    }

                    told?.Page(i);
                    CadProgressMeter.Current?.ThrowIfCancelled();
                    turns.Take(i);
                    CadDocument document = turns.Document;

                    if (!holds.ContainsKey(document))
                    {
                        document.ThrowIfDryRun();
                        holds.Add(document, document.MinimizedForOutput());
                    }

                    last = document;
                    book.Lay(document, turns.Job);

                    if (i == 0)
                    {
                        object first = steps[0].Sheet.Source ?? (object)steps[0].Sheet.Held;
                        book.Name(
                            steps.All(s => ReferenceEquals(s.Sheet.Source ?? (object)s.Sheet.Held, first)),
                            document.Title,
                            turns.Job.Space.Name,
                            steps.Count
                        );
                    }

                    book.Draw(i);
                    book.Forget(i);
                }

                turns.Leave();
                stamped = book.Lines;
                pdf = book.Close(bookmarks);
            }
            finally
            {
                foreach (IDisposable hold in holds.Values)
                {
                    hold.Dispose();
                }
            }

            // A plot stopped writes nothing: a file of the name stays as it was.
            CadProgressMeter.Current?.ThrowIfCancelled();
            CadSettingsFile.ReplacingBytes(path, pdf);

            for (int i = 0; i < steps.Count; i++)
            {
                LogStamp(steps[i].Settings.PlotStamp, stamped[i], path);
            }

            if (told != null)
            {
                told.Written = true;
            }

            GeometryHelperLog.Info(
                "CadPdfWriter: "
                    + steps.Count.ToString(CultureInfo.InvariantCulture)
                    + " pages plotted to "
                    + path
                    + "."
            );
        }

        /// <summary>The drawing and the plot of the page of a publish whose turn it is.</summary>
        private sealed class Turns
        {
            private readonly string _path;
            private readonly IReadOnlyList<CadPublishStep> _steps;
            private int _at = -1;

            internal Turns(string path, IReadOnlyList<CadPublishStep> steps)
            {
                _path = path;
                _steps = steps;
            }

            internal CadDocument Document { get; private set; }

            internal CadPlotJob Job { get; private set; }

            internal CadPlotJob Take(int index)
            {
                if (index != _at)
                {
                    Leave();
                    CadPublishStep step = _steps[index];
                    CadDocument document = step.Sheet.Document;
                    CadSpace space = step.Sheet.Space;

                    if (document == null || space == null)
                    {
                        throw new IOException(
                            CadTexts.Format("cmd.pdf-writer.could-not-be-read-again", step.Sheet.DrawingFile)
                        );
                    }

                    Job = new CadPlotJob(space, step.Settings, step.Display, _path) { Step = step };
                    Document = document;
                    _at = index;
                }

                return Job;
            }

            internal void Leave()
            {
                Document = null;
                Job = null;
                _at = -1;
            }
        }

        /// <summary>A list whose items are made as they are asked for.</summary>
        private sealed class Turned<T> : IReadOnlyList<T>
        {
            private readonly Func<int, T> _take;

            internal Turned(int count, Func<int, T> take)
            {
                Count = count;
                _take = take;
            }

            public int Count { get; }

            public T this[int index] => _take(index);

            public IEnumerator<T> GetEnumerator()
            {
                for (int i = 0; i < Count; i++)
                {
                    yield return _take(i);
                }
            }

            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }

        private static CadDocument[] Same(CadDocument document, int count)
        {
            var documents = new CadDocument[count];

            for (int i = 0; i < count; i++)
            {
                documents[i] = document;
            }

            return documents;
        }

        private static byte[] Make(
            CadDocument document,
            CadSpace space,
            CadPlotSettings settings,
            DisplayBox display,
            out CadPlotPage page,
            out IReadOnlyList<string> stamped
        )
        {
            byte[] pdf = Make(
                Same(document, 1),
                new[]
                {
                    new CadPlotJob(
                        space ?? throw new ArgumentNullException(nameof(space)),
                        settings ?? throw new ArgumentNullException(nameof(settings)),
                        display,
                        null
                    ),
                },
                null,
                null,
                out IReadOnlyList<CadPlotPage> pages,
                out IReadOnlyList<IReadOnlyList<string>> lines
            );
            page = pages[0];
            stamped = lines[0];
            return pdf;
        }

        private static byte[] Make(
            IReadOnlyList<CadDocument> documents,
            IReadOnlyList<CadPlotJob> jobs,
            IReadOnlyList<CadPdfBookmark> bookmarks,
            Action<int> beforePage,
            out IReadOnlyList<CadPlotPage> pages,
            out IReadOnlyList<IReadOnlyList<string>> stamped
        )
        {
            if (documents.Any(d => d == null))
            {
                throw new ArgumentNullException(nameof(documents));
            }

            if (jobs.Any(j => j == null))
            {
                throw new ArgumentException("A page is null.", nameof(jobs));
            }

            // A viewport VPMAX has maximized is plotted as the layout was before it: the maximizing is a view.
            var holds = new List<IDisposable>();

            try
            {
                foreach (CadDocument document in documents.Distinct())
                {
                    holds.Add(document.MinimizedForOutput());
                }

                return MakeHeld(documents, jobs, bookmarks, beforePage, out pages, out stamped);
            }
            finally
            {
                foreach (IDisposable hold in holds)
                {
                    hold.Dispose();
                }
            }
        }

        private static byte[] MakeHeld(
            IReadOnlyList<CadDocument> documents,
            IReadOnlyList<CadPlotJob> jobs,
            IReadOnlyList<CadPdfBookmark> bookmarks,
            Action<int> beforePage,
            out IReadOnlyList<CadPlotPage> pages,
            out IReadOnlyList<IReadOnlyList<string>> stamped
        )
        {
            using var book = new Book();

            for (int j = 0; j < jobs.Count; j++)
            {
                book.Lay(documents[j], jobs[j]);
            }

            pages = book.Laid;
            stamped = book.Lines;
            book.Name(documents, jobs, jobs.Count);

            for (int i = 0; i < jobs.Count; i++)
            {
                beforePage?.Invoke(i);
                CadProgressMeter.Current?.ThrowIfCancelled();
                book.Draw(i);
            }

            return book.Close(bookmarks);
        }

        /// <summary>A PDF a tool plots page by page (<see cref="ICadPlotPages"/>), drawn as PLOT draws one.</summary>
        internal static ICadPlotPages Open() => new Book();

        /// <summary>
        /// The pages of one PDF: each is laid on its sheet (<see cref="Lay"/>) and then drawn (<see cref="Draw"/>), all at
        /// once by the writers above and one by one for a tool.
        /// </summary>
        private sealed class Book : ICadPlotPages
        {
            private readonly List<CadDocument> _documents = new List<CadDocument>();
            private readonly List<CadPlotJob> _jobs = new List<CadPlotJob>();
            private readonly List<CadPlotPage> _laid = new List<CadPlotPage>();
            private readonly List<int> _rotations = new List<int>();
            private readonly List<IReadOnlyList<string>> _lines = new List<IReadOnlyList<string>>();

            private readonly MemoryStream _memory = new MemoryStream();
            private readonly Dictionary<CadDocument, Dictionary<string, string>> _addresses =
                new Dictionary<CadDocument, Dictionary<string, string>>();
            private readonly CadPlotModels _plotModels = new CadPlotModels();
            private SKDocumentPdfMetadata _metadata;
            private long _changes;
            private bool _spoiled;
            private bool _letGo;
            private SKDocument _pdf;
            private SkiaCanvasRenderer _renderer;

            internal IReadOnlyList<CadPlotPage> Laid => _laid;

            internal IReadOnlyList<IReadOnlyList<string>> Lines => _lines;

            internal void Lay(CadDocument document, CadPlotJob job)
            {
                CadPlotPage page = CadPlotPage.Compute(document, job.Space, job.Settings, job.Display);

                if (page.IsEmpty)
                {
                    throw new InvalidOperationException(
                        CadTexts.Format("cmd.pdf-writer.nothing-to-plot-the-plot-area", job.Space.Name)
                    );
                }

                _laid.Add(page);
                _rotations.Add(PdfRotation(job.Settings));
                _lines.Add(
                    job.Settings.PlotStamp == null
                        ? Array.Empty<string>()
                        : job.Settings.PlotStamp.Lines(
                            document,
                            job.Space,
                            job.Settings,
                            page,
                            DateTime.Now,
                            Environment.UserName
                        )
                );
                _documents.Add(document);
                _jobs.Add(job);
            }

            // The title is made before the first page is drawn, so it is told how many pages there are to be.
            internal void Name(IReadOnlyList<CadDocument> documents, IReadOnlyList<CadPlotJob> jobs, int count) =>
                Name(
                    documents.All(d => ReferenceEquals(d, documents[0])),
                    documents[0].Title,
                    jobs[0].Space.Name,
                    count
                );

            internal void Name(bool oneDrawing, string title, string space, int count) =>
                _metadata = new SKDocumentPdfMetadata(SKDocumentPdfMetadata.DefaultRasterDpi)
                {
                    Title = oneDrawing
                        ? title + " - " + (count == 1 ? space : "Layouts") // not translated: the title written into the PDF
                        : "Published sheets", // not translated: the title written into the PDF
                    Creator = CadPlotSettings.PdfDevice,
                    Producer = CadPlotSettings.PdfDevice,
                };

            // A page drawn is asked nothing more but to be counted: its drawing is not kept for it.
            internal void Forget(int i)
            {
                _documents[i] = null;
                _jobs[i] = null;
            }

            // The list of model space and the addresses kept are of a drawing the pages after do not show.
            internal void Leave(CadDocument document)
            {
                _plotModels.Keep(null, false, null);
                _addresses.Remove(document);
            }

            internal void Draw(int i)
            {
                CadDocument document = _documents[i];
                CadPlotPage page = _laid[i];
                CadPlotSettings settings = _jobs[i].Settings;
                int rotate = _rotations[i];
                bool turned = rotate == 90 || rotate == 270;
                double width = turned ? page.SheetHeightPoints : page.SheetWidthPoints;
                double height = turned ? page.SheetWidthPoints : page.SheetHeightPoints;

                if (!CadRender.IsFinite(width) || !CadRender.IsFinite(height) || !(width > 0.0) || !(height > 0.0))
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.pdf-writer.the-pdf-page-size-must-be"));
                }

                // SkiaSharp rounds a page to whole points and turns its Y over about the rounded height: the plot
                // is drawn that much lower, so that it stands where it should once the page is given its exact size.
                float roundedWidth = Rounded(width);
                float roundedHeight = Rounded(height);

                if (
                    float.IsNaN(roundedWidth)
                    || float.IsInfinity(roundedWidth)
                    || float.IsNaN(roundedHeight)
                    || float.IsInfinity(roundedHeight)
                    || roundedWidth <= 0f
                    || roundedHeight <= 0f
                )
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.pdf-writer.the-pdf-page-size-is-out"));
                }

                lock (Writing)
                {
                    if (_pdf == null)
                    {
                        _pdf = SKDocument.CreatePdf(_memory, _metadata);
                        _renderer = new SkiaCanvasRenderer { Stop = CadProgressMeter.Current };
                    }

                    SKCanvas canvas = _pdf.BeginPage(roundedWidth, roundedHeight);

                    if (canvas == null)
                    {
                        throw new InvalidOperationException(
                            CadTexts.Get("cmd.pdf-writer.skiasharp-could-not-start-a-pdf")
                        );
                    }

                    canvas.Translate(0f, (float)(roundedHeight - height));

                    if (turned)
                    {
                        // AutoCAD 2021 DWG To PDF.pc3 keeps the physical MediaBox and rotates the content 90 deg
                        // clockwise into media space while setting /Rotate 270 (or /Rotate 90 when UpsideDown
                        // already turned the sheet 180 deg) so every PDF viewer shows the page upright.
                        canvas.Translate((float)width, 0f);
                        canvas.RotateDegrees(90f);
                    }

                    _renderer.RenderPlot(
                        canvas,
                        document,
                        _jobs[i].Space,
                        page,
                        settings,
                        SheetToPoints(page),
                        shxText: settings.PdfShx,
                        pixelsPerUnit: PictureDpi / 72.0,
                        plotModels: _plotModels
                    );

                    if (settings.PdfHyperlinks)
                    {
                        // The addresses are kept for the whole PDF: each object is asked once, however many pages show it.
                        if (!_addresses.TryGetValue(document, out Dictionary<string, string> kept))
                        {
                            kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            _addresses.Add(document, kept);
                        }

                        DrawHyperlinks(canvas, document, _jobs[i].Space, page, kept);
                    }

                    if (settings.PlotStamp != null)
                    {
                        CadPlotStampPainter.Draw(
                            canvas,
                            settings.PlotStamp,
                            _lines[i],
                            page,
                            SheetToPoints(page),
                            settings.UpsideDown
                        );
                    }

                    _pdf.EndPage();
                }
            }

            internal byte[] Close(IReadOnlyList<CadPdfBookmark> bookmarks)
            {
                if (_pdf != null)
                {
                    lock (Writing)
                    {
                        _pdf.Close();
                    }
                }

                byte[] drawn = _memory.ToArray();
                _memory.SetLength(0);
                _memory.Capacity = 0;
                Release();
                _plotModels.Keep(null, false, null);

                // Each font cut to the glyphs the pages show, SkiaSharp having embedded it whole.
                byte[] written = CadPdfFontSubset.Apply(drawn);

                // Each page given its exact box and /Rotate, in its own page object.
                written = ExactPages(written, _laid, _rotations);

                return bookmarks == null || bookmarks.Count == 0
                    ? written
                    : CadPdfOutline.Add(written, bookmarks, _jobs.Count);
            }

            void ICadPlotPages.Add(CadDocument document, CadPlotJob page, bool more)
            {
                document.ThrowIfDryRun();

                using (document.MinimizedForOutput())
                {
                    // The list of model space and the addresses kept are of the drawing as it was: a tool that changed it
                    // since the page before has them made again. Without this the next page of a transparent plot showed
                    // model space as the first one did.
                    if (_changes != document.DrawnChangeCount)
                    {
                        _plotModels.Keep(null, false, null);
                        _addresses.Clear();
                        _changes = document.DrawnChangeCount;
                    }

                    Lay(document, page);

                    if (_jobs.Count == 1)
                    {
                        Name(new[] { document }, new[] { page }, more ? 2 : 1);
                    }

                    // A page stopped half way, as by Esc, stays in the PDF Skia is writing: the file is not to be written.
                    bool drawn = false;

                    try
                    {
                        Draw(_jobs.Count - 1);
                        drawn = true;
                    }
                    finally
                    {
                        _spoiled |= !drawn;
                    }
                }
            }

            void ICadPlotPages.Write(string path)
            {
                if (_letGo)
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.pdf-writer.the-plot-was-let-go-of"));
                }

                if (_spoiled)
                {
                    throw new InvalidOperationException(CadTexts.Get("cmd.pdf-writer.a-page-was-not-drawn-whole"));
                }

                byte[] pdf = Close(null);
                CadSettingsFile.ReplacingBytes(path, pdf);

                for (int i = 0; i < _jobs.Count; i++)
                {
                    LogStamp(_jobs[i].Settings.PlotStamp, _lines[i], path);
                }

                GeometryHelperLog.Info(
                    "CadPdfWriter: "
                        + _jobs.Count.ToString(CultureInfo.InvariantCulture)
                        + " pages of a tool plotted to "
                        + path
                        + "."
                );
            }

            public void Dispose()
            {
                _letGo = true;
                Release();
            }

            private void Release()
            {
                if (_renderer != null || _pdf != null)
                {
                    lock (Writing)
                    {
                        _renderer?.Dispose();
                        _pdf?.Dispose();
                        _renderer = null;
                        _pdf = null;
                    }
                }

                _memory.Dispose();
            }
        }

        /// <summary>
        /// EXPORTPDF's Include hyperlinks: the first hyperlink of each object plotted, with an address, made a link of the page
        /// over the box of what is drawn of the object, within the printable area. An object of the space itself has one link;
        /// an object of model space seen through a layout's viewport has one in each viewport that shows it, over its box on the
        /// paper (the box of what the viewport draws of it, twist and all) cut to the viewport's frame (or to the box of its
        /// clipped outline, and none where the object lies outside the outline), and none where its layer is frozen in the
        /// viewport. A file's address is written as a file URI (D:\Docs\B-12.pdf as file:///D:/Docs/B-12.pdf), any other as it
        /// is.
        /// </summary>
        private static void DrawHyperlinks(
            SKCanvas canvas,
            CadDocument document,
            CadSpace space,
            CadPlotPage page,
            Dictionary<string, string> addresses
        )
        {
            var boxes = new Dictionary<string, DisplayBox>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            IReadOnlyList<DisplayItem2> items = document.GetDisplay(space).Items;

            foreach (DisplayItem2 item in items)
            {
                if (item.Handle == null || item is DisplayViewport2 || item.IsNotPlotted || item.Bounds.IsEmpty)
                {
                    continue;
                }

                DisplayBox itemBox = item.Bounds;

                if (item.BlockClip != null)
                {
                    if (!item.BlockClip.Meets(itemBox))
                    {
                        continue;
                    }

                    itemBox = Cut(itemBox, item.BlockClip.Bounds);
                }

                if (itemBox.IsEmpty || !itemBox.Intersects(page.Area))
                {
                    continue;
                }

                if (!boxes.TryGetValue(item.Handle, out DisplayBox box))
                {
                    order.Add(item.Handle);
                    box = DisplayBox.Empty;
                }

                boxes[item.Handle] = box.Union(itemBox);
            }

            foreach (string handle in order)
            {
                string url = AddressOf(document, handle, addresses);

                if (url != null)
                {
                    DrawLink(canvas, page, boxes[handle], url);
                }
            }

            foreach (DisplayItem2 item in items)
            {
                if (item is DisplayViewport2 viewport && !viewport.IsNotPlotted)
                {
                    DrawViewportLinks(canvas, document, page, viewport, addresses);
                }
            }
        }

        /// <summary>
        /// The links of the objects of model space one viewport shows: each with an address over its box on the paper, cut to
        /// the frame of the viewport and, where it is clipped, to the box of the outline, in the order the objects are listed.
        /// </summary>
        private static void DrawViewportLinks(
            SKCanvas canvas,
            CadDocument document,
            CadPlotPage page,
            DisplayViewport2 viewport,
            Dictionary<string, string> addresses
        )
        {
            DisplayBox window = viewport.Bounds;

            if (viewport.Clip != null)
            {
                window = Cut(window, ClipBox(viewport.Clip));
            }

            if (window.IsEmpty || !window.Intersects(page.Area))
            {
                return;
            }

            Affine2 toPaper = viewport.ModelToPaper;
            DisplayClipRegion outline = viewport.Clip == null ? null : new DisplayClipRegion(viewport.Clip, null);
            var boxes = new Dictionary<string, DisplayBox>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();

            foreach (DisplayItem2 item in viewport.Model.Items)
            {
                if (
                    item.Handle == null
                    || item.IsNotPlotted
                    || item.Bounds.IsEmpty
                    || item.IsHiddenBy(viewport.FrozenLayers)
                )
                {
                    continue;
                }

                if (item.BlockClip != null && !item.BlockClip.Meets(item.Bounds))
                {
                    continue;
                }

                DisplayBox paperBox = PaperBox(item, toPaper);

                if (item.BlockClip != null)
                {
                    paperBox = Cut(paperBox, toPaper.Transform(item.BlockClip.Bounds));
                }

                DisplayBox shown = Cut(paperBox, window);

                // Where the viewport is clipped, an object inside the box of the outline but outside the outline is not seen.
                if (shown.IsEmpty || (outline != null && !outline.Meets(shown)))
                {
                    continue;
                }

                // The address is asked last: it is read from the object's extended data, and most objects the viewport holds
                // are outside its frame or its outline.
                if (AddressOf(document, item.Handle, addresses) == null)
                {
                    continue;
                }

                if (!boxes.TryGetValue(item.Handle, out DisplayBox box))
                {
                    order.Add(item.Handle);
                    box = DisplayBox.Empty;
                }

                boxes[item.Handle] = box.Union(shown);
            }

            foreach (string handle in order)
            {
                if (boxes[handle].Intersects(page.Area))
                {
                    DrawLink(canvas, page, boxes[handle], addresses[handle]);
                }
            }
        }

        /// <summary>
        /// The box on the paper of what a viewport draws of an item of model space: the points of the item taken through the
        /// viewport's transformation, so that a view twisted 30 degrees gives a line from (-200, -300) to (200, 300) at 1:20 a
        /// box 2.3 wide and not the 32.3 wide box of its turned box. An arc is taken as the chain of points that stays within
        /// a hundred-thousandth of its radius; an item of no such points (text, an image, a ray) by the turned corners of its box.
        /// </summary>
        private static DisplayBox PaperBox(DisplayItem2 item, Affine2 toPaper)
        {
            DisplayBox box = DisplayBox.Empty;

            switch (item)
            {
                case DisplayPolyline2 polyline:
                    return Through(box, polyline.Xy, toPaper);
                case DisplaySegments2 segments:
                    // Unturned, the box of the points taken through is the box taken through, to the bit: each side is a sum
                    // that runs one way with its coordinate.
                    if (toPaper.B == 0.0 && toPaper.C == 0.0)
                    {
                        DisplayBox held = segments.Bounds;
                        return held.IsEmpty
                            ? box
                            : box.Add(toPaper.X(held.MinX, held.MinY), toPaper.Y(held.MinX, held.MinY))
                                .Add(toPaper.X(held.MaxX, held.MaxY), toPaper.Y(held.MaxX, held.MaxY));
                    }

                    DisplayBox turned = box;
                    segments.Walk(
                        (x0, y0, x1, y1) =>
                        {
                            turned = turned
                                .Add(toPaper.X(x0, y0), toPaper.Y(x0, y0))
                                .Add(toPaper.X(x1, y1), toPaper.Y(x1, y1));
                            return true;
                        }
                    );
                    return turned;
                case DisplayArc2 arc:
                    return Through(box, arc.Flatten(Math.Max(arc.Radius * 1E-5, 1E-9)), toPaper);
                case DisplayFill2 fill:
                    foreach (double[] ring in fill.Rings)
                    {
                        box = Through(box, ring, toPaper);
                    }

                    return box;
                default:
                    return toPaper.Transform(item.Bounds);
            }
        }

        /// <summary>A box widened to take points given as X and Y in turn, each through a transformation.</summary>
        private static DisplayBox Through(DisplayBox box, IReadOnlyList<double> xy, Affine2 transformation)
        {
            for (int i = 0; i + 1 < xy.Count; i += 2)
            {
                box = box.Add(transformation.X(xy[i], xy[i + 1]), transformation.Y(xy[i], xy[i + 1]));
            }

            return box;
        }

        /// <summary>The address of the first hyperlink of an object that has one, as a PDF link takes it; null for none. Kept once for each object, in the PDF's cache.</summary>
        private static string AddressOf(CadDocument document, string handle, Dictionary<string, string> kept)
        {
            if (kept.TryGetValue(handle, out string known))
            {
                return known;
            }

            DxfEntity entity = document.FindEntity(handle);
            DxfHyperLinkCollection links = entity?.Hyperlinks;
            string url = null;

            // Each read of the collection parses the extended data again: once for an object with no link, twice for one with.
            if (links != null && links.Count > 0)
            {
                foreach (DxfHyperLink link in links)
                {
                    string name = link?.Name?.Trim() ?? string.Empty;
                    url = name.Length == 0 ? null : Address(name);

                    if (url != null)
                    {
                        break;
                    }
                }
            }

            kept[handle] = url;
            return url;
        }

        /// <summary>A link of the page over a box of the space, within the plot area and printable area; none where the box lies outside either.</summary>
        private static void DrawLink(SKCanvas canvas, CadPlotPage page, DisplayBox box, string url)
        {
            DisplayBox visible = Cut(box, page.Area);

            if (visible.IsEmpty)
            {
                return;
            }

            DisplayBox sheet = page.DrawingToSheet.Transform(visible);
            DisplayBox shown = Cut(sheet, page.Printable);

            if (shown.IsEmpty)
            {
                return;
            }

            Affine2 toPoints = SheetToPoints(page);
            float x0 = (float)toPoints.X(shown.MinX, shown.MinY);
            float y0 = (float)toPoints.Y(shown.MinX, shown.MinY);
            float x1 = (float)toPoints.X(shown.MaxX, shown.MaxY);
            float y1 = (float)toPoints.Y(shown.MaxX, shown.MaxY);
            canvas.DrawUrlAnnotation(
                new SKRect(Math.Min(x0, x1), Math.Min(y0, y1), Math.Max(x0, x1), Math.Max(y0, y1)),
                url
            );
        }

        /// <summary>The part of a box inside another; an empty box where they share nothing.</summary>
        private static DisplayBox Cut(DisplayBox box, DisplayBox within) =>
            new DisplayBox(
                Math.Max(box.MinX, within.MinX),
                Math.Max(box.MinY, within.MinY),
                Math.Min(box.MaxX, within.MaxX),
                Math.Min(box.MaxY, within.MaxY)
            );

        /// <summary>The box of the outline of a clipped viewport, its arcs kept to a hundredth of a paper unit.</summary>
        private static DisplayBox ClipBox(DisplayClip2 clip)
        {
            DisplayBox box = DisplayBox.Empty;

            foreach (double[] ring in clip.FlattenAll(0.01))
            {
                for (int i = 0; i + 1 < ring.Length; i += 2)
                {
                    box = box.Add(ring[i], ring[i + 1]);
                }
            }

            return box;
        }

        /// <summary>A hyperlink's address as a PDF link takes it: a rooted file path as a file URI, anything else as it is.</summary>
        private static string Address(string name)
        {
            if (name.IndexOf("://", StringComparison.Ordinal) < 0 && CadSettingsFile.IsFullyQualifiedPath(name))
            {
                try
                {
                    return new Uri(name).AbsoluteUri;
                }
                catch (UriFormatException)
                {
                    return name;
                }
            }

            return name;
        }

        /// <summary>A size in points rounded to whole points of at least 1, as SkiaSharp gives a page.</summary>
        private static float Rounded(double points) => (float)Math.Max(1.0, Math.Floor(points + 0.5));

        /// <summary>From the sheet's millimetres, Y upward, to a PDF page's points, Y downward from its top.</summary>
        internal static Affine2 SheetToPoints(CadPlotPage page) =>
            new Affine2(
                CadPlotPage.PointsPerMillimetre,
                0.0,
                0.0,
                -CadPlotPage.PointsPerMillimetre,
                0.0,
                page.SheetHeightPoints
            );

        /// <summary>A page's box in the file as SkiaSharp wrote it, and the exact one to put in its place.</summary>
        private sealed class BoxEdit
        {
            internal BoxEdit(int position, string was, string now)
            {
                Position = position;
                Was = was;
                Now = now;
            }

            internal int Position { get; }

            internal string Was { get; }

            internal string Now { get; }
        }

        /// <summary>
        /// The PDF page /Rotate (0, 90, 180 or 270 clockwise) that AutoCAD 2021's DWG To PDF.pc3 writes:
        /// PlotRotation 0 -> 0, 1 (turned 90°) -> 270, 2 (upside down) -> 180, 3 (turned + upside down) -> 90.
        /// </summary>
        private static int PdfRotation(CadPlotSettings settings)
        {
            int rot73 = (CadPlotPage.IsTurned(settings) ? 1 : 0) + (settings.UpsideDown ? 2 : 0);
            return (360 - rot73 * 90) % 360;
        }

        /// <summary>
        /// The PDF with each page's <c>/MediaBox [0 0 1191 842]</c> given its exact size, as <c>[0 0 1190.5512 841.8898]</c>, the
        /// offsets of its cross-reference table moved with the bytes added. Each page's box is found in the dictionary of its own
        /// page object, by the page tree, so two sheets that round to the same whole points (ISO A3 and one 420.1 by 297 mm) each
        /// keep their own size; the box is never looked for in a stream, and a file not laid out as SkiaSharp writes one is left
        /// as it is.
        /// </summary>
        internal static byte[] ExactPages(byte[] pdf, IReadOnlyList<CadPlotPage> pages) => ExactPages(pdf, pages, null);

        /// <summary>
        /// Same as <see cref="ExactPages(byte[], IReadOnlyList{CadPlotPage})"/>, also writing <c>/Rotate</c> on each page
        /// whose rotation is non-zero (90, 180 or 270) and matching its physical unrotated MediaBox.
        /// </summary>
        internal static byte[] ExactPages(byte[] pdf, IReadOnlyList<CadPlotPage> pages, IReadOnlyList<int> rotations)
        {
            Encoding latin = Encoding.GetEncoding(28591);
            string text = latin.GetString(pdf);
            int startxref = text.LastIndexOf("startxref", StringComparison.Ordinal);

            if (startxref < 0)
            {
                return pdf;
            }

            int numberStart = startxref + "startxref".Length;
            int numberEnd = text.IndexOf("%%EOF", numberStart, StringComparison.Ordinal);

            if (
                numberEnd < 0
                || !int.TryParse(
                    text.Substring(numberStart, numberEnd - numberStart).Trim(),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int xref
                )
                || xref <= 0
                || xref >= startxref
            )
            {
                return pdf;
            }

            // The entries of the table: each 20 bytes, an offset of 10 digits, a generation of 5, n or f.
            var rawEntries = new List<CadPdfOutline.XrefEntry>();

            if (!CadPdfOutline.TryReadXref(text, xref, startxref, rawEntries))
            {
                return pdf;
            }

            var entries = new List<int>(rawEntries.Count);
            var offsets = new List<int>(rawEntries.Count);
            var objectAt = new Dictionary<int, int>();

            foreach (CadPdfOutline.XrefEntry entry in rawEntries)
            {
                entries.Add(entry.Line);
                offsets.Add(entry.InUse ? entry.Offset : -1);

                if (entry.InUse)
                {
                    objectAt[entry.Number] = entry.Offset;
                }
            }

            List<int> pageObjects;

            try
            {
                pageObjects = CadPdfOutline.PageNumbers(text);
            }
            catch (InvalidOperationException)
            {
                return pdf;
            }

            if (pageObjects.Count != pages.Count)
            {
                return pdf;
            }

            // The box in the dictionary of each page object, before a stream or the end of the object.
            var places = new List<BoxEdit>();
            var seenPages = new HashSet<int>();

            for (int p = 0; p < pages.Count; p++)
            {
                if (
                    !seenPages.Add(pageObjects[p])
                    || !objectAt.TryGetValue(pageObjects[p], out int offset)
                    || offset <= 0
                    || offset >= xref
                )
                {
                    continue;
                }

                int rotate = rotations != null && p < rotations.Count ? rotations[p] : 0;
                bool turned = rotate == 90 || rotate == 270;
                double mediaWidth = turned ? pages[p].SheetHeightPoints : pages[p].SheetWidthPoints;
                double mediaHeight = turned ? pages[p].SheetWidthPoints : pages[p].SheetHeightPoints;
                string was = "/MediaBox [0 0 " + Whole(Rounded(mediaWidth)) + " " + Whole(Rounded(mediaHeight)) + "]"; // not translated: a name written into the drawing, or of an edit
                string now =
                    "/MediaBox [0 0 " // not translated: a name written into the drawing, or of an edit
                    + Points(mediaWidth)
                    + " "
                    + Points(mediaHeight)
                    + "]"
                    + (rotate != 0 ? "\n/Rotate " + Whole(rotate) : string.Empty);

                if (was == now)
                {
                    continue;
                }

                int end = text.IndexOf("endobj", offset, StringComparison.Ordinal);

                if (end < 0)
                {
                    continue;
                }

                string body = text.Substring(offset, end - offset);
                int streamInBody = CadPdfOutline.FindStreamKeyword(body);
                int searchEnd = streamInBody >= 0 ? offset + streamInBody : end;
                int box = text.IndexOf(was, offset, searchEnd - offset, StringComparison.Ordinal);

                if (box >= 0)
                {
                    places.Add(new BoxEdit(box, was, now));
                }
            }

            if (places.Count == 0)
            {
                return pdf;
            }

            places.Sort(
                (a, b) =>
                {
                    int c = a.Position.CompareTo(b.Position);
                    return c != 0 ? c : string.CompareOrdinal(a.Was, b.Was);
                }
            );
            var built = new StringBuilder(text.Length + places.Count * 8);
            int from = 0;

            foreach (BoxEdit place in places)
            {
                if (place.Position < from)
                {
                    return pdf;
                }

                built.Append(text, from, place.Position - from).Append(place.Now);
                from = place.Position + place.Was.Length;
            }

            built.Append(text, from, text.Length - from);

            // Each offset after a box moves by what the boxes before it grew, the table's own entries and startxref with them.
            int Moved(int offset)
            {
                int before = 0;

                foreach (BoxEdit place in places)
                {
                    before += place.Position < offset ? place.Now.Length - place.Was.Length : 0;
                }

                return offset + before;
            }

            for (int i = 0; i < entries.Count; i++)
            {
                if (offsets[i] > 0)
                {
                    // The ten digits are written over the old ones: the table's length does not change, so nothing after is shifted.
                    string digits = Moved(offsets[i]).ToString("D10", CultureInfo.InvariantCulture);
                    int entry = Moved(entries[i]);

                    for (int d = 0; d < 10; d++)
                    {
                        built[entry + d] = digits[d];
                    }
                }
            }

            int numberAt = Moved(numberStart);
            built
                .Remove(numberAt, numberEnd - numberStart)
                .Insert(numberAt, "\n" + Moved(xref).ToString(CultureInfo.InvariantCulture) + "\n");
            return latin.GetBytes(built.ToString());
        }

        private static string Whole(double value) => value.ToString("0", CultureInfo.InvariantCulture);

        private static string Points(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        private static string Mm(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
