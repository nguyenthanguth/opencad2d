using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A data link of a drawing, as AutoCAD's <c>DataLink</c>: where the cells of its tables come from, an Excel or CSV
    /// file. It is made by the DATALINK command; a tool reads it, renames it, puts it on cells and downloads it.
    /// </summary>
    public sealed class DataLink : DBObject
    {
        internal DataLink(Database database, ulong handle)
            : base(database, handle) { }

        private DxfDataLink Link => (DxfDataLink)Dxf;

        /// <summary>Gets or sets the name, which the dictionary of data links keeps.</summary>
        public string Name
        {
            get => Link.Name ?? string.Empty;
            set
            {
                if (string.IsNullOrEmpty(value))
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Change<DxfDataLink>(l => l.Name = value);
            }
        }

        /// <summary>Gets the words that describe the link.</summary>
        public string Description => Link.Description ?? string.Empty;

        /// <summary>Gets the words shown over the cells of the link.</summary>
        public string ToolTip => Link.ToolTip ?? string.Empty;

        /// <summary>Gets the file and the cells the data come from.</summary>
        public string ConnectionString => Link.ConnectionString ?? string.Empty;

        /// <summary>Gets the name of what reads the data: AcExcel.</summary>
        public string DataAdapterId => Link.DataAdapterId ?? string.Empty;

        /// <summary>Gets how the link keeps its data.</summary>
        public DataLinkOption DataLinkOption => (DataLinkOption)(int)Link.DataLinkOption;

        /// <summary>Gets what an update does, as flags.</summary>
        public int UpdateOption => Link.UpdateOption;

        /// <summary>Gets whether the link names a source.</summary>
        public bool IsValid => Link.IsValid;

        /// <summary>Gets the tables the link fills.</summary>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetTargets() =>
            new ObjectIdCollection(
                Wrapping.Made(() => Link.GetTargets()).Select(Home.IdOf).OrderBy(id => id.Number).ToArray()
            );

        /// <summary>Reads the source again into the tables of the link.</summary>
        /// <param name="dir">SourceToData.</param>
        /// <param name="option">Not read: the link's own options are used.</param>
        /// <exception cref="Runtime.Exception">
        /// eDataLinkSourceNotFound where the source cannot be read, eNotImplementedYet for DataToSource.
        /// </exception>
        public void Update(UpdateDirection dir, UpdateOption option)
        {
            RequireWrite();
            Home.Download(dir, new[] { Link });
        }
    }

    /// <summary>The data links of a drawing, as AutoCAD's <c>DataLinkManager</c>.</summary>
    public sealed class DataLinkManager : RXObject
    {
        private readonly Database _database;

        internal DataLinkManager(Database database) => _database = database;

        private IEnumerable<DxfDataLink> Links =>
            _database.Drawing.DataLinkDictionary is { } dictionary
                ? dictionary.Select(e => e.Value).OfType<DxfDataLink>().Where(l => !l.IsErased)
                : Enumerable.Empty<DxfDataLink>();

        /// <summary>Gets how many data links the drawing has.</summary>
        public int DataLinkCount => Links.Count();

        /// <summary>Gets the ids of every data link, in the order of their handles.</summary>
        /// <returns>The ids.</returns>
        public ObjectIdCollection GetDataLink() =>
            new ObjectIdCollection(Links.Select(_database.IdOf).OrderBy(id => id.Number).ToArray());

        /// <summary>Gets the data link of a name, letters of either case the same.</summary>
        /// <param name="name">The name.</param>
        /// <returns>Its id, or the null id.</returns>
        public ObjectId GetDataLink(string name)
        {
            DxfDataLink found = Links.FirstOrDefault(l =>
                string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase)
            );
            return found == null ? ObjectId.Null : _database.IdOf(found);
        }

        /// <summary>Takes a data link out of the drawing's dictionary.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The id it had.</returns>
        /// <exception cref="Runtime.Exception">eKeyNotFound for a name of no link.</exception>
        public ObjectId RemoveDataLink(string name)
        {
            ObjectId id = GetDataLink(name);

            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.KeyNotFound);
            }

            RemoveDataLink(id);
            return id;
        }

        /// <summary>Takes a data link out of the drawing's dictionary.</summary>
        /// <param name="idDataLink">The link.</param>
        /// <exception cref="Runtime.Exception">eKeyNotFound for an id of no link.</exception>
        public void RemoveDataLink(ObjectId idDataLink)
        {
            DxfDataLink link = Links.FirstOrDefault(l => _database.IdOf(l) == idDataLink)
                ?? throw new Exception(ErrorStatus.KeyNotFound);
            string name = link.Name;
            Transaction top = _database.TransactionManager.TopTransaction;
            using Transaction own = top == null ? _database.TransactionManager.StartOpenCloseTransaction() : null;
            var dictionary = (DBDictionary)(own ?? top).GetObject(_database.DataLinkDictionaryId, OpenMode.ForWrite);
            dictionary.Remove(name);
            own?.Commit();
        }
    }

    public sealed partial class Database
    {
        private DataLinkManager _dataLinks;

        /// <summary>Gets the data links of the drawing.</summary>
        public DataLinkManager DataLinkManager => _dataLinks ??= new DataLinkManager(this);

        // Download links, as DATALINKUPDATE's: every table of a link filled from its source, the source read once.
        internal void Download(UpdateDirection direction, IReadOnlyList<DxfDataLink> links)
        {
            if (direction != UpdateDirection.SourceToData)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "A data link is read, not written to its source.");
            }

            CadDocument document = Document ?? CadDocument.From(Drawing);
            string folder = CadDataLinks.FolderOf(document);
            bool missing = false;

            OnOwner(() =>
            {
                foreach (DxfDataLink link in links)
                {
                    CadSheet data;

                    try
                    {
                        data = CadDataLinks.SheetOf(link, folder);
                    }
                    catch (CadDataSourceException)
                    {
                        missing = true;
                        continue;
                    }

                    Refusals.Run(() =>
                    {
                        foreach (DxfTable table in link.GetTargets().OrderBy(t => IdOf(t).Number).ToList())
                        {
                            DxfCellRange range = CadDataLinks.RangeOf(table, link);

                            if (range == null || !CadDataLinks.CanGrow(table, range, data))
                            {
                                continue;
                            }

                            Changing(table);
                            CadDataLinks.Place(
                                document,
                                table,
                                link,
                                range.TopRow,
                                range.LeftColumn,
                                range.BottomRow - range.TopRow + 1,
                                range.RightColumn - range.LeftColumn + 1,
                                data
                            );
                            CadTableEditor.Redraw(table, document);
                        }

                        Changing(link);
                        CadDataLinks.MarkUpdated(link, DxfUpdateDirection.SourceToData, 0, string.Empty);
                    });
                }
            });

            if (missing)
            {
                throw new Exception(ErrorStatus.DataLinkSourceNotFound);
            }
        }
    }
}
