using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// A question with two answers, in the look of the Messages board: an amber triangle, a title, a line, a detail in monospace
    /// and two buttons. Asked before a plugin outside the trusted folders is loaded, the detail being the file's full path.
    /// </summary>
    public partial class CadQuestionWindow : Window
    {
        /// <summary>Makes the question.</summary>
        /// <param name="title">The title, as "Load a plugin from an untrusted folder?".</param>
        /// <param name="text">The line under it.</param>
        /// <param name="detail">The detail in monospace, as the full path.</param>
        /// <param name="yes">The label of the button that answers yes, as "Load".</param>
        /// <param name="no">The label of the button that answers no, as "Don't load".</param>
        public CadQuestionWindow(string title, string text, string detail, string yes, string no)
        {
            InitializeComponent();
            HeadingText.Text = CadUiLanguage.Show(title) ?? string.Empty;
            BodyText.Text = CadUiLanguage.Show(text) ?? string.Empty;
            DetailText.Text = CadUiLanguage.Show(detail) ?? string.Empty;
            YesButton.Content = yes ?? CadTexts.Get("ui.question.yes");
            NoButton.Content = no ?? CadTexts.Get("ui.question.no");
            YesButton.Content = CadUiLanguage.Show((string)YesButton.Content);
            NoButton.Content = CadUiLanguage.Show((string)NoButton.Content);
        }

        /// <summary>Gets the question's content, so that a screenshot can draw it with no window shown.</summary>
        public FrameworkElement Body => Root;

        /// <summary>Gets the answer given: Save for the yes button, Don't save for no, Cancel for the third or for the window closed.</summary>
        public CadSaveChoice Answer { get; private set; } = CadSaveChoice.Cancel;

        /// <summary>
        /// Asks whether to save the changes of documents before they close, as the Messages board of the design draws it: the
        /// save glyph in blue, "Save changes to plan.dxf?", then Don't save, Cancel and Save.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="documents">The documents with changes not saved.</param>
        /// <returns>The answer.</returns>
        public static CadSaveChoice AskSave(Window owner, IReadOnlyList<CadDocument> documents)
        {
            var question = ForSave(documents);

            if (owner != null && owner.IsVisible)
            {
                question.Owner = owner;
            }
            else
            {
                question.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            question.ShowDialog();
            return question.Answer;
        }

        /// <summary>
        /// Asks whether to open read-only a drawing another has open, or whose file is read-only, in AutoCAD's words.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="line">The line under the question, as "D:\plan.dwg is currently in use or is read-only.".</param>
        /// <returns>True where it is to be opened read-only.</returns>
        public static bool AskOpenReadOnly(Window owner, string line)
        {
            CadQuestionWindow question = ForOpenReadOnly(line);
            Shown(owner, question);
            return question.Answer == CadSaveChoice.Save;
        }

        /// <summary>Makes the question <see cref="AskOpenReadOnly"/> shows, not shown: No, then Yes, which Enter answers.</summary>
        /// <param name="line">The line under the question.</param>
        /// <returns>The question.</returns>
        public static CadQuestionWindow ForOpenReadOnly(string line)
        {
            var question = new CadQuestionWindow(
                CadTexts.Get("ui.question.would-you-like-to-open-the"),
                line,
                string.Empty,
                CadTexts.Get("ui.question.yes"),
                CadTexts.Get("ui.question.no")
            );
            question.DetailScroll.Visibility = Visibility.Collapsed;
            question.Buttons.Children.Remove(question.YesButton);
            question.Buttons.Children.Insert(1, question.YesButton);
            question.NoButton.Margin = new Thickness(0);
            question.YesButton.Margin = new Thickness(8, 0, 0, 0);
            question.YesButton.IsDefault = true;
            return question;
        }

        /// <summary>Asks whether to recover a damaged drawing before it is opened.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="line">The line under the question, as "plan.dwg is damaged and cannot be opened as it is. Recover it?".</param>
        /// <returns>True where it is to be recovered.</returns>
        public static bool AskRecover(Window owner, string line)
        {
            CadQuestionWindow question = ForRecover(line);
            Shown(owner, question);
            return question.Answer == CadSaveChoice.Save;
        }

        /// <summary>Makes the question <see cref="AskRecover"/> shows, not shown: No, then Yes, which Enter answers.</summary>
        /// <param name="line">The line under the question.</param>
        /// <returns>The question.</returns>
        public static CadQuestionWindow ForRecover(string line)
        {
            CadQuestionWindow question = ForOpenReadOnly(line);
            question.HeadingText.Text = CadUiLanguage.Show(CadTexts.Get("ui.question.recover-the-damaged-drawing"));
            return question;
        }

        /// <summary>ETRANSMIT's question before a drawing with changes, or never saved, is packaged, in AutoCAD's words.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="document">The drawing.</param>
        /// <returns>True where it is to be saved.</returns>
        public static bool AskEtransmitSave(Window owner, CadDocument document)
        {
            CadQuestionWindow question = ForEtransmitSave(document);

            if (owner != null && owner.IsVisible)
            {
                question.Owner = owner;
            }
            else
            {
                question.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return question.ShowDialog() == true;
        }

        /// <summary>Makes the question <see cref="AskEtransmitSave"/> shows, not shown.</summary>
        /// <param name="document">The drawing.</param>
        /// <returns>The question.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public static CadQuestionWindow ForEtransmitSave(CadDocument document)
        {
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            return new CadQuestionWindow(
                CadTexts.Get("ui.question.etransmit-save-changes"),
                document.HasFile
                    ? CadTexts.Get("ui.question.you-must-save-changes-before-continuing")
                    : CadTexts.Get("ui.question.you-must-save-as-a-dwg"),
                document.HasFile ? document.FileName : document.Title,
                CadTexts.Get("ui.question.yes"),
                CadTexts.Get("ui.question.no")
            );
        }

        /// <summary>Asks once whether ETRANSMIT may overwrite the files named.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="files">The paths of the files that are there.</param>
        /// <returns>True where they are to be replaced.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the files are null.</exception>
        public static bool AskEtransmitOverwrite(Window owner, IReadOnlyList<string> files)
        {
            if (files == null)
            {
                throw new ArgumentNullException(nameof(files));
            }

            const int Named = 12;
            string names = string.Join("\n", files.Take(Named));

            if (files.Count > Named)
            {
                string more = (files.Count - Named).ToString(CultureInfo.InvariantCulture);
                names = CadTexts.Join(names, "\n", CadTexts.Format("ui.question.and-more", more));
            }

            return AskEtransmit(
                owner,
                CadTexts.Get("ui.question.etransmit-overwrite"),
                CadTexts.Get("ui.question.overwrite-these-files"),
                names
            );
        }

        /// <summary>Asks whether to delete a transmittal setup, in AutoCAD's words.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="name">The setup.</param>
        /// <returns>True where it is to be deleted.</returns>
        public static bool AskEtransmitDelete(Window owner, string name) =>
            AskEtransmit(
                owner,
                "eTransmit",
                CadTexts.Format("ui.question.delete-transmittal-setup", name),
                string.Empty
            );

        private static bool AskEtransmit(Window owner, string title, string text, string detail)
        {
            var question = new CadQuestionWindow(
                title,
                text,
                detail,
                CadTexts.Get("ui.question.yes"),
                CadTexts.Get("ui.question.no")
            );

            if (owner != null && owner.IsVisible)
            {
                question.Owner = owner;
            }
            else
            {
                question.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return question.ShowDialog() == true;
        }

        /// <summary>Makes the question <see cref="AskSave"/> shows, not shown.</summary>
        /// <param name="documents">The documents with changes not saved.</param>
        /// <returns>The question.</returns>
        public static CadQuestionWindow ForSave(IReadOnlyList<CadDocument> documents)
        {
            int count = documents?.Count ?? 0;
            string title =
                count == 1
                    ? CadTexts.Format("ui.question.title.save-changes-to", documents[0].Title)
                    : CadTexts.Format(
                        "ui.question.title.save-changes-to-drawings",
                        count.ToString(CultureInfo.InvariantCulture)
                    );
            string text =
                count == 1
                    ? CadTexts.Get("ui.question.the-drawing-has-changes-not-saved")
                    : CadTexts.Get("ui.question.these-drawings-have-changes-not-saved");
            string detail =
                count == 1
                    ? documents[0].FileName ?? documents[0].Title
                    : string.Join("\n", documents.Select(d => d.Title));
            var question = new CadQuestionWindow(
                title,
                text,
                detail,
                CadTexts.Get("ui.question.save"),
                CadTexts.Get("ui.question.dont-save")
            );
            question.ThirdButton.Content = CadUiLanguage.Show(CadTexts.Get("ui.question.cancel"));
            question.ThirdButton.Visibility = Visibility.Visible;
            question.NoButton.IsCancel = false;
            question.ThirdButton.IsCancel = true;

            // Enter answers Save, as AutoCAD's "Save changes" question does.
            question.YesButton.IsDefault = true;
            question.Glyph.Data = System.Windows.Media.Geometry.Parse("M5 3h11l3 3v15H5zM8 3v5h7V3M8 21v-7h8v7");
            question.Glyph.Stroke = (Brush)question.FindResource("GhAccent");
            return question;
        }

        /// <summary>
        /// Asks what to do when the user closes the app or a drawing while a sheet set publish is running: wait for the publish
        /// to finish, cancel it, or keep open.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="publish">Details of the active publish.</param>
        /// <returns>The chosen action.</returns>
        public static CadPublishExitChoice AskPublishInProgress(Window owner, CadPublishInProgress publish)
        {
            CadQuestionWindow question = ForPublishInProgress(publish);
            Shown(owner, question);
            return question.Chosen == 0 ? CadPublishExitChoice.WaitForPublish
                : question.Chosen == 1 ? CadPublishExitChoice.CancelPublish
                : CadPublishExitChoice.KeepOpen;
        }

        /// <summary>Makes the question <see cref="AskPublishInProgress"/> shows, not shown.</summary>
        /// <param name="publish">Details of the active publish.</param>
        /// <returns>The question.</returns>
        public static CadQuestionWindow ForPublishInProgress(CadPublishInProgress publish)
        {
            bool closingApp = publish == null || publish.ClosingApp;
            string drawing = string.IsNullOrEmpty(publish?.DrawingTitle)
                ? CadTexts.Get("ui.question.this-drawing")
                : publish.DrawingTitle;
            string title = closingApp
                ? CadTexts.Get("ui.question.title.publish-job-in-progress")
                : CadTexts.Format("ui.question.title.close-while-publishing", drawing);
            string text = closingApp
                ? CadTexts.Get("ui.question.a-publish-job-is-still-writing")
                : CadTexts.Format("ui.question.a-publish-job-is-still-reading", drawing);
            string detail = publish == null ? string.Empty : publish.Target;
            CadQuestionWindow question = ForChoice(
                title,
                text,
                detail,
                CadTexts.Get("ui.question.wait"),
                CadTexts.Get("ui.question.cancel-publish"),
                CadTexts.Get("ui.question.keep-open")
            );

            if (question.Buttons.Children.Count > 0 && question.Buttons.Children[0] is Button wait)
            {
                wait.IsDefault = true;
            }

            return question;
        }

        private void OnThird(object sender, RoutedEventArgs e)
        {
            Answer = CadSaveChoice.Cancel;
            DialogResult = false;
        }

        /// <summary>
        /// Asks whether to load a plugin outside the trusted folders, naming its full path; what the manager's
        /// <c>ConfirmUntrusted</c> calls.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="path">The file's full path.</param>
        /// <returns>Whether to load it.</returns>
        public static bool ConfirmUntrustedPlugin(Window owner, string path)
        {
            var question = new CadQuestionWindow(
                CadTexts.Get("ui.question.load-a-plugin-from-a-folder"),
                CadTexts.Get("ui.question.loading-a-plugin-runs-its-code"),
                path,
                CadTexts.Get("ui.question.load"),
                CadTexts.Get("ui.question.dont-load")
            );

            if (owner != null && owner.IsVisible)
            {
                question.Owner = owner;
            }
            else
            {
                question.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return question.ShowDialog() == true;
        }

        /// <summary>
        /// Asks whether to add a folder the app can write in to the trusted folders, as AutoCAD 2021's Options does: "Trusted
        /// File Search Path - Security Concern", "The location specified is not read-only.  What do you want to do?" and
        /// "Specifying a writable folder can leave your computer vulnerable to malicious code.", the folder named under them,
        /// then Cancel and Continue.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="folder">The folder's full path.</param>
        /// <returns>Whether to add it: true for Continue, false for Cancel and for the window closed.</returns>
        public static bool ConfirmWritableTrustedFolder(Window owner, string folder) =>
            Shown(owner, ForWritableTrustedFolder(folder)) == true;

        /// <summary>Makes the question <see cref="ConfirmWritableTrustedFolder"/> shows, not shown.</summary>
        /// <param name="folder">The folder's full path.</param>
        /// <returns>The question.</returns>
        internal static CadQuestionWindow ForWritableTrustedFolder(string folder) =>
            new CadQuestionWindow(
                CadQuestionTexts.WritableFolderTitle,
                CadQuestionTexts.WritableFolderQuestion,
                folder,
                CadQuestionTexts.Continue,
                CadQuestionTexts.Cancel
            );

        /// <summary>
        /// Asks whether a block INSERT brings from another drawing, or the Block dialog is given, redefines the drawing's own of
        /// its name, in the words of AutoCAD 2021's task dialog "Block - Redefine Block": "GB" is already defined as a block in
        /// this drawing, would you like to redefine this block reference?, then Redefine block and Don't redefine "GB".
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="name">The name of the block.</param>
        /// <returns>Whether to redefine it.</returns>
        public static bool AskRedefineBlock(Window owner, string name) => Shown(owner, ForRedefineBlock(name)) == true;

        // The question AskRedefineBlock shows, not shown.
        internal static CadQuestionWindow ForRedefineBlock(string name) =>
            new CadQuestionWindow(
                CadQuestionTexts.RedefineBlockTitle,
                CadQuestionTexts.RedefineBlockQuestion(name),
                CadTexts.Join(
                    CadTexts.Join(CadQuestionTexts.RedefineBlock, ": ", CadQuestionTexts.RedefineBlockDetail),
                    "\n",
                    CadTexts.Join(CadQuestionTexts.KeepBlock(name), ": ", CadQuestionTexts.KeepBlockDetail)
                ),
                CadQuestionTexts.RedefineBlock,
                CadQuestionTexts.KeepBlock(name)
            );

        /// <summary>
        /// Asks whether New View replaces the view of a name used, in the words of the task dialog AutoCAD 2021 gives a manager
        /// over a name used: "View - Already Exists", "Stair core already exists.  Do you want to replace it?", Replace and Cancel.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="name">The name of the view.</param>
        /// <returns>Whether to replace it.</returns>
        public static bool AskRedefineView(Window owner, string name) =>
            Shown(
                owner,
                new CadQuestionWindow(
                    CadQuestionTexts.ViewExistsTitle,
                    CadQuestionTexts.ViewExists(name),
                    string.Empty,
                    CadQuestionTexts.ReplaceView,
                    CadQuestionTexts.Cancel
                )
            ) == true;

        /// <summary>
        /// Asks whether to purge one object, as AutoCAD 2021's "Purge - Confirm Purge" asks with Confirm each item to be
        /// purged: "You are about to purge layer TMP. What do you want to do?", then Purge this item, Skip this item and Cancel.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="question">The question, "You are about to purge layer TMP. What do you want to do?".</param>
        /// <returns>True to purge it, false to keep it, null to stop the purge.</returns>
        public static bool? ConfirmPurgeItem(Window owner, string question)
        {
            CadQuestionWindow dialog = ForPurgeItem(question);
            Shown(owner, dialog);
            return dialog.Answer == CadSaveChoice.Save ? true
                : dialog.Answer == CadSaveChoice.DontSave ? (bool?)false
                : null;
        }

        // The question ConfirmPurgeItem shows, not shown.
        internal static CadQuestionWindow ForPurgeItem(string question)
        {
            var dialog = new CadQuestionWindow(
                CadQuestionTexts.PurgeTitle,
                question,
                string.Empty,
                CadQuestionTexts.PurgeThisItem,
                CadQuestionTexts.SkipThisItem
            );
            dialog.ThirdButton.Content = CadUiLanguage.Show(CadQuestionTexts.Cancel);
            dialog.ThirdButton.Visibility = Visibility.Visible;
            dialog.NoButton.IsCancel = false;
            dialog.ThirdButton.IsCancel = true;
            return dialog;
        }

        /// <summary>
        /// Asks Reset's question of Edit Drawing Scales in the words of AutoCAD 2021's task dialog: "Scale List - Reset",
        /// "Resetting will restore a default list of scales for the drawing. Which default scale list do you want to
        /// restore?", the detail on unreferenced scales, then Metric scales, Imperial scales, Metric and Imperial scales and
        /// Cancel.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <returns>The list chosen; <see cref="ScaleListResetChoice.Cancel"/> for none.</returns>
        public static ScaleListResetChoice AskResetScaleList(Window owner)
        {
            CadQuestionWindow dialog = ForChoice(
                CadTexts.Get("ui.scale-list.reset-title"),
                CadTexts.Get("ui.scale-list.reset-question"),
                CadTexts.Get("ui.scale-list.reset-detail"),
                CadTexts.Get("ui.scale-list.metric-scales"),
                CadTexts.Get("ui.scale-list.imperial-scales"),
                CadTexts.Get("ui.scale-list.metric-and-imperial-scales"),
                CadQuestionTexts.Cancel
            );
            Shown(owner, dialog);
            return dialog.Chosen >= 0 && dialog.Chosen <= 2
                ? (ScaleListResetChoice)(dialog.Chosen + 1)
                : ScaleListResetChoice.Cancel;
        }

        /// <summary>
        /// Asks Delete's question of Edit Drawing Scales over a selection that holds scales in use, as AutoCAD 2021's message
        /// box does: "Scales in use cannot be deleted." and "Delete selected scales not in use?", Yes and No.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <returns>Whether to delete the scales not in use.</returns>
        public static bool AskDeleteScalesInUse(Window owner)
        {
            // The two lines of DeleteInUseQuestion.
            var question = new CadQuestionWindow(
                CadTexts.Get("ui.scale-list.in-use-cannot-be-deleted"),
                CadTexts.Get("ui.scale-list.delete-those-not-in-use"),
                string.Empty,
                CadTexts.Get("ui.question.yes"),
                CadTexts.Get("ui.question.no")
            );
            return Shown(owner, question) == true;
        }

        /// <summary>Asks Add Scale's question of Edit Drawing Scales over a name used: "1:25 already exists.  Would you like to redefine this scale?".</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="name">The name of the scale.</param>
        /// <returns>Whether to redefine it.</returns>
        public static bool AskRedefineScale(Window owner, string name) =>
            Shown(
                owner,
                new CadQuestionWindow(
                    ScaleEditViewModel.RedefineQuestion(name),
                    string.Empty,
                    string.Empty,
                    CadTexts.Get("ui.question.yes"),
                    CadTexts.Get("ui.question.no")
                )
            ) == true;

        /// <summary>
        /// Asks whether New Layer State to Save overwrites a state of the name given, in the words of AutoCAD 2021's task
        /// dialog "Layer - Overwrite Layer State": "Do you want to overwrite Plan with the drawing's current layer state?", Yes
        /// and No.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="name">The name of the state.</param>
        /// <returns>Whether to replace it.</returns>
        public static bool AskReplaceLayerState(Window owner, string name) =>
            Shown(
                owner,
                new CadQuestionWindow(
                    CadQuestionTexts.OverwriteLayerStateTitle,
                    CadQuestionTexts.OverwriteLayerState(name),
                    string.Empty,
                    CadTexts.Get("ui.question.yes"),
                    CadTexts.Get("ui.question.no")
                )
            ) == true;

        /// <summary>
        /// Asks whether the Block Attribute Manager saves the changes made to a block before it shows another, in the words of
        /// AutoCAD's "Block Attribute Manager Alert": "The attributes in the current block have been changed." and "Do you want
        /// to save these changes?", Yes and No.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="block">The name of the block changed, which the alert does not name.</param>
        /// <returns>Whether to save them.</returns>
        public static bool AskSaveAttributeChanges(Window owner, string block) =>
            Shown(
                owner,
                new CadQuestionWindow(
                    CadQuestionTexts.AttributeChangesLine,
                    CadQuestionTexts.AttributeChangesQuestion,
                    string.Empty,
                    CadTexts.Get("ui.question.yes"),
                    CadTexts.Get("ui.question.no")
                )
            ) == true;

        /// <summary>
        /// Warns that making a dimension style current discards the style overrides, in AutoCAD's words "Setting another style
        /// current will discard your style overrides.", with OK and Cancel.
        /// </summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <returns>Whether to go on.</returns>
        public static bool AskDiscardStyleOverrides(Window owner) =>
            Shown(
                owner,
                new CadQuestionWindow(
                    CadQuestionTexts.DiscardOverridesTitle,
                    CadQuestionTexts.DiscardOverridesLine,
                    string.Empty,
                    CadTexts.Get("ui.question.ok"),
                    CadTexts.Get("ui.question.cancel")
                )
            ) == true;

        /// <summary>Shows a message with OK alone, as the Layer manager shows why a rename is refused.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="message">The message.</param>
        public static void ShowMessage(Window owner, string message) =>
            ShowMessage(owner, string.Empty, message, string.Empty);

        /// <summary>Asks before deleting one or more layouts from the layout tab menu; returns true when OK is pressed.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="names">The layout names to delete, in tab order.</param>
        /// <returns><see langword="true"/> when the user confirms deletion.</returns>
        public static bool ConfirmDeleteLayouts(Window owner, IReadOnlyList<string> names) =>
            Shown(owner, ForDeleteLayouts(names)) == true;

        /// <summary>Builds the delete-layouts confirmation question (not shown), with OK and Cancel.</summary>
        /// <param name="names">The layout names to delete, in tab order.</param>
        /// <returns>The question window.</returns>
        public static CadQuestionWindow ForDeleteLayouts(IReadOnlyList<string> names)
        {
            IReadOnlyList<string> list = names ?? Array.Empty<string>();
            string title =
                list.Count == 1
                    ? CadTexts.Get("ui.question.title.delete-layout")
                    : CadTexts.Get("ui.question.title.delete-layouts");
            string joined = string.Join(", ", list);
            string text =
                list.Count == 1
                    ? CadTexts.Format("ui.question.the-selected-layout-will-be-permanently", joined)
                    : CadTexts.Format("ui.question.the-selected-layouts-will-be-permanently", joined);
            var dialog = new CadQuestionWindow(
                title,
                text,
                CadTexts.Get("ui.question.to-delete-the-selected-layouts-click"),
                CadTexts.Get("ui.question.ok"),
                CadTexts.Get("ui.question.cancel")
            );
            dialog.YesButton.IsDefault = true;
            dialog.NoButton.IsCancel = true;
            return dialog;
        }

        /// <summary>Shows a message with OK alone, under a title and with a detail, as AutoCAD's task dialogs with Close alone.</summary>
        /// <param name="owner">The window it is shown over; null for none.</param>
        /// <param name="title">The title, as "Layer - Rename"; empty for none.</param>
        /// <param name="message">The message, as "The selected layer cannot be renamed.".</param>
        /// <param name="detail">The detail under it; empty for none.</param>
        public static void ShowMessage(Window owner, string title, string message, string detail)
        {
            bool titled = !string.IsNullOrEmpty(title);
            var dialog = new CadQuestionWindow(
                titled ? title : message,
                titled ? message : string.Empty,
                detail,
                CadTexts.Get("ui.question.ok"),
                null
            );
            dialog.NoButton.Visibility = Visibility.Collapsed;
            dialog.YesButton.IsCancel = true;
            Shown(owner, dialog);
        }

        /// <summary>Gets the index of the button a question made by <see cref="ForChoice"/> was answered with; -1 for none.</summary>
        public int Chosen { get; private set; } = -1;

        /// <summary>
        /// Makes a question with a button for each answer, left to right, the last of them the one that gives it up (Escape),
        /// not shown.
        /// </summary>
        /// <param name="title">The title.</param>
        /// <param name="text">The line under it.</param>
        /// <param name="detail">The detail in monospace.</param>
        /// <param name="labels">The labels of the buttons, the last one's the way out.</param>
        /// <returns>The question.</returns>
        public static CadQuestionWindow ForChoice(string title, string text, string detail, params string[] labels)
        {
            var question = new CadQuestionWindow(title, text, detail, null, null) { Width = 640 };
            question.Buttons.Children.Clear();

            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                var button = new Button
                {
                    Content = CadUiLanguage.Show(labels[i]),
                    Style = (Style)question.FindResource("GhDialogButton"),
                    Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                    IsCancel = i == labels.Length - 1,
                };
                button.Click += (sender, e) =>
                {
                    question.Chosen = index;
                    question.DialogResult = index < labels.Length - 1;
                };
                question.Buttons.Children.Add(button);
            }

            return question;
        }

        private static bool? Shown(Window owner, CadQuestionWindow dialog)
        {
            if (owner != null && owner.IsVisible)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            return dialog.ShowDialog();
        }

        private void OnYes(object sender, RoutedEventArgs e)
        {
            Answer = CadSaveChoice.Save;
            DialogResult = true;
        }

        private void OnNo(object sender, RoutedEventArgs e)
        {
            Answer = CadSaveChoice.DontSave;
            DialogResult = false;
        }

        private void OnHeaderDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed && IsLoaded)
            {
                DragMove();
            }
        }
    }
}
