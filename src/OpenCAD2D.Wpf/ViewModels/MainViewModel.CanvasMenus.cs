using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The canvas's right-click menus, as AutoCAD 2021's with its default SHORTCUTMENU 11: the Default, Edit, Command and
    /// Grips menus of its menu file, their items in its order with its access keys, each mapped to the presenter's own command;
    /// an item the presenter does not build is grey, with "Not built yet." (SteeringWheels), and the Action Recorder and the 3D ones (Subobject Selection Filter, 3D Osnap) are left
    /// out.
    /// </summary>
    public sealed partial class MainViewModel
    {
        /// <summary>
        /// Gets the menu a right-click on the canvas shows, as AutoCAD 2021's: with no command running, the cell menu where
        /// cells of a table are selected (<see cref="TableCellViewModel.Menu"/>), the Edit menu where objects are selected, the
        /// Default menu where none is (an extension adds items to the Edit menu, <see cref="CadWorkspaceExtension.CanvasMenuItems"/>); while a grip edit runs, the Grips menu; while a command runs whose prompt offers options,
        /// the Command menu. A prompt with no options, as "Specify first point:" or "Select objects:", has none: a right-click
        /// there is Enter, as AutoCAD's SHORTCUTMENU 11 has it. SHORTCUTMENU (<see cref="GlobalSettings.ShortcutMenu"/>) set
        /// otherwise is weighed as AutoCAD weighs it: without 1 no Default menu, without 2 no Edit or cell menu, with 4 the
        /// Command menu at every prompt, with neither 4 nor 8 none; no menu is Enter.
        /// <para>
        /// The Default menu: Repeat and the command run last (once one has run), Clipboard (Cut, Copy, Copy with Base Point,
        /// Paste, Paste as Block, Paste to Original Coordinates), Isolate, Undo, Redo, Pan, Zoom, SteeringWheels,
        /// Convert PS to MS (Convert MS to PS on the paper; SPACETRANS), Quick Select..., QuickCalc, Find... and Options.... The
        /// Edit menu: Repeat, the items of
        /// the object menu AutoCAD merges in for the objects selected (Edit... for one text, Polyline for one polyline, Size
        /// Columns Equally and the rest for one table, Display Locked for viewports, Array for one associative array; none for objects of more than one kind),
        /// Clipboard, Isolate, Erase, Move, Copy Selection, Scale, Rotate, Draw Order, Group, Add Selected, Select Similar,
        /// Deselect All, Quick Select..., QuickCalc, Find..., Properties and Quick Properties. The Command menu: Enter, Cancel,
        /// Recent Input (the answers given at prompts of the kind asked, <see cref="CadCommandSession.RecentInput"/>, where there
        /// are any and INPUTHISTORYMODE offers them), the prompt's options ("Close" and "Undo" at LINE's third point), Osnap Overrides (the items of
        /// <see cref="SnapOverrideMenu"/>, grey where no point or object is asked), Pan and Zoom, which run 'PAN and 'ZOOM inside the
        /// command (grey in ZOOM), SteeringWheels and QuickCalc. The Grips menu: Enter, Stretch, Move, Rotate, Scale, Mirror,
        /// Base Point, Copy, Reference (in ROTATE and SCALE), Undo and Exit.
        /// </para>
        /// </summary>
        /// <returns>The items, made anew each time the menu opens; null for no menu.</returns>
        public IReadOnlyList<CadMenuItemViewModel> CanvasMenu()
        {
            if (_current == null)
            {
                return null;
            }

            CadCommandSession session = _current.Session;
            int shown = _settings.ShortcutMenu;

            if (session.IsRunning)
            {
                return !CadPicking.WantsCommandMenu(session, shown) ? null
                    : session.IsGripEditing ? GripsMenu(session)
                    : session.Prompt?.Realtime != CadRealtimeMode.None ? RealtimeMenu(session)
                    : CommandMenu(session);
            }

            bool selected = _tableCell != null || _current.Document.Selection.Count > 0;

            if ((shown & (selected ? 2 : 1)) == 0)
            {
                return null;
            }

            if (_tableCell != null)
            {
                return _tableCell.Menu();
            }

            return selected ? EditMenu(session) : DefaultMenu(session);
        }

        /// <summary>AutoCAD's Default menu (POP501), with nothing selected and no command running.</summary>
        private List<CadMenuItemViewModel> DefaultMenu(CadCommandSession session)
        {
            CadDocument document = _current.Document;

            // AutoCAD names the item by the space that is current: on the paper of a layout, model space to paper space.
            bool paper = !document.CurrentSpace.IsModel && document.ActiveViewport == null;
            List<CadMenuItemViewModel> items = RepeatItems(session);
            items.Add(ClipboardMenu());
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(IsolateMenu());
            items.Add(CadMenuItemViewModel.Separator());

            if (document.BlockEditor != null && !document.BlockEditor.IsCurrentDrawing)
            {
                items.Add(MenuCommand(CadTexts.Get("ui.main.block-table"), "BTABLE"));
                items.Add(MenuCommand(CadTexts.Get("ui.main.attribute-order"), "BATTORDER"));
                items.Add(MenuCommand(CadTexts.Get("ui.main.insertion-cycling-order"), "BCYCLEORDER"));
                items.Add(CadMenuItemViewModel.Separator());
            }

            items.Add(new CadMenuItemViewModel(CadTexts.Get("ui.main.undo"), () => Undo(), accessKey: 'U'));
            items.Add(new CadMenuItemViewModel(CadTexts.Get("ui.main.redo"), () => Redo(), accessKey: 'd'));
            items.Add(MenuCommand(CadTexts.Get("ui.main.pan"), "PAN", 'a'));
            items.Add(RealtimeZoomItem());
            items.Add(NotBuilt("SteeringWheels"));
            items.Add(CadMenuItemViewModel.Separator());

            // AutoCAD's item runs SPACETRANS, a length from one space to the other, not CHSPACE, which moves objects.
            items.Add(
                MenuCommand(
                    paper ? CadTexts.Get("ui.main.convert-ms-to-ps") : CadTexts.Get("ui.main.convert-ps-to-ms"),
                    "SPACETRANS",
                    'v'
                )
            );
            items.Add(MenuCommand(CadTexts.Get("ui.main.quick-select"), "QSELECT", 'Q'));
            items.Add(MenuCommand("QuickCalc", "QUICKCALC"));
            items.Add(MenuCommand(CadTexts.Get("ui.main.find"), "FIND", 'F'));
            List<CadMenuItemViewModel> tools = ToolMenu(Array.Empty<string>());

            if (tools.Count > 0)
            {
                items.Add(CadMenuItemViewModel.Separator());
                items.AddRange(tools);
                items.Add(CadMenuItemViewModel.Separator());
            }

            items.Add(MenuCommand(CadTexts.Get("ui.main.options"), "OPTIONS", 'O'));
            return items;
        }

        /// <summary>
        /// Enter for the real-time zoom of a menu's Zoom, only when ZOOM did start: where it could not (a text prompt, the nesting
        /// limit, an undefined ZOOM) the Enter would answer the prompt that waits instead.
        /// </summary>
        private void EnterWhenZooming()
        {
            if (Session?.Current?.Name == "ZOOM")
            {
                Enter();
            }
        }

        /// <summary>Zoom of the Default menu: ZOOM answered with Enter, which is its real-time zoom, as AutoCAD's item runs it.</summary>
        private CadMenuItemViewModel RealtimeZoomItem() =>
            HasCommand("ZOOM")
                ? new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.zoom"),
                    () =>
                    {
                        StartCommand("ZOOM");
                        EnterWhenZooming();
                    },
                    accessKey: 'Z'
                )
                : NotBuilt(CadTexts.Get("ui.main.zoom"), 'Z');

        /// <summary>
        /// The items the extensions add for the objects selected (<see cref="CadWorkspaceExtension.CanvasMenuItems"/>), made as the
        /// presenter's own, in the order the extensions were added; none where nothing is selected.
        /// </summary>
        private List<CadMenuItemViewModel> ExtensionMenu()
        {
            var made = new List<CadMenuItemViewModel>();
            CadDocument document = _current.Document;
            List<string> handles = SelectedHandles();

            if (handles == null)
            {
                return made;
            }

            foreach (CadWorkspaceExtension extension in _extensions)
            {
                // An extension that throws adds nothing: the others' items and the presenter's own are shown.
                try
                {
                    IReadOnlyList<CadExtensionMenuItem> items = extension.CanvasMenuItems(document, handles);

                    if (items != null)
                    {
                        made.AddRange(items.Select(Made).ToList());
                    }
                }
                catch (Exception exception) when (!(exception is OutOfMemoryException))
                {
                    GeometryHelperLog.Warn(
                        "MainViewModel: the menu items of the extension "
                            + extension.GetType().Name
                            + " were not read.",
                        exception
                    );
                }
            }

            return made;
        }

        // What the tools of OpenCAD2D.Mgd add for these objects, or for nothing selected.
        private List<CadMenuItemViewModel> ToolMenu(IReadOnlyList<string> handles) =>
            CadCodeHost.CanvasMenu?.Invoke(_current.Document, handles).Select(Made).ToList()
            ?? new List<CadMenuItemViewModel>();

        private static CadMenuItemViewModel Made(CadToolMenuItem item)
        {
            if (item.IsSeparator)
            {
                return CadMenuItemViewModel.Separator();
            }

            bool? ticked = item.IsChecked ? true : (bool?)null;
            CadMenuItemViewModel made =
                item.Run != null
                    ? new CadMenuItemViewModel(
                        item.Text,
                        item.Run,
                        item.IsEnabled,
                        isChecked: ticked,
                        accessKey: item.AccessKey
                    )
                    : new CadMenuItemViewModel(
                        item.Text,
                        item.IsEnabled,
                        item.Items.Select(Made).ToList(),
                        item.AccessKey,
                        ticked
                    );
            made.Picture = item.Icon;
            return made;
        }

        private static CadMenuItemViewModel Made(CadExtensionMenuItem item) =>
            item.IsSeparator ? CadMenuItemViewModel.Separator()
            : item.Action != null
                ? new CadMenuItemViewModel(item.Text, item.Action, item.IsEnabled, isChecked: item.IsChecked)
            : new CadMenuItemViewModel(
                item.Text,
                item.IsEnabled,
                item.Items.Select(Made).ToList(),
                isChecked: item.IsChecked
            );

        /// <summary>AutoCAD's Edit menu (POP502), with objects selected and no command running; the items of the objects first.</summary>
        private List<CadMenuItemViewModel> EditMenu(CadCommandSession session)
        {
            List<CadMenuItemViewModel> items = RepeatItems(session);
            List<CadMenuItemViewModel> own = ExtensionMenu();
            own.AddRange(PluginCanvasMenu());
            own.AddRange(ToolMenu(SelectedHandles() ?? new List<string>()));

            // What the extensions and the plugins add for the objects selected comes first, as the menu of an object does.
            if (own.Count > 0)
            {
                items.AddRange(own);
                items.Add(CadMenuItemViewModel.Separator());
            }

            List<CadMenuItemViewModel> objects = ObjectMenu();

            // The items of the objects selected come before the clipboard, as AutoCAD puts its object menus.
            if (objects.Count > 0)
            {
                items.AddRange(objects);
                items.Add(CadMenuItemViewModel.Separator());
            }

            // The hyperlink of an object selected has its own menu, before the clipboard's, as AutoCAD's shows it.
            CadMenuItemViewModel hyperlink = HyperlinkMenu();

            if (hyperlink != null)
            {
                items.Add(hyperlink);
                items.Add(CadMenuItemViewModel.Separator());
            }

            items.Add(ClipboardMenu());
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(IsolateMenu());
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(MenuCommand(CadTexts.Get("ui.main.erase"), "ERASE"));
            items.Add(MenuCommand(CadTexts.Get("ui.main.move"), "MOVE", 'M'));
            items.Add(MenuCommand(CadTexts.Get("ui.main.copy-selection"), "COPY", 'y'));
            items.Add(MenuCommand(CadTexts.Get("ui.main.scale"), "SCALE", 'l'));
            items.Add(MenuCommand(CadTexts.Get("ui.main.rotate"), "ROTATE", 'o'));
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.draw-order"),
                    true,
                    new[]
                    {
                        OptionItem(CadTexts.Get("ui.main.bring-to-front"), "DRAWORDER F", 'F'),
                        OptionItem(CadTexts.Get("ui.main.send-to-back"), "DRAWORDER B", 'B'),
                        CadMenuItemViewModel.Separator(),
                        OptionItem(CadTexts.Get("ui.main.bring-above-objects"), "DRAWORDER A", 'A'),
                        OptionItem(CadTexts.Get("ui.main.send-under-objects"), "DRAWORDER U", 'U'),
                    },
                    'w'
                )
            );
            items.Add(
                Submenu(
                    CadTexts.Get("ui.main.group"),
                    new[]
                    {
                        MenuCommand(CadTexts.Get("ui.main.group"), "GROUP"),
                        MenuCommand(CadTexts.Get("ui.main.ungroup"), "UNGROUP"),
                        OptionItem(CadTexts.Get("ui.main.add-to-group"), "GROUPEDIT Add"),
                        OptionItem(CadTexts.Get("ui.main.remove-from-group"), "GROUPEDIT Remove"),
                    }
                )
            );

            // The OLE menu of an object that is an OLE frame, after Group as AutoCAD's shows it.
            CadMenuItemViewModel ole = OleMenu();

            if (ole != null)
            {
                items.Add(ole);
            }

            items.Add(CadMenuItemViewModel.Separator());
            items.Add(MenuCommand(CadTexts.Get("ui.main.add-selected"), "ADDSELECTED", 'd'));
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(MenuCommand(CadTexts.Get("ui.main.select-similar"), "SELECTSIMILAR", 't'));
            items.Add(new CadMenuItemViewModel(CadTexts.Get("ui.main.deselect-all"), ClearSelection, accessKey: 'A'));
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(MenuCommand(CadTexts.Get("ui.main.quick-select"), "QSELECT", 'Q'));
            items.Add(MenuCommand("QuickCalc", "QUICKCALC"));
            items.Add(MenuCommand(CadTexts.Get("ui.main.find"), "FIND", 'F'));
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.properties"),
                    () => IsPropertiesPanelShown = true,
                    accessKey: 's'
                )
            );
            items.Add(MenuCommand(CadTexts.Get("ui.main.quick-properties"), "QUICKPROPERTIES"));
            return items;
        }

        /// <summary>AutoCAD's Command menu (POP503), while a command's prompt offers options: those options after Cancel.</summary>
        private List<CadMenuItemViewModel> CommandMenu(CadCommandSession session)
        {
            var items = new List<CadMenuItemViewModel>
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.enter"), Enter, accessKey: 'E'),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.cancel"), Escape, accessKey: 'C'),
            };
            IReadOnlyList<string> recent = session.RecentInput;
            CadPrompt prompt = session.Prompt;

            // The answers given before at prompts of this kind, newest first, as AutoCAD fills Recent Input as it runs; the
            // command's own, where it has any, set apart from the others by a line.
            if (recent.Count > 0)
            {
                int own = session.RecentInputOwnCount;
                var entries = new List<CadMenuItemViewModel>();

                for (int i = 0; i < recent.Count; i++)
                {
                    string text = recent[i];

                    if (i == own && own > 0)
                    {
                        entries.Add(CadMenuItemViewModel.Separator());
                    }

                    entries.Add(new CadMenuItemViewModel(text, () => ChooseRecentInput(prompt, text)));
                }

                items.Add(new CadMenuItemViewModel(CadTexts.Get("ui.main.recent-input"), true, entries));
            }

            items.Add(CadMenuItemViewModel.Separator());
            IReadOnlyList<string> keywords = session.Prompt?.Keywords ?? Array.Empty<string>();

            foreach (string keyword in keywords)
            {
                string chosen = keyword;
                items.Add(new CadMenuItemViewModel(keyword, () => ChooseOption(chosen)));
            }

            if (keywords.Count > 0)
            {
                items.Add(CadMenuItemViewModel.Separator());
            }

            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.osnap-overrides"),
                    CadPicking.WantsModifiers(session),
                    SnapOverrideItems(),
                    'v'
                )
            );
            items.Add(CadMenuItemViewModel.Separator());

            // 'PAN and 'ZOOM inside the command, as AutoCAD's; grey in ZOOM, as its menu file greys them there.
            bool zooming = session.Current != null && session.Current.Name == "ZOOM";
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.pan"),
                    () => ChooseOption("'PAN"),
                    !zooming,
                    accessKey: 'P'
                )
            );
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.zoom"),
                    () =>
                    {
                        ChooseOption("'ZOOM");
                        EnterWhenZooming();
                    },
                    !zooming,
                    accessKey: 'Z'
                )
            );
            items.Add(NotBuilt("SteeringWheels"));
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(new CadMenuItemViewModel("QuickCalc", () => OpenQuickCalc(), HasCommand("QUICKCALC")));
            return items;
        }

        /// <summary>
        /// AutoCAD's shortcut menu of real-time pan and zoom, while PAN or ZOOM's Enter waits: Exit, then Pan and Zoom with a tick on
        /// the mode that runs, then Zoom Window, Zoom Original and Zoom Extents; AutoCAD's 3D Orbit is left out. Pan and Zoom
        /// switch the mode and keep the command; Zoom Original puts the view back as the command found it, and Zoom Window and
        /// Zoom Extents run 'ZOOM inside it, which returns to the mode that ran.
        /// </summary>
        private List<CadMenuItemViewModel> RealtimeMenu(CadCommandSession session)
        {
            bool zooming = session.Prompt.Realtime == CadRealtimeMode.Zoom;
            return new List<CadMenuItemViewModel>
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.exit"), Enter, accessKey: 'x'),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.pan"),
                    () => ChooseRealtime("Pan"),
                    isChecked: !zooming,
                    accessKey: 'P'
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.zoom"),
                    () => ChooseRealtime("Zoom"),
                    isChecked: zooming,
                    accessKey: 'Z'
                ),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.zoom-window"),
                    () => ChooseRealtime("'ZOOM", "Window"),
                    accessKey: 'W'
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.zoom-original"),
                    () => ChooseRealtime("Original"),
                    accessKey: 'O'
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.zoom-extents"),
                    () => ChooseRealtime("'ZOOM", "Extents"),
                    accessKey: 'E'
                ),
            };
        }

        /// <summary>An item of the real-time menu chosen: the view a drag of the mouse left unwritten is written first, so that the option works from it, then each word as if typed.</summary>
        private void ChooseRealtime(params string[] words)
        {
            CommitPendingView?.Invoke();

            foreach (string word in words)
            {
                ChooseOption(word);
            }
        }

        /// <summary>AutoCAD's Grips menu (POP500), while a grip edit runs: the modes and the options of its prompt.</summary>
        private List<CadMenuItemViewModel> GripsMenu(CadCommandSession session)
        {
            bool reference = session.Prompt != null && session.Prompt.Keywords.Contains("Reference");
            var items = new List<CadMenuItemViewModel>
            {
                new CadMenuItemViewModel(CadTexts.Get("ui.main.enter"), Enter, accessKey: 'E'),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.stretch"),
                    () => ChooseOption("STretch"),
                    accessKey: 'S'
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.move"), () => ChooseOption("MOve"), accessKey: 'M'),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.rotate"), () => ChooseOption("ROtate"), accessKey: 'R'),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.scale"), () => ChooseOption("SCale"), accessKey: 'l'),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.mirror"), () => ChooseOption("MIrror"), accessKey: 'i'),
                CadMenuItemViewModel.Separator(),
                // not translated: the keyword
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.base-point"),
                    () => ChooseOption("Base point"), // not translated: the keyword
                    accessKey: 'B'
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.copy"), () => ChooseOption("Copy"), accessKey: 'C'),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.reference"),
                    () => ChooseOption("Reference"),
                    reference,
                    accessKey: 'f'
                ),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.undo"), () => ChooseOption("Undo"), accessKey: 'U'),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(CadTexts.Get("ui.main.exit"), () => ChooseOption("eXit"), accessKey: 'x'),
            };

            // What a tool's GripData adds for its grips made hot stands above the modes of the grip edit.
            IReadOnlyList<CadToolGripItem> tools = session.HotGripItems();

            if (tools.Count > 0)
            {
                items.InsertRange(
                    2,
                    tools
                        .Select(t => new CadMenuItemViewModel(t.Text, () => t.Choose?.Invoke()))
                        .Append(CadMenuItemViewModel.Separator())
                );
            }

            return items;
        }

        /// <summary>"Repeat LINE" and its line, the first items of the Default and Edit menus once a command has run; else none.</summary>
        private List<CadMenuItemViewModel> RepeatItems(CadCommandSession session)
        {
            var items = new List<CadMenuItemViewModel>();
            string last = session.LastCommandName;

            if (last != null)
            {
                // The label shows the name as the menus show it, without the _ and . prefixes; the command is started as kept.
                items.Add(
                    new CadMenuItemViewModel(
                        CadTexts.Format("ui.main.repeat", last.TrimStart('_', '.')),
                        () => StartCommand(last),
                        accessKey: 'R'
                    )
                );
                items.Add(CadMenuItemViewModel.Separator());
            }

            return items;
        }

        /// <summary>The Clipboard menu of the Default and Edit menus.</summary>
        private CadMenuItemViewModel ClipboardMenu() =>
            Submenu(
                CadTexts.Get("ui.main.clipboard"),
                new[]
                {
                    MenuCommand(CadTexts.Get("ui.main.cut"), "CUTCLIP", 't'),
                    MenuCommand(CadTexts.Get("ui.main.copy"), "COPYCLIP", 'C'),
                    MenuCommand(CadTexts.Get("ui.main.copy-with-base-point"), "COPYBASE", 'B'),
                    MenuCommand(CadTexts.Get("ui.main.paste"), "PASTECLIP", 'P'),
                    MenuCommand(CadTexts.Get("ui.main.paste-as-block"), "PASTEBLOCK", 'k'),
                    PasteOriginalMenuItem(),
                }
            );

        /// <summary>
        /// Paste to Original Coordinates for the canvas Clipboard menu: greyed when the clipboard holds objects copied
        /// from the drawing shown, matching Home › Clipboard › Paste.
        /// </summary>
        private CadMenuItemViewModel PasteOriginalMenuItem()
        {
            if (!HasCommand("PASTEORIG"))
            {
                return NotBuilt(CadTexts.Get("ui.main.paste-to-original-coordinates"), 'd');
            }

            return IsPasteToOriginalCoordinatesAllowed()
                ? new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.paste-to-original-coordinates"),
                    () => StartCommand("PASTEORIG"),
                    accessKey: 'd'
                )
                : Grey(
                    CadTexts.Get("ui.main.paste-to-original-coordinates"),
                    CadTexts.Get("ui.main.tip.pasteorig-pastes-objects-copied-from-another"),
                    'd'
                );
        }

        /// <summary>The Isolate menu of the Default and Edit menus.</summary>
        private CadMenuItemViewModel IsolateMenu() =>
            Submenu(
                CadTexts.Get("ui.main.isolate"),
                new[]
                {
                    MenuCommand(CadTexts.Get("ui.main.isolate-objects"), "ISOLATEOBJECTS", 'I'),
                    MenuCommand(CadTexts.Get("ui.main.hide-objects"), "HIDEOBJECTS", 'H'),
                    MenuCommand(CadTexts.Get("ui.main.end-object-isolation"), "UNISOLATEOBJECTS", 'E'),
                },
                'I'
            );

        /// <summary>
        /// An item that starts the command of a line with its options kept for the prompts that offer them
        /// (<see cref="StartCommandWithOption"/>), as "DRAWORDER F" (the selection ordered, as AutoCAD's ai_draworder), "GROUPEDIT Add"
        /// (the group is picked, then Add objects asks its objects) or "ARRAYEDIT Method Divide" (the array selected is the pickfirst
        /// set); grey where the drawing has no such command.
        /// </summary>
        private CadMenuItemViewModel OptionItem(string header, string line, char key = '\0') =>
            HasCommand(line.Split(' ')[0])
                ? new CadMenuItemViewModel(header, () => StartCommandWithOption(line), accessKey: key)
                : NotBuilt(header, key);

        /// <summary>An item that starts a command of the drawing shown; grey where it has no such command.</summary>
        private CadMenuItemViewModel MenuCommand(string header, string command, char key = '\0') =>
            HasCommand(command)
                ? new CadMenuItemViewModel(header, () => StartCommand(command), accessKey: key)
                : NotBuilt(header, key);

        /// <summary>An item of a menu of its own, grey where none of its items can be chosen.</summary>
        private static CadMenuItemViewModel Submenu(
            string header,
            IReadOnlyList<CadMenuItemViewModel> items,
            char key = '\0'
        ) => new CadMenuItemViewModel(header, items.Any(i => !i.IsSeparator && i.IsEnabled), items, key);

        /// <summary>A grey item AutoCAD has and the presenter does not, "Not built yet." its tooltip.</summary>
        private static CadMenuItemViewModel NotBuilt(string header, char key = '\0') =>
            new CadMenuItemViewModel(header, () => { }, false, NotBuiltYet, accessKey: key);

        /// <summary>A grey item whose tooltip says why it cannot be chosen: a command the presenter lacks, or a selection it does not fit.</summary>
        private static CadMenuItemViewModel Grey(string header, string reason, char key = '\0') =>
            new CadMenuItemViewModel(header, () => { }, false, reason, accessKey: key);

        /// <summary>Whether the drawing shown has a command of the name.</summary>
        private bool HasCommand(string name) => _current?.Session.Registry.Find(name) != null;

        /// <summary>An entry of Recent Input chosen from the Command menu, answered as it was the first time: a point or number typed again.</summary>
        /// <param name="prompt">The prompt the menu was made at; the entry is not answered at another.</param>
        /// <param name="text">The text the entry showed.</param>
        private void ChooseRecentInput(CadPrompt prompt, string text)
        {
            if (_current == null || !_current.Session.IsRunning || !ReferenceEquals(_current.Session.Prompt, prompt))
            {
                return;
            }

            _current.Session.Feed(text);
            SyncHistory();
            RunAfterCommand();
        }

        /// <summary>An option of the prompt chosen from a menu, as if typed: "Undo", or a grip mode "MOve".</summary>
        private void ChooseOption(string keyword)
        {
            if (_current == null || !_current.Session.IsRunning)
            {
                return;
            }

            _current.Session.Feed(keyword);
            SyncHistory();
            RunAfterCommand();
        }
    }
}
