using System;
using System.Collections.Generic;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Remote
{
    /// <summary>The layers and the layouts of a drawing.</summary>
    public sealed partial class CadRemoteDocument
    {
        /// <summary>
        /// Gets the layers of the drawing as the Layer manager lists them, in the order of its table. They are copies, asked of
        /// the app each time: change one and give it to <see cref="ModifyLayer"/>.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public IReadOnlyList<CadRemoteLayer> Layers
        {
            get
            {
                var layers = new List<CadRemoteLayer>();

                foreach (object item in Ask(RemoteOps.Layers).GetArray("layers"))
                {
                    layers.Add(CadRemoteLayer.FromJson(RequireObject(item, "layer")));
                }

                return layers;
            }
        }

        /// <summary>
        /// Queues a new layer, to be made when <see cref="CommitChanges"/> is called. The layers of a commit are made before its
        /// objects, so that an object inserted in the same commit can be on the layer. The layer is copied now, so changing it
        /// afterwards changes nothing.
        /// </summary>
        /// <param name="layer">The layer.</param>
        /// <exception cref="ArgumentNullException">Thrown when the layer is null.</exception>
        public void AddLayer(CadRemoteLayer layer)
        {
            CadRemoteLayer copy = CopyOf(layer);

            lock (_stateGate)
            {
                _queue.Add(new Pending { Kind = "addLayer", Layer = copy });
            }
        }

        /// <summary>
        /// Queues the look of a layer to be written over the look the layer of that name has, when <see cref="CommitChanges"/>
        /// is called: the layer read from <see cref="Layers"/> and changed since. Everything but the name is written; a property
        /// left as the drawing has it changes nothing. The app refuses a layer of an external reference and the freezing of the
        /// current layer.
        /// </summary>
        /// <param name="layer">The layer.</param>
        /// <exception cref="ArgumentNullException">Thrown when the layer is null.</exception>
        public void ModifyLayer(CadRemoteLayer layer)
        {
            CadRemoteLayer copy = CopyOf(layer);

            lock (_stateGate)
            {
                _queue.Add(new Pending { Kind = "modifyLayer", Layer = copy });
            }
        }

        private static CadRemoteLayer CopyOf(CadRemoteLayer layer)
        {
            if (layer == null)
            {
                throw new ArgumentNullException(nameof(layer));
            }

            return CadRemoteLayer.FromJson(layer.ToJson());
        }

        /// <summary>Gets or sets the name of the layer new objects are drawn on, which an object inserted with no layer of its own is put on.</summary>
        /// <exception cref="ArgumentNullException">Thrown when the name set is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, or on setting a layer the drawing has not, a frozen layer or a layer of an external reference.</exception>
        public string CurrentLayer
        {
            get => Ask(RemoteOps.CurrentLayer).GetString("name");
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                Ask(RemoteOps.CurrentLayer, request => request.Set("name", value));
            }
        }

        /// <summary>
        /// Gets the text styles of the drawing, sorted by name without regard to case, then by ordinal order. They are copies,
        /// asked of the app each time: changing one changes nothing in the app.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public IReadOnlyList<DxfTextStyleTableRecord> TextStyles
        {
            get
            {
                JsonObject answer = Ask(RemoteOps.TextStyles);
                DxfDatabase fragment = ParseFragment(answer);
                var styles = new List<DxfTextStyleTableRecord>();

                foreach (object name in answer.GetArray("names"))
                {
                    string key = RequireString(name, "text style name");

                    if (!fragment.TextStyleTable.Has(key))
                    {
                        throw new CadRemoteException("The app's fragment does not contain text style '" + key + "'.");
                    }

                    styles.Add(fragment.TextStyleTable[key]);
                }

                return styles;
            }
        }

        /// <summary>
        /// Gets the dimension styles of the drawing, sorted by name without regard to case, then by ordinal order. They are
        /// copies, asked of the app each time, with the text style, linetypes and arrowhead blocks they point at: changing one
        /// changes nothing in the app.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public IReadOnlyList<DxfDimStyleTableRecord> DimensionStyles
        {
            get
            {
                JsonObject answer = Ask(RemoteOps.DimStyles);
                DxfDatabase fragment = ParseFragment(answer);
                var styles = new List<DxfDimStyleTableRecord>();

                foreach (object name in answer.GetArray("names"))
                {
                    string key = RequireString(name, "dimension style name");

                    if (!fragment.DimStyleTable.Has(key))
                    {
                        throw new CadRemoteException(
                            "The app's fragment does not contain dimension style '" + key + "'."
                        );
                    }

                    styles.Add(fragment.DimStyleTable[key]);
                }

                return styles;
            }
        }

        /// <summary>
        /// Gets the blocks of the drawing with their objects, sorted by name without regard to case, then by ordinal order, as
        /// the Block manager lists them: the blocks of the layouts (<c>*Model_Space</c>, <c>*Paper_Space</c>) and those AutoCAD
        /// names itself (<c>*D1</c>, <c>*U1</c>) are left out. An external reference attached and loaded brings the blocks of
        /// its drawing as AutoCAD lists them, <c>grid|TAG</c> for the block TAG of <c>grid</c>, each with
        /// <see cref="DxfSymbolTableRecord.IsDependent"/> true and its objects the drawing's own. They are copies, asked of the
        /// app each time: changing one changes nothing in the app.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public IReadOnlyList<DxfBlockTableRecord> Blocks
        {
            get
            {
                JsonObject answer = Ask(RemoteOps.Blocks);
                DxfDatabase fragment = ParseFragment(answer);
                var blocks = new List<DxfBlockTableRecord>();

                foreach (object name in answer.GetArray("names"))
                {
                    string key = RequireString(name, "block name");

                    if (!fragment.BlockTable.Has(key))
                    {
                        throw new CadRemoteException("The app's fragment does not contain block '" + key + "'.");
                    }

                    blocks.Add(fragment.BlockTable[key]);
                }

                return blocks;
            }
        }

        /// <summary>
        /// Gets the names of the tabs of the drawing in the order they are shown: <c>Model</c>, then each layout. Asked of the app
        /// each time.
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public IReadOnlyList<string> Layouts
        {
            get
            {
                var names = new List<string>();

                foreach (object item in Ask(RemoteOps.Layouts).GetArray("layouts"))
                {
                    names.Add(item as string ?? string.Empty);
                }

                return names;
            }
        }

        /// <summary>
        /// Gets or sets the tab the drawing shows, <c>Model</c> or the name of a layout, as clicking the tab does: switching is
        /// an undo step of the app (LAYOUT), and the objects of the layout shown are what the user sees and picks. The drawing
        /// is shown in the app first.
        /// </summary>
        /// <exception cref="ArgumentNullException">Thrown when the name set is null.</exception>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed, has no tab of that name, or has a command running in it.</exception>
        public string CurrentLayout
        {
            get => Ask(RemoteOps.CurrentLayout).GetString("name");
            set
            {
                if (value == null)
                {
                    throw new ArgumentNullException(nameof(value));
                }

                Ask(RemoteOps.CurrentLayout, request => request.Set("name", value));
            }
        }

        /// <summary>
        /// Gets the extents the header of the drawing holds (<c>EXTMIN</c> and <c>EXTMAX</c>), asked of the app each time. A drawing
        /// with nothing drawn has the empty box a header starts with, whose least corner is above its greatest
        /// (<see cref="CadRemoteExtents.IsEmpty"/>).
        /// </summary>
        /// <exception cref="CadRemoteException">Thrown when the drawing is closed.</exception>
        public CadRemoteExtents Extents => ExtentsOf(Ask(RemoteOps.Extents));
    }
}
