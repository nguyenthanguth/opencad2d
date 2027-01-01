using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The commands of external references and images, in AutoCAD 2021's words: XATTACH and IMAGEATTACH (the attach dialogs,
    /// their typed forms with no window), XREF, EXTERNALREFERENCES and IMAGE (the palette), -XREF and -IMAGE, XOPEN, IMAGECLIP,
    /// IMAGEFRAME and TRANSPARENCY. Each change of the drawing is one undo step; unloading and reloading change what is shown,
    /// and the drawing only by the flags and records of the layers and linetypes of the reference
    /// (<see cref="CadXrefLayers.Bring"/>), a step where they change.
    /// </summary>
    internal static partial class CadCommands
    {
        private static readonly string[] XrefOptions =
        {
            "?",
            "Bind",
            "Detach",
            "Path",
            "pathType",
            "Unload",
            "Reload",
            "Overlay",
            "Attach",
        };
        private static readonly string[] ImageOptions = { "?", "Detach", "Path", "Reload", "Unload", "Attach" };
        private static readonly string[] XrefPointKeywords =
        {
            "Scale",
            "X",
            "Y",
            "Z",
            "Rotate",
            "PScale",
            "PX",
            "PY",
            "PZ",
            "PRotate",
        };

        internal static void AddXrefsTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("XATTACH", c => Attach(c, CadAttachKind.Xref)));
            registry.Add(new CadCommand("IMAGEATTACH", c => Attach(c, CadAttachKind.Image)));
            registry.Add(new CadCommand("XREF", XrefPalette));
            registry.Add(new CadCommand("EXTERNALREFERENCES", XrefPalette));
            registry.Add(new CadCommand("IMAGE", XrefPalette));
            registry.Add(new CadCommand("-XREF", XrefTyped));
            registry.Add(new CadCommand("-IMAGE", ImageTyped));
            registry.Add(new CadCommand("XOPEN", XrefOpen));
            registry.Add(new CadCommand("IMAGECLIP", ImageClip));
            registry.Add(new CadCommand("CLIP", Clip));
            registry.Add(new CadCommand("ADJUST", Adjust, true));
            registry.Add(new CadCommand("TRANSPARENCY", Transparency, true));
            registry.Add(new CadCommand("IMAGEQUALITY", ImageQuality));
        }

        /// <summary>
        /// IMAGEQUALITY: "Enter image quality setting [High/Draft] &lt;High&gt;:" (the drawing's own setting offered), the quality
        /// every image of the drawing is drawn in: High blends its pixels where it is scaled, Draft draws each pixel as a
        /// square, faster. It is kept in the drawing's variables of images (RASTERVARIABLES, group 71), made where there are
        /// none as IMAGEFRAME makes them, and is no system variable: AutoCAD 2021's <c>getvar</c> of it is nil. One undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> ImageQuality(CadCommandContext c)
        {
            if (c.Database.NamedObjectsDictionary == null)
            {
                c.Write(CadTexts.Get("cmd.xrefs.imagequality-is-kept-in-the-drawings"));
                yield break;
            }

            DxfRasterVariables variables = ImageVariables(c.Database);
            bool draft = variables != null && variables.ImageQuality == DxfImageQuality.Draft;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.xrefs.enter-image-quality-setting"),
                new[] { "High", "Draft" },
                draft ? "Draft" : "High"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            bool wanted = c.Input.Is("Draft");

            if (wanted == draft)
            {
                yield break;
            }

            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "IMAGEQUALITY",
                        draft ? "Draft" : "High",
                        wanted ? "Draft" : "High"
                    ),
                },
                s =>
                    (ImageVariables(s.Database) ?? DxfRasterVariables.GetRasterVariables(s.Database)).ImageQuality =
                        wanted ? DxfImageQuality.Draft : DxfImageQuality.High
            );
        }

        /// <summary>XREF (XR), EXTERNALREFERENCES (ER) and IMAGE (IM): the window's External References palette.</summary>
        private static IEnumerable<CadPrompt> XrefPalette(CadCommandContext c)
        {
            if (!c.Session.Request("XREF", c.Document))
            {
                c.Write(CadTexts.Get("cmd.xrefs.the-external-references-palette-is-shown"));
            }

            yield break;
        }

        /// <summary>
        /// XOPEN: the drawing of an external reference picked opened in a tab of its own, as AutoCAD 2021 opens it in a window
        /// of its own. "Select Xref:" is asked until an external reference is picked, anything else answered "Object is not an
        /// Xref", or until Enter, which ends it saying nothing. A pick on what a nested reference draws takes the INSERT the
        /// drawing places, and opens its reference. One whose file is not found is refused as -XREF Reload refuses it. The
        /// window opens the file; with none, the command says so.
        /// </summary>
        private static IEnumerable<CadPrompt> XrefOpen(CadCommandContext c)
        {
            while (true)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.xrefs.select-xref"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                DxfBlockTableRecord block =
                    c.Document.FindEntity(c.Input.Handles[0]) is DxfBlockReference reference
                    && c.Database.BlockTable.Has(reference.Name)
                        ? c.Database.BlockTable[reference.Name]
                        : null;

                if (block == null || !block.IsFromExternalReference)
                {
                    c.Write(CadTexts.Get("cmd.xrefs.object-is-not-an-xref"));
                    continue;
                }

                string found = c.Document.Xrefs.Locate(block.PathName);

                if (found == null)
                {
                    c.Write(CadTexts.Format("cmd.xrefs.cannot-be-found", block.PathName));
                }
                else if (!c.Session.Request("XOPEN", c.Document, found))
                {
                    c.Write(CadTexts.Line("cmd.xrefs.the-drawing-is-opened-in-a", found));
                }

                yield break;
            }
        }

        /// <summary>
        /// XATTACH (XA) and IMAGEATTACH (IAT): the window's attach dialog; OK attaches the file chosen, asking on the command
        /// line what is to be specified on screen. With no window, the file's name typed and every placing asked. With FILEDIA
        /// 0, the file's name is asked on the command line instead of the window's file dialog, "Enter name of file to
        /// attach:" or "Enter image file name to attach:", and the dialog shown with it; a file not found is said and no dialog
        /// shown.
        /// </summary>
        private static IEnumerable<CadPrompt> Attach(CadCommandContext c, CadAttachKind kind)
        {
            var request = new CadAttachRequest(c.Document, kind, c.Session);

            if (kind == CadAttachKind.Xref)
            {
                request.IsOverlay = Kept(c.Session, XrefTypeKey, 0.0) != 0.0;
            }

            if (!c.Session.FileDialogs)
            {
                bool xref = kind == CadAttachKind.Xref;
                yield return CadPrompt.ForString(
                    xref
                        ? CadTexts.Get("cmd.xrefs.enter-name-of-file-to-attach")
                        : CadTexts.Get("cmd.xrefs.enter-image-file-name-to-attach")
                );
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (typed.Length == 0)
                {
                    yield break;
                }

                string name = NameBefore(ref typed);
                request.FileName = FileOf(c, typed, xref ? ".dwg" : ".png");

                if (name != null)
                {
                    request.Name = name;
                }

                if (request.Error != null)
                {
                    c.Write(request.Error);
                    yield break;
                }
            }

            if (!c.Session.Request(kind == CadAttachKind.Xref ? "XATTACH" : "IMAGEATTACH", c.Document, request))
            {
                // With no window, the file typed already for FILEDIA 0 is placed as the typed commands place it.
                if (request.FileName != null)
                {
                    request.SpecifyScaleOnScreen = true;
                    request.SpecifyRotationOnScreen = true;
                    request.UniformScale = kind != CadAttachKind.Xref;

                    foreach (
                        CadPrompt prompt in kind == CadAttachKind.Xref
                            ? PlaceXref(c, request)
                            : PlaceImage(c, request, true)
                    )
                    {
                        yield return prompt;
                    }

                    yield break;
                }

                foreach (
                    CadPrompt prompt in kind == CadAttachKind.Xref
                        ? AttachTyped(c, request.IsOverlay)
                        : ImageAttachTyped(c)
                )
                {
                    yield return prompt;
                }

                yield break;
            }

            if (request.Action != CadDialogAction.Ok)
            {
                yield break;
            }

            foreach (
                CadPrompt prompt in kind == CadAttachKind.Xref ? PlaceXref(c, request) : PlaceImage(c, request, false)
            )
            {
                yield return prompt;
            }
        }

        /// <summary>
        /// -XREF (-XR): "Enter an option [?/Bind/Detach/Path/pathType/Unload/Reload/Overlay/Attach] &lt;Attach&gt;:", each option
        /// asking for the names of the external references it acts on, with wildcards and commas, as AutoCAD's does.
        /// </summary>
        private static IEnumerable<CadPrompt> XrefTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.common.enter-an-option"), XrefOptions, "Attach");

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;

            if (option == "Attach" || option == "Overlay")
            {
                foreach (CadPrompt prompt in AttachTyped(c, option == "Overlay"))
                {
                    yield return prompt;
                }

                yield break;
            }

            string ask =
                option == "?" ? CadTexts.Get("cmd.xrefs.names-to-list")
                : option == "Path" ? CadTexts.Get("cmd.xrefs.names-to-edit-path")
                : option == "pathType" ? CadTexts.Get("cmd.xrefs.names-to-edit-path-type")
                : option == "Bind" ? CadTexts.Get("cmd.xrefs.names-to-bind")
                : option == "Detach" ? CadTexts.Get("cmd.xrefs.names-to-detach")
                : option == "Unload" ? CadTexts.Get("cmd.xrefs.names-to-unload")
                : CadTexts.Get("cmd.xrefs.names-to-reload");
            yield return CadPrompt.ForString(ask, option == "?" ? "*" : null);
            string names =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim()
                : option == "?" ? "*"
                : null;

            if (names == null)
            {
                yield break;
            }

            List<DxfBlockTableRecord> blocks = XrefsNamed(c.Database, names);

            // Path and pathType say so before they ask anything more, as AutoCAD 2021 does.
            if (blocks.Count == 0 && (option == "Path" || option == "pathType"))
            {
                c.Write(CadTexts.Get("cmd.xrefs.no-matching-xref-names-found"));
                yield break;
            }

            switch (option)
            {
                case "?":
                    ListXrefs(c, blocks);
                    break;
                case "Detach":
                    DetachXrefs(c, blocks, names);
                    break;
                case "Bind":
                    BindXrefs(c, blocks, names);
                    break;
                case "Unload":
                    UnloadXrefs(c, blocks, names);
                    break;
                case "Reload":
                    ReloadXrefs(c, blocks, names);
                    break;
                case "Path":
                    foreach (DxfBlockTableRecord block in blocks)
                    {
                        foreach (CadPrompt prompt in EditXrefPath(c, block.Name))
                        {
                            yield return prompt;
                        }
                    }

                    break;
                case "pathType":
                    yield return CadPrompt.ForKeyword(
                        CadTexts.Get("cmd.xrefs.enter-new-path-type"),
                        new[] { "Full", "Relative", "None" }
                    );

                    if (c.Input.Kind == CadInputKind.Keyword)
                    {
                        SetXrefPathType(c, blocks, (CadPathType)Enum.Parse(typeof(CadPathType), c.Input.Text));
                    }

                    break;
            }
        }

        private static bool IsXrefRow(CadExternalReference reference) => !reference.IsImage && !reference.IsPdf;

        private static string[] Patterns(string names) =>
            names.Split(',').Select(p => p.Trim().Trim('"')).Where(p => p.Length > 0).ToArray();

        /// <summary>The external references of a drawing whose names match a list of names with wildcards, parted by commas, in ordinal order.</summary>
        private static List<DxfBlockTableRecord> XrefsNamed(DxfDatabase database, string names)
        {
            string[] patterns = Patterns(names);
            var found = new List<DxfBlockTableRecord>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (
                    block.IsFromExternalReference
                    && !block.IsLayout
                    && patterns.Any(p => CadWildcard.IsMatch(block.Name, p, true))
                )
                {
                    found.Add(block);
                }
            }

            found.Sort((a, b) => CadXrefManager.ByName(a.Name, b.Name));
            return found;
        }

        /// <summary>-XREF ?: the table AutoCAD 2021 prints, the name quoted, its type and its path as saved, and the count.</summary>
        private static void ListXrefs(CadCommandContext c, List<DxfBlockTableRecord> blocks)
        {
            c.Write(CadTexts.Get("cmd.xrefs.xref-list-heading"));
            c.Write(new string('-', 22).PadRight(34) + new string('-', 9).PadRight(13) + new string('-', 10));

            foreach (DxfBlockTableRecord block in blocks)
            {
                c.Write(
                    ("\"" + block.Name + "\"").PadRight(34)
                        + (block.IsFromOverlayReference ? "Overlay" : "Attach").PadRight(13)
                        + block.PathName
                );
            }

            c.Write(CadTexts.Format("cmd.xrefs.total-xref-s", blocks.Count.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>
        /// One -XREF operation as the events tell it: the references it acts on, their block names, saved paths and block record
        /// handles, taken before the operation changes them (a detach takes the record away).
        /// </summary>
        private sealed class XrefTold
        {
            private readonly CadCommandContext _c;
            private readonly CadXrefOperation _operation;
            private readonly List<string> _names = new List<string>();
            private readonly List<string> _paths = new List<string>();
            private readonly List<string> _handles = new List<string>();

            public XrefTold(
                CadCommandContext c,
                CadXrefOperation operation,
                IEnumerable<string> names,
                string newPath = null
            )
            {
                _c = c;
                _operation = operation;

                foreach (string name in names)
                {
                    bool has = c.Database.BlockTable.Has(name);
                    _names.Add(name);
                    _paths.Add(newPath ?? (has ? c.Database.BlockTable[name].PathName ?? string.Empty : string.Empty));
                    _handles.Add(has ? c.Database.BlockTable[name].Handle : null);
                }
            }

            /// <summary>Raises the start of the operation.</summary>
            public void Begin() => _c.Session.RaiseXrefOperationStarts(_operation, _names, _paths);

            /// <summary>Raises the end of the operation, its abort where it did nothing.</summary>
            /// <param name="succeeded">Whether it did.</param>
            public void Finish(bool succeeded) =>
                _c.Session.RaiseXrefOperationEnds(_operation, _names, _paths, succeeded);

            /// <summary>Raises the start of the turn of the reference of a name.</summary>
            public void ItemBegin(string name)
            {
                int at = _names.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

                if (at >= 0)
                {
                    _c.Session.RaiseXrefItemStarts(_operation, _paths[at], _handles[at]);
                }
            }

            /// <summary>Raises the end of the turn of the reference of a name.</summary>
            public void ItemEnd(string name, bool succeeded)
            {
                int at = _names.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

                if (at >= 0)
                {
                    _c.Session.RaiseXrefItemEnds(_operation, _paths[at], _handles[at], succeeded);
                }
            }

            /// <summary>Gets the path and the block record's handle of the reference of a name, as they were when the operation began.</summary>
            public (string Path, string Handle) Of(string name)
            {
                int at = _names.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                return at < 0 ? (string.Empty, null) : (_paths[at], _handles[at]);
            }

            /// <summary>Raises the start of the operation and of every reference's turn.</summary>
            public void BeginAll()
            {
                Begin();

                foreach (string name in _names)
                {
                    ItemBegin(name);
                }
            }

            /// <summary>Raises the end of every reference's turn and of the operation.</summary>
            /// <param name="succeeded">Whether the operation did what it was asked.</param>
            public void FinishAll(bool succeeded)
            {
                foreach (string name in _names)
                {
                    ItemEnd(name, succeeded);
                }

                Finish(succeeded);
            }
        }

        /// <summary>
        /// -XREF Detach: each external reference detached as AutoCAD's DetachXref detaches it, in one undo step; its INSERTs in
        /// the spaces asked through the owner gate. A nested reference, which the drawing of another places, is not detached:
        /// "Xref column has multiple references. Not detached." and the reference that places it, quoted, as AutoCAD 2021 says.
        /// </summary>
        private static void DetachXrefs(CadCommandContext c, List<DxfBlockTableRecord> blocks, string patterns)
        {
            string[] wanted = Patterns(patterns);
            IReadOnlyList<CadExternalReference> references = c.Document.Xrefs.GetReferences();
            var nested = new List<string>();

            foreach (CadExternalReference reference in references)
            {
                if (
                    reference.IsNested
                    && IsXrefRow(reference)
                    && !nested.Contains(reference.Name, StringComparer.OrdinalIgnoreCase)
                    && !references.Any(r =>
                        !r.IsNested
                        && IsXrefRow(r)
                        && string.Equals(r.Name, reference.Name, StringComparison.OrdinalIgnoreCase)
                    )
                    && wanted.Any(p => CadWildcard.IsMatch(reference.Name, p, true))
                )
                {
                    nested.Add(reference.Name);
                }
            }

            foreach (string name in nested)
            {
                c.Write(CadTexts.Line("cmd.xrefs.xref-has-multiple-references-not-detached", name));

                foreach (
                    string parent in references
                        .Where(r =>
                            r.IsNested
                            && IsXrefRow(r)
                            && string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)
                        )
                        .Select(r => r.ParentName)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                )
                {
                    c.Write("\"" + parent + "\"");
                }
            }

            blocks = blocks.FindAll(b => !nested.Contains(b.Name, StringComparer.OrdinalIgnoreCase));

            if (blocks.Count == 0)
            {
                if (nested.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.xrefs.no-matching-xref-names-found"));
                }

                return;
            }

            var planned = new List<CadEditRecord>();
            var names = new List<string>();
            var wereUnloaded = new List<string>();
            var detachedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord block in blocks)
            {
                names.Add(block.Name);
                string located = c.Document.Xrefs.Locate(block.PathName);

                if (located != null)
                {
                    detachedPaths.Add(located);
                }

                if (c.Document.Xrefs.IsUnloaded(block.Name))
                {
                    wereUnloaded.Add(block.Name);
                }

                foreach (DxfBlockReference insert in block.GetBlockReferences(true))
                {
                    if (c.Document.FindEntity(insert.Handle) != null)
                    {
                        planned.Add(new CadEditRecord(CadEditRecordKind.Erased, insert.Handle));
                    }
                }
            }

            planned.Add(
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Detach xref", string.Join(",", names), null) // not translated: the name of an edit, read by programs
            );

            foreach (string unloadedName in wereUnloaded)
            {
                string captured = unloadedName;
                planned.Add(
                    new CadEditRecord(CadEditRecordKind.SettingChanged, null, CadDocument.XrefUnloadProperty, "1", "0")
                    {
                        Replay = (document, forward) => document.Xrefs.SetUnloaded(captured, !forward),
                    }
                );
            }

            // The layers and linetypes of the references nested in those detached go with them, unless one still loaded holds
            // them in use.
            var nestedNames = new List<string>();

            foreach (DxfBlockTableRecord block in blocks)
            {
                nestedNames.AddRange(
                    c.Document.Xrefs.NestedOnlyIn(c.Document.Xrefs.Locate(block.PathName), block.Name, names)
                );
            }

            var told = new XrefTold(c, CadXrefOperation.Detach, names);
            told.BeginAll();
            CadEditResult result = c.Apply(planned, s =>
            {
                foreach (string name in names)
                {
                    s.Database.DetachXref(s.Database.BlockTable[name]);
                }

                CadXrefLayers.Detach(s.Database, nestedNames.Distinct(StringComparer.OrdinalIgnoreCase), true);
            });
            told.FinishAll(result.Succeeded);

            if (result.Succeeded)
            {
                foreach (string name in names)
                {
                    c.Document.Xrefs.SetUnloaded(name, false);
                }

                // Forget detached files no longer referenced by any remaining xref so re-attaching reads fresh from disk.
                var stillReferenced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (DxfBlockTableRecord block in c.Database.BlockTable)
                {
                    if (block.IsFromExternalReference && !block.IsLayout)
                    {
                        string path = c.Document.Xrefs.Locate(block.PathName);

                        if (path != null)
                        {
                            stillReferenced.Add(path);
                        }
                    }
                }

                foreach (string path in detachedPaths)
                {
                    if (!stillReferenced.Contains(path))
                    {
                        c.Document.Xrefs.Forget(path);
                    }
                }
            }
        }

        /// <summary>
        /// -XREF Bind: each external reference bound as AutoCAD 2021 binds it, by BINDTYPE: 0 Bind, its records renamed after it
        /// (<c>grid$0$WALL</c>), 1 Insert, merged by name, each block the drawing has already said "Duplicate Block "BLK"
        /// ignored."; the references its drawing places bound with it, each under its own name; all in one undo step (see
        /// <see cref="DxfDatabase.BindXref(DxfBlockTableRecord, DxfDatabase, bool, IProgress{double}, System.Threading.CancellationToken)"/>).
        /// Esc stops it while a reference is copied and checked, and the meter moves within one. Nothing is bound where one is
        /// unloaded ("Cannot bind unloaded xref(s).  Reload them first:"), or its file or that of a reference it places is not
        /// found ("xref "N" is currently not found. Reload or detach before binding."); a reference of a reference "is nested
        /// and cannot be bound".
        /// </summary>
        private static void BindXrefs(CadCommandContext c, List<DxfBlockTableRecord> blocks, string names)
        {
            CadXrefManager xrefs = c.Document.Xrefs;

            if (blocks.Count == 0)
            {
                string[] patterns = Patterns(names);
                var nested = new List<string>();

                foreach (CadExternalReference reference in xrefs.GetReferences())
                {
                    if (
                        IsXrefRow(reference)
                        && reference.Depth > 0
                        && !nested.Contains(reference.Name, StringComparer.OrdinalIgnoreCase)
                        && patterns.Any(p => CadWildcard.IsMatch(reference.Name, p, true))
                    )
                    {
                        nested.Add(reference.Name);
                    }
                }

                if (nested.Count == 0)
                {
                    c.Write(CadTexts.Get("cmd.xrefs.no-matching-xref-names-found"));
                }

                foreach (string name in nested)
                {
                    c.Write(CadTexts.Line("cmd.xrefs.xref-is-nested-and-cannot-be", name));
                }

                return;
            }

            // A reference no INSERT of the drawing places and no reference placed bound with it is refused as nested, as AutoCAD 2021
            // refuses an unreferenced one: "Xref "c" is nested and cannot be bound."
            IReadOnlyList<CadExternalReference> tree = xrefs.GetReferences();
            var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfBlockTableRecord block in blocks.Where(b => b.GetBlockReferences(true).Count > 0))
            {
                covered.UnionWith(NestedUnder(tree, block.Name).Select(r => r.Name));
            }

            List<DxfBlockTableRecord> refused = blocks.FindAll(b =>
                b.GetBlockReferences(true).Count == 0 && !covered.Contains(b.Name)
            );

            foreach (DxfBlockTableRecord block in refused)
            {
                c.Write(CadTexts.Line("cmd.xrefs.xref-is-nested-and-cannot-be", block.Name));
            }

            blocks = blocks.FindAll(b => !refused.Contains(b));

            if (blocks.Count == 0)
            {
                return;
            }

            List<DxfBlockTableRecord> unloaded = blocks.FindAll(b => xrefs.IsUnloaded(b.Name));

            if (unloaded.Count > 0)
            {
                c.Write(CadTexts.Get("cmd.xrefs.cannot-bind-unloaded-xref-s-reload"));

                foreach (DxfBlockTableRecord block in unloaded)
                {
                    c.Write(CadTexts.Line("cmd.xrefs.xref-is-unloaded", block.Name));
                }

                return;
            }

            // Each top-level referenced xref with its drawing, those its drawing places after it, depth first.
            // Zero-INSERT nested xref records covered by a parent are bound via their parent's PlanBind in the parent's folder.
            var plan = new List<KeyValuePair<string, DxfDatabase>>();
            string hostFile = xrefs.HostFilePath();

            foreach (DxfBlockTableRecord block in blocks.Where(b => b.GetBlockReferences(true).Count > 0))
            {
                var chain = new List<string>();

                if (hostFile != null)
                {
                    chain.Add(hostFile);
                }

                if (!PlanBind(c, block.Name, block.PathName, c.Document.DrawingFolder, plan, chain))
                {
                    return;
                }
            }

            bool insert = BindType(c.Session) == 1;

            if (insert)
            {
                var said = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (KeyValuePair<string, DxfDatabase> step in plan)
                {
                    foreach (DxfBlockTableRecord block in step.Value.BlockTable)
                    {
                        if (
                            !block.IsLayout
                            && !block.IsAnonymous
                            && !block.Name.StartsWith("*", StringComparison.Ordinal)
                            && !block.IsFromExternalReference
                            && !block.IsDependent
                            && c.Database.BlockTable.Has(block.Name)
                            && said.Add(block.Name)
                        )
                        {
                            c.Write(CadTexts.Line("cmd.xrefs.duplicate-block-ignored", block.Name));
                        }
                    }
                }
            }

            var bound = plan.ConvertAll(p => p.Key);
            var told = new XrefTold(c, CadXrefOperation.Bind, bound);

            // AutoCAD 2021 (probe ev5): 0, beginDeepClone, 2 and 3 for each reference, the deep clone's end, then 4.
            told.Begin();
            c.Session.RaiseDeepCloneBegins(null);

            foreach (string name in bound)
            {
                told.ItemBegin(name);
                told.ItemEnd(name, true);
            }

            var leftOut = new List<string>();
            // Esc stops it between two references, within one before it writes, and after the last; the edit is taken back.
            using CadProgressMeter meter = c.LongWork(CadTexts.Get("cmd.xrefs.binding-xrefs"), "xrefs");
            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "Bind xref", string.Join(",", bound), null) // not translated: the name of an edit, read by programs
                    {
                        RedefinesBlock = true,
                    },
                },
                s =>
                {
                    // The write may run more than once: what is said is that of the last run.
                    leftOut.Clear();
                    meter.SetLimit(plan.Count);
                    int done = 0;

                    foreach (KeyValuePair<string, DxfDatabase> step in plan)
                    {
                        meter.ThrowIfCancelled();
                        DxfBlockTable table = s.Database.BlockTable;

                        // A reference two of them place is bound once.
                        if (table.Has(step.Key) && table[step.Key].IsFromExternalReference)
                        {
                            s.Database.BindXref(
                                table[step.Key],
                                step.Value,
                                insert,
                                meter.Part(done / (double)plan.Count, (done + 1) / (double)plan.Count),
                                meter.Token
                            );
                            leftOut.AddRange(s.Database.CopyWarnings);
                        }

                        done++;
                        meter.MeterProgress();
                    }
                }
            );
            c.Session.RaiseDeepCloneEnds(null, null, result.Succeeded);
            told.Finish(result.Succeeded);

            if (!result.Succeeded)
            {
                meter.Token.ThrowIfCancellationRequested();
            }

            if (result.Succeeded)
            {
                foreach (string name in bound)
                {
                    xrefs.SetUnloaded(name, false);
                }

                SayLeftOut(c, leftOut);
            }
        }

        /// <summary>
        /// Adds an external reference and its drawing to the references to bind, then each its drawing places, not overlaid,
        /// found from the folder of that drawing; false, said as AutoCAD 2021 says it, where a file is not found or cannot be read.
        /// </summary>
        private static bool PlanBind(
            CadCommandContext c,
            string name,
            string path,
            string folder,
            List<KeyValuePair<string, DxfDatabase>> plan,
            List<string> chain
        )
        {
            CadXrefManager xrefs = c.Document.Xrefs;

            if (xrefs.IsUnloaded(name))
            {
                c.Write(CadTexts.Get("cmd.xrefs.cannot-bind-unloaded-xref-s-reload"));
                c.Write(CadTexts.Format("cmd.xrefs.xref-is-unloaded", name));
                return false;
            }

            string found = xrefs.Locate(path, folder);

            if (found == null)
            {
                c.Write(CadTexts.Format("cmd.xrefs.xref-is-currently-not-found-reload", name));
                return false;
            }

            DxfDatabase database = xrefs.Read(found).Database;

            if (database == null)
            {
                c.Write(CadTexts.Get("cmd.xrefs.error-at-least-one-of-the"));
                return false;
            }

            if (chain.Contains(found, StringComparer.OrdinalIgnoreCase))
            {
                c.Write(CadTexts.Format("cmd.xrefs.error-circular-reference-to-cannot-be", name));
                return false;
            }

            plan.Add(new KeyValuePair<string, DxfDatabase>(name, database));
            chain.Add(found);
            var nested = new List<DxfBlockTableRecord>();

            foreach (DxfBlockTableRecord block in database.BlockTable)
            {
                if (
                    block.IsFromExternalReference
                    && !block.IsLayout
                    && !block.IsFromOverlayReference
                    && block.GetBlockReferences(true).Count > 0
                )
                {
                    nested.Add(block);
                }
            }

            nested.Sort((a, b) => CadXrefManager.ByName(a.Name, b.Name));

            foreach (DxfBlockTableRecord block in nested)
            {
                if (!PlanBind(c, block.Name, block.PathName, Path.GetDirectoryName(found), plan, chain))
                {
                    return false;
                }
            }

            chain.RemoveAt(chain.Count - 1);
            return true;
        }

        /// <summary>BINDTYPE: how -XREF Bind binds, 0 Bind (the default) or 1 Insert, kept by the session as AutoCAD keeps it unsaved.</summary>
        internal static int BindType(CadCommandSession session) => (int)Kept(session, "bindtype", 0.0);

        /// <summary>
        /// -XREF Unload, in AutoCAD 2021's words: each reference named that is loaded (one orphaned counts as loaded) is
        /// unloaded, "Xref "b": path" and ""b" is unloaded.", and each reference it places that the names do not name is said
        /// after it, "Xref "c": path" and ""c" is orphaned." where it is loaded, ""c" is unloaded." where it is unloaded
        /// already (probed on a host attaching b that places c: Unload b said both, Unload * said the two of them each on its
        /// own, Unload c unloaded c alone). The parent goes before the references it places.
        /// </summary>
        private static bool HasXrefBlock(DxfDatabase database, string name) =>
            database.BlockTable.Has(name) && database.BlockTable[name].IsFromExternalReference;

        /// <summary>Builds matching xref targets (top-level and nested) in tree order, preferring a top-level host row when both exist.</summary>
        private static List<(string Name, string SavedPath, string Located)> SelectXrefTargets(
            CadCommandContext c,
            IReadOnlyList<CadExternalReference> tree,
            List<DxfBlockTableRecord> blocks,
            string names
        )
        {
            CadXrefManager xrefs = c.Document.Xrefs;
            string[] patterns = Patterns(names);
            var targets = new List<(string Name, string SavedPath, string Located)>();
            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (CadExternalReference row in tree)
            {
                if (
                    !IsXrefRow(row)
                    || !patterns.Any(p => CadWildcard.IsMatch(row.Name, p, true))
                    || !added.Add(row.Name)
                )
                {
                    continue;
                }

                // Prefer direct top-level row if this xref is both top-level and nested.
                int best = IndexOf(tree, row.Name);
                CadExternalReference chosen = best >= 0 ? tree[best] : row;
                string displayPath = HasXrefBlock(c.Database, chosen.Name)
                    ? c.Database.BlockTable[chosen.Name].PathName
                    : chosen.SavedPath;
                targets.Add((chosen.Name, displayPath, chosen.FoundAt));
            }

            foreach (DxfBlockTableRecord block in blocks)
            {
                if (added.Add(block.Name))
                {
                    targets.Add((block.Name, block.PathName, xrefs.Locate(block.PathName)));
                }
            }

            return targets;
        }

        private static void UnloadXrefs(CadCommandContext c, List<DxfBlockTableRecord> blocks, string names)
        {
            CadXrefManager xrefs = c.Document.Xrefs;

            // Only a reference loaded is unloaded; "No matching and loaded xref names found." where all those named are not.
            IReadOnlyList<CadExternalReference> tree = xrefs.GetReferences();
            List<(string Name, string SavedPath, string Located)> targets = SelectXrefTargets(c, tree, blocks, names);
            List<(string Name, string SavedPath, string Located)> loaded = targets.FindAll(t =>
                !xrefs.IsUnloaded(t.Name)
            );

            if (loaded.Count == 0)
            {
                c.Write(
                    targets.Count == 0
                        ? CadTexts.Get("cmd.xrefs.no-matching-xref-names-found")
                        : CadTexts.Get("cmd.xrefs.no-matching-and-loaded-xref-names")
                );
                return;
            }

            var targetNames = new HashSet<string>(targets.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
            int succeeded = 0;
            var told = new XrefTold(c, CadXrefOperation.Unload, loaded.Select(t => t.Name));
            told.Begin();

            foreach ((string Name, string SavedPath, string Located) target in loaded)
            {
                c.Write(CadTexts.Line("cmd.xrefs.xref", target.Name, target.SavedPath));
                string unloaded = target.Name;
                told.ItemBegin(unloaded);

                // Its layers and linetypes flagged 16, no longer resolved, as AutoCAD 2021 flags them; one undo step with the
                // reference's own state, which U takes back (checked in accoreconsole: U after -XREF Unload loads it again).
                c.OpenUndoStep();
                CadEditResult edit = c.Apply(
                    new[]
                    {
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Unload xref", null, unloaded), // not translated: the name of an edit, read by programs
                        new CadEditRecord(
                            CadEditRecordKind.SettingChanged,
                            null,
                            CadDocument.XrefUnloadProperty,
                            "0",
                            "1"
                        )
                        {
                            Replay = (document, forward) => document.Xrefs.SetUnloaded(unloaded, forward),
                        },
                    },
                    s =>
                        CadXrefLayers.Unresolve(
                            s.Database,
                            unloaded,
                            true,
                            xrefs.NestedOnlyIn(target.Located, unloaded, targetNames)
                        )
                );
                told.ItemEnd(unloaded, edit.Succeeded);

                if (!edit.Succeeded)
                {
                    continue;
                }

                xrefs.SetUnloaded(target.Name, true);
                succeeded++;
                c.Write(CadTexts.Line("cmd.xrefs.is-unloaded", target.Name));

                foreach (CadExternalReference nested in NestedUnder(tree, target.Name))
                {
                    if (!targetNames.Contains(nested.Name))
                    {
                        SayNested(c, nested, xrefs.IsUnloaded(nested.Name) ? "unloaded" : "orphaned"); // not translated: which sentence SayNested says
                    }
                }
            }

            told.Finish(succeeded > 0);
            Redisplay(c, succeeded);
        }

        /// <summary>
        /// -XREF Reload, in AutoCAD 2021's words: "No matching xref names found." where none is named; a reference whose parent
        /// is unloaded is only said orphaned and left as it is; any other is reloaded (see <see cref="ReloadXref"/>), and where
        /// it was unloaded, or orphaned when the command began, restored, the references it places that are unloaded said so
        /// after it. The parent goes before the references it places.
        /// </summary>
        private static void ReloadXrefs(CadCommandContext c, List<DxfBlockTableRecord> blocks, string names)
        {
            CadXrefManager xrefs = c.Document.Xrefs;
            HashSet<string> previouslyLoaded = xrefs.LoadedPaths();
            IReadOnlyList<CadExternalReference> tree = xrefs.GetReferences();
            List<(string Name, string SavedPath, string Located)> targets = SelectXrefTargets(c, tree, blocks, names);

            if (targets.Count == 0)
            {
                c.Write(CadTexts.Get("cmd.xrefs.no-matching-xref-names-found"));
                return;
            }

            var notLoaded = new HashSet<string>(
                tree.Where(r =>
                        IsXrefRow(r)
                        && (r.Status == CadReferenceStatus.Orphaned || r.Status == CadReferenceStatus.Unloaded)
                    )
                    .Select(r => r.Name),
                StringComparer.OrdinalIgnoreCase
            );
            var targetNames = new HashSet<string>(targets.Select(t => t.Name), StringComparer.OrdinalIgnoreCase);
            var told = new XrefTold(c, CadXrefOperation.Reload, targets.Select(t => t.Name));
            told.Begin();
            int reloaded = 0;
            int failed = 0;
            bool finished = false;

            // The operation ends whatever way the loop leaves: an exception of a reload ends it aborted, with the fourth phase as a reload
            // of a missing file gives it.
            try
            {
                foreach ((string Name, string SavedPath, string Located) target in targets)
                {
                    int at = IndexOf(tree, target.Name);

                    if (at >= 0 && IsOrphanedInTree(c, tree, target.Name))
                    {
                        SayNested(c, tree[at], "orphaned"); // not translated: as above
                        continue;
                    }

                    // One no INSERT places, here or in a drawing it is nested in, is not reloaded, only said so and no longer unloaded.
                    if (at >= 0 && tree[at].Status == CadReferenceStatus.Unreferenced)
                    {
                        bool wasUnloaded = xrefs.IsUnloaded(target.Name);
                        if (ReloadStep(c, target.Name, wasUnloaded, null, null))
                        {
                            xrefs.SetUnloaded(target.Name, false);
                        }

                        SayNested(c, tree[at], "unreferenced"); // not translated: as above
                        continue;
                    }

                    bool restored = xrefs.IsUnloaded(target.Name) || notLoaded.Contains(target.Name);
                    string found = target.Located ?? xrefs.Locate(target.SavedPath);
                    told.ItemBegin(target.Name);

                    // A file that is not there starts no attach (AutoCAD 2021, probe ev5: 0, 2, 6, 4); one that is raises beginAttach and
                    // the deep clone, and then otherAttach, the third phase and endAttach, whatever way ReloadXref leaves.
                    bool begun = found != null;
                    bool read = false;

                    if (begun)
                    {
                        c.Session.RaiseXrefAttachBegins(target.Name, found, told.Of(target.Name).Path);
                        c.Session.RaiseDeepCloneBegins(null);
                    }

                    try
                    {
                        read = ReloadXref(c, target.Name, target.SavedPath, found, restored, previouslyLoaded);
                    }
                    finally
                    {
                        if (begun)
                        {
                            c.Session.RaiseDeepCloneEnds(null, null, read);
                        }

                        if (read)
                        {
                            (string path, string handle) = told.Of(target.Name);
                            c.Session.RaiseXrefLoaded(CadXrefOperation.Reload, path, handle);
                        }
                        else
                        {
                            told.ItemEnd(target.Name, false);
                        }

                        if (begun)
                        {
                            c.Session.RaiseXrefAttachEnds(target.Name, found, read);
                        }
                    }

                    if (read)
                    {
                        reloaded++;
                    }
                    else
                    {
                        failed++;
                    }

                    if (!restored)
                    {
                        continue;
                    }

                    foreach (CadExternalReference nested in NestedUnder(tree, target.Name))
                    {
                        if (xrefs.IsUnloaded(nested.Name) && !targetNames.Contains(nested.Name))
                        {
                            SayNested(c, nested, "unloaded"); // not translated: as above
                        }
                    }
                }

                finished = true;
            }
            finally
            {
                told.Finish(finished && (failed == 0 || reloaded > 0));
            }

            Redisplay(c, targets.Count);
        }

        /// <summary>Says a reference placed by another as AutoCAD does after the other was unloaded or reloaded: its name and path, then its state.</summary>
        private static void SayNested(CadCommandContext c, CadExternalReference nested, string state)
        {
            string path = HasXrefBlock(c.Database, nested.Name)
                ? c.Database.BlockTable[nested.Name].PathName
                : nested.SavedPath;
            c.Write(CadTexts.Format("cmd.xrefs.xref", nested.Name, path));
            c.Write(
                state == "unloaded" ? CadTexts.Format("cmd.xrefs.is-unloaded", nested.Name)
                : state == "orphaned" ? CadTexts.Format("cmd.xrefs.is-orphaned", nested.Name)
                : CadTexts.Format("cmd.xrefs.is-unreferenced", nested.Name)
            );
        }

        /// <summary>The index of the row of a reference of a name in the tree, preferring a direct top-level attachment over a nested one; -1 for none.</summary>
        private static int IndexOf(IReadOnlyList<CadExternalReference> tree, string name)
        {
            int first = -1;

            for (int i = 0; i < tree.Count; i++)
            {
                if (IsXrefRow(tree[i]) && string.Equals(tree[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    if (tree[i].Depth == 0)
                    {
                        return i;
                    }

                    if (first < 0)
                    {
                        first = i;
                    }
                }
            }

            return first;
        }

        /// <summary>Whether every occurrence of an xref in the tree has an unloaded ancestor.</summary>
        private static bool IsOrphanedInTree(CadCommandContext c, IReadOnlyList<CadExternalReference> tree, string name)
        {
            bool any = false;

            for (int i = 0; i < tree.Count; i++)
            {
                if (IsXrefRow(tree[i]) && string.Equals(tree[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    any = true;

                    if (!ParentUnloaded(c, tree, i))
                    {
                        return false;
                    }
                }
            }

            return any;
        }

        /// <summary>The rows below the row of a name, which the reference places, nested to any depth, in the order of the tree.</summary>
        private static List<CadExternalReference> NestedUnder(IReadOnlyList<CadExternalReference> tree, string name)
        {
            var found = new List<CadExternalReference>();
            int at = IndexOf(tree, name);

            for (int i = at + 1; at >= 0 && i < tree.Count && IsXrefRow(tree[i]) && tree[i].Depth > tree[at].Depth; i++)
            {
                found.Add(tree[i]);
            }

            return found;
        }

        /// <summary>Whether a row of the tree is placed by a reference now unloaded, however far up.</summary>
        private static bool ParentUnloaded(CadCommandContext c, IReadOnlyList<CadExternalReference> tree, int at)
        {
            int depth = tree[at].Depth;

            for (int i = at - 1; i >= 0 && depth > 0; i--)
            {
                if (IsXrefRow(tree[i]) && tree[i].Depth < depth)
                {
                    depth = tree[i].Depth;

                    if (c.Document.Xrefs.IsUnloaded(tree[i].Name))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// One reference reloaded, in AutoCAD 2021's words: "Reload Xref "b": path", then where its file did not change since it
        /// was read "path has not changed.", else the file read anew and ""b" loaded: path"; where it was unloaded, ""b" has
        /// been restored." Its layers and linetypes the drawing has not yet written, and those it has flagged resolved again,
        /// are brought as <see cref="CadXrefLayers.Bring"/> says. False where the file was not found, a nested reference
        /// conflicts or the file could not be read.
        /// </summary>
        private static bool ReloadXref(
            CadCommandContext c,
            string name,
            string savedPath,
            string found,
            bool restored,
            HashSet<string> previouslyLoaded
        )
        {
            c.Write(CadTexts.Format("cmd.xrefs.reload-xref", name, savedPath));
            CadXrefManager xrefs = c.Document.Xrefs;
            bool wasUnloaded = xrefs.IsUnloaded(name);

            if (found == null)
            {
                c.Write(CadTexts.Format("cmd.xrefs.cannot-be-found", savedPath));

                if (ReloadStep(c, name, wasUnloaded, null, null))
                {
                    xrefs.SetUnloaded(name, false);
                }

                return false;
            }

            bool wasLoaded = previouslyLoaded.Contains(found);
            bool changed;
            DxfDatabase referenced;

            if (
                wasLoaded
                && xrefs.TryGetLoaded(found, out CadXrefContent cached)
                && cached.Database != null
                && !cached.HasChanged
            )
            {
                changed = false;
                referenced = cached.Database;
            }
            else if (
                !wasLoaded
                && xrefs.TryGetLoaded(found, out CadXrefContent fresh)
                && fresh.Database != null
                && !fresh.HasChanged
            )
            {
                // Just read once by GetReferences() above; no need to parse a second time.
                changed = true;
                referenced = fresh.Database;
            }
            else
            {
                changed = true;
                xrefs.Forget(found);
                referenced = xrefs.Read(found).Database;
            }

            // The references it places reload with it, those whose files changed read anew; each such file reloads as changed if it
            // is reloaded in its turn (R *), not as a file read already.
            var rereadNested = new List<(string Name, string SavedPath, string File, bool Changed)>();

            if (referenced != null)
            {
                rereadNested = xrefs.ForgetChangedNested(referenced, Path.GetDirectoryName(found));

                foreach ((string _, string _, string file, bool again) in rereadNested)
                {
                    if (again)
                    {
                        previouslyLoaded.Remove(file);
                    }
                }
            }

            string nestedConflict =
                referenced == null ? null : xrefs.FindNestedBlockConflict(referenced, Path.GetDirectoryName(found));

            if (nestedConflict != null)
            {
                c.Write(CadTexts.Format("cmd.xrefs.error-name-conflict-between-nested-xref", nestedConflict));
                return false;
            }

            if (ReloadStep(c, name, wasUnloaded, referenced, found))
            {
                xrefs.SetUnloaded(name, false);
            }

            c.Write(
                referenced == null ? CadTexts.Format("cmd.xrefs.error-unable-to-load", found)
                : changed ? CadTexts.Format("cmd.xrefs.loaded", name, found)
                : CadTexts.Format("cmd.xrefs.has-not-changed", found)
            );

            // What the file lost as it was read, as Attach says it.
            if (referenced != null)
            {
                SayUnread(c, referenced, found);
            }

            if (referenced != null && restored)
            {
                c.Write(CadTexts.Format("cmd.xrefs.has-been-restored", name));
            }

            // Each nested reference that is loaded is said as a reload of its own, changed or not, AutoCAD 2021's console (measured):
            // Reload Xref "nb": nb.dwg, then "nb" loaded: and the file's full path.
            foreach ((string nestedName, string nestedPath, string file, bool _) in rereadNested)
            {
                c.Write(CadTexts.Format("cmd.xrefs.reload-xref", nestedName, nestedPath));
                c.Write(CadTexts.Format("cmd.xrefs.loaded", nestedName, file));

                if (xrefs.TryGetLoaded(file, out CadXrefContent nested) && nested.Database != null)
                {
                    SayUnread(c, nested.Database, file);
                }
            }

            return referenced != null;
        }

        /// <summary>
        /// The undo step of a reload: the layers and linetypes the file brings and those it no longer holds go (see
        /// <see cref="CadXrefLayers.Prune"/>, a layer frozen in a viewport thawed there first, so that U brings the freeze back),
        /// and, for a reference that was unloaded, its state (loaded again, which U puts back as unloaded, as it does for -XREF
        /// Unload). No step where nothing changed.
        /// </summary>
        private static bool ReloadStep(
            CadCommandContext c,
            string name,
            bool wasUnloaded,
            DxfDatabase referenced,
            string found
        )
        {
            bool known = referenced != null && HasXrefBlock(c.Database, name);
            string folder = found == null ? null : Path.GetDirectoryName(found);
            List<string> stale = new List<string>();
            bool prunes =
                known && CadXrefLayers.Prune(c.Database, name, referenced, false, c.Document.Xrefs, folder, out stale);
            bool brings = known && CadXrefLayers.Bring(c.Database, name, referenced, false, c.Document.Xrefs, folder);

            if (!brings && !prunes && !wasUnloaded)
            {
                return true;
            }

            var records = new List<CadEditRecord>
            {
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Reload xref", null, name), // not translated: the name of an edit, read by programs
            };
            List<string> frozenIn = new List<string>();

            if (stale.Count > 0)
            {
                records.AddRange(CadViewportLayerEditor.ThawRecords(c.Document, stale, out frozenIn));
            }

            if (wasUnloaded)
            {
                records.Add(
                    new CadEditRecord(CadEditRecordKind.SettingChanged, null, CadDocument.XrefUnloadProperty, "1", "0")
                    {
                        Replay = (document, forward) => document.Xrefs.SetUnloaded(name, !forward),
                    }
                );
            }

            c.OpenUndoStep();
            CadEditResult edit = c.Apply(records, s =>
            {
                if (prunes)
                {
                    CadViewportLayerEditor.ThawIn(s, frozenIn, stale);
                    CadXrefLayers.Prune(s.Database, name, referenced, true, c.Document.Xrefs, folder, out _);
                }

                if (brings)
                {
                    CadXrefLayers.Bring(s.Database, name, referenced, true, c.Document.Xrefs, folder);
                }
                else if (wasUnloaded)
                {
                    CadXrefLayers.SetBlockUnloaded(s.Database, name, false, true);
                }
            });
            return edit.Succeeded;
        }

        /// <summary>Draws every space again after an external reference or image was unloaded or reloaded, which changes no record.</summary>
        private static void Redisplay(CadCommandContext c, int count)
        {
            if (count > 0)
            {
                c.Document.Regen();
            }
        }

        /// <summary>-XREF Path: the old path shown and a new one asked until one names a file that is found, or Enter keeps it.</summary>
        private static IEnumerable<CadPrompt> EditXrefPath(CadCommandContext c, string name)
        {
            while (true)
            {
                DxfBlockTableRecord block = c.Database.BlockTable[name];
                c.Write(CadTexts.Line("cmd.xrefs.xref-name", name));
                c.Write(CadTexts.Line("cmd.xrefs.old-path", block.PathName));
                yield return CadPrompt.ForString(CadTexts.Get("cmd.xrefs.enter-new-path"));
                string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                if (typed.Length == 0)
                {
                    c.Write(CadTexts.Get("cmd.xrefs.path-unchanged"));
                    yield break;
                }

                if (c.Document.Xrefs.Locate(typed) == null)
                {
                    c.Write(CadTexts.Format("cmd.xrefs.cant-find-file-in-search-path", typed));
                    continue;
                }

                string old = block.PathName;
                var told = new XrefTold(c, CadXrefOperation.Path, new[] { name }, typed);
                told.BeginAll();
                CadEditResult edit = c.Apply(
                    new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Xref path", old, typed) }, // not translated: the name of an edit, read by programs
                    s => s.Database.BlockTable[name].PathName = typed
                );
                told.FinishAll(edit.Succeeded);
                yield break;
            }
        }

        /// <summary>-XREF pathType: each path found written anew as Full, Relative or None, in one undo step; one not found is not changed.</summary>
        private static void SetXrefPathType(CadCommandContext c, List<DxfBlockTableRecord> blocks, CadPathType type)
        {
            var paths = new List<KeyValuePair<string, string>>();
            int unchanged = 0;

            foreach (DxfBlockTableRecord block in blocks)
            {
                string found = c.Document.Xrefs.Locate(block.PathName);
                string path = found == null ? null : CadXrefManager.PathFor(found, type, c.Document.DrawingFolder);

                if (path == null || string.Equals(path, block.PathName, StringComparison.Ordinal))
                {
                    unchanged++;
                    continue;
                }

                paths.Add(new KeyValuePair<string, string>(block.Name, path));
            }

            if (paths.Count > 0)
            {
                CadEditResult result = c.Apply(
                    new[]
                    {
                        new CadEditRecord(
                            CadEditRecordKind.TableChanged,
                            null,
                            "Xref path type", // not translated: the name of an edit, read by programs
                            null,
                            type.ToString()
                        ),
                    },
                    s =>
                    {
                        foreach (KeyValuePair<string, string> pair in paths)
                        {
                            s.Database.BlockTable[pair.Key].PathName = pair.Value;
                        }
                    }
                );

                if (result.Succeeded)
                {
                    c.Write(CadTexts.Plural("cmd.xrefs.path-s-changed", paths.Count));
                }
            }

            if (unchanged > 0)
            {
                c.Write(CadTexts.Plural("cmd.xrefs.path-s-not-changed", unchanged));
            }
        }

        /// <summary>-XREF Attach and Overlay, and XATTACH with no window: the file's name typed, then every placing asked.</summary>
        private static IEnumerable<CadPrompt> AttachTyped(CadCommandContext c, bool overlay)
        {
            yield return CadPrompt.ForString(
                overlay
                    ? CadTexts.Get("cmd.xrefs.enter-name-of-file-to-overlay")
                    : CadTexts.Get("cmd.xrefs.enter-name-of-file-to-attach")
            );
            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

            if (typed.Length == 0)
            {
                yield break;
            }

            var request = new CadAttachRequest(c.Document, CadAttachKind.Xref, c.Session)
            {
                IsOverlay = overlay,
                SpecifyScaleOnScreen = true,
                SpecifyRotationOnScreen = true,
                UniformScale = false,
            };
            string name = NameBefore(ref typed);
            request.FileName = FileOf(c, typed, ".dwg");

            if (name != null)
            {
                request.Name = name;
            }

            foreach (CadPrompt prompt in PlaceXref(c, request))
            {
                yield return prompt;
            }
        }

        /// <summary>The name of <c>name=path</c>, the path left; null where none is given.</summary>
        private static string NameBefore(ref string typed)
        {
            int equals = typed.IndexOf('=');

            if (equals < 0)
            {
                return null;
            }

            string name = typed.Substring(0, equals).Trim();
            typed = typed.Substring(equals + 1).Trim().Trim('"');
            return name;
        }

        /// <summary>The full path of a file typed: as typed where it names one, else found where an external reference is found; the extension given where it has none.</summary>
        private static string FileOf(CadCommandContext c, string typed, string extension)
        {
            try
            {
                if (!Path.HasExtension(typed))
                {
                    typed += extension;
                }

                if (CadXrefManager.IsFullPath(typed))
                {
                    return typed;
                }

                string found = c.Document.Xrefs.Locate(typed);

                if (found != null)
                {
                    return found;
                }

                string folder = c.Document.DrawingFolder;
                return folder == null ? Path.GetFullPath(typed) : Path.Combine(folder, typed);
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is NotSupportedException
                    || exception is PathTooLongException
                )
            {
                return typed;
            }
        }

        /// <summary>
        /// Attaches or overlays the drawing a request names and places its INSERT, in one undo step: the reference reused
        /// where the drawing has one of the name and file, refused where the name is a block's or another file's. The operation's
        /// events (<see cref="CadDocument.XrefSubCommandStart"/> and its end or abort) are raised around it, the abort where it
        /// stopped for a refusal or Esc.
        /// </summary>
        private static IEnumerable<CadPrompt> PlaceXref(CadCommandContext c, CadAttachRequest request)
        {
            CadXrefOperation operation = request.IsOverlay ? CadXrefOperation.Overlay : CadXrefOperation.Attach;
            string[] names = { request.Name };
            string[] paths = { request.FileName ?? string.Empty };
            c.Session.RaiseXrefOperationStarts(operation, names, paths);
            var placed = new XrefAttached();

            try
            {
                foreach (CadPrompt prompt in PlaceXrefCore(c, request, placed))
                {
                    yield return prompt;
                }
            }
            finally
            {
                // An attach that began (the file read, the reference made) and was not placed (Esc at the insertion point, a refusal) is aborted.
                if (placed.Begun && !placed.Value)
                {
                    c.Session.RaiseXrefAttachEnds(placed.Name, request.FileName, false);
                }

                c.Session.RaiseXrefOperationEnds(operation, names, paths, placed.Value);
            }
        }

        /// <summary>What happened to the external reference of a <see cref="PlaceXref"/>: whether its attach began and whether its INSERT was placed.</summary>
        private sealed class XrefAttached
        {
            public bool Begun { get; set; }

            public bool Value { get; set; }

            public string Name { get; set; }
        }

        private static IEnumerable<CadPrompt> PlaceXrefCore(
            CadCommandContext c,
            CadAttachRequest request,
            XrefAttached placed
        )
        {
            if (request.Error != null)
            {
                c.Write(request.Error);
                yield break;
            }

            // AutoCAD refuses the drawing open as a reference of itself (checked in accoreconsole: "Possible circular
            // reference to current drawing.").
            if (IsThisDrawing(c.Document, request.FileName))
            {
                c.Write(CadTexts.Get("cmd.xrefs.possible-circular-reference-to-current-drawing"));
                yield break;
            }

            string name = request.Name;

            if (!IsBlockName(name) || name.IndexOf('|') >= 0)
            {
                c.Write(CadTexts.Format("cmd.xrefs.invalid-xref-name", name));
                yield break;
            }

            DxfDatabase previewReferenced =
                request.FileName == null ? null : c.Document.Xrefs.Read(request.FileName).Database;

            if (previewReferenced != null)
            {
                SayUnread(c, previewReferenced, request.FileName);
            }

            string nestedConflict =
                previewReferenced == null
                    ? null
                    : c.Document.Xrefs.FindNestedBlockConflict(
                        previewReferenced,
                        Path.GetDirectoryName(request.FileName)
                    );

            if (nestedConflict != null)
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.xrefs.placing-xref",
                        request.IsOverlay ? "Overlay" : "Attach",
                        name,
                        request.SavedPath
                    )
                );
                c.Write(CadTexts.Format("cmd.xrefs.error-name-conflict-between-nested-xref", nestedConflict));
                yield break;
            }

            bool wasUnloaded = false;

            if (c.Database.BlockTable.Has(name))
            {
                DxfBlockTableRecord existing = c.Database.BlockTable[name];

                if (!existing.IsFromExternalReference)
                {
                    c.Write(CadTexts.Format("cmd.xrefs.is-the-name-of-a-block", name));
                    yield break;
                }

                if (
                    !string.Equals(
                        c.Document.Xrefs.Locate(existing.PathName),
                        request.FileName,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    c.Write(CadTexts.Format("cmd.xrefs.xref-names-another-file-give-this", name));
                    yield break;
                }

                name = existing.Name;
                wasUnloaded = c.Document.Xrefs.IsUnloaded(name);

                if (wasUnloaded)
                {
                    // Attaching an unloaded xref reloads it, matching AutoCAD 2021.
                    c.Write(
                        CadTexts.Format(
                            "cmd.xrefs.placing-xref",
                            request.IsOverlay ? "Overlay" : "Attach",
                            name,
                            existing.PathName
                        )
                    );
                    c.Write(CadTexts.Format("cmd.xrefs.loaded", name, request.FileName));
                }
                else
                {
                    c.Write(CadTexts.Format("cmd.xrefs.xref-has-already-been-defined", name));
                }
            }
            else
            {
                c.Write(
                    CadTexts.Format(
                        "cmd.xrefs.placing-xref",
                        request.IsOverlay ? "Overlay" : "Attach",
                        name,
                        request.SavedPath
                    )
                );
                c.Write(CadTexts.Format("cmd.xrefs.loaded", name, request.FileName));
            }

            // As AutoCAD 2021 raises them (probe ev5), before the insertion point and the scales are asked: the second phase, beginAttach, the
            // deep clone, then the third phase, otherAttach and endAttach. XrefAttachEnded waits for the INSERT.
            CadXrefOperation operation = request.IsOverlay ? CadXrefOperation.Overlay : CadXrefOperation.Attach;
            placed.Begun = true;
            placed.Name = name;
            c.Session.RaiseXrefItemStarts(operation, request.FileName, null);
            c.Session.RaiseXrefAttachBegins(name, request.FileName, request.SavedPath);
            c.Session.RaiseDeepCloneBegins(null);
            c.Session.RaiseDeepCloneEnds(null, null, true);
            c.Session.RaiseXrefLoaded(operation, request.FileName, null);

            var placing = new XrefPlacing
            {
                Point = request.Point,
                Scale = request.Scale,
                Rotation = request.Rotation,
            };

            foreach (
                CadPrompt prompt in AskPlacing(
                    c,
                    placing,
                    request.SpecifyPointOnScreen,
                    request.SpecifyScaleOnScreen,
                    request.SpecifyRotationOnScreen,
                    request.UniformScale
                )
            )
            {
                yield return prompt;
            }

            if (!placing.Given)
            {
                yield break;
            }

            double factor = request.UnitFactor;
            double angle = c.Session.Ucs.AngleToWorld(placing.Rotation);
            GeoPoint3 point = placing.Point;
            GeoVector3 scale = placing.Scale;

            if (
                scale.X == 0.0
                || scale.Y == 0.0
                || scale.Z == 0.0
                || double.IsNaN(scale.X)
                || double.IsNaN(scale.Y)
                || double.IsNaN(scale.Z)
                || double.IsInfinity(scale.X)
                || double.IsInfinity(scale.Y)
                || double.IsInfinity(scale.Z)
                || double.IsNaN(angle)
                || double.IsInfinity(angle)
            )
            {
                c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                yield break;
            }
            string saved = request.SavedPath;
            bool overlay = request.IsOverlay;
            CadSpace space = c.Space;
            DxfDatabase referenced = request.FileName == null ? null : c.Document.Xrefs.Read(request.FileName).Database;
            var records = new List<CadEditRecord>
            {
                new CadEditRecord(
                    CadEditRecordKind.TableChanged,
                    null,
                    overlay ? "Overlay xref" : "Attach xref", // not translated: the name of an edit, read by programs
                    null,
                    name
                ),
            };

            if (wasUnloaded)
            {
                string reloadName = name;
                records.Add(
                    new CadEditRecord(CadEditRecordKind.SettingChanged, null, CadDocument.XrefUnloadProperty, "1", "0")
                    {
                        Replay = (document, forward) => document.Xrefs.SetUnloaded(reloadName, !forward),
                    }
                );
            }

            CadEditResult edit = c.Apply(records, s =>
            {
                DxfBlockTableRecord block =
                    s.Database.BlockTable.Has(name) ? s.Database.BlockTable[name]
                    : overlay ? s.Database.OverlayXref(saved, name)
                    : s.Database.AttachXref(saved, name);

                // The layers and linetypes of the drawing attached, written as AutoCAD 2021 writes them.
                if (referenced != null)
                {
                    CadXrefLayers.Bring(
                        s.Database,
                        name,
                        referenced,
                        true,
                        c.Document.Xrefs,
                        Path.GetDirectoryName(request.FileName)
                    );
                }
                else if (wasUnloaded)
                {
                    CadXrefLayers.SetBlockUnloaded(s.Database, name, false, true);
                }

                var insert = new DxfBlockReference(point, block);
                s.Append(space, Current(c, insert));
                insert.ScaleFactors = new GeoVector3(scale.X * factor, scale.Y * factor, scale.Z * factor);
                insert.Rotation = angle;
            });

            placed.Value = edit.Succeeded;

            if (edit.Succeeded)
            {
                c.Session.RaiseXrefAttachEnds(name, request.FileName, true);
            }

            if (edit.Succeeded && wasUnloaded)
            {
                c.Document.Xrefs.SetUnloaded(name, false);
                Redisplay(c, 1);
            }
        }

        /// <summary>Whether a file is the file the document was opened from or saved to.</summary>
        internal static bool IsThisDrawing(CadDocument document, string file)
        {
            if (string.IsNullOrEmpty(file) || string.IsNullOrEmpty(document.FileName))
            {
                return false;
            }

            try
            {
                return string.Equals(
                    Path.GetFullPath(file),
                    Path.GetFullPath(document.FileName),
                    StringComparison.OrdinalIgnoreCase
                );
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException)
            {
                return false;
            }
        }

        /// <summary>Where an external reference is placed, given or asked, and whether it was.</summary>
        private sealed class XrefPlacing
        {
            public GeoPoint3 Point { get; set; }

            public GeoVector3 Scale { get; set; }

            public double Rotation { get; set; }

            public bool Given { get; set; }
        }

        /// <summary>
        /// Asks what is to be specified on screen, as AutoCAD's -XREF Attach asks it: "Specify insertion point or
        /// [Scale/X/Y/Z/Rotate/PScale/PX/PY/PZ/PRotate]:" (a P option sets the same as its plain one), "Enter X scale factor,
        /// specify opposite corner, or [Corner/XYZ] &lt;1&gt;:" and "Enter Y scale factor &lt;use X scale factor&gt;:", or
        /// "Specify scale factor for XYZ axes &lt;1&gt;:" where it is scaled alike along every axis, and "Specify rotation angle
        /// &lt;0&gt;:".
        /// </summary>
        private static IEnumerable<CadPrompt> AskPlacing(
            CadCommandContext c,
            XrefPlacing placing,
            bool askPoint,
            bool askScale,
            bool askRotation,
            bool uniform
        )
        {
            bool scaleGiven = false;
            bool rotationGiven = false;

            while (askPoint)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-insertion-point"),
                    null,
                    XrefPointKeywords
                );

                if (c.Input.IsPoint)
                {
                    placing.Point = InputPoint3(c);
                    break;
                }

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                string option =
                    c.Input.Text.StartsWith("P", StringComparison.Ordinal) && c.Input.Text.Length > 1
                        ? c.Input.Text.Substring(1)
                        : c.Input.Text;

                if (option == "Rotate")
                {
                    yield return CadPrompt
                        .ForAngle(CadTexts.Get("cmd.common.specify-rotation-angle"), null, null, Number(0.0))
                        .Turning();

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        placing.Rotation = c.Input.Number;
                        rotationGiven = true;
                    }

                    continue;
                }

                string axis = option == "Scale" ? null : option;
                yield return CadPrompt
                    .ForDistance(
                        axis == null
                            ? CadTexts.Get("cmd.xrefs.specify-scale-factor-for-xyz-axes")
                            : CadTexts.Format("cmd.xrefs.specify-scale-factor", axis),
                        null,
                        null,
                        Length(1.0)
                    )
                    .RefusingNumbers(2);

                if (c.Input.Kind == CadInputKind.Number)
                {
                    double f = c.Input.Number;
                    GeoVector3 now = placing.Scale;
                    placing.Scale =
                        axis == null ? new GeoVector3(f, f, f)
                        : axis == "X" ? new GeoVector3(f, now.Y, now.Z)
                        : axis == "Y" ? new GeoVector3(now.X, f, now.Z)
                        : new GeoVector3(now.X, now.Y, f);
                    scaleGiven = true;
                }
            }

            if (askScale && !scaleGiven)
            {
                if (uniform)
                {
                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.xrefs.specify-scale-factor-for-xyz-axes"),
                            null,
                            null,
                            Length(1.0)
                        )
                        .RefusingNumbers(2);
                    double f = c.Input.Kind == CadInputKind.Number ? c.Input.Number : 1.0;
                    placing.Scale = new GeoVector3(f, f, f);
                }
                else
                {
                    var at = new GeoPoint2(placing.Point.X, placing.Point.Y);
                    double nought = c.Session.Tolerance.EqualPoint;
                    double? x = null;
                    double? y = null;
                    double? z = null;

                    while (true)
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Get("cmd.xrefs.enter-x-scale-factor-specify-opposite"),
                            null,
                            new[] { "Corner", "XYZ" },
                            "1",
                            true
                        );

                        if (c.Input.Is("Corner"))
                        {
                            yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), at);

                            if (!c.Input.IsPoint)
                            {
                                x = 1.0;
                                break;
                            }
                        }
                        else if (c.Input.Is("XYZ"))
                        {
                            yield return CadPrompt
                                .ForDistance(CadTexts.Get("cmd.xrefs.specify-x-scale-factor"), null, null, Length(1.0))
                                .RefusingNumbers(2);
                            x = c.Input.Kind == CadInputKind.Number ? c.Input.Number : 1.0;
                            yield return CadPrompt
                                .ForDistance(
                                    CadTexts.Get("cmd.xrefs.specify-y-scale-factor"),
                                    null,
                                    null,
                                    "use X scale factor"
                                )
                                .RefusingNumbers(2);
                            y = c.Input.Kind == CadInputKind.Number ? c.Input.Number : x;
                            yield return CadPrompt
                                .ForDistance(
                                    CadTexts.Get("cmd.xrefs.specify-z-scale-factor"),
                                    null,
                                    null,
                                    "use X scale factor"
                                )
                                .RefusingNumbers(2);
                            z = c.Input.Kind == CadInputKind.Number ? c.Input.Number : x;
                            break;
                        }

                        if (c.Input.IsPoint)
                        {
                            // A corner on a UCS axis gives a side of nought to the tolerance, not exactly (a turned UCS leaves 1E-16).
                            GeoVector2 corner = c.Session.Ucs.ToUcs(c.Input.Point - at);

                            if (
                                Math.Abs(corner.X) <= nought
                                || Math.Abs(corner.Y) <= nought
                                || !IsNonZeroScale(corner.X)
                                || !IsNonZeroScale(corner.Y)
                            )
                            {
                                c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                                continue;
                            }

                            x = corner.X;
                            y = corner.Y;
                            break;
                        }

                        if (c.Input.Kind == CadInputKind.Text)
                        {
                            if (
                                !double.TryParse(
                                    c.Input.Text,
                                    NumberStyles.Float,
                                    CultureInfo.InvariantCulture,
                                    out double typed
                                )
                            )
                            {
                                c.Write(CadTexts.Get("cmd.xrefs.x2d-corner-point-or-option-keyword"));
                                continue;
                            }

                            if (!IsNonZeroScale(typed))
                            {
                                c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                                continue;
                            }

                            x = typed;
                            break;
                        }

                        x = 1.0;
                        break;
                    }

                    x = x ?? 1.0;

                    if (y == null)
                    {
                        yield return CadPrompt
                            .ForDistance(
                                CadTexts.Get("cmd.xrefs.enter-y-scale-factor"),
                                null,
                                null,
                                "use X scale factor"
                            )
                            .RefusingNumbers(2);
                        y = c.Input.Kind == CadInputKind.Number ? c.Input.Number : x;
                    }

                    double zVal = z ?? Math.Abs(x.Value);

                    if (!IsNonZeroScale(x.Value) || !IsNonZeroScale(y.Value) || !IsNonZeroScale(zVal))
                    {
                        c.Write(CadTexts.Get("cmd.common.value-nonzero"));
                        yield break;
                    }

                    placing.Scale = new GeoVector3(x.Value, y.Value, zVal);
                }
            }

            if (askRotation && !rotationGiven)
            {
                yield return CadPrompt
                    .ForAngle(
                        CadTexts.Get("cmd.common.specify-rotation-angle"),
                        new GeoPoint2(placing.Point.X, placing.Point.Y),
                        null,
                        Number(0.0)
                    )
                    .Turning();

                if (c.Input.Kind == CadInputKind.Number)
                {
                    placing.Rotation = c.Input.Number;
                }
            }

            placing.Given = true;
        }

        /// <summary>
        /// -IMAGE (-IM): "Enter image option [?/Detach/Path/Reload/Unload/Attach] &lt;Attach&gt;:", each option asking for a list
        /// of image names with wildcards and commas, in AutoCAD 2021's words.
        /// </summary>
        private static IEnumerable<CadPrompt> ImageTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(CadTexts.Get("cmd.xrefs.enter-image-option"), ImageOptions, "Attach");

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;

            if (option == "Attach")
            {
                foreach (CadPrompt prompt in ImageAttachTyped(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            // A drawing with no image definition says so at the option and asks no names, as AutoCAD 2021 does.
            if (ImagesNamed(c.Database, "*").Count == 0)
            {
                c.Write(CadTexts.Get("cmd.xrefs.no-images-in-current-drawing"));
                yield break;
            }

            string ask =
                option == "?" ? CadTexts.Get("cmd.xrefs.images-to-list")
                : option == "Path" ? CadTexts.Get("cmd.xrefs.enter-list-of-images-for-path")
                : option == "Detach" ? CadTexts.Get("cmd.xrefs.images-to-detach")
                : option == "Reload" ? CadTexts.Get("cmd.xrefs.images-to-reload")
                : CadTexts.Get("cmd.xrefs.images-to-unload");
            yield return CadPrompt.ForString(ask, option == "?" ? "*" : null);
            string names =
                c.Input.Kind == CadInputKind.Text && c.Input.Text.Trim().Length > 0 ? c.Input.Text.Trim()
                : option == "?" ? "*"
                : null;

            if (names == null)
            {
                yield break;
            }

            List<KeyValuePair<string, DxfRasterImageDef>> images = ImagesNamed(c.Database, names);

            if (images.Count == 0 && option != "?")
            {
                c.Write(CadTexts.Get("cmd.xrefs.no-matching-image-names-found"));
                yield break;
            }

            switch (option)
            {
                case "?":
                    ListImages(c, images);
                    break;
                case "Detach":
                    DetachImages(c, images);
                    break;
                case "Unload":
                    SetImagesLoaded(c, images, false);
                    break;
                case "Reload":
                    foreach (KeyValuePair<string, DxfRasterImageDef> image in images)
                    {
                        c.Write(CadTexts.Get("cmd.xrefs.reloading"));
                        string found = c.Document.Xrefs.Locate(image.Value.SourceFileName);
                        c.Write(
                            CadTexts.Line("cmd.xrefs.reload-image", image.Key, (found ?? image.Value.SourceFileName))
                        );
                        c.Write(
                            found == null
                                ? CadTexts.Line("cmd.xrefs.image-file-not-found", image.Key)
                                : CadTexts.Line("cmd.xrefs.loaded-and-relinked", image.Key)
                        );
                    }

                    SetImagesLoaded(c, images, true);
                    break;
                case "Path":
                    foreach (KeyValuePair<string, DxfRasterImageDef> image in images)
                    {
                        c.Write(CadTexts.Line("cmd.xrefs.image-name", image.Key));
                        c.Write(CadTexts.Line("cmd.xrefs.old-path-2", image.Value.SourceFileName));
                        yield return CadPrompt.ForString(CadTexts.Get("cmd.xrefs.enter-new-path-2"));
                        string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"') : string.Empty;

                        if (
                            typed.Length > 0
                            && !string.Equals(typed, image.Value.SourceFileName, StringComparison.Ordinal)
                        )
                        {
                            string key = image.Key;
                            c.Apply(
                                new[]
                                {
                                    new CadEditRecord(
                                        CadEditRecordKind.TableChanged,
                                        null,
                                        "Image path", // not translated: the name of an edit, read by programs
                                        image.Value.SourceFileName,
                                        typed
                                    ),
                                },
                                s =>
                                    ((DxfRasterImageDef)CadXrefManager.Images(s.Database).GetAt(key)).SourceFileName =
                                        typed
                            );
                        }
                    }

                    break;
            }
        }

        /// <summary>The image definitions of a drawing whose names match a list of names with wildcards, in ordinal order.</summary>
        private static List<KeyValuePair<string, DxfRasterImageDef>> ImagesNamed(DxfDatabase database, string names)
        {
            string[] patterns = Patterns(names);
            var found = new List<KeyValuePair<string, DxfRasterImageDef>>();
            DxfDBDictionary dictionary = CadXrefManager.Images(database);

            if (dictionary != null)
            {
                foreach (DxfDBDictionaryEntry entry in dictionary)
                {
                    if (
                        entry.Value is DxfRasterImageDef definition
                        && patterns.Any(p => CadWildcard.IsMatch(entry.Key, p, true))
                    )
                    {
                        found.Add(new KeyValuePair<string, DxfRasterImageDef>(entry.Key, definition));
                    }
                }
            }

            found.Sort((a, b) => CadXrefManager.ByName(a.Key, b.Key));
            return found;
        }

        /// <summary>-IMAGE ?: the table AutoCAD 2021 prints, each definition with its images and path, and the counts.</summary>
        private static void ListImages(CadCommandContext c, List<KeyValuePair<string, DxfRasterImageDef>> images)
        {
            c.Write(CadTexts.Get("cmd.xrefs.image-list-heading"));
            c.Write(new string('-', 16).PadRight(33) + new string('-', 9) + "  " + new string('-', 10));
            int instances = 0;

            foreach (KeyValuePair<string, DxfRasterImageDef> image in images)
            {
                int count = image.Value.GetEntityCount(out _);
                instances += count;
                c.Write(
                    image.Key.PadRight(33)
                        + count.ToString(CultureInfo.InvariantCulture).PadLeft(9)
                        + "  "
                        + image.Value.SourceFileName
                );
            }

            c.Write(
                CadTexts.Format(
                    "cmd.xrefs.total-image-definitions",
                    images.Count.ToString(CultureInfo.InvariantCulture)
                )
            );
            c.Write(
                CadTexts.Format("cmd.xrefs.total-image-instances", instances.ToString(CultureInfo.InvariantCulture))
            );
        }

        /// <summary>
        /// Sets the loaded flag (group 280) of each image definition named, in one undo step through
        /// <see cref="CadCommandContext.Apply"/> so U restores the previous state and saving keeps it.
        /// </summary>
        private static void SetImagesLoaded(
            CadCommandContext c,
            List<KeyValuePair<string, DxfRasterImageDef>> images,
            bool loaded
        )
        {
            var names = images.Select(i => i.Key).ToList();
            string property = loaded ? "Reload image" : "Unload image"; // not translated: the name of an edit
            c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, property, null, string.Join(",", names)),
                },
                s =>
                {
                    DxfDBDictionary dictionary = CadXrefManager.Images(s.Database);

                    if (dictionary == null)
                    {
                        return;
                    }

                    foreach (string name in names)
                    {
                        if (dictionary.Contains(name) && dictionary.GetAt(name) is DxfRasterImageDef definition)
                        {
                            CadXrefManager.SetImageLoaded(definition, loaded);
                        }
                    }
                }
            );
        }

        /// <summary>-IMAGE Detach: each definition erased with the images that show it, as AutoCAD's detach, in one undo step; the images in the spaces asked through the owner gate.</summary>
        private static void DetachImages(CadCommandContext c, List<KeyValuePair<string, DxfRasterImageDef>> images)
        {
            if (images.Count == 0)
            {
                return;
            }

            var planned = new List<CadEditRecord>();
            var handles = new HashSet<string>(images.Select(i => i.Value.Handle), StringComparer.OrdinalIgnoreCase);

            foreach (CadSpace space in c.Document.Spaces)
            {
                foreach (DxfEntity entity in space.Block)
                {
                    if (
                        entity is DxfRasterImage image
                        && !(entity is DxfWipeout)
                        && image.ImageDef != null
                        && handles.Contains(image.ImageDef.Handle)
                    )
                    {
                        planned.Add(new CadEditRecord(CadEditRecordKind.Erased, entity.Handle));
                    }
                }
            }

            var names = images.Select(i => i.Key).ToList();
            planned.Add(
                new CadEditRecord(CadEditRecordKind.TableChanged, null, "Detach image", string.Join(",", names), null) // not translated: the name of an edit, read by programs
            );
            c.Apply(planned, s =>
            {
                DxfDBDictionary dictionary = CadXrefManager.Images(s.Database);

                foreach (string name in names)
                {
                    dictionary.GetAt(name).Erase();
                }
            });
        }

        /// <summary>
        /// -IMAGE Attach and IMAGEATTACH with no window: "Enter image file name to attach &lt;last&gt;:", accepting an existing
        /// image definition name, a file path, or name=path, looping on missing, invalid or colliding names as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> ImageAttachTyped(CadCommandContext c)
        {
            DxfDBDictionary images = CadXrefManager.Images(c.Database);
            string lastDefault =
                !string.IsNullOrEmpty(c.Session.LastImage) && images != null && images.Contains(c.Session.LastImage)
                    ? c.Session.LastImage
                    : null;

            CadAttachRequest request;

            while (true)
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.xrefs.enter-image-file-name-to-attach"),
                    lastDefault
                );

                string typed =
                    c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim().Trim('"')
                    : c.Input.IsNone && lastDefault != null ? lastDefault
                    : string.Empty;

                if (typed.Length == 0)
                {
                    if (lastDefault != null)
                    {
                        typed = lastDefault;
                    }
                    else
                    {
                        c.Write(CadTexts.Get("cmd.xrefs.invalid-or-unsupported-image-file"));
                        continue;
                    }
                }

                request = new CadAttachRequest(c.Document, CadAttachKind.Image, c.Session)
                {
                    SpecifyScaleOnScreen = true,
                    SpecifyRotationOnScreen = true,
                };
                string name = NameBefore(ref typed);
                images = CadXrefManager.Images(c.Database);

                if (
                    name == null
                    && TryFindImageDefinition(images, typed, out string foundName, out DxfRasterImageDef def)
                )
                {
                    request.UseExistingImage(foundName, def);
                    break;
                }

                if (name != null && !IsBlockName(name))
                {
                    c.Write(CadTexts.Format("cmd.xrefs.invalid-image-name", name));
                    yield break;
                }

                string path = FileOf(c, typed, ".png");

                if (!FileThere(c, path))
                {
                    c.Write(CadTexts.Get("cmd.xrefs.image-not-found"));
                    continue;
                }

                request.FileName = path;

                if (request.Error != null)
                {
                    c.Write(
                        request.Error == "Image not found."
                            ? CadTexts.Get("cmd.xrefs.image-not-found")
                            : CadTexts.Get("cmd.xrefs.invalid-or-unsupported-image-file")
                    );
                    continue;
                }

                if (name != null)
                {
                    request.Name = name;
                }

                string targetName = (request.Name ?? string.Empty).Trim();

                if (images != null && images.Contains(targetName))
                {
                    var existing = images.GetAt(targetName) as DxfRasterImageDef;
                    bool sameExisting =
                        name == null
                        && existing != null
                        && string.Equals(
                            c.Document.Xrefs.Locate(existing.SourceFileName),
                            request.FileName,
                            StringComparison.OrdinalIgnoreCase
                        );

                    if (!sameExisting)
                    {
                        c.Write(CadTexts.Line("cmd.xrefs.warning-the-image-name-is-already", targetName));
                        c.Write(CadTexts.Get("cmd.common.invalid-mark"));
                        continue;
                    }
                }

                break;
            }

            foreach (CadPrompt prompt in PlaceImage(c, request, true))
            {
                yield return prompt;
            }
        }

        private static bool TryFindImageDefinition(
            DxfDBDictionary images,
            string typed,
            out string name,
            out DxfRasterImageDef definition
        )
        {
            name = null;
            definition = null;

            if (images == null || string.IsNullOrEmpty(typed))
            {
                return false;
            }

            foreach (DxfDBDictionaryEntry entry in images)
            {
                if (
                    string.Equals(entry.Key, typed, StringComparison.OrdinalIgnoreCase)
                    && entry.Value is DxfRasterImageDef def
                )
                {
                    name = entry.Key;
                    definition = def;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Maps drawing $INSUNITS to the unit stored in RASTERVARIABLES group 72, as AutoCAD 2021 maps it.</summary>
        internal static DxfUnit RasterUnitFromInsunits(DxfUnits units) => (DxfUnit)DxfRasterVariables.UnitNumber(units);

        /// <summary>Maps RASTERVARIABLES group 72 back to drawing $INSUNITS.</summary>
        private static DxfUnits InsunitsFromRasterUnit(DxfUnit unit)
        {
            switch (unit)
            {
                case DxfUnit.Millimeter:
                    return DxfUnits.Millimeters;
                case DxfUnit.Centimeter:
                    return DxfUnits.Centimeters;
                case DxfUnit.Meter:
                    return DxfUnits.Meters;
                case DxfUnit.Kilometer:
                    return DxfUnits.Kilometers;
                case DxfUnit.Inch:
                    return DxfUnits.Inches;
                case DxfUnit.Foot:
                    return DxfUnits.Feet;
                case DxfUnit.Yard:
                    return DxfUnits.Yards;
                case DxfUnit.Mile:
                    return DxfUnits.Miles;
                default:
                    return DxfUnits.Undefined;
            }
        }

        /// <summary>Maps an Enter unit keyword from <see cref="PdfUnits"/> to a RASTERVARIABLES group 72 unit.</summary>
        private static DxfUnit RasterUnitFromKeyword(string keyword)
        {
            switch (keyword)
            {
                case "MM":
                    return DxfUnit.Millimeter;
                case "Centimeter":
                    return DxfUnit.Centimeter;
                case "Meter":
                    return DxfUnit.Meter;
                case "Kilometer":
                    return DxfUnit.Kilometer;
                case "Inch":
                    return DxfUnit.Inch;
                case "Foot":
                    return DxfUnit.Foot;
                case "Yard":
                    return DxfUnit.Yard;
                case "MILe":
                    return DxfUnit.Mile;
                default:
                    return DxfUnit.None;
            }
        }

        /// <summary>Sets drawing $INSUNITS and keeps RASTERVARIABLES group 72 in step when ACAD_IMAGE_VARS exists.</summary>
        internal static void SetInsunits(DxfDatabase database, DxfUnits units)
        {
            database.Insunits = units;
            SyncRasterVariablesUnit(database);
        }

        /// <summary>Updates RASTERVARIABLES group 72 to match $INSUNITS when ACAD_IMAGE_VARS already exists.</summary>
        internal static void SyncRasterVariablesUnit(DxfDatabase database)
        {
            if (database == null)
            {
                return;
            }

            DxfRasterVariables variables = ImageVariables(database);

            if (variables != null)
            {
                DxfUnit target = RasterUnitFromInsunits(database.Insunits);

                if (variables.UserScale != target)
                {
                    variables.UserScale = target;
                }
            }
        }

        /// <summary>The drawing unit used to size raster images: the drawing's $INSUNITS.</summary>
        internal static DxfUnits ImageUnits(DxfDatabase database) => database?.Insunits ?? DxfUnits.Undefined;

        /// <summary>
        /// Attaches the picture a request names and places its IMAGE, in one undo step, as AutoCAD 2021's -IMAGE Attach asks:
        /// "Specify insertion point &lt;0,0&gt;:", "Base image size: Width: 10.583333, Height: 7.9375, Millimeters", "Specify
        /// scale factor or [Unit] &lt;1&gt;:" and "Specify rotation angle &lt;0&gt;:". A definition of the name and path is reused; one of the
        /// name and another path is refused, as AutoCAD refuses it.
        /// </summary>
        private static IEnumerable<CadPrompt> PlaceImage(CadCommandContext c, CadAttachRequest request, bool typed)
        {
            if (request.Error != null)
            {
                c.Write(request.Error);
                yield break;
            }

            if (c.Database.NamedObjectsDictionary == null)
            {
                c.Write(CadTexts.Get("cmd.xrefs.images-are-kept-in-the-drawings"));
                yield break;
            }

            string name = (request.Name ?? string.Empty).Trim();

            if (!IsBlockName(name))
            {
                c.Write(CadTexts.Format("cmd.xrefs.invalid-image-name", name));
                yield break;
            }

            DxfDBDictionary images = CadXrefManager.Images(c.Database);

            if (images != null && images.Contains(name))
            {
                var existing = images.GetAt(name) as DxfRasterImageDef;

                if (
                    existing == null
                    || (
                        !string.Equals(
                            c.Document.Xrefs.Locate(existing.SourceFileName),
                            request.FileName,
                            StringComparison.OrdinalIgnoreCase
                        )
                        && !string.Equals(existing.SourceFileName, request.FileName, StringComparison.OrdinalIgnoreCase)
                    )
                )
                {
                    c.Write(CadTexts.Format("cmd.xrefs.warning-the-image-name-is-already", name));
                    yield break;
                }
            }

            GeoPoint3 point = request.Point;
            double scale = request.Scale.X;
            double rotation = request.Rotation;

            DxfUnits imageUnits = ImageUnits(c.Database);

            bool hasResolution =
                request.ResolutionUnits != DxfUnit.None
                && request.MillimetresPerPixelX > 0.0
                && request.MillimetresPerPixelY > 0.0;
            CadAttachRequest.ImageBaseSize(
                request.PixelWidth,
                request.PixelHeight,
                hasResolution ? request.MillimetresPerPixelX : 0.0,
                hasResolution ? request.MillimetresPerPixelY : 0.0,
                imageUnits,
                out double baseWidth,
                out double baseHeight
            );

            if (request.SpecifyPointOnScreen)
            {
                yield return CadPrompt.ForPoint(
                    CadTexts.Get("cmd.common.specify-insertion-point"),
                    null,
                    null,
                    typed ? "0,0" : null
                );

                if (c.Input.IsPoint)
                {
                    point = P3(c.Input.Point);
                }
                else if (!c.Input.IsNone || !typed)
                {
                    yield break;
                }
            }

            if (request.SpecifyScaleOnScreen)
            {
                while (true)
                {
                    c.Write(
                        CadTexts.Line(
                            "cmd.xrefs.base-image-size-width-height",
                            Plain(baseWidth),
                            Plain(baseHeight),
                            UnitName(imageUnits)
                        )
                    );
                    yield return CadPrompt
                        .ForDistance(
                            CadTexts.Get("cmd.common.specify-scale-factor"),
                            new GeoPoint2(point.X, point.Y),
                            hasResolution ? new[] { "Unit" } : null,
                            "1"
                        )
                        .PositiveOnly();

                    if (c.Input.Kind == CadInputKind.Keyword && c.Input.Is("Unit"))
                    {
                        yield return CadPrompt.ForKeyword(
                            CadTexts.Get("cmd.xrefs.enter-unit"),
                            PdfUnits,
                            UnitName(imageUnits)
                        );

                        if (c.Input.Kind == CadInputKind.Keyword)
                        {
                            DxfUnit chosen = RasterUnitFromKeyword(c.Input.Text);
                            DxfUnits chosenUnits = InsunitsFromRasterUnit(chosen);

                            if (c.Database.Insunits != chosenUnits)
                            {
                                var records = new List<CadEditRecord>();
                                Setting(records, "$INSUNITS", (int)c.Database.Insunits, (int)chosenUnits);
                                c.Apply(records, s => Keep(() => SetInsunits(s.Database, chosenUnits), true));
                            }

                            imageUnits = ImageUnits(c.Database);
                            CadAttachRequest.ImageBaseSize(
                                request.PixelWidth,
                                request.PixelHeight,
                                hasResolution ? request.MillimetresPerPixelX : 0.0,
                                hasResolution ? request.MillimetresPerPixelY : 0.0,
                                imageUnits,
                                out baseWidth,
                                out baseHeight
                            );
                            continue;
                        }

                        if (c.Input.IsNone)
                        {
                            continue;
                        }

                        yield break;
                    }

                    if (c.Input.Kind == CadInputKind.Number)
                    {
                        scale = c.Input.Number;
                        break;
                    }

                    if (c.Input.IsNone)
                    {
                        break;
                    }

                    yield break;
                }
            }

            if (request.SpecifyRotationOnScreen)
            {
                yield return CadPrompt
                    .ForAngle(
                        CadTexts.Get("cmd.common.specify-rotation-angle"),
                        new GeoPoint2(point.X, point.Y),
                        null,
                        Number(0.0)
                    )
                    .Turning();

                if (c.Input.Kind == CadInputKind.Number)
                {
                    rotation = c.Input.Number;
                }
            }

            if (
                double.IsNaN(scale)
                || double.IsInfinity(scale)
                || scale <= 0.0
                || double.IsNaN(rotation)
                || double.IsInfinity(rotation)
            )
            {
                c.Write(CadTexts.Get("cmd.common.value-positive-nonzero"));
                yield break;
            }

            double angle = c.Session.Ucs.AngleToWorld(rotation);
            double width = baseWidth * scale;
            double height = baseHeight * scale;
            var u = new GeoVector3(width * Math.Cos(angle), width * Math.Sin(angle), 0.0);
            var v = new GeoVector3(-height * Math.Sin(angle), height * Math.Cos(angle), 0.0);
            string saved = request.SavedPath;
            var pixels = new GeoVector2(request.PixelWidth, request.PixelHeight);
            double mmX = request.MillimetresPerPixelX;
            double mmY = request.MillimetresPerPixelY;
            DxfUnit resolutionUnits = request.ResolutionUnits;
            CadSpace space = c.Space;
            c.Apply(null, s =>
            {
                // Create RASTERVARIABLES before adding the first IMAGEDEF so group 72 is initialized from $INSUNITS
                // (rather than DxfFile.ImageDefWritten defaulting it to 0).
                DxfRasterVariables.GetRasterVariables(s.Database);
                SyncRasterVariablesUnit(s.Database);

                DxfDBDictionary dictionary = CadXrefManager.Images(s.Database)
                    ?? DxfRasterImageDef.CreateImageDictionary(s.Database);
                DxfRasterImageDef definition;

                if (dictionary.Contains(name))
                {
                    definition = (DxfRasterImageDef)dictionary.GetAt(name);
                }
                else
                {
                    definition = new DxfRasterImageDef(saved, pixels);

                    if (resolutionUnits != DxfUnit.None && mmX > 0.0 && mmY > 0.0)
                    {
                        definition.ResolutionMMPerPixel = new GeoVector2(mmX, mmY);
                        definition.ResolutionUnits = resolutionUnits;
                    }
                    else if (pixels.X > 0.0)
                    {
                        double perPixel = 1.0 / pixels.X;
                        definition.ResolutionMMPerPixel = new GeoVector2(perPixel, perPixel);
                    }

                    dictionary.SetAt(name, definition);
                }

                var image = new DxfRasterImage(definition);
                image.SetOrientation(point, u, v);
                s.Append(space, Current(c, image));
            });

            c.Session.LastImage = name;
        }

        /// <summary>A number as AutoCAD prints a size: up to six places, no zeros after the last figure; 1, 0.75, 10.583333.</summary>
        private static string Plain(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

        /// <summary>
        /// IMAGECLIP (ICL): "Select image to clip:", then "Enter image clipping option [ON/OFF/Delete/New boundary] &lt;New&gt;:":
        /// ON and OFF switch the clip, Delete takes the boundary away (writing group 280 = 0 and leaving group 290 as AutoCAD 2021
        /// does), New boundary asks a rectangle, a polygon or a polyline, Invert clip switching between hiding what lies outside and
        /// what lies inside, as AutoCAD 2021 asks.
        /// </summary>
        private static IEnumerable<CadPrompt> ImageClip(CadCommandContext c)
        {
            string handle = null;
            DxfRasterImage picked = null;

            while (picked == null)
            {
                yield return CadPrompt.ForEntity(CadTexts.Get("cmd.xrefs.select-image-to-clip"));

                if (c.Input.Kind != CadInputKind.Selection)
                {
                    yield break;
                }

                string candidate = c.Input.Handles[0];

                if (c.Document.FindEntity(candidate) is DxfRasterImage image && !(image is DxfWipeout))
                {
                    handle = candidate;
                    picked = image;
                }
            }

            if (CadLayerEditor.IsLocked(c.Database, picked.Layer))
            {
                c.Write(CadTexts.Get("cmd.common.image-on-locked-layer"));
                yield break;
            }

            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.xrefs.enter-image-clipping-option"),
                new[] { "ON", "OFF", "Delete", "New boundary" },
                "New"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            string option = c.Input.Text;

            if (option == "ON" || option == "OFF")
            {
                bool on = option == "ON";
                c.Apply(
                    new[]
                    {
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            handle,
                            "Clipping",
                            null,
                            on ? "On" : "Off"
                        ),
                    },
                    s => ((DxfRasterImage)s.Document.FindEntity(handle)).IsClipped = on
                );
                yield break;
            }

            if (option == "Delete")
            {
                c.Apply(
                    new[]
                    {
                        new CadEditRecord(
                            CadEditRecordKind.PropertyChanged,
                            handle,
                            "Clip boundary", // not translated: the name of an edit, read by programs
                            null,
                            "Whole image" // not translated: the name of an edit, read by programs
                        ),
                    },
                    s => ((DxfRasterImage)s.Document.FindEntity(handle)).SetClipBoundaryToWholeImage()
                );
                yield break;
            }

            if (Clipped(picked))
            {
                yield return CadPrompt.ForKeyword(
                    CadTexts.Get("cmd.xrefs.delete-old-boundary"),
                    new[] { "No", "Yes" },
                    "Yes"
                );

                if (c.Input.Is("No"))
                {
                    yield break;
                }
            }

            bool inverted = false;
            List<GeoPoint2> pixelBoundary = null;
            DxfClipBoundaryType type = DxfClipBoundaryType.Rectangle;
            Tolerance tolerance = c.Session.Tolerance;

            while (pixelBoundary == null)
            {
                c.Write(
                    inverted
                        ? CadTexts.Get("cmd.xrefs.inside-mode-objects-inside-boundary-will")
                        : CadTexts.Get("cmd.xrefs.outside-mode-objects-outside-boundary-will")
                );
                yield return ClipBoundaryPrompt();

                if (c.Input.Kind != CadInputKind.Keyword)
                {
                    yield break;
                }

                if (c.Input.Is("Invert clip"))
                {
                    inverted = !inverted;
                    continue;
                }

                GeoTransform3 toPixels;

                try
                {
                    toPixels = picked.PixelToModelTransform.Inverse(tolerance);
                }
                catch (InvalidOperationException)
                {
                    c.Write(CadTexts.Get("cmd.xrefs.invalid-clipping-boundary"));
                    yield break;
                }

                double imgWidth = picked.ImageWidth;
                double imgHeight = picked.ImageHeight;

                if (c.Input.Is("Rectangular"))
                {
                    GeoPoint3 pixelOrigin = picked.PixelToModelTransform.Transform(new GeoPoint3(0.0, 0.0, 0.0));
                    double pxU = picked
                        .PixelToModelTransform.Transform(new GeoPoint3(1.0, 0.0, 0.0))
                        .DistanceTo(pixelOrigin);
                    double pxV = picked
                        .PixelToModelTransform.Transform(new GeoPoint3(0.0, 1.0, 0.0))
                        .DistanceTo(pixelOrigin);

                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.xrefs.specify-first-corner-point"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    GeoPoint2 first = c.Input.Point;
                    GeoPoint3 pfRaw = toPixels.Transform(new GeoPoint3(first.X, first.Y, 0.0));
                    GeoPoint2 p0 = ClampPixel(new GeoPoint2(pfRaw.X, pfRaw.Y), imgWidth, imgHeight);

                    while (true)
                    {
                        yield return CadPrompt.ForPoint(CadTexts.Get("cmd.xrefs.specify-opposite-corner-point"), first);

                        if (!c.Input.IsPoint)
                        {
                            yield break;
                        }

                        GeoPoint2 second = c.Input.Point;
                        GeoPoint3 psRaw = toPixels.Transform(new GeoPoint3(second.X, second.Y, 0.0));
                        GeoPoint2 p1 = ClampPixel(new GeoPoint2(psRaw.X, psRaw.Y), imgWidth, imgHeight);

                        if (
                            Math.Abs(p1.X - p0.X) * pxU <= tolerance.EqualPoint
                            || Math.Abs(p1.Y - p0.Y) * pxV <= tolerance.EqualPoint
                        )
                        {
                            c.Write(CadTexts.Get("cmd.xrefs.zero-size-rectangular-clipping-boundary-is"));
                            continue;
                        }

                        pixelBoundary = new List<GeoPoint2>
                        {
                            p0,
                            new GeoPoint2(p0.X, p1.Y),
                            p1,
                            new GeoPoint2(p1.X, p0.Y),
                            p0,
                        };
                        type = DxfClipBoundaryType.Rectangle;
                        break;
                    }

                    continue;
                }

                if (c.Input.Is("Polygonal"))
                {
                    var points = new List<GeoPoint2>();
                    yield return CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-first-point"));

                    if (!c.Input.IsPoint)
                    {
                        yield break;
                    }

                    points.Add(c.Input.Point);

                    while (true)
                    {
                        yield return CadPrompt.ForPoint(
                            CadTexts.Get("cmd.common.specify-next-point"),
                            points[points.Count - 1],
                            points.Count >= 3 ? new[] { "Close", "Undo" } : new[] { "Undo" }
                        );

                        if (c.Input.IsPoint)
                        {
                            points.Add(c.Input.Point);
                            continue;
                        }

                        if (c.Input.Is("Undo"))
                        {
                            if (points.Count > 1)
                            {
                                points.RemoveAt(points.Count - 1);
                            }

                            continue;
                        }

                        break;
                    }

                    if (points.Count < 3)
                    {
                        yield break;
                    }

                    var pixels = new List<GeoPoint2>(points.Count + 1);

                    foreach (GeoPoint2 corner in points)
                    {
                        GeoPoint3 pixel = toPixels.Transform(new GeoPoint3(corner.X, corner.Y, 0.0));
                        pixels.Add(ClampPixel(new GeoPoint2(pixel.X, pixel.Y), imgWidth, imgHeight));
                    }

                    pixels.Add(pixels[0]);
                    pixelBoundary = pixels;
                    type = DxfClipBoundaryType.Poly;
                    continue;
                }

                while (true)
                {
                    yield return CadPrompt.ForEntity(CadTexts.Get("cmd.xrefs.select-polyline"));

                    if (c.Input.Kind != CadInputKind.Selection)
                    {
                        yield break;
                    }

                    DxfEntity pickedEntity = c.Document.FindEntity(c.Input.Handles[0]);

                    if (!TryPolylineVertices(pickedEntity, out List<GeoPoint3> vertices))
                    {
                        continue;
                    }

                    var worldOpen = new List<GeoPoint2>(vertices.Count);

                    for (int i = 0; i < vertices.Count; i++)
                    {
                        var pt = new GeoPoint2(vertices[i].X, vertices[i].Y);

                        if (worldOpen.Count == 0 || (pt - worldOpen[worldOpen.Count - 1]).Length > tolerance.EqualPoint)
                        {
                            worldOpen.Add(pt);
                        }
                    }

                    if (
                        worldOpen.Count > 1
                        && (worldOpen[worldOpen.Count - 1] - worldOpen[0]).Length <= tolerance.EqualPoint
                    )
                    {
                        worldOpen.RemoveAt(worldOpen.Count - 1);
                    }

                    if (worldOpen.Count < 3 || PdfSelfIntersects(worldOpen, tolerance.EqualPoint))
                    {
                        c.Write(CadTexts.Get("cmd.xrefs.invalid-clipping-boundary"));
                        continue;
                    }

                    var pixelOpen = new List<GeoPoint2>(worldOpen.Count);

                    foreach (GeoPoint2 pt in worldOpen)
                    {
                        GeoPoint3 px = toPixels.Transform(new GeoPoint3(pt.X, pt.Y, 0.0));
                        pixelOpen.Add(new GeoPoint2(px.X, px.Y));
                    }

                    double maxPixelX = Math.Max(-0.5, imgWidth - 0.5);
                    double maxPixelY = Math.Max(-0.5, imgHeight - 0.5);

                    if (IsBoundaryEntirelyOutsideRect(pixelOpen, -0.5, -0.5, maxPixelX, maxPixelY, 1E-9))
                    {
                        c.Write(CadTexts.Get("cmd.xrefs.new-clip-boundary-entirely-outside-image"));
                        c.Write(CadTexts.Get("cmd.xrefs.old-boundary-restored"));
                        continue;
                    }

                    if (
                        IsAxisAlignedRectangleInsideImage(
                            worldOpen,
                            pixelOpen,
                            maxPixelX,
                            maxPixelY,
                            tolerance.EqualPoint
                        )
                    )
                    {
                        pixelBoundary = new List<GeoPoint2>
                        {
                            pixelOpen[0],
                            pixelOpen[1],
                            pixelOpen[2],
                            pixelOpen[3],
                            pixelOpen[0],
                        };
                        type = DxfClipBoundaryType.Rectangle;
                        break;
                    }

                    List<GeoPoint2> clipped = ClipPolygonToImage(pixelOpen, imgWidth, imgHeight);

                    if (clipped.Count < 3)
                    {
                        c.Write(CadTexts.Get("cmd.xrefs.invalid-clipping-boundary"));
                        continue;
                    }

                    clipped.Add(clipped[0]);
                    pixelBoundary = clipped;
                    type = DxfClipBoundaryType.Poly;
                    break;
                }
            }

            if (inverted && string.CompareOrdinal(c.Database.Version ?? string.Empty, "AC1024") < 0)
            {
                c.Write(CadTexts.Get("cmd.xrefs.an-inverted-clip-needs-a-drawing"));
                yield break;
            }

            List<GeoPoint2> finalPixels = pixelBoundary;
            DxfClipBoundaryType kind = type;
            bool invert = inverted;
            c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        handle,
                        "Clip boundary", // not translated: the name of an edit, read by programs
                        null,
                        kind == DxfClipBoundaryType.Rectangle ? "Rectangular" : "Polygonal"
                    ),
                },
                s =>
                {
                    var image = (DxfRasterImage)s.Document.FindEntity(handle);
                    image.SetClipBoundary(kind, finalPixels);
                    image.IsClipped = true;

                    if (invert || image.IsClipInverted)
                    {
                        image.IsClipInverted = invert;
                    }
                }
            );
        }

        /// <summary>Whether an image record has an active clip boundary stored (DXF group 280 = 1).</summary>
        internal static bool HasImageClipBoundary(DxfRasterImage image)
        {
            if (image == null)
            {
                return false;
            }

            if (image.Item?.File != null)
            {
                foreach (DxfTypedValue group in image.Item.File.OwnGroupsOf(image.Item, 0))
                {
                    if (group.TypeCode == 280)
                    {
                        return int.TryParse(
                                group.Value?.Trim(),
                                NumberStyles.Integer,
                                CultureInfo.InvariantCulture,
                                out int state
                            )
                            && state != 0;
                    }
                }

                return false;
            }

            return true;
        }

        /// <summary>Clamps a 2D point to the axis-aligned rectangle [minX, maxX] x [minY, maxY].</summary>
        private static GeoPoint2 ClampPointToRect(GeoPoint2 point, double minX, double minY, double maxX, double maxY)
        {
            double x =
                point.X < minX ? minX
                : point.X > maxX ? maxX
                : point.X;
            double y =
                point.Y < minY ? minY
                : point.Y > maxY ? maxY
                : point.Y;
            return new GeoPoint2(x, y);
        }

        /// <summary>Clamps a pixel coordinate to an image's pixel boundary [-0.5, width - 0.5] x [-0.5, height - 0.5].</summary>
        private static GeoPoint2 ClampPixel(GeoPoint2 pixel, double width, double height) =>
            ClampPointToRect(pixel, -0.5, -0.5, Math.Max(-0.5, width - 0.5), Math.Max(-0.5, height - 0.5));

        /// <summary>Clips a polygon in image pixel coordinates to [-0.5, width - 0.5] x [-0.5, height - 0.5] via Sutherland-Hodgman.</summary>
        private static List<GeoPoint2> ClipPolygonToImage(
            IReadOnlyList<GeoPoint2> polygon,
            double width,
            double height
        ) =>
            ClipPolygonToRect(
                polygon,
                -0.5,
                -0.5,
                Math.Max(-0.5, width - 0.5),
                Math.Max(-0.5, height - 0.5),
                yAxisInverted: true
            );

        /// <summary>Clips a polygon to the axis-aligned rectangle [minX, maxX] x [minY, maxY] via Sutherland-Hodgman (used by IMAGECLIP and PDFCLIP Select polyline).</summary>
        internal static List<GeoPoint2> ClipPolygonToRect(
            IReadOnlyList<GeoPoint2> polygon,
            double minX,
            double minY,
            double maxX,
            double maxY,
            double pointTolerance = 1E-9,
            bool yAxisInverted = false
        )
        {
            var current = new List<GeoPoint2>(polygon);
            current = ClipHalfPlane(current, p => p.X >= minX, (a, b) => IntersectVertical(a, b, minX));
            current = ClipHalfPlane(current, p => p.X <= maxX, (a, b) => IntersectVertical(a, b, maxX));
            current = ClipHalfPlane(current, p => p.Y >= minY, (a, b) => IntersectHorizontal(a, b, minY));
            current = ClipHalfPlane(current, p => p.Y <= maxY, (a, b) => IntersectHorizontal(a, b, maxY));

            var cleaned = new List<GeoPoint2>(current.Count);

            foreach (GeoPoint2 pt in current)
            {
                if (cleaned.Count == 0 || (pt - cleaned[cleaned.Count - 1]).Length > pointTolerance)
                {
                    cleaned.Add(pt);
                }
            }

            if (cleaned.Count > 1 && (cleaned[cleaned.Count - 1] - cleaned[0]).Length <= pointTolerance)
            {
                cleaned.RemoveAt(cleaned.Count - 1);
            }

            // When the input closing edge (last -> first) lies wholly outside one side and crosses the other axis
            // from below its minimum to above its maximum in the underlay's increasing axis direction, AutoCAD 2021
            // starts the clipped boundary one vertex earlier (at our last vertex).
            if (cleaned.Count >= 3 && polygon.Count >= 2)
            {
                GeoPoint2 last = polygon[polygon.Count - 1];
                GeoPoint2 first = polygon[0];
                bool outsideY =
                    (last.Y < minY - pointTolerance && first.Y < minY - pointTolerance)
                    || (last.Y > maxY + pointTolerance && first.Y > maxY + pointTolerance);
                bool crossesXIncreasing = last.X < minX - pointTolerance && first.X > maxX + pointTolerance;
                bool outsideX =
                    (last.X < minX - pointTolerance && first.X < minX - pointTolerance)
                    || (last.X > maxX + pointTolerance && first.X > maxX + pointTolerance);
                bool crossesYIncreasing = yAxisInverted
                    ? last.Y > maxY + pointTolerance && first.Y < minY - pointTolerance
                    : last.Y < minY - pointTolerance && first.Y > maxY + pointTolerance;

                if ((outsideY && crossesXIncreasing) || (outsideX && crossesYIncreasing))
                {
                    GeoPoint2 tail = cleaned[cleaned.Count - 1];
                    cleaned.RemoveAt(cleaned.Count - 1);
                    cleaned.Insert(0, tail);
                }
            }

            return cleaned;
        }

        private static bool IsAxisAlignedRectangleInsideImage(
            IReadOnlyList<GeoPoint2> worldOpen,
            IReadOnlyList<GeoPoint2> pixelOpen,
            double maxPixelX,
            double maxPixelY,
            double worldTol
        )
        {
            if (worldOpen.Count != 4 || pixelOpen.Count != 4)
            {
                return false;
            }

            const double pixelTol = 1E-6;

            for (int i = 0; i < 4; i++)
            {
                GeoPoint2 p = pixelOpen[i];

                if (
                    p.X <= -0.5 + pixelTol
                    || p.X >= maxPixelX - pixelTol
                    || p.Y <= -0.5 + pixelTol
                    || p.Y >= maxPixelY - pixelTol
                )
                {
                    return false;
                }
            }

            return IsAxisAlignedRectangle(worldOpen, worldTol) && IsAxisAlignedRectangle(pixelOpen, pixelTol);
        }

        private static bool IsAxisAlignedRectangle(IReadOnlyList<GeoPoint2> pts, double tol)
        {
            GeoPoint2 p0 = pts[0];
            GeoPoint2 p1 = pts[1];
            GeoPoint2 p2 = pts[2];
            GeoPoint2 p3 = pts[3];

            if (Math.Abs(p2.X - p0.X) <= tol || Math.Abs(p2.Y - p0.Y) <= tol)
            {
                return false;
            }

            bool horizFirst =
                Math.Abs(p0.Y - p1.Y) <= tol
                && Math.Abs(p1.X - p2.X) <= tol
                && Math.Abs(p2.Y - p3.Y) <= tol
                && Math.Abs(p3.X - p0.X) <= tol;
            bool vertFirst =
                Math.Abs(p0.X - p1.X) <= tol
                && Math.Abs(p1.Y - p2.Y) <= tol
                && Math.Abs(p2.X - p3.X) <= tol
                && Math.Abs(p3.Y - p0.Y) <= tol;
            return horizFirst || vertFirst;
        }

        private static bool IsBoundaryEntirelyOutsideRect(
            IReadOnlyList<GeoPoint2> polygon,
            double minX,
            double minY,
            double maxX,
            double maxY,
            double tol
        )
        {
            double x0 = minX - tol;
            double y0 = minY - tol;
            double x1 = maxX + tol;
            double y1 = maxY + tol;

            for (int i = 0; i < polygon.Count; i++)
            {
                if (SegmentIntersectsRect(polygon[i], polygon[(i + 1) % polygon.Count], x0, y0, x1, y1))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool SegmentIntersectsRect(
            GeoPoint2 a,
            GeoPoint2 b,
            double minX,
            double minY,
            double maxX,
            double maxY
        )
        {
            double t0 = 0.0;
            double t1 = 1.0;

            return ClipSlab(b.X - a.X, a.X, minX, maxX, ref t0, ref t1)
                && ClipSlab(b.Y - a.Y, a.Y, minY, maxY, ref t0, ref t1);
        }

        private static bool ClipSlab(double delta, double start, double min, double max, ref double t0, ref double t1)
        {
            if (Math.Abs(delta) <= 1E-15)
            {
                return start >= min && start <= max;
            }

            double inv = 1.0 / delta;
            double enter = (min - start) * inv;
            double exit = (max - start) * inv;

            if (enter > exit)
            {
                double swap = enter;
                enter = exit;
                exit = swap;
            }

            if (enter > t0)
            {
                t0 = enter;
            }

            if (exit < t1)
            {
                t1 = exit;
            }

            return t0 <= t1;
        }

        private static List<GeoPoint2> ClipHalfPlane(
            List<GeoPoint2> input,
            Func<GeoPoint2, bool> inside,
            Func<GeoPoint2, GeoPoint2, GeoPoint2> intersect
        )
        {
            var output = new List<GeoPoint2>(input.Count);

            if (input.Count == 0)
            {
                return output;
            }

            GeoPoint2 last = input[input.Count - 1];
            GeoPoint2 first = input[0];

            // Keep first when inside; when last -> first exits, emit that exit first so the vertex start matches AutoCAD 2021.
            if (inside(last) && !inside(first))
            {
                output.Add(intersect(last, first));
            }

            for (int i = 0; i < input.Count; i++)
            {
                GeoPoint2 curr = input[i];
                GeoPoint2 next = input[(i + 1) % input.Count];
                bool currIn = inside(curr);
                bool nextIn = inside(next);

                if (currIn)
                {
                    output.Add(curr);
                }

                if (currIn != nextIn && !(i == input.Count - 1 && currIn && !nextIn))
                {
                    output.Add(intersect(curr, next));
                }
            }

            return output;
        }

        private static GeoPoint2 IntersectVertical(GeoPoint2 a, GeoPoint2 b, double x)
        {
            double dx = b.X - a.X;
            double t = Math.Abs(dx) > 1E-15 ? (x - a.X) / dx : 0.0;
            return new GeoPoint2(x, a.Y + t * (b.Y - a.Y));
        }

        private static GeoPoint2 IntersectHorizontal(GeoPoint2 a, GeoPoint2 b, double y)
        {
            double dy = b.Y - a.Y;
            double t = Math.Abs(dy) > 1E-15 ? (y - a.Y) / dy : 0.0;
            return new GeoPoint2(a.X + t * (b.X - a.X), y);
        }

        /// <summary>Extracts world vertices from a lightweight or heavy 2D polyline (leaving arcs out, as XCLIP, IMAGECLIP and PDFCLIP take them).</summary>
        internal static bool TryPolylineVertices(DxfEntity entity, out List<GeoPoint3> vertices)
        {
            if (entity is DxfPolyline lightweight)
            {
                vertices = new List<GeoPoint3>(lightweight.NumberOfVertices);

                for (int i = 0; i < lightweight.NumberOfVertices; i++)
                {
                    vertices.Add(lightweight.GetPointAtParameter(i));
                }

                return true;
            }

            if (entity is DxfPolyline2d heavy)
            {
                vertices = new List<GeoPoint3>();

                foreach (DxfVertex2d corner in heavy)
                {
                    vertices.Add(heavy.VertexPosition(corner));
                }

                return true;
            }

            vertices = null;
            return false;
        }

        /// <summary>Whether an image is clipped by a boundary of its own rather than its whole picture.</summary>
        internal static bool Clipped(DxfRasterImage image)
        {
            if (!image.IsClipped || !HasImageClipBoundary(image))
            {
                return false;
            }

            if (image.IsClipInverted)
            {
                return true;
            }

            IReadOnlyList<GeoPoint2> boundary = image.GetClipBoundary();

            if (image.ClipBoundaryType != DxfClipBoundaryType.Rectangle || boundary.Count != 5)
            {
                return true;
            }

            double across = image.ImageWidth;
            double up = image.ImageHeight;
            const double eps = 1E-6;
            return !(
                Math.Abs(boundary.Min(p => p.X) - (-0.5)) <= eps
                && Math.Abs(boundary.Min(p => p.Y) - (-0.5)) <= eps
                && Math.Abs(boundary.Max(p => p.X) - (across - 0.5)) <= eps
                && Math.Abs(boundary.Max(p => p.Y) - (up - 0.5)) <= eps
            );
        }

        /// <summary>TRANSPARENCY: "Select image(s):", then "Enter transparency mode [ON/OFF] &lt;OFF&gt;:", the transparent pixels of a picture letting what is under it show while ON.</summary>
        private static IEnumerable<CadPrompt> Transparency(CadCommandContext c)
        {
            foreach (
                CadPrompt prompt in c.SelectFirst(CadPrompt.ForSelection(CadTexts.Get("cmd.xrefs.select-image-s")), e =>
                    e is DxfRasterImage && !(e is DxfWipeout)
                )
            )
            {
                yield return prompt;
            }

            var images = new List<string>();

            foreach (string handle in c.Input.Handles ?? Array.Empty<string>())
            {
                if (c.Document.FindEntity(handle) is DxfRasterImage image && !(image is DxfWipeout))
                {
                    images.Add(handle);
                }
            }

            if (images.Count == 0)
            {
                yield break;
            }

            // AutoCAD 2021 defaults to <ON> whenever two or more images are selected, even if all are OFF.
            bool now = images.Count > 1 || ((DxfRasterImage)c.Document.FindEntity(images[0])).ImageTransparency;
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.xrefs.enter-transparency-mode"),
                new[] { "ON", "OFF" },
                now ? "ON" : "OFF"
            );

            if (c.Input.Kind != CadInputKind.Keyword)
            {
                yield break;
            }

            var unlocked = new List<string>();
            bool anyLocked = false;

            foreach (string handle in images)
            {
                var image = (DxfRasterImage)c.Document.FindEntity(handle);

                if (CadLayerEditor.IsLocked(c.Database, image.Layer))
                {
                    anyLocked = true;
                }
                else
                {
                    unlocked.Add(handle);
                }
            }

            if (anyLocked)
            {
                c.Write(CadTexts.Get("cmd.common.image-on-locked-layer"));
            }

            if (unlocked.Count == 0)
            {
                yield break;
            }

            bool on = c.Input.Is("ON");
            c.Apply(
                unlocked
                    .Select(h => new CadEditRecord(
                        CadEditRecordKind.PropertyChanged,
                        h,
                        "Transparency",
                        null,
                        on ? "On" : "Off"
                    ))
                    .ToList(),
                s =>
                {
                    foreach (string handle in unlocked)
                    {
                        ((DxfRasterImage)s.Document.FindEntity(handle)).ImageTransparency = on;
                    }
                }
            );
        }
    }
}
