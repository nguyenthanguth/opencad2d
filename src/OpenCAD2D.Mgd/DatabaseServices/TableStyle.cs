using System;
using System.Collections;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A table style, as AutoCAD's <c>TableStyle</c>, kept in the drawing's dictionary ACAD_TABLESTYLE by its name. Its
    /// cell styles are <c>_TITLE</c>, <c>_HEADER</c> and <c>_DATA</c>: a new style writes a title 0.25 high and headers and
    /// data 0.18 high, its margins 0.06. A style put into a drawing with <see cref="PostTableStyleToDatabase"/> is added to
    /// the transaction with <c>AddNewlyCreatedDBObject</c>; the tables of a style that was written are drawn anew as it is
    /// committed.
    /// </summary>
    public class TableStyle : DBObject
    {
        /// <summary>Makes a style, in no drawing: <see cref="PostTableStyleToDatabase"/> puts it in one.</summary>
        public TableStyle()
            : base(Wrapping.Made(AsAutoCad)) { }

        // The text heights and margins of a new style of AutoCAD 2021; the library's own are those of a metric drawing.
        private static DxfTableStyle AsAutoCad()
        {
            var style = new DxfTableStyle { HorizontalCellMargin = 0.06, VerticalCellMargin = 0.06 };
            style.SetTextHeight(0.25, DxfRowType.TitleRow);
            style.SetTextHeight(0.18, DxfRowType.HeaderRow | DxfRowType.DataRow);
            return style;
        }

        internal TableStyle(Database database, ulong handle)
            : base(database, handle) { }

        // A style of the library's, in no drawing yet.
        internal TableStyle(DxfTableStyle made)
            : base(made) { }

        private DxfTableStyle Style => (DxfTableStyle)Dxf;

        private void Edit(Action<DxfTableStyle> write) => Change<DxfTableStyle>(write);

        // ---- The style ----

        /// <summary>Gets or sets the name, which the dictionary of styles keeps.</summary>
        /// <exception cref="Runtime.Exception">eOwnerNotSet for a style in no drawing.</exception>
        public virtual string Name
        {
            get => Home == null ? throw new Exception(ErrorStatus.OwnerNotSet) : Style.Name ?? string.Empty;
            set
            {
                if (Home == null)
                {
                    throw new Exception(ErrorStatus.OwnerNotSet);
                }

                if (string.IsNullOrEmpty(value))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                string now = Name;
                using Transaction tr = Home.TransactionManager.StartOpenCloseTransaction();
                ((DBDictionary)tr.GetObject(Home.TableStyleDictionaryId, OpenMode.ForWrite)).SetName(now, value);
                tr.Commit();
            }
        }

        /// <summary>Puts the style into a drawing under a name.</summary>
        /// <param name="databasePointer">The drawing.</param>
        /// <param name="styleName">The name.</param>
        /// <returns>The style's id.</returns>
        /// <exception cref="Runtime.Exception">eDuplicateKey for a name in use.</exception>
        public virtual ObjectId PostTableStyleToDatabase(Database databasePointer, string styleName)
        {
            ArgumentNullException.ThrowIfNull(databasePointer);
            return databasePointer.PostStyle(
                () => databasePointer.TableStyleDictionaryId,
                "ACAD_TABLESTYLE",
                this,
                styleName
            );
        }

        /// <summary>Gets or sets what the style is for.</summary>
        public virtual string Description
        {
            get => Style.Description ?? string.Empty;
            set => Edit(s => s.Description = value ?? string.Empty);
        }

        /// <summary>Gets or sets which way the rows of its tables run: NotSet downwards, LeftToRight upwards.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for another direction.</exception>
        public virtual FlowDirection FlowDirection
        {
            get => Table.Flow(Style.FlowDirection);
            set
            {
                DxfFlowDirection flow = Table.Flow(value);
                Edit(s => s.FlowDirection = flow);
            }
        }

        /// <summary>Gets or sets the space between a cell's left and right lines and its content, in every cell style.</summary>
        public virtual double HorizontalCellMargin
        {
            get => Style.HorizontalCellMargin;
            set => Edit(s => s.HorizontalCellMargin = value);
        }

        /// <summary>Gets or sets the space between a cell's top and bottom lines and its content, in every cell style.</summary>
        public virtual double VerticalCellMargin
        {
            get => Style.VerticalCellMargin;
            set => Edit(s => s.VerticalCellMargin = value);
        }

        /// <summary>Gets or sets whether the tables of the style have no title row.</summary>
        public virtual bool IsTitleSuppressed
        {
            get => Style.IsTitleSuppressed;
            set => Edit(s => s.IsTitleSuppressed = value);
        }

        /// <summary>Gets or sets whether the tables of the style have no header row.</summary>
        public virtual bool IsHeaderSuppressed
        {
            get => Style.IsHeaderSuppressed;
            set => Edit(s => s.IsHeaderSuppressed = value);
        }

        /// <summary>Gets the names of the cell styles.</summary>
        public virtual ArrayList CellStyles =>
            new ArrayList(Wrapping.Made(() => Style.GetCellStyleNames()).Select(AsAutoCadName).ToArray());

        // The library names the three cell styles Title, Header and Data; AutoCAD's tools _TITLE, _HEADER and _DATA.
        internal static string AsAutoCadName(string name) =>
            name is "Title" or "Header" or "Data" ? "_" + name.ToUpperInvariant() : name;

        private bool Has(string styleName) =>
            Style
                .GetCellStyleNames()
                .Any(n => string.Equals(AsAutoCadName(n), styleName, StringComparison.OrdinalIgnoreCase));

        // The kind of row a cell style of AutoCAD's own is for; a name of no cell style reads as data, as AutoCAD 2021.
        private static DxfRowType RowOf(string styleName) =>
            string.Equals(styleName, "_TITLE", StringComparison.OrdinalIgnoreCase) ? DxfRowType.TitleRow
            : string.Equals(styleName, "_HEADER", StringComparison.OrdinalIgnoreCase) ? DxfRowType.HeaderRow
            : DxfRowType.DataRow;

        // A write by a cell style's name is of one of the three: the others the library reads and does not write.
        private DxfRowType Written(string styleName)
        {
            if (
                RowOf(styleName) != DxfRowType.DataRow
                || string.Equals(styleName, "_DATA", StringComparison.OrdinalIgnoreCase)
            )
            {
                return RowOf(styleName);
            }

            throw new Exception(Has(styleName) ? ErrorStatus.NotImplementedYet : ErrorStatus.KeyNotFound);
        }

        private TValue Read<TValue>(Func<DxfTableStyle, TValue> read) => Wrapping.Made(() => read(Style));

        // Kinds of rows taken together, 1 to 7: AutoCAD 2021 refuses none, and bits of no kind.
        private static DxfRowType Kinds(int rowTypes) =>
            rowTypes is > 0 and < 8 ? (DxfRowType)rowTypes : throw new Exception(ErrorStatus.InvalidInput);

        private static DxfRowType One(RowType rowType) => (DxfRowType)(int)rowType;

        // ---- Text ----

        /// <summary>Gets the text height of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The height.</returns>
        public virtual double TextHeight(RowType rowType) => Read(s => s.TextHeight(One(rowType)));

        /// <summary>Gets the text height of a cell style.</summary>
        /// <param name="cellStyle">_TITLE, _HEADER or _DATA.</param>
        /// <returns>The height.</returns>
        public double TextHeight(string cellStyle) => Read(s => s.TextHeight(RowOf(cellStyle)));

        /// <summary>Sets the text height of the rows of the kinds given.</summary>
        /// <param name="height">The height, above 0.</param>
        /// <param name="rowTypes">The kinds, as <see cref="RowType"/> taken together.</param>
        public virtual void SetTextHeight(double height, int rowTypes) =>
            Edit(s => s.SetTextHeight(height, Kinds(rowTypes)));

        /// <summary>Sets the text height of a cell style.</summary>
        /// <param name="value">The height, above 0.</param>
        /// <param name="cellStyle">_TITLE, _HEADER or _DATA.</param>
        /// <exception cref="Runtime.Exception">eKeyNotFound for a name of no cell style, eInvalidInput for a height of 0.</exception>
        public void SetTextHeight(double value, string cellStyle)
        {
            DxfRowType kind = Written(cellStyle);
            Edit(s => s.SetTextHeight(value, kind));
        }

        /// <summary>Gets the text style of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The style, or the null id.</returns>
        public virtual ObjectId TextStyle(RowType rowType) => TextStyleNamed(Read(s => s.TextStyleName(One(rowType))));

        /// <summary>Gets the text style of a cell style.</summary>
        /// <param name="styleName">_TITLE, _HEADER or _DATA.</param>
        /// <returns>The style, or the null id.</returns>
        public virtual ObjectId TextStyle(string styleName) =>
            TextStyleNamed(Read(s => s.TextStyleName(RowOf(styleName))));

        private ObjectId TextStyleNamed(string name)
        {
            Database drawing = Home ?? HostApplicationServices.WorkingDatabase;
            return drawing != null && !string.IsNullOrEmpty(name) && drawing.Drawing.TextStyleTable.Has(name)
                ? drawing.IdOf(drawing.Drawing.TextStyleTable[name])
                : ObjectId.Null;
        }

        private void PutTextStyle(ObjectId id, DxfRowType rowTypes)
        {
            DxfTextStyleTableRecord record = Wrapping.Record<DxfTextStyleTableRecord>(id, Home)
                ?? throw new Exception(ErrorStatus.NullObjectId);
            Edit(s => s.SetTextStyle(record.Name, rowTypes));
        }

        /// <summary>Sets the text style of the rows of the kinds given.</summary>
        /// <param name="id">The text style.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetTextStyle(ObjectId id, int rowTypes) => PutTextStyle(id, Kinds(rowTypes));

        /// <summary>Sets the text style of a cell style.</summary>
        /// <param name="id">The text style.</param>
        /// <param name="styleName">_TITLE, _HEADER or _DATA.</param>
        public virtual void SetTextStyle(ObjectId id, string styleName) => PutTextStyle(id, Written(styleName));

        // ---- Where the content stands, and colours ----

        /// <summary>Gets the alignment of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The place.</returns>
        public virtual CellAlignment Alignment(RowType rowType) =>
            (CellAlignment)(int)Read(s => s.Alignment(One(rowType)));

        /// <summary>Sets the alignment of the rows of the kinds given.</summary>
        /// <param name="alignment">The place.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetAlignment(CellAlignment alignment, int rowTypes) =>
            Edit(s => s.SetAlignment((DxfCellAlignment)(int)alignment, Kinds(rowTypes)));

        /// <summary>Gets the text colour of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The colour.</returns>
        public virtual Color Color(RowType rowType) => Colors.Color.Of(Read(s => s.Color(One(rowType))));

        /// <summary>Sets the text colour of the rows of the kinds given.</summary>
        /// <param name="color">The colour.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetColor(Color color, int rowTypes)
        {
            ArgumentNullException.ThrowIfNull(color);
            DxfColor colour = color.ToDxf();
            Edit(s => s.SetColor(colour, Kinds(rowTypes)));
        }

        /// <summary>Gets the background colour of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The colour.</returns>
        public virtual Color BackgroundColor(RowType rowType) =>
            Colors.Color.Of(Read(s => s.BackgroundColor(One(rowType))));

        /// <summary>Sets the background colour of the rows of the kinds given.</summary>
        /// <param name="color">The colour.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetBackgroundColor(Color color, int rowTypes)
        {
            ArgumentNullException.ThrowIfNull(color);
            DxfColor colour = color.ToDxf();
            Edit(s => s.SetBackgroundColor(colour, Kinds(rowTypes)));
        }

        /// <summary>Gets whether the rows of a kind have no background colour.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>True where they have none.</returns>
        public virtual bool IsBackgroundColorNone(RowType rowType) => Read(s => s.IsBackgroundColorNone(One(rowType)));

        /// <summary>Takes the background colour of the rows of the kinds given away, or gives it back.</summary>
        /// <param name="value">True for none.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetBackgroundColorNone(bool value, int rowTypes) =>
            Edit(s => s.SetBackgroundColorNone(value, Kinds(rowTypes)));

        // ---- Lines ----

        /// <summary>Gets the weight of a line of the rows of a kind.</summary>
        /// <param name="gridLineType">The line.</param>
        /// <param name="rowType">The kind.</param>
        /// <returns>The weight.</returns>
        public virtual LineWeight GridLineWeight(GridLineType gridLineType, RowType rowType) =>
            (LineWeight)(int)Read(s => s.GridLineWeight((DxfGridLineType)(int)gridLineType, One(rowType)));

        /// <summary>Sets the weight of lines of the rows of the kinds given.</summary>
        /// <param name="lineWeight">The weight.</param>
        /// <param name="gridLineTypes">The lines, as <see cref="GridLineType"/> taken together.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetGridLineWeight(LineWeight lineWeight, int gridLineTypes, int rowTypes) =>
            Edit(s =>
                s.SetGridLineWeight((DxfLineWeight)(int)lineWeight, (DxfGridLineType)gridLineTypes, Kinds(rowTypes))
            );

        /// <summary>Gets whether a line of the rows of a kind shows.</summary>
        /// <param name="gridLineType">The line.</param>
        /// <param name="rowType">The kind.</param>
        /// <returns>True where it shows.</returns>
        public virtual bool GridVisibility(GridLineType gridLineType, RowType rowType) =>
            Read(s => s.GridVisibility((DxfGridLineType)(int)gridLineType, One(rowType)));

        /// <summary>Shows or hides lines of the rows of the kinds given.</summary>
        /// <param name="visible">True to show.</param>
        /// <param name="gridLineTypes">The lines.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetGridVisibility(bool visible, int gridLineTypes, int rowTypes) =>
            Edit(s => s.SetGridVisibility(visible, (DxfGridLineType)gridLineTypes, Kinds(rowTypes)));

        /// <summary>Gets the colour of a line of the rows of a kind.</summary>
        /// <param name="gridLineType">The line.</param>
        /// <param name="rowType">The kind.</param>
        /// <returns>The colour.</returns>
        public virtual Color GridColor(GridLineType gridLineType, RowType rowType) =>
            Colors.Color.Of(Read(s => s.GridColor((DxfGridLineType)(int)gridLineType, One(rowType))));

        /// <summary>Sets the colour of lines of the rows of the kinds given.</summary>
        /// <param name="color">The colour.</param>
        /// <param name="gridLineTypes">The lines.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetGridColor(Color color, int gridLineTypes, int rowTypes)
        {
            ArgumentNullException.ThrowIfNull(color);
            DxfColor colour = color.ToDxf();
            Edit(s => s.SetGridColor(colour, (DxfGridLineType)gridLineTypes, Kinds(rowTypes)));
        }

        // ---- Margins and data ----

        /// <summary>Gets a margin of a cell style.</summary>
        /// <param name="cellMargin">The side.</param>
        /// <param name="styleName">The cell style.</param>
        /// <returns>The margin; 0 for a name of no cell style, as AutoCAD 2021.</returns>
        public virtual double Margin(CellMargins cellMargin, string styleName)
        {
            var side = (DxfCellMargins)((int)cellMargin & -(int)cellMargin);
            return side != 0 && Has(styleName) ? Read(t => t.Margin(side, LibraryName(RowOf(styleName)))) : 0.0;
        }

        /// <summary>Sets margins of a cell style; the left and top of the data's are the style's own margins too.</summary>
        /// <param name="cellMargin">The sides.</param>
        /// <param name="margin">The margin, 0 or more.</param>
        /// <param name="styleName">_TITLE, _HEADER or _DATA.</param>
        /// <exception cref="Runtime.Exception">
        /// eKeyNotFound for a name of no cell style, eInvalidInput for a margin below 0 or a style in no drawing.
        /// </exception>
        public virtual void SetMargin(CellMargins cellMargin, double margin, string styleName)
        {
            DxfRowType kind = Written(styleName);
            Edit(t => t.SetMargin((DxfCellMargins)(int)cellMargin, margin, LibraryName(kind)));
        }

        private static string LibraryName(DxfRowType kind) =>
            kind == DxfRowType.TitleRow ? "Title"
            : kind == DxfRowType.HeaderRow ? "Header"
            : "Data";

        /// <summary>Gets the type of the data of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The type.</returns>
        public virtual DataType DataType(RowType rowType) =>
            (DataType)(int)Read(s => s.DataType(One(rowType)).DataType);

        /// <summary>Gets the unit of the data of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The unit.</returns>
        public virtual UnitType UnitType(RowType rowType) =>
            (UnitType)(int)Read(s => s.DataType(One(rowType)).UnitType);

        /// <summary>Sets the type of the data of the rows of the kinds given, and its unit.</summary>
        /// <param name="nDataType">The type.</param>
        /// <param name="nUnitType">The unit.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetDataType(DataType nDataType, UnitType nUnitType, RowType rowTypes) =>
            Edit(s => s.SetDataType((DxfDataType)(int)nDataType, (DxfUnitType)(int)nUnitType, One(rowTypes)));

        /// <summary>Gets the format of the data of the rows of a kind.</summary>
        /// <param name="rowType">The kind.</param>
        /// <returns>The format.</returns>
        public virtual string Format(RowType rowType) => Read(s => s.Format(One(rowType))) ?? string.Empty;

        /// <summary>Sets the format of the data of the rows of the kinds given.</summary>
        /// <param name="pFormat">The format.</param>
        /// <param name="rowTypes">The kinds.</param>
        public virtual void SetFormat(string pFormat, RowType rowTypes) =>
            Edit(s => s.SetFormat(pFormat ?? string.Empty, One(rowTypes)));

        // ---- Its tables ----

        // Committed with what was written: the tables of the style are drawn anew, as AutoCAD 2021.
        private protected override void Closing()
        {
            if (Home == null || IsErased || !IsChanged)
            {
                return;
            }

            DxfTableStyle style = Style;

            // In the order of the handles: what is drawn takes handles and block names in this order.
            DxfTable[] tables = Home
                .Drawing.BlockTable.Where(b => !b.IsErased)
                .SelectMany(b => b.OfType<DxfTable>())
                .Where(t => !t.IsErased && ReferenceEquals(t.TableStyle, style))
                .OrderBy(t => Home.IdOf(t).Number)
                .ToArray();

            foreach (DxfTable table in tables)
            {
                Table.Draw(Home, table);
            }
        }
    }
}
