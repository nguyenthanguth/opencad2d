using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The layouts of the working drawing, as AutoCAD's <c>LayoutManager</c>: made, copied, renamed, deleted and shown.
    /// </summary>
    public partial class LayoutManager : RXObject
    {
        private const string Model = "Model";

        private readonly Database _database;

        internal LayoutManager(Database database)
            : base(true) => _database = database;

        /// <summary>Gets the manager of the layouts of <see cref="HostApplicationServices.WorkingDatabase"/>.</summary>
        public static LayoutManager Current => new LayoutManager(HostApplicationServices.WorkingDatabase);

        private DxfDatabase Drawing => _database.Drawing;

        private IEnumerable<DxfLayout> Layouts => Drawing.Layouts.Where(l => !l.IsErased);

        private DxfLayout Named(string name) =>
            name == null
                ? null
                : Layouts.FirstOrDefault(l => string.Equals(l.LayoutName, name, StringComparison.OrdinalIgnoreCase));

        private static bool IsModel(string name) => string.Equals(name, Model, StringComparison.OrdinalIgnoreCase);

        // A change of the layouts, in the open edit where there is one, else a step of its own.
        private void Write(Action write) =>
            StateWatch.Act(_database, () =>
                _database.Write(new CadEditRecord(CadEditRecordKind.TableChanged, null) { ChangesLayouts = true }, () =>
                    Refusals.Run(write)
                )
            );

        // What is about to be done to a layout by a call of the tool's, told before it is.
        private void About(CadNotice kind, DxfLayout layout, string newName = null) =>
            _database.RaiseState(
                new CadNoticeEventArgs(kind, Drawing, layout.Handle, layout.LayoutName, null, newName),
                false
            );

        /// <summary>Gets how many layouts the drawing has, model space among them.</summary>
        public int LayoutCount => Layouts.Count();

        /// <summary>Gets whether the drawing has a layout of a name, letters of either case the same.</summary>
        /// <param name="name">The name.</param>
        /// <returns>True where it has.</returns>
        public bool LayoutExists(string name) => Named(name) != null;

        /// <summary>Gets the layout of a name; null where there is none.</summary>
        /// <param name="name">The name.</param>
        /// <returns>The id.</returns>
        public ObjectId GetLayoutId(string name) =>
            Named(name) is DxfLayout layout ? _database.IdOf(layout) : ObjectId.Null;

        private static void RequireName(string name)
        {
            if (!SymbolUtilityServices.IsName(name, false))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        /// <summary>Makes a layout after the others; eDuplicateKey where one has the name.</summary>
        /// <param name="newName">The name.</param>
        /// <returns>The id.</returns>
        public ObjectId CreateLayout(string newName)
        {
            RequireName(newName);

            if (Named(newName) != null || IsModel(newName))
            {
                throw new Exception(ErrorStatus.DuplicateKey);
            }

            // AutoCAD 2021 gives a new layout a viewport of model space when it is first shown; here it has it at once, as
            // the app's LAYOUT New makes it.
            CadDocument document = _database.Scratch;
            bool viewport = !(
                HostApplicationServices.SessionFor(document) is CadCommandSession session
                && session.Remembered.TryGetValue(CadCommands.LayoutCreateViewportKey, out double wanted)
                && wanted == 0.0
            );
            Write(() =>
            {
                DxfLayout made = CadCommands.AddLayout(Drawing, newName);

                if (viewport)
                {
                    CadCommands.AddModelViewport(document, made);
                }
            });
            return GetLayoutId(newName);
        }

        private DxfLayout Source(string copyName, string newName)
        {
            if (IsModel(copyName))
            {
                throw new Exception(ErrorStatus.CopyIsModelSpace);
            }

            DxfLayout source = Named(copyName) ?? throw new Exception(ErrorStatus.CopyDoesNotExist);
            RequireName(newName);
            return Named(newName) == null ? source : throw new Exception(ErrorStatus.CopyNameExists);
        }

        /// <summary>Copies a layout with what is on it, after the others.</summary>
        /// <param name="copyName">The layout copied.</param>
        /// <param name="newName">The copy's name.</param>
        public void CopyLayout(string copyName, string newName)
        {
            DxfLayout source = Source(copyName, newName);
            About(CadNotice.LayoutToBeCopied, source);
            Write(() => CadCommands.CopyLayout(Drawing, source, newName));
        }

        /// <summary>Copies a layout into a place among the tabs.</summary>
        /// <param name="copyName">The layout copied.</param>
        /// <param name="newName">The copy's name.</param>
        /// <param name="newTabOrder">The copy's place: 1 is the first after model space.</param>
        public void CloneLayout(string copyName, string newName, int newTabOrder)
        {
            DxfLayout source = Source(copyName, newName);
            About(CadNotice.LayoutToBeCopied, source);
            Write(() =>
            {
                DxfLayout made = CadCommands.CopyLayout(Drawing, source, newName);
                List<DxfLayout> sheets = Sheets();
                sheets.Remove(made);
                sheets.Insert(Math.Clamp(newTabOrder - 1, 0, sheets.Count), made);
                CadLayouts.WriteTabOrders(sheets);
            });
        }

        // The layouts of paper space in the order of their tabs.
        private List<DxfLayout> Sheets() =>
            Layouts
                .Where(l => !IsModel(l.LayoutName))
                .OrderBy(l => l.TabOrder)
                .ThenBy(l => l.LayoutName, StringComparer.Ordinal)
                .ToList();

        /// <summary>Gives a layout another name.</summary>
        /// <param name="oldName">The name it has.</param>
        /// <param name="newName">The name it takes.</param>
        public void RenameLayout(string oldName, string newName)
        {
            if (IsModel(oldName))
            {
                throw new Exception(ErrorStatus.RenameIsModelSpace);
            }

            DxfLayout layout = Named(oldName) ?? throw new Exception(ErrorStatus.RenameDoesNotExist);
            RequireName(newName);

            if (IsModel(newName) || (Named(newName) is DxfLayout other && !ReferenceEquals(other, layout)))
            {
                throw new Exception(ErrorStatus.RenameLayoutAlreadyExists);
            }

            About(CadNotice.LayoutToBeRenamed, layout, newName);
            Write(() => CadNotices.RenameLayout(Drawing, layout, newName));
        }

        /// <summary>
        /// Deletes a layout with what is on it; the last sheet deleted leaves a new one in its place, as AutoCAD.
        /// </summary>
        /// <param name="deleteName">The layout.</param>
        public void DeleteLayout(string deleteName)
        {
            if (IsModel(deleteName))
            {
                throw new Exception(ErrorStatus.DelIsModelSpace);
            }

            DxfLayout layout = Named(deleteName) ?? throw new Exception(ErrorStatus.DelDoesNotExist);
            About(CadNotice.LayoutToBeRemoved, layout);

            // In a transaction the document lists its spaces at the commit, and AutoCAD 2021 shows another at once: shown
            // before the delete, so that an abort shows this one again.
            if (
                _database.Edit != null
                && _database.Document != null
                && string.Equals(CurrentLayout, layout.LayoutName, StringComparison.OrdinalIgnoreCase)
                && Sheets().Find(sheet => !ReferenceEquals(sheet, layout)) is DxfLayout other
            )
            {
                _database.ShowLayout(other.LayoutName);
            }

            Write(() =>
            {
                CadCommands.RemoveLayout(Drawing, layout);
                CadLayouts.WriteTabOrders(Sheets());
            });
        }

        /// <summary>Gets or sets the name of the layout shown; eSetFailed for a name of none.</summary>
        public string CurrentLayout
        {
            get
            {
                if (_database.Document?.CurrentSpace is CadSpace shown)
                {
                    // The layout's own name: a transaction may have renamed it since the document listed its spaces.
                    return Layouts.FirstOrDefault(l => ReferenceEquals(l.BlockTableRecord, shown.Block))?.LayoutName
                        ?? shown.Name;
                }

                if (Drawing.TileMode)
                {
                    return Model;
                }

                return Layouts
                    .FirstOrDefault(l =>
                        string.Equals(
                            l.BlockTableRecord?.Name,
                            DxfBlockTableRecord.PaperSpace,
                            StringComparison.OrdinalIgnoreCase
                        )
                    )
                    ?.LayoutName
                    ?? Model;
            }
            set
            {
                DxfLayout layout = Named(value) ?? throw new Exception(ErrorStatus.SetFailed);
                _database.ShowLayout(layout.LayoutName);
            }
        }

        /// <summary>Shows a layout.</summary>
        /// <param name="layoutId">The layout.</param>
        public void SetCurrentLayoutId(ObjectId layoutId) =>
            CurrentLayout = layoutId.Database?.Find(layoutId.Number) is DxfLayout layout
                ? layout.LayoutName
                : throw new Exception(ErrorStatus.SetFailed);

        /// <summary>Gets the viewport that an entity clips; null where it clips none.</summary>
        /// <param name="clipId">The entity.</param>
        /// <returns>The viewport.</returns>
        public ObjectId GetNonRectangularViewportIdFromClipId(ObjectId clipId)
        {
            if (clipId.Database?.Find(clipId.Number) is DxfEntity clip)
            {
                foreach (DxfLayout layout in Sheets())
                {
                    foreach (DxfViewport viewport in layout.GetViewports())
                    {
                        if (ReferenceEquals(Viewport.ClipOf(_database, viewport), clip))
                        {
                            return _database.IdOf(viewport);
                        }
                    }
                }
            }

            return ObjectId.Null;
        }
    }
}
