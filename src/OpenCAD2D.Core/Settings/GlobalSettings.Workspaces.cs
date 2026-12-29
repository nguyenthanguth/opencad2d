using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using OpenCAD2D.Remote;

namespace OpenCAD2D
{
    public sealed partial class GlobalSettings
    {
        private List<CadSavedWorkspace> _workspaces = new List<CadSavedWorkspace>
        {
            new CadSavedWorkspace(CadSavedWorkspace.Drafting, true, null),
        };
        private List<string> _openPalettes = new List<string>();

        // ---- The window as it was left, beside the places and widths the other parts keep.

        /// <summary>Gets or sets whether the ribbon is shown, as the window was left.</summary>
        internal bool RibbonShown { get; set; } = true;

        /// <summary>Gets or sets whether Properties is shown, as the window was left.</summary>
        internal bool PropertiesShown { get; set; } = true;

        /// <summary>
        /// Gets or sets whether the DRAWINGS list is shown, as the window was left: closed until asked for. Kept as
        /// <c>window.drawingsPanel</c>; the <c>window.drawings</c> of files written before, true for everybody who never
        /// touched it, counts only inside a saved workspace.
        /// </summary>
        internal bool DrawingsShown { get; set; }

        /// <summary>Gets or sets whether the command line is shown, as the window was left.</summary>
        internal bool CommandLineShown { get; set; } = true;

        /// <summary>
        /// Gets or sets the palettes of <see cref="PaletteNames"/> that are open beside Properties, which
        /// <see cref="PropertiesShown"/> says; kept in the order of that list.
        /// </summary>
        internal IReadOnlyList<string> OpenPalettes
        {
            get => _openPalettes;
            set => _openPalettes = PaletteNames.Where(n => n != "Properties" && value.Contains(n)).ToList();
        }

        // ---- Workspaces

        /// <summary>Gets the workspaces in the order the menu lists them; Drafting &amp; Annotation is always among them.</summary>
        internal IReadOnlyList<CadSavedWorkspace> Workspaces => _workspaces;

        /// <summary>Gets or sets the name of the workspace in use (WSCURRENT); empty once it was deleted.</summary>
        internal string WorkspaceCurrent { get; set; } = CadSavedWorkspace.Drafting;

        /// <summary>Gets or sets My Workspace, which WORKSPACE offers first.</summary>
        internal string WorkspaceMine { get; set; } = CadSavedWorkspace.Drafting;

        /// <summary>Gets or sets whether the workspace in use follows each change (WSAUTOSAVE).</summary>
        internal bool WorkspaceAutoSave { get; set; }

        /// <summary>Gets or sets whether the status bar says the workspace's name beside the gear.</summary>
        internal bool WorkspaceLabel { get; set; }

        /// <summary>Gets or sets MENUBAR, 0 or 1: kept for routines that set it; there is no menu bar to show.</summary>
        internal int MenuBar { get; set; }

        /// <summary>The workspace of a name, letters of either case the same; null where there is none.</summary>
        internal CadSavedWorkspace FindWorkspace(string name) =>
            _workspaces.FirstOrDefault(w => CadSavedWorkspace.Same(w.Name, name));

        /// <summary>Keeps an arrangement under a name: the workspace of the name is replaced, else one is added last.</summary>
        internal void PutWorkspace(string name, GlobalSettings arrangement)
        {
            int at = _workspaces.FindIndex(w => CadSavedWorkspace.Same(w.Name, name));
            var next = new List<CadSavedWorkspace>(_workspaces);

            if (at < 0)
            {
                next.Add(new CadSavedWorkspace(name, true, arrangement));
            }
            else
            {
                next[at] = next[at].WithArrangement(arrangement);
            }

            _workspaces = next;
        }

        /// <summary>Puts a new list of workspaces in place of the one kept, as Workspace Settings orders, renames and deletes them.</summary>
        internal void SetWorkspaces(IEnumerable<CadSavedWorkspace> workspaces)
        {
            var next = new List<CadSavedWorkspace>();

            foreach (CadSavedWorkspace workspace in workspaces)
            {
                if (!next.Any(w => CadSavedWorkspace.Same(w.Name, workspace.Name)))
                {
                    next.Add(workspace);
                }
            }

            if (!next.Any(w => w.IsDrafting))
            {
                next.Insert(0, new CadSavedWorkspace(CadSavedWorkspace.Drafting, true, null));
            }

            _workspaces = next;
        }

        /// <summary>Gives a workspace another name; the current one and My Workspace follow it.</summary>
        internal void RenameWorkspace(string name, string newName)
        {
            _workspaces = _workspaces
                .Select(w => CadSavedWorkspace.Same(w.Name, name) ? w.WithName(newName) : w)
                .ToList();
            WorkspaceCurrent = CadSavedWorkspace.Same(WorkspaceCurrent, name) ? newName : WorkspaceCurrent;
            WorkspaceMine = CadSavedWorkspace.Same(WorkspaceMine, name) ? newName : WorkspaceMine;
        }

        /// <summary>Deletes a workspace; where it was the current one none is, where it was My Workspace Drafting &amp; Annotation is.</summary>
        internal void RemoveWorkspace(string name)
        {
            SetWorkspaces(_workspaces.Where(w => !CadSavedWorkspace.Same(w.Name, name)));
            WorkspaceCurrent = CadSavedWorkspace.Same(WorkspaceCurrent, name) ? string.Empty : WorkspaceCurrent;
            WorkspaceMine = CadSavedWorkspace.Same(WorkspaceMine, name) ? CadSavedWorkspace.Drafting : WorkspaceMine;
        }

        /// <summary>A copy of the arrangement of the window alone, everything else as first installed.</summary>
        internal GlobalSettings ArrangementOnly()
        {
            var arrangement = new GlobalSettings();
            arrangement.CopyArrangementFrom(this);
            return arrangement;
        }

        /// <summary>
        /// Takes the arrangement of the window of other settings: the ribbon, Properties, the DRAWINGS list and the command
        /// line shown or not and where the command line stands, the palettes open, their sides, order, shares, places and
        /// sizes, the Layer Properties Manager, the widths of the columns and the controls of the status bar. Nothing of the
        /// drawing, the options, the colours or the keys.
        /// </summary>
        internal void CopyArrangementFrom(GlobalSettings other)
        {
            _fileListWidth = other._fileListWidth;
            _propertiesWidth = other._propertiesWidth;
            _sidePanelWidth = other._sidePanelWidth;
            _paletteColumnWidth = other._paletteColumnWidth;
            FileListOnRight = other.FileListOnRight;
            PropertiesOnLeft = other.PropertiesOnLeft;
            _layerManagerDock = other._layerManagerDock;
            _layerManagerWidth = other._layerManagerWidth;
            LayerManagerOpen = other.LayerManagerOpen;
            LayerManagerBounds = other.LayerManagerBounds;
            other.CopyPalettesTo(this);
            PropertiesPaletteWindow = other.PropertiesPaletteWindow;
            ToolPalettesWindow = other.ToolPalettesWindow;
            DesignCenterWindow = other.DesignCenterWindow;
            ExternalReferencesWindow = other.ExternalReferencesWindow;
            SheetSetWindow = other.SheetSetWindow;
            BlocksPaletteWindow = other.BlocksPaletteWindow;
            CommandLinePlace = other.CommandLinePlace;
            _statusBarItems = new List<string>(other._statusBarItems);
            RibbonShown = other.RibbonShown;
            PropertiesShown = other.PropertiesShown;
            DrawingsShown = other.DrawingsShown;
            CommandLineShown = other.CommandLineShown;
            _openPalettes = new List<string>(other._openPalettes);
        }

        /// <summary>The arrangement as it is written under a workspace: what two of them are compared by.</summary>
        internal string ArrangementJson()
        {
            var w = new JsonText();
            w.Open(null);
            WriteArrangement(w);
            w.Close();
            return w.ToString();
        }

        // Written always, as first installed too: SaveChanged then compares value by value, where a group that came or went
        // would be written over the one another running copy saved.
        private void WriteWindowStateAndWorkspaces(JsonText w)
        {
            WriteWindowState(w);
            w.Open("workspaces");
            w.Value("current", WorkspaceCurrent);
            w.Value("mine", WorkspaceMine);
            w.Value("autoSave", WorkspaceAutoSave);
            w.Value("label", WorkspaceLabel);
            w.Value("menuBar", MenuBar);
            w.OpenList("list");

            foreach (CadSavedWorkspace workspace in _workspaces)
            {
                w.Open(null);
                w.Value("name", workspace.Name);
                w.Value("inMenu", workspace.InMenu);

                if (workspace.Arrangement != null)
                {
                    w.Open("arrangement");
                    workspace.Arrangement.WriteArrangement(w);
                    w.Close();
                }

                w.Close();
            }

            w.CloseList();
            w.Close();
        }

        private void WriteWindowState(JsonText w)
        {
            w.Open("window");
            w.Value("ribbon", RibbonShown);
            w.Value("properties", PropertiesShown);
            w.Value("drawingsPanel", DrawingsShown);
            w.Value("commandLine", CommandLineShown);
            w.OpenList("palettes");

            foreach (string name in _openPalettes)
            {
                w.Value(null, name);
            }

            w.CloseList();
            w.Close();
        }

        // The same names and groups as the settings file, so that one reader takes both.
        private void WriteArrangement(JsonText w)
        {
            w.Open("panels");
            w.Value("fileListWidth", _fileListWidth);
            w.Value("propertiesWidth", _propertiesWidth);
            w.Value("sidePanelWidth", _sidePanelWidth);
            w.Value("fileListOnRight", FileListOnRight);
            w.Value("propertiesOnLeft", PropertiesOnLeft);
            w.OpenList("statusBarItems");

            foreach (string item in _statusBarItems)
            {
                w.Value(null, item);
            }

            w.CloseList();
            w.Value("layerManagerDock", _layerManagerDock);
            w.Value("layerManagerWidth", _layerManagerWidth);
            w.Value("layerManagerOpen", LayerManagerOpen);
            w.Value("paletteColumnWidth", _paletteColumnWidth);
            w.Close();
            WriteWindowState(w);
            WritePalettes(w);

            if (CommandLinePlace != null)
            {
                w.Open("commandLine");
                WriteCommandLinePlace(w);
                w.Close();
            }

            WritePlacement(w, "layerManagerBounds", LayerManagerBounds);
            WritePlacement(w, "designCenterWindow", DesignCenterWindow);
            WritePlacement(w, "externalReferencesWindow", ExternalReferencesWindow);
            WritePlacement(w, "sheetSetWindow", SheetSetWindow);
            WritePlacement(w, "blocksPaletteWindow", BlocksPaletteWindow);
            WritePlacement(w, "propertiesPaletteWindow", PropertiesPaletteWindow);
            WritePlacement(w, "toolPalettesWindow", ToolPalettesWindow);
        }

        private sealed partial class Reader
        {
            // Each entry is taken alone: one that is not a workspace is left out with a Warn, the others stay.
            private void ReadWorkspaces()
            {
                ReadWorkspaceValues();

                // A name that is not of a workspace of the list is never kept: there is then none in use.
                _s.WorkspaceCurrent = _s.FindWorkspace(_s.WorkspaceCurrent.Trim())?.Name ?? string.Empty;
                _s.WorkspaceMine = _s.FindWorkspace(_s.WorkspaceMine.Trim())?.Name ?? CadSavedWorkspace.Drafting;
            }

            private void ReadWorkspaceValues()
            {
                Text("workspaces", "current", v => _s.WorkspaceCurrent = v);
                Text("workspaces", "mine", v => _s.WorkspaceMine = v);
                Flag("workspaces", "autoSave", v => _s.WorkspaceAutoSave = v);
                Flag("workspaces", "label", v => _s.WorkspaceLabel = v);
                Number("workspaces", "menuBar", v => _s.MenuBar = (int)Range(Whole(v), 0, 1, "menuBar"));

                if (!TryFind("workspaces", "list", out object value))
                {
                    return;
                }

                if (!(value is JsonArray array))
                {
                    GeometryHelperLog.Warn("GlobalSettings: workspaces.list of " + _path + " is not a list.");
                    return;
                }

                var list = new List<CadSavedWorkspace>();
                int index = 0;

                foreach (object item in array)
                {
                    index++;
                    CadSavedWorkspace workspace = ReadWorkspace(item);

                    if (workspace == null || list.Any(w => CadSavedWorkspace.Same(w.Name, workspace.Name)))
                    {
                        GeometryHelperLog.Warn(
                            "GlobalSettings: workspace " + index + " of " + _path + " is not valid; it is left out."
                        );
                        continue;
                    }

                    list.Add(workspace);
                }

                _s.SetWorkspaces(list);
            }

            private CadSavedWorkspace ReadWorkspace(object item)
            {
                if (
                    !(item is JsonObject entry)
                    || !(entry.Get("name") is string written)
                    || !CadSavedWorkspace.IsValidName(written.Trim())
                )
                {
                    return null;
                }

                bool inMenu = !(entry.Get("inMenu") is bool listed) || listed;
                string name = written.Trim();
                bool drafting = CadSavedWorkspace.Same(name, CadSavedWorkspace.Drafting);
                name = drafting ? CadSavedWorkspace.Drafting : name;

                if (entry.Get("arrangement") is JsonObject kept)
                {
                    var arrangement = new GlobalSettings();
                    var reader = new Reader(kept, _path, arrangement);
                    reader.ReadArrangement();
                    // A workspace saved before the list was closed by default keeps what it says.
                    reader.Flag("window", "drawings", v => arrangement.DrawingsShown = v);
                    reader.ReadWindowState();
                    return new CadSavedWorkspace(name, inMenu, arrangement);
                }

                return drafting && !entry.ContainsKey("arrangement") ? new CadSavedWorkspace(name, inMenu, null) : null;
            }

            private void ReadWindowState()
            {
                Flag("window", "ribbon", v => _s.RibbonShown = v);
                Flag("window", "properties", v => _s.PropertiesShown = v);
                Flag("window", "drawingsPanel", v => _s.DrawingsShown = v);
                Flag("window", "commandLine", v => _s.CommandLineShown = v);
                Strings("window", "palettes", v => _s.OpenPalettes = v);
            }
        }
    }
}
