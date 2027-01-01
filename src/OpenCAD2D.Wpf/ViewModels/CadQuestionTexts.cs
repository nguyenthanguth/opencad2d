namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The words of the questions the presenter asks in a <see cref="CadQuestionWindow"/>, each as AutoCAD 2021 words its own:
    /// the title of its task dialog, its main instruction, its detail and the labels of its buttons, or, for a message box of
    /// AutoCAD's, its text. The windows take their words from here, so that a test can hold each to what AutoCAD says.
    /// </summary>
    public static class CadQuestionTexts
    {
        /// <summary>The label of the button that gives a question up, as every task dialog of AutoCAD's has it.</summary>
        public static readonly string Cancel = CadTexts.Get("ui.question-texts.cancel");

        /// <summary>The title of the question over a writable folder added to the trusted folders, AutoCAD's "Trusted File Search Path - Security Concern".</summary>
        public static readonly string WritableFolderTitle = CadTexts.Get(
            "ui.question-texts.title.trusted-file-search-path-security-concern"
        );

        /// <summary>The two lines of that question, as AutoCAD words them, two spaces after the first sentence.</summary>
        public static readonly string WritableFolderQuestion = CadTexts.Get(
            "ui.question-texts.the-location-specified-is-not-read"
        );

        /// <summary>The label of the button that adds the writable folder all the same.</summary>
        public static readonly string Continue = CadTexts.Get("ui.question-texts.continue");

        /// <summary>The title of Purge's question over an item, AutoCAD's "Purge - Confirm Purge".</summary>
        public static readonly string PurgeTitle = CadTexts.Get("ui.question-texts.title.purge-confirm-purge");

        /// <summary>The label of the button that purges the item asked about.</summary>
        public static readonly string PurgeThisItem = CadTexts.Get("ui.question-texts.purge-this-item");

        /// <summary>The label of the button that leaves the item asked about and goes on.</summary>
        public static readonly string SkipThisItem = CadTexts.Get("ui.question-texts.skip-this-item");

        /// <summary>The title of the question over a layer state of a name used, AutoCAD's "Layer - Overwrite Layer State".</summary>
        public static readonly string OverwriteLayerStateTitle = CadTexts.Get(
            "ui.question-texts.title.layer-overwrite-layer-state"
        );

        /// <summary>The title of the Block Attribute Manager's question over changes not saved, the caption of AutoCAD's message.</summary>
        public static readonly string AttributeChangesTitle = CadTexts.Get(
            "ui.question-texts.title.block-attribute-manager-alert"
        );

        /// <summary>The first line of the Block Attribute Manager's question over changes not saved.</summary>
        public static readonly string AttributeChangesLine = CadTexts.Get(
            "ui.question-texts.the-attributes-in-the-current-block"
        );

        /// <summary>The second line of the Block Attribute Manager's question over changes not saved.</summary>
        public static readonly string AttributeChangesQuestion = CadTexts.Get(
            "ui.question-texts.do-you-want-to-save-these"
        );

        /// <summary>The title of the warning that setting a dimension style current discards the style overrides.</summary>
        public static readonly string DiscardOverridesTitle = CadTexts.Get(
            "ui.question-texts.title.dimension-style-manager"
        );

        /// <summary>The line of the warning that setting a dimension style current discards the style overrides, as AutoCAD words it.</summary>
        public static readonly string DiscardOverridesLine = CadTexts.Get(
            "ui.question-texts.setting-another-style-current-will-discard"
        );

        /// <summary>The title of the question over a block of a name used, AutoCAD's "Block - Redefine Block".</summary>
        public static readonly string RedefineBlockTitle = CadTexts.Get("ui.question-texts.title.block-redefine-block");

        /// <summary>The label of the button that redefines the block.</summary>
        public static readonly string RedefineBlock = CadTexts.Get("ui.question-texts.redefine-block");

        /// <summary>What redefining the block does, the line under its button.</summary>
        public static readonly string RedefineBlockDetail = CadTexts.Get(
            "ui.question-texts.all-instances-of-this-block-will"
        );

        /// <summary>What not redefining the block does, the line under its button.</summary>
        public static readonly string KeepBlockDetail = CadTexts.Get("ui.question-texts.no-changes-will-be-made-to");

        /// <summary>The title of the question over a view of a name used, AutoCAD's "%ObjectName% - Already Exists" for a view.</summary>
        public static readonly string ViewExistsTitle = CadTexts.Get("ui.question-texts.title.view-already-exists");

        /// <summary>The label of the button that replaces the view.</summary>
        public static readonly string ReplaceView = CadTexts.Get("ui.question-texts.replace");

        /// <summary>The title of the message over a layer that cannot be renamed, AutoCAD's "Layer - Rename".</summary>
        public static readonly string RenameRefusedTitle = CadTexts.Get("ui.question-texts.title.layer-rename");

        /// <summary>The message over a layer that cannot be renamed.</summary>
        public static readonly string RenameRefused = CadTexts.Get(
            "ui.question-texts.the-selected-layer-cannot-be-renamed"
        );

        /// <summary>The detail of the message over a layer that cannot be renamed: the layers AutoCAD cannot rename.</summary>
        public static readonly string RenameRefusedDetail = CadTexts.Get(
            "ui.question-texts.the-following-layers-cannot-be-renamed"
        );

        /// <summary>The question when the current text style has been changed and the dialog moves on, AutoCAD's message.</summary>
        public static readonly string TextStyleModified = CadTexts.Get(
            "ui.question-texts.the-current-style-has-been-modified"
        );

        /// <summary>The question Purge asks over an item: "You are about to purge layer TMP. What do you want to do?".</summary>
        /// <param name="kind">The kind of the item, as layer.</param>
        /// <param name="name">The name of the item.</param>
        /// <returns>The question.</returns>
        public static string PurgeQuestion(string kind, string name) =>
            CadTexts.Format("ui.question-texts.you-are-about-to-purge-what", kind, name);

        /// <summary>The question over a layer state of a name used: "Do you want to overwrite Plan with the drawing's current layer state?".</summary>
        /// <param name="name">The name of the state.</param>
        /// <returns>The question.</returns>
        public static string OverwriteLayerState(string name) =>
            CadTexts.Format("ui.question-texts.do-you-want-to-overwrite-with", name);

        /// <summary>The question over a block of a name used: "GB" is already defined as a block in this drawing, ...</summary>
        /// <param name="name">The name of the block.</param>
        /// <returns>The question.</returns>
        public static string RedefineBlockQuestion(string name) =>
            CadTexts.Format("ui.question-texts.is-already-defined-as-a-block", name);

        /// <summary>The label of the button that leaves the block as it is: Don't redefine "GB".</summary>
        /// <param name="name">The name of the block.</param>
        /// <returns>The label.</returns>
        public static string KeepBlock(string name) => CadTexts.Format("ui.question-texts.dont-redefine", name);

        /// <summary>The question over a view of a name used: "Stair core already exists.  Do you want to replace it?".</summary>
        /// <param name="name">The name of the view.</param>
        /// <returns>The question.</returns>
        public static string ViewExists(string name) =>
            CadTexts.Format("ui.question-texts.already-exists-do-you-want-to", name);

        /// <summary>The question over a file Write Block would write over: "C:\plan.dwg already exists.  Do you want to replace it?".</summary>
        /// <param name="file">The full name of the file.</param>
        /// <returns>The question.</returns>
        public static string FileExists(string file) =>
            CadTexts.Format("ui.question-texts.already-exists-do-you-want-to", file);
    }
}
