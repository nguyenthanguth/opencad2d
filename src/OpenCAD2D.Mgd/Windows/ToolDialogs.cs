using System;
using System.Windows.Interop;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using Forms = System.Windows.Forms;

namespace OpenCAD2D.Windows
{
    // The dialogs of AutoCAD a tool shows are the app's own: the window is asked for them (TOOLPICK, GETFILED) and fills in
    // what the user chose. There is none where there is no window, or a program drives the app.
    internal static class AppDialog
    {
        // Asks the window on the drawing's thread; false where it was cancelled.
        internal static bool Ask(Func<Document, CadUiRequestEventArgs> ask, Func<CadUiRequestEventArgs, bool> chosen)
        {
            Dialogs.Require(IntPtr.Zero);
            Document document = ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument
                ?? throw new InvalidOperationException("No drawing is open.");
            ApplicationServices.Core.Application.Modal(true);

            try
            {
                CadUiRequestEventArgs asked = document.OnOwner(() =>
                {
                    // Not every dialog tells WPF it is modal, which the app asks whether work from outside may run.
                    ComponentDispatcher.PushModal();

                    try
                    {
                        return ask(document);
                    }
                    finally
                    {
                        ComponentDispatcher.PopModal();
                    }
                });

                if (!asked.Handled)
                {
                    throw new InvalidOperationException(
                        "A tool's dialog needs the window of OpenCAD2D: it shows none here."
                    );
                }

                return chosen(asked);
            }
            finally
            {
                ApplicationServices.Core.Application.Modal(false);
            }
        }

        internal static bool Pick(CadToolPick pick) =>
            Ask(document => document.Session.Ask("TOOLPICK", document.Session.Document, pick), _ => pick.Accepted);

        internal static Forms.DialogResult Result(bool chosen) =>
            chosen ? Forms.DialogResult.OK : Forms.DialogResult.Cancel;
    }

    /// <summary>
    /// The Select Color dialog, as a tool shows it: set <see cref="Color"/> to what it opens on, show it, and where it was
    /// closed with OK read <see cref="Color"/>.
    /// </summary>
    public sealed partial class ColorDialog
    {
        private Color _color = Color.FromColorIndex(ColorMethod.ByLayer, 256);
        private ColorTabs _tabs = ColorTabs.ACITab | ColorTabs.TrueColorTab | ColorTabs.ColorBookTab;

        /// <summary>Makes the dialog, on ByLayer, offering ByLayer and ByBlock.</summary>
        public ColorDialog() { }

        /// <summary>Gets or sets the colour the dialog opens on, and after OK the colour chosen.</summary>
        /// <exception cref="ArgumentNullException">Thrown when the colour is null.</exception>
        public Color Color
        {
            get => _color;
            set => _color = value ?? throw new ArgumentNullException(nameof(value));
        }

        /// <summary>Gets or sets whether ByLayer and ByBlock can be chosen: true. Without them the dialog opens on White for one.</summary>
        public bool IncludeByBlockByLayer { get; set; } = true;

        /// <summary>
        /// Sets which tabs are shown: Index Color and True Color. OpenCAD2D's dialog has no Color Books tab; a set that
        /// names neither of the other two shows both.
        /// </summary>
        /// <param name="value">The tabs.</param>
        public void SetDialogTabs(ColorTabs value) => _tabs = value;

        /// <summary>Shows the dialog over the app's window and waits until it is closed.</summary>
        /// <returns>OK, or Cancel: <see cref="Color"/> is then as it was.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        public Forms.DialogResult ShowDialog() => AppDialog.Result(Show());

        /// <summary>Shows the dialog, as <see cref="ShowDialog"/>.</summary>
        /// <returns>True for OK.</returns>
        public bool? ShowModal() => Show();

        private bool Show()
        {
            bool index = (_tabs & ColorTabs.ACITab) != 0;
            bool trueColor = (_tabs & ColorTabs.TrueColorTab) != 0;
            var start = _color.ToDxf();
            var pick = new CadToolPick(CadToolPickKind.Color)
            {
                Color = start,
                OffersByLayerAndByBlock = IncludeByBlockByLayer,
                IndexTab = index || !trueColor,
                TrueColorTab = trueColor || !index,
            };

            if (!AppDialog.Pick(pick))
            {
                return false;
            }

            // The colour as it was keeps what the dialog cannot show, a colour book's names.
            if (!ReferenceEquals(pick.Color, start))
            {
                _color = Color.Of(pick.Color);
            }

            return true;
        }
    }

    /// <summary>The Select Linetype dialog, as a tool shows it: the linetypes of the current drawing, and Load for more.</summary>
    public sealed class LinetypeDialog
    {
        /// <summary>
        /// Gets or sets the linetype the dialog opens on, and after OK the one chosen; <see cref="ObjectId.Null"/>, the
        /// start, opens on the current linetype of the drawing.
        /// </summary>
        public ObjectId Linetype { get; set; } = ObjectId.Null;

        /// <summary>Gets or sets whether ByLayer and ByBlock are listed: true.</summary>
        public bool IncludeByBlockByLayer { get; set; } = true;

        /// <summary>Shows the dialog over the app's window and waits until it is closed.</summary>
        /// <returns>OK, or Cancel: <see cref="Linetype"/> is then as it was.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        public Forms.DialogResult ShowDialog() => AppDialog.Result(Show());

        /// <summary>Shows the dialog, as <see cref="ShowDialog"/>.</summary>
        /// <returns>True for OK.</returns>
        public bool? ShowModal() => Show();

        private bool Show()
        {
            var pick = new CadToolPick(CadToolPickKind.Linetype) { OffersByLayerAndByBlock = IncludeByBlockByLayer };

            // The dialog lists the drawing shown, whatever database the tool made the working one.
            Database drawing = ApplicationServices.Core.Application.DocumentManager.MdiActiveDocument?.Database;

            if (!Linetype.IsNull && drawing != null)
            {
                // An id of another drawing names no line of this one: the dialog opens on the current linetype.
                if (ReferenceEquals(Linetype.Database, drawing))
                {
                    pick.Linetype = (drawing.Find(Linetype.Number) as GeometryHelper.Dxf.DxfLinetypeTableRecord)?.Name;
                }
            }

            if (!AppDialog.Pick(pick))
            {
                return false;
            }

            Linetype = drawing.LinetypeId(pick.Linetype);
            return true;
        }
    }

    /// <summary>The Lineweight dialog, as a tool shows it: ByLayer, ByBlock, Default and the widths.</summary>
    public sealed class LineWeightDialog
    {
        /// <summary>Gets or sets the lineweight the dialog opens on, ByLayer at the start, and after OK the one chosen.</summary>
        public LineWeight LineWeight { get; set; } = LineWeight.ByLayer;

        /// <summary>Gets or sets whether ByLayer and ByBlock are listed: true.</summary>
        public bool IncludeByBlockByLayer { get; set; } = true;

        /// <summary>Shows the dialog over the app's window and waits until it is closed.</summary>
        /// <returns>OK, or Cancel: <see cref="LineWeight"/> is then as it was.</returns>
        /// <exception cref="InvalidOperationException">Thrown where there is no window: a console, a test, a program.</exception>
        public Forms.DialogResult ShowDialog() => AppDialog.Result(Show());

        /// <summary>Shows the dialog, as <see cref="ShowDialog"/>.</summary>
        /// <returns>True for OK.</returns>
        public bool? ShowModal() => Show();

        private bool Show()
        {
            var pick = new CadToolPick(CadToolPickKind.Lineweight)
            {
                OffersByLayerAndByBlock = IncludeByBlockByLayer,
                Lineweight = (GeometryHelper.Dxf.DxfLineWeight)(int)LineWeight,
            };

            if (!AppDialog.Pick(pick))
            {
                return false;
            }

            LineWeight = (LineWeight)(int)pick.Lineweight;
            return true;
        }
    }
}
