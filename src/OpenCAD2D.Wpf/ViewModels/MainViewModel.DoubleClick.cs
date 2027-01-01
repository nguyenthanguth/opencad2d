using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The double click on an object, as AutoCAD 2021 runs the "Double Click Actions" of its CUI for the kind of object when
    /// DBLCLKEDIT is 1.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// What AutoCAD 2021's CUI runs for the DXF name of an object that has no kind in <see cref="ObjectKind"/>: Quick
        /// Properties for most, the multiline and attribute commands for two. Measured from the DoubleClickRoot of its
        /// acad.cuix.
        /// </summary>
        private static readonly Dictionary<string, string> DoubleClickCommands = BuildDoubleClickCommands();

        private static Dictionary<string, string> BuildDoubleClickCommands()
        {
            var commands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["MLINE"] = "MLEDIT",
                ["ATTRIB"] = "ATTIPEDIT",
            };

            foreach (
                string name in new[]
                {
                    "3DFACE",
                    "3DSOLID",
                    "ARC",
                    "BODY",
                    "CAMERA",
                    "CIRCLE",
                    "ELLIPSE",
                    "EXTRUDEDSURFACE",
                    "HELIX",
                    "LIGHT",
                    "LINE",
                    "LOFTEDSURFACE",
                    "PLANESURFACE",
                    "POINT",
                    "RAY",
                    "REGION",
                    "REVOLVEDSURFACE",
                    "SHAPE",
                    "SOLID",
                    "SWEPTSURFACE",
                    "TRACE",
                    "WIPEOUT",
                    "XLINE",
                }
            )
            {
                commands[name] = "QUICKPROPERTIES";
            }

            return commands;
        }

        /// <summary>
        /// A double click on an object with no command running and DBLCLKEDIT on (the canvas asks that): the command AutoCAD's
        /// Double Click Actions run for its kind, started on the object as its first click selected it. A polyline gives PEDIT,
        /// a spline SPLINEDIT, a block BEDIT (Properties where BLOCKEDITLOCK is above 0), a block with attributes EATTEDIT, an
        /// external reference REFEDIT, an image IMAGEADJUST, a multiline MLEDIT, and a line,
        /// circle, arc, leader, multileader without words, table, associative array, center mark and the other kinds the table
        /// gives Quick Properties, QUICKPROPERTIES. A hatch brings the Hatch Editor tab forward, where AutoCAD's own double click
        /// opens it, and a text, MTEXT, multileader with words, dimension, feature control frame or attribute definition is edited as
        /// <see cref="EditTextAt"/> does. A kind with no
        /// command here, a polygon mesh for PEDIT, does nothing, and the selection is left as it was. The kinds are those of the
        /// object menu (<see cref="ObjectKind"/>), so that the menu and the double click agree.
        /// </summary>
        /// <param name="handle">The handle of the object.</param>
        /// <returns>Whether an edit, a command or the Hatch Editor tab started.</returns>
        public bool DoubleClickEditAt(string handle) => DoubleClickEditAt(handle, null, 0.0);

        /// <summary>
        /// <see cref="DoubleClickEditAt(string)"/> with the point double-clicked, in the drawing: an external reference is then
        /// given to REFEDIT as a pick at that point, so that the nested references under it are listed, and a multileader has its
        /// words edited only where the point is on them (within <paramref name="aperture"/> of them), and gets Quick Properties
        /// on its leaders.
        /// </summary>
        internal bool DoubleClickEditAt(string handle, GeoPoint2? at, double aperture)
        {
            CadCommandSession session = Session;
            CadDocument document = Document;
            DxfEntity entity = document?.FindEntity(handle);

            // The block properties table's symbol in the Block Editor is no entity: its double click opens the table.
            if (session?.IsRunning == false && document?.BlockEditor?.ElementOf(handle)?.IsBlockTable == true)
            {
                StartCommand("BTABLE");
                return true;
            }

            if (session == null || entity == null || session.IsRunning)
            {
                return false;
            }

            // A block with attributes is taken first by the canvas (CadCanvas.EditAttributesAt) as its own double click; the
            // EATTEDIT below serves a caller that comes here directly.
            string kind = entity is DxfBlockReference insert
                ? BlockKind(document, insert)
                : ObjectKind(document, entity);

            if (kind == "HATCH")
            {
                return ShowHatchEditor(handle);
            }

            string command = DoubleClickCommandOf(kind, entity);

            // AutoCAD edits the words of a multileader on them; its Double Click Action for the kind runs on the rest.
            if (
                command == null
                && at.HasValue
                && entity is DxfMLeader mleader
                && !CadCommands.IsOnMLeaderWords(document, mleader, at.Value, aperture)
            )
            {
                command = "QUICKPROPERTIES";
            }

            if (command == null)
            {
                return EditTextAt(handle);
            }

            if (!HasCommand(command) || RefusedWhileOpening(command) || RefusedInEditor(document, command))
            {
                return false;
            }

            if (command == "REFEDIT" && at.HasValue)
            {
                // Nothing selected, so that REFEDIT asks "Select reference:", which the pick at the point answers.
                document.Selection.Set(new string[0]);
                StartCommand(command);
                return session.FeedPickedObject(handle, at.Value);
            }

            document.Selection.Set(new[] { handle });
            RunOnSelection(new[] { command });
            return true;
        }

        /// <summary>Whether an object is a multileader that holds words.</summary>
        private static bool HasWords(DxfEntity entity) =>
            entity is DxfMLeader mleader && mleader.ContentType == DxfContentType.MTextContent && mleader.HasContent();

        /// <summary>
        /// Whether the Block Editor or the edit of a reference in place refuses a command, as the session would when it starts
        /// it; the line it writes is the same, and nothing is selected or started.
        /// </summary>
        private bool RefusedInEditor(CadDocument document, string command)
        {
            if (document.BlockEditor != null && CadCommands.LeavesBlockEditor(command))
            {
                Say(CadBlockEditor.NotAllowedSaid);
                return true;
            }

            if (document.RefEdit != null && CadCommands.LeavesRefEdit(command))
            {
                Say(document.RefEdit.NotAllowedFor(command));
                return true;
            }

            return false;
        }

        /// <summary>
        /// A hatch selected, as the first click of a double click does, shows the Hatch Editor tab; this selects it too, where
        /// another tab was showing. False where the hatch shows no tab (it is not editable as its kind) or a drawing opens.
        /// </summary>
        private bool ShowHatchEditor(string handle)
        {
            if (!IsEditableAsItsKind(handle) || RefusedWhileOpening(string.Empty))
            {
                return false;
            }

            List<string> before = Document.Selection.Handles.ToList();
            Document.Selection.Set(new[] { handle });

            if (_hatchTab == null || !_hatchTab.IsEditor)
            {
                Document.Selection.Set(before);
                return false;
            }

            SelectedTab = HatchEditorTab;
            return true;
        }

        /// <summary>
        /// The command AutoCAD 2021's Double Click Actions run for an object of a kind of <see cref="ObjectKind"/> (or
        /// <see cref="BlockKind"/>), null for a text kind (its edit in place), a polygon mesh, a viewport and a kind it lists
        /// no command for.
        /// </summary>
        private string DoubleClickCommandOf(string kind, DxfEntity entity)
        {
            switch (kind)
            {
                case "LWPOLYLINE":
                case "POLYLINE":
                case "3DPOLYLINE":
                    return "PEDIT";
                case "SPLINE":
                    return "SPLINEDIT";
                case "IMAGE":
                    return "IMAGEADJUST";
                case "XREF":
                    return "REFEDIT";
                case "ATTBLOCKREF":
                    return "EATTEDIT";
                case "BLOCKREF":
                    // AutoCAD's own macro: Properties in place of the Block Editor where BLOCKEDITLOCK is above 0.
                    return Convert.ToInt32(Session.Editor.GetVariable("BLOCKEDITLOCK")) > 0 ? "PROPERTIES" : "BEDIT";
                case "MULTILEADER":
                    // Words are edited in the MTEXT editor, as AutoCAD's help says of a double click on the text.
                    return HasWords(entity) ? null : "QUICKPROPERTIES";
                case "ARRAY":
                case "CENTERMARK":
                case "LEADER":
                case "TABLE":
                    return "QUICKPROPERTIES";
                case null:
                    return DoubleClickCommands.TryGetValue(entity.DxfName, out string command) ? command : null;
                default:
                    return null;
            }
        }
    }
}
