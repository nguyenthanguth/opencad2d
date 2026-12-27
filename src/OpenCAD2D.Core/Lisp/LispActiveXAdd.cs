using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// The members of AutoCAD 2021's object model that make the rest of the drawing's objects (<c>AddSpline</c>,
    /// <c>AddHatch</c>, <c>AddLeader</c>, <c>AddMInsertBlock</c>, <c>Add3DPoly</c>, <c>Add3DFace</c>, <c>AddTable</c>,
    /// <c>AddMLine</c> and the angular, ordinate and arc length dimensions), with their parameters in the order its type
    /// library gives, and the <c>Documents</c>, <c>Preferences</c> and <c>Dictionaries</c> a routine reads. Each object is
    /// made as the command of its kind makes it, in the current layer, colour and styles.
    /// </summary>
    internal sealed partial class LispActiveX
    {
        private void RegisterAddMembers()
        {
            Func<LispVlaObject, bool> block = OfKinds(LispVlaKind.Block);
            LispAxType point = LispAxType.Point;

            Method("Add3DPoly", block, 1, new[] { LispAxType.Points3D }, (o, a) => Add3DPoly(o, (double[])a[0]));
            Method("Add3DFace", block, 4, new[] { point, point, point, point }, (o, a) =>
            {
                var face = new DxfFace(
                    ToPoint(a[0]),
                    ToPoint(a[1]),
                    ToPoint(a[2]),
                    ToPoint(a[3]),
                    true,
                    true,
                    true,
                    true
                );
                return AppendToBlock(o, db => WithDefaults(face, db));
            });
            Method("AddSpline", block, 3, new[] { LispAxType.Points3D, point, point }, (o, a) =>
                AddSpline(o, (double[])a[0], ToPoint(a[1]), ToPoint(a[2]))
            );
            Method(
                "AddMInsertBlock",
                block,
                10,
                new[]
                {
                    point,
                    LispAxType.String,
                    LispAxType.Double,
                    LispAxType.Double,
                    LispAxType.Double,
                    LispAxType.Double,
                    LispAxType.Int,
                    LispAxType.Int,
                    LispAxType.Int,
                    LispAxType.Int,
                },
                (o, a) =>
                    AddMInsertBlock(
                        o,
                        ToPoint(a[0]),
                        (string)a[1],
                        new GeoVector3(NonZeroFinite(a[2]), NonZeroFinite(a[3]), NonZeroFinite(a[4])),
                        Finite(a[5]),
                        CellCount(a[6]),
                        CellCount(a[7]),
                        (int)a[8],
                        (int)a[9]
                    )
            );
            Method(
                "AddTable",
                block,
                5,
                new[] { point, LispAxType.Int, LispAxType.Int, LispAxType.Double, LispAxType.Double },
                (o, a) => AddTable(o, ToPoint(a[0]), (int)a[1], (int)a[2], Positive(a[3]), Positive(a[4]))
            );
            Method("AddMLine", block, 1, new[] { LispAxType.Points3D }, (o, a) => AddMLine(o, (double[])a[0]));
            Method("AddLeader", block, 3, new[] { LispAxType.Points3D, LispAxType.Any, LispAxType.Int }, (o, a) =>
                AddLeader(o, (double[])a[0], a[1], (int)a[2])
            );
            Method("AddDimAngular", block, 4, new[] { point, point, point, point }, (o, a) =>
            {
                GeoPoint3 vertex = ToPoint(a[0]);
                GeoPoint3 first = Apart(vertex, ToPoint(a[1]));
                GeoPoint3 second = Apart(vertex, ToPoint(a[2]));
                GeoPoint3 arc = ToPoint(a[3]);
                return AddDimension(o, () =>
                    new DxfLineAngularDimension2(vertex, first, vertex, second, arc, string.Empty, null)
                );
            });
            Method("AddDim3PointAngular", block, 4, new[] { point, point, point, point }, (o, a) =>
            {
                GeoPoint3 vertex = ToPoint(a[0]);
                GeoPoint3 first = Apart(vertex, ToPoint(a[1]));
                GeoPoint3 second = Apart(vertex, ToPoint(a[2]));
                GeoPoint3 arc = ToPoint(a[3]);
                return AddDimension(o, () =>
                    new DxfPoint3AngularDimension(vertex, first, second, arc, string.Empty, null)
                );
            });
            Method("AddDimOrdinate", block, 3, new[] { point, point, LispAxType.Bool }, (o, a) =>
            {
                GeoPoint3 feature = ToPoint(a[0]);
                GeoPoint3 end = Apart(feature, ToPoint(a[1]));
                bool alongX = (bool)a[2];
                return AddDimension(o, () => new DxfOrdinateDimension(alongX, feature, end, string.Empty, null));
            });
            Method("AddDimArc", block, 4, new[] { point, point, point, point }, (o, a) =>
            {
                GeoPoint3 center = ToPoint(a[0]);
                GeoPoint3 first = Apart(center, ToPoint(a[1]));
                GeoPoint3 second = Apart(center, ToPoint(a[2]));
                GeoPoint3 arc = ToPoint(a[3]);
                return AddDimension(o, () => new DxfArcDimension(center, first, second, arc, string.Empty, null));
            });
            RegisterHatchMembers(block);
            RegisterDocumentCollections();
            RegisterPreferences();
        }

        /// <summary>The points of a flat list of coordinates, three for each.</summary>
        private static List<GeoPoint3> PointsOf(double[] coordinates, int least)
        {
            var points = new List<GeoPoint3>();

            for (int i = 0; i + 2 < coordinates.Length; i += 3)
            {
                points.Add(ToPoint(new[] { coordinates[i], coordinates[i + 1], coordinates[i + 2] }));
            }

            return points.Count >= least ? points : throw Automation("Invalid argument");
        }

        private static short CellCount(object value)
        {
            int count = (int)value;
            return count >= 1 && count <= short.MaxValue ? (short)count : throw Automation("Invalid argument");
        }

        private LispVlaObject Add3DPoly(LispVlaObject target, double[] coordinates)
        {
            List<GeoPoint3> points = PointsOf(coordinates, 2);
            return AppendToBlock(target, db =>
                WithDefaults(new DxfPolyline3d(DxfPoly3dType.SimplePoly, points, false), db)
            );
        }

        private LispVlaObject AddSpline(LispVlaObject target, double[] coordinates, GeoPoint3 start, GeoPoint3 end)
        {
            List<GeoPoint3> points = PointsOf(coordinates, 2);
            var data = new DxfFitData(points, 3, CadCommands.DefaultSplineFitTolerance);
            var first = new GeoVector3(start.X, start.Y, start.Z);
            var last = new GeoVector3(end.X, end.Y, end.Z);

            // A direction of nought is none given.
            if (first.Length > Tolerance.Default.EqualVector || last.Length > Tolerance.Default.EqualVector)
            {
                data.StartTangent = first;
                data.EndTangent = last;
                data.TangentsExist = true;
            }

            return AppendToBlock(target, db => WithDefaults(new DxfSpline { FitData = data }, db));
        }

        private LispVlaObject AddMInsertBlock(
            LispVlaObject target,
            GeoPoint3 position,
            string name,
            GeoVector3 scale,
            double rotation,
            short rows,
            short columns,
            double rowSpacing,
            double columnSpacing
        )
        {
            string source = InsertableBlock(target, name);
            return AppendToBlock(
                target,
                db =>
                    WithDefaults(
                        new DxfMInsertBlock(position, db.BlockTable[source], columns, rows, columnSpacing, rowSpacing),
                        db
                    ),
                (s, sp, insert) =>
                {
                    insert.ScaleFactors = scale;
                    insert.Rotation = rotation;
                    CadCommands.FillInsert(s, sp ?? s.Document.ModelSpace, insert, s.Database.BlockTable[source], null);
                }
            );
        }

        private LispVlaObject AddTable(
            LispVlaObject target,
            GeoPoint3 position,
            int rows,
            int columns,
            double rowHeight,
            double columnWidth
        )
        {
            if (rows < 1 || rows > 1000 || columns < 1 || columns > 1000)
            {
                throw Automation("Invalid argument");
            }

            Document.EnsureNamedObjectsDictionary();
            DxfTableStyle current = null;

            return AppendToBlock(
                target,
                db =>
                {
                    CadTableStyleEditor.EnsureStandard(db);
                    current = CadTableStyleEditor.Find(db, CadTableStyleEditor.Current(db))
                        ?? CadTableStyleEditor.Find(db, "Standard");
                    return WithDefaults(new DxfTable(position, rows, columns, rowHeight, columnWidth), db);
                },
                (s, sp, table) =>
                {
                    table.TableStyle = current;
                    CadTableEditor.Redraw(table, s.Document);
                }
            );
        }

        private LispVlaObject AddMLine(LispVlaObject target, double[] coordinates)
        {
            List<GeoPoint3> points = PointsOf(coordinates, 2);
            return AppendToBlock(target, db =>
            {
                CadCommands.EnsureStandardMlineStyle(db);
                DxfMlineStyle style = CadCommands.CurrentMlineStyle(db) ?? CadCommands.FindMlineStyle(db, "Standard");
                var builder = new DxfMlineBuilder(style)
                {
                    Scale = db.Cmlscale,
                    Justification = (DxfMlineJustification)db.Cmljust,
                };

                foreach (GeoPoint3 point in points)
                {
                    builder.Points.Add(point);
                }

                return WithDefaults(builder.Build(), db);
            });
        }

        private LispVlaObject AddLeader(LispVlaObject target, double[] coordinates, object annotation, int type)
        {
            List<GeoPoint3> points = PointsOf(coordinates, 2);
            object held = annotation is LispVariant variant ? variant.Value : annotation;
            DxfEntity words = held is LispVlaObject given ? EntityOf(given) : null;

            // acLineNoArrow 0, acSplineNoArrow 1, acLineWithArrow 2, acSplineWithArrow 3.
            if (
                type < 0
                || type > 3
                || (held != null && words == null)
                || (words != null && !(words is DxfMText || words is DxfTolerance || words is DxfBlockReference))
            )
            {
                throw Automation("Invalid argument");
            }

            string note = words?.Handle;
            return AppendToBlock(
                target,
                db =>
                {
                    var leader = new DxfLeader();

                    foreach (GeoPoint3 point in points)
                    {
                        leader.AppendVertex(point);
                    }

                    leader.HasArrowHead = type >= 2;
                    leader.IsSplined = type % 2 == 1;
                    UseCurrentDimStyle(db, style => leader.DimensionStyle = style.Name);
                    return WithDefaults(leader, db);
                },
                (s, sp, leader) =>
                {
                    if (note != null)
                    {
                        leader.Annotation = s.Document.FindEntity(note);
                    }
                }
            );
        }

        private void RegisterHatchMembers(Func<LispVlaObject, bool> block)
        {
            Method(
                "AddHatch",
                block,
                3,
                new[] { LispAxType.Int, LispAxType.String, LispAxType.Bool, LispAxType.Int },
                (o, a) => AddHatch(o, (int)a[0], (string)a[1], (bool)a[2], a.Length > 3 ? (int)a[3] : 0)
            );
            Func<LispVlaObject, bool> hatch = OfInterfaces("IAcadHatch");
            Method("AppendOuterLoop", hatch, 1, new[] { LispAxType.OptionalArray }, (o, a) =>
                AppendLoop(o, a[0], DxfHatchLoopTypes.External)
            );
            Method("AppendInnerLoop", hatch, 1, new[] { LispAxType.OptionalArray }, (o, a) =>
                AppendLoop(o, a[0], DxfHatchLoopTypes.Outermost)
            );

            // The lines of a pattern are worked out as the hatch is drawn: nothing is left to evaluate but a hatch of no loop.
            Method("Evaluate", hatch, 0, NoParameters, (o, a) =>
                As<DxfHatch>(o).NumberOfLoops > 0 ? (object)null : throw Automation("Invalid input")
            );
            Property("NumberOfLoops", hatch, o => As<DxfHatch>(o).NumberOfLoops);
            Property("Area", hatch, o => AreaOfHatch(As<DxfHatch>(o)));
            RegisterDimensionMeasurement();
            RegisterDimensionTextPosition();
            RegisterTableCellMembers();
        }

        // As AREA measures a hatch; one with a loop that is not closed has no area.
        private static double AreaOfHatch(DxfHatch hatch)
        {
            try
            {
                return CadHatchBoundaries.MeasureArea(hatch);
            }
            catch (InvalidOperationException)
            {
                throw Automation("Not applicable");
            }
        }

        /// <summary>A dimension's Measurement, an angle in radians, as the added dimensions are read back.</summary>
        private void RegisterDimensionMeasurement() =>
            Property("Measurement", Dimensions(), o => As<DxfDimension>(o).Measurement);

        /// <summary>
        /// A dimension's TextPosition: where its words stand at the annotation scale of its space, and put as DIMTEDIT puts
        /// them.
        /// </summary>
        private void RegisterDimensionTextPosition() =>
            Property(
                "TextPosition",
                Dimensions(),
                o => PointOf(CadCommands.ShownWords(As<DxfDimension>(o))),
                LispAxType.Point,
                (o, v) =>
                {
                    GeoPoint3 point = ToPoint(v);
                    Set<DxfDimension>(o, "Text position", d => CadCommands.PutWords(Document, d, point));
                }
            );

        private static Func<LispVlaObject, bool> Dimensions() =>
            OfInterfaces(
                "IAcadDimRotated",
                "IAcadDimAligned",
                "IAcadDimAngular",
                "IAcadDim3PointAngular",
                "IAcadDimRadial",
                "IAcadDimDiametric",
                "IAcadDimOrdinate",
                "IAcadDimArcLength",
                "IAcadDimRadialLarge"
            );

        /// <summary>
        /// A table's Rows and Columns and <c>GetText</c> and <c>SetText</c> of a cell, the rows and columns counted from nought,
        /// so that a table <c>AddTable</c> made is filled: <c>(vla-SetText table 0 0 "Parts")</c>.
        /// </summary>
        private void RegisterTableCellMembers()
        {
            Func<LispVlaObject, bool> table = OfInterfaces("IAcadTable");
            RegisterTableBreakMembers(table);
            Property("Rows", table, o => As<DxfTable>(o).NumRows);
            Property("Columns", table, o => As<DxfTable>(o).NumColumns);
            Method("GetText", table, 2, new[] { LispAxType.Int, LispAxType.Int }, (o, a) =>
            {
                DxfTable cells = As<DxfTable>(o);
                return InTable(cells, (int)a[0], (int)a[1])
                    ? cells.TextString((int)a[0], (int)a[1])
                    : throw Automation("Invalid argument");
            });
            Method("SetText", table, 3, new[] { LispAxType.Int, LispAxType.Int, LispAxType.String }, (o, a) =>
            {
                string handle = As<DxfTable>(o).Handle;
                Session.OpenLispStep();
                CadEditResult result = CadTableEditor.SetText(Document, handle, (int)a[0], (int)a[1], (string)a[2]);
                return result.Succeeded ? (object)null : throw Automation(result.Message);
            });
        }

        /// <summary>
        /// A table's breaks, by the names of AutoCAD 2021's <c>IAcadTable</c>: <c>BreaksEnabled</c>, <c>EnableBreak</c>,
        /// <c>TableBreakFlowDirection</c> (1 right, 2 down, 4 left), <c>TableBreakHeight</c>, <c>BreakSpacing</c>, the two repeated
        /// labels, the two manual flags, and <c>GetBreakHeight</c> and <c>SetBreakHeight</c> of a piece.
        /// </summary>
        private void RegisterTableBreakMembers(Func<LispVlaObject, bool> table)
        {
            void Set(LispVlaObject o, string name, object value, Action<DxfTable> change)
            {
                string handle = As<DxfTable>(o).Handle;
                Session.OpenLispStep();
                CadEditResult result = CadTableEditor.SetBreaks(Document, handle, name, value, change);

                if (!result.Succeeded)
                {
                    throw Automation(result.Message);
                }
            }

            void Flag(string name, Func<DxfTable, bool> get, Action<DxfTable, bool> set) =>
                Property(
                    name,
                    table,
                    o => get(As<DxfTable>(o)),
                    LispAxType.Bool,
                    (o, v) => Set(o, name, v, t => set(t, (bool)v))
                );

            void Length(string name, Func<DxfTable, double> get, Action<DxfTable, double> set) =>
                Property(
                    name,
                    table,
                    o => get(As<DxfTable>(o)),
                    LispAxType.Double,
                    (o, v) =>
                    {
                        double given = (double)v >= 0.0 ? (double)v : throw Automation("Invalid argument");
                        Set(o, name, v, t => set(t, given));
                    }
                );

            Flag("BreaksEnabled", t => t.BreakEnabled, (t, v) => t.BreakEnabled = v);
            Flag("EnableBreak", t => t.BreakEnabled, (t, v) => t.BreakEnabled = v);
            Flag("RepeatTopLabels", t => t.RepeatTopLabels, (t, v) => t.RepeatTopLabels = v);
            Flag("RepeatBottomLabels", t => t.RepeatBottomLabels, (t, v) => t.RepeatBottomLabels = v);
            Flag("AllowManualPositions", t => t.AllowManualPositions, (t, v) => t.AllowManualPositions = v);
            Flag("AllowManualHeights", t => t.AllowManualHeights, (t, v) => t.AllowManualHeights = v);
            Length("TableBreakHeight", t => t.TableBreakHeight, (t, v) => t.TableBreakHeight = v);
            Length("BreakSpacing", t => t.BreakSpacing, (t, v) => t.BreakSpacing = v);
            Property(
                "TableBreakFlowDirection",
                table,
                o => CadTableEditor.FlowNumber(As<DxfTable>(o).BreakFlowDirection),
                LispAxType.Int,
                (o, v) =>
                {
                    DxfTableBreakFlowDirection way = CadTableEditor.FlowOf((int)v)
                        ?? throw Automation("Invalid argument");
                    Set(o, "TableBreakFlowDirection", v, t => t.BreakFlowDirection = way);
                }
            );
            Method("GetBreakHeight", table, 1, new[] { LispAxType.Int }, (o, a) =>
                (int)a[0] >= 0 ? As<DxfTable>(o).GetBreakHeight((int)a[0]) : throw Automation("Invalid argument")
            );
            Method("SetBreakHeight", table, 2, new[] { LispAxType.Int, LispAxType.Double }, (o, a) =>
            {
                int piece = (int)a[0];
                double height = (double)a[1];

                if (piece < 0 || piece >= As<DxfTable>(o).NumRows || !(height >= 0.0))
                {
                    throw Automation("Invalid argument");
                }

                Set(o, "SetBreakHeight", height, t => t.SetBreakHeight(piece, height));
                return null;
            });
        }

        private static bool InTable(DxfTable table, int row, int column) =>
            row >= 0 && row < table.NumRows && column >= 0 && column < table.NumColumns;

        private LispVlaObject AddHatch(LispVlaObject target, int kind, string name, bool associative, int objects)
        {
            // acHatchPatternTypeUserDefined 0, PreDefined 1, CustomDefined 2; a gradient object is not made.
            if (kind < 0 || kind > 2 || objects != 0 || string.IsNullOrWhiteSpace(name))
            {
                throw Automation("Invalid argument");
            }

            var settings = new CadHatchSettings
            {
                PatternName = name.Trim().ToUpperInvariant(),
                Type =
                    kind == 0 ? CadHatchType.UserDefined
                    : string.Equals(name.Trim(), "SOLID", StringComparison.OrdinalIgnoreCase) ? CadHatchType.Solid
                    : CadHatchType.Pattern,
                Associative = associative,
            };
            string fault = null;
            LispVlaObject made = AppendToBlock(
                target,
                db => WithDefaults(new DxfHatch(), db),
                (s, sp, hatch) =>
                {
                    fault = settings.ApplyTo(hatch, s.Database, s.Document);
                    hatch.Associative = associative;
                }
            );

            if (fault != null)
            {
                Session.Write(fault);
            }

            return made;
        }

        /// <summary>Appends a loop of the objects given to a hatch, the hatch following them where it is associative.</summary>
        private object AppendLoop(LispVlaObject target, object objects, DxfHatchLoopTypes type)
        {
            var handles = new List<string>();

            foreach (object item in (List<object>)objects ?? new List<object>())
            {
                handles.Add((item is LispVlaObject given ? EntityOf(given)?.Handle : null) ?? throw Mismatch());
            }

            // The objects as they stand, as before: AppendOuterLoop is not Select objects.
            IReadOnlyList<CadBoundaryLoop> found = CadBoundaryFinder.LoopsOfObjects(
                Document,
                handles,
                Session.Tolerance,
                false,
                out int passed
            );

            if (found.Count == 0 || passed > 0)
            {
                throw Automation("Invalid object array");
            }

            var loops = found.ToList();

            foreach (CadBoundaryLoop loop in loops)
            {
                loop.Flags = type;
            }

            ChangeEntity(target, "Loop", e =>
            {
                var hatch = (DxfHatch)e;
                bool associative = hatch.Associative;
                var held = new List<IReadOnlyList<DxfEntity>>();

                for (int i = 0; i < hatch.NumberOfLoops; i++)
                {
                    held.Add(hatch.GetAssociatedObjectsAt(i));
                }

                CadCommands.AppendLoops(hatch, loops);

                if (associative)
                {
                    foreach (CadBoundaryLoop loop in loops)
                    {
                        held.Add(loop.Sources.Select(h => Document.FindEntity(h)).Where(x => x != null).ToList());
                    }

                    hatch.SetAssociatedObjects(held);
                }
            });
            return null;
        }

        private void RegisterDocumentCollections()
        {
            Func<LispVlaObject, bool> app = OfKinds(LispVlaKind.Application);
            Func<LispVlaObject, bool> doc = OfKinds(LispVlaKind.Document);

            // A routine runs in one drawing, and that drawing is what Documents holds.
            Property("Documents", app, o => Collection("Documents"));
            Property("Dictionaries", doc, o => Collection("Dictionaries"));
            Method("Add", OfInterfaces("IAcadDictionaries"), 1, new[] { LispAxType.String }, (o, a) =>
                AddDictionary((string)a[0])
            );

            Func<LispVlaObject, bool> dictionary = OfInterfaces("IAcadDictionary");
            Property("Name", dictionary, o => NameInDictionary(HandleOf(o)));
            Property("Count", dictionary, o => DictionaryEntries(HandleOf(o)).Count);
            Method("Item", dictionary, 1, new[] { LispAxType.Any }, (o, a) => DictionaryItem(HandleOf(o), a[0]));
            Method("GetObject", dictionary, 1, new[] { LispAxType.String }, (o, a) =>
                DictionaryItem(HandleOf(o), a[0])
            );
        }

        /// <summary>The entries of a dictionary, each its name and the handle of its object.</summary>
        private List<KeyValuePair<string, string>> DictionaryEntries(string handle) =>
            LispDrawing.EntriesByName(Document, handle);

        private string RootDictionary => Document.Database.File.RootDictionaryHandle();

        private string NameInDictionary(string handle)
        {
            DxfItem item = LispDrawing.FindItem(Document, handle);
            string owner = item?.File.OwnerOf(item);

            foreach (KeyValuePair<string, string> entry in DictionaryEntries(owner))
            {
                if (string.Equals(entry.Value, handle, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.Key;
                }
            }

            throw Automation("Key not found");
        }

        /// <summary>The object of an entry of a dictionary, by its name or its index from 0.</summary>
        private object DictionaryItem(string handle, object index)
        {
            object held = index is LispVariant variant ? variant.Value : index;
            List<KeyValuePair<string, string>> entries = DictionaryEntries(handle);

            if (held is string name)
            {
                int at = entries.FindIndex(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase));
                return at >= 0 && Wrap(entries[at].Value) is LispVlaObject named
                    ? named
                    : throw Automation("Key not found");
            }

            int place = IntOf(held);
            return place >= 0 && place < entries.Count && Wrap(entries[place].Value) is LispVlaObject found
                ? found
                : throw Automation("Description was not provided.");
        }

        /// <summary><c>Add</c> of the Dictionaries: the dictionary of the name, made where the drawing has none.</summary>
        private object AddDictionary(string name)
        {
            Document.EnsureNamedObjectsDictionary();

            if (
                !DictionaryEntries(RootDictionary)
                    .Any(e => string.Equals(e.Key, name, StringComparison.OrdinalIgnoreCase))
            )
            {
                Session.OpenLispStep();
                string failure = null;
                CadEditResult result = Session.Apply(
                    "ACTIVEX",
                    new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "DICTADD", null, name) },
                    s =>
                    {
                        try
                        {
                            s.Database.NamedObjectsDictionary.SetAt(name, new DxfDBDictionary());
                        }
                        catch (Exception exception)
                            when (exception is ArgumentException || exception is InvalidOperationException)
                        {
                            failure = exception.Message;
                        }
                    }
                );

                if (failure != null || !result.Succeeded)
                {
                    throw Automation(failure ?? result.Message);
                }
            }

            return DictionaryItem(RootDictionary, name);
        }

        private LispVlaObject PreferencesOf(string name) =>
            Make(LispVlaKind.Preferences, "IAcadPreferences" + name, name);

        /// <summary>
        /// The preferences a routine reads: the folders of <c>Files</c> the engine knows, and the settings of <c>Display</c>
        /// and <c>Selection</c> that are system variables, read and set through them.
        /// </summary>
        private void RegisterPreferences()
        {
            Func<LispVlaObject, bool> app = OfKinds(LispVlaKind.Application);
            Func<LispVlaObject, bool> all = OfInterfaces("IAcadPreferences");
            Func<LispVlaObject, bool> files = OfInterfaces("IAcadPreferencesFiles");
            Func<LispVlaObject, bool> display = OfInterfaces("IAcadPreferencesDisplay");
            Func<LispVlaObject, bool> selection = OfInterfaces("IAcadPreferencesSelection");

            Property("Preferences", app, o => PreferencesOf(string.Empty));
            Property("Files", all, o => PreferencesOf("Files"));
            Property("Display", all, o => PreferencesOf("Display"));
            Property("Selection", all, o => PreferencesOf("Selection"));

            Property("SupportPath", files, o => string.Join(";", Lisp.SupportFolders));
            Property("PrinterStyleSheetPath", files, o =>
                string.IsNullOrWhiteSpace(Document.PlotStyleFolder)
                    ? CadPlotStyleFolder.DefaultPath
                    : Document.PlotStyleFolder
            );
            Property("TemplateDwgPath", files, o => GlobalSettings.DefaultTemplateFolder);
            Property("TempFilePath", files, o => Path.GetTempPath());

            VariableProperty("CursorSize", display, "CURSORSIZE", LispAxType.Int);
            VariableProperty("PickBoxSize", selection, "PICKBOX", LispAxType.Int);
            VariableProperty("PickFirst", selection, "PICKFIRST", LispAxType.Bool);
            VariableProperty("PickAdd", selection, "PICKADD", LispAxType.Bool);
            VariableProperty("PickAuto", selection, "PICKAUTO", LispAxType.Bool);
            VariableProperty("DisplayGrips", selection, "GRIPS", LispAxType.Bool);
            VariableProperty("GripSize", selection, "GRIPSIZE", LispAxType.Int);
            VariableProperty("GripColorSelected", selection, "GRIPHOT", LispAxType.Int);
            VariableProperty("GripColorUnselected", selection, "GRIPCOLOR", LispAxType.Int);
        }

        /// <summary>A property that is a system variable: a Boolean is false where the variable is 0.</summary>
        private void VariableProperty(
            string name,
            Func<LispVlaObject, bool> appliesTo,
            string variable,
            LispAxType type
        )
        {
            Property(
                name,
                appliesTo,
                o =>
                {
                    object value = GetVariable(variable);
                    value = value is LispVariant held ? held.Value : value;
                    int number = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                    return type == LispAxType.Bool ? (object)(number != 0) : number;
                },
                type,
                (o, v) =>
                {
                    int number = v is bool on ? (on ? 1 : 0) : (int)v;
                    SetVariable(variable, LispVariantConversion.Scalar(2, number));
                }
            );
        }
    }
}
