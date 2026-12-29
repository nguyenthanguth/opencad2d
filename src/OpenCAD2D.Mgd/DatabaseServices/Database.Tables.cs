using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    public sealed partial class Database
    {
        private HashSet<ulong> _reconciled;

        // The layers a tool marked as reconciled; asked of one at a time, walked by nothing.
        internal HashSet<ulong> Reconciled => _reconciled ??= new HashSet<ulong>();

        /// <summary>Gets the tiled viewport of model space shown, <c>*Active</c>.</summary>
        public ObjectId CurrentViewportTableRecordId =>
            !IsEmpty && Drawing.ViewportTable.Has("*Active") ? IdOf(Drawing.ViewportTable["*Active"]) : ObjectId.Null;

        /// <summary>Gets the manager of the saved states of the drawing's layers.</summary>
        public LayerStateManager LayerStateManager => new LayerStateManager(this);

        // The sheet's own viewport first, then the others of the layout shown; none on the model tab.
        private List<DxfViewport> ShownViewports()
        {
            if (IsEmpty || Drawing.TileMode)
            {
                return new List<DxfViewport>();
            }

            return Drawing.PaperSpace.OfType<DxfViewport>().Where(v => !v.IsErased).ToList();
        }

        /// <summary>Gets the sheet's own viewport of the layout shown; null on the model tab.</summary>
        public ObjectId PaperSpaceVportId => ShownViewports() is { Count: > 0 } all ? IdOf(all[0]) : ObjectId.Null;

        /// <summary>Gets the viewports of the layout shown; none on the model tab.</summary>
        /// <param name="bGetPaperspaceVports">True for all of them, false for the sheet's own.</param>
        /// <returns>Their ids.</returns>
        public ObjectIdCollection GetViewports(bool bGetPaperspaceVports)
        {
            var ids = new ObjectIdCollection();

            foreach (DxfViewport viewport in ShownViewports().Take(bGetPaperspaceVports ? int.MaxValue : 1))
            {
                ids.Add(IdOf(viewport));
            }

            return ids;
        }

        internal ObjectId TextStyleNamed(string name) =>
            !IsEmpty && Drawing.TextStyleTable.Has(name) ? IdOf(Drawing.TextStyleTable[name]) : ObjectId.Null;

        internal ObjectId BlockNamed(bool model) =>
            IsEmpty ? ObjectId.Null : IdOf(model ? Drawing.ModelSpace : Drawing.PaperSpace);

        // A page setup made in no drawing goes into the drawing's page setups under its name.
        internal void AddPlotSettings(PlotSettings settings, string name)
        {
            if (Drawing.PlotSettingsDictionary?.Contains(name) == true)
            {
                throw new Exception(ErrorStatus.DuplicateKey);
            }

            var made = new DxfPlotSettings();
            Write(new CadEditRecord(CadEditRecordKind.TableChanged, null), () => Refusals.Run(() =>
                {
                    if (Drawing.PlotSettingsDictionary == null)
                    {
                        Drawing.NamedObjectsDictionary.SetAt("ACAD_PLOTSETTINGS", new DxfDBDictionary());
                    }

                    Drawing.PlotSettingsDictionary.SetAt(name, made);
                    made.CopyFrom(settings.Settings);
                    // The copy keeps the kind of the settings copied into, which here is new: model space's stays so.
                    made.ModelType = settings.ModelType;
                    made.PlotSettingsName = name;
                }));
            Adopt(settings, made);
        }

        // Shows a layout: the canvas of a document turns to it; a drawing in the background is made as if it had.
        internal void ShowLayout(string name)
        {
            RefuseIfOver();
            OnOwner(() =>
            {
                CadDocument document = _document ?? CadDocument.From(Drawing);
                document.ListSpacesAgain();
                CadSpace space = CadLayouts.Find(document, name);

                // Told to the open edit, so that an abort shows what was shown before, as AutoCAD 2021's does.
                Edit?.Table(new CadEditRecord(CadEditRecordKind.TableChanged, null) { DrawsNothing = true });
                Refusals.Run(() =>
                {
                    CadEditResult shown = document.ShowSpace(space);

                    if (!shown.Succeeded)
                    {
                        throw new InvalidOperationException(shown.Message);
                    }
                });
            });
        }
    }
}
