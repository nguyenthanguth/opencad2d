using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>What came of loading linetypes: the edit, and the names loaded, already there and refused, each with why.</summary>
    public sealed class CadLinetypeLoad
    {
        internal CadLinetypeLoad(
            CadEditResult result,
            IReadOnlyList<string> loaded,
            IReadOnlyList<string> present,
            IReadOnlyList<string> refused
        )
        {
            Result = result;
            Loaded = loaded;
            Present = present;
            Refused = refused;
        }

        /// <summary>Gets the edit: one undo step, or none where nothing was loaded.</summary>
        public CadEditResult Result { get; }

        /// <summary>Gets the names loaded, in the order asked.</summary>
        public IReadOnlyList<string> Loaded { get; }

        /// <summary>Gets the names the drawing had already, passed over.</summary>
        public IReadOnlyList<string> Present { get; }

        /// <summary>Gets a line for each linetype refused, saying why: a text style the drawing has not, a shape not found.</summary>
        public IReadOnlyList<string> Refused { get; }
    }

    /// <summary>
    /// The linetypes of a document loaded, tested and drawn, as LINETYPE and its dialogs need them. A linetype of a file on disk
    /// is loaded by the library's own loader (<see cref="DxfDatabase.LoadLineTypeFile"/>), which reads it as AutoCAD does, text
    /// and shapes alike; one of the presenter's own set is written from its definition (<see cref="Add"/>).
    /// </summary>
    public static class CadLinetypes
    {
        /// <summary>
        /// Whether the drawing's own objects, current setting and layers can be given a linetype by its name: the drawing
        /// holds it and no external reference brought it. AutoCAD 2021 gives <c>xr|DASHED</c> to none of them
        /// (<c>Invalid linetype name.</c>, entmod nil) and refuses a DXF whose current linetype it is; one of the drawing's
        /// own with a | (<c>x|zl</c>) it gives, by entmod as by SETVAR CELTYPE.
        /// </summary>
        internal static bool CanBeGiven(DxfDatabase database, string name) =>
            database.LinetypeTable.Has(name) && !database.LinetypeTable[name].IsDependent;

        /// <summary>
        /// Loads linetypes into a document as one undo step, named as given: each of a file on disk through the library's
        /// loader, each of <see cref="CadLinetypeFile.BuiltInName"/> from its definition; one the drawing has already passed
        /// over, one the drawing cannot take (its text style or shape missing) refused alone, the others loaded. DASHED of
        /// the presenter's own set loaded into a new drawing is an LTYPE of a dash 12.7 and a gap 6.35, 19.05 long. A linetype of
        /// <see cref="CadLinetypeFile.BuiltIn"/> itself is written from its definition whatever the path, so that the Load
        /// dialog's list, the presenter's own set followed by a file's, loads in one step.
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="linetypes">The linetypes, as read from the file.</param>
        /// <param name="path">The file they were read from: a full path, or <see cref="CadLinetypeFile.BuiltInName"/>.</param>
        /// <param name="stepName">The name of the undo step, as LINETYPE.</param>
        /// <returns>What came of it.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document, the linetypes or the path is null.</exception>
        public static CadLinetypeLoad Load(
            CadDocument document,
            IEnumerable<CadLinetypeDefinition> linetypes,
            string path,
            string stepName = "LINETYPE"
        ) => LoadCore(document, linetypes, path, null, stepName, out _);

        /// <summary>
        /// Loads new linetypes and reloads already-loaded ones whose names are in <paramref name="reloadNames"/>, in
        /// one undo step, updating reloaded records in place so handles and entity references remain intact.
        /// </summary>
        internal static CadLinetypeLoad LoadOrReload(
            CadDocument document,
            IEnumerable<CadLinetypeDefinition> linetypes,
            string path,
            ISet<string> reloadNames,
            string stepName,
            out IReadOnlyList<string> reloaded
        ) => LoadCore(document, linetypes, path, reloadNames, stepName, out reloaded);

        private static CadLinetypeLoad LoadCore(
            CadDocument document,
            IEnumerable<CadLinetypeDefinition> linetypes,
            string path,
            ISet<string> reloadNames,
            string stepName,
            out IReadOnlyList<string> reloadedOut
        )
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            if (linetypes == null)
            {
                throw new ArgumentNullException(nameof(linetypes));
            }

            if (path == null)
            {
                throw new ArgumentNullException(nameof(path));
            }

            bool own = CadLinetypeFile.IsBuiltInName(path);
            var wanted = new List<CadLinetypeDefinition>();
            var toReload = new List<CadLinetypeDefinition>();
            var present = new List<string>();
            var refused = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadLinetypeDefinition linetype in linetypes)
            {
                if (linetype == null || !seen.Add(linetype.Name))
                {
                    continue;
                }

                if (document.Database.LinetypeTable.Has(linetype.Name))
                {
                    if (reloadNames != null && reloadNames.Contains(linetype.Name) && !IsKept(linetype.Name))
                    {
                        if (linetype.Fault != null)
                        {
                            refused.Add(linetype.Fault);
                        }
                        else
                        {
                            toReload.Add(linetype);
                        }
                    }
                    else
                    {
                        present.Add(linetype.Name);
                    }
                }
                else if (IsKept(linetype.Name))
                {
                    refused.Add(CadTexts.Format("cmd.linetypes.the-linetype-is-reserved-by-autocad", linetype.Name));
                }
                else if (linetype.Fault != null)
                {
                    refused.Add(linetype.Fault);
                }
                else
                {
                    wanted.Add(linetype);
                }
            }

            var loaded = new List<string>();
            var reloaded = new List<string>();
            reloadedOut = reloaded;

            if (wanted.Count == 0 && toReload.Count == 0)
            {
                return new CadLinetypeLoad(CadEditResult.Done(Array.Empty<CadEditRecord>()), loaded, present, refused);
            }

            // Group the edit so EndGroup skips committing when every linetype is refused, while ApplyEdit still catches
            // any file-read or database exception and returns a failed CadEditResult instead of throwing.
            string step = stepName ?? "LINETYPE";
            CadEditResult result;
            document.BeginGroup(step);

            try
            {
                result = document.ApplyEdit(step, null, s =>
                {
                    foreach (CadLinetypeDefinition linetype in wanted)
                    {
                        try
                        {
                            if (own || CadLinetypeFile.IsShipped(linetype))
                            {
                                Add(s.Database, linetype);
                            }
                            else
                            {
                                s.Database.LoadLineTypeFile(linetype.Name, path);
                            }

                            loaded.Add(linetype.Name);
                            s.Record(
                                new CadEditRecord(
                                    CadEditRecordKind.TableChanged,
                                    null,
                                    "Load linetype", // not translated: the name of an edit, read by programs
                                    null,
                                    linetype.Name
                                )
                                {
                                    // Nothing is drawn again unless an entity named the linetype before it was there, and was drawn
                                    // continuous.
                                    ForgetsNames = !s.Document.LinetypeRead(linetype.Name),
                                }
                            );
                        }
                        catch (ArgumentException e)
                        {
                            // The library adds nothing of a linetype it refuses, a style of shapes included.
                            refused.Add(e.Message);
                        }
                    }

                    foreach (CadLinetypeDefinition linetype in toReload)
                    {
                        try
                        {
                            DxfLinetypeTableRecord existing = s.Database.LinetypeTable[linetype.Name];
                            PopulateRecord(s.Database, existing, linetype);
                            reloaded.Add(existing.Name);

                            // A value before: a record with none reads as one added, which nothing drawn before reads.
                            s.Record(
                                new CadEditRecord(
                                    CadEditRecordKind.TableChanged,
                                    null,
                                    "Reload linetype", // not translated: the name of an edit, read by programs
                                    existing.Name,
                                    existing.Name
                                )
                                {
                                    ForgetsNames = !s.Document.LinetypeRead(existing.Name),
                                }
                            );
                        }
                        catch (ArgumentException e)
                        {
                            refused.Add(e.Message);
                        }
                    }
                });
            }
            finally
            {
                document.EndGroup();
            }

            if (!result.Succeeded)
            {
                loaded.Clear();
                reloaded.Clear();
            }

            return new CadLinetypeLoad(result, loaded, present, refused);
        }

        /// <summary>
        /// Writes a linetype of the presenter's own as an LTYPE record of a drawing, as AutoCAD writes one: its name, its
        /// description, 72 the alignment A, the count of its elements and its length, then each element's 49 and 74, and for a
        /// text its 75 of nought, the handle of its text style (340), its scale, rotation and offset (46, 50, 44, 45) and the
        /// text (9). GAS_LINE's gap of 5.08 carrying GAS in STANDARD is <c>49 -5.08, 74 2, 75 0, 340</c> Standard's handle
        /// <c>, 46 2.54, 50 0, 44 -2.54, 45 -1.27, 9 GAS</c>. One of <see cref="CadLinetypeFile.BuiltIn"/> itself named like one of
        /// AutoCAD's (CENTER, HIDDEN, DASHED and the rest) is written in the drawing's units, as AutoCAD takes acad.lin or
        /// acadiso.lin by MEASUREMENT: CENTER in a metric drawing is <c>31.75, -6.35, 6.35, -6.35</c> and in one whose
        /// MEASUREMENT is 0 it is <c>1.25, -0.25, 0.25, -0.25</c>; any other definition is written as it is.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="linetype">The linetype.</param>
        /// <returns>The record added.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the linetype is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the linetype could not be read, its name is reserved by AutoCAD
        /// (<c>ByLayer</c>, <c>ByBlock</c> or <c>Continuous</c>), the drawing has one of its name, a text names a style the
        /// drawing has not, or an element carries a shape, which is loaded from its file alone.</exception>
        public static DxfLinetypeTableRecord Add(DxfDatabase database, CadLinetypeDefinition linetype)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (linetype == null)
            {
                throw new ArgumentNullException(nameof(linetype));
            }

            if (linetype.Fault != null)
            {
                throw new ArgumentException(linetype.Fault, nameof(linetype));
            }

            linetype = CadLinetypeFile.InUnitsOf(linetype, database);

            if (IsKept(linetype.Name))
            {
                throw new ArgumentException(
                    "The linetype " + linetype.Name + " is reserved by AutoCAD.",
                    nameof(linetype)
                );
            }

            if (database.LinetypeTable.Has(linetype.Name))
            {
                throw new ArgumentException(
                    "The drawing has a linetype named " + linetype.Name + " already.",
                    nameof(linetype)
                );
            }

            var record = new DxfLinetypeTableRecord { Name = linetype.Name };
            PopulateRecord(database, record, linetype);
            database.LinetypeTable.Add(record);
            return record;
        }

        /// <summary>Validates <paramref name="linetype"/> and writes its description and dashes onto <paramref name="record"/>.</summary>
        private static void PopulateRecord(
            DxfDatabase database,
            DxfLinetypeTableRecord record,
            CadLinetypeDefinition linetype
        )
        {
            if (linetype.Fault != null)
            {
                throw new ArgumentException(linetype.Fault, nameof(linetype));
            }

            linetype = CadLinetypeFile.InUnitsOf(linetype, database);
            var styles = new DxfTextStyleTableRecord[linetype.Elements.Count];

            for (int i = 0; i < linetype.Elements.Count; i++)
            {
                CadLinetypeElement element = linetype.Elements[i];

                if (element.Kind == CadLinetypeElementKind.Shape)
                {
                    throw new ArgumentException(
                        "The linetype "
                            + linetype.Name
                            + " draws the shape "
                            + element.Value
                            + ", which is loaded from its .lin file beside "
                            + element.Style
                            + ".",
                        nameof(linetype)
                    );
                }

                if (element.Kind != CadLinetypeElementKind.Text)
                {
                    continue;
                }

                DxfTextStyleTableRecord style = database.TextStyleTable.FirstOrDefault(t =>
                    !t.IsShapeFile && string.Equals(t.Name, element.Style, StringComparison.OrdinalIgnoreCase)
                );

                if (style == null)
                {
                    throw new ArgumentException(
                        "The linetype "
                            + linetype.Name
                            + " writes its text in the text style "
                            + element.Style
                            + ", which the drawing has not.",
                        nameof(linetype)
                    );
                }

                styles[i] = style;
            }

            if (record.Item != null && record.NumDashes != linetype.Elements.Count)
            {
                ReplaceResidentDashes(database, record, linetype, styles);
                record.AsciiDescription = linetype.Description;
                record.PatternLength = linetype.PatternLength;
                return;
            }

            WriteRecordDashes(record, linetype, styles);
        }

        /// <summary>Writes description, dash count (when unbound), all dash lengths and text/shape groups onto <paramref name="record"/> via GeometryHelper's linetype API.</summary>
        private static void WriteRecordDashes(
            DxfLinetypeTableRecord record,
            CadLinetypeDefinition linetype,
            DxfTextStyleTableRecord[] styles
        )
        {
            record.AsciiDescription = linetype.Description;

            if (record.Item == null)
            {
                record.NumDashes = linetype.Elements.Count;
            }

            for (int i = 0; i < linetype.Elements.Count; i++)
            {
                CadLinetypeElement element = linetype.Elements[i];
                record.SetDashLengthAt(i, element.Length);

                if (element.Kind != CadLinetypeElementKind.Text)
                {
                    if (record.Item != null)
                    {
                        if (record.TextAt(i).Length > 0)
                        {
                            record.SetTextAt(i, string.Empty);
                        }

                        if (record.ShapeNumberAt(i) != 0)
                        {
                            record.SetShapeNumberAt(i, 0);
                        }
                    }

                    continue;
                }

                if (record.Item != null && record.ShapeNumberAt(i) != 0)
                {
                    record.SetShapeNumberAt(i, 0);
                }

                record.SetTextAt(i, element.Value);
                record.SetShapeStyleAt(i, styles[i]);
                record.SetShapeScaleAt(i, element.Scale);
                record.SetShapeRotationAt(i, element.Rotation * Math.PI / 180.0);
                record.SetShapeOffsetAt(i, new GeoVector2(element.X, element.Y));
                record.SetShapeIsUcsOrientedAt(i, element.RotationKind == CadLinetypeRotation.Absolute);
                record.SetShapeIsUprightAt(i, element.RotationKind == CadLinetypeRotation.Upright);
            }

            record.PatternLength = linetype.PatternLength;
        }

        private static readonly IReadOnlyList<int> LinetypeGroupOrder = Array.AsReadOnly(
            new[] { 100, 100, 2, 70, 3, 72, 73, 40, 49, 74, 75, 340, 46, 50, 44, 45, 9 }
        );

        private static readonly int[] LinetypeDashCodes = { 73, 49, 74, 75, 340, 46, 50, 44, 45, 9 };

        /// <summary>
        /// Replaces the dash definition of an already-resident LTYPE record when reloading changes the element count,
        /// keeping the record's handle intact while letting GeometryHelper's own linetype API serialize every LTYPE group
        /// via a temporary record that is erased immediately afterwards.
        /// </summary>
        private static void ReplaceResidentDashes(
            DxfDatabase database,
            DxfLinetypeTableRecord record,
            CadLinetypeDefinition linetype,
            DxfTextStyleTableRecord[] styles
        )
        {
            string tempName;

            do
            {
                tempName = "__reload_" + Guid.NewGuid().ToString("N");
            } while (database.LinetypeTable.Has(tempName));

            var fresh = new DxfLinetypeTableRecord { Name = tempName };
            WriteRecordDashes(fresh, linetype, styles);
            database.LinetypeTable.Add(fresh);

            try
            {
                var groups = new List<KeyValuePair<int, string>>();

                foreach (DxfTypedValue group in fresh.Item.File.OwnGroupsOf(fresh.Item, 0))
                {
                    if (Array.IndexOf(LinetypeDashCodes, (int)group.TypeCode) >= 0)
                    {
                        groups.Add(new KeyValuePair<int, string>(group.TypeCode, group.Value));
                    }
                }

                record.Item.File.ReplaceOwn(record.Item, 0, LinetypeDashCodes, groups, LinetypeGroupOrder, false);
            }
            finally
            {
                fresh.Erase();
            }
        }

        /// <summary>
        /// Gets whether something of the drawing draws with a linetype, so that it may not be deleted: ByLayer, ByBlock and
        /// Continuous always, as AutoCAD keeps them, and any other an entity, a layer, a style or the header names, as the
        /// library's purge finds it.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The linetype's name.</param>
        /// <returns>True where it is kept; false for one nothing uses, or one the drawing has not.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing or the name is null.</exception>
        public static bool IsInUse(DxfDatabase database, string name)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            if (name == null)
            {
                throw new ArgumentNullException(nameof(name));
            }

            if (IsKept(name))
            {
                return true;
            }

            DxfLinetypeTableRecord record = database.LinetypeTable.FirstOrDefault(l =>
                string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
            );
            return record != null && database.Purge(new DxfDBObject[] { record }).Count == 0;
        }

        /// <summary>Gets whether a linetype is one AutoCAD keeps in every drawing: ByLayer, ByBlock or Continuous.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True for one of the three.</returns>
        public static bool IsKept(string name) =>
            string.Equals(name, "ByLayer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "ByBlock", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Continuous", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Renames a linetype with everything drawn with it, as -RENAME LType does: the entities, the layers, the styles of
        /// multilines and the current linetype name it. Refused for ByLayer, ByBlock and Continuous, which AutoCAD keeps, and for
        /// a linetype of an external reference, <c>Cannot rename linetype "X".</c>; for a name AutoCAD does not take,
        /// <c>Invalid linetype name.</c>; and for the name of another linetype, letters of either case the same,
        /// <c>Linetype "X" already exists.</c>
        /// </summary>
        /// <param name="document">The document.</param>
        /// <param name="name">The linetype's name, letters of either case the same.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>What came of it; the name it has already is done with nothing written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the document is null.</exception>
        public static CadEditResult Rename(CadDocument document, string name, string newName)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            string typed = (name ?? string.Empty).Trim();
            DxfLinetypeTableRecord record = document.Database.LinetypeTable.FirstOrDefault(l =>
                string.Equals(l.Name, typed, StringComparison.OrdinalIgnoreCase)
            );

            if (record == null)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.linetypes.cannot-find-linetype", typed));
            }

            string was = record.Name;

            if (IsKept(was) || record.IsDependent)
            {
                return CadEditResult.Refuse(CadTexts.Format("error.linetypes.cannot-rename-linetype", was));
            }

            string wanted = (newName ?? string.Empty).Trim();

            if (!CadLayerEditor.IsLayerName(wanted))
            {
                return CadEditResult.Refuse(CadTexts.Get("cmd.common.invalid-linetype-name"));
            }

            if (IsKept(wanted))
            {
                return CadEditResult.Refuse(CadTexts.Format("error.linetypes.cannot-rename-linetype-to", wanted));
            }

            if (string.Equals(wanted, was, StringComparison.Ordinal))
            {
                return CadEditResult.Done(Array.Empty<CadEditRecord>());
            }

            if (
                !string.Equals(wanted, was, StringComparison.OrdinalIgnoreCase)
                && document.Database.LinetypeTable.Has(wanted)
            )
            {
                return CadEditResult.Refuse(
                    CadTexts.Format(
                        "error.linetypes.linetype-already-exists",
                        document.Database.LinetypeTable[wanted].Name
                    )
                );
            }

            return document.ApplyEdit(
                "RENAME",
                new[]
                {
                    // The entities and layers that name the linetype follow the new name (the library renames it where it is
                    // named), so that they are drawn as they were, unless one was drawn as if the drawing had no linetype of it.
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename linetype", was, wanted) // not translated: the name of an edit, read by programs
                    {
                        ForgetsNames = !document.LinetypeRead(wanted),
                    },
                },
                s => s.Database.LinetypeTable[was].Name = wanted
            );
        }

        /// <summary>Gets the lengths of a linetype of the drawing, as its LTYPE holds them; none for Continuous or one the drawing has not.</summary>
        /// <param name="database">The drawing.</param>
        /// <param name="name">The linetype's name.</param>
        /// <returns>The lengths: above nought a dash, below a gap, nought a dot.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<double> DashesOf(DxfDatabase database, string name)
        {
            if (database == null)
            {
                throw new ArgumentNullException(nameof(database));
            }

            DxfLinetypeTableRecord record =
                name == null
                    ? null
                    : database.LinetypeTable.FirstOrDefault(l =>
                        string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
                    );

            if (record == null)
            {
                return Array.Empty<double>();
            }

            var dashes = new double[record.NumDashes];

            for (int i = 0; i < dashes.Length; i++)
            {
                dashes[i] = record.DashLengthAt(i);
            }

            return dashes;
        }

        /// <summary>Gets the names of the drawing's linetypes, ByLayer and ByBlock left out, in the order of their names: Continuous, DASHED, HIDDEN.</summary>
        /// <param name="database">The drawing.</param>
        /// <returns>The names.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static IReadOnlyList<string> Names(DxfDatabase database) =>
            (database ?? throw new ArgumentNullException(nameof(database)))
                .LinetypeTable.Select(l => l.Name)
                .Where(n =>
                    !string.Equals(n, "ByLayer", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(n, "ByBlock", StringComparison.OrdinalIgnoreCase)
                )
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
    }
}
