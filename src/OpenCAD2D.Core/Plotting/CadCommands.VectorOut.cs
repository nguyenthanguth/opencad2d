using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Export;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The writers of EXPORT that draw vectors, and the commands that stand for them. WMFOUT writes the objects selected as
    /// a Windows Metafile, PSOUT writes an area of the drawing as Encapsulated PostScript, as AutoCAD 2021's prompts and
    /// messages (read from its resource strings) ask it; STLOUT writes 3D solids and watertight meshes as triangles; SVGOUT writes the
    /// objects as an SVG, a command of the presenter's own. Each is also a type of EXPORT's Export Data dialog (Metafile,
    /// Encapsulated PS, Lithography). The files are written here, with no window: the picture is the display list of the space
    /// worked in (<see cref="CadVectorPicture"/>).
    /// </summary>
    internal static partial class CadCommands
    {
        /// <summary>The key of PSOUT's last answer to "What to plot" in <see cref="CadCommandSession.Remembered"/>: 0 Display, 1 Extents, 2 Limits, 3 View, 4 Window.</summary>
        private const string PostScriptAreaKey = "psout.area";

        /// <summary>The key of PSOUT's last size units: 0 inches, 1 millimetres.</summary>
        private const string PostScriptUnitsKey = "psout.units";

        /// <summary>PSOUT's standard values for output size, as AutoCAD 2021's console lists them (probed), in inches: the label, the width and the height; USER, the size Fit makes for an output of no size, last.</summary>
        private static readonly KeyValuePair<string, double[]>[] PostScriptSizes =
        {
            new KeyValuePair<string, double[]>("A", new[] { 8.0, 10.5 }),
            new KeyValuePair<string, double[]>("B", new[] { 10.0, 16.0 }),
            new KeyValuePair<string, double[]>("C", new[] { 16.0, 21.0 }),
            new KeyValuePair<string, double[]>("D", new[] { 21.0, 33.0 }),
            new KeyValuePair<string, double[]>("E", new[] { 33.0, 43.0 }),
            new KeyValuePair<string, double[]>("F", new[] { 28.0, 40.0 }),
            new KeyValuePair<string, double[]>("G", new[] { 11.0, 90.0 }),
            new KeyValuePair<string, double[]>("H", new[] { 28.0, 143.0 }),
            new KeyValuePair<string, double[]>("J", new[] { 34.0, 176.0 }),
            new KeyValuePair<string, double[]>("K", new[] { 40.0, 143.0 }),
            new KeyValuePair<string, double[]>("A4", new[] { 7.8, 11.2 }),
            new KeyValuePair<string, double[]>("A3", new[] { 10.7, 15.6 }),
            new KeyValuePair<string, double[]>("A2", new[] { 15.6, 22.4 }),
            new KeyValuePair<string, double[]>("A1", new[] { 22.4, 32.2 }),
            new KeyValuePair<string, double[]>("A0", new[] { 32.2, 45.9 }),
            new KeyValuePair<string, double[]>("USER", new[] { 7.5, 10.5 }),
        };

        internal static void AddVectorOutTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("WMFOUT", WmfOut));
            registry.Add(new CadCommand("PSOUT", PostScriptOut));
            registry.Add(new CadCommand("STLOUT", StlOut, true));
            registry.Add(new CadCommand("SVGOUT", SvgOut));
        }

        /// <summary>A file a prompt asked for.</summary>
        private sealed class OutFile
        {
            /// <summary>The file with its folder and its extension; null where the dialog was cancelled or the answer was no file.</summary>
            public string Path { get; set; }
        }

        /// <summary>
        /// The file of a writer: the window's Save dialog of the one type, or with no window or FILEDIA 0 "Enter ... file name
        /// &lt;file&gt;:", the folder of the drawing the home of a name with none, and the type's extension added to a name
        /// that has another.
        /// </summary>
        private static IEnumerable<CadPrompt> AskOutFile(
            CadCommandContext c,
            string request,
            string title,
            string type,
            string question,
            OutFile result
        )
        {
            string extension = CadExportJob.ExtensionsOf(type)[0];
            string offered = ImageFileName(c.Document, extension);
            string file;
            var job = new CadExportJob(title, new[] { type }, type, offered);

            if (c.Session.FileDialogs && c.Session.Request(request, c.Document, job))
            {
                result.Path = job.FileName;

                if (result.Path == null)
                {
                    yield break;
                }

                file = job.FileName;
            }
            else
            {
                while (true)
                {
                    yield return CadPrompt.ForString(question, offered);
                    file =
                        c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0
                            ? c.Input.Text.Trim().Trim('"')
                            : offered;

                    if (IsValidOutFilePath(file))
                    {
                        break;
                    }

                    c.Write(CadTexts.Get("cmd.common.invalid-file-name"));
                }

                if (!Path.IsPathRooted(file))
                {
                    file = Path.Combine(Path.GetDirectoryName(offered) ?? string.Empty, file);
                }
            }

            string ext;

            try
            {
                ext = Path.GetExtension(file);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                ext = string.Empty;
            }

            if (!CadExportJob.ExtensionsOf(type).Contains(ext, StringComparer.OrdinalIgnoreCase))
            {
                file += extension;
            }

            result.Path = file;
        }

        // The meter of a vector file being made, which Esc stops: the command then ends with *Cancel* and writes nothing.
        private static CadProgressMeter Writing(CadCommandContext c, string file) =>
            c
                .Session.Progress.Start(CadTexts.Format("cmd.vector-out.writing", Path.GetFileName(file)), null, true)
                .MakeCurrent();

        /// <summary>Writes bytes to a file, or says "Can't open file." where it cannot be written; true where it was written.</summary>
        private static bool WriteOutFile(CadCommandContext c, string file, byte[] bytes)
        {
            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                c.Write(dryRun);
                return false;
            }

            CadProgressMeter.Current?.ThrowIfCancelled();

            try
            {
                CadSettingsFile.ReplacingBytes(file, bytes);
                return true;
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                c.Write(CadTexts.Get("cmd.vector-out.cant-open-file"));
                return false;
            }
        }

        /// <summary>Checks whether a typed output file path has valid path and file-name characters on Windows.</summary>
        private static bool IsValidOutFilePath(string path)
        {
            if (
                string.IsNullOrWhiteSpace(path)
                || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0
                || CadPaths.HasReservedDeviceName(path)
            )
            {
                return false;
            }

            try
            {
                string name = Path.GetFileName(path);

                if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    return false;
                }

                // Reject stray colons outside a drive prefix (e.g. C:\a:b.wmf) and wildcards anywhere in directory segments.
                string dir = Path.GetDirectoryName(path) ?? string.Empty;
                int colon = dir.IndexOf(':');

                if (colon >= 0 && (colon != 1 || dir.IndexOf(':', 2) >= 0))
                {
                    return false;
                }

                if (dir.IndexOfAny(new[] { '*', '?' }) >= 0)
                {
                    return false;
                }

                _ = Path.GetExtension(path);
                return true;
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return false;
            }
        }

        // WMFOUT

        /// <summary>
        /// WMFOUT: the window's Create WMF File dialog or, with no window or FILEDIA 0, "Enter file name &lt;file&gt;:", then
        /// "Select objects:" and the objects selected written as a placeable Windows Metafile (<see cref="CadWmfWriter"/>):
        /// the box of the objects fitted to 20 000 units along its longer side, lines of their colours, line weights and
        /// dashes, fills, and the words of text. Nothing selected writes nothing; nothing is printed, and the drawing is not
        /// changed, so its undo step holds no edit.
        /// </summary>
        private static IEnumerable<CadPrompt> WmfOut(CadCommandContext c)
        {
            var file = new OutFile();

            foreach (
                CadPrompt prompt in AskOutFile(
                    c,
                    "WMFOUT",
                    CadTexts.Get("cmd.vector-out.create-wmf-file"),
                    CadExportJob.Metafile,
                    CadTexts.Get("cmd.common.enter-file-name"),
                    file
                )
            )
            {
                yield return prompt;
            }

            if (file.Path == null)
            {
                yield break;
            }

            foreach (CadPrompt prompt in WriteMetafile(c, file.Path))
            {
                yield return prompt;
            }
        }

        /// <summary>"Select objects:", then the metafile of the objects written to a file already named; nothing selected writes nothing.</summary>
        private static IEnumerable<CadPrompt> WriteMetafile(CadCommandContext c, string file)
        {
            yield return CadPrompt.ForSelection();

            if (c.Input.Handles == null || c.Input.Handles.Count == 0)
            {
                yield break;
            }

            using (Writing(c, file))
            {
                CadVectorPicture picture = CadVectorPicture.Of(c.Document, c.Space, c.Input.Handles, DisplayBox.Empty);

                if (picture.IsEmpty)
                {
                    c.Write(CadTexts.Get("cmd.vector-out.nothing-to-export-the-objects-selected"));
                    yield break;
                }

                WriteOutFile(c, file, CadWmfWriter.Write(picture));
            }
        }

        // SVGOUT

        /// <summary>
        /// SVGOUT, the presenter's own: the window's Create SVG File dialog or "Enter file name &lt;file&gt;:", then "Select
        /// objects or &lt;all objects and viewports&gt;:" and the objects, or all of the space, written as an SVG
        /// (<see cref="CadSvgWriter"/>).
        /// </summary>
        private static IEnumerable<CadPrompt> SvgOut(CadCommandContext c)
        {
            var file = new OutFile();

            foreach (
                CadPrompt prompt in AskOutFile(
                    c,
                    "SVGOUT",
                    CadTexts.Get("cmd.vector-out.create-svg-file"),
                    CadExportJob.Svg,
                    CadTexts.Get("cmd.common.enter-file-name"),
                    file
                )
            )
            {
                yield return prompt;
            }

            if (file.Path == null)
            {
                yield break;
            }

            yield return CadPrompt.ForSelection(
                CadTexts.Prompt("cmd.vector-out.select-objects-or", null, "<all objects and viewports>")
            );
            using (Writing(c, file.Path))
            {
                CadVectorPicture picture = CadVectorPicture.Of(c.Document, c.Space, c.Input.Handles, DisplayBox.Empty);

                if (picture.IsEmpty)
                {
                    c.Write(CadTexts.Get("cmd.vector-out.nothing-to-export-no-objects-to"));
                    yield break;
                }

                WriteOutFile(c, file.Path, CadSvgWriter.Write(picture));
            }
        }

        // STLOUT

        private static IEnumerable<CadPrompt> StlOut(CadCommandContext c) => StlOut(c, null);

        /// <summary>
        /// STLOUT, as AutoCAD 2021's console asks it (probed): "Select solids or watertight meshes:", asked again while no
        /// 3DSOLID and no watertight MESH is taken, anything else being "1 was filtered out"; then "Create a binary STL file?
        /// [Yes/No] &lt;Y&gt;:" and the file, which <paramref name="file"/> gives where EXPORT has asked it already. A MESH is
        /// written as its faces, turned outwards, as AutoCAD 2021 writes one at SMOOTHMESHCONVERT 2 and 3: a cube of side 10
        /// gives 12 triangles and a volume of 1000. A smoothed one is not written yet.
        /// </summary>
        private static IEnumerable<CadPrompt> StlOut(CadCommandContext c, string file)
        {
            var solids = new List<DxfUnknownEntity>();
            var meshes = new Dictionary<DxfUnknownEntity, List<GeoTriangle3>>();

            while (solids.Count == 0)
            {
                foreach (
                    CadPrompt prompt in c.SelectFirst(
                        CadPrompt.ForSelection(CadTexts.Get("cmd.vector-out.select-solids-or-watertight-meshes"))
                    )
                )
                {
                    yield return prompt;
                }

                IReadOnlyList<string> chosen = c.Input.Handles ?? Array.Empty<string>();
                int smoothed = 0;

                foreach (string handle in chosen)
                {
                    if (c.Document.FindEntity(handle) is DxfUnknownEntity solid)
                    {
                        if (solid.DxfName == "3DSOLID")
                        {
                            solids.Add(solid);
                        }
                        else if (solid.DxfName == "MESH")
                        {
                            if (SmoothnessOf(solid) > 0)
                            {
                                smoothed++;
                            }
                            else if (WatertightTriangles(solid, c.Session.Tolerance) is List<GeoTriangle3> closed)
                            {
                                solids.Add(solid);
                                meshes[solid] = closed;
                            }
                        }
                    }
                }

                int removed = chosen.Count - solids.Count;

                if (removed > 0)
                {
                    c.Write(CadTexts.Plural("cmd.common.filtered-out", removed));
                }

                if (smoothed > 0)
                {
                    c.Write(CadTexts.Get("cmd.vector-out.a-smoothed-mesh-is-not-written"));
                }
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.vector-out.create-a-binary-stl-file"),
                new[] { "Yes", "No" },
                "Y"
            );
            bool binary = !c.Input.Is("No");

            if (file == null)
            {
                var asked = new OutFile();

                foreach (
                    CadPrompt prompt in AskOutFile(
                        c,
                        "STLOUT",
                        CadTexts.Get("cmd.vector-out.stl-file"),
                        CadExportJob.Lithography,
                        CadTexts.Get("cmd.vector-out.enter-stl-file-name"),
                        asked
                    )
                )
                {
                    yield return prompt;
                }

                if (asked.Path == null)
                {
                    yield break;
                }

                file = asked.Path;
            }

            WriteStl(c, solids, meshes, file, binary);
        }

        // The level of smoothing of a MESH, group 91 of its own data.
        private static int SmoothnessOf(DxfUnknownEntity mesh)
        {
            bool own = false;

            foreach (DxfTypedValue group in mesh.Item.Groups)
            {
                if (group.TypeCode == 100)
                {
                    own = group.Value.Trim() == "AcDbSubDMesh";
                }
                else if (own && group.TypeCode == 91)
                {
                    return int.TryParse(group.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int level)
                        ? level
                        : 0;
                }
            }

            return 0;
        }

        // The triangles of a MESH's faces, which the library turns outwards, where every edge is shared by two faces; null for
        // an open one and one that is not read.
        private static List<GeoTriangle3> WatertightTriangles(DxfUnknownEntity mesh, Tolerance tolerance)
        {
            IReadOnlyList<DxfEntity> faces;

            try
            {
                faces = mesh.Explode();
            }
            catch (Exception e) when (e is NotSupportedException || e is InvalidOperationException)
            {
                GeometryHelperLog.Debug("STLOUT: the MESH " + mesh.Handle + " is not read: " + e.Message);
                return null;
            }

            var triangles = new List<GeoTriangle3>();

            // The faces take their corners from one list of vertices, so a shared edge has the very same points.
            var uses = new Dictionary<(double, double, double, double, double, double), int>();

            foreach (DxfFace face in faces.OfType<DxfFace>())
            {
                var corners = new List<GeoPoint3>(4);

                for (short i = 0; i < 4; i++)
                {
                    GeoPoint3 at = face.GetVertexAt(i);

                    if (corners.Count == 0 || !corners[corners.Count - 1].IsEqualTo(at, tolerance))
                    {
                        corners.Add(at);
                    }
                }

                if (corners.Count > 1 && corners[0].IsEqualTo(corners[corners.Count - 1], tolerance))
                {
                    corners.RemoveAt(corners.Count - 1);
                }

                if (corners.Count < 3)
                {
                    continue;
                }

                for (int i = 0; i < corners.Count; i++)
                {
                    GeoPoint3 p = corners[i];
                    GeoPoint3 q = corners[(i + 1) % corners.Count];
                    var one = (p.X, p.Y, p.Z, q.X, q.Y, q.Z);
                    var back = (q.X, q.Y, q.Z, p.X, p.Y, p.Z);
                    var key = one.CompareTo(back) <= 0 ? one : back;
                    uses[key] = uses.TryGetValue(key, out int count) ? count + 1 : 1;
                }

                for (int i = 2; i < corners.Count; i++)
                {
                    triangles.Add(new GeoTriangle3(corners[0], corners[i - 1], corners[i]));
                }
            }

            return triangles.Count > 0 && uses.Values.All(count => count == 2) ? triangles : null;
        }

        /// <summary>
        /// Writes the triangles of solids to an STL file. A chord stands off its surface by no more than the diagonal of the
        /// box round all the solids over 2 000 times FACETRES, which is what AutoCAD 2021's STLOUT cuts a cylinder by: of radius
        /// 5 and height 30 at FACETRES 0.5 it gives 28 segments, 108 triangles. Where the solids reach to nought or below along
        /// an axis, they are moved along it to 0.000001, as AutoCAD moves them. A solid that cannot be cut into triangles is
        /// named and no file written. Esc stops it in the window.
        /// </summary>
        private static void WriteStl(
            CadCommandContext c,
            IReadOnlyList<DxfUnknownEntity> solids,
            IReadOnlyDictionary<DxfUnknownEntity, List<GeoTriangle3>> meshes,
            string file,
            bool binary
        )
        {
            double facetres = c.Database.Facetres;
            Tolerance tolerance = c.Session.Tolerance;
            var triangles = new List<GeoTriangle3>();
            GeoPoint3 least = default;
            string refused = null;

            void Cut(IProgress<double> share, CancellationToken stop)
            {
                // Copies are read, on a thread of their own, so that Esc leaves a solid that takes long behind at once.
                List<DxfUnknownEntity> copies = solids.Select(s => (DxfUnknownEntity)s.Clone()).ToList();
                var box = new double[6];

                for (int k = 0; k < 6; k++)
                {
                    box[k] = k < 3 ? double.PositiveInfinity : double.NegativeInfinity;
                }

                for (int i = 0; i < copies.Count; i++)
                {
                    GeoAabb3 one = meshes.TryGetValue(solids[i], out List<GeoTriangle3> mesh)
                        ? GeoAabb3.FromPoints(mesh.SelectMany(t => new[] { t.A, t.B, t.C }))
                        : Read(copies[i], i, stop, () => copies[i].GeometricExtents);

                    if (refused != null)
                    {
                        return;
                    }

                    box[0] = Math.Min(box[0], one.Min.X);
                    box[1] = Math.Min(box[1], one.Min.Y);
                    box[2] = Math.Min(box[2], one.Min.Z);
                    box[3] = Math.Max(box[3], one.Max.X);
                    box[4] = Math.Max(box[4], one.Max.Y);
                    box[5] = Math.Max(box[5], one.Max.Z);
                }

                least = new GeoPoint3(box[0], box[1], box[2]);
                double diagonal = new GeoVector3(box[3] - box[0], box[4] - box[1], box[5] - box[2]).Length;
                double chord = Math.Max(diagonal / (2000.0 * facetres), tolerance.EqualPoint);

                for (int i = 0; i < copies.Count; i++)
                {
                    IReadOnlyList<GeoTriangle3> cut = meshes.TryGetValue(solids[i], out List<GeoTriangle3> mesh)
                        ? mesh
                        : (IReadOnlyList<GeoTriangle3>)
                            Read(copies[i], i, stop, () => copies[i].GetTriangles(chord, tolerance));

                    if (refused != null)
                    {
                        return;
                    }

                    triangles.AddRange(cut);
                    share?.Report((i + 1.0) / copies.Count);
                }
            }

            T Read<T>(DxfUnknownEntity copy, int i, CancellationToken stop, Func<T> read)
            {
                stop.ThrowIfCancellationRequested();
                Task<T> task = Task.Run(read);

                try
                {
                    task.Wait(stop);
                    return task.Result;
                }
                catch (AggregateException e)
                    when (e.InnerException is NotSupportedException || e.InnerException is InvalidOperationException)
                {
                    refused = CadTexts.Format(
                        "error.vector-out.3dsolid-cannot-be-written",
                        solids[i].Handle,
                        e.InnerException.Message
                    );
                    return default;
                }
            }

            try
            {
                Action<IProgress<double>, CancellationToken> work = Cut;

                if (!c.Session.FileDialogs || !c.Session.Request("STLOUTRUN", c.Document, work))
                {
                    Cut(null, CancellationToken.None);
                }
            }
            catch (OperationCanceledException)
            {
                c.Write("*Cancel*");
                return;
            }

            if (refused != null)
            {
                c.Write(refused);
                c.Write(CadTexts.Get("cmd.vector-out.no-stl-file-was-written"));
                return;
            }

            var writer = new StlWriter().Add(MovedToPositiveSide(triangles, least, tolerance));
            WriteOutFile(c, file, binary ? writer.ToBytes() : new UTF8Encoding(false).GetBytes(writer.ToString()));
        }

        /// <summary>
        /// The triangles moved up along each axis where the solids reach to nought or below, the least value of the solids there
        /// 0.000001. AutoCAD 2021 moves by the box of the solids, not of their triangles: the foot of a cylinder of radius 5
        /// about (500, 0) cut into 55 has its centre at (500, 5.000), its lowest corner at 0.002.
        /// </summary>
        private static IEnumerable<GeoTriangle3> MovedToPositiveSide(
            IReadOnlyList<GeoTriangle3> triangles,
            GeoPoint3 least,
            Tolerance tolerance
        )
        {
            double Shift(double value) => value > tolerance.EqualPoint ? 0.0 : 1e-6 - value;

            var shift = new GeoVector3(Shift(least.X), Shift(least.Y), Shift(least.Z));
            return triangles.Select(t => new GeoTriangle3(t.A + shift, t.B + shift, t.C + shift));
        }

        // PSOUT

        /// <summary>
        /// PSOUT: the window's Create PostScript File dialog or "Enter PostScript file name &lt;file&gt;:", then the questions
        /// of <see cref="PostScriptQuestions"/>.
        /// </summary>
        private static IEnumerable<CadPrompt> PostScriptOut(CadCommandContext c)
        {
            var file = new OutFile();

            foreach (
                CadPrompt prompt in AskOutFile(
                    c,
                    "PSOUT",
                    CadTexts.Get("cmd.vector-out.create-postscript-file"),
                    CadExportJob.PostScript,
                    CadTexts.Get("cmd.vector-out.enter-postscript-file-name"),
                    file
                )
            )
            {
                yield return prompt;
            }

            if (file.Path == null)
            {
                yield break;
            }

            foreach (CadPrompt prompt in PostScriptQuestions(c, file.Path))
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// The questions of PSOUT after its file, as AutoCAD 2021 words them: "What to plot -- Display, Extents, Limits, View, or
        /// Window &lt;D&gt;:" (View asks "Enter view name:", Window "Specify window for export" and its two corners), "Enter
        /// screen preview image type [None/EPSI/TIFF] &lt;None&gt;:" (and the preview's size for EPSI or TIFF, which the file
        /// does not hold), "Enter size units [Inches/Millimeters] &lt;Inches&gt;:", "Enter plotted Inches to drawing units (as
        /// P=D) or [Fit/? (help)] &lt;F&gt;:" (a scale as 1=48, or Fit) and "Enter the Size or Width,Height (in Inches)
        /// &lt;USER&gt;:" (a label of <see cref="PostScriptSizes"/>, A to K, A4 to A0 and USER, or two sizes; Fit lists the table
        /// before it), the answers to the area and the units kept for the next PSOUT. The area is written as Encapsulated
        /// PostScript (<see cref="CadEpsWriter"/>) and "Effective plotting area:  7.50 wide by 4.25 high" ends it. Fit scales
        /// the area to the output size, or, with USER, to AutoCAD's USER sheet, 7.5 by 10.5 inches, the output being the size
        /// the area then has; a scale and USER make the output the size of the area; a scale and a size centre the area in the
        /// size, cut by it.
        /// </summary>
        private static IEnumerable<CadPrompt> PostScriptQuestions(CadCommandContext c, string file)
        {
            CadSpace space = c.Document.CurrentSpace;
            string[] areaNames = { "Display", "Extents", "Limits", "View", "Window" };
            CadPlotSettings settings = CadPlotSettings.Read(c.Document, space);
            int area = (int)Kept(c.Session, PostScriptAreaKey, 0.0);
            area = area >= 0 && area < areaNames.Length ? area : 0;

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.vector-out.what-to-plot-display-extents-limits"),
                    areaNames[area].Substring(0, 1)
                );
                string typed = Typed(c, areaNames[area].Substring(0, 1)).Trim();
                int named =
                    typed.Length == 0
                        ? -1
                        : Array.FindIndex(areaNames, n => n.StartsWith(typed, StringComparison.OrdinalIgnoreCase));

                if (named >= 0)
                {
                    area = named;
                    break;
                }

                c.Write(CadTexts.Get("cmd.vector-out.requires-display-extents-limits-view-or"));
            }

            c.Remember(PostScriptAreaKey, area);
            settings.Area = new[]
            {
                CadPlotArea.Display,
                CadPlotArea.Extents,
                CadPlotArea.Limits,
                CadPlotArea.View,
                CadPlotArea.Window,
            }[area];

            if (area == 3)
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.vector-out.enter-view-name")).AllowingSpaces();
                string name = Typed(c, string.Empty).Trim();
                bool known = c.Document.Database.ViewTable.Any(v =>
                    v.IsPaperspaceView == !space.IsModel
                    && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)
                );

                if (!known)
                {
                    c.Write(CadTexts.Get("cmd.vector-out.invalid-view-output-canceled"));
                    yield break;
                }

                settings.ViewName = name;
            }
            else if (area == 4)
            {
                c.Write(CadTexts.Get("cmd.vector-out.specify-window-for-export"));
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-corner"));

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                // A layout's window is in paper coordinates: a corner picked through the viewport worked in is taken to the paper.
                GeoPoint2 picked = c.Input.Point;
                GeoPoint2? pickedOnCanvas = c.Input.Text == null ? picked : (GeoPoint2?)null;
                GeoPoint2 first = OnPaper(c.Document, c.Input, null, default);
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), picked);

                if (!c.Input.IsPoint)
                {
                    yield break;
                }

                GeoPoint2 second = OnPaper(c.Document, c.Input, pickedOnCanvas, first);
                var window = new DisplayBox(
                    Math.Min(first.X, second.X),
                    Math.Min(first.Y, second.Y),
                    Math.Max(first.X, second.X),
                    Math.Max(first.Y, second.Y)
                );

                if (!CadPlotPage.IsFiniteBox(window) || !(window.Width > 0.0) || !(window.Height > 0.0))
                {
                    c.Write(CadTexts.Get("cmd.vector-out.invalid-window-output-canceled"));
                    yield break;
                }

                settings.Window = window;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.vector-out.enter-screen-preview-image-type"),
                new[] { "None", "EPSI", "TIFF" },
                "None"
            );

            if (c.Input.Is("EPSI") || c.Input.Is("TIFF"))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.vector-out.enter-size-of-preview-image-128x128"),
                    new[] { "128", "256", "512" },
                    "128"
                );
                c.Write(CadTexts.Get("cmd.vector-out.the-file-holds-no-screen-preview"));
            }

            bool millimetres = Kept(c.Session, PostScriptUnitsKey, 0.0) == 1.0;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.vector-out.enter-size-units"),
                new[] { "Inches", "Millimeters" },
                millimetres ? "Millimeters" : "Inches"
            );
            millimetres = c.Input.IsNone ? millimetres : c.Input.Is("Millimeters");
            c.Remember(PostScriptUnitsKey, millimetres ? 1.0 : 0.0);
            string units = millimetres ? "Millimeters" : "Inches";
            double perUnit = millimetres ? 25.4 : 1.0;
            DisplayBox display = c.Session.View?.VisibleBox ?? DisplayBox.Empty;
            DisplayBox plotted = CadPlotPage.Compute(c.Document, space, settings, display).Area;

            if (
                plotted.IsEmpty
                || !CadPlotPage.IsFiniteBox(plotted)
                || !(plotted.Width > 0.0)
                || !(plotted.Height > 0.0)
            )
            {
                c.Write(CadTexts.Get("cmd.vector-out.nothing-to-export-the-area-to"));
                yield break;
            }

            double ratio = 0.0;

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Format(
                        "cmd.vector-out.enter-plotted-to-drawing-units",
                        // not translated: the keywords of the units
                        millimetres ? "Millimeters" : "Inches",
                        "[Fit/? (help)]"
                    ),
                    "F"
                );
                string typed = Typed(c, "F").Trim();

                if (typed.Length == 0 || "Fit".StartsWith(typed, StringComparison.OrdinalIgnoreCase))
                {
                    // Fit lists the standard sizes before the size is asked, as AutoCAD's console does.
                    WriteSizes(c, perUnit);
                    break;
                }

                if (typed == "?")
                {
                    c.Write(CadTexts.Line("cmd.vector-out.to-specify-an-explicit-scale-enter", units));
                    c.Write(CadTexts.Get("cmd.vector-out.the-output-to-be-as-large"));
                    continue;
                }

                if (TryScale(typed, out ratio))
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.vector-out.requires-two-positive-numbers-as-p"));
            }

            double outWidth = 0.0;
            double outHeight = 0.0;

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Format("cmd.vector-out.enter-the-size-or-width-height", units),
                    "USER"
                );
                string typed = Typed(c, "USER").Trim();

                if (typed.Length == 0 || string.Equals(typed, "USER", StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }

                if (typed == "?")
                {
                    WriteSizes(c, perUnit);
                    continue;
                }

                string label = typed;
                KeyValuePair<string, double[]> sheet = PostScriptSizes.FirstOrDefault(s =>
                    string.Equals(s.Key, label, StringComparison.OrdinalIgnoreCase)
                );

                if (sheet.Key != null)
                {
                    outWidth = sheet.Value[0] * perUnit;
                    outHeight = sheet.Value[1] * perUnit;
                    break;
                }

                string[] parts = typed.Split(',');

                if (
                    parts.Length == 2
                    && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double w)
                    && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double h)
                    && w > 0.0
                    && h > 0.0
                    && Guard.IsFinite(w)
                    && Guard.IsFinite(h)
                    && Guard.IsFinite(w * PostScriptPointsPerUnit(millimetres))
                    && Guard.IsFinite(h * PostScriptPointsPerUnit(millimetres))
                    && w * PostScriptPointsPerUnit(millimetres) <= 1E15
                    && h * PostScriptPointsPerUnit(millimetres) <= 1E15
                )
                {
                    outWidth = w;
                    outHeight = h;
                    break;
                }

                c.Write(CadTexts.Get("cmd.vector-out.invalid-size-label"));
            }

            // The scale in output units to a drawing unit, and the output box in output units.
            bool fit = ratio <= 0.0;
            double scale = ratio;

            if (outWidth <= 0.0)
            {
                if (fit)
                {
                    double[] user = PostScriptSizes[PostScriptSizes.Length - 1].Value;
                    scale = Math.Min(user[0] * perUnit / plotted.Width, user[1] * perUnit / plotted.Height);
                    outWidth = plotted.Width * scale;
                    outHeight = plotted.Height * scale;
                }
                else
                {
                    outWidth = plotted.Width * scale;
                    outHeight = plotted.Height * scale;
                }
            }
            else if (fit)
            {
                scale = Math.Min(outWidth / plotted.Width, outHeight / plotted.Height);
            }

            double points = PostScriptPointsPerUnit(millimetres);
            double epsScale = scale * points;
            double epsWidth = outWidth * points;
            double epsHeight = outHeight * points;
            double epsOffsetX = (epsWidth - plotted.Width * epsScale) / 2.0 - plotted.MinX * epsScale;
            double epsOffsetY = (epsHeight - plotted.Height * epsScale) / 2.0 - plotted.MinY * epsScale;

            if (
                !Guard.IsFinite(epsScale)
                || !(epsScale > 0.0)
                || !Guard.IsFinite(epsWidth)
                || !Guard.IsFinite(epsHeight)
                || epsWidth > 1E15
                || epsHeight > 1E15
                || !Guard.IsFinite(epsOffsetX)
                || !Guard.IsFinite(epsOffsetY)
            )
            {
                c.Write(CadTexts.Get("cmd.vector-out.invalid-size-label"));
                yield break;
            }

            CadVectorPicture picture;

            using (Writing(c, file))
            {
                picture = CadVectorPicture.Of(c.Document, space, null, plotted);

                if (picture.IsEmpty)
                {
                    c.Write(CadTexts.Get("cmd.vector-out.nothing-to-export-the-area-to-2"));
                    yield break;
                }

                string title = Path.GetFileNameWithoutExtension(c.Document.Title ?? "Drawing1");

                if (
                    !WriteOutFile(
                        c,
                        file,
                        CadEpsWriter.Write(
                            picture,
                            plotted,
                            scale * points,
                            outWidth * points,
                            outHeight * points,
                            title
                        )
                    )
                )
                {
                    yield break;
                }
            }

            c.Write(
                CadTexts.Format(
                    "cmd.vector-out.effective-plotting-area-wide-by-high",
                    (plotted.Width * scale).ToString("0.00", CultureInfo.InvariantCulture),
                    (plotted.Height * scale).ToString("0.00", CultureInfo.InvariantCulture)
                )
            );
        }

        /// <summary>"Standard values for output size": the table of <see cref="PostScriptSizes"/> in the units chosen, as AutoCAD's console prints it.</summary>
        private static void WriteSizes(CadCommandContext c, double perUnit)
        {
            c.Write(CadTexts.Get("cmd.vector-out.standard-values-for-output-size"));
            c.Write(CadTexts.Get("cmd.vector-out.size-width-height"));

            foreach (KeyValuePair<string, double[]> size in PostScriptSizes)
            {
                c.Write(
                    size.Key.PadRight(11)
                        + (size.Value[0] * perUnit).ToString("0.00", CultureInfo.InvariantCulture).PadLeft(5)
                        + "      "
                        + (size.Value[1] * perUnit).ToString("0.00", CultureInfo.InvariantCulture).PadLeft(5)
                );
            }
        }

        /// <summary>The points of PostScript to an output unit: 72 to an inch, 72/25.4 to a millimetre.</summary>
        private static double PostScriptPointsPerUnit(bool millimetres) =>
            millimetres ? CadPlotPage.PointsPerMillimetre : CadEpsWriter.PointsPerInch;

        /// <summary>A scale as P=D, "1=48" or "1:48", "2=1" or one number, which stands for that many output units to a drawing unit; false for anything else.</summary>
        private static bool TryScale(string typed, out double ratio)
        {
            ratio = 0.0;
            string[] parts = typed.Split(new[] { '=', ':' });

            if (
                parts.Length > 2
                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double plotted)
                || !(plotted > 0.0)
                || !Guard.IsFinite(plotted)
            )
            {
                return false;
            }

            double drawn = 1.0;

            if (
                parts.Length == 2
                && (
                    !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out drawn)
                    || !(drawn > 0.0)
                    || !Guard.IsFinite(drawn)
                )
            )
            {
                return false;
            }

            ratio = plotted / drawn;
            return ratio > 0.0 && Guard.IsFinite(ratio);
        }
    }
}
