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
                            CadTexts.Get("ui.main.precision"),
                            Enumerable
                                .Range(0, 7)
                                .Select(p => p == 0 ? "0" : "0." + new string('0', p))
                                .Select(p => PropertyItem(p, handles, CadTexts.Get("ui.main.precision"), p))
                                .ToList(),
                            'r'
                        )
                    );
                    items.Add(OnSelection(CadTexts.Get("ui.main.remove-style-overrides"), "DIMOVERRIDE Clear", 'O'));
                    items.AddRange(ConstraintItems(handles));
                    items.Add(AnnotativeScaleMenu());
                    break;
                case "TEXT" when one:
                    items.Add(
                        new CadMenuItemViewModel(
                            CadTexts.Get("ui.main.edit"),
                            () => EditTextAt(handles[0]),
                            accessKey: 'i'
                        )
                    );
                    items.Add(AnnotativeScaleMenu());
                    break;
                case "MTEXT" when one:
                    items.Add(
                        new CadMenuItemViewModel(
                            CadTexts.Get("ui.main.mtext-edit"),
                            () => EditTextAt(handles[0]),
                            accessKey: 'i'
                        )
                    );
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
                        items.Add(OnSelection(CadTexts.Get("ui.main.hatch-edit"), "HATCHEDIT"));
                    }

                    items.Add(OnSelection(CadTexts.Get("ui.main.set-origin"), "HATCHSETORIGIN"));

                    if (one)
                    {
                        items.Add(OnSelection(CadTexts.Get("ui.main.set-boundary"), "HATCHSETBOUNDARY"));
                        items.Add(OnSelection(CadTexts.Get("ui.main.generate-boundary"), "HATCHGENERATEBOUNDARY"));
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
                    items.Add(
                        Submenu(
                            CadTexts.Get("ui.main.polygon-mesh"),
                            new[] { NotBuilt(CadTexts.Get("ui.main.edit-2"), 'E') }
                        )
                    );
                    break;
                case "SPLINE" when one:
                    items.Add(SplineMenu());
                    break;
                case "BLOCKREF" when one:
                case "ATTBLOCKREF" when one:
                    items.Add(OnSelection(CadTexts.Get("ui.main.reset-block"), "RESETBLOCK", 'R'));
                    items.Add(MenuCommand(CadTexts.Get("ui.main.block-editor"), "BEDIT"));
                    items.Add(MenuCommand(CadTexts.Get("ui.main.edit-block-in-place"), "REFEDIT", 'i'));

                    if (kinds.Min == "ATTBLOCKREF")
                    {
                        items.Add(OnSelection(CadTexts.Get("ui.main.edit-attribute"), "EATTEDIT", 'u'));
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
                        items.Add(MenuCommand(CadTexts.Get("ui.main.edit-xref-in-place"), "REFEDIT", 'd'));
                    }

                    items.Add(OnSelection(CadTexts.Get("ui.main.open-xref"), "XOPEN", 'X'));
                    items.Add(OnSelection(CadTexts.Get("ui.main.clip-xref"), "XCLIP", 'i'));
                    items.Add(MenuCommand(CadTexts.Get("ui.main.external-references"), "EXTERNALREFERENCES", 'n'));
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
                            CadTexts.Get("ui.main.image"),
                            new[]
                            {
                                OnSelection(CadTexts.Get("ui.main.adjust"), "IMAGEADJUST"),
                                one
                                    ? OnSelection(CadTexts.Get("ui.main.clip"), "IMAGECLIP")
                                    : Grey(
                                        CadTexts.Get("ui.main.clip"),
                                        CadTexts.Get("ui.main.tip.imageclip-clips-one-image-at-a")
                                    ),
                                OnSelection(CadTexts.Get("ui.main.transparency-2"), "TRANSPARENCY"),
                                MenuCommand(CadTexts.Get("ui.main.external-references-2"), "EXTERNALREFERENCES"),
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
                OptionItem(CadTexts.Get("ui.main.edit-array"), "ARRAYEDIT"),
                CadMenuItemViewModel.Separator(),
                OptionItem(CadTexts.Get("ui.main.reset"), "ARRAYEDIT RESet"),
                OptionItem(CadTexts.Get("ui.main.edit-source-objects-in-place"), "ARRAYEDIT Source"),
                OptionItem(CadTexts.Get("ui.main.replace-item"), "ARRAYEDIT REPlace"),
                CadMenuItemViewModel.Separator(),
            };

            switch (array.Kind)
            {
                case CadArrayKind.Polar:
                    items.Add(OptionItem(CadTexts.Get("ui.main.angle-between-items"), "ARRAYEDIT Angle"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.fill-angle"), "ARRAYEDIT Fill"));
                    items.Add(CadMenuItemViewModel.Separator());
                    items.Add(OptionItem(CadTexts.Get("ui.main.base-point"), "ARRAYEDIT Base"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.items"), "ARRAYEDIT Items"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.rows"), "ARRAYEDIT Rows"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.levels"), "ARRAYEDIT Levels"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.rotate-items"), "ARRAYEDIT ROTate"));
                    break;
                case CadArrayKind.Path:
                    items.Add(
                        Submenu(
                            CadTexts.Get("ui.main.method"),
                            new[]
                            {
                                OptionItem(CadTexts.Get("ui.main.divide"), "ARRAYEDIT Method Divide"),
                                OptionItem(CadTexts.Get("ui.main.measure"), "ARRAYEDIT Method Measure"),
                            }
                        )
                    );
                    items.Add(CadMenuItemViewModel.Separator());
                    items.Add(OptionItem(CadTexts.Get("ui.main.base-point"), "ARRAYEDIT Base"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.items"), "ARRAYEDIT Items"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.rows"), "ARRAYEDIT Rows"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.levels"), "ARRAYEDIT Levels"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.align-items"), "ARRAYEDIT Align"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.z-direction"), "ARRAYEDIT Z"));
                    break;
                default:
                    items.Add(OptionItem(CadTexts.Get("ui.main.base-point"), "ARRAYEDIT Base"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.columns"), "ARRAYEDIT Columns"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.rows"), "ARRAYEDIT Rows"));
                    items.Add(OptionItem(CadTexts.Get("ui.main.levels"), "ARRAYEDIT Levels"));
                    break;
            }

            return Submenu(CadTexts.Get("ui.main.array"), items);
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
                        CadTexts.Get("ui.main.save-as-new-style"),
                        () => SaveDimensionStyleOf(handles[0]),
                        accessKey: 'S'
                    )
                    : Grey(
                        CadTexts.Get("ui.main.save-as-new-style"),
                        CadTexts.Get("ui.main.tip.select-one-dimension-to-save-its"),
                        'S'
                    ),
            };
            List<string> all = CadDimStyleEditor.Styles(_current.Document.Database).Select(s => s.Name).ToList();
            List<string> names = all.Take(6).ToList();

            if (names.Count > 0)
            {
                styles.Add(CadMenuItemViewModel.Separator());
                styles.AddRange(names.Select(n => PropertyItem(n, handles, CadTexts.Get("ui.main.dim-style"), n)));
            }

            styles.Add(
                Submenu(
                    CadTexts.Get("ui.main.other-text"),
                    all.Skip(6).Select(n => PropertyItem(n, handles, CadTexts.Get("ui.main.dim-style"), n)).ToList(),
                    'O'
                )
            );
            return Submenu(CadTexts.Get("ui.main.dimension-style"), styles, 'D');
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

            session.Feed("Restore"); // not translated: a keyword of the command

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
                    session.Feed("Save"); // not translated: a keyword of the command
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
            var NotOne = CadTexts.Get("ui.main.select-a-dimensional-constraint-dcconvert-turns");
            string name = handles.Count == 1 ? CadParameters.ConstraintNameOf(document, handles[0]) : null;
            bool any = handles.Any(h => CadParameters.ConstraintNameOf(document, h) != null);
            CadMenuItemViewModel edit =
                name != null && HasCommand("-PARAMETERS")
                    ? new CadMenuItemViewModel(CadTexts.Get("ui.main.edit-constraint"), () => EditConstraint(name))
                    : Grey(
                        CadTexts.Get("ui.main.edit-constraint"),
                        handles.Count == 1 ? NotOne : CadTexts.Get("ui.main.tip.select-one-dimensional-constraint")
                    );
            string[] formats =
            {
                CadTexts.Get("ui.main.name"),
                CadTexts.Get("ui.main.value"),
                CadTexts.Get("ui.main.name-and-expression"),
            };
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
            return new List<CadMenuItemViewModel>
            {
                edit,
                Submenu(CadTexts.Get("ui.main.dimension-name-format"), format),
            };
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
                session.Feed("Edit"); // not translated: a keyword of the command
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
                CadTexts.Get("ui.main.annotative-object-scale"),
                new[]
                {
                    OnSelection(CadTexts.Get("ui.main.add-current-scale"), "AIOBJECTSCALEADD", 'A'),
                    OnSelection(CadTexts.Get("ui.main.delete-current-scale"), "AIOBJECTSCALEREMOVE", 'D'),
                    OnSelection(CadTexts.Get("ui.main.add-delete-scales"), "OBJECTSCALE", 'c'),
                    CadMenuItemViewModel.Separator(),
                    Grey(
                        CadTexts.Get("ui.main.synchronize-multiple-scale-positions"),
                        CadTexts.Get("ui.main.tip.not-built-the-presenter-does-not"),
                        'S'
                    ),
                }
            );

        /// <summary>Polyline of the polyline menus: PEDIT and its options on the polyline selected, as AutoCAD's macros run them.</summary>
        private CadMenuItemViewModel PolylineMenu(bool space)
        {
            var items = new List<CadMenuItemViewModel>
            {
                OnSelection(CadTexts.Get("ui.main.edit-polyline"), "PEDIT", 'E'),
                CadMenuItemViewModel.Separator(),
                OnSelection(CadTexts.Get("ui.main.close"), "PEDIT Close ;", 'C'),
                OnSelection(CadTexts.Get("ui.main.open-3"), "PEDIT Open ;", 'O'),
                CadMenuItemViewModel.Separator(),
                OnSelection(CadTexts.Get("ui.main.join"), "PEDIT Join", 'J'),
                OnSelection(CadTexts.Get("ui.main.reverse"), "PEDIT Reverse ;", 'R'),
            };

            // The width is typed, and PEDIT then asks its options again, as AutoCAD's macro pauses for it.
            if (!space)
            {
                items.Add(OnSelection(CadTexts.Get("ui.main.width"), "PEDIT Width", 'W'));
            }

            items.Add(CadMenuItemViewModel.Separator());

            if (!space)
            {
                items.Add(OnSelection(CadTexts.Get("ui.main.curve-fit"), "PEDIT Fit ;", 'F'));
            }

            items.Add(OnSelection(CadTexts.Get("ui.main.spline-fit"), "PEDIT Spline ;", 'S'));
            items.Add(OnSelection(CadTexts.Get("ui.main.decurve"), "PEDIT Decurve ;", 'D'));
            return Submenu(CadTexts.Get("ui.main.polyline"), items);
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
                CadTexts.Get("ui.main.spline"),
                new[]
                {
                    OnSelection(CadTexts.Get("ui.main.display-fit-points"), "SPLINEDIT F X ;", 'F'),
                    OnSelection(CadTexts.Get("ui.main.display-control-vertices"), "SPLINEDIT F P ;", 'C'),
                    CadMenuItemViewModel.Separator(),
                    OnSelection(CadTexts.Get("ui.main.add-fit-point"), "SPLINEDIT F A", 'P'),
                    OnSelection(CadTexts.Get("ui.main.add-fit-kink"), "SPLINEDIT F K", 'K'),
                    CadMenuItemViewModel.Separator(),
                    OnSelection(CadTexts.Get("ui.main.add-control-vertex"), "SPLINEDIT E A", 'V'),
                    OnSelection(CadTexts.Get("ui.main.delete-control-vertex"), "SPLINEDIT E D", 'D'),
                    OnSelection(CadTexts.Get("ui.main.elevate-order"), "SPLINEDIT E E", 'E'),
                    CadMenuItemViewModel.Separator(),
                    NotBuilt(CadTexts.Get("ui.main.3d-edit-bar"), 'B'),
                    OnSelection(CadTexts.Get("ui.main.convert-to-polyline"), "SPLINEDIT P ;", 'P'),
                    OnSelection(CadTexts.Get("ui.main.join"), "SPLINEDIT J", 'J'),
                    OnSelection(CadTexts.Get("ui.main.reverse-direction"), "SPLINEDIT R ;", 'R'),
                    OnSelection(CadTexts.Get("ui.main.close"), "SPLINEDIT C ;", 'o'),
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
                OnSelection(CadTexts.Get("ui.main.maximize-viewport"), "VPMAX", 'M'),
                OnSelection(CadTexts.Get("ui.main.viewport-clip"), "VPCLIP", 'V'),
                Submenu(
                    CadTexts.Get("ui.main.display-viewport-objects"),
                    new[]
                    {
                        PropertyItem(CadTexts.Get("ui.main.yes"), handles, CadTexts.Get("ui.main.on"), "Yes", 'Y'),
                        PropertyItem(CadTexts.Get("ui.main.no"), handles, CadTexts.Get("ui.main.on"), "No", 'N'),
                    },
                    'D'
                ),
                Submenu(
                    CadTexts.Get("ui.main.display-locked"),
                    new[]
                    {
                        PropertyItem(
                            CadTexts.Get("ui.main.yes"),
                            handles,
                            CadTexts.Get("ui.main.display-locked-2"),
                            "Yes",
                            'Y'
                        ),
                        PropertyItem(
                            CadTexts.Get("ui.main.no"),
                            handles,
                            CadTexts.Get("ui.main.display-locked-2"),
                            "No",
                            'N'
                        ),
                    },
                    'L'
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.remove-viewport-overrides-for-all-layers"),
                    () => RemoveViewportOverrides(handles),
                    accessKey: 'i'
                ),
                Submenu(
                    CadTexts.Get("ui.main.shade-plot"),
                    new[]
                    {
                        NotBuilt(CadTexts.Get("ui.main.as-displayed"), 'A'),
                        NotBuilt(CadTexts.Get("ui.main.wireframe"), 'W'),
                        NotBuilt(CadTexts.Get("ui.main.hidden"), 'H'),
                        NotBuilt(CadTexts.Get("ui.main.rendered"), 'R'),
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
        private static string StartingTable => CadTexts.Get("ui.main.not-built-a-table-style-keeps");

        private List<CadMenuItemViewModel> TableMenu(string handle) =>
            new List<CadMenuItemViewModel>
            {
                Submenu(
                    CadTexts.Get("ui.main.table-style"),
                    new[]
                    {
                        Grey(CadTexts.Get("ui.main.save-as-new-table-style"), StartingTable),
                        Grey(CadTexts.Get("ui.main.set-as-table-in-current-table"), StartingTable),
                    }
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.size-columns-equally"), () =>
                    SizeTableEqually(handle, true)
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.size-rows-equally"), () =>
                    SizeTableEqually(handle, false)
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.remove-all-property-overrides"), () => TableEdit(d =>
                    {
                        DxfCellRange whole = WholeTable(d, handle);
                        return whole == null
                            ? CadEditResult.Refuse(CadTexts.Get("ui.main.the-table-is-no-longer-in"))
                            : CadTableEditor.RemoveOverrides(d, handle, whole);
                    })),
                OnSelection(CadTexts.Get("ui.main.export"), "TABLEEXPORT"),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.table-indicator-color-2"), PickTableIndicatorColor),
            };

        /// <summary>Every column (or row) of a table given the mean of their widths (or heights), one undo step.</summary>
        private void SizeTableEqually(string handle, bool columns)
        {
            TableEdit(d =>
            {
                if (!(d.FindEntity(handle) is DxfTable table))
                {
                    return CadEditResult.Refuse(CadTexts.Get("ui.main.the-table-is-no-longer-in"));
                }

                int count = columns ? table.NumColumns : table.NumRows;

                if (count <= 0)
                {
                    return CadEditResult.Refuse(
                        columns
                            ? CadTexts.Get("ui.main.the-table-has-no-columns")
                            : CadTexts.Get("ui.main.the-table-has-no-rows")
                    );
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
                    OnSelection(CadTexts.Get("ui.main.open-3"), "OLEOPEN", 'O'),
                    CadMenuItemViewModel.Separator(),
                    OnSelection(CadTexts.Get("ui.main.reset"), "OLERESET", 'R'),
                    NotBuilt(CadTexts.Get("ui.main.text-size"), 'T'),
                    CadMenuItemViewModel.Separator(),
                    NotBuilt(CadTexts.Get("ui.main.convert"), 'C'),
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
