using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using CoordinateSystem3d = OpenCAD2D.Geometry.CoordinateSystem3d;
using Exception = OpenCAD2D.Runtime.Exception;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    public sealed partial class Database
    {
        // The version the drawing was saved as last; none until it is.
        private DwgVersion _savedAs = DwgVersion.MC0To0;
        private DwgVersion _openedAs = DwgVersion.MC0To0;
        private SecurityParameters _security;

        // Writes a variable of the drawing, a step U takes back.
        private void Variable(Action write)
        {
            RefuseIfOver();

            if (_document == null)
            {
                Setting(() => Refusals.Run(write));
                return;
            }

            // What a tool writes to the drawing itself is what getvar reads from then on.
            _document.KeptReals.Writing(_document, () => Setting(() => Refusals.Run(write)));
        }

        private ObjectId Id(DxfDBObject found) => IsEmpty ? ObjectId.Null : IdOf(found);

        // ---- The tables and dictionaries ----

        /// <summary>Gets the id of the table of linetypes.</summary>
        public ObjectId LinetypeTableId => Id(IsEmpty ? null : Drawing.LinetypeTable);

        /// <summary>Gets the id of the table of text styles.</summary>
        public ObjectId TextStyleTableId => Id(IsEmpty ? null : Drawing.TextStyleTable);

        /// <summary>Gets the id of the table of dimension styles.</summary>
        public ObjectId DimStyleTableId => Id(IsEmpty ? null : Drawing.DimStyleTable);

        /// <summary>Gets the id of the table of coordinate systems.</summary>
        public ObjectId UcsTableId => Id(IsEmpty ? null : Drawing.UcsTable);

        /// <summary>Gets the id of the table of views.</summary>
        public ObjectId ViewTableId => Id(IsEmpty ? null : Drawing.ViewTable);

        /// <summary>Gets the id of the table of viewports of model space.</summary>
        public ObjectId ViewportTableId => Id(IsEmpty ? null : Drawing.ViewportTable);

        /// <summary>Gets the id of the dictionary at the root of the drawing's dictionaries.</summary>
        public ObjectId NamedObjectsDictionaryId => Id(IsEmpty ? null : Drawing.NamedObjectsDictionary);

        /// <summary>Gets the id of the dictionary of groups.</summary>
        public ObjectId GroupDictionaryId => Id(IsEmpty ? null : Drawing.GroupDictionary);

        /// <summary>Gets the id of the dictionary of layouts.</summary>
        public ObjectId LayoutDictionaryId => Id(IsEmpty ? null : Drawing.LayoutDictionary);

        /// <summary>Gets the id of the dictionary of multileader styles.</summary>
        public ObjectId MLeaderStyleDictionaryId => Id(IsEmpty ? null : Drawing.MLeaderStyleDictionary);

        /// <summary>Gets the id of the dictionary of table styles.</summary>
        public ObjectId TableStyleDictionaryId => Id(IsEmpty ? null : Drawing.TableStyleDictionary);

        /// <summary>Gets the id of the dictionary of multiline styles.</summary>
        public ObjectId MLStyleDictionaryId => Id(IsEmpty ? null : Drawing.MLStyleDictionary);

        /// <summary>Gets the id of the dictionary of materials.</summary>
        public ObjectId MaterialDictionaryId => Id(IsEmpty ? null : Drawing.MaterialDictionary);

        /// <summary>Gets the id of the dictionary of page setups.</summary>
        public ObjectId PlotSettingsDictionaryId => Id(IsEmpty ? null : Drawing.PlotSettingsDictionary);

        /// <summary>Gets the id of the dictionary of plot style names.</summary>
        public ObjectId PlotStyleNameDictionaryId => Id(IsEmpty ? null : Drawing.PlotStyleNameDictionary);

        /// <summary>Gets the id of the dictionary of colour books' colours.</summary>
        public ObjectId ColorDictionaryId => Id(IsEmpty ? null : Drawing.ColorDictionary);

        /// <summary>Gets the id of the dictionary of visual styles.</summary>
        public ObjectId VisualStyleDictionaryId => Id(IsEmpty ? null : Drawing.VisualStyleDictionary);

        /// <summary>Gets the id of the dictionary of detail view styles.</summary>
        public ObjectId DetailViewStyleDictionaryId => Id(IsEmpty ? null : Drawing.DetailViewStyleDictionary);

        /// <summary>Gets the id of the dictionary of section view styles.</summary>
        public ObjectId SectionViewStyleDictionaryId => Id(IsEmpty ? null : Drawing.SectionViewStyleDictionary);

        /// <summary>Gets the id of the dictionary of data links.</summary>
        public ObjectId DataLinkDictionaryId => Id(IsEmpty ? null : Drawing.DataLinkDictionary);

        /// <summary>Gets the id of the linetype ByBlock.</summary>
        public ObjectId ByBlockLinetype => IsEmpty ? ObjectId.Null : LinetypeId("ByBlock");

        /// <summary>Gets the id of the linetype ByLayer.</summary>
        public ObjectId ByLayerLinetype => IsEmpty ? ObjectId.Null : LinetypeId("ByLayer");

        /// <summary>Gets the id of the linetype Continuous.</summary>
        public ObjectId ContinuousLinetype => IsEmpty ? ObjectId.Null : LinetypeId("Continuous");

        // ---- The variables that name an object ----

        // The object of a variable given by its id: of this drawing, there, and of the kind asked.
        private T Named<T>(ObjectId value)
            where T : DxfDBObject
        {
            if (value.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (!ReferenceEquals(value.Database, this))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            if (value.IsErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            return Find(value.Number) as T ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
        }

        // As Named, null for the null id.
        private T OrNone<T>(ObjectId value)
            where T : DxfDBObject => value.IsNull ? null : Named<T>(value);

        private ObjectId LinetypeOf(DxfLinetypeTableRecord record) => record == null ? ObjectId.Null : IdOf(record);

        /// <summary>Gets or sets the linetype new entities take.</summary>
        public ObjectId Celtype
        {
            get => IsEmpty ? ObjectId.Null : LinetypeId(Drawing.Celtype);
            set
            {
                string name = Named<DxfLinetypeTableRecord>(value).Name;
                Variable(() => Drawing.Celtype = name);
            }
        }

        /// <summary>Gets or sets the text style new texts take.</summary>
        public ObjectId Textstyle
        {
            get =>
                Id(
                    IsEmpty || !Drawing.TextStyleTable.Has(Drawing.Textstyle)
                        ? null
                        : Drawing.TextStyleTable[Drawing.Textstyle]
                );
            set
            {
                string name = Named<DxfTextStyleTableRecord>(value).Name;
                Variable(() => Drawing.Textstyle = name);
            }
        }

        /// <summary>Gets or sets the dimension style new dimensions take.</summary>
        public ObjectId Dimstyle
        {
            get =>
                Id(
                    IsEmpty || !Drawing.DimStyleTable.Has(Drawing.Dimstyle)
                        ? null
                        : Drawing.DimStyleTable[Drawing.Dimstyle]
                );
            set
            {
                string name = Named<DxfDimStyleTableRecord>(value).Name;
                Variable(() => Drawing.Dimstyle = name);
            }
        }

        // The entry of a dictionary of styles that a variable names by its name.
        private ObjectId EntryOf(DxfDBDictionary styles, string name) =>
            styles != null && !string.IsNullOrEmpty(name) && styles.Contains(name)
                ? IdOf(styles.GetAt(name))
                : ObjectId.Null;

        private ObjectId MakeStandardTableStyle()
        {
            var style = new TableStyle(Wrapping.Made(() => CadTableStyleEditor.StandardApart(Drawing)));
            ObjectId id = PostStyle(() => TableStyleDictionaryId, "ACAD_TABLESTYLE", style, "Standard");
            TransactionManager.TopTransaction?.AddNewlyCreatedDBObject(style, true);
            return id;
        }

        // Puts a new style into a dictionary of styles: in the tool's transaction where it has one, else opened by itself,
        // so that the style stays new for the tool to add to its transaction, as in AutoCAD 2021.
        internal ObjectId PostStyle(Func<ObjectId> dictionary, string key, DBObject style, string name)
        {
            // A drawing read from a file may have no such dictionary yet, which AutoCAD makes as it reads.
            if (dictionary().IsNull)
            {
                using Transaction first = TransactionManager.StartOpenCloseTransaction();
                var named = (DBDictionary)first.GetObject(NamedObjectsDictionaryId, OpenMode.ForWrite);
                named.SetAt(key, new DBDictionary());
                first.Commit();
            }

            Transaction top = TransactionManager.TopTransaction;
            using var opened = top == null ? (DBDictionary)dictionary().Open(OpenMode.ForWrite) : null;
            DBDictionary styles = opened ?? (DBDictionary)top.GetObject(dictionary(), OpenMode.ForWrite);

            return styles.Contains(name) ? throw new Exception(ErrorStatus.DuplicateKey) : styles.SetAt(name, style);
        }

        private string EntryName(DxfDBDictionary styles, ObjectId value)
        {
            DxfDBObject found = Named<DxfDBObject>(value);
            return styles != null && styles.Contains(found)
                ? styles.NameAt(found)
                : throw new Exception(ErrorStatus.NotThatKindOfClass);
        }

        /// <summary>Gets or sets the multileader style new multileaders take.</summary>
        public ObjectId MLeaderstyle
        {
            get => IsEmpty ? ObjectId.Null : EntryOf(Drawing.MLeaderStyleDictionary, Drawing.MLeaderstyle);
            set
            {
                string name = EntryName(Drawing.MLeaderStyleDictionary, value);
                Variable(() => Drawing.MLeaderstyle = name);
            }
        }

        /// <summary>
        /// Gets or sets the table style new tables take. AutoCAD 2021 makes <c>Standard</c> as it reads a drawing that has no
        /// table style; here it is made the first time it is asked for.
        /// </summary>
        public ObjectId Tablestyle
        {
            get
            {
                if (IsEmpty)
                {
                    return ObjectId.Null;
                }

                ObjectId found = EntryOf(Drawing.TableStyleDictionary, Drawing.Tablestyle);
                return
                    !found.IsNull
                    || !string.Equals(Drawing.Tablestyle, "Standard", StringComparison.OrdinalIgnoreCase)
                    || Drawing.TableStyleDictionary?.Contains("Standard") == true
                    ? found
                    : MakeStandardTableStyle();
            }
            set
            {
                string name = EntryName(Drawing.TableStyleDictionary, value);
                Variable(() => Drawing.Tablestyle = name);
            }
        }

        /// <summary>Gets or sets the style of new detail views.</summary>
        public ObjectId DetailViewStyle
        {
            get => IsEmpty ? ObjectId.Null : EntryOf(Drawing.DetailViewStyleDictionary, Drawing.DetailViewStyle);
            set
            {
                string name = value.IsNull ? string.Empty : EntryName(Drawing.DetailViewStyleDictionary, value);
                Variable(() => Drawing.DetailViewStyle = name);
            }
        }

        /// <summary>Gets or sets the style of new section views.</summary>
        public ObjectId SectionViewStyle
        {
            get => IsEmpty ? ObjectId.Null : EntryOf(Drawing.SectionViewStyleDictionary, Drawing.SectionViewStyle);
            set
            {
                string name = value.IsNull ? string.Empty : EntryName(Drawing.SectionViewStyleDictionary, value);
                Variable(() => Drawing.SectionViewStyle = name);
            }
        }

        /// <summary>Gets or sets the material new entities take.</summary>
        public ObjectId Cmaterial
        {
            get => Id(IsEmpty ? null : Drawing.Cmaterial);
            set
            {
                EntryName(Drawing.MaterialDictionary, value);
                DxfDBObject found = Named<DxfDBObject>(value);
                Variable(() => Drawing.Cmaterial = found);
            }
        }

        /// <summary>Gets or sets the style new multilines take.</summary>
        public ObjectId CmlstyleID
        {
            get => Id(IsEmpty ? null : Drawing.CmlstyleID);
            set
            {
                DxfDBObject found = OrNone<DxfDBObject>(value);
                Variable(() => Drawing.CmlstyleID = found);
            }
        }

        /// <summary>Gets or sets the arrowhead of dimensions; null for the closed filled one.</summary>
        public ObjectId Dimblk
        {
            get => Id(IsEmpty ? null : Drawing.Dimblk);
            set
            {
                DxfBlockTableRecord block = OrNone<DxfBlockTableRecord>(value);
                Variable(() => Drawing.Dimblk = block);
            }
        }

        /// <summary>Gets or sets the first arrowhead of dimensions.</summary>
        public ObjectId Dimblk1
        {
            get => Id(IsEmpty ? null : Drawing.Dimblk1);
            set
            {
                DxfBlockTableRecord block = OrNone<DxfBlockTableRecord>(value);
                Variable(() => Drawing.Dimblk1 = block);
            }
        }

        /// <summary>Gets or sets the second arrowhead of dimensions.</summary>
        public ObjectId Dimblk2
        {
            get => Id(IsEmpty ? null : Drawing.Dimblk2);
            set
            {
                DxfBlockTableRecord block = OrNone<DxfBlockTableRecord>(value);
                Variable(() => Drawing.Dimblk2 = block);
            }
        }

        /// <summary>Gets or sets the arrowhead of leaders.</summary>
        public ObjectId Dimldrblk
        {
            get => Id(IsEmpty ? null : Drawing.Dimldrblk);
            set
            {
                DxfBlockTableRecord block = OrNone<DxfBlockTableRecord>(value);
                Variable(() => Drawing.Dimldrblk = block);
            }
        }

        /// <summary>Gets or sets the linetype of the first extension line.</summary>
        public ObjectId Dimltex1
        {
            get => LinetypeOf(IsEmpty ? null : Drawing.Dimltex1);
            set
            {
                DxfLinetypeTableRecord linetype = OrNone<DxfLinetypeTableRecord>(value);
                Variable(() => Drawing.Dimltex1 = linetype);
            }
        }

        /// <summary>Gets or sets the linetype of the second extension line.</summary>
        public ObjectId Dimltex2
        {
            get => LinetypeOf(IsEmpty ? null : Drawing.Dimltex2);
            set
            {
                DxfLinetypeTableRecord linetype = OrNone<DxfLinetypeTableRecord>(value);
                Variable(() => Drawing.Dimltex2 = linetype);
            }
        }

        /// <summary>Gets or sets the linetype of dimension lines.</summary>
        public ObjectId Dimltype
        {
            get => LinetypeOf(IsEmpty ? null : Drawing.Dimltype);
            set
            {
                DxfLinetypeTableRecord linetype = OrNone<DxfLinetypeTableRecord>(value);
                Variable(() => Drawing.Dimltype = linetype);
            }
        }

        /// <summary>Gets or sets the text style of dimensions.</summary>
        public ObjectId Dimtxsty
        {
            get => Id(IsEmpty ? null : Drawing.Dimtxsty);
            set
            {
                DxfTextStyleTableRecord style = OrNone<DxfTextStyleTableRecord>(value);
                Variable(() => Drawing.Dimtxsty = style);
            }
        }

        /// <summary>Gets or sets the visual style of interference.</summary>
        public ObjectId Interfereobjvs
        {
            get => Id(IsEmpty ? null : Drawing.Interfereobjvs);
            set
            {
                DxfDBObject found = Named<DxfDBObject>(value);
                Variable(() => Drawing.Interfereobjvs = found);
            }
        }

        /// <summary>Gets or sets the visual style of viewports shown while interference is checked.</summary>
        public ObjectId Interferevpvs
        {
            get => Id(IsEmpty ? null : Drawing.Interferevpvs);
            set
            {
                DxfDBObject found = Named<DxfDBObject>(value);
                Variable(() => Drawing.Interferevpvs = found);
            }
        }

        /// <summary>Gets the handle the next object of the drawing takes.</summary>
        public Handle Handseed =>
            new Handle(
                long.TryParse(Drawing.Handseed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long seed)
                    ? seed
                    : 0
            );

        // ---- Coordinate systems ----

        /// <summary>Sets the coordinate system of model space.</summary>
        public CoordinateSystem3d Ucs
        {
            set
            {
                var system = new GeometryHelper.Geometry.GeoCoordinateSystem3(
                    Wrapping.To(value.Origin),
                    Wrapping.To(value.Xaxis),
                    Wrapping.To(value.Yaxis)
                );
                Variable(() => Drawing.Ucs = system);
            }
        }

        /// <summary>Sets the coordinate system of paper space.</summary>
        public CoordinateSystem3d Pucs
        {
            set
            {
                var system = new GeometryHelper.Geometry.GeoCoordinateSystem3(
                    Wrapping.To(value.Origin),
                    Wrapping.To(value.Xaxis),
                    Wrapping.To(value.Yaxis)
                );
                Variable(() => Drawing.Pucs = system);
            }
        }

        /// <summary>Gets the origin of the current coordinate system of model space (<c>UCSORG</c>).</summary>
        public Point3d Ucsorg => Wrapping.From(Changed(true)?.Origin ?? Drawing.Ucsorg);

        /// <summary>Gets the X axis of the current coordinate system of model space (<c>UCSXDIR</c>).</summary>
        public Vector3d Ucsxdir => Wrapping.From(Changed(true)?.XAxis ?? Drawing.Ucsxdir);

        /// <summary>Gets the Y axis of the current coordinate system of model space (<c>UCSYDIR</c>).</summary>
        public Vector3d Ucsydir => Wrapping.From(Changed(true)?.YAxis ?? Drawing.Ucsydir);

        /// <summary>Gets the origin of the current coordinate system of paper space (<c>PUCSORG</c>).</summary>
        public Point3d Pucsorg => Wrapping.From(Changed(false)?.Origin ?? Drawing.Pucsorg);

        /// <summary>Gets the X axis of the current coordinate system of paper space (<c>PUCSXDIR</c>).</summary>
        public Vector3d Pucsxdir => Wrapping.From(Changed(false)?.XAxis ?? Drawing.Pucsxdir);

        /// <summary>Gets the Y axis of the current coordinate system of paper space (<c>PUCSYDIR</c>).</summary>
        public Vector3d Pucsydir => Wrapping.From(Changed(false)?.YAxis ?? Drawing.Pucsydir);

        // The drawing shown keeps a system set since it was opened beside it, and writes it into the header when saved.
        private CadUcs Changed(bool model) => InDocument ? _document.Ucs.ChangedSystem(model) : null;

        private ObjectId UcsNamed(string name) =>
            Id(string.IsNullOrEmpty(name) || !Drawing.UcsTable.Has(name) ? null : Drawing.UcsTable[name]);

        private string UcsName(ObjectId value) => OrNone<DxfUcsTableRecord>(value)?.Name ?? string.Empty;

        /// <summary>Gets or sets the named coordinate system of model space; null for one of no name.</summary>
        public ObjectId Ucsname
        {
            get => IsEmpty ? ObjectId.Null : UcsNamed(Drawing.Ucsname);
            set
            {
                string name = UcsName(value);
                Variable(() => Drawing.Ucsname = name);
            }
        }

        /// <summary>Gets or sets the named coordinate system of paper space.</summary>
        public ObjectId Pucsname
        {
            get => IsEmpty ? ObjectId.Null : UcsNamed(Drawing.Pucsname);
            set
            {
                string name = UcsName(value);
                Variable(() => Drawing.Pucsname = name);
            }
        }

        /// <summary>Gets or sets what an orthographic coordinate system of model space is measured from.</summary>
        public ObjectId UcsBase
        {
            get => IsEmpty ? ObjectId.Null : UcsNamed(Drawing.UcsBase);
            set
            {
                string name = UcsName(value);
                Variable(() => Drawing.UcsBase = name);
            }
        }

        /// <summary>Gets or sets what an orthographic coordinate system of paper space is measured from.</summary>
        public ObjectId PucsBase
        {
            get => IsEmpty ? ObjectId.Null : UcsNamed(Drawing.PucsBase);
            set
            {
                string name = UcsName(value);
                Variable(() => Drawing.PucsBase = name);
            }
        }

        /// <summary>Gets the origin of an orthographic coordinate system of model space.</summary>
        /// <param name="orthoView">The view.</param>
        /// <returns>The origin.</returns>
        public Point3d WorldUcsBaseOrigin(OrthographicView orthoView) =>
            Wrapping.From(Drawing.WorldUcsBaseOrigin((DxfOrthographicView)orthoView));

        /// <summary>Gets the origin of an orthographic coordinate system of paper space.</summary>
        /// <param name="orthoView">The view.</param>
        /// <returns>The origin.</returns>
        public Point3d WorldPaperspaceUcsBaseOrigin(OrthographicView orthoView) =>
            Wrapping.From(Drawing.WorldPaperspaceUcsBaseOrigin((DxfOrthographicView)orthoView));

        /// <summary>Sets the origin of an orthographic coordinate system of model space.</summary>
        /// <param name="origin">The origin.</param>
        /// <param name="orthoView">The view.</param>
        public void SetWorldUcsBaseOrigin(Point3d origin, OrthographicView orthoView) =>
            Variable(() => Drawing.SetWorldUcsBaseOrigin(Wrapping.To(origin), (DxfOrthographicView)orthoView));

        /// <summary>Sets the origin of an orthographic coordinate system of paper space.</summary>
        /// <param name="origin">The origin.</param>
        /// <param name="orthoView">The view.</param>
        public void SetWorldPaperspaceUcsBaseOrigin(Point3d origin, OrthographicView orthoView) =>
            Variable(() =>
                Drawing.SetWorldPaperspaceUcsBaseOrigin(Wrapping.To(origin), (DxfOrthographicView)orthoView)
            );

        // ---- Variables the app keeps in more than the header ----

        /// <summary>
        /// Gets or sets the drawing's <c>PSLTSCALE</c>, which each layout keeps: set for the layout shown, as SETVAR writes
        /// it, and for every layout of a drawing opened in the background, which shows none.
        /// </summary>
        public bool Psltscale
        {
            get => Drawing.Psltscale;
            set =>
                Variable(() =>
                {
                    IEnumerable<DxfLayout> layouts = InDocument
                        ? new[] { CadPlotSettings.LayoutOf(_document, _document.CurrentSpace) }
                        : Drawing.Layouts;

                    foreach (DxfLayout layout in layouts.Where(l => l != null))
                    {
                        CadLayouts.SetPaperSpaceLinetypeScale(layout, value);
                    }

                    Drawing.Psltscale = value;
                });
        }

        /// <summary>
        /// Gets or sets the drawing's <c>TILEMODE</c>: true shows model space, false a layout, in the window too.
        /// </summary>
        public bool TileMode
        {
            get => InDocument ? _document.CurrentSpace.IsModel : Drawing.TileMode;
            set
            {
                if (!InDocument)
                {
                    Variable(() => Drawing.TileMode = value);
                    return;
                }

                RefuseIfOver();
                OnOwner(() =>
                {
                    CadSpace space = value ? _document.ModelSpace : _document.DefaultPaperSpace();

                    if (space != null && !ReferenceEquals(space.Block, _document.CurrentSpace.Block))
                    {
                        Refusals.Run(() => _document.ShowSpace(space, "TILEMODE"));
                    }
                });
            }
        }

        // ---- Time ----

        /// <summary>Gets the hours a time zone is ahead of UTC.</summary>
        /// <param name="tz">The zone.</param>
        /// <returns>The hours.</returns>
        public double TimeZoneOffset(TimeZone tz)
        {
            double hours = 0.0;
            Refusals.Run(() => hours = Drawing.TimeZoneOffset((DxfTimeZone)tz));
            return hours;
        }

        /// <summary>Gets the words of a time zone.</summary>
        /// <param name="tz">The zone.</param>
        /// <returns>The words.</returns>
        public string TimeZoneDescription(TimeZone tz)
        {
            string words = null;
            Refusals.Run(() => words = Drawing.TimeZoneDescription((DxfTimeZone)tz));
            return words;
        }

        /// <summary>Sets the time zone to the one of an offset from UTC.</summary>
        /// <param name="offset">The hours.</param>
        /// <returns>The zone taken.</returns>
        public TimeZone SetTimeZoneAsUtcOffset(double offset)
        {
            var taken = default(DxfTimeZone);
            Variable(() => taken = Drawing.SetTimeZoneAsUtcOffset(offset));
            return (TimeZone)taken;
        }

        /// <summary>Starts the drawing's clocks anew.</summary>
        public void ResetTimes() => Variable(() => Drawing.ResetTimes());

        // ---- What the drawing holds ----

        /// <summary>Gets or sets the words DWGPROPS keeps of the drawing.</summary>
        public DatabaseSummaryInfo SummaryInfo
        {
            get => new DatabaseSummaryInfo(Drawing.SummaryInfo);
            set
            {
                DxfDatabaseSummaryInfo words = value.Words;
                Variable(() => Drawing.SummaryInfo = words);
            }
        }

        /// <summary>Gets the lineweight nearest a number of hundredths of a millimetre; 0 below nought.</summary>
        /// <param name="weight">The number.</param>
        /// <returns>The lineweight.</returns>
        public LineWeight GetNearestLineWeight(int weight) => (LineWeight)Drawing.GetNearestLineWeight(weight);

        /// <summary>Gets whether a number is a lineweight: one of the standard widths, or -1 to -3.</summary>
        /// <param name="weight">The number.</param>
        /// <returns>True where it is.</returns>
        public bool IsValidLineWeight(int weight) => Drawing.IsValidLineWeight(weight);

        /// <summary>Works out the box of what is in model space and paper space, which Extmin and Extmax give.</summary>
        /// <param name="doBestFit">Whether curves are measured closely.</param>
        public void UpdateExt(bool doBestFit) => Variable(() => Drawing.UpdateExt(doBestFit));

        /// <summary>Counts, for each object of a list, how many others hold it.</summary>
        /// <param name="ids">The objects.</param>
        /// <param name="count">The counts, one for each.</param>
        public void CountHardReferences(ObjectIdCollection ids, int[] count)
        {
            List<DxfDBObject> found = Found(ids);
            Refusals.Run(() => Drawing.CountHardReferences(found, count));
        }

        /// <summary>Takes out of a list the objects that something uses: those left may be erased. Nothing is erased.</summary>
        /// <param name="ids">The objects.</param>
        public void Purge(ObjectIdCollection ids)
        {
            ArgumentNullException.ThrowIfNull(ids);
            List<DxfDBObject> found = Found(ids);
            IReadOnlyList<DxfDBObject> unused = null;
            Refusals.Run(() => unused = Drawing.Purge(found));
            var free = new HashSet<DxfDBObject>(unused, ReferenceEqualityComparer.Instance);

            for (int i = found.Count - 1; i >= 0; i--)
            {
                if (!free.Contains(found[i]))
                {
                    ids.RemoveAt(i);
                }
            }
        }

        private List<DxfDBObject> Found(ObjectIdCollection ids)
        {
            ArgumentNullException.ThrowIfNull(ids);
            var found = new List<DxfDBObject>(ids.Count);

            foreach (ObjectId id in ids)
            {
                found.Add(Named<DxfDBObject>(id));
            }

            return found;
        }

        /// <summary>Counts the entities that draw nothing.</summary>
        /// <param name="flags">Which kinds are counted.</param>
        /// <returns>How many there are.</returns>
        public int CountEmptyObjects(int flags) => Drawing.CountEmptyObjects(flags);

        /// <summary>Erases the entities that draw nothing.</summary>
        /// <param name="flags">Which kinds are erased.</param>
        /// <returns>How many were erased.</returns>
        public int EraseEmptyObjects(int flags)
        {
            int erased = 0;
            RefuseIfOver();
            var change = new CadEditRecord(CadEditRecordKind.TableChanged, null);
            Write(change, () => Refusals.Run(() => erased = Drawing.EraseEmptyObjects(flags)));
            return erased;
        }

        /// <summary>
        /// Loads a linetype of a .lin file. The file is the one there is, else the one of that name in the support folders, a
        /// name with no extension taken as .lin. Where acad.lin or acadiso.lin is nowhere, OpenCAD2D's own linetypes are
        /// loaded under its name: DASHED is 0.75 long from acad.lin and 19.05 from acadiso.lin, CENTER 2 and 50.8.
        /// </summary>
        /// <param name="lineTypeName">The name, or <c>*</c> for all.</param>
        /// <param name="filename">The file.</param>
        public void LoadLineTypeFile(string lineTypeName, string filename)
        {
            if (lineTypeName == null)
            {
                throw new Exception(ErrorStatus.NullObjectPointer);
            }

            if (lineTypeName.Length == 0)
            {
                throw new Exception(ErrorStatus.UndefinedLineType);
            }

            bool wild = lineTypeName.IndexOfAny(new[] { '*', '?' }) >= 0;

            // AutoCAD 2021 loads what a wildcard names that the drawing has not, and says that a name is taken.
            if (!wild && Drawing.LinetypeTable.Has(lineTypeName))
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }

            ArgumentNullException.ThrowIfNull(filename);

            IReadOnlyList<CadLinetypeDefinition> own = null;

            if (!File.Exists(filename))
            {
                string named = Path.HasExtension(filename) ? filename : filename + ".lin";
                string found = CadSupportFiles.Find(_document ?? CadDocument.From(Drawing), named);
                own = found == null ? CadLinetypeFile.StandInFor(filename, out _) : null;
                filename = found ?? (own != null ? filename : throw new Exception(ErrorStatus.FileSystemErr));
            }

            RefuseIfOver();
            int before = Drawing.LinetypeTable.Cast<DxfLinetypeTableRecord>().Count();
            var change = new CadEditRecord(CadEditRecordKind.TableChanged, null);

            try
            {
                Write(change, () => Loading(() =>
                    {
                        if (own == null)
                        {
                            Drawing.LoadLineTypeFile(lineTypeName, filename);
                        }
                        else
                        {
                            LoadOwn(own, lineTypeName, wild);
                        }
                    }));
            }
            catch (Exception refused) when (!wild && refused.ErrorStatus == ErrorStatus.InvalidInput)
            {
                throw new Exception(ErrorStatus.UndefinedLineType, refused.Message);
            }

            // Every linetype the wildcard names is one the drawing has.
            if (wild && Drawing.LinetypeTable.Cast<DxfLinetypeTableRecord>().Count() == before)
            {
                throw new Exception(ErrorStatus.DuplicateRecordName);
            }
        }

        /// <summary>Loads a multiline style of a .mln file.</summary>
        /// <param name="mlineStyleName">The name.</param>
        /// <param name="fileName">The file.</param>
        public void LoadMlineStyleFile(string mlineStyleName, string fileName)
        {
            var change = new CadEditRecord(CadEditRecordKind.TableChanged, null);
            Write(change, () => Loading(() => Drawing.LoadMlineStyleFile(mlineStyleName, fileName)));
        }

        // OpenCAD2D's own linetypes that the name asks for, those the drawing has passed over, as the library's loader does.
        private void LoadOwn(IReadOnlyList<CadLinetypeDefinition> own, string name, bool wild)
        {
            List<CadLinetypeDefinition> asked = own.Where(l =>
                    wild
                        ? CadWildcard.IsMatch(l.Name, name, true)
                        : string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
                )
                .ToList();

            if (asked.Count == 0)
            {
                throw new Exception(ErrorStatus.UndefinedLineType);
            }

            foreach (CadLinetypeDefinition linetype in asked.Where(l => !Drawing.LinetypeTable.Has(l.Name)))
            {
                CadLinetypes.Add(Drawing, linetype);
            }
        }

        private static void Loading(Action load)
        {
            try
            {
                Refusals.Run(load);
            }
            catch (FileNotFoundException refused)
            {
                throw new Exception(ErrorStatus.FileNotFound, refused.Message);
            }
            catch (IOException refused)
            {
                throw new Exception(ErrorStatus.FilerError, refused.Message);
            }
        }

        /// <summary>Gets the names of the visual styles.</summary>
        /// <returns>The names.</returns>
        public StringCollection GetVisualStyleList()
        {
            var names = new StringCollection();

            foreach (string name in Drawing.GetVisualStyleList())
            {
                names.Add(name);
            }

            return names;
        }

        // ---- Copies ----

        /// <summary>
        /// Copies entities into a block of this drawing, each with its extension dictionary's data, and notes each and its
        /// copy.
        /// </summary>
        /// <param name="identifiers">The entities.</param>
        /// <param name="id">The block the copies go into.</param>
        /// <param name="mapping">Where the pairs are noted.</param>
        /// <param name="deferTranslation">Ignored: what a copy points at is not translated in one drawing.</param>
        public void DeepCloneObjects(
            ObjectIdCollection identifiers,
            ObjectId id,
            IdMapping mapping,
            bool deferTranslation
        )
        {
            ArgumentNullException.ThrowIfNull(identifiers);
            ArgumentNullException.ThrowIfNull(mapping);
            // As AutoCAD 2021, a table takes no deep clone.
            if (
                !id.IsNull
                && ReferenceEquals(id.Database, this)
                && Find(id.Number) is DxfDBObject table
                && (
                    table.Handle == Drawing.BlockTable.Handle
                    || table.Handle == Drawing.LayerTable.Handle
                    || table.Handle == Drawing.LinetypeTable.Handle
                    || table.Handle == Drawing.TextStyleTable.Handle
                    || table.Handle == Drawing.DimStyleTable.Handle
                )
            )
            {
                throw new Exception(ErrorStatus.InvalidOwnerObject);
            }

            DxfBlockTableRecord owner = Named<DxfBlockTableRecord>(id);
            var originals = new List<(ObjectId Id, DxfEntity Entity)>(identifiers.Count);

            foreach (ObjectId one in identifiers)
            {
                originals.Add((one, Named<DxfEntity>(one)));
            }

            mapping.OriginalDatabase = this;
            mapping.DestinationDatabase = this;
            mapping.DeepCloneContext = DeepCloneType.Objects;
            var copies = new List<DxfEntity>(originals.Count);
            var renamed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            TellDeepCloneBegins(mapping);
            OnOwner(() =>
            {
                // One step for them all, also where no transaction is open: the copies are then closed, as AutoCAD's are.
                CadDocument.CadOpenLevel together = _document?.OpenForEdit("Database");
                bool done = false;
                _deepCopying = true;

                try
                {
                    foreach ((ObjectId one, DxfEntity original) in originals)
                    {
                        DxfEntity copy = null;
                        Entity wrapper = null;

                        DBObject Cloned()
                        {
                            Refusals.Run(() => copy = original.Clone());
                            wrapper = (Entity)DBObject.Detached(copy);
                            Append(owner, wrapper);
                            CadEntityCopy.KeepExtension(copy, original);
                            DeepCopied(wrapper.ObjectId.Number);
                            mapping.Add(new IdPair(one, wrapper.ObjectId, true, true, true));
                            return wrapper;
                        }

                        var source = (Entity)Wrap(one.Number, original);

                        if (Overruled.First<ObjectOverrule>(source) is { } first)
                        {
                            source.IsReadEnabled = true;
                            var into = Wrap(id.Number, owner);
                            OwnOf<Func<DBObject>>.With(source, Cloned, () =>
                                first.DeepClone(source, into, mapping, true)
                            );

                            // Nothing is copied where the base was not called.
                            if (copy == null)
                            {
                                continue;
                            }
                        }
                        else
                        {
                            Cloned();
                        }

                        if (original is DxfBlockReference insert && copy is DxfBlockReference made)
                        {
                            foreach (var (from, to) in insert.AttributeCollection.Zip(made.AttributeCollection))
                            {
                                mapping.Add(new IdPair(IdOf(from), IdOf(to), true, false, true));
                            }
                        }
                        copies.Add(copy);
                        renamed[original.Handle] = copy.Handle;

                        if (wrapper.OpenedByItself)
                        {
                            TransactionManager.Close(wrapper, true);
                        }
                    }

                    // A copy of an associative array is an array of its own, as AutoCAD 2021 makes it.
                    CadArrays.ReassociateCopies(
                        Drawing,
                        owner,
                        originals.Select(o => (DxfEntity)o.Entity).ToList(),
                        copies
                    );

                    // As AutoCAD 2021: what a copy names among the objects copied, it names the copy of.
                    Refusals.Run(() => copies.ForEach(copy => PointAtCopies(copy, renamed)));
                    TellTranslation(mapping);
                    together?.Commit();
                    together = null;
                    TellDeepCloneEnded();
                    done = true;
                }
                finally
                {
                    _deepCopying = false;
                    together?.Abort();

                    if (!done)
                    {
                        TellDeepCloneAborted();
                    }
                }
            });
        }

        private static void PointAtCopies(DxfEntity copy, Dictionary<string, string> renamed)
        {
            if (Renamed(copy.XData, renamed, code => code == 1005) is List<DxfTypedValue> data)
            {
                copy.XData = data;
            }

            var dictionaries = new Stack<DxfDBDictionary>();

            if (copy.ExtensionDictionary is DxfDBDictionary extension)
            {
                dictionaries.Push(extension);
            }

            while (dictionaries.Count > 0)
            {
                foreach (DxfDBDictionaryEntry entry in dictionaries.Pop())
                {
                    if (entry.Value is DxfDBDictionary held)
                    {
                        dictionaries.Push(held);
                    }
                    else if (
                        entry.Value is DxfXrecord record
                        && Renamed(record.Data, renamed, code => code is (>= 330 and <= 369) or 1005)
                            is List<DxfTypedValue> values
                    )
                    {
                        record.Data = values;
                    }
                }
            }
        }

        // The groups with the handles of the copied objects put for those of the originals; null where none is named.
        private static List<DxfTypedValue> Renamed(
            IReadOnlyList<DxfTypedValue> groups,
            Dictionary<string, string> renamed,
            Func<int, bool> holds
        )
        {
            List<DxfTypedValue> changed = null;

            for (int i = 0; i < (groups?.Count ?? 0); i++)
            {
                if (holds(groups[i].TypeCode) && renamed.TryGetValue(groups[i].Value.Trim(), out string to))
                {
                    changed ??= groups.ToList();
                    changed[i] = new DxfTypedValue(groups[i].TypeCode, to);
                }
            }

            return changed;
        }

        // ---- Undo ----

        /// <summary>Gets whether a change can be taken back: true of the drawing of a document.</summary>
        public bool UndoRecording => _document != null;

        /// <summary>
        /// Turns off, or on, the recording of changes of a drawing opened in the background: with it on, a transaction
        /// aborted takes back what it wrote.
        /// </summary>
        /// <param name="disable">True to record nothing.</param>
        public void DisableUndoRecording(bool disable)
        {
            if (InDocument)
            {
                if (disable)
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "A document's drawing always records.");
                }

                return;
            }

            if (TransactionManager.NumberOfActiveTransactions > 0)
            {
                throw new Exception(
                    ErrorStatus.NotImplementedYet,
                    "Recording is not turned while a transaction is open."
                );
            }

            if (!disable && _document == null)
            {
                _document = CadDocument.From(Drawing);
                _recording = true;
                _own = null;
            }
            else if (disable && _document != null)
            {
                _own = _document.Database;
                _document = null;
                _recording = false;
            }
        }

        // ---- Files ----

        /// <summary>Gets or sets how the drawing is protected when saved; none, as OpenCAD2D writes no password.</summary>
        public SecurityParameters SecurityParameters
        {
            get => _security;
            set =>
                _security =
                    value == null
                        ? null
                        : throw new Exception(ErrorStatus.NotImplementedYet, "A drawing is not saved with a password.");
        }

        /// <summary>Gets the path of the file read; empty for none.</summary>
        public string OriginalFileName => InDocument ? Filename : _filename;

        /// <summary>Gets the version of the file read; that of a new drawing where none was.</summary>
        public DwgVersion OriginalFileVersion =>
            _openedAs != DwgVersion.MC0To0 ? _openedAs : VersionOf(Drawing.Version);

        /// <summary>Gets <see cref="OriginalFileVersion"/>: the version the file was saved by.</summary>
        public DwgVersion OriginalFileSavedByVersion => OriginalFileVersion;

        /// <summary>Gets the maintenance release of the file the drawing was read from.</summary>
        public MaintenanceReleaseVersion OriginalFileSavedByMaintenanceVersion => OriginalFileMaintenanceVersion;

        /// <summary>Gets false: a tool is handed no drawing that is being taken down.</summary>
        public bool IsBeingDestroyed => false;

        /// <summary>Gets false: a drawing here is no embedded reference's.</summary>
        public bool IsEmr => false;

        /// <summary>Gets the version the drawing was last saved as here; MC0To0 before it is.</summary>
        public DwgVersion LastSavedAsVersion => _savedAs;

        /// <summary>Gets the maintenance release of the file read.</summary>
        public MaintenanceReleaseVersion OriginalFileMaintenanceVersion =>
            (MaintenanceReleaseVersion)Drawing.OriginalFileMaintenanceVersion;

        /// <summary>Gets the maintenance release the drawing was last saved as.</summary>
        public MaintenanceReleaseVersion LastSavedAsMaintenanceVersion =>
            (MaintenanceReleaseVersion)Drawing.LastSavedAsMaintenanceVersion;

        private static DwgVersion VersionOf(string version) =>
            version switch
            {
                "AC1009" => DwgVersion.AC1009,
                "AC1012" => DwgVersion.AC1012,
                "AC1014" => DwgVersion.AC1014,
                "AC1015" => DwgVersion.AC1015,
                "AC1018" => DwgVersion.AC1800,
                "AC1021" => DwgVersion.AC1021,
                "AC1024" => DwgVersion.AC1024,
                "AC1027" => DwgVersion.AC1027,
                "AC1032" => DwgVersion.AC1032,
                _ => DwgVersion.Unknown,
            };

        private void Saved(string version)
        {
            _savedAs = VersionOf(version);
        }

        /// <summary>Gets the versions <see cref="SaveAs(string, DwgVersion)"/> writes.</summary>
        /// <returns>The versions.</returns>
        public DwgVersion[] GetSupportedSaveVersions() =>
            new[]
            {
                DwgVersion.AC1032,
                DwgVersion.AC1027,
                DwgVersion.AC1024,
                DwgVersion.AC1021,
                DwgVersion.AC1800,
                DwgVersion.AC1015,
            };

        /// <summary>Gets the versions DXF is written as.</summary>
        /// <returns>The versions.</returns>
        public DwgVersion[] GetSupportedDxfOutVersions() =>
            new[]
            {
                DwgVersion.AC1032,
                DwgVersion.AC1027,
                DwgVersion.AC1024,
                DwgVersion.AC1021,
                DwgVersion.AC1800,
                DwgVersion.AC1015,
                DwgVersion.AC1009,
            };

        /// <summary>Refused (eFileInternalErr), as AutoCAD 2021 refuses it: <see cref="SaveAs(string, DwgVersion)"/> saves.</summary>
        public void Save() => throw new Exception(ErrorStatus.FileInternalErr);

        /// <summary>Writes the drawing as a DWG.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="security">Null: a drawing is not saved with a password.</param>
        public void SaveAs(string fileName, SecurityParameters security)
        {
            SecurityParameters = security;
            SaveAs(fileName, DwgVersion.Current);
        }

        /// <summary>Writes the drawing as a DWG.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="bBakAndRename">Whether a file there is kept as a .bak first.</param>
        /// <param name="version">The version.</param>
        /// <param name="security">Null: a drawing is not saved with a password.</param>
        public void SaveAs(string fileName, bool bBakAndRename, DwgVersion version, SecurityParameters security)
        {
            ArgumentException.ThrowIfNullOrEmpty(fileName);
            SecurityParameters = security;

            if (bBakAndRename && File.Exists(fileName))
            {
                try
                {
                    File.Copy(fileName, Path.ChangeExtension(fileName, ".bak"), true);
                }
                catch (System.Exception refused) when (refused is IOException || refused is UnauthorizedAccessException)
                {
                    throw new Exception(ErrorStatus.FilerError, refused.Message);
                }
            }

            SaveAs(fileName, version);
        }

        /// <summary>Writes the drawing as a DXF of a version.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="precision">0 to 16; every digit is written whatever is asked.</param>
        /// <param name="version">R12, or R2000 to 2018.</param>
        public void DxfOut(string fileName, int precision, DwgVersion version)
        {
            ArgumentException.ThrowIfNullOrEmpty(fileName);

            if (precision > 16)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            string named = version switch
            {
                DwgVersion.AC1009 => "AC1009",
                DwgVersion.AC1012 => "AC1012",
                DwgVersion.AC1015 => "AC1015",
                DwgVersion.AC1800 => "AC1018",
                DwgVersion.AC1021 => "AC1021",
                DwgVersion.AC1024 => "AC1024",
                DwgVersion.AC1027 => "AC1027",
                DwgVersion.AC1032 => "AC1032",
                _ => throw new Exception(ErrorStatus.InvalidInput, "A DXF is written as R12 to 2018."),
            };

            try
            {
                Exchanging(true, () => OnOwner(() =>
                    {
                        // The drawing shown keeps its UCS and tiles beside it until it is saved: they are saved with it.
                        using IDisposable readied = InDocument ? _document.ReadiedForCopy() : null;
                        CadDrawingFile.WriteAtomically(
                            fileName,
                            temporary => Refusals.Run(() => Drawing.Save(temporary, named)),
                            false
                        );
                    }));
            }
            catch (System.Exception refused) when (refused is IOException || refused is UnauthorizedAccessException)
            {
                throw new Exception(ErrorStatus.FilerError, refused.Message);
            }
        }

        /// <summary>Writes the drawing as a DXF of the newest version.</summary>
        /// <param name="fileName">The file.</param>
        /// <param name="precision">0 to 16; every digit is written whatever is asked.</param>
        /// <param name="saveThumbnailImage">Ignored: no picture is written.</param>
        public void DxfOut(string fileName, int precision, bool saveThumbnailImage) =>
            DxfOut(fileName, precision, DwgVersion.Current);
    }
}
