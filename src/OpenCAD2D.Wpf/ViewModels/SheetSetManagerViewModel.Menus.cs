using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D.Wpf
{
    public sealed partial class SheetSetManagerViewModel
    {
        /// <summary>
        /// Makes the menu of the sheet set control: the sets open (the current one ticked), Recent (the last ten sets opened,
        /// newest first, shortened in the middle with the whole path in the tooltip, a file that is gone greyed), New Sheet Set…
        /// (NEWSHEETSET) and Open….
        /// </summary>
        /// <returns>The items, as they are now.</returns>
        public IReadOnlyList<CadMenuItemViewModel> ControlMenu()
        {
            var items = new List<CadMenuItemViewModel>();

            foreach (CadSheetSetFile file in _sets)
            {
                CadSheetSetFile set = file;
                items.Add(Item(set.SheetSet.Name, () => MakeCurrent(set), isChecked: set == _current));
            }

            if (items.Count > 0)
            {
                items.Add(CadMenuItemViewModel.Separator());
            }

            var recent = _main
                .Settings.RecentSheetSets.Select(path =>
                {
                    string full = path;
                    return new CadMenuItemViewModel(
                        ShortPath(full),
                        () => OpenSet(full),
                        isEnabled: CadShareProbe.Shared.Answers(full) && System.IO.File.Exists(full),
                        toolTip: full
                    );
                })
                .ToList();
            items.Add(
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.sheet-set-manager.recent"),
                    recent.Count > 0,
                    recent.Count > 0
                        ? recent
                        : new List<CadMenuItemViewModel>
                        {
                            Item(CadTexts.Get("ui.sheet-set-manager.none"), () => { }, false),
                        }
                )
            );
            items.Add(CadMenuItemViewModel.Separator());
            items.Add(
                Item(CadTexts.Get("ui.sheet-set-manager.new-sheet-set"), () => _main.StartCommand("NEWSHEETSET"))
            );
            items.Add(Item(CadTexts.Get("ui.sheet-set-manager.open"), OpenFromDialog));
            return items;
        }

        /// <summary>Publish to PDF of the toolbar: the selected sheets, or the whole set where the set or nothing is selected (<see cref="MainViewModel.PublishSheetSet"/>).</summary>
        public void PublishToPdf() => Publish(CadPublishTo.Pdf, null, SelectedNodes);

        /// <summary>Publish to Plotter of the toolbar: the selected sheets, or the whole set where the set or nothing is selected, each to the plotter its page setup names.</summary>
        public void PublishToPlotter() => Publish(CadPublishTo.PlotterNamedInPageSetup, null, SelectedNodes);

        /// <summary>
        /// Publishes the sheets under rows of the Sheet List through the main view model, which says what is published and what
        /// is left out on the command line.
        /// </summary>
        /// <param name="to">PDF, or the plotter each sheet's page setup names.</param>
        /// <param name="pageSetupOverride">The page setup of the set's overrides file to publish with; null for each sheet's own.</param>
        /// <param name="nodes">The rows; the set's row, or none, is the whole set.</param>
        private void Publish(CadPublishTo to, string pageSetupOverride, IEnumerable<SheetSetNodeViewModel> nodes)
        {
            if (_current != null)
            {
                WithParts(nodes, parts => _main.PublishSheetSet(_current, parts, to, pageSetupOverride));
            }
        }

        /// <summary>
        /// Runs something on the parts of the set the rows stand for, found again by their IDs in the file as it is now. A row
        /// the file no longer has is said so on the command line and nothing is run: a selection with none left would stand for
        /// the whole set, and the whole set would be published or sent for a sheet that was taken out.
        /// </summary>
        /// <param name="nodes">The rows; none stand for the whole set.</param>
        /// <param name="run">What is done with the parts.</param>
        private void WithParts(IEnumerable<SheetSetNodeViewModel> nodes, Action<IReadOnlyList<CadSheetComponent>> run)
        {
            CadSheetSet set = _current.SheetSet;
            var parts = new List<CadSheetComponent>();

            foreach (SheetSetNodeViewModel node in nodes)
            {
                CadSheetComponent part = set.Find(node.Id);

                if (part == null)
                {
                    _main.Say(CadTexts.Line("ui.sheet-set-manager.the-part-is-no-longer-in", node.Text));
                    return;
                }

                parts.Add(part);
            }

            run(parts);
        }

        /// <summary>Publish in Reverse Order: the set's order of publishing, saved in its file.</summary>
        private void ToggleReverseOrder() =>
            Change(set => set.PublishOptions.ReverseOrder = !set.PublishOptions.ReverseOrder);

        /// <summary>
        /// Makes the list a drop-down of the toolbar opens: the page setups of the set's overrides file for Publish Using Page Setup
        /// Override, or the items of the set menu's Publish for Publish.
        /// </summary>
        /// <param name="pageSetupOverride">Whether it is the page setup override list.</param>
        /// <returns>The items; empty where no set is open.</returns>
        public IReadOnlyList<CadMenuItemViewModel> ToolbarMenu(bool pageSetupOverride)
        {
            if (_current == null)
            {
                return Array.Empty<CadMenuItemViewModel>();
            }

            CadMenuItemViewModel publish = SetMenu(_root, !IsLocked, false).Single(i => i.Header == "Publish");
            return pageSetupOverride
                ? publish.Items.Single(i => i.Header == "Publish Using Page Setup Override").Items
                : publish.Items;
        }

        /// <summary>Open… of the control: the file dialog the window gave, else OPENSHEETSET.</summary>
        private void OpenFromDialog()
        {
            if (AskOpenFile == null)
            {
                _main.StartCommand("OPENSHEETSET");
                return;
            }

            string path = AskOpenFile();

            if (path != null)
            {
                OpenSet(path);
            }
        }

        /// <summary>
        /// Makes the right-click menu of a row, with the items of AutoCAD 2021's Sheet List menus (minus the left-out ones) and
        /// which of them are on: changes are off in a locked set, Remove Subset where the subset holds something, Open where
        /// a sheet is missing, Insert Sheet List Table… unless the layout current in the app is a sheet of the set, and Manage
        /// Page Setups… and Plot Stamp Settings… while no drawing is open. A row inside the selection acts on every row selected
        /// of its kind; a row outside it acts alone.
        /// </summary>
        /// <param name="node">The row the menu is opened on.</param>
        /// <returns>The items; empty for a null row or where no set is open.</returns>
        public IReadOnlyList<CadMenuItemViewModel> MenuFor(SheetSetNodeViewModel node)
        {
            if (node == null || _current == null)
            {
                return Array.Empty<CadMenuItemViewModel>();
            }

            List<SheetSetNodeViewModel> chosen = SelectedNodes.Where(n => n.Kind == node.Kind).ToList();

            if (!chosen.Contains(node))
            {
                chosen = new List<SheetSetNodeViewModel> { node };
            }

            bool change = !IsLocked;
            bool table = change && CurrentLayoutIsASheet();

            switch (node.Kind)
            {
                case SheetSetNodeKind.SheetSet:
                    return SetMenu(node, change, table);
                case SheetSetNodeKind.Subset:
                    return SubsetMenu(node, change);
                default:
                    return SheetMenu(node, chosen, change, table);
            }
        }

        private IReadOnlyList<CadMenuItemViewModel> SetMenu(SheetSetNodeViewModel node, bool change, bool table)
        {
            bool overrides = _current.SheetSet.PageSetupOverrideNames().Count > 0;
            bool hasDocument = _main.HasDocument;
            return new List<CadMenuItemViewModel>
            {
                Item(CadTexts.Get("ui.sheet-set-manager.close-sheet-set"), CloseSet),
                CadMenuItemViewModel.Separator(),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.new-sheet"),
                    () => Ask(SheetSetDialog.NewSheet, node, CadTexts.Get("ui.sheet-set-manager.new-sheet-2")),
                    change
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.new-subset"),
                    () => Ask(SheetSetDialog.NewSubset, node, CadTexts.Get("ui.sheet-set-manager.new-subset-2")),
                    change
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.import-layout-as-sheet"),
                    () =>
                        Ask(
                            SheetSetDialog.ImportLayouts,
                            node,
                            CadTexts.Get("ui.sheet-set-manager.import-layouts-as-sheets")
                        ),
                    change
                ),
                CadMenuItemViewModel.Separator(),
                Item(CadTexts.Get("ui.sheet-set-manager.resave-all-sheets"), () => ResaveAllSheets(), change),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.sheet-set-manager.publish"),
                    true,
                    new List<CadMenuItemViewModel>
                    {
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-to-pdf"), () =>
                            Publish(CadPublishTo.Pdf, null, new[] { node })
                        ),
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-to-plotter"), () =>
                            Publish(CadPublishTo.PlotterNamedInPageSetup, null, new[] { node })
                        ),
                        OverrideItem(overrides, new[] { node }),
                        CadMenuItemViewModel.Separator(),
                        Item(
                            CadTexts.Get("ui.sheet-set-manager.publish-in-reverse-order"),
                            ToggleReverseOrder,
                            change,
                            isChecked: _current.SheetSet.PublishOptions.ReverseOrder
                        ),
                        CadMenuItemViewModel.Separator(),
                        Item(
                            CadTexts.Get("ui.sheet-set-manager.sheet-set-pdf-publish-options"),
                            () => _main.EditSheetSetPublishOptions(_current),
                            change
                        ),
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-dialog-box"), () =>
                            WithParts(new[] { node }, parts => _main.PublishSheetSetDialog(_current, parts))
                        ),
                    }
                ),
                Item("eTransmit…", () => WithParts(new[] { node }, parts => _main.TransmitSheetSet(_current, parts))),
                CadMenuItemViewModel.Separator(),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.insert-sheet-list-table"),
                    () => _main.InsertSheetListTable(_current),
                    table
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.manage-page-setups"),
                    () => _main.StartCommand("PAGESETUP"),
                    hasDocument
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.plot-stamp-settings"),
                    () => _main.StartCommand("PLOTSTAMP"),
                    hasDocument
                ),
                CadMenuItemViewModel.Separator(),
                Item(CadTexts.Get("ui.sheet-set-manager.properties"), () =>
                    Ask(SheetSetDialog.Properties, node, CadTexts.Get("ui.sheet-set-manager.sheet-set-properties"))
                ),
            };
        }

        private IReadOnlyList<CadMenuItemViewModel> SubsetMenu(SheetSetNodeViewModel node, bool change)
        {
            bool overrides = _current.SheetSet.PageSetupOverrideNames().Count > 0;
            return new List<CadMenuItemViewModel>
            {
                Item(
                    CadTexts.Get("ui.sheet-set-manager.new-sheet"),
                    () => Ask(SheetSetDialog.NewSheet, node, CadTexts.Get("ui.sheet-set-manager.new-sheet-2")),
                    change
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.new-subset"),
                    () => Ask(SheetSetDialog.NewSubset, node, CadTexts.Get("ui.sheet-set-manager.new-subset-2")),
                    change
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.import-layout-as-sheet"),
                    () =>
                        Ask(
                            SheetSetDialog.ImportLayouts,
                            node,
                            CadTexts.Get("ui.sheet-set-manager.import-layouts-as-sheets")
                        ),
                    change
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.remove-subset"),
                    () => Remove(new[] { node }),
                    change && node.Children.Count == 0
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.rename-subset"),
                    () =>
                        Ask(SheetSetDialog.RenameSubset, node, CadTexts.Get("ui.sheet-set-manager.subset-properties")),
                    change
                ),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.sheet-set-manager.publish"),
                    true,
                    new List<CadMenuItemViewModel>
                    {
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-to-pdf"), () =>
                            Publish(CadPublishTo.Pdf, null, new[] { node })
                        ),
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-to-plotter"), () =>
                            Publish(CadPublishTo.PlotterNamedInPageSetup, null, new[] { node })
                        ),
                        OverrideItem(overrides, new[] { node }),
                        CadMenuItemViewModel.Separator(),
                        Item(
                            CadTexts.Get("ui.sheet-set-manager.publish-sheets-in-subset"),
                            () =>
                                Change(set =>
                                {
                                    CadSheetSubset subset = Live<CadSheetSubset>(set, node);
                                    subset.PublishSheets = !subset.PublishSheets;
                                }),
                            change,
                            isChecked: (_current.SheetSet.Find(node.Id) as CadSheetSubset)?.PublishSheets ?? true
                        ),
                        Item(
                            CadTexts.Get("ui.sheet-set-manager.publish-in-reverse-order"),
                            ToggleReverseOrder,
                            change,
                            isChecked: _current.SheetSet.PublishOptions.ReverseOrder
                        ),
                        CadMenuItemViewModel.Separator(),
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-dialog-box"), () =>
                            WithParts(new[] { node }, parts => _main.PublishSheetSetDialog(_current, parts))
                        ),
                    }
                ),
                Item("eTransmit…", () => WithParts(new[] { node }, parts => _main.TransmitSheetSet(_current, parts))),
                CadMenuItemViewModel.Separator(),
                Item(CadTexts.Get("ui.sheet-set-manager.properties"), () =>
                    Ask(SheetSetDialog.Properties, node, CadTexts.Get("ui.sheet-set-manager.subset-properties"))
                ),
            };
        }

        private IReadOnlyList<CadMenuItemViewModel> SheetMenu(
            SheetSetNodeViewModel node,
            List<SheetSetNodeViewModel> chosen,
            bool change,
            bool table
        )
        {
            bool overrides = _current.SheetSet.PageSetupOverrideNames().Count > 0;
            bool openable = chosen.All(s => !s.IsMissing);
            bool included = !chosen[0].IsExcluded;
            return new List<CadMenuItemViewModel>
            {
                Item(
                    CadTexts.Get("ui.sheet-set-manager.open-2"),
                    () => OpenSheets(chosen, false),
                    openable,
                    isDefault: true
                ),
                Item(CadTexts.Get("ui.sheet-set-manager.open-read-only"), () => OpenSheets(chosen, true), openable),
                CadMenuItemViewModel.Separator(),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.new-sheet"),
                    () => Ask(SheetSetDialog.NewSheet, node, CadTexts.Get("ui.sheet-set-manager.new-sheet-2")),
                    change
                ),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.rename-renumber"),
                    () =>
                        Ask(
                            SheetSetDialog.RenameAndRenumber,
                            chosen[0],
                            CadTexts.Get("ui.sheet-set-manager.rename-renumber-sheet")
                        ),
                    change
                ),
                Item(CadTexts.Get("ui.sheet-set-manager.remove-sheet"), () => Remove(chosen), change),
                CadMenuItemViewModel.Separator(),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.sheet-set-manager.publish"),
                    true,
                    new List<CadMenuItemViewModel>
                    {
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-to-pdf"), () =>
                            Publish(CadPublishTo.Pdf, null, chosen)
                        ),
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-to-plotter"), () =>
                            Publish(CadPublishTo.PlotterNamedInPageSetup, null, chosen)
                        ),
                        OverrideItem(overrides, chosen),
                        CadMenuItemViewModel.Separator(),
                        Item(
                            CadTexts.Get("ui.sheet-set-manager.include-for-publish"),
                            () => IncludeForPublish(chosen, !included),
                            change,
                            isChecked: included
                        ),
                        CadMenuItemViewModel.Separator(),
                        Item(CadTexts.Get("ui.sheet-set-manager.publish-dialog-box"), () =>
                            WithParts(chosen, parts => _main.PublishSheetSetDialog(_current, parts))
                        ),
                    }
                ),
                Item("eTransmit…", () => WithParts(chosen, parts => _main.TransmitSheetSet(_current, parts))),
                CadMenuItemViewModel.Separator(),
                Item(
                    CadTexts.Get("ui.sheet-set-manager.insert-sheet-list-table"),
                    () => _main.InsertSheetListTable(_current),
                    table
                ),
                CadMenuItemViewModel.Separator(),
                Item(CadTexts.Get("ui.sheet-set-manager.properties"), () =>
                    Ask(SheetSetDialog.Properties, chosen[0], CadTexts.Get("ui.sheet-set-manager.sheet-properties"))
                ),
            };
        }

        /// <summary>Publish Using Page Setup Override: the page setups of the set's overrides file, greyed where the set names none.</summary>
        private CadMenuItemViewModel OverrideItem(bool overrides, IReadOnlyList<SheetSetNodeViewModel> nodes)
        {
            var header = CadTexts.Get("ui.sheet-set-manager.publish-using-page-setup-override");

            if (!overrides)
            {
                return new CadMenuItemViewModel(
                    header,
                    false,
                    new List<CadMenuItemViewModel> { Item(CadTexts.Get("ui.sheet-set-manager.none"), () => { }, false) }
                );
            }

            return new CadMenuItemViewModel(
                header,
                true,
                _current
                    .SheetSet.PageSetupOverrideNames()
                    .Select(name => Item(name, () => Publish(CadPublishTo.Pdf, name, nodes)))
                    .ToList()
            );
        }

        private static CadMenuItemViewModel Item(
            string header,
            Action run,
            bool isEnabled = true,
            bool? isChecked = null,
            bool isDefault = false
        ) => new CadMenuItemViewModel(header, run, isEnabled, isChecked: isChecked) { IsDefault = isDefault };

        /// <summary>Whether the layout current in the app is a sheet of the current set: Insert Sheet List Table is not offered on Model or on a layout that is not one.</summary>
        private bool CurrentLayoutIsASheet()
        {
            CadDocument document = _main.Document;
            CadSpace space = document?.CurrentSpace;

            if (space == null || space.IsModel || document.FileName == null)
            {
                return false;
            }

            return AllSheets()
                .Any(s =>
                    !s.IsMissing
                    && SamePath(s.Found.DrawingFile, document.FileName)
                    && string.Equals(s.Found.LayoutName, space.Name, StringComparison.Ordinal)
                );
        }

        /// <summary>Opens Import Layouts as Sheets for the current sheet set's root; returns false when no writable set is open.</summary>
        internal bool RequestImportLayouts()
        {
            if (_current == null || _root == null || IsLocked)
            {
                return false;
            }

            Ask(SheetSetDialog.ImportLayouts, _root, CadTexts.Get("ui.sheet-set-manager.import-layouts-as-sheets"));
            return true;
        }

        /// <summary>Asks the window for a dialog of the next package; says on the command line that there is none where no handler shows it.</summary>
        private void Ask(SheetSetDialog dialog, SheetSetNodeViewModel node, string name)
        {
            var args = new SheetSetDialogEventArgs(dialog, node);
            DialogRequested?.Invoke(this, args);

            if (!args.Handled)
            {
                _main.Say(CadTexts.Format("ui.sheet-set-manager.the-dialog-is-shown-by-the", name));
            }
        }
    }
}
