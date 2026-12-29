using GeometryHelper.Dxf;

namespace OpenCAD2D.DatabaseServices
{
    public sealed partial class DimStyleTable
    {
        // A style appended with no text style takes Standard, as AutoCAD 2021 gives a new record.
        private protected override void Put(SymbolTableRecord record)
        {
            base.Put(record);

            if (record is DimStyleTableRecord style && !style.TextStyleGiven)
            {
                Home.OnOwner(() =>
                {
                    var made = (DxfDimStyleTableRecord)style.Dxf;

                    if (made.Dimtxsty == null && Home.Drawing.TextStyleTable.Has("Standard"))
                    {
                        made.Dimtxsty = Home.Drawing.TextStyleTable["Standard"];
                    }
                });
            }
        }
    }

    public partial class DimStyleTableRecord
    {
        // The drawing of the ids given while the record is in no drawing.
        private Database _named;

        internal bool TextStyleGiven { get; private set; }

        private DxfDimStyleTableRecord Style => (DxfDimStyleTableRecord)Dxf;

        private Database Naming => Home ?? _named ?? HostApplicationServices.WorkingDatabase;

        internal void NamedIn(Database drawing)
        {
            _named = drawing;
            TextStyleGiven = true;
        }

        /// <summary>Gets whether a dimension drawn in the style would be drawn otherwise since it was opened.</summary>
        public bool IsModifiedForRecompute => IsNewObject || IsChanged;

        /// <summary>Gets or sets the text style of the words.</summary>
        public virtual ObjectId Dimtxsty
        {
            get
            {
                if (Home == null && !TextStyleGiven && Style.Dimtxsty == null)
                {
                    DxfDatabase working = Naming?.Drawing;
                    return working != null && working.TextStyleTable.Has("Standard")
                        ? Naming.IdOf(working.TextStyleTable["Standard"])
                        : ObjectId.Null;
                }

                return IdOf(Style.Dimtxsty);
            }
            set
            {
                Reference<DxfTextStyleTableRecord>(value, (s, record) => s.Dimtxsty = record);
                TextStyleGiven = true;
            }
        }

        /// <summary>Gets or sets the block of both arrowheads; the null id for the closed filled one.</summary>
        public ObjectId Dimblk
        {
            get => IdOf(Style.Dimblk);
            set => Reference<DxfBlockTableRecord>(value, (s, record) => s.Dimblk = record);
        }

        /// <summary>Gets or sets the block of the first arrowhead, where DIMSAH is on.</summary>
        public ObjectId Dimblk1
        {
            get => IdOf(Style.Dimblk1);
            set => Reference<DxfBlockTableRecord>(value, (s, record) => s.Dimblk1 = record);
        }

        /// <summary>Gets or sets the block of the second arrowhead, where DIMSAH is on.</summary>
        public ObjectId Dimblk2
        {
            get => IdOf(Style.Dimblk2);
            set => Reference<DxfBlockTableRecord>(value, (s, record) => s.Dimblk2 = record);
        }

        /// <summary>Gets or sets the block of the arrowhead of a leader.</summary>
        public virtual ObjectId Dimldrblk
        {
            get => IdOf(Style.Dimldrblk);
            set => Reference<DxfBlockTableRecord>(value, (s, record) => s.Dimldrblk = record);
        }

        /// <summary>Gets or sets the linetype of the dimension lines.</summary>
        public virtual ObjectId Dimltype
        {
            get => IdOf(Style.Dimltype);
            set => Reference<DxfLinetypeTableRecord>(value, (s, record) => s.Dimltype = record);
        }

        /// <summary>Gets or sets the linetype of the first extension line.</summary>
        public virtual ObjectId Dimltex1
        {
            get => IdOf(Style.Dimltex1);
            set => Reference<DxfLinetypeTableRecord>(value, (s, record) => s.Dimltex1 = record);
        }

        /// <summary>Gets or sets the linetype of the second extension line.</summary>
        public virtual ObjectId Dimltex2
        {
            get => IdOf(Style.Dimltex2);
            set => Reference<DxfLinetypeTableRecord>(value, (s, record) => s.Dimltex2 = record);
        }

        /// <summary>Gets the block an arrowhead is drawn with; the null id for the closed filled one.</summary>
        /// <param name="whichArrow">The arrowhead.</param>
        /// <returns>The block's id.</returns>
        public ObjectId GetArrowId(DimArrowFlag whichArrow) =>
            IdOf(Wrapping.Made(() => Style.GetArrow((DxfDimArrowFlag)whichArrow)));

        /// <summary>Gets or sets the words round the measurement, <c>&lt;&gt;</c> standing for it (DIMPOST).</summary>
        public virtual string Dimpost
        {
            get => Style.Dimpost ?? string.Empty;
            set => Change<DxfDimStyleTableRecord>(s => s.Dimpost = value ?? string.Empty);
        }

        /// <summary>Gets or sets the words round the measurement in other units, <c>[]</c> standing for it (DIMAPOST).</summary>
        public virtual string Dimapost
        {
            get => Style.Dimapost ?? string.Empty;
            set => Change<DxfDimStyleTableRecord>(s => s.Dimapost = value ?? string.Empty);
        }

        private ObjectId IdOf(DxfDBObject record) =>
            record == null ? ObjectId.Null : Naming?.IdOf(record) ?? ObjectId.Null;

        private void Reference<T>(ObjectId value, System.Action<DxfDimStyleTableRecord, T> write)
            where T : DxfDBObject
        {
            T record = Wrapping.Record<T>(value, Home);
            _named = value.Database ?? _named;
            Change<DxfDimStyleTableRecord>(s => write(s, record));
        }
    }
}
