using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>
    /// Batch 4 of acad.pgp's 2D commands, the command-line forms and SAVE: -PAN, -MTEXT (in CadCommands.DrawText.cs), -LAYOUT,
    /// -XBIND with XBIND, and SAVE; each asks in the words of AutoCAD 2021, read from its resources and its console.
    /// </summary>
    internal static partial class CadCommands
    {
        // The options -LAYOUT offers, as AutoCAD 2021 writes them; Set is what Enter takes, written in small letters there.
        private static readonly string[] LayoutChoices =
        {
            "Copy",
            "Delete",
            "New",
            "Template",
            "Rename",
            "SAveas",
            "Set",
            "?",
        };

        // What a layout's name may not hold, as AutoCAD 2021 says it.
        internal const string LayoutBadCharacters = "<>/\\\":;?*|,=`";

        // The kinds of symbol XBIND binds: how it is typed, the table of the drawing, and the word the prompt and the count use.
        private static readonly string[][] XbindKinds =
        {
            new[] { "Block", "BLOCK", "Block" },
            new[] { "Dimstyle", "DIMSTYLE", "Dimstyle" },
            new[] { "LAyer", "LAYER", "Layer" },
            new[] { "LType", "LTYPE", "Linetype" },
            new[] { "Style", "STYLE", "Style" },
        };

        private static void AddBatchFourBTo(CadCommandRegistry registry)
        {
            registry.Add(new CadCommand("-PAN", c => PanBody(c, true)));
            registry.Add(new CadCommand("-MTEXT", c => MTextBody(c, true)));
            registry.Add(new CadCommand("-LAYOUT", LayoutTyped));
            registry.Add(new CadCommand("-XBIND", XBind));
            registry.Add(new CadCommand("XBIND", XBindDialog));
            registry.Add(new CadCommand("SAVE", Save));
        }

        /// <summary>
        /// The first question of PAN: "Specify base point or displacement:". Typed as -PAN, Enter is refused, "Requires two
        /// points, or a displacement followed by ENTER.", and the question asked again, as AutoCAD 2021 does.
        /// </summary>
        private static IEnumerable<CadPrompt> PanBase(CadCommandContext c, bool typed)
        {
            while (true)
            {
                yield return CadPrompt.ForPoint(CadTexts.Get("cmd.pgp-batch4b.specify-base-point-or-displacement"));

                if (!typed || !c.Input.IsNone)
                {
                    yield break;
                }

                c.Write(CadTexts.Get("cmd.pgp-batch4b.requires-two-points-or-a-displacement"));
            }
        }

        #region -LAYOUT

        /// <summary>
        /// LAYOUT and -LAYOUT, which AutoCAD 2021 asks alike: "Enter layout option
        /// [Copy/Delete/New/Template/Rename/SAveas/Set/?] &lt;set&gt;:", each option one undo step: Copy makes a layout of
        /// another, named as the layout and (2) where the answer is Enter, with its sheet and its entities; Delete takes one out,
        /// the last leaving a new layout on the next tab (see <see cref="NewLayoutName"/>), and shows the next tab where it was the one shown; New adds one of the first name
        /// LayoutN not taken; Rename, Set and ? as AutoCAD asks them, the layout shown offered, the first tab where Model is
        /// shown. Template brings layouts in from a template file, SAveas saves one to a template (see
        /// <see cref="LayoutTemplate"/> and <see cref="LayoutSaveAs"/>).
        /// </summary>
        private static IEnumerable<CadPrompt> LayoutTyped(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.pgp-batch4b.enter-layout-option"),
                LayoutChoices,
                "set"
            );

            if (c.Input.Is("?"))
            {
                c.Write(CadTexts.Get("cmd.pgp-batch4b.active-layouts"));
                c.Write(string.Empty);

                foreach (
                    CadSpace space in LayoutSpaces(c)
                        .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                        .ThenBy(s => s.Name, StringComparer.Ordinal)
                )
                {
                    c.Write(
                        CadTexts.Line("cmd.pgp-batch4b.layout-block-name", space.Name.PadRight(12), space.Block.Name)
                    );
                }

                yield break;
            }

            if (c.Input.Is("Template") || c.Input.Is("SAveas"))
            {
                foreach (CadPrompt prompt in c.Input.Is("Template") ? LayoutTemplate(c) : LayoutSaveAs(c))
                {
                    yield return prompt;
                }

                yield break;
            }

            string option = c.Input.Kind == CadInputKind.Keyword ? c.Input.Text : null;
            string offered = OfferedLayout(c);

            if (option == "Set")
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-batch4b.enter-layout-to-make-current"), offered);
                string typed = Typed(c, offered);
                CadSpace space = FindLayout(c, typed);

                if (space == null)
                {
                    c.Write(CadTexts.Format("cmd.pgp-batch4b.cannot-find-layout", typed));
                    yield break;
                }

                c.Document.ShowSpace(space);
            }
            else if (option == "New")
            {
                int next = 1;

                while (FindLayout(c, "Layout" + next.ToString(CultureInfo.InvariantCulture)) != null)
                {
                    next++;
                }

                string proposed = "Layout" + next.ToString(CultureInfo.InvariantCulture);
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-batch4b.enter-new-layout-name"), proposed);
                string name = Typed(c, proposed);

                if (!LayoutNameFits(c, name))
                {
                    yield break;
                }

                if (FindLayout(c, name) != null)
                {
                    yield break;
                }

                CadEditResult made = c.Apply(
                    new[]
                    {
                        // not translated: the name of an edit, read by programs
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "New layout", null, name)
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => AddLayout(s.Database, name)
                );

                // AutoCAD 2021 gives the new layout of an imperial drawing (MEASUREMENT 0) a sheet in inches: Letter, its
                // long side across.
                if (made.Succeeded && CadLayoutWizard.IsImperial(c.Document) && FindLayout(c, name) is CadSpace sheet)
                {
                    CadPlotSettings settings = CadPlotSettings.Read(c.Document, sheet);
                    CadLayouts.SetInchSheet(settings);
                    CadLayouts.Written(settings.ApplyTo(c.Document, sheet));
                }

                // LAYOUTCREATEVIEWPORT 1: the new layout gets a viewport over its printable area, as MVIEW Fit makes one.
                CadSpace added =
                    made.Succeeded && c.Remembered(LayoutCreateViewportKey, 1.0) != 0.0 ? FindLayout(c, name) : null;

                if (added != null)
                {
                    CreateMViewViewports(c, new[] { new MViewSpec(added.PrintableBounds) }, space: added);
                }
            }
            else if (option == "Rename")
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-batch4b.enter-layout-to-rename"), offered);
                string old = Typed(c, offered);
                CadSpace space = FindLayout(c, old);

                if (space == null || space.IsModel)
                {
                    c.Write(
                        space == null
                            ? CadTexts.Format("cmd.pgp-batch4b.layout-does-not-exist", old)
                            : CadTexts.Get("cmd.pgp-batch4b.may-not-rename-model-tab")
                    );
                    yield break;
                }

                yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-batch4b.enter-new-layout-name-2"));
                string name = c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : string.Empty;

                if (!LayoutNameFits(c, name))
                {
                    yield break;
                }

                CadSpace taken = FindLayout(c, name);

                if (taken != null && taken != space)
                {
                    c.Write(CadTexts.Format("cmd.pgp-batch4b.layout-already-exists-not-renamed", name));
                    yield break;
                }

                DxfLayout layout = space.Layout;
                CadEditResult renamed = c.Apply(
                    new[]
                    {
                        // not translated: the name of an edit, read by programs
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Rename layout", space.Name, name)
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => CadNotices.RenameLayout(s.Database, layout, name)
                );

                if (renamed.Succeeded)
                {
                    c.Write(CadTexts.Format("cmd.pgp-batch4b.layout-renamed-to", old, name));
                }
            }
            else if (option == "Copy")
            {
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-batch4b.enter-name-of-layout-to-copy"), offered);
                string from = Typed(c, offered);
                CadSpace space = FindLayout(c, from);

                if (space == null || space.IsModel)
                {
                    c.Write(
                        space == null
                            ? CadTexts.Format("cmd.pgp-batch4b.layout-does-not-exist", from)
                            : CadTexts.Get("cmd.pgp-batch4b.may-not-copy-model-tab")
                    );
                    yield break;
                }

                string proposed = NextCopyLayoutName(c.Database, from);
                yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-batch4b.enter-layout-name-for-copy"), proposed);
                string name = Typed(c, proposed);

                if (!LayoutNameFits(c, name))
                {
                    yield break;
                }

                if (FindLayout(c, name) != null)
                {
                    c.Write(CadTexts.Format("cmd.pgp-batch4b.layout-already-exists-not-copied", name));
                    yield break;
                }

                DxfLayout source = space.Layout;
                CadEditResult copied = c.Apply(
                    new[]
                    {
                        // not translated: the name of an edit, read by programs
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Copy layout", space.Name, name)
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => CopyLayout(s.Database, source, name)
                );

                if (copied.Succeeded)
                {
                    c.Write(CadTexts.Format("cmd.pgp-batch4b.layout-copied-to", from, name));

                    // The blocks the sheet places stay the drawing's own: only what the sheet itself keeps is left behind.
                    if (c.Database.UnreadEntitiesNotCopied(new[] { source.BlockTableRecord }) is string unread)
                    {
                        c.Write(unread);
                    }
                }
            }
            else if (option == "Delete")
            {
                yield return CadPrompt.ForString(
                    CadTexts.Get("cmd.pgp-batch4b.enter-name-of-layout-to-delete"),
                    offered
                );
                string typed = Typed(c, offered);
                CadSpace space = FindLayout(c, typed);

                if (space == null || space.IsModel)
                {
                    c.Write(
                        space == null
                            ? CadTexts.Format("cmd.pgp-batch4b.cannot-find-layout-nothing-deleted", typed)
                            : CadTexts.Get("cmd.pgp-batch4b.may-not-delete-model-tab")
                    );
                    yield break;
                }

                DxfLayout layout = space.Layout;
                CadEditResult deleted = c.Apply(
                    new[]
                    {
                        // not translated: the name of an edit, read by programs
                        new CadEditRecord(CadEditRecordKind.TableChanged, null, "Delete layout", space.Name, null)
                        {
                            ChangesLayouts = true,
                        },
                    },
                    s => RemoveLayout(s.Database, layout)
                );

                if (deleted.Succeeded)
                {
                    c.Write(CadTexts.Format("cmd.pgp-batch4b.layout-deleted", typed));
                }
            }
        }

        /// <summary>What a prompt for text was answered: the words typed, trimmed, or the default where Enter was pressed.</summary>
        private static string Typed(CadCommandContext c, string offered) =>
            c.Input.Kind == CadInputKind.Text ? c.Input.Text.Trim() : offered;

        /// <summary>The layouts other than Model, whose block the tab shows.</summary>
        private static IEnumerable<CadSpace> LayoutSpaces(CadCommandContext c) =>
            c.Document.Spaces.Where(s => !s.IsModel && s.Layout != null && s.Block != null);

        /// <summary>Says why a name is no layout's, as AutoCAD 2021 says it; true where it is one.</summary>
        private static bool LayoutNameFits(CadCommandContext c, string name)
        {
            if (name.Length == 0 || name.Length > 255)
            {
                c.Write(CadTexts.Get("cmd.pgp-batch4b.invalid-layout-name"));
                return false;
            }

            if (name.IndexOfAny(LayoutBadCharacters.ToCharArray()) >= 0)
            {
                c.Write(CadTexts.Format("cmd.pgp-batch4b.invalid-characters-in-layout-name", name));
                c.Write(CadTexts.Format("cmd.pgp-batch4b.the-following-characters-are-not-valid", LayoutBadCharacters));
                return false;
            }

            return true;
        }

        /// <summary>A layout of the name, with the viewport that shows its sheet.</summary>
        internal static DxfLayout AddLayout(DxfDatabase database, string name)
        {
            var layout = new DxfLayout { LayoutName = name };
            layout.AddToLayoutDictionary(database, null);
            DxfViewport sheetViewport = layout.Initialize();
            CadZoom.FitSheetViewport(sheetViewport, CadSpace.SheetBox(layout), CadZoom.ConsoleAspect);
            CadNotices.Tell(CadNotice.LayoutCreated, database, layout.Handle, layout.LayoutName);
            return layout;
        }

        /// <summary>The default name AutoCAD 2021 offers for a copy of a layout: <c>Layout1 (2)</c>, then <c>(3)</c> and on.</summary>
        internal static string NextCopyLayoutName(DxfDatabase database, string sourceName)
        {
            int copies = 2;

            while (
                database.Layouts.Any(l =>
                    string.Equals(
                        l.LayoutName,
                        sourceName + " (" + copies.ToString(CultureInfo.InvariantCulture) + ")",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            )
            {
                copies++;
            }

            return sourceName + " (" + copies.ToString(CultureInfo.InvariantCulture) + ")";
        }

        /// <summary>A layout of the name made of another: its page settings, and a copy of every entity of its block, its viewports among them.</summary>
        internal static DxfLayout CopyLayout(DxfDatabase database, DxfLayout source, string name)
        {
            CadNotices.Tell(CadNotice.LayoutToBeCopied, database, source.Handle, source.LayoutName);
            var layout = new DxfLayout { LayoutName = name };
            layout.AddToLayoutDictionary(database, null);
            CopySheet(database, database, source, layout);
            CadNotices.Tell(
                CadNotice.LayoutCopied,
                database,
                source.Handle,
                source.LayoutName,
                layout.Handle,
                layout.LayoutName
            );
            return layout;
        }

        /// <summary>
        /// A layout taken out of the drawing with its block and what is drawn in it; where it was the last of the sheets a new
        /// layout takes its place, as AutoCAD leaves a drawing one (see <see cref="NewLayoutName"/>). The block named
        /// *Paper_Space, which AutoCAD refuses a drawing without, goes to the first sheet left where the one deleted held it.
        /// </summary>
        /// <param name="database">The drawing.</param>
        /// <param name="layout">The layout to take out, not Model.</param>
        internal static void RemoveLayout(DxfDatabase database, DxfLayout layout)
        {
            string handle = layout.Handle;
            string name = layout.LayoutName;
            CadNotices.Tell(CadNotice.LayoutToBeRemoved, database, handle, name);

            using (CadNotices.Quiet())
            {
                TakeOutLayout(database, layout);
            }

            CadNotices.Tell(CadNotice.LayoutRemoved, database, handle, name);
        }

        private static void TakeOutLayout(DxfDatabase database, DxfLayout layout)
        {
            DxfBlockTableRecord block = layout.BlockTableRecord;
            if (
                block != null
                && string.Equals(block.Name, DxfBlockTableRecord.PaperSpace, StringComparison.OrdinalIgnoreCase)
            )
            {
                RemoveHolderOfPaperSpace(database, layout);
                return;
            }

            if (block != null)
            {
                ForgetOverrides(database, block);
            }

            ForgetLayoutViews(database, layout);
            database.LayoutDictionary.Remove(layout.LayoutName);
            block?.Remove();

            if (!database.Layouts.Any(l => !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)))
            {
                AddLayout(database, NewLayoutName(database));
            }
        }

        /// <summary>
        /// The name AutoCAD 2021 gives the layout that replaces the last sheet deleted: the first LayoutN that no layout of the
        /// drawing has, whatever was deleted before (probed in accoreconsole in drawings of the acad template: Layout2 deleted
        /// and then Layout1 leaves Layout1; Layout2 renamed Foo, Layout1 and Foo deleted, Layout1 too).
        /// </summary>
        internal static string NewLayoutName(DxfDatabase database)
        {
            for (int n = 1; ; n++)
            {
                string name = "Layout" + n.ToString(CultureInfo.InvariantCulture);

                if (!database.Layouts.Any(l => string.Equals(l.LayoutName, name, StringComparison.OrdinalIgnoreCase)))
                {
                    return name;
                }
            }
        }

        /// <summary>Takes the overrides of layers in the viewports of a block out of the layers, as a block is taken out of the drawing: a layer keeps them by the viewport's handle and nothing else takes them out.</summary>
        private static void ForgetOverrides(DxfDatabase database, DxfBlockTableRecord block)
        {
            List<DxfLayerTableRecord> layers = database.LayerTable.Where(l => l.HasOverrides).ToList();

            if (layers.Count == 0)
            {
                return;
            }

            foreach (DxfViewport viewport in block.OfType<DxfViewport>().ToList())
            {
                foreach (DxfLayerTableRecord layer in layers)
                {
                    if (layer.HasViewportOverrides(viewport))
                    {
                        layer.RemoveViewportOverrides(viewport);
                    }
                }
            }
        }

        /// <summary>
        /// Takes out the layout whose block is <c>*Paper_Space</c>, the one that block, drawn in the ENTITIES section, belongs
        /// to, and which AutoCAD refuses a DXF without ("Missing Default entry *Paper_Space in SymbolTable:BLOCK_RECORD"; a
        /// block of that name that holds entities in BLOCKS is refused too). AutoCAD 2021 gives the block to the layout that
        /// follows and leaves it everything it had (probed: with Layout1, handle 59, deleted from Layout1 and Layout2, handle 5E,
        /// Layout2 is listed with the block *Paper_Space, the handle 5E, its tab, its own sheet viewport and last active
        /// viewport, and its viewports and entities on their handles). So the layout that follows, the last where there is
        /// none, takes the block (<c>DxfLayout.TakeBlockOf</c>); what the block held is erased, its viewport 1 too, and what the
        /// layout drew in its old block is moved into it with its handles; the old block and the deleted layout are taken out.
        /// A drawing left with no sheet gets a new layout the same way, on the tab after the deleted one and named as
        /// <see cref="NewLayoutName"/> names it (deleting Layout1 alone leaves Layout1 on tab 2, as AutoCAD 2021 does). The next
        /// layout keeps its draw order, and the deleted layout's goes with it. The views saved in the deleted layout are
        /// left in no layout, as AutoCAD 2021 leaves them (probed: they stay in the VIEW table), and those of the next layout
        /// stay in it.
        /// </summary>
        private static void RemoveHolderOfPaperSpace(DxfDatabase database, DxfLayout layout)
        {
            DxfBlockTableRecord block = layout.BlockTableRecord;
            string removed = layout.LayoutName;
            List<DxfLayout> others = database
                .Layouts.Where(l =>
                    l != layout
                    && !string.Equals(l.LayoutName, "Model", StringComparison.OrdinalIgnoreCase)
                    && l.BlockTableRecord != null
                )
                .ToList();
            DxfLayout next = others.FirstOrDefault(l => l.TabOrder > layout.TabOrder) ?? others.LastOrDefault();

            bool made = next == null;

            if (made)
            {
                // Named after this layout, which is the only one, so that it clashes with none; this one taken out, it is
                // named as a layout that replaces the last sheet is.
                next = AddLayout(database, removed + "+");
            }

            DxfBlockTableRecord nextBlock = next.BlockTableRecord;
            List<DxfEntity> kept = nextBlock.ToList();
            bool sheet = kept.Exists(e => e is DxfViewport v && v.Number == 1);
            next.TakeBlockOf(layout);

            IReadOnlyList<DxfEntity> order = nextBlock.DrawOrderTable?.GetFullDrawOrder();

            // With entities of the DWG that are not read, which are among the others by their sort handles alone.
            List<string> drawn =
                order != null && database.UnreadState != null ? nextBlock.DrawOrderTable.DrawnHandles() : null;

            foreach (DxfEntity entity in block.ToList())
            {
                if (entity is DxfViewport viewport && viewport.Number == 1)
                {
                    // The sheet viewport of the layout that goes is dropped for the next layout's own, or a new one made from
                    // its sheet where it has none, as AutoCAD 2021 does.
                    viewport.EraseSheetViewport();
                }
                else
                {
                    entity.Erase();
                }
            }

            // The draw order of the deleted layout names what is erased; the next layout's own is put on the block.
            DxfDBDictionary extension = block.ExtensionDictionary;

            if (extension != null && extension.Contains(DxfDrawOrderTable.Key))
            {
                extension.Remove(DxfDrawOrderTable.Key);
            }

            block.AssumeOwnershipOf(kept);
            database.MoveUnreadOf(nextBlock, block);

            if (drawn != null)
            {
                block.CreateDrawOrderTable().SetDrawnHandles(drawn);
            }
            else if (order != null)
            {
                block.CreateDrawOrderTable().SetFullDrawOrder(order);
            }

            if (!sheet)
            {
                next.Initialize();
            }

            // A view saved in a layout names it by its handle: this layout's handle goes, and its views are in no layout then, as
            // AutoCAD 2021 leaves them (probed: they stay in the VIEW table); those of the next layout, whose handle stays, are
            // in it still.
            ForgetLayoutViews(database, layout);

            database.LayoutDictionary.Remove(removed);
            nextBlock.Remove();

            if (made)
            {
                next.LayoutName = NewLayoutName(database);
            }
        }

        /// <summary>Detaches any paperspace named views that still reference a layout being removed.</summary>
        private static void ForgetLayoutViews(DxfDatabase database, DxfLayout layout)
        {
            List<DxfViewTableRecord> ofThis = database
                .ViewTable.Where(v => v.IsPaperspaceView && IsLayout(v.Layout, layout))
                .ToList();

            foreach (DxfViewTableRecord view in ofThis)
            {
                view.Layout = null;
            }
        }

        /// <summary>Whether a layout a view names is a given one, by handle; false where the view names none.</summary>
        private static bool IsLayout(DxfLayout named, DxfLayout layout) =>
            named != null && string.Equals(named.Handle, layout.Handle, StringComparison.OrdinalIgnoreCase);

        #endregion

        #region -XBIND

        /// <summary>
        /// -XBIND and XBIND (the window shows no dialog of it): "Enter symbol type to bind
        /// [Block/Dimstyle/LAyer/LType/Style]:", then "Enter dependent Layer name(s):", names with wildcards parted by commas,
        /// as AutoCAD 2021 asks them; a layer, linetype, text style or dimension style an external reference brought
        /// (<c>grid|WALL</c>) is renamed <c>grid$0$WALL</c> and is the drawing's own, a block of the reference's drawing becomes
        /// the block <c>grid$0$BLK</c>. Prints "1 Layer(s) bound." or "No matching Layer names found." and ends the command
        /// immediately, as AutoCAD 2021 does, the whole command one undo step.
        /// </summary>
        private static IEnumerable<CadPrompt> XBind(CadCommandContext c)
        {
            yield return CadPrompt.ForKeyword(
                CadTexts.Get("cmd.pgp-batch4b.enter-symbol-type-to-bind"),
                XbindKinds.Select(k => k[0]).ToArray()
            );

            string[] kind = c.Input.Kind == CadInputKind.Keyword ? XbindKinds.First(k => c.Input.Is(k[0])) : null;

            if (kind == null)
            {
                yield break;
            }

            yield return CadPrompt.ForString(XbindAsked(kind[1]));

            if (c.Input.Kind != CadInputKind.Text && c.Input.Kind != CadInputKind.None)
            {
                yield break;
            }

            string typed = c.Input.Kind == CadInputKind.Text ? c.Input.Text : string.Empty;
            string[] patterns = typed.Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
            int bound =
                patterns.Length == 0 ? 0
                : kind[1] == "BLOCK" ? BindBlocks(c, patterns)
                : BindSymbols(c, kind[1], patterns);

            c.Write(XbindBound(kind[1], bound));
        }

        // What -XBIND asks for the names of one kind.
        private static string XbindAsked(string kind)
        {
            switch (kind)
            {
                case "BLOCK":
                    return CadTexts.Get("cmd.pgp-batch4b.enter-dependent-block-names");
                case "DIMSTYLE":
                    return CadTexts.Get("cmd.pgp-batch4b.enter-dependent-dimstyle-names");
                case "LAYER":
                    return CadTexts.Get("cmd.pgp-batch4b.enter-dependent-layer-names");
                case "LTYPE":
                    return CadTexts.Get("cmd.pgp-batch4b.enter-dependent-linetype-names");
                default:
                    return CadTexts.Get("cmd.pgp-batch4b.enter-dependent-style-names");
            }
        }

        /// <summary>The names of the records of a table that an external reference brought, in ordinal order.</summary>
        private static List<string> DependentNames(CadCommandContext c, string table)
        {
            IEnumerable<DxfSymbolTableRecord> records =
                table == "LAYER" ? c.Database.LayerTable.Cast<DxfSymbolTableRecord>()
                : table == "LTYPE" ? c.Database.LinetypeTable.Cast<DxfSymbolTableRecord>()
                : table == "STYLE" ? c.Database.TextStyleTable.Cast<DxfSymbolTableRecord>()
                : c.Database.DimStyleTable.Cast<DxfSymbolTableRecord>();
            return records
                .Where(r => r.IsDependent && !string.IsNullOrEmpty(r.Name))
                .Select(r => r.Name)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>Binds the layers, linetypes, text styles or dimension styles of a table that the patterns name; how many.</summary>
        private static int BindSymbols(CadCommandContext c, string table, string[] patterns)
        {
            List<string> matched = DependentNames(c, table)
                .Where(n => patterns.Any(p => CadWildcard.IsMatch(n, p, true)))
                .ToList();

            if (matched.Count == 0)
            {
                return 0;
            }

            int bound = 0;
            XbindBegins(c, matched, table, name =>
                table == "LAYER" && c.Database.LayerTable.Has(name) ? c.Database.LayerTable[name].Handle : null
            );
            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(CadEditRecordKind.TableChanged, null, "XBIND", string.Join(",", matched), null),
                },
                s => bound = s.Database.BindDependentSymbols(table, matched)
            );
            XbindEnds(c, matched, result.Succeeded);
            if (!result.Succeeded)
            {
                c.Write(CadTexts.Format("cmd.pgp-batch4b.cannot-bind", result.Message));
            }

            return result.Succeeded ? bound : 0;
        }

        /// <summary>
        /// Binds the blocks of the drawings the external references name, <c>grid|BLK</c> for the block BLK of the drawing grid
        /// references, as the blocks <c>grid$0$BLK</c> holding a copy of what it draws; a block of that name the drawing was
        /// left, by AutoCAD, as a record of the reference goes. The layers, linetypes and text styles its entities use are bound
        /// with it as AutoCAD 2021 binds them (<c>grid|WALL</c> as <c>grid$0$WALL</c>, the entities drawn on it): by the reference's
        /// records of the drawing where it has them, a text style it has none of made again from the reference's drawing. How many.
        /// </summary>
        private static int BindBlocks(CadCommandContext c, string[] patterns)
        {
            var plan = new List<Tuple<string, DxfBlockTableRecord, DxfDatabase>>();
            CadXrefManager xrefs = c.Document.Xrefs;

            foreach (
                DxfBlockTableRecord xref in c.Database.BlockTable.Where(b => b.IsFromExternalReference && !b.IsLayout)
            )
            {
                string found = xrefs.Locate(xref.PathName, c.Document.DrawingFolder);
                DxfDatabase source = found == null ? null : xrefs.Read(found).Database;

                if (source == null)
                {
                    continue;
                }

                foreach (DxfBlockTableRecord block in source.BlockTable)
                {
                    string name = xref.Name + "|" + block.Name;

                    if (
                        !block.IsLayout
                        && !block.IsAnonymous
                        && !block.Name.StartsWith("*", StringComparison.Ordinal)
                        && !block.IsFromExternalReference
                        && !block.IsDependent
                        && patterns.Any(p => CadWildcard.IsMatch(name, p, true))
                    )
                    {
                        plan.Add(Tuple.Create(name, block, source));
                    }
                }
            }

            if (plan.Count == 0)
            {
                return 0;
            }

            plan = plan.OrderBy(p => p.Item1, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.Item1, StringComparer.Ordinal)
                .ToList();
            int bound = 0;
            XbindBegins(c, plan.Select(p => p.Item1).ToList(), "BLOCK", name =>
            {
                string xref = name.Substring(0, name.IndexOf('|'));
                return c.Database.BlockTable.Has(xref) ? c.Database.BlockTable[xref].Handle : null;
            });
            CadEditResult result = c.Apply(
                new[]
                {
                    new CadEditRecord(
                        CadEditRecordKind.TableChanged,
                        null,
                        "XBIND",
                        string.Join(",", plan.Select(p => p.Item1)),
                        null
                    ),
                },
                s =>
                {
                    foreach (Tuple<string, DxfBlockTableRecord, DxfDatabase> step in plan)
                    {
                        string name = null;

                        for (int i = 0; name == null; i++)
                        {
                            string candidate = step.Item1.Replace(
                                "|",
                                "$" + i.ToString(CultureInfo.InvariantCulture) + "$"
                            );
                            name = s.Database.BlockTable.Has(candidate) ? null : candidate;
                        }

                        // What AutoCAD left of the reference's block, its record with a | in its name, goes with the binding.
                        if (s.Database.BlockTable.Has(step.Item1))
                        {
                            s.Database.BlockTable[step.Item1].Remove();
                        }

                        var made = new DxfBlockTableRecord { Name = name, Origin = step.Item2.Origin };
                        s.Database.BlockTable.Add(made);
                        CopyBlockProperties(step.Item2, made);
                        var had = new SymbolNames(s.Database);
                        // With the constraints of the block and the parameters they read, as AutoCAD 2021's XBIND brings them.
                        step.Item3.CloneWithConstraints(new List<DxfEntity>(step.Item2), made, null, out _);
                        BindSymbolsUsedBy(
                            s.Database,
                            made,
                            step.Item1.Substring(0, step.Item1.IndexOf('|') + 1),
                            had,
                            step.Item3
                        );
                        bound++;
                    }
                }
            );
            XbindEnds(c, plan.Select(p => p.Item1).ToList(), result.Succeeded);

            if (!result.Succeeded)
            {
                c.Write(CadTexts.Format("cmd.pgp-batch4b.cannot-bind", result.Message));
            }

            return result.Succeeded ? bound : 0;
        }

        /// <summary>
        /// Raises what AutoCAD 2021 raises as XBIND starts to bind (probe ev5, a layer and a block of an external reference): the start of
        /// the bind operation, <c>beginDeepClone</c>, and for a layer the phases 8 and 3 of <c>vlr-xrefSubcommandBindItem</c> and for a block the
        /// phases 7 and 3, each with the handle of the record bound (the handle of the reference's block for a block). A dimension style, a linetype
        /// and a text style raise the operation and the deep clone only: the phase AutoCAD gives them is not measured.
        /// </summary>
        private static void XbindBegins(
            CadCommandContext c,
            IReadOnlyList<string> names,
            string table,
            Func<string, string> handleOf
        )
        {
            c.Session.RaiseXrefOperationStarts(CadXrefOperation.Bind, names, Array.Empty<string>());
            c.Session.RaiseDeepCloneBegins(null);
            int phase =
                table == "BLOCK" ? 7
                : table == "LAYER" ? 8
                : 0;

            foreach (string name in names)
            {
                if (phase != 0)
                {
                    c.Session.RaiseXrefItemStarts(CadXrefOperation.Bind, null, handleOf(name), phase);
                    c.Session.RaiseXrefItemEnds(CadXrefOperation.Bind, null, handleOf(name), true);
                }
            }
        }

        /// <summary>Raises the end of the deep clone and of the bind operation of XBIND.</summary>
        private static void XbindEnds(CadCommandContext c, IReadOnlyList<string> names, bool succeeded)
        {
            c.Session.RaiseDeepCloneEnds(null, null, succeeded);
            c.Session.RaiseXrefOperationEnds(CadXrefOperation.Bind, names, Array.Empty<string>(), succeeded);
        }

        /// <summary>The names the layer, linetype, text style and dimension style tables of a drawing hold.</summary>
        private sealed class SymbolNames
        {
            internal SymbolNames(DxfDatabase database)
            {
                Layers = Names(database.LayerTable.Cast<DxfSymbolTableRecord>());
                Linetypes = Names(database.LinetypeTable.Cast<DxfSymbolTableRecord>());
                Styles = Names(database.TextStyleTable.Cast<DxfSymbolTableRecord>());
                DimStyles = Names(database.DimStyleTable.Cast<DxfSymbolTableRecord>());
            }

            internal HashSet<string> Layers { get; }

            internal HashSet<string> Linetypes { get; }

            internal HashSet<string> Styles { get; }

            internal HashSet<string> DimStyles { get; }

            private static HashSet<string> Names(IEnumerable<DxfSymbolTableRecord> records) =>
                new HashSet<string>(records.Select(r => r.Name ?? string.Empty), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Binds the layers, linetypes and text styles the entities of a block just bound by XBIND use, as AutoCAD 2021 binds them
        /// (probed: a block TAG whose line was on the layer WALL and whose text was on DOOR in the style MYSTYLE came as
        /// <c>grid$0$TAG</c> with its entities on <c>grid$0$WALL</c> and <c>grid$0$DOOR</c>, the text in <c>grid$0$MYSTYLE</c>,
        /// the reference's own <c>grid|WALL</c> gone with them, and what the block did not use, <c>grid|Standard</c>, still of
        /// the reference). Each entity is pointed at the reference's record of its name (<c>grid|WALL</c>) where the drawing has
        /// one, and those records are bound as XBIND binds them; what the copy of the block brought under the plain name, where
        /// the drawing had none, is erased again once nothing uses it. Layer 0, ByLayer and ByBlock are not touched.
        /// </summary>
        private static void BindSymbolsUsedBy(
            DxfDatabase database,
            DxfBlockTableRecord block,
            string prefix,
            SymbolNames had,
            DxfDatabase source
        )
        {
            var arrived = new SymbolNames(database);
            List<DxfEntity> entities = block.ToList();

            // What the entities draw by that the reference brought, then those records bound, then the entities pointed at them.
            var layers = new List<string>();
            var linetypes = new List<string>();
            var styles = new List<string>();

            foreach (DxfEntity entity in entities)
            {
                AddOnce(layers, Dependent(database.LayerTable, prefix, entity.Layer));
                AddOnce(linetypes, Dependent(database.LinetypeTable, prefix, entity.Linetype));
                AddOnce(styles, Dependent(database.TextStyleTable, prefix, StyleOf(entity)));
            }

            Dictionary<string, string> layerNames = Bind(database, "LAYER", database.LayerTable, layers);
            Dictionary<string, string> linetypeNames = Bind(database, "LTYPE", database.LinetypeTable, linetypes);
            Dictionary<string, string> styleNames = Bind(database, "STYLE", database.TextStyleTable, styles);

            // A text style comes with no record of the reference in this drawing: made again from the reference's drawing.
            var copied = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfEntity entity in entities)
            {
                string plain = StyleOf(entity);

                if (
                    plain != null
                    && !styleNames.ContainsKey(prefix + plain)
                    && !copied.ContainsKey(plain)
                    && source.TextStyleTable.Has(plain)
                )
                {
                    copied[plain] = CopyStyle(database, source.TextStyleTable[plain], prefix);
                }
            }

            foreach (DxfEntity entity in entities)
            {
                if (layerNames.TryGetValue(prefix + entity.Layer, out string layer))
                {
                    entity.Layer = layer;
                }

                if (linetypeNames.TryGetValue(prefix + entity.Linetype, out string linetype))
                {
                    entity.Linetype = linetype;
                }

                string wanted = StyleOf(entity);

                if (
                    wanted != null
                    && (
                        styleNames.TryGetValue(prefix + wanted, out string style)
                        || copied.TryGetValue(wanted, out style)
                    )
                )
                {
                    if (entity is DxfDBText text)
                    {
                        text.TextStyleName = style;
                    }
                    else if (entity is DxfMText mtext)
                    {
                        mtext.TextStyleName = style;
                    }
                }
            }

            // A dimension draws by the reference's style of its name, bound as XBIND binds it: made again from the reference's drawing
            // as grid$0$MYDIM, its text style the one bound or made for the entities (grid$0$MYSTYLE), the dimension pointed at it.
            var dimensionStyles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (DxfDimension dimension in entities.OfType<DxfDimension>())
            {
                string plain = dimension.DimensionStyleName;

                if (!dimensionStyles.TryGetValue(plain, out string bound))
                {
                    if (!source.DimStyleTable.Has(plain))
                    {
                        continue;
                    }

                    bound = CopyDimensionStyle(
                        database,
                        source,
                        source.DimStyleTable[plain],
                        prefix,
                        styleNames,
                        copied
                    );
                    dimensionStyles[plain] = bound;
                }

                dimension.DimensionStyleName = bound;
            }

            // What the copy brought under the plain name is of no use now; one still in use stays.
            EraseUnused(database.LayerTable, arrived.Layers, had.Layers);
            EraseUnused(database.LinetypeTable, arrived.Linetypes, had.Linetypes);
            EraseUnused(database.DimStyleTable, arrived.DimStyles, had.DimStyles);
            EraseUnused(database.TextStyleTable, arrived.Styles, had.Styles);
        }

        /// <summary>
        /// A dimension style of the reference's drawing made again in this one under the name XBIND gives it,
        /// <c>grid$0$MYDIM</c> (the number raised where taken), with every setting of it: the record is copied from a copy of the
        /// reference's drawing in which it was renamed, then pointed at the text style the entities of the block use or, where the
        /// block has none of that style, at one made again from the reference's drawing as <see cref="CopyStyle"/> makes it; its name.
        /// </summary>
        private static string CopyDimensionStyle(
            DxfDatabase database,
            DxfDatabase source,
            DxfDimStyleTableRecord from,
            string prefix,
            Dictionary<string, string> styleNames,
            Dictionary<string, string> copied
        )
        {
            string name = null;

            for (int i = 0; name == null; i++)
            {
                string candidate =
                    prefix.Replace("|", "$" + i.ToString(CultureInfo.InvariantCulture) + "$") + from.Name;
                name = database.DimStyleTable.Has(candidate) ? null : candidate;
            }

            DxfDatabase renamed = CadDrawingFile.StateOf(source);
            renamed.DimStyleTable[from.Name].Name = name;
            database.File.CopyTableRecords(renamed.File, "DIMSTYLE", new List<string> { name });
            DxfTextStyleTableRecord used = from.Dimtxsty;

            if (used != null && database.DimStyleTable.Has(name))
            {
                string text = used.Name;

                if (!styleNames.TryGetValue(prefix + text, out string style) && !copied.TryGetValue(text, out style))
                {
                    style = CopyStyle(database, used, prefix);
                    copied[text] = style;
                }

                database.DimStyleTable[name].Dimtxsty = database.TextStyleTable[style];
            }

            return name;
        }

        /// <summary>A text style of the reference's drawing made again in this one under the name XBIND gives it, <c>grid$0$MYSTYLE</c> (the number raised where taken); its name.</summary>
        private static string CopyStyle(DxfDatabase database, DxfTextStyleTableRecord from, string prefix)
        {
            string name = null;

            for (int i = 0; name == null; i++)
            {
                string candidate =
                    prefix.Replace("|", "$" + i.ToString(CultureInfo.InvariantCulture) + "$") + from.Name;
                name = database.TextStyleTable.Has(candidate) ? null : candidate;
            }

            var made = new DxfTextStyleTableRecord
            {
                Name = name,
                FileName = from.FileName,
                BigFontFileName = from.BigFontFileName,
                TextSize = from.TextSize,
                XScale = from.XScale,
                ObliquingAngle = from.ObliquingAngle,
                FlagBits = from.FlagBits,
            };
            database.TextStyleTable.Add(made);
            return name;
        }

        /// <summary>The text style an entity draws by, of a text or an MTEXT; null for another entity.</summary>
        private static string StyleOf(DxfEntity entity) =>
            entity is DxfDBText text ? text.TextStyleName
            : entity is DxfMText mtext ? mtext.TextStyleName
            : null;

        /// <summary>
        /// Binds records of a table as XBIND does and says the names they took, by the names they had: <c>grid|WALL</c> becomes
        /// <c>grid$0$WALL</c>, or <c>grid$1$WALL</c> where that is taken, as <see cref="DxfDatabase.BindDependentSymbols"/> numbers them.
        /// </summary>
        private static Dictionary<string, string> Bind(
            DxfDatabase database,
            string kind,
            DxfSymbolTable table,
            List<string> olds
        )
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var given = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string old in olds)
            {
                for (int i = 0; ; i++)
                {
                    string name = old.Replace("|", "$" + i.ToString(CultureInfo.InvariantCulture) + "$");

                    if (!table.Has(name) && given.Add(name))
                    {
                        names[old] = name;
                        break;
                    }
                }
            }

            if (names.Count > 0)
            {
                database.BindDependentSymbols(kind, olds);
            }

            return names
                .Where(p => table.Has(p.Value))
                .ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The name a record of a reference's table has, <c>grid|WALL</c> for WALL, where the table has such a record of a reference; else null.</summary>
        private static string Dependent(DxfSymbolTable table, string prefix, string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            string dependent = prefix + name;
            return table.Has(dependent) && table[dependent].IsDependent ? dependent : null;
        }

        private static void AddOnce(List<string> names, string name)
        {
            if (name != null && !names.Contains(name))
            {
                names.Add(name);
            }
        }

        /// <summary>Erases the records of a table that the copy of a block brought (in the table after it, not before) and nothing uses.</summary>
        private static void EraseUnused(DxfSymbolTable table, HashSet<string> after, HashSet<string> before)
        {
            foreach (string name in after.Where(n => !before.Contains(n)).OrderBy(n => n, StringComparer.Ordinal))
            {
                if (!table.Has(name))
                {
                    continue;
                }

                try
                {
                    table[name].Erase();
                }
                catch (InvalidOperationException)
                {
                    // In use: it stays.
                }
            }
        }

        #endregion

        #region SAVE

        /// <summary>
        /// SAVE: the window's Save Drawing As dialog; with FILEDIA 0 or no window, "Save drawing as &lt;file&gt;:" and, where the
        /// file is there already, "Do you want to replace it? &lt;N&gt;", as AutoCAD 2021 asks them. A name ending in .dwg is saved
        /// as a DWG of the version the drawing was last saved as where that is one the DWG writer writes, else the one of Options'
        /// "Save as" (<see cref="CadDocument.DwgVersionToSave"/>), else of AutoCAD 2018; any other as a DXF of the drawing's own
        /// version. A drawing that has a file keeps it: the file typed is a copy and the drawing is still known by its own name, so
        /// that the next QSAVE writes its own file, as AutoCAD 2021 does (DWGNAME stays); a drawing with no file is known by the
        /// name afterwards, as after SAVEAS. The window's dialog does the same with the file and type chosen in it. Where Options'
        /// "Save as" holds the other container and no version was chosen for a save in this run, the name offered has its
        /// extension: src.dxf is offered src.dwg under a DWG type.
        /// </summary>
        private static IEnumerable<CadPrompt> Save(CadCommandContext c)
        {
            if (c.Session.FileDialogs && c.Session.Request("SAVE"))
            {
                yield break;
            }

            string offered = c.Document.FileName ?? c.Document.Title;
            bool wasDwg = CadDrawingFile.IsDwgName(offered);

            // The name offered is of the container of Options' "Save as", which a name typed with no extension gets too.
            string type = c.Document.SaveTypeOffered(offered);
            bool offeredDwg = type == null ? wasDwg : CadExportJob.DwgVersionOfType(type) != null;

            if (offeredDwg != wasDwg)
            {
                offered = Path.ChangeExtension(offered, offeredDwg ? ".dwg" : ".dxf");
            }

            yield return CadPrompt.ForString(CadTexts.Get("cmd.pgp-batch4b.save-drawing-as"), offered);
            string file = Typed(c, offered).Trim('"');

            if (file.Length == 0)
            {
                yield break;
            }

            bool dxf =
                file.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase)
                || (!offeredDwg && !file.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase));

            if (!file.EndsWith(dxf ? ".dxf" : ".dwg", StringComparison.OrdinalIgnoreCase))
            {
                file += dxf ? ".dxf" : ".dwg";
            }

            file = CadDataSource.Resolve(file, c.Document.DrawingFolder) ?? file;

            string own = c.Document.SaveVersion ?? c.Document.Database.Version;
            string version = dxf
                ? CadExportJob.DxfVersionOfType(type) ?? (wasDwg ? "AC1032" : DxfDefault(own))
                : c.Document.DwgVersionToSave();

            // A DXF is asked its settings first, as AutoCAD 2021's SAVE asks them and SAVEAS does.
            var choice = new SaveChoice { Version = version, File = file };

            if (dxf)
            {
                foreach (CadPrompt prompt in DxfSettings(c, choice))
                {
                    yield return prompt;
                }

                if (choice.Version == null)
                {
                    yield break;
                }

                version = choice.Version;
            }

            var replace = new Ref<bool>();

            foreach (CadPrompt prompt in AskToReplace(c, file, false, true, replace))
            {
                yield return prompt;
            }

            if (!replace.Value)
            {
                yield break;
            }

            // A drawing with a file stays known by it: another name is a copy, as AutoCAD 2021 writes it.
            if (c.Document.HasFile && CadPaths.CompareFiles(c.Document.FileName, file) != CadFileComparison.Same)
            {
                WriteSaveCopy(c, file, version, choice.DxfOptions);
                yield break;
            }

            var job = new CadExportJob(
                CadTexts.Get("cmd.pgp-batch4b.save-drawing-as-2"),
                CadExportJob.DwgSaveTypes.Concat(CadExportJob.DxfSaveTypes).ToList(),
                dxf ? CadExportJob.DxfTypeOfVersion(version) : CadExportJob.DwgTypeOfVersion(version ?? "AC1032"),
                file
            )
            {
                DxfOptions = choice.DxfOptions,
            };

            if (c.Session.Request("SAVEAS", c.Document, job))
            {
                yield break;
            }

            try
            {
                c.Document.SavingInGroup(() =>
                    c.Document.SaveAs(file, version, null, KeepsBackup(c), VariableLookup(c.Session), choice.DxfOptions)
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.common.cannot-save", file, exception.Message));
                yield break;
            }

            WarnOfLowPrecision(c, choice.DxfOptions);
            c.Write(CadTexts.Format("cmd.pgp-batch4b.saved", c.Document.FileName));
            SayLeftOut(c);
        }

        /// <summary>Writes the copy SAVE makes of a drawing that has a file, which stays the drawing's file, or says why not.</summary>
        private static void WriteSaveCopy(
            CadCommandContext c,
            string file,
            string version,
            CadDxfSaveOptions dxfOptions
        )
        {
            if (c.Document.RefuseIfDryRun(out string dryRun))
            {
                c.Write(dryRun);
                return;
            }

            string full = CadLoadSecurity.StripExtendedPrefix(CadSettingsFile.FullPath(file));
            (string LeftOutOfDwg, IReadOnlyList<string> LeftOutOfDxf) left = (string.Empty, Array.Empty<string>());

            try
            {
                c.Document.SavingInGroup(() =>
                    left = c.Document.SaveCopyAsSave(
                        full,
                        version,
                        KeepsBackup(c),
                        VariableLookup(c.Session),
                        dxfOptions
                    )
                );
            }
            catch (Exception exception)
                when (exception is IOException
                    || exception is UnauthorizedAccessException
                    || exception is ArgumentException
                    || exception is NotSupportedException
                )
            {
                c.Write(CadTexts.Format("cmd.common.cannot-save", file, exception.Message));
                return;
            }

            WarnOfLowPrecision(c, dxfOptions);
            c.Write(CadTexts.Format("cmd.pgp-batch4b.saved", full));

            if (left.LeftOutOfDwg.Length > 0)
            {
                c.Write(CadTexts.Format("cmd.pgp-batch4b.left-out-of-the-dwg", left.LeftOutOfDwg));
            }

            foreach (string sentence in left.LeftOutOfDxf)
            {
                c.Write(sentence);
            }
        }

        #endregion
    }
}
