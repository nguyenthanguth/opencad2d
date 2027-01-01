using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands of PDF underlays, in AutoCAD 2021's words: PDFATTACH and -PDFATTACH (a page of a PDF placed as a PDFUNDERLAY),
    /// PDFADJUST and -PDFADJUST (fade, contrast and monochrome), PDFCLIP (the boundary), PDFLAYERS (the PDF's layers on and off),
    /// the variables PDFFRAME, FRAME and PDFOSNAP, and -PDFUNDERLAY, the typed form the External References palette runs to
    /// list, detach, unload, reload and re-path the definitions of PDF underlays, as -IMAGE does for pictures. Each change of
    /// the drawing is one undo step.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] PdfUnderlayOptions = { "?", "Detach", "Path", "Reload", "Unload" };
        private static readonly string[] PdfAdjustOptions = { "Fade", "Contrast", "Monochrome" };
        private const string PdfAdjustOptionKey = "pdfadjust.option";
        private const string PdfAdjustFadeKey = "pdfadjust.fade";
        private const string PdfAdjustContrastKey = "pdfadjust.contrast";
        private const string PdfAdjustMonoKey = "pdfadjust.mono";
        private static readonly string[] PdfUnits =
        {
            "MM",
            "Centimeter",
            "Meter",
            "Kilometer",
            "Inch",
            "Foot",
            "Yard",
            "MILe",
            "Unitless",
        };

        internal static void AddPdfTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("PDFATTACH", PdfAttach));
            registry.Add(new CadCommand("-PDFATTACH", PdfAttachTyped));
            registry.Add(new CadCommand("PDFADJUST", PdfAdjust, true));
            registry.Add(new CadCommand("-PDFADJUST", PdfAdjust, true));
            registry.Add(new CadCommand("PDFCLIP", PdfClip));
            registry.Add(new CadCommand("PDFLAYERS", PdfLayers));
            registry.Add(new CadCommand("-PDFUNDERLAY", PdfUnderlayTyped));
            AddPdfImportTo(registry);

            // Whether the frames of PDF underlays are drawn and plotted: none, shown and plotted, shown and left off a plot. A change
            // is one drawing undo step, saved in the drawing's AcDbVariableDictionary (PDFFRAME).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PDFFRAME",
                        true,
                        0,
                        2,
                        s => s.Document.PdfFrame,
                        (c, v) =>
                        {
                            c.Document.PdfFrame = v;
                            c.Document.Regen();
                        },
                        "PDFFRAME"
                    )
                    .Recorded(CadEditRecordKind.TableChanged)
                    .StoredInDictionary()
                    .Regenerating()
            );

            // Whether object snaps find the geometry of PDF underlays; kept by the app (AutoCAD Registry, DBMOD = 0).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "PDFOSNAP",
                        false,
                        0,
                        1,
                        s => s.Document.PdfOsnap ? 1 : 0,
                        (c, v) =>
                        {
                            c.Document.PdfOsnap = v != 0;
                            c.Document.Regen();
                        },
                        "PDFOSNAP"
                    )
                    .KeptIn(CadVariableStorage.App)
            );

            // The frames of images, PDF underlays, clipped references and wipeouts set together: 0 none, 1 shown and plotted,
            // 2 shown and not plotted (IMAGEFRAME, PDFFRAME, XCLIPFRAME and WIPEOUTFRAME); 3 where they differ, as AutoCAD
            // reads FRAME of a drawing whose frames are set differently (accoreconsole: a new drawing reads 3, FRAME 0 makes
            // all four 0 and U gives them back).
            registry.AddVariable(
                CadSystemVariable
                    .Whole(
                        "FRAME",
                        true,
                        0,
                        2,
                        s =>
                        {
                            DxfDatabase database = s.Document.Database;
                            int images = ImageFrameOf(database);
                            return
                                images == s.Document.PdfFrame
                                && images == WipeoutFrameOf(s)
                                && (!KeepsXclipFrame(database) || images == database.XclipFrame)
                                ? images
                                : 3;
                        },
                        (c, v) =>
                        {
                            (
                                ImageVariables(c.Database) ?? DxfRasterVariables.GetRasterVariables(c.Database)
                            ).ImageFrame = FrameSettingOf(v);
                            c.Document.PdfFrame = v;
                            SetWipeoutFrame(c, v);

                            if (KeepsXclipFrame(c.Database))
                            {
                                c.Database.XclipFrame = v;
                            }
                        },
                        "FRAME",
                        ImageFrameRefused
                    )
                    .Recorded(CadEditRecordKind.TableChanged)
                    .KeptIn(CadVariableStorage.NotSaved)
                    .AlsoRecording(FrameRecord)
                    .Regenerating()
            );
        }

        /// <summary>Whether the drawing keeps XCLIPFRAME, as the variable itself says: a drawing before R2004 does not.</summary>
        private static bool KeepsXclipFrame(DxfDatabase database) => !CadDrawingFile.IsBefore(database, "AC1018");

        /// <summary>The record that puts PDFFRAME and WIPEOUTFRAME's session mode back (false) or forward (true) when FRAME is undone or redone.</summary>
        private static CadEditRecord FrameRecord(CadCommandSession session, int value)
        {
            int wasPdf = session.Document.PdfFrame;
            int wasWipeout = WipeoutFrameOf(session);
            return new CadEditRecord(
                CadEditRecordKind.SettingChanged,
                null,
                CadDocument.PdfFrameProperty,
                wasPdf.ToString(CultureInfo.InvariantCulture),
                value.ToString(CultureInfo.InvariantCulture)
            )
            {
                Replay = (document, forward) =>
                {
                    document.PdfFrame = forward ? value : wasPdf;
                    session.Remembered[WipeoutFrameKey] = forward ? value : wasWipeout;
                    document.Regen();
                },
            };
        }

        #region PDFATTACH

        /// <summary>
        /// PDFATTACH: the window's Attach PDF Underlay dialog, after the file dialog or, with FILEDIA 0, "Path to PDF file to
        /// attach:"; OK attaches each page chosen as an underlay, asking on the command line what is to be specified on screen.
        /// With no window, -PDFATTACH's prompts.
        /// </summary>
        private static IEnumerable<CadPrompt> PdfAttach(CadCommandContext c)
        {
            var request = new CadAttachRequest(c.Document, CadAttachKind.Pdf, c.Session);

            if (!c.Session.FileDialogs)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pdf.path-to-pdf-file-to-attach"));
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (typed.Length == 0)
                {
                    yield break;
                }

                request.FileName = FileOf(c, typed, ".pdf");

                if (request.Error != null)
                {
                    c.Write(request.Error);
                    yield break;
                }
            }

            if (!c.Session.Request("PDFATTACH", c.Document, request))
            {
                // With no window, the file typed already for FILEDIA 0 asks its page and placing as the typed command does.
                foreach (CadPrompt prompt in PdfAttachTyped(c, request))
                {
                    yield return prompt;
                }

                yield break;
            }

            if (request.Action != CadDialogAction.Ok)
            {
                yield break;
            }

            foreach (CadPrompt prompt in PlacePdf(c, request, false))
            {
                yield return prompt;
            }
        }

        private static IEnumerable<CadPrompt> PdfAttachTyped(CadCommandContext c) =>
            PdfAttachTyped(c, new CadAttachRequest(c.Document, CadAttachKind.Pdf, c.Session));

        /// <summary>
        /// -PDFATTACH: "Path to PDF file to attach:", "Enter page number or [?] &lt;1&gt;:" (? lists the pages), then the insertion
        /// point, the scale and the rotation as -IMAGE Attach asks them.
        /// </summary>
        private static IEnumerable<CadPrompt> PdfAttachTyped(CadCommandContext c, CadAttachRequest request)
        {
            if (request.FileName == null)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pdf.path-to-pdf-file-to-attach"));
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (typed.Length == 0)
                {
                    yield break;
                }

                request.FileName = FileOf(c, typed, ".pdf");
            }

            if (request.Error != null)
            {
                c.Write(request.Error);
                yield break;
            }

            while (true)
            {
                yield return CadPrompt.ForInteger(CadTexts.Get("cmd.pdf.enter-page-number"), new[] { "?" }, "1");

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    yield return CadPrompt.ForString(CadTexts.Get("cmd.pdf.enter-page-s-to-list"), "*");
                    ListPdfPages(c, request, c.Input.Kind == CadInputKind.Text ? c.Input.Text : "*");
                    continue;
                }

                int page = 1;

                if (c.Input.Kind == CadInputKind.Number)
                {
                    page = (int)c.Input.Number;
                }
                else if (!c.Input.IsNone)
                {
                    yield break;
                }

                if (page < 1 || page > request.PageCount)
                {
                    c.Write(
                        CadTexts.Format(
                            "cmd.pdf.requires-an-integer-value-between-1",
                            request.PageCount.ToString(CultureInfo.InvariantCulture)
                        )
                    );
                    continue;
                }

                request.SelectedPages.Clear();
                request.SelectedPages.Add(page);
                break;
            }

            request.SpecifyScaleOnScreen = true;
            request.SpecifyRotationOnScreen = true;

            foreach (CadPrompt prompt in PlacePdf(c, request, true))
            {
                yield return prompt;
            }
        }

        /// <summary>-PDFATTACH ?: the pages whose numbers match, each as "Page 1 - 8.5 x 11 inches"; "No matching pages found." where none does.</summary>
        private static void ListPdfPages(CadCommandContext c, CadAttachRequest request, string wanted)
        {
            string[] patterns = wanted.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
            int listed = 0;

            for (int page = 1; page <= request.PageCount; page++)
            {
                string number = page.ToString(CultureInfo.InvariantCulture);

                if (patterns.Any(p => CadWildcard.IsMatch(number, p, true)))
                {
                    c.Write(
                        CadTexts.Line(
                            "cmd.pdf.page-x-inches",
                            number,
                            Plain(request.PageWidth(page)),
                            Plain(request.PageHeight(page))
                        )
                    );
                    listed++;
                }
            }

            if (listed == 0)
            {
                c.Write(CadTexts.Get("cmd.pdf.no-matching-pages-found"));
            }
        }

        /// <summary>The factor that makes the inches of a PDF page the unit asked: the scale of a page in a drawing of a unit, as the Unit option of the scale prompt sets it.</summary>
        internal static double PdfUnitScale(string unit, DxfUnits drawing)
        {
            double from;

            switch (unit)
            {
                case "MM":
                    from = 1.0;
                    break;
                case "Centimeter":
                    from = 10.0;
                    break;
                case "Meter":
                    from = 1000.0;
                    break;
                case "Kilometer":
                    from = 1E6;
                    break;
                case "Inch":
                    from = 25.4;
                    break;
                case "Foot":
                    from = 304.8;
                    break;
                case "Yard":
                    from = 914.4;
                    break;
                case "MILe":
                    from = 1609344.0;
                    break;
                default:
                    return 1.0;
            }

            double to = CadUnitScale.Millimetres(drawing);
            return to > 0.0 ? from / to : 1.0;
        }

        /// <summary>
        /// Attaches the pages a request chooses and places their underlays, in one undo step, as AutoCAD 2021 asks: "Specify
        /// insertion point &lt;0,0&gt;:", "Base image size: Width: 2.777778, Height: 1.388889, Inches", "Specify scale factor or
        /// [Unit] &lt;1&gt;:" and "Specify rotation angle &lt;0&gt;:". A page of a file already attached is shown by the
        /// definition it has; each page chosen is placed at the one point, scale and rotation.
        /// </summary>
        private static IEnumerable<CadPrompt> PlacePdf(CadCommandContext c, CadAttachRequest request, bool typed)
        {
            if (request.Error != null)
            {
                c.Write(request.Error);
                yield break;
            }

            if (request.SelectedPages.Count == 0)
            {
                yield break;
            }

            if (c.Database.NamedObjectsDictionary == null || CadDrawingFile.IsBefore(c.Database, "AC1024"))
            {
                c.Write(CadTexts.Get("cmd.pdf.a-drawing-older-than-autocad-2010"));
                yield break;
            }

            GeoPoint3 point = request.Point;
            double scale = request.Scale.X;
            double rotation = request.Rotation;

            if (request.SpecifyPointOnScreen)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-insertion-point"),
                    null,
                    null,
                    typed ? "0,0" : null
                );

                if (c.Input.IsPoint)
                {
                    point = P3(c.Input.Point);
                }
                else if (!c.Input.IsNone || !typed)
                {
                    yield break;
                }
            }

            if (request.SpecifyScaleOnScreen)
            {
                int first = request.SelectedPages[0];
                c.Write(
                    CadTexts.Format(
                        "cmd.pdf.base-image-size-width-height",
                        Plain(request.PageWidth(first)),
                        Plain(request.PageHeight(first)),
                        UnitName(c.Database.Insunits)
                    )
                );

                bool again = true;
                string offered = Plain(scale);

                while (again)
                {
                    again = false;
                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.common.specify-scale-factor"),
                            new GeoPoint2(point.X, point.Y),
                            new[] { "Unit" },
                            offered
                        )
                        .PositiveOnly();

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.pdf.enter-unit"), PdfUnits, "Unitless");

                        if (c.Input.Kind == CadInputKind.Keyword)
                        {
                            scale = PdfUnitScale(c.Input.Text, c.Database.Insunits);
                            offered = Plain(scale);
                            again = true;
                        }
                    }
                    else if (c.Input.Kind == CadInputKind.Number && c.Input.Number > 0.0)
                    {
                        scale = c.Input.Number;
                    }
                }
            }

            if (request.SpecifyRotationOnScreen)
            {
                yield return CadPrompt
                    .ForAngle(
                        CadTexts.Get("cmd.common.specify-rotation-angle"),
                        new GeoPoint2(point.X, point.Y),
                        null,
                        Number(0.0)
                    )
                    .Turning();

                if (c.Input.Kind == CadInputKind.Number)
                {
                    rotation = c.Input.Number;
                }
            }

            double angle = c.Session.Ucs.AngleToWorld(rotation);
            string saved = request.SavedPath;
            CadSpace space = c.Space;
            string[] pages = request.SelectedPages.Select(p => p.ToString(CultureInfo.InvariantCulture)).ToArray();
            GeoPoint3 at = point;
            double factor = scale;

            c.Apply(null, s =>
            {
                DxfDBDictionary dictionary = DxfPdfDefinition.CreatePdfDictionary(s.Database);

                foreach (string page in pages)
                {
                    DxfPdfDefinition definition = null;

                    foreach (DxfDBDictionaryEntry entry in dictionary)
                    {
                        if (
                            entry.Value is DxfPdfDefinition existing
                            && existing.ItemName == page
                            && string.Equals(existing.SourceFileName, saved, StringComparison.OrdinalIgnoreCase)
                        )
                        {
                            definition = existing;
                            break;
                        }
                    }

                    if (definition == null)
                    {
                        definition = new DxfPdfDefinition(saved, page);
                        dictionary.SetAt(DxfPdfDefinition.SuggestName(dictionary, saved, page), definition);
                    }

                    var underlay = new DxfPdfUnderlay(definition);
                    s.Append(space, Current(c, underlay));
                    underlay.Position = at;
                    underlay.ScaleFactors = new GeoVector3(factor, factor, factor);
                    underlay.Rotation = angle;
                }
            });
        }

        #endregion

        #region PDFADJUST

        /// <summary>
        /// PDFADJUST and -PDFADJUST: "Select PDF underlay:", then "Enter PDF underlay option [Fade/Contrast/Monochrome] &lt;Fade&gt;:",
        /// "Enter fade value (0-100) &lt;0&gt;:", "Enter contrast value (0-100) &lt;100&gt;:" or "Monochrome? [Yes/No] &lt;No&gt;:", for
        /// the underlays selected, which must all be of PDFs. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> PdfAdjust(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(
                    CadPrompt
                        .ForSelection(CadTexts.Get("cmd.pdf.select-pdf-underlay"))
                        .WhenFound(c.ReportLocked)
                        .LeavingOutLocked(),
                    e => e is DxfPdfUnderlay
                )
            )
            {
                yield return prompt;
            }

            List<string> handles = PdfUnderlaysOf(c, c.Input.Handles);

            if (handles == null || handles.Count == 0)
            {
                yield break;
            }

            int optionIndex = (int)Kept(c.Session, PdfAdjustOptionKey, 0.0);

            if (optionIndex < 0 || optionIndex >= PdfAdjustOptions.Length)
            {
                optionIndex = 0;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.pdf.enter-pdf-underlay-option"),
                PdfAdjustOptions,
                PdfAdjustOptions[optionIndex]
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;
            int chosenIndex = Array.IndexOf(PdfAdjustOptions, option);

            if (chosenIndex >= 0)
            {
                c.Remember(PdfAdjustOptionKey, chosenIndex);
            }

            if (option == "Monochrome")
            {
                bool defaultMono = Kept(c.Session, PdfAdjustMonoKey, 0.0) != 0.0;
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.pdf.monochrome"),
                    new[] { "Yes", "No" },
                    defaultMono ? "Yes" : "No"
                );

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                bool mono = c.Input.Is("Yes");
                c.Remember(PdfAdjustMonoKey, mono ? 1.0 : 0.0);
                SetPdfUnderlays(c, handles, "Monochrome", mono ? "On" : "Off", u => u.Monochrome = mono);
                yield break;
            }

            string range = CadTexts.Get("cmd.pdf.requires-an-integer-between-0-and");
            bool fade = option == "Fade";
            string valueKey = fade ? PdfAdjustFadeKey : PdfAdjustContrastKey;
            int defaultValue = (int)Kept(c.Session, valueKey, fade ? 25.0 : 75.0);
            int value;

            while (true)
            {
                yield return CadPrompt
                    .ForInteger(
                        fade ? CadTexts.Get("cmd.pdf.enter-fade-value") : CadTexts.Get("cmd.pdf.enter-contrast-value"),
                        null,
                        defaultValue.ToString(CultureInfo.InvariantCulture)
                    )
                    .Refusing(range);

                if (c.Input.Kind == CadInputKind.Number)
                {
                    value = (int)Math.Round(c.Input.Number);
                }
                else if (c.Input.IsNone)
                {
                    value = defaultValue;
                }
                else
                {
                    yield break;
                }

                if (value < 0 || value > 100)
                {
                    c.Write(range);
                    continue;
                }

                break;
            }

            c.Remember(valueKey, value);
            SetPdfUnderlays(c, handles, fade ? "Fade" : "Contrast", value.ToString(CultureInfo.InvariantCulture), u =>
            {
                if (fade)
                {
                    u.Fade = value;
                }
                else
                {
                    u.Contrast = value;
                }
            });
        }

        /// <summary>The handles among those selected that are of PDF underlays on layers that are not locked; "Object selected was not a PDF underlay." where one is not.</summary>
        private static List<string> PdfUnderlaysOf(CadCommandContext c, IReadOnlyList<string> selected)
        {
            var handles = new List<string>();

            foreach (string handle in selected ?? Array.Empty<string>())
            {
                if (!(c.Document.FindEntity(handle) is DxfPdfUnderlay))
                {
                    c.Write(CadTexts.Get("cmd.pdf.object-selected-was-not-a-pdf"));
                    return null;
                }

                handles.Add(handle);
            }

            return c.Unlocked(handles).ToList();
        }

        /// <summary>Sets a property of the underlays of some handles in one undo step.</summary>
        private static void SetPdfUnderlays(
            CadCommandContext c,
            List<string> handles,
            string property,
            string text,
            Action<DxfPdfUnderlay> set
        )
        {
            c.Apply(
                handles
                    .Select(h => new CadEditRecord(CadEditRecordKind.PropertyChanged, h, property, null, text))
                    .ToList(),
                s =>
                {
                    foreach (string handle in handles)
                    {
                        set((DxfPdfUnderlay)s.Document.FindEntity(handle));
                    }
                }
            );
        }

        #endregion

        #region PDFCLIP

        /// <summary>
        /// PDFCLIP: "Select PDF to clip:", then "Enter PDF clipping option [ON/OFF/Delete/New boundary] &lt;New&gt;:": ON and OFF
        /// switch the clip, Delete takes the boundary away, New boundary asks a rectangle, a polygon or a closed polyline, Invert
        /// clip switching between hiding what lies outside and what lies inside, as IMAGECLIP does for pictures.
        /// </summary>
        private static IEnumerable<CadPrompt> PdfClip(CadCommandContext c)
        {
            string handle = null;
            DxfPdfUnderlay picked = null;

            while (picked == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.pdf.select-pdf-to-clip"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                handle = c.Input.Handles[0];

                if (!(c.Document.FindEntity(handle) is DxfPdfUnderlay found))
                {
                    c.Write(CadTexts.Get("cmd.pdf.object-selected-was-not-a-pdf"));
                    continue;
                }

                if (CadLayerEditor.IsLocked(c.Database, found.Layer))
                {
                    c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                    continue;
                }

                picked = found;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.pdf.enter-pdf-clipping-option"),
                new[] { "ON", "OFF", "Delete", "New boundary" },
                "New boundary"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;

            if (option == "ON" || option == "OFF")
            {
                bool on = option == "ON";
                SetPdfUnderlays(c, new List<string> { handle }, "Clipping", on ? "On" : "Off", u => u.IsClipped = on);
                yield break;
            }

            if (option == "Delete")
            {
                SetPdfUnderlays(c, new List<string> { handle }, "Clip boundary", "Whole page", u => // not translated: a name, compared with or stored
                {
                    u.ClearClipBoundary();
                    u.IsClipped = false;
                });
                yield break;
            }

            if (picked.HasClipBoundary)
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.pdf.delete-old-boundary"),
                    new[] { "Yes", "No" },
                    "Yes"
                );

                if (c.Input.Is("No"))
                {
                    yield break;
                }
            }

            bool inverted = false;
            List<GeoPoint2> corners = null;
            List<GeoPoint2> pageCorners = null;
            bool rectangle = true;

            while (corners == null)
            {
                c.Write(
                    inverted
                        ? CadTexts.Get("cmd.pdf.inside-mode-objects-inside-boundary-will")
                        : CadTexts.Get("cmd.pdf.outside-mode-objects-outside-boundary-will")
                );
                yield return ClipBoundaryPrompt();

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                if (c.Input.Is("Invert clip"))
                {
                    inverted = !inverted;
                    continue;
                }

                if (c.Input.Is("Rectangular"))
                {
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.pdf.specify-first-corner-point"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 first = c.Input.Point;
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.pdf.specify-opposite-corner-point"), first);

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 second = c.Input.Point;
                    corners = new List<GeoPoint2> { first, second };
                    rectangle = true;
                    continue;
                }

                if (c.Input.Is("Polygonal"))
                {
                    var points = new List<GeoPoint2>();
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-point"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    points.Add(c.Input.Point);

                    while (true)
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Get("cmd.common.specify-next-point"),
                            points[points.Count - 1],
                            points.Count >= 3 ? new[] { "Close", "Undo" } : new[] { "Undo" }
                        );

                        if (c.Input.IsPoint)
                        {
                            points.Add(c.Input.Point);
                            continue;
                        }

                        if (c.Input.Is("Undo"))
                        {
                            if (points.Count > 1)
                            {
                                points.RemoveAt(points.Count - 1);
                            }

                            continue;
                        }

                        break;
                    }

                    if (points.Count < 3)
                    {
                        yield break;
                    }

                    corners = points;
                    rectangle = false;
                    continue;
                }

                while (corners == null)
                {
                    yield return CadPrompt
                        .ForEntity(CadTexts.Get("cmd.pdf.select-polyline"))
                        .Expecting("Last")
                        .MissingWith(CadTexts.Get("cmd.pdf.nothing-selected"));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    DxfEntity pickedEntity = c.Document.FindEntity(c.Input.Handles[0]);

                    if (!TryPolylineVertices(pickedEntity, out List<GeoPoint3> raw))
                    {
                        c.Write(CadTexts.Get("cmd.pdf.selected-object-is-not-a-polyline"));
                        continue;
                    }

                    Tolerance pickTol = c.Session.Tolerance;
                    double pointTol = pickTol.EqualPoint;
                    var candidate = new List<GeoPoint2>();

                    foreach (GeoPoint3 at in raw)
                    {
                        var point = new GeoPoint2(at.X, at.Y);

                        if (candidate.Count == 0 || (point - candidate[candidate.Count - 1]).Length > pointTol)
                        {
                            candidate.Add(point);
                        }
                    }

                    if (candidate.Count > 1 && (candidate[candidate.Count - 1] - candidate[0]).Length <= pointTol)
                    {
                        candidate.RemoveAt(candidate.Count - 1);
                    }

                    if (candidate.Count < 3)
                    {
                        c.Write(CadTexts.Get("cmd.pdf.invalid-clipping-boundary"));
                        continue;
                    }

                    // Trim polyline boundary to the PDF page rectangle [0, width] x [0, height], matching AutoCAD 2021.
                    if (!PdfSelfIntersects(candidate, pointTol))
                    {
                        var targetUnderlay = (DxfPdfUnderlay)c.Document.FindEntity(handle);

                        if (TryWorldToPdfPage(targetUnderlay, candidate, pickTol, out List<GeoPoint2> inPage))
                        {
                            PdfPage pdfPage = CadPdfCache.PageOf(
                                c.Document,
                                null,
                                targetUnderlay.Definition,
                                out _,
                                out _,
                                out _
                            );

                            if (pdfPage != null && pdfPage.WidthInches > pointTol && pdfPage.HeightInches > pointTol)
                            {
                                List<GeoPoint2> clipped = ClipPolygonToRect(
                                    inPage,
                                    0.0,
                                    0.0,
                                    pdfPage.WidthInches,
                                    pdfPage.HeightInches,
                                    pointTol
                                );

                                if (clipped.Count < 3 || Math.Abs(Area(clipped)) <= pointTol)
                                {
                                    c.Write(CadTexts.Get("cmd.pdf.invalid-clipping-boundary"));
                                    continue;
                                }

                                pageCorners = clipped;
                            }
                            else
                            {
                                pageCorners = inPage;
                            }
                        }
                    }

                    corners = candidate;
                }

                rectangle = false;
            }

            Tolerance tolerance = c.Session.Tolerance;

            if (pageCorners == null)
            {
                var underlayEntity = (DxfPdfUnderlay)c.Document.FindEntity(handle);

                if (!TryWorldToPdfPage(underlayEntity, corners, tolerance, out pageCorners))
                {
                    c.Write(CadTexts.Get("cmd.pdf.invalid-clipping-boundary"));
                    yield break;
                }

                // Rectangular and Polygonal clamp each picked vertex to the PDF page rectangle [0, width] x [0, height],
                // matching AutoCAD 2021 (Select polyline already polygon-clipped above).
                PdfPage pdfPage = CadPdfCache.PageOf(c.Document, null, underlayEntity.Definition, out _, out _, out _);

                if (
                    pdfPage != null
                    && pdfPage.WidthInches > tolerance.EqualPoint
                    && pdfPage.HeightInches > tolerance.EqualPoint
                )
                {
                    for (int i = 0; i < pageCorners.Count; i++)
                    {
                        pageCorners[i] = ClampPointToRect(
                            pageCorners[i],
                            0.0,
                            0.0,
                            pdfPage.WidthInches,
                            pdfPage.HeightInches
                        );
                    }
                }
            }

            if (rectangle)
            {
                if (
                    Math.Abs(pageCorners[1].X - pageCorners[0].X) <= tolerance.EqualPoint
                    || Math.Abs(pageCorners[1].Y - pageCorners[0].Y) <= tolerance.EqualPoint
                )
                {
                    c.Write(CadTexts.Get("cmd.pdf.invalid-clipping-boundary"));
                    yield break;
                }
            }
            else
            {
                if (PdfSelfIntersects(corners, tolerance.EqualPoint))
                {
                    c.Write(CadTexts.Get("cmd.pdf.self-intersecting-clip-boundaries-are-not"));
                    yield break;
                }

                if (pageCorners.Count < 3 || Math.Abs(Area(pageCorners)) <= tolerance.EqualPoint)
                {
                    c.Write(CadTexts.Get("cmd.pdf.invalid-clipping-boundary"));
                    yield break;
                }
            }

            GeoPoint2[] boundary = pageCorners.ToArray();
            bool invert = inverted;
            bool asRectangle = rectangle;
            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "Clip boundary", // not translated: the name of an edit, read by programs
                        null,
                        asRectangle ? "Rectangular" : "Polygonal"
                    ),
                },
                s =>
                {
                    var underlay = (DxfPdfUnderlay)s.Document.FindEntity(handle);
                    underlay.SetClipBoundary(boundary);
                    underlay.IsClipInverted = invert;
                }
            );
        }

        /// <summary>Converts world 2D points into a PDF underlay's page coordinates, returning false if its transform is singular.</summary>
        private static bool TryWorldToPdfPage(
            DxfPdfUnderlay underlay,
            IReadOnlyList<GeoPoint2> worldPoints,
            Tolerance tolerance,
            out List<GeoPoint2> pagePoints
        )
        {
            GeoTransform3 toPage;

            try
            {
                toPage = underlay.Transform.Inverse(tolerance);
            }
            catch (InvalidOperationException)
            {
                pagePoints = null;
                return false;
            }

            pagePoints = new List<GeoPoint2>(worldPoints.Count);

            foreach (GeoPoint2 corner in worldPoints)
            {
                GeoPoint3 page = toPage.Transform(new GeoPoint3(corner.X, corner.Y, 0.0));
                pagePoints.Add(new GeoPoint2(page.X, page.Y));
            }

            return true;
        }

        /// <summary>
        /// Whether the polygon of some corners crosses itself: two of its sides that do not share a corner cross properly. A side
        /// that only touches another (a boundary of no area) is left to the "Invalid clipping boundary." check, as PDFCLIP and
        /// IMAGECLIP answer; XCLIP's stricter test also refuses touching sides.
        /// </summary>
        private static bool PdfSelfIntersects(IReadOnlyList<GeoPoint2> corners, double tolerance)
        {
            int n = corners.Count;

            for (int i = 0; i < n; i++)
            {
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1)
                    {
                        continue;
                    }

                    if (
                        SidesStrictlyCross(
                            corners[i],
                            corners[(i + 1) % n],
                            corners[j],
                            corners[(j + 1) % n],
                            tolerance
                        )
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        #endregion

        #region PDFLAYERS

        /// <summary>
        /// PDFLAYERS: "Select PDF underlay:", then the window's PDF Layers dialog, a list of the PDF's layers each on or off. With no
        /// window the layers are listed and "Enter layer name to switch or [All ON/All OFf]" asks which to switch, until Enter. One
        /// undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> PdfLayers(CadCommandContext c)
        {
            string handle = null;
            DxfPdfUnderlay underlay = null;

            while (underlay == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.pdf.select-pdf-underlay"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                handle = c.Input.Handles[0];

                if (!(c.Document.FindEntity(handle) is DxfPdfUnderlay found))
                {
                    c.Write(CadTexts.Get("cmd.pdf.object-selected-was-not-a-pdf"));
                    continue;
                }

                if (CadLayerEditor.IsLocked(c.Database, found.Layer))
                {
                    c.Write(CadTexts.Get("cmd.common.on-locked-layer"));
                    continue;
                }

                underlay = found;
            }

            PdfDocument pdf = PdfOf(c, underlay);

            if (pdf == null)
            {
                c.Write(CadTexts.Get("cmd.pdf.the-pdf-of-the-underlay-cannot"));
                yield break;
            }

            if (pdf.Layers.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.pdf.there-is-no-layer-in-the"));
                yield break;
            }

            var request = new CadPdfLayersRequest(
                underlay.Name ?? string.Empty,
                pdf.Layers.Select(l => l.Name).ToList(),
                CadPdfLayers.Overrides(underlay),
                pdf.Layers
            );

            if (c.Session.Request("PDFLAYERS", c.Document, request))
            {
                if (request.Action == CadDialogAction.Ok)
                {
                    WritePdfLayers(c, handle, request.Overrides);
                }

                yield break;
            }

            var overrides = new Dictionary<string, bool>(request.Overrides, StringComparer.Ordinal);
            bool changed = false;

            while (true)
            {
                foreach (PdfLayer layer in pdf.Layers)
                {
                    c.Write("  " + layer.Name.PadRight(30) + (CadPdfLayers.IsOn(layer, overrides) ? "On" : "Off")); // not translated: a name, compared with or stored
                }

                yield return CadPrompt
                    .ForKeywordOrText(
                        CadTexts.Get("cmd.pdf.enter-layer-name-to-switch-or"),
                        new[] { "All ON", "All OFf" },
                        "done"
                    )
                    .AllowingSpaces();

                if (c.Input.Kind == CadInputKind.Keyword)
                {
                    bool on = c.Input.Is("All on");

                    foreach (PdfLayer layer in pdf.Layers)
                    {
                        overrides[layer.Name] = on;
                    }

                    changed = true;
                    continue;
                }

                if (
                    c.Input.Kind != CadInputKind.Text
                    || c.Input.Text.Trim().Length == 0
                    || c.Input.Text.Trim() == "done"
                )
                {
                    break;
                }

                PdfLayer named = pdf.Layers.FirstOrDefault(l =>
                    string.Equals(l.Name, c.Input.Text.Trim(), StringComparison.OrdinalIgnoreCase)
                );

                if (named == null)
                {
                    c.Write(CadTexts.Get("cmd.pdf.no-matching-layer-found"));
                    continue;
                }

                overrides[named.Name] = !CadPdfLayers.IsOn(named, overrides);
                changed = true;
            }

            if (changed)
            {
                WritePdfLayers(c, handle, overrides);
            }
        }

        private static void WritePdfLayers(
            CadCommandContext c,
            string handle,
            IReadOnlyDictionary<string, bool> overrides
        )
        {
            var kept = new Dictionary<string, bool>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, bool> pair in overrides)
            {
                kept[pair.Key] = pair.Value;
            }

            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "PDF layers", // not translated: the name of an edit, read by programs
                        null,
                        kept.Count.ToString(CultureInfo.InvariantCulture)
                    ),
                },
                s => CadPdfLayers.Set((DxfPdfUnderlay)s.Document.FindEntity(handle), kept)
            );
        }

        /// <summary>The PDF an underlay shows, read; null where its file is not found or cannot be read.</summary>
        private static PdfDocument PdfOf(CadCommandContext c, DxfPdfUnderlay underlay)
        {
            string found = c.Document.Xrefs.Locate(underlay.Path, c.Document.DrawingFolder);
            return found == null ? null : CadPdfCache.Get(found, out _);
        }

        #endregion

        #region -PDFUNDERLAY

        /// <summary>
        /// -PDFUNDERLAY: "Enter PDF underlay option [?/Detach/Path/Reload/Unload]:", each option asking the names of the definitions
        /// it acts on with wildcards and commas, as -IMAGE does: the typed form of what the External References palette does to a
        /// PDF underlay.
        /// </summary>
        private static IEnumerable<CadPrompt> PdfUnderlayTyped(CadCommandContext c)
        {
            if (PdfsNamed(c.Database, "*").Count == 0)
            {
                c.Write(CadTexts.Get("cmd.pdf.no-pdf-underlays-in-current-drawing"));
                yield break;
            }

            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.pdf.enter-pdf-underlay-option"), PdfUnderlayOptions);

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;
            yield return CadPrompt.ForString(
                option == "?" ? CadTexts.Get("cmd.pdf.pdf-underlays-to-list")
                    : option == "Detach" ? CadTexts.Get("cmd.pdf.underlays-to-detach")
                    : option == "Path" ? CadTexts.Get("cmd.pdf.underlays-to-path")
                    : option == "Reload" ? CadTexts.Get("cmd.pdf.underlays-to-reload")
                    : CadTexts.Get("cmd.pdf.underlays-to-unload"),
                option == "?" ? "*" : null
            );
            string names =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim()
                : option == "?" ? "*"
                : null;

            if (names == null)
            {
                yield break;
            }

            List<KeyValuePair<string, DxfPdfDefinition>> found = PdfsNamed(c.Database, names);

            if (found.Count == 0 && option != "?")
            {
                c.Write(CadTexts.Get("cmd.pdf.no-matching-pdf-underlay-names-found"));
                yield break;
            }

            switch (option)
            {
                case "?":
                    c.Write(CadTexts.Get("cmd.pdf.underlay-list-heading"));
                    c.Write(new string('-', 17).PadRight(33) + new string('-', 9) + "  " + new string('-', 10));

                    foreach (KeyValuePair<string, DxfPdfDefinition> pdf in found)
                    {
                        c.Write(
                            pdf.Key.PadRight(33)
                                + pdf.Value.GetEntityCount().ToString(CultureInfo.InvariantCulture).PadLeft(9)
                                + "  "
                                + pdf.Value.SourceFileName
                        );
                    }

                    c.Write(
                        CadTexts.Format(
                            "cmd.pdf.total-pdf-underlay-definitions",
                            found.Count.ToString(CultureInfo.InvariantCulture)
                        )
                    );
                    break;
                case "Detach":
                    DetachPdfs(c, found);
                    break;
                case "Unload":
                    SetPdfsLoaded(c, found, false);
                    break;
                case "Reload":
                    CadPdfCache.Clear();

                    foreach (KeyValuePair<string, DxfPdfDefinition> pdf in found)
                    {
                        c.Write(CadTexts.Get("cmd.pdf.reloading"));
                        string at = c.Document.Xrefs.Locate(pdf.Value.SourceFileName);
                        c.Write(
                            CadTexts.Line("cmd.pdf.reload-pdf-underlay", pdf.Key, (at ?? pdf.Value.SourceFileName))
                        );
                        c.Write(
                            at == null
                                ? CadTexts.Line("cmd.pdf.pdf-file-not-found", pdf.Key)
                                : CadTexts.Line("cmd.pdf.loaded-and-relinked", pdf.Key)
                        );
                    }

                    SetPdfsLoaded(c, found, true);
                    break;
                case "Path":
                    foreach (KeyValuePair<string, DxfPdfDefinition> pdf in found)
                    {
                        c.Write(CadTexts.Line("cmd.pdf.pdf-underlay-name", pdf.Key));
                        c.Write(CadTexts.Line("cmd.pdf.old-path", pdf.Value.SourceFileName));
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.pdf.enter-new-path"));
                        string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                        if (
                            typed.Length > 0
                            && !string.Equals(typed, pdf.Value.SourceFileName, StringComparison.Ordinal)
                        )
                        {
                            string key = pdf.Key;
                            c.Apply(
                                new[]
                                {
                                    new CadEditRecord(
                                        CadEditRecordKind.TableChanged,
                                        null,
                                        "PDF underlay path", // not translated: the name of an edit, read by programs
                                        pdf.Value.SourceFileName,
                                        typed
                                    ),
                                },
                                s =>
                                    ((DxfPdfDefinition)CadXrefManager.Pdfs(s.Database).GetAt(key)).SourceFileName =
                                        typed
                            );
                        }
                    }

                    break;
            }
        }

        /// <summary>Detaches PDF underlay definitions, erasing the underlays of each, in one undo step.</summary>
        private static void DetachPdfs(CadCommandContext c, List<KeyValuePair<string, DxfPdfDefinition>> found)
        {
            var planned = new List<CadEditRecord>();
            var handles = new HashSet<string>(found.Select(p => p.Value.Handle), StringComparer.OrdinalIgnoreCase);

            foreach (CadSpace space in c.Document.Spaces)
            {
                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        entity is DxfPdfUnderlay underlay
                        && handles.Contains(underlay.DefinitionHandle ?? string.Empty)
                    )
                    {
                        planned.Add(new CadEditRecord(CadEditRecordKind.Erased, entity.Handle));
                    }
                }
            }

            List<string> detaching = found.Select(p => p.Key).ToList();
            planned.Add(
                new CadEditRecord(
                    CadEditRecordKind.TableChanged,
                    null,
                    "Detach PDF underlay", // not translated: the name of an edit, read by programs
                    string.Join(",", detaching),
                    null
                )
            );
            c.Apply(planned, s =>
            {
                DxfDBDictionary dictionary = CadXrefManager.Pdfs(s.Database);

                foreach (string name in detaching)
                {
                    dictionary.GetAt(name).Erase();
                }
            });
        }

        /// <summary>
        /// Sets the loaded state (<see cref="DxfPdfDefinition.IsLoaded"/>) of each PDF underlay definition named, in one undo
        /// step through <see cref="CadCommandContext.Apply"/> so U restores the previous state and saving keeps it.
        /// </summary>
        private static void SetPdfsLoaded(
            CadCommandContext c,
            List<KeyValuePair<string, DxfPdfDefinition>> found,
            bool loaded
        )
        {
            var names = found.Select(p => p.Key).ToList();
            string property = loaded ? "Reload PDF underlay" : "Unload PDF underlay"; // not translated: a name, compared with or stored
            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, property, null, string.Join(",", names)),
                },
                s =>
                {
                    DxfDBDictionary dictionary = CadXrefManager.Pdfs(s.Database);

                    if (dictionary == null)
                    {
                        return;
                    }

                    foreach (string name in names)
                    {
                        if (dictionary.Contains(name) && dictionary.GetAt(name) is DxfPdfDefinition definition)
                        {
                            CadXrefManager.SetPdfLoaded(definition, loaded);
                        }
                    }
                }
            );
        }

        /// <summary>The definitions of PDF underlays of a drawing whose names match a list of names with wildcards, in ordinal order.</summary>
        private static List<KeyValuePair<string, DxfPdfDefinition>> PdfsNamed(DxfDatabase database, string names)
        {
            string[] patterns = names.Split(',').Select(p => p.Trim().Trim('"')).Where(p => p.Length > 0).ToArray();
            var found = new List<KeyValuePair<string, DxfPdfDefinition>>();
            DxfDBDictionary dictionary = CadXrefManager.Pdfs(database);

            if (dictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in dictionary)
                {
                    if (
                        entry.Value is DxfPdfDefinition definition
                        && patterns.Any(p => CadWildcard.IsMatch(entry.Key, p, true))
                    )
                    {
                        found.Add(new KeyValuePair<string, DxfPdfDefinition>(entry.Key, definition));
                    }
                }
            }

            found.Sort(
                (a, b) =>
                {
                    int byName = string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
                    return byName != 0 ? byName : string.CompareOrdinal(a.Key, b.Key);
                }
            );
            return found;
        }

        #endregion
    }

    /// <summary>
    /// What PDFLAYERS gives its PDF Layers dialog: the underlay's name, the layers the PDF has in its order, which of them the
    /// underlay has switched on or off, and what the dialog was closed with. The window writes <see cref="Overrides"/>.
    /// </summary>
    public sealed class CadPdfLayersRequest
    {
        private readonly IReadOnlyList<PdfLayer> _layers;

        internal CadPdfLayersRequest(
            string underlay,
            IReadOnlyList<string> names,
            Dictionary<string, bool> overrides,
            IReadOnlyList<PdfLayer> layers
        )
        {
            UnderlayName = underlay;
            LayerNames = names;
            Overrides = overrides;
            _layers = layers;
        }

        /// <summary>Gets the name of the underlay.</summary>
        public string UnderlayName { get; }

        /// <summary>Gets the names of the layers of the PDF, in the order it lists them.</summary>
        public IReadOnlyList<string> LayerNames { get; }

        /// <summary>Gets the layers the underlay switches on (true) or off (false) against the state the PDF opens with; the dialog's OK writes it.</summary>
        public Dictionary<string, bool> Overrides { get; }

        /// <summary>Gets or sets what the dialog was closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }

        /// <summary>Gets whether a layer is on as the PDF opens, which the underlay shows until it overrides it.</summary>
        public bool IsOnByDefault(string name)
        {
            foreach (PdfLayer layer in _layers)
            {
                if (layer.Name == name)
                {
                    return layer.IsOn;
                }
            }

            return true;
        }

        /// <summary>Gets whether a layer is on as the underlay shows it now.</summary>
        public bool IsOn(string name)
        {
            foreach (PdfLayer layer in _layers)
            {
                if (layer.Name == name)
                {
                    return CadPdfLayers.IsOn(layer, Overrides);
                }
            }

            return true;
        }
    }
}
