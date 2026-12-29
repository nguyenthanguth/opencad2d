using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    // The data links of cells. A cell with none answers the null id and a range of -1, as AutoCAD 2021.
    public partial class Table
    {
        private DxfDataLink LinkRecord(ObjectId id) =>
            id.IsNull || Home == null || !ReferenceEquals(id.Database, Home)
                ? throw new Exception(ErrorStatus.InvalidInput)
                : Home.Find(id.Number) as DxfDataLink ?? throw new Exception(ErrorStatus.NotThatKindOfClass);

        private ObjectIdCollection Ids(IEnumerable<DxfDataLink> links) =>
            new ObjectIdCollection(links.Select(Home.IdOf).OrderBy(id => id.Number).ToArray());

        internal ObjectId LinkOf(int row, int column)
        {
            DxfDataLink link = In(row, column) && Home != null ? Data.GetDataLink(row, column) : null;
            return link == null ? ObjectId.Null : Home.IdOf(link);
        }

        internal CellRange LinkRangeOf(int row, int column)
        {
            DxfCellRange range =
                In(row, column) && Home != null && Data.GetDataLink(row, column) != null
                    ? Wrapping.Made(() => Data.GetDataLinkRange(row, column))
                    : null;
            return range == null
                ? CellRange.Create(this, -1, -1, -1, -1)
                : CellRange.Create(this, range.TopRow, range.LeftColumn, range.BottomRow, range.RightColumn);
        }

        internal ObjectIdCollection LinksOf(CellRange range)
        {
            if (Home == null)
            {
                return new ObjectIdCollection();
            }

            DxfCellRange cells = range.ToDxf();
            return Ids(Wrapping.Made(() => Data.GetDataLink(cells)));
        }

        // Puts a link on cells and, where it is asked to, fills them from its source. The link stays where the source is
        // not there, and the download says so.
        internal void PutLink(int top, int left, int bottom, int right, ObjectId linkId, bool update)
        {
            DxfDataLink link = LinkRecord(linkId);
            var cells = new DxfCellRange(top, left, bottom, right);
            Edit(t =>
            {
                Home.Changing(link);
                t.SetDataLink(cells, link);
            });

            if (update)
            {
                Home.Download(UpdateDirection.SourceToData, new[] { link });
            }
        }

        internal void DropLink(int row, int column)
        {
            DxfDataLink link = (In(row, column) && Home != null ? Data.GetDataLink(row, column) : null)
                ?? throw new Exception(ErrorStatus.InvalidInput);
            Edit(t =>
            {
                Home.Changing(link);
                t.RemoveDataLink(row, column);
            });
        }

        internal void Download(int row, int column, UpdateDirection direction)
        {
            RequireWrite();

            if (In(row, column) && Home != null && Data.GetDataLink(row, column) is { } link)
            {
                Home.Download(direction, new[] { link });
            }
        }

        /// <summary>Gets the data link of a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The link, or the null id.</returns>
        [Obsolete("Use Cells[row, column].DataLink.")]
        public virtual ObjectId GetDataLink(int row, int column) => LinkOf(row, column);

        /// <summary>Gets the data links of the cells of a range.</summary>
        /// <param name="range">The range.</param>
        /// <returns>The links.</returns>
        [Obsolete("Use CellRange.GetDataLink.")]
        public virtual ObjectIdCollection GetDataLink(CellRange range)
        {
            ArgumentNullException.ThrowIfNull(range);
            return LinksOf(range);
        }

        /// <summary>Gets the data links of the table.</summary>
        /// <returns>The links.</returns>
        public virtual ObjectIdCollection GetDataLink() =>
            Home == null ? new ObjectIdCollection() : Ids(Wrapping.Made(() => Data.GetDataLink()));

        /// <summary>Gets the cells the link of a cell fills; a range of -1 where the cell has none.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <returns>The range.</returns>
        [Obsolete("Use Cells[row, column].GetDataLinkRange.")]
        public virtual CellRange GetDataLinkRange(int row, int column) => LinkRangeOf(row, column);

        /// <summary>Puts a data link on a cell.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="dataLinkId">The link.</param>
        /// <param name="bUpdate">True to fill the cells from the source.</param>
        /// <exception cref="Runtime.Exception">
        /// eInvalidInput for no id, eDataLinkSourceNotFound where the source cannot be read; the link is made all the same.
        /// </exception>
        [Obsolete("Use Cells[row, column].DataLink.")]
        public virtual void SetDataLink(int row, int column, ObjectId dataLinkId, bool bUpdate) =>
            PutLink(row, column, row, column, dataLinkId, bUpdate);

        /// <summary>Puts a data link on the cells of a range.</summary>
        /// <param name="range">The range.</param>
        /// <param name="dataLinkId">The link.</param>
        /// <param name="bUpdate">True to fill the cells from the source.</param>
        [Obsolete("Use CellRange.SetDataLink.")]
        public virtual void SetDataLink(CellRange range, ObjectId dataLinkId, bool bUpdate)
        {
            ArgumentNullException.ThrowIfNull(range);
            PutLink(range.TopRow, range.LeftColumn, range.BottomRow, range.RightColumn, dataLinkId, bUpdate);
        }

        /// <summary>Takes the data link of a cell off the cells it fills.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput where the cell has no link.</exception>
        [Obsolete("Use Cells[row, column].RemoveDataLink.")]
        public virtual void RemoveDataLink(int row, int column) => DropLink(row, column);

        /// <summary>Takes every data link off the table's cells.</summary>
        public virtual void RemoveDataLink()
        {
            if (Home == null || Data.GetDataLink().Count == 0)
            {
                RequireWrite();
                return;
            }

            List<DxfDataLink> links = Data.GetDataLink().ToList();
            Edit(t =>
            {
                foreach (DxfDataLink link in links)
                {
                    Home.Changing(link);
                }

                t.RemoveDataLink();
            });
        }

        /// <summary>Reads the source of the link of a cell again into its tables.</summary>
        /// <param name="row">The row.</param>
        /// <param name="column">The column.</param>
        /// <param name="dir">SourceToData.</param>
        /// <param name="option">Not read.</param>
        [Obsolete("Use Cells[row, column].UpdateDataLink.")]
        public virtual void UpdateDataLink(int row, int column, UpdateDirection dir, UpdateOption option) =>
            Download(row, column, dir);

        /// <summary>Reads the sources of the table's data links again.</summary>
        /// <param name="dir">SourceToData.</param>
        /// <param name="option">Not read.</param>
        public virtual void UpdateDataLink(UpdateDirection dir, UpdateOption option)
        {
            RequireWrite();

            if (Home != null && Data.GetDataLink() is { Count: > 0 } links)
            {
                Home.Download(dir, links.ToList());
            }
        }
    }
}
