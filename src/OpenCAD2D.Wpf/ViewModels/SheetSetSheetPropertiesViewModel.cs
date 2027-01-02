using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenCAD2D.SheetSets;

namespace OpenCAD2D.Wpf
{
    /// <summary>A drawing and a layout in it, as the Expected layout row of the Sheet Properties asks for them.</summary>
    public sealed class SheetSetLayoutChoice
    {
        /// <summary>Makes a choice.</summary>
        /// <param name="drawingFile">The path of the drawing, a DWG.</param>
        /// <param name="layoutName">The name of the layout in it.</param>
        /// <exception cref="ArgumentNullException">Thrown when either is null.</exception>
        public SheetSetLayoutChoice(string drawingFile, string layoutName)
        {
            DrawingFile = drawingFile ?? throw new ArgumentNullException(nameof(drawingFile));
            LayoutName = layoutName ?? throw new ArgumentNullException(nameof(layoutName));
        }

        /// <summary>Gets the path of the drawing.</summary>
        public string DrawingFile { get; }

        /// <summary>Gets the name of the layout.</summary>
        public string LayoutName { get; }
    }

    /// <summary>
    /// Sheet Properties, as the board A12SheetProperties draws it: the rows of AutoCAD 2021's help page (Title, Number,
    /// Description, Include for publish, Category, Revision number, Revision date, Issue purpose, Expected layout, Found
    /// layout), the sheet's custom property values, and the Rename Options (the same boxes as Rename &amp; Renumber Sheet). A
    /// sheet whose layout is not found reads Not found in red with the reason under the grid, and Expected layout's ... button
    /// re-associates it with a drawing and layout. Changing the title or the number with the Rename Options on renames the
    /// layout, and the drawing file where that box is on, at OK. Not every row is written, only the ones edited.
    /// </summary>
    public sealed class SheetSetSheetPropertiesViewModel : SheetSetGridViewModel
    {
        private readonly string _sheetId;
        private readonly CadFoundLayout _found;
        private readonly List<KeyValuePair<SheetSetGridRow, CadSheetSetPropertyFlags>> _custom =
            new List<KeyValuePair<SheetSetGridRow, CadSheetSetPropertyFlags>>();
        private readonly string _expectedFile;
        private SheetSetLayoutChoice _picked;
        private bool _renameLayout = true;
        private bool _prefixLayout = true;
        private bool _renameFile;
        private bool _prefixFile = true;

        /// <summary>Makes the dialog over a sheet of the set.</summary>
        /// <param name="file">The sheet set's file.</param>
        /// <param name="sheet">The sheet.</param>
        /// <param name="options">What the caller gives the dialog; null for none.</param>
        /// <exception cref="ArgumentNullException">Thrown when the file or the sheet is null.</exception>
        public SheetSetSheetPropertiesViewModel(
            CadSheetSetFile file,
            CadSheetSetSheet sheet,
            SheetSetDialogOptions options = null
        )
            : base(file, options)
        {
            if (sheet == null)
            {
                throw new ArgumentNullException(nameof(sheet));
            }

            _sheetId = sheet.Id;
            sheet = (CadSheetSetSheet)File.SheetSet.Find(_sheetId) ?? sheet;
            Number = sheet.Number;
            SheetTitle = sheet.Title;
            _found = sheet.FindLayout();
            CadDrawingReference reference = sheet.Layout;
            _expectedFile = reference?.File.Locate(File.Folder);
            AddSection(CadTexts.Get("ui.sheet-set-sheet-properties.sheet"));
            AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.title"),
                sheet.Title,
                CadTexts.Get("ui.sheet-set-sheet-properties.the-sheets-title")
            );
            AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.number"),
                sheet.Number,
                CadTexts.Get("ui.sheet-set-sheet-properties.the-sheets-number-free-text")
            );
            AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.description"),
                sheet.Description,
                CadTexts.Get("ui.sheet-set-sheet-properties.free-text-a-field-reads-it")
            );
            AddYesNo(
                CadTexts.Get("ui.sheet-set-sheet-properties.include-for-publish"),
                sheet.IncludeForPublish,
                CadTexts.Get("ui.sheet-set-sheet-properties.no-leaves-the-sheet-out-of")
            );
            AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.category"),
                sheet.Category,
                CadTexts.Get("ui.sheet-set-sheet-properties.free-text-the-view-category-views")
            );
            AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.revision-number"),
                sheet.RevisionNumber,
                CadTexts.Get("ui.sheet-set-sheet-properties.free-text")
            );
            AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.revision-date"),
                sheet.RevisionDate,
                CadTexts.Get("ui.sheet-set-sheet-properties.free-text")
            );
            AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.issue-purpose"),
                sheet.IssuePurpose,
                CadTexts.Get("ui.sheet-set-sheet-properties.free-text")
            );
            AddPath(
                CadTexts.Get("ui.sheet-set-sheet-properties.expected-layout"),
                DrawingText(reference, File.Folder),
                CadTexts.Get("ui.sheet-set-sheet-properties.the-layout-the-sheet-should-be"),
                PickExpected,
                true
            );
            SheetSetGridRow found = AddText(
                CadTexts.Get("ui.sheet-set-sheet-properties.found-layout"),
                _found.IsMissing
                    ? CadTexts.Get("ui.sheet-set-sheet-properties.not-found")
                    : _found.LayoutName + " (" + _found.DrawingFile + ")",
                CadTexts.Get("ui.sheet-set-sheet-properties.the-layout-that-was-found-for"),
                true
            );
            found.IsRed = _found.IsMissing;
            if (_found.IsMissing)
            {
                string where = reference == null ? null : reference.File.Locate(File.Folder) ?? reference.File.FileName;
                Problem =
                    where == null ? CadTexts.Get("ui.sheet-set-sheet-properties.the-sheet-has-no-layout-yet")
                    : _found.DrawingFile == null
                        ? CadTexts.Format("ui.sheet-set-sheet-properties.the-drawing-does-not-exist-pick", where)
                    : CadTexts.Format(
                        "ui.sheet-set-sheet-properties.the-drawing-has-no-layout-pick",
                        where,
                        reference.Name
                    );
            }

            AddSection(CadTexts.Get("ui.sheet-set-sheet-properties.sheet-custom-properties"));
            foreach (CadSheetSetProperty property in sheet.CustomProperties)
            {
                SheetSetGridRow row = AddText(
                    property.Name,
                    property.Value,
                    CadTexts.Format("ui.sheet-set-sheet-properties.this-sheets-value-of-a-custom", property.Name)
                );
                _custom.Add(new KeyValuePair<SheetSetGridRow, CadSheetSetPropertyFlags>(row, property.Flags));
            }
        }

        /// <summary>Gets the dialog's title: "Sheet Properties - A-101 Ground Floor Plan".</summary>
        public override string Title =>
            Titled(
                CadTexts.Format(
                    "ui.sheet-set-sheet-properties.sheet-properties",
                    CadSheetSetDrawings.Joined(Number, SheetTitle)
                )
            );

        /// <inheritdoc />
        public override bool HasDescriptionPane => false;

        /// <summary>Gets the sheet's number as the file has it, for the title.</summary>
        private string Number { get; }

        /// <summary>Gets the sheet's title as the file has it, for the title.</summary>
        private string SheetTitle { get; }

        /// <summary>Gets the red reason a sheet's layout is not found, with how to mend it; null where it is found. It does not stop OK.</summary>
        public string Problem { get; }

        /// <summary>Gets whether the red reason shows.</summary>
        public bool HasProblem => Problem != null;

        /// <summary>Gets or sets what the ... button of Expected layout asks: given the path of the sheet's drawing now (or null), it returns a drawing and a layout or null. The path is the one the sheet's drawing is at, or was expected at. The window sets it to a file dialog and a list of the layouts.</summary>
        public Func<string, SheetSetLayoutChoice> PickLayout { get; set; }

        /// <summary>Gets or sets whether the layout is renamed to match the sheet title when the title or the number is changed.</summary>
        public bool RenameLayout
        {
            get => _renameLayout;
            set
            {
                if (Set(ref _renameLayout, value))
                {
                    Raise(nameof(CanEditPrefixLayout));
                }
            }
        }

        /// <summary>Gets or sets whether the layout's new name starts with the sheet number.</summary>
        public bool PrefixLayoutWithNumber
        {
            get => _prefixLayout;
            set => Set(ref _prefixLayout, value);
        }

        /// <summary>Gets or sets whether the drawing file is renamed to match the sheet title when the title or the number is changed.</summary>
        public bool RenameFile
        {
            get => _renameFile;
            set
            {
                if (Set(ref _renameFile, value))
                {
                    Raise(nameof(CanEditPrefixFile));
                }
            }
        }

        /// <summary>Gets or sets whether the file's new name starts with the sheet number.</summary>
        public bool PrefixFileWithNumber
        {
            get => _prefixFile;
            set => Set(ref _prefixFile, value);
        }

        /// <summary>Gets whether the Rename Options can be changed: not on a locked set.</summary>
        public bool CanEditRenameOptions => !IsReadOnly;

        /// <summary>Gets whether the layout's Prefix with sheet number box is live: its parent box is on.</summary>
        public bool CanEditPrefixLayout => !IsReadOnly && _renameLayout;

        /// <summary>Gets whether the file's Prefix with sheet number box is live: its parent box is on.</summary>
        public bool CanEditPrefixFile => !IsReadOnly && _renameFile;

        /// <inheritdoc />
        protected override string Validate() => null;

        /// <inheritdoc />
        protected override void Save()
        {
            SheetSetGridRow title = Row("Title");
            SheetSetGridRow number = Row("Number");
            bool renamed = title.IsEdited || number.IsEdited;
            bool canRename = renamed && (!_found.IsMissing || _picked != null);
            string layoutName =
                canRename && _renameLayout
                    ? CadSheetSetSheet.DefaultLayoutName(_prefixLayout ? number.Text : string.Empty, title.Text)
                    : null;
            string fileName =
                canRename && _renameFile
                    ? CadSheetSetSheet.DefaultFileName(_prefixFile ? number.Text : string.Empty, title.Text)
                    : null;
            var drawings = new List<string>();
            if (_picked != null)
            {
                drawings.Add(_picked.DrawingFile);
            }
            else if ((layoutName != null || fileName != null) && _found.DrawingFile != null)
            {
                drawings.Add(_found.DrawingFile);
            }

            Commit(
                set =>
                {
                    var sheet = Part<CadSheetSetSheet>(set, _sheetId, "sheet");
                    if (_picked != null)
                    {
                        sheet.Associate(_picked.DrawingFile, _picked.LayoutName);
                    }

                    if (layoutName != null || fileName != null)
                    {
                        sheet.RenameAndRenumber(number.Text, title.Text, layoutName, fileName);
                    }
                    else
                    {
                        if (title.IsEdited)
                        {
                            sheet.Title = title.Text;
                        }

                        if (number.IsEdited)
                        {
                            sheet.Number = number.Text;
                        }
                    }

                    SheetSetGridRow publish = Row(CadTexts.Get("ui.sheet-set-sheet-properties.include-for-publish"));
                    if (publish.IsEdited)
                    {
                        sheet.IncludeForPublish = publish.Text == "Yes";
                    }

                    if (Row("Description").IsEdited)
                    {
                        sheet.Description = Row("Description").Text;
                    }

                    if (Row("Category").IsEdited)
                    {
                        sheet.Category = Row("Category").Text;
                    }

                    if (Row(CadTexts.Get("ui.sheet-set-sheet-properties.revision-number")).IsEdited)
                    {
                        sheet.RevisionNumber = Row(CadTexts.Get("ui.sheet-set-sheet-properties.revision-number")).Text;
                    }

                    if (Row(CadTexts.Get("ui.sheet-set-sheet-properties.revision-date")).IsEdited)
                    {
                        sheet.RevisionDate = Row(CadTexts.Get("ui.sheet-set-sheet-properties.revision-date")).Text;
                    }

                    if (Row(CadTexts.Get("ui.sheet-set-sheet-properties.issue-purpose")).IsEdited)
                    {
                        sheet.IssuePurpose = Row(CadTexts.Get("ui.sheet-set-sheet-properties.issue-purpose")).Text;
                    }

                    foreach (KeyValuePair<SheetSetGridRow, CadSheetSetPropertyFlags> custom in _custom)
                    {
                        if (custom.Key.IsEdited)
                        {
                            sheet.SetCustomProperty(custom.Key.Label, custom.Key.Text, custom.Value);
                        }
                    }
                },
                drawings,
                fileName != null ? _sheetId : null
            );
        }

        private bool PickExpected()
        {
            SheetSetLayoutChoice chosen = PickLayout?.Invoke(_found.DrawingFile ?? _expectedFile);
            if (chosen == null)
            {
                return false;
            }

            _picked = chosen;
            Row(CadTexts.Get("ui.sheet-set-sheet-properties.expected-layout")).Text =
                chosen.LayoutName + " (" + chosen.DrawingFile + ")";
            return true;
        }
    }
}
