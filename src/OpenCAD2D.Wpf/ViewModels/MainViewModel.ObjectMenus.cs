using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The object menus of AutoCAD 2021 the Edit menu takes in for the objects selected, as AutoCAD merges them: those of its
    /// menu file (POP504 to POP536) by the kind of object, OBJECT_ for one object and OBJECTS_ for several of one kind, and
    /// those its table and image modules add. Each item runs the presenter's own command or edit; one it does not build is
    /// grey, with "Not built yet.".
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// The items of the object menu of the objects selected, as AutoCAD 2021 merges them into the Edit menu: with one
        /// object selected the menu of its kind (OBJECT_TEXT), or the one for several where its kind has only that
        /// (OBJECTS_DIMENSION); with several of one kind the menu for several (OBJECTS_HATCH, OBJECTS_XREF, OBJECTS_VIEWPORT,
        /// OBJECTS_DIMENSION), none where the kind has no such menu; none for objects of more than one kind. A line has none.
        /// </summary>
        private List<CadMenuItemViewModel> ObjectMenu()
        {
            var items = new List<CadMenuItemViewModel>();
            CadDocument document = _current?.Document;

            if (document == null)
            {
                return items;
            }

            var handles = new List<string>(document.Selection.Handles);
            handles.Sort(StringComparer.OrdinalIgnoreCase);
            var kinds = new SortedSet<string>(StringComparer.Ordinal);

            foreach (string handle in handles)
            {
                kinds.Add(ObjectKind(document, document.FindEntity(handle)) ?? string.Empty);
            }

            if (handles.Count == 0 || kinds.Count != 1)
            {
                return items;
            }

            bool one = handles.Count == 1;

            switch (kinds.Min)
            {
                case "DIMENSION":
                    items.Add(DimensionStyleMenu(handles));
                    items.Add(
                        Submenu(
                            "Precision",
                            Enumerable
                                .Range(0, 7)
                                .Select(p => p == 0 ? "0" : "0." + new string('0', p))
                                .Select(p => PropertyItem(p, handles, "Precision", p))
                                .ToList(),
                            'r'
                        )
                    );
                    items.Add(OnSelection("Remove Style Overrides", "DIMOVERRIDE Clear", 'O'));
                    items.AddRange(ConstraintItems(handles));
                    items.Add(AnnotativeScaleMenu());
                    break;
                case "TEXT" when one:
                    items.Add(new CadMenuItemViewModel("Edit...", () => EditTextAt(handles[0]), accessKey: 'i'));
                    items.Add(AnnotativeScaleMenu());
                    break;
                case "MTEXT" when one:
                    items.Add(new CadMenuItemViewModel("Mtext Edit...", () => EditTextAt(handles[0]), accessKey: 'i'));
                    items.Add(AnnotativeScaleMenu());
                    break;
                case "ATTDEF" when one:
                case "LEADER" when one:
                case "MULTILEADER" when one:
                    items.Add(AnnotativeScaleMenu());
                    break;
                case "HATCH":
                    if (one)
                    {
                        items.Add(OnSelection("Hatch Edit...", "HATCHEDIT"));
                    }

                    items.Add(OnSelection("Set Origin", "HATCHSETORIGIN"));

                    if (one)
                    {
                        items.Add(OnSelection("Set Boundary", "HATCHSETBOUNDARY"));
                        items.Add(OnSelection("Generate Boundary", "HATCHGENERATEBOUNDARY"));
                        items.Add(AnnotativeScaleMenu());
                    }

                    break;
                case "LWPOLYLINE" when one:
                case "POLYLINE" when one:
                case "3DPOLYLINE" when one:
                    items.Add(PolylineMenu(kinds.Min == "3DPOLYLINE"));
                    break;
                case "POLYGONMESH" when one:
                    // PEDIT edits no mesh yet.
                    items.Add(Submenu("Polygon Mesh", new[] { NotBuilt("Edit", 'E') }));
                    break;
                case "SPLINE" when one:
                    items.Add(SplineMenu());
                    break;
                case "BLOCKREF" when one:
                case "ATTBLOCKREF" when one:
                    items.Add(OnSelection("Reset Block", "RESETBLOCK", 'R'));
                    items.Add(MenuCommand("Block Editor", "BEDIT"));
                    items.Add(MenuCommand("Edit Block In-place", "REFEDIT", 'i'));

                    if (kinds.Min == "ATTBLOCKREF")
                    {
                        items.Add(OnSelection("Edit Attribute...", "EATTEDIT", 'u'));
                    }

                    items.Add(AnnotativeScaleMenu());
                    break;
                case "ARRAY" when one:
                    CadMenuItemViewModel array = ArrayMenu(document, handles[0]);

                    if (array != null)
                    {
                        items.Add(array);
                    }

                    break;
                case "XREF":
                    if (one)
                    {
                        items.Add(MenuCommand("Edit Xref In-place", "REFEDIT", 'd'));
                    }

                    items.Add(OnSelection("Open Xref", "XOPEN", 'X'));
                    items.Add(OnSelection("Clip Xref", "XCLIP", 'i'));
                    items.Add(MenuCommand("External References...", "EXTERNALREFERENCES", 'n'));
                    break;
                case "VIEWPORT":
                    items.AddRange(ViewportMenu(handles));
                    break;
                case "TABLE" when one:
                    items.AddRange(TableMenu(handles[0]));
                    break;
                case "IMAGE":
                    items.Add(
                        Submenu(
                            "Image",
                            new[]
                            {
                                OnSelection("Adjust", "IMAGEADJUST"),
                                one
                                    ? OnSelection("Clip", "IMAGECLIP")
                                    : Grey("Clip", "IMAGECLIP clips one image at a time: select one image."),
                                OnSelection("Transparency", "TRANSPARENCY"),
                                MenuCommand("External References", "EXTERNALREFERENCES"),
                            }
                        )
                    );
                    break;
            }

            return items;
        }

        /// <summary>
        /// The kind of an object by the name of its object menu in AutoCAD's menu file: DIMENSION, TEXT, MTEXT, ATTDEF, HATCH,
        /// LWPOLYLINE, POLYLINE (2D), 3DPOLYLINE, POLYGONMESH, SPLINE, LEADER, MULTILEADER, BLOCKREF, ATTBLOCKREF (with
        /// attributes), XREF, ARRAY (an associative array's INSERT), CENTERMARK (a center mark's or a centerline's INSERT),
        /// VIEWPORT, and TABLE and IMAGE of AutoCAD's table and image modules; null for one with no menu. The double click
        /// (<see cref="DoubleClickEditAt(string)"/>) takes its kinds from here too, so that the menu and it agree.
        /// </summary>
        private static string ObjectKind(CadDocument document, DxfEntity entity)
        {
            switch (entity)
            {
                case DxfDimension _:
                    return "DIMENSION";
                case DxfAttributeDefinition _:
                    return "ATTDEF";
                case DxfAttributeReference _:
                    return null;
                case DxfDBText _:
                    return "TEXT";
                case DxfMText _:
                    return "MTEXT";
                case DxfHatch _:
                    return "HATCH";
                case DxfPolyline _:
                    return "LWPOLYLINE";
                case DxfPolyline2d _:
                    return "POLYLINE";
                case DxfPolyline3d _:
                    return "3DPOLYLINE";
                case DxfPolygonMesh _:
                    return "POLYGONMESH";
                case DxfSpline _:
                    return "SPLINE";
                case DxfLeader _:
                    return "LEADER";
                case DxfMLeader _:
                    return "MULTILEADER";
                case DxfMInsertBlock _:
                    return null;
                case DxfBlockReference insert:
                    return BlockKind(document, insert);
                case DxfViewport _:
                    return "VIEWPORT";
                case DxfTable _:
                    return "TABLE";
                case DxfWipeout _:
                    return null;
                case DxfRasterImage _:
                    return "IMAGE";
                default:
                    return null;
            }
        }

        /// <summary>
        /// The kind of an INSERT: XREF for an external reference, ARRAY for an associative array's and CENTERMARK for a center
        /// mark's or centerline's (both INSERTs of an anonymous *U block, which are no blocks to edit), ATTBLOCKREF with
        /// attributes, else BLOCKREF. A MINSERT too, which <see cref="ObjectKind"/> leaves without a menu.
        /// </summary>
        private static string BlockKind(CadDocument document, DxfBlockReference insert)
        {
            DxfBlockTableRecord block = document.Database.BlockTable[insert.Name];

            return block != null && block.IsFromExternalReference ? "XREF"
                : CadArrays.Find(document.Database, insert, false) != null ? "ARRAY"
                : CadCenterMarks.IsMarkOrLine(document.Database, insert) ? "CENTERMARK"
                : insert.AttributeCollection.Count > 0 ? "ATTBLOCKREF"
                : "BLOCKREF";
        }

        /// <summary>
        /// Array of the array menus (OBJECT_ARRAY, OBJECT_PATHARRAY and OBJECT_POLARARRAY of AutoCAD 2021's menu file), for the one
        /// associative array selected: each item runs ARRAYEDIT on it with the option its macro gives (_arrayedit _columns), the
        /// array's own parameters changed as ARRAYEDIT changes them. A rectangular array's has Edit Array, Reset, Edit Source Objects
        /// In-place, Replace Item, Base Point, Columns, Rows and Levels; a polar one's Angle Between Items, Fill Angle, Items,
        /// Rows, Levels and Rotate Items in place of Columns; a path one's Method (Divide or Measure), Items, Rows, Levels, Align
        /// Items and Z Direction. The menu file gives these no access keys. Null where the array's parameters cannot be read.
        /// </summary>
        private CadMenuItemViewModel ArrayMenu(CadDocument document, string handle)
        {
            CadAssocArray array = CadArrays.TryRead(document, handle);

            if (array == null)
            {
                return null;
            }

            var items = new List<CadMenuItemViewModel>
            {
                OptionItem("Edit Array", "ARRAYEDIT"),
                CadMenuItemViewModel.Separator(),
                OptionItem("Reset", "ARRAYEDIT RESet"),
                OptionItem("Edit Source Objects In-place", "ARRAYEDIT Source"),
                OptionItem("Replace Item", "ARRAYEDIT REPlace"),
                CadMenuItemViewModel.Separator(),
            };

            switch (array.Kind)
            {
                case CadArrayKind.Polar:
                    items.Add(OptionItem("Angle Between Items", "ARRAYEDIT Angle"));
                    items.Add(OptionItem("Fill Angle", "ARRAYEDIT Fill"));
                    items.Add(CadMenuItemViewModel.Separator());
                    items.Add(OptionItem("Base Point", "ARRAYEDIT Base"));
                    items.Add(OptionItem("Items", "ARRAYEDIT Items"));
                    items.Add(OptionItem("Rows", "ARRAYEDIT Rows"));
                    items.Add(OptionItem("Levels", "ARRAYEDIT Levels"));
                    items.Add(OptionItem("Rotate Items", "ARRAYEDIT ROTate"));
                    break;
                case CadArrayKind.Path:
                    items.Add(
                        Submenu(
                            "Method",
                            new[]
                            {
                                OptionItem("Divide", "ARRAYEDIT Method Divide"),
                                OptionItem("Measure", "ARRAYEDIT Method Measure"),
                            }
                        )
                    );
                    items.Add(CadMenuItemViewModel.Separator());
                    items.Add(OptionItem("Base Point", "ARRAYEDIT Base"));
                    items.Add(OptionItem("Items", "ARRAYEDIT Items"));
                    items.Add(OptionItem("Rows", "ARRAYEDIT Rows"));
                    items.Add(OptionItem("Levels", "ARRAYEDIT Levels"));
                    items.Add(OptionItem("Align Items", "ARRAYEDIT Align"));
                    items.Add(OptionItem("Z Direction", "ARRAYEDIT Z"));
                    break;
                default:
                    items.Add(OptionItem("Base Point", "ARRAYEDIT Base"));
                    items.Add(OptionItem("Columns", "ARRAYEDIT Columns"));
                    items.Add(OptionItem("Rows", "ARRAYEDIT Rows"));
                    items.Add(OptionItem("Levels", "ARRAYEDIT Levels"));
                    break;
            }

            return Submenu("Array", items);
        }

        /// <summary>
        /// Dimension Style of the dimension menu: Save as New Style, the drawing's first six dimension styles, each setting the
        /// dimensions selected to it, as AutoCAD lists the six it used last, and Other, which opens a menu of the styles beyond
        /// the six. Save as New Style takes the style and overrides of the dimension selected as the current ones, as -DIMSTYLE
        /// Restore does with a dimension picked, then asks the name of the new style on the command line (-DIMSTYLE Save); it is
        /// grey for more than one dimension.
        /// </summary>
        private CadMenuItemViewModel DimensionStyleMenu(IReadOnlyList<string> handles)
        {
            var styles = new List<CadMenuItemViewModel>
            {
                handles.Count == 1 && HasCommand("-DIMSTYLE")
                    ? new CadMenuItemViewModel(
                        "Save as New Style...",
                        () => SaveDimensionStyleOf(handles[0]),
                        accessKey: 'S'
                    )
                    : Grey(
                        "Save as New Style...",
                        "Select one dimension to save its style and overrides as a new style.",
                        'S'
                    ),
            };
            List<string> all = CadDimStyleEditor.Styles(_current.Document.Database).Select(s => s.Name).ToList();
            List<string> names = all.Take(6).ToList();

            if (names.Count > 0)
            {
                styles.Add(CadMenuItemViewModel.Separator());
                styles.AddRange(names.Select(n => PropertyItem(n, handles, "Dim style", n)));
            }

            styles.Add(
                Submenu("Other...", all.Skip(6).Select(n => PropertyItem(n, handles, "Dim style", n)).ToList(), 'O')
            );
            return Submenu("Dimension Style", styles, 'D');
        }

        /// <summary>
        /// Save as New Style: -DIMSTYLE Restore with the dimension picked makes its style and overrides the current ones, and
        /// -DIMSTYLE Save then asks the name of the style on the command line.
        /// </summary>
        private void SaveDimensionStyleOf(string handle)
        {
            if (_current == null || _current.Session.IsRunning || RefusedWhileOpening("-DIMSTYLE"))
            {
                return;
            }

            CadCommandSession session = _current.Session;
            StartCommand("-DIMSTYLE");

            if (!session.IsRunning)
            {
                return;
            }

            session.Feed("Restore");

            if (session.IsRunning)
            {
                session.Feed(string.Empty);
            }

            if (session.IsRunning)
            {
                session.FeedSelection(new[] { handle });
            }

            if (!session.IsRunning)
            {
                StartCommand("-DIMSTYLE");

                if (session.IsRunning)
                {
                    session.Feed("Save");
                }
            }

            SyncHistory();
            RunAfterCommand();
        }

        /// <summary>
        /// The items of a dimension menu that belong to dimensional constraints: Edit Constraint starts -PARAMETERS on the
        /// parameter the dimension shows, with Edit answered and its name, and leaves "Enter expression" for the answer, as
        /// the Parameters Manager's edit does; Dimension Name Format gives the dimensions selected the words of Value, Name or
        /// Name and Expression (their name format, kept in the words the dimension shows). Both are grey where the dimensions
        /// selected are no dimensional constraints (a DIMLINEAR is not one; DCCONVERT makes it one), or where the drawing has
        /// none.
        /// </summary>
        private List<CadMenuItemViewModel> ConstraintItems(IReadOnlyList<string> handles)
        {
            CadDocument document = _current.Document;
            const string NotOne = "Select a dimensional constraint; DCCONVERT turns a dimension into one.";
            string name = handles.Count == 1 ? CadParameters.ConstraintNameOf(document, handles[0]) : null;
            bool any = handles.Any(h => CadParameters.ConstraintNameOf(document, h) != null);
            CadMenuItemViewModel edit =
                name != null && HasCommand("-PARAMETERS")
                    ? new CadMenuItemViewModel("Edit Constraint", () => EditConstraint(name))
                    : Grey("Edit Constraint", handles.Count == 1 ? NotOne : "Select one dimensional constraint.");
            string[] formats = { "Name", "Value", "Name and Expression" };
            int[] numbers = { 0, 1, 2 };
            var format = new List<CadMenuItemViewModel>();

            for (int i = 0; i < 3; i++)
            {
                int number = numbers[i];
                format.Add(
                    any
                        ? new CadMenuItemViewModel(formats[i], () =>
                            ConstraintsEdit(() => CadParameters.SetNameFormat(_current.Document, handles, number))
                        )
                        : Grey(formats[i], NotOne)
                );
            }

            // AutoCAD lists Value, Name, Name and Expression.
            format = new List<CadMenuItemViewModel> { format[1], format[0], format[2] };
            return new List<CadMenuItemViewModel> { edit, Submenu("Dimension Name Format", format) };
        }

        /// <summary>Edit Constraint: -PARAMETERS Edit on the parameter, the new expression left to be typed.</summary>
        private void EditConstraint(string name)
        {
            if (_current == null || _current.Session.IsRunning || RefusedWhileOpening("-PARAMETERS"))
            {
                return;
            }

            CadCommandSession session = _current.Session;
            StartCommand("-PARAMETERS");

            if (session.IsRunning)
            {
                session.Feed("Edit");
            }

            if (session.IsRunning)
            {
                session.Feed(name);
            }

            SyncHistory();
            RunAfterCommand();
        }

        /// <summary>An edit of dimensional constraints from the menu, refused or failed said on the command line.</summary>
        private void ConstraintsEdit(Func<CadEditResult> edit)
        {
            if (_current == null || _current.Session.IsRunning || RefusedWhileOpening(string.Empty))
            {
                return;
            }

            CadEditResult result = edit();

            if (!result.Succeeded)
            {
                Say(result.Message);
            }
        }

        /// <summary>
        /// Annotative Object Scale of AutoCAD's object menus: Add Current Scale (AIOBJECTSCALEADD), Delete Current Scale
        /// (AIOBJECTSCALEREMOVE) and Add/Delete Scales... (OBJECTSCALE) on the objects selected; Synchronize Multiple-scale
        /// Positions grey, the presenter having no ANNORESET.
        /// </summary>
        private CadMenuItemViewModel AnnotativeScaleMenu() =>
            Submenu(
                "Annotative Object Scale",
                new[]
                {
                    OnSelection("Add Current Scale", "AIOBJECTSCALEADD", 'A'),
                    OnSelection("Delete Current Scale", "AIOBJECTSCALEREMOVE", 'D'),
                    OnSelection("Add/Delete Scales...", "OBJECTSCALE", 'c'),
                    CadMenuItemViewModel.Separator(),
                    Grey(
                        "Synchronize Multiple-scale Positions",
                        "Not built: the presenter does not read or move the position an annotative object keeps for each of its scales.",
                        'S'
                    ),
                }
            );

        /// <summary>Polyline of the polyline menus: PEDIT and its options on the polyline selected, as AutoCAD's macros run them.</summary>
        private CadMenuItemViewModel PolylineMenu(bool space)
        {
            var items = new List<CadMenuItemViewModel>
            {
                OnSelection("Edit Polyline", "PEDIT", 'E'),
                CadMenuItemViewModel.Separator(),
                OnSelection("Close", "PEDIT Close ;", 'C'),
                OnSelection("Open", "PEDIT Open ;", 'O'),
                CadMenuItemViewModel.Separator(),
                OnSelection("Join", "PEDIT Join", 'J'),
                OnSelection("Reverse", "PEDIT Reverse ;", 'R'),
            };

            // The width is typed, and PEDIT then asks its options again, as AutoCAD's macro pauses for it.
            if (!space)
            {
                items.Add(OnSelection("Width", "PEDIT Width", 'W'));
            }

            items.Add(CadMenuItemViewModel.Separator());

            if (!space)
            {
                items.Add(OnSelection("Curve Fit", "PEDIT Fit ;", 'F'));
            }

            items.Add(OnSelection("Spline Fit", "PEDIT Spline ;", 'S'));
            items.Add(OnSelection("Decurve", "PEDIT Decurve ;", 'D'));
            return Submenu("Polyline", items);
        }

        /// <summary>
        /// Spline of the spline menu: SPLINEDIT run on the spline selected with the options AutoCAD's macros give it, in the
        /// words of AutoCAD 2021's SPLINEDIT (its Fit data, Edit vertex, Reverse and convert to Polyline), a semicolon ending the
        /// command where the macro does: Display Fit Points is Fit data and eXit, Display Control Vertices Fit data and Purge, Add
        /// Fit Point and Add Fit Kink Fit data's Add and Kink, Add Control Vertex, Delete Control Vertex and Elevate Order Edit vertex's
        /// Add, Delete and Elevate order. 3D Edit Bar is grey, the presenter having no 3DEDITBAR.
        /// </summary>
        private CadMenuItemViewModel SplineMenu() =>
            Submenu(
                "Spline",
                new[]
                {
                    OnSelection("Display Fit Points", "SPLINEDIT F X ;", 'F'),
                    OnSelection("Display Control Vertices", "SPLINEDIT F P ;", 'C'),
                    CadMenuItemViewModel.Separator(),
                    OnSelection("Add Fit Point", "SPLINEDIT F A", 'P'),
                    OnSelection("Add Fit Kink", "SPLINEDIT F K", 'K'),
                    CadMenuItemViewModel.Separator(),
                    OnSelection("Add Control Vertex", "SPLINEDIT E A", 'V'),
                    OnSelection("Delete Control Vertex", "SPLINEDIT E D", 'D'),
                    OnSelection("Elevate Order", "SPLINEDIT E E", 'E'),
                    CadMenuItemViewModel.Separator(),
                    NotBuilt("3D Edit Bar", 'B'),
                    OnSelection("Convert to Polyline", "SPLINEDIT P ;", 'P'),
                    OnSelection("Join", "SPLINEDIT J", 'J'),
                    OnSelection("Reverse Direction", "SPLINEDIT R ;", 'R'),
                    OnSelection("Close", "SPLINEDIT C ;", 'o'),
                },
                'S'
            );

        /// <summary>
        /// The viewport menus: Display Viewport Objects and Display Locked set On and Display locked of the viewports selected,
        /// as Properties does; Remove Viewport Overrides for All Layers takes every layer's overrides out of them, as the Layer
        /// manager does; Viewport Clip runs VPCLIP and Maximize Viewport VPMAX on the viewport selected; Shade plot grey.
        /// </summary>
        private List<CadMenuItemViewModel> ViewportMenu(IReadOnlyList<string> handles) =>
            new List<CadMenuItemViewModel>
            {
                OnSelection("Maximize Viewport", "VPMAX", 'M'),
                OnSelection("Viewport Clip", "VPCLIP", 'V'),
                Submenu(
                    "Display Viewport Objects",
                    new[]
                    {
                        PropertyItem("Yes", handles, "On", "Yes", 'Y'),
                        PropertyItem("No", handles, "On", "No", 'N'),
                    },
                    'D'
                ),
                Submenu(
                    "Display Locked",
                    new[]
                    {
                        PropertyItem("Yes", handles, "Display locked", "Yes", 'Y'),
                        PropertyItem("No", handles, "Display locked", "No", 'N'),
                    },
                    'L'
                ),
                new CadMenuItemViewModel(
                    "Remove Viewport Overrides for All Layers",
                    () => RemoveViewportOverrides(handles),
                    accessKey: 'i'
                ),
                Submenu(
                    "Shade plot",
                    new[]
                    {
                        NotBuilt("As Displayed", 'A'),
                        NotBuilt("Wireframe", 'W'),
                        NotBuilt("Hidden", 'H'),
                        NotBuilt("Rendered", 'R'),
                    },
                    'S'
                ),
            };

        /// <summary>
        /// The table menu of AutoCAD's table module, for a whole table selected: Table Style grey; Size Columns Equally and Size
        /// Rows Equally give every column or row the mean, one undo step; Remove All Property Overrides takes what every cell
        /// holds over the table style away; Export runs TABLEEXPORT on the table; Table Indicator Color as TABLEINDICATOR's colour.
        /// </summary>
        /// <summary>Why the starting table of a table style cannot be saved or set: the presenter keeps no starting table in a style.</summary>
        private const string StartingTable =
            "Not built: a table style keeps no starting table here, so a table cannot be saved as one or set as one.";

        private List<CadMenuItemViewModel> TableMenu(string handle) =>
            new List<CadMenuItemViewModel>
            {
                Submenu(
                    "Table Style",
                    new[]
                    {
                        Grey("Save as New Table Style...", StartingTable),
                        Grey("Set As Table in Current Table Style", StartingTable),
                    }
                ),
                new CadMenuItemViewModel("Size Columns Equally", () => SizeTableEqually(handle, true)),
                new CadMenuItemViewModel("Size Rows Equally", () => SizeTableEqually(handle, false)),
                new CadMenuItemViewModel("Remove All Property Overrides", () => TableEdit(d =>
                    {
                        DxfCellRange whole = WholeTable(d, handle);
                        return whole == null
                            ? CadEditResult.Refuse("The table is no longer in the drawing.")
                            : CadTableEditor.RemoveOverrides(d, handle, whole);
                    })),
                OnSelection("Export...", "TABLEEXPORT"),
                new CadMenuItemViewModel("Table Indicator Color...", PickTableIndicatorColor),
            };

        /// <summary>Every column (or row) of a table given the mean of their widths (or heights), one undo step.</summary>
        private void SizeTableEqually(string handle, bool columns)
        {
            TableEdit(d =>
            {
                if (!(d.FindEntity(handle) is DxfTable table))
                {
                    return CadEditResult.Refuse("The table is no longer in the drawing.");
                }

                int count = columns ? table.NumColumns : table.NumRows;

                if (count <= 0)
                {
                    return CadEditResult.Refuse(columns ? "The table has no columns." : "The table has no rows.");
                }

                double sum = 0.0;

                for (int k = 0; k < count; k++)
                {
                    sum += columns ? table.ColumnWidth(k) : table.RowHeight(k);
                }

                double[] sizes = Enumerable.Repeat(sum / count, count).ToArray();
                return columns
                    ? CadTableEditor.SetColumnWidths(d, handle, 0, sizes)
                    : CadTableEditor.SetRowHeights(d, handle, 0, sizes);
            });
        }

        /// <summary>The range of every cell of a table; null where the table is missing or empty.</summary>
        private static DxfCellRange WholeTable(CadDocument document, string handle) =>
            document.FindEntity(handle) is DxfTable table && table.NumRows > 0 && table.NumColumns > 0
                ? new DxfCellRange(0, 0, table.NumRows - 1, table.NumColumns - 1)
                : null;

        /// <summary>An edit of a table from the menu, refused or failed said on the command line.</summary>
        private void TableEdit(Func<CadDocument, CadEditResult> edit)
        {
            if (_current == null || _current.Session.IsRunning)
            {
                return;
            }

            CadEditResult result = edit(_current.Document);

            if (!result.Succeeded)
            {
                Say(result.Message);
            }
        }

        /// <summary>Remove Viewport Overrides for All Layers: every layer's overrides taken out of each viewport selected.</summary>
        private void RemoveViewportOverrides(IReadOnlyList<string> handles)
        {
            if (_current == null || _current.Session.IsRunning)
            {
                return;
            }

            CadDocument document = _current.Document;
            List<string> layers = document.Database.LayerTable.Select(l => l.Name).ToList();
            document.BeginGroup("LAYER");

            try
            {
                foreach (string handle in handles)
                {
                    CadEditResult result = CadViewportLayerEditor.RemoveOverrides(document, layers, handle);

                    if (!result.Succeeded)
                    {
                        Say(result.Message);
                    }
                }
            }
            finally
            {
                document.EndGroup();
            }
        }

        /// <summary>An item that sets a row of Properties on the objects selected, as "Precision" to "0.00".</summary>
        private CadMenuItemViewModel PropertyItem(
            string header,
            IReadOnlyList<string> handles,
            string label,
            string value,
            char key = '\0'
        ) =>
            new CadMenuItemViewModel(
                header,
                () =>
                {
                    if (_current == null || _current.Session.IsRunning)
                    {
                        return;
                    }

                    CadEditResult result = SetOnOpenLayers(handles.ToList(), label, value);

                    if (!result.Succeeded)
                    {
                        Say(result.Message);
                    }
                },
                accessKey: key
            );

        /// <summary>
        /// AutoCAD's OLE menu of the Edit menu, for objects selected that include an OLE frame: Open (OLEOPEN, the application of
        /// the object opened on its document), Reset (OLERESET, the frame back to its size at 100 percent), Text Size... and
        /// Convert..., which are not built and are grey; null where none of the objects is an OLE frame.
        /// </summary>
        private CadMenuItemViewModel OleMenu()
        {
            CadDocument document = _current?.Document;

            if (document == null || !document.Selection.Handles.Any(h => document.FindEntity(h) is DxfOle2Frame))
            {
                return null;
            }

            return Submenu(
                "OLE",
                new[]
                {
                    OnSelection("Open", "OLEOPEN", 'O'),
                    CadMenuItemViewModel.Separator(),
                    OnSelection("Reset", "OLERESET", 'R'),
                    NotBuilt("Text Size...", 'T'),
                    CadMenuItemViewModel.Separator(),
                    NotBuilt("Convert...", 'C'),
                }
            );
        }

        /// <summary>
        /// An item that runs a command on the objects selected, as AutoCAD's object menus run their macros on the pickfirst set:
        /// "PEDIT Close ;" starts PEDIT, gives the object selected to its first prompt, then each word after it to the
        /// prompts that follow, a semicolon being Enter as in AutoCAD's macros. Grey where the drawing has no such command.
        /// </summary>
        private CadMenuItemViewModel OnSelection(string header, string line, char key = '\0')
        {
            string[] words = line.Split(' ');
            return HasCommand(words[0])
                ? new CadMenuItemViewModel(header, () => RunOnSelection(words), accessKey: key)
                : NotBuilt(header, key);
        }

        /// <summary>A command started on the objects selected, the words after its name answering its prompts in turn.</summary>
        private void RunOnSelection(IReadOnlyList<string> words)
        {
            if (_current == null)
            {
                return;
            }

            CadCommandSession session = _current.Session;
            var handles = new List<string>(_current.Document.Selection.Handles);
            handles.Sort(StringComparer.OrdinalIgnoreCase);
            StartCommand(words[0]);

            // The objects selected go to the first prompt for objects, as AutoCAD's command takes its pickfirst set, which may
            // come after an option: "DIMOVERRIDE Clear" asks "Select objects:" once Clear is answered.
            bool taken = false;

            void Supply()
            {
                if (taken || handles.Count == 0 || session.Prompt == null)
                {
                    return;
                }

                if (session.Prompt.Kind == CadPromptKind.Entity)
                {
                    session.FeedSelection(new[] { handles[0] });
                    taken = true;
                }
                else if (session.Prompt.Kind == CadPromptKind.Selection)
                {
                    session.FeedSelection(handles);
                    session.Enter();
                    taken = true;
                }
            }

            Supply();

            for (int i = 1; i < words.Count && session.IsRunning; i++)
            {
                session.Feed(words[i] == ";" ? string.Empty : words[i]);
                Supply();
            }

            SyncHistory();
            RunAfterCommand();
        }
    }
}
