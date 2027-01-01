using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <content>
    /// PDFIMPORT and -PDFIMPORT: a page of a PDF, of an underlay attached or of a file, turned into objects of the drawing, with
    /// AutoCAD 2021's prompts and its variables PDFIMPORTMODE, PDFIMPORTFILTER, PDFIMPORTLAYERS and PDFIMPORTIMAGEPATH.
    /// </content>
    internal static partial class CadCommands
    {
        internal const string PdfImportModeKey = "pdfimportmode";
        internal const string PdfImportFilterKey = "pdfimportfilter";
        internal const string PdfImportLayersKey = "pdfimportlayers";

        private static void AddPdfImportTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("PDFIMPORT", c => PdfImportCommand(c, false)));
            registry.Add(new CadCommand("-PDFIMPORT", c => PdfImportCommand(c, true)));

            void Whole(string name, int most, string key, int fallback) =>
                registry.AddVariable(
                    CadSystemVariable
                        .Whole(
                            name,
                            false,
                            0,
                            most,
                            s => (int)Kept(s, key, fallback),
                            (c, v) => c.Session.Remembered[key] = v
                        )
                        .KeptIn(CadVariableStorage.App)
                );

            Whole("PDFIMPORTMODE", 31, PdfImportModeKey, PdfImportSettings.DefaultMode);
            Whole("PDFIMPORTFILTER", 15, PdfImportFilterKey, PdfImportSettings.DefaultFilter);
            Whole("PDFIMPORTLAYERS", 2, PdfImportLayersKey, 0);
            registry.AddVariable(
                CadSystemVariable
                    .Text(
                        "PDFIMPORTIMAGEPATH",
                        false,
                        s => s.PdfImageFolder,
                        (c, typed) =>
                        {
                            c.Session.PdfImageFolder = typed.Trim().Trim('"');
                            return null;
                        }
                    )
                    .KeptIn(CadVariableStorage.App)
            );
        }

        private static IEnumerable<CadPrompt> PdfImportCommand(CadCommandContext c, bool typed)
        {
            DxfPdfUnderlay underlay = null;

            while (underlay == null)
            {
                yield return CadPrompt.ForEntity(
                    CadTexts.Get("cmd.pdf-import.select-pdf-underlay"),
                    new[] { "File" },
                    "File"
                );

                if (c.Input.Kind == CadInputKind.Selection)
                {
                    underlay = c.Document.FindEntity(c.Input.Handles[0]) as DxfPdfUnderlay;

                    if (underlay == null)
                    {
                        c.Write(CadTexts.Get("cmd.pdf-import.only-pdf-underlays-can-be-selected"));
                    }
                }
                else if (c.Input.IsNone || c.Input.Is("File"))
                {
                    break;
                }
                else
                {
                    yield break;
                }
            }

            IEnumerable<CadPrompt> rest =
                underlay != null ? ImportUnderlay(c, underlay)
                : !typed && c.Session.FileDialogs ? ImportByDialog(c)
                : ImportByPrompts(c);

            foreach (CadPrompt prompt in rest)
            {
                yield return prompt;
            }
        }

        #region From a file

        /// <summary>PDFIMPORT's File: the window's file box and dialog Import PDF; with no window to show them, the prompts.</summary>
        private static IEnumerable<CadPrompt> ImportByDialog(CadCommandContext c)
        {
            var request = new CadPdfImportRequest(c.Document, null, PdfImportSettings.Of(c.Session));

            if (!c.Session.Request("PDFIMPORT", c.Document, request))
            {
                foreach (CadPrompt prompt in ImportByPrompts(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (!request.Accepted || request.Pdf == null)
            {
                yield break;
            }

            request.Settings.Keep(c.Session);
            GeoPoint3 point = default;

            if (request.SpecifyPointOnScreen)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-insertion-point"), null, null, "0,0");

                if (c.Input.IsPoint)
                {
                    point = P3(c.Input.Point);
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }
            }

            ImportFile(
                c,
                request.Pdf,
                request.FileName,
                request.Page,
                point,
                request.Scale,
                request.Rotation,
                request.Settings
            );
        }

        /// <summary>-PDFIMPORT File: the file, the page, the insertion point, the scale and the rotation, all typed.</summary>
        private static IEnumerable<CadPrompt> ImportByPrompts(CadCommandContext c)
        {
            CadPdfImportRequest request = null;

            while (request == null)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pdf-import.enter-filename-for-pdf-import"));

                if (c.Input.Kind != CadInputKind.Text && !c.Input.IsNone)
                {
                    yield break;
                }

                string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (name.Length == 0)
                {
                    c.Write(CadTexts.Get("cmd.pdf-import.filename-cannot-be-blank"));
                    continue;
                }

                string path = FileOf(c, name, ".pdf");

                if (path == null || !FileThere(c, path))
                {
                    c.Write(CadTexts.Format("cmd.pdf-import.file-does-not-exist", (path ?? name)));
                    continue;
                }

                var read = new CadPdfImportRequest(c.Document, path, PdfImportSettings.Of(c.Session));

                if (read.Pdf == null)
                {
                    foreach (
                        string line in new[]
                        {
                            read.Error,
                            CadTexts.Get("cmd.pdf-import.the-problem-can-be-caused-by"),
                            CadTexts.Get("cmd.pdf-import.the-data-in-the-file-is"),
                            CadTexts.Get("cmd.pdf-import.the-file-is-an-earlier-format"),
                            CadTexts.Get("cmd.pdf-import.the-file-format-is-not-supported"),
                            string.Empty,
                            CadTexts.Get("cmd.pdf-import.try-to-obtain-a-better-copy"),
                        }
                    )
                    {
                        c.Write(line);
                    }

                    continue;
                }

                request = read;
            }

            int count = request.Pdf.Pages.Count;
            int page = 0;

            while (page == 0)
            {
                yield return CadPrompt
                    .ForInteger(CadTexts.Get("cmd.pdf-import.enter-page-number"), new[] { "?" }, "1")
                    .Refusing(CadTexts.Get("error.pdf-import.please-enter-page-number-or"));

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.pdf-import.enter-page-to-list"), "*");
                    string wanted = c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*";
                    bool any = false;

                    for (int i = 1; i <= count; i++)
                    {
                        string number = i.ToString(CultureInfo.InvariantCulture);

                        if (CadWildcard.IsMatch(number, wanted, true))
                        {
                            c.Write(number);
                            any = true;
                        }
                    }

                    if (!any)
                    {
                        c.Write(CadTexts.Get("cmd.pdf-import.no-matching-page-found"));
                    }

                    continue;
                }

                if (c.Input.IsNone)
                {
                    page = 1;
                }
                else if (c.Input.Kind != CadInputKind.Number)
                {
                    yield break;
                }
                else if (c.Input.Number >= 1.0 && c.Input.Number <= count)
                {
                    page = (int)c.Input.Number;
                }
                else if (c.Input.Number != 0.0)
                {
                    c.Write(
                        CadTexts.Line(
                            "cmd.pdf-import.there-is-no-in",
                            c.Input.Number.ToString(CultureInfo.InvariantCulture),
                            request.FileName
                        )
                    );
                }
            }

            GeoPoint3 point = default;
            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-insertion-point"), null, null, "0,0");

            if (c.Input.IsPoint)
            {
                point = P3(c.Input.Point);
            }
            else if (!c.Input.IsNone)
            {
                yield break;
            }

            var at = new GeoPoint2(point.X, point.Y);
            yield return CadPrompt
                .ForDistance(CadTexts.Get("cmd.common.specify-scale-factor"), at, null, "1.0")
                .PositiveOnly();
            double scale = c.Input.Kind == CadInputKind.Number && c.Input.Number > 0.0 ? c.Input.Number : 1.0;

            if (c.Input.Kind != CadInputKind.Number && !c.Input.IsNone)
            {
                yield break;
            }

            yield return CadPrompt.ForAngle(CadTexts.Get("cmd.pdf-import.specify-rotation"), at, null, "0").Turning();

            if (c.Input.Kind != CadInputKind.Number && !c.Input.IsNone)
            {
                yield break;
            }

            double rotation = c.Input.Kind == CadInputKind.Number ? c.Input.Number : 0.0;
            ImportFile(c, request.Pdf, request.FileName, page, point, scale, rotation, request.Settings);
        }

        /// <summary>Imports a page of a file: at scale 1 an inch of paper is one unit of the drawing, as AutoCAD 2021.</summary>
        private static void ImportFile(
            CadCommandContext c,
            PdfDocument pdf,
            string path,
            int number,
            GeoPoint3 point,
            double scale,
            double rotation,
            PdfImportSettings settings
        )
        {
            PdfPage page = pdf.Pages[number - 1];
            double per = scale * page.UserUnit / 72.0;
            double angle = c.Session.Ucs.AngleToWorld(rotation);
            double cos = per * Math.Cos(angle);
            double sin = per * Math.Sin(angle);
            var import = new PdfImport
            {
                A = cos,
                B = sin,
                C = -sin,
                D = cos,
                E = point.X,
                F = point.Y,
                Settings = settings,
            };
            RunPdfImport(c, import, pdf, path, number, point, null);
        }

        #endregion

        #region From an underlay

        /// <summary>
        /// PDFIMPORT of an underlay: the area of it wanted, then whether it stays, goes or is unloaded. The objects come where
        /// the underlay stands, through its clip and with the layers it shows.
        /// </summary>
        private static IEnumerable<CadPrompt> ImportUnderlay(CadCommandContext c, DxfPdfUnderlay underlay)
        {
            var corners = new List<GeoPoint2>();

            while (true)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.pdf-import.specify-first-corner-of-area-to"),
                    null,
                    new[] { "Polygonal", "All", "Settings" },
                    "All"
                );

                if (c.Input.Is("Settings"))
                {
                    PdfImportSettings chosen = PdfImportSettings.Of(c.Session);

                    // The window keeps the choices where its OK is pressed.
                    if (c.Session.FileDialogs)
                    {
                        c.Session.Request("PDFIMPORTSETTINGS", c.Document, c.Session);
                    }

                    continue;
                }

                if (c.Input.IsNone || c.Input.Is("All"))
                {
                    break;
                }

                if (c.Input.IsPoint)
                {
                    GeoPoint2 first = c.Input.Point;
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), first);

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    // The sides of the area lie along the axes of the UCS.
                    GeoPoint2 second = c.Input.Point;
                    CadUcs ucs = c.Session.Ucs;
                    GeoPoint2 a = ucs.ToUcs(first);
                    GeoPoint2 b = ucs.ToUcs(second);
                    corners.Add(first);
                    corners.Add(ucs.ToWorld(new GeoPoint2(b.X, a.Y)));
                    corners.Add(second);
                    corners.Add(ucs.ToWorld(new GeoPoint2(a.X, b.Y)));
                    break;
                }

                if (!c.Input.Is("Polygonal"))
                {
                    yield break;
                }

                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-point"));

                while (c.Input.IsPoint || c.Input.Is("Undo"))
                {
                    if (c.Input.IsPoint)
                    {
                        corners.Add(c.Input.Point);
                    }
                    else if (corners.Count > 1)
                    {
                        corners.RemoveAt(corners.Count - 1);
                    }

                    yield return CadPrompt.ForPoint(
                        CadTexts.Get("cmd.common.specify-next-point"),
                        corners[corners.Count - 1],
                        new[] { "Undo" }
                    );
                }

                if (!c.Input.IsNone || corners.Count < 3)
                {
                    yield break;
                }

                break;
            }

            PdfPage page = CadPdfCache.PageOf(
                c.Document,
                null,
                underlay.Definition,
                out PdfDocument pdf,
                out int number,
                out string path
            );

            if (page == null)
            {
                c.Write(CadTexts.Get("cmd.pdf-import.the-pdf-file-of-the-underlay"));
                yield break;
            }

            // The underlay measures its page in inches; its transform takes them to the drawing.
            double inches = page.UserUnit / 72.0;
            GeoTransform3 transform = underlay.Transform;
            GeoPoint3 origin = transform.Transform(new GeoPoint3(0.0, 0.0, 0.0));
            GeoPoint3 right = transform.Transform(new GeoPoint3(inches, 0.0, 0.0));
            GeoPoint3 up = transform.Transform(new GeoPoint3(0.0, inches, 0.0));
            Dictionary<string, bool> overrides = CadPdfLayers.Overrides(underlay);
            var import = new PdfImport
            {
                A = right.X - origin.X,
                B = right.Y - origin.Y,
                C = up.X - origin.X,
                D = up.Y - origin.Y,
                E = origin.X,
                F = origin.Y,
                Settings = PdfImportSettings.Of(c.Session),
                IsOn = layer => CadPdfLayers.IsOn(layer, overrides),
                Area = corners.Count == 0 ? null : corners.SelectMany(p => new[] { p.X, p.Y }).ToArray(),
            };

            if (underlay.IsClipped && underlay.HasClipBoundary)
            {
                IReadOnlyList<GeoPoint2> clip = underlay.GetClipBoundary();

                if (clip.Count == 2)
                {
                    clip = new[]
                    {
                        clip[0],
                        new GeoPoint2(clip[1].X, clip[0].Y),
                        clip[1],
                        new GeoPoint2(clip[0].X, clip[1].Y),
                    };
                }

                import.Boundary = clip.SelectMany(p => new[] { p.X / inches, p.Y / inches }).ToArray();
                import.BoundaryInverted = underlay.IsClipInverted;
            }

            if (!RunPdfImport(c, import, pdf, path, number, underlay.Position, underlay))
            {
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.pdf-import.keep-detach-or-unload-pdf-underlay"),
                new[] { "Keep", "Detach", "Unload" },
                "Unload"
            );

            if (c.Input.Is("Keep"))
            {
                yield break;
            }

            List<KeyValuePair<string, DxfPdfDefinition>> found = PdfDefinitionsOf(c.Database, underlay);

            if (found.Count == 0)
            {
                yield break;
            }

            if (c.Input.Is("Detach"))
            {
                DetachPdfs(c, found);
            }
            else if (c.Input.IsNone || c.Input.Is("Unload"))
            {
                SetPdfsLoaded(c, found, false);
            }
        }

        private static List<KeyValuePair<string, DxfPdfDefinition>> PdfDefinitionsOf(
            DxfDatabase database,
            DxfPdfUnderlay underlay
        )
        {
            var found = new List<KeyValuePair<string, DxfPdfDefinition>>();
            DxfDBDictionary dictionary = CadXrefManager.Pdfs(database);

            if (dictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in dictionary)
                {
                    if (
                        entry.Value is DxfPdfDefinition definition
                        && string.Equals(
                            definition.Handle,
                            underlay.DefinitionHandle,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    {
                        found.Add(new KeyValuePair<string, DxfPdfDefinition>(entry.Key, definition));
                    }
                }
            }

            return found;
        }

        #endregion

        /// <summary>
        /// Reads the page and makes its objects in one undo step; false where nothing was done because of Esc or of a page that
        /// cannot be read, which is said.
        /// </summary>
        private static bool RunPdfImport(
            CadCommandContext c,
            PdfImport import,
            PdfDocument pdf,
            string path,
            int number,
            GeoPoint3 position,
            DxfPdfUnderlay underlay
        )
        {
            c.Write(
                CadTexts.Format(
                    "cmd.pdf-import.importing-page-of-pdf-file",
                    number.ToString(CultureInfo.InvariantCulture),
                    path
                )
            );
            var writer = new PdfImportWriter(c, import.Settings, pdf.Pages[number - 1].UserUnit, path);
            List<PdfImportThing> things = null;

            using (CadProgressMeter meter = c.Progress.Start(CadTexts.Get("cmd.pdf-import.importing-pdf")))
            {
                void Read(IProgress<double> share, CancellationToken stop) =>
                    things = import.Read(pdf, number, share, stop);

                // The window runs it so that Esc stops it; a routine or a program waits for it here.
                Action<IProgress<double>, CancellationToken> work = Read;

                try
                {
                    if (!c.Session.FileDialogs || !c.Session.Request("PDFIMPORTRUN", c.Document, work))
                    {
                        Read(meter, CancellationToken.None);
                    }
                }
                catch (PdfException exception)
                {
                    c.Write(exception.Message);
                    return false;
                }
            }

            if (things == null)
            {
                return false;
            }

            writer.Prepare(things);
            CadSpace space = c.Space;

            if (things.Count > 0 && !c.Apply(null, s => writer.Write(s, space, things, position)).Succeeded)
            {
                // Why is already said; the underlay is not asked about.
                c.Write(CadTexts.Get("cmd.pdf-import.nothing-was-imported"));
                return false;
            }

            foreach (string note in import.Notes.Concat(writer.Notes))
            {
                c.Write(note);
            }

            c.Write(
                writer.Summary == null
                    ? CadTexts.Format("cmd.pdf-import.imported-nothing", number, Path.GetFileName(path))
                    : CadTexts.Format("cmd.pdf-import.imported-page", number, Path.GetFileName(path), writer.Summary)
            );
            return true;
        }
    }
}
