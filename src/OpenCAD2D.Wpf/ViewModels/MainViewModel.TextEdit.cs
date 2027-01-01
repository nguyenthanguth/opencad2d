using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The clipboard of the window's drawings, text edited in place (TEXTEDIT's edit box, the MTEXT editor and its Text Editor
    /// tab) and Paste Special.
    /// </summary>
    public sealed partial class MainViewModel
    {
        private ICadClipboard _clipboard = new CadMemoryClipboard();
        private CadTextEditorTab _textEditorTab;
        private CadInPlaceEdit _inPlace;
        private TextEditorViewModel _textEditor;

        /// <summary>Raised when a text starts or stops being edited in place, so that the window shows or hides its editor.</summary>
        public event EventHandler InPlaceEditChanged;

        /// <summary>
        /// Gets or sets the clipboard of every drawing open (<see cref="CadCommandSession.Clipboard"/>): one in memory shared by
        /// them until set; the window sets the Windows clipboard (<see cref="CadWindowsClipboard"/>), so that objects go
        /// between other copies of the app too, and a test leaves the one in memory.
        /// </summary>
        public ICadClipboard Clipboard
        {
            get => _clipboard;
            set
            {
                _clipboard = value ?? new CadMemoryClipboard();

                foreach (KnownFile file in _files.Values.Where(f => f.Session != null))
                {
                    file.Session.Clipboard = _clipboard;
                }
            }
        }

        /// <summary>Gets or sets what shows Paste Special and gives back the paste chosen (PASTECLIP, PASTEBLOCK, PASTEORIG, TEXT), or null where it was cancelled.</summary>
        public Func<PasteSpecialViewModel, string> ShowPasteSpecial { get; set; }

        /// <summary>
        /// Gets or sets what asks, on Esc in the MTEXT editor with changes, Multiline Text - Unsaved Changes: true for Yes, to
        /// keep them, false for No, to drop them, null for Cancel, to go on editing; the question's
        /// <see cref="MTextUnsavedChangesViewModel.AlwaysPerform"/> set where Always perform my current choice was ticked.
        /// </summary>
        public Func<MTextUnsavedChangesViewModel, bool?> AskKeepMTextChanges { get; set; }

        /// <summary>Gets or sets what shows the MTEXT editor's Paragraph dialog, true for OK; null where no window shows it.</summary>
        public Func<ParagraphViewModel, bool> ShowParagraph { get; set; }

        /// <summary>Gets or sets what shows the MTEXT editor's Column Settings dialog, true for OK; null where no window shows it.</summary>
        public Func<ColumnSettingsViewModel, bool> ShowColumnSettings { get; set; }

        /// <summary>Gets or sets what shows the MTEXT editor's Background Mask dialog, true for OK; null where no window shows it.</summary>
        public Func<MTextMaskViewModel, bool> ShowBackgroundMask { get; set; }

        /// <summary>Gets or sets what shows the ruler's Set Mtext Width and Set Mtext Height, true for OK; null where no window shows them.</summary>
        public Func<MTextSizeViewModel, bool> AskMTextSize { get; set; }

        /// <summary>Gets or sets what shows the MTEXT editor's Find and Replace, which stays open beside the editor and closes with it; null where no window shows it.</summary>
        public Action<TextEditorViewModel> ShowMTextFindReplace { get; set; }

        /// <summary>Gets or sets what asks for the .txt or .rtf file of Import Text and gives its path; null for none picked, or where no window asks.</summary>
        public Func<string> AskImportTextFile { get; set; }

        /// <summary>Gets or sets what shows the Symbol menu's character map, which Select and Copy put characters on the clipboard from; null where no window shows it.</summary>
        public Action<CharacterMapViewModel> ShowCharacterMap { get; set; }

        /// <summary>Gets or sets what shows Edit Dictionaries, the custom words added and deleted; null where no window shows it.</summary>
        public Action<SpellDictionariesViewModel> ShowDictionaries { get; set; }

        private CadSpellDictionary _spellDictionary;
        private string _spellDictionaryPath;

        /// <summary>
        /// Gets or sets the custom dictionary file of the spell check, AutoCAD's <c>sample.cus</c> form of words one to a line:
        /// the MTEXT editor's Spell Check panel, SPELL and Check Spelling read it and add to it; null, until set, keeps the
        /// words for the session only. The window sets the file in its settings folder.
        /// </summary>
        public string SpellDictionaryPath
        {
            get => _spellDictionaryPath;
            set
            {
                _spellDictionaryPath = value;
                _spellDictionary = null;

                foreach (KnownFile file in _files.Values.Where(f => f.Session != null))
                {
                    file.Session.SpellDictionaryPath = value;
                }
            }
        }

        /// <summary>Gets the dictionary the MTEXT editor's spell check looks words up in: the built-in English one and the custom file <see cref="SpellDictionaryPath"/>.</summary>
        public CadSpellDictionary SpellDictionary =>
            _spellDictionary ?? (_spellDictionary = new CadSpellDictionary(_spellDictionaryPath));

        /// <summary>Gets the contextual Text Editor tab, shown while an MTEXT is being written or edited.</summary>
        public CadWorkspaceExtension TextEditorTab
        {
            get
            {
                if (_textEditorTab == null)
                {
                    _textEditorTab = new CadTextEditorTab();
                    _builtInTabs.Add(_textEditorTab);
                }

                return _textEditorTab;
            }
        }

        /// <summary>Raised when the words typed in a cell of a table lay its rows out otherwise (<see cref="CadTableLive"/>), so that the window draws the table, the cell selected and the editor where the rows now are.</summary>
        public event EventHandler TableLiveChanged;

        internal void RaiseTableLiveChanged() => TableLiveChanged?.Invoke(this, EventArgs.Empty);

        /// <summary>Gets the text edited in place now, as the prompt of the command running asks it; null for none.</summary>
        public CadInPlaceEdit InPlaceEdit => _inPlace;

        /// <summary>Gets whether a single-line text is edited in its edit box.</summary>
        public bool IsTextEditShown => _inPlace?.Kind == CadInPlaceKind.Text;

        /// <summary>Gets whether an MTEXT is edited in the MTEXT editor.</summary>
        public bool IsMTextEditorShown => _inPlace?.Kind == CadInPlaceKind.MText;

        /// <summary>Gets the MTEXT editor and its Text Editor tab while an MTEXT is edited; null otherwise.</summary>
        public TextEditorViewModel TextEditor => _textEditor;

        /// <summary>Gets the items of the Paste button's arrow, as AutoCAD's: Paste, Paste as Block, Paste to Original Coordinates, Paste Special.</summary>
        /// <returns>The items.</returns>
        public System.Collections.Generic.IReadOnlyList<CadMenuItemViewModel> PasteMenu() =>
            new[]
            {
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.paste"),
                    () => StartCommand("PASTECLIP"),
                    HasDocument,
                    CadTexts.Get("ui.main.tip.pasteclip-ctrl-v")
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.paste-as-block"),
                    () => StartCommand("PASTEBLOCK"),
                    HasDocument,
                    CadTexts.Get("ui.main.tip.pasteblock-ctrl-shift-v")
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.paste-to-original-coordinates"),
                    () => StartCommand("PASTEORIG"),
                    IsPasteToOriginalCoordinatesAllowed(),
                    "PASTEORIG"
                ),
                new CadMenuItemViewModel(
                    CadTexts.Get("ui.main.paste-special"),
                    () => StartCommand("PASTESPEC"),
                    HasDocument,
                    "PASTESPEC"
                ),
            };

        /// <summary>Ends the edit of a single-line text with its words, as Enter or a click outside its box ends it: the same words change nothing.</summary>
        /// <param name="words">The words.</param>
        public void CommitInPlace(string words)
        {
            CadCommandSession session = Session;

            if (session?.Prompt?.InPlace == null)
            {
                return;
            }

            CancelFieldPick();
            if (string.IsNullOrEmpty(words))
            {
                // The words of a table cell taken out empty the cell; Esc (CancelInPlace) leaves it as it was.
                session.Prompt.InPlace.Cleared = session.Prompt.InPlace.IsTableCell;
                session.Enter();
            }
            else
            {
                session.Feed(words);
            }
        }

        /// <summary>Cancels the edit of the text, as Esc in its edit box: the text is as it was, and TEXTEDIT asks for the next.</summary>
        public void CancelInPlace()
        {
            if (Session?.Prompt?.InPlace != null)
            {
                CancelFieldPick();
                Session.Enter();
            }
        }

        /// <summary>Closes the MTEXT editor, keeping its words and frame (Close Text Editor, a click outside) or not.</summary>
        /// <param name="keep">Whether to keep the changes.</param>
        public void CloseTextEditor(bool keep)
        {
            TextEditorViewModel editor = _textEditor;

            if (editor == null)
            {
                return;
            }

            CancelFieldPick();
            if (!keep)
            {
                CancelInPlace();
                return;
            }

            // Letters still being composed are finished first, as a click outside the editor finishes them.
            editor.Editor.CommitComposition();
            editor.WriteBox();
            CommitInPlace(editor.IsModified || editor.Edit.Handle == null ? editor.Editor.Contents : editor.Edit.Value);
        }

        /// <summary>
        /// Closes the MTEXT editor, if one is open, keeping its words, as a click outside it does, for what leaves the editor
        /// behind: a switch to another drawing or layout, a save, a close, the end of the app. The words then stand in the drawing
        /// as a change, which the questions that follow (Save changes?) ask about; none is dropped unasked.
        /// </summary>
        private void KeepOpenTextEditor()
        {
            if (_textEditor != null)
            {
                CloseTextEditor(true);
            }
        }

        /// <summary>
        /// Esc in the MTEXT editor, as AutoCAD 2021's: with nothing changed it just closes; with changes it asks Multiline
        /// Text - Unsaved Changes, Yes saving them and closing, No dropping them and closing, Cancel going on editing. A Yes or
        /// No given with Always perform my current choice is kept in Global settings
        /// (<see cref="GlobalSettings.MTextUnsavedChanges"/>), saved, and given from then on with no question.
        /// </summary>
        public void EscapeTextEditor()
        {
            if (_textEditor == null)
            {
                return;
            }

            bool? keep;

            if (!_textEditor.IsModified)
            {
                keep = false;
            }
            else if (_settings.MTextUnsavedChanges != "Ask")
            {
                keep = _settings.MTextUnsavedChanges == "Yes";
            }
            else if (AskKeepMTextChanges == null)
            {
                // With no one to ask, the changes are kept, as Close Text Editor keeps them.
                keep = true;
            }
            else
            {
                var question = new MTextUnsavedChangesViewModel();
                keep = AskKeepMTextChanges(question);

                if (keep.HasValue && question.AlwaysPerform)
                {
                    ChangeSettings(
                        s => s.MTextUnsavedChanges = keep.Value ? "Yes" : "No",
                        CadTexts.Get("ui.main.always-perform-my-current-choice")
                    );
                }
            }

            if (keep.HasValue)
            {
                CloseTextEditor(keep.Value);
            }
        }

        /// <summary>
        /// A double click on an object: a text, an MTEXT, the words of a multileader or a dimension is edited in place, a
        /// TOLERANCE in the Geometric Tolerance dialog and an attribute definition in the Edit Attribute Definition dialog, as
        /// TEXTEDIT; nothing while a command runs.
        /// </summary>
        /// <param name="handle">The handle of the object.</param>
        /// <returns>Whether an edit started: for a TOLERANCE, whether the dialog was shown; true for an attribute definition.</returns>
        public bool EditTextAt(string handle)
        {
            CadCommandSession session = Session;
            DxfEntity entity = Document?.FindEntity(handle);

            if (
                session == null
                || session.IsRunning
                || RefusedWhileOpening("TEXTEDIT")
                || !(
                    entity is DxfDBText
                    || entity is DxfMText
                    || entity is DxfDimension
                    || entity is DxfTolerance
                    || HasWords(entity)
                )
            )
            {
                return false;
            }

            // The click before the double click selected the object: TEXTEDIT would take it as it starts and be given it again
            // below, which shows the dialog of an attribute definition or a feature control frame twice.
            if (entity is DxfAttributeDefinition || entity is DxfTolerance)
            {
                Document.Selection.Set(new string[0]);
            }

            StartCommand("TEXTEDIT");

            if (!session.IsRunning)
            {
                return false;
            }

            session.FeedSelection(new[] { handle });
            return entity is DxfTolerance || entity is DxfAttributeDefinition || session.Prompt?.InPlace != null;
        }

        /// <summary>Follows the prompt of the command running: the editor shown when it asks for a text in place, hidden when it no longer does.</summary>
        private void SyncInPlace()
        {
            CadInPlaceEdit now = Session?.Prompt?.InPlace;

            if (ReferenceEquals(now, _inPlace))
            {
                return;
            }

            _inPlace = now;
            _textEditor?.RaiseClosed();

            if (now != null && now.Kind == CadInPlaceKind.MText)
            {
                StyleFontOf(now.StyleName, out string font, out bool shx);
                DxfEntity edited = now.Handle != null ? Document?.FindEntity(now.Handle) : null;
                double spacing =
                    edited is DxfMText mtext ? mtext.LineSpacingFactor
                    : HasWords(edited) ? ((DxfMLeader)edited).MText.LineSpacingFactor
                    : 1.0;
                _textEditor = new TextEditorViewModel(this, now, font, shx, spacing);
                ((CadTextEditorTab)TextEditorTab).Show(_textEditor);
                SelectedTab = TextEditorTab;
            }
            else
            {
                _textEditor = null;

                if (_textEditorTab != null && _textEditorTab.IsTabVisible)
                {
                    _textEditorTab.Hide();

                    if (SelectedTab == _textEditorTab || SelectedTab == null)
                    {
                        SelectedTab = null;
                    }
                }
            }

            Raise(nameof(InPlaceEdit));
            Raise(nameof(IsTextEditShown));
            Raise(nameof(IsMTextEditorShown));
            Raise(nameof(TextEditor));
            InPlaceEditChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>
        /// The TrueType font the edit box of a text of a style writes in: the style's family, the full path of its file where
        /// the canvas draws it from a folder of the user's own (<see cref="CadMTextEditBox.FontFamilyOf"/> takes either), or
        /// null for an SHX style, which the box shows in the canvas's own font.
        /// </summary>
        internal string TrueTypeFamilyOf(string styleName)
        {
            StyleFontOf(styleName, out string font, out bool shx);

            if (shx || font == null)
            {
                return null;
            }

            DxfTextStyleTableRecord record = Document.Database.TextStyleTable[
                string.IsNullOrEmpty(styleName) ? "Standard" : styleName
            ];
            string drawn = Document.Fonts.FaceOf(record.FileName, null, record.Font.TypeFace, Document.FontFolder).Name;
            return CadMTextEditBox.IsFileOfAFolder(drawn) ? drawn : font;
        }

        /// <summary>
        /// The colour the canvas draws an object in, 0xRRGGBB; white where it draws none. Of a multileader it is the colour of
        /// its words, not of its leader lines.
        /// </summary>
        internal int DrawnRgbOf(string handle)
        {
            CadDocument document = Document;

            if (document == null || handle == null)
            {
                return 0xFFFFFF;
            }

            if (document.FindEntity(handle) is DxfMLeader mleader)
            {
                DxfColor color = mleader.TextColor;

                if (color.IsByBlock)
                {
                    color = mleader.Color;
                }

                return color.IsByLayer || color.IsByBlock ? LayerRgbOf(handle) : color.ColorValue & 0xFFFFFF;
            }

            DisplayItem2 item = document
                .GetDisplay(document.WorkingSpace)
                .Items.FirstOrDefault(i => string.Equals(i.Handle, handle, StringComparison.OrdinalIgnoreCase));
            return item?.Style.Rgb ?? 0xFFFFFF;
        }

        /// <summary>The colour of the layer of an object, or of the current layer for an object being made, 0xRRGGBB.</summary>
        internal int LayerRgbOf(string handle)
        {
            DxfDatabase database = Document?.Database;
            string layer = Document?.FindEntity(handle)?.Layer ?? CurrentLayer?.Name;

            if (database == null || string.IsNullOrEmpty(layer) || !database.LayerTable.Has(layer))
            {
                return 0xFFFFFF;
            }

            return database.LayerTable[layer].Color.ColorValue & 0xFFFFFF;
        }

        /// <summary>The width factor of a text style's letters; 1 where the style is not found or gives none above nought.</summary>
        internal double StyleWidthOf(string styleName)
        {
            DxfDatabase database = Document?.Database;
            string name = string.IsNullOrEmpty(styleName) ? "Standard" : styleName;

            if (database == null || !database.TextStyleTable.Has(name))
            {
                return 1.0;
            }

            double width = database.TextStyleTable[name].XScale;
            return width > 0.0 && !double.IsInfinity(width) ? width : 1.0;
        }

        /// <summary>The font of a text style: its TrueType family (the style's typeface, or the family of its file), else its SHX file.</summary>
        private void StyleFontOf(string styleName, out string font, out bool shx)
        {
            font = null;
            shx = false;
            DxfDatabase database = Document?.Database;
            string name = string.IsNullOrEmpty(styleName) ? "Standard" : styleName;

            if (database == null || !database.TextStyleTable.Has(name))
            {
                return;
            }

            DxfTextStyleTableRecord record = database.TextStyleTable[name];
            string file = record.FileName ?? string.Empty;
            string typeface = record.Font.TypeFace;

            if (!string.IsNullOrEmpty(typeface))
            {
                font = typeface;
            }
            else if (
                file.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)
                || file.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
            )
            {
                font = CadTrueTypeFonts.FamilyOf(file) ?? System.IO.Path.GetFileNameWithoutExtension(file);
            }
            else if (
                CadTrueTypeFonts.SafeExtension(file).Length == 0
                && Document.FaceOfStyle(name) is CadFontFace face
                && face.Shx == null
                && (Document.Fonts.IsFamilyName(file) || CadMTextEditBox.IsFileOfAFolder(face.Name))
            )
            {
                font = file;
            }
            else if (file.Length > 0)
            {
                font = file.EndsWith(".shx", StringComparison.OrdinalIgnoreCase)
                    ? file.Substring(0, file.Length - 4)
                    : file;
                shx = true;
            }
        }

        /// <summary>PASTESPEC: the Paste Special dialog over the window, its choice the answer of the command.</summary>
        private void OnPasteSpecialRequested(CadUiRequestEventArgs e)
        {
            if (ShowPasteSpecial == null)
            {
                return;
            }

            CadClipboardData data = null;

            try
            {
                data = Session?.Clipboard.GetData();
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException))
            {
                GeometryHelperLog.Warn("MainViewModel: the Clipboard could not be read for Paste Special.", exception);
            }

            e.Answer = ShowPasteSpecial(new PasteSpecialViewModel(data));
            e.Handled = true;
        }
    }

    /// <summary>The contextual Text Editor tab, in green as a contextual tab, shown while the MTEXT editor is open.</summary>
    internal sealed class CadTextEditorTab : CadWorkspaceExtension
    {
        public override string TabHeader => CadTexts.Get("ui.main.text-editor");

        public void Show(TextEditorViewModel editor)
        {
            TabContent = editor;
            IsTabVisible = true;
        }

        public void Hide()
        {
            IsTabVisible = false;
            TabContent = null;
        }
    }
}
