using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.EditorInput
{
    /// <summary>A question for objects, <see cref="Editor.GetSelection(PromptSelectionOptions)"/>.</summary>
    public sealed class PromptSelectionOptions
    {
        private AddedKeywords _added;
        private SubtractedKeywords _subtracted;

        /// <summary>Makes a question that asks "Select objects:".</summary>
        public PromptSelectionOptions() { }

        /// <summary>Raised for a keyword of the question typed, with its global name; the selection goes on.</summary>
        public event SelectionTextInputEventHandler KeywordInput;

        /// <summary>Raised for a word that names nothing, in place of "*Invalid selection*".</summary>
        public event SelectionTextInputEventHandler UnknownInput;

        /// <summary>Gets or sets the words asked while objects are added: "Select objects:" where null.</summary>
        public string MessageForAdding { get; set; }

        /// <summary>Gets or sets the words asked after Remove: "Remove objects:" where null.</summary>
        public string MessageForRemoval { get; set; }

        /// <summary>Gets the keywords the question takes; they are not written after the message.</summary>
        public KeywordCollection Keywords { get; } = new KeywordCollection();

        /// <summary>Gets or sets whether the first pick, window or option ends the question, as <c>(ssget ":S")</c>.</summary>
        public bool SingleOnly { get; set; }

        /// <summary>
        /// Gets or sets whether one pick in empty space is taken; with typed points and no window of the app, AutoCAD 2021
        /// asks for the opposite corner all the same, and so do we.
        /// </summary>
        public bool SinglePickInSpace { get; set; }

        /// <summary>Gets or sets whether an object taken twice is twice in the set.</summary>
        public bool AllowDuplicates { get; set; }

        /// <summary>Gets or sets whether parts of solids can be picked with Ctrl; a 2D drawing has none.</summary>
        public bool AllowSubSelections { get; set; }

        /// <summary>Gets or sets whether parts of solids are picked without Ctrl; a 2D drawing has none.</summary>
        public bool ForceSubSelections { get; set; }

        /// <summary>Gets or sets whether objects on locked layers are left out, and said to be.</summary>
        public bool RejectObjectsOnLockedLayers { get; set; }

        /// <summary>Gets or sets whether objects outside the current space are left out, and said to be.</summary>
        public bool RejectObjectsFromNonCurrentSpace { get; set; }

        /// <summary>Gets or sets whether the viewport of a layout's sheet and the others are left out.</summary>
        public bool RejectPaperspaceViewport { get; set; }

        /// <summary>Gets or sets whether a pick takes every object under it.</summary>
        public bool SelectEverythingInAperture { get; set; }

        /// <summary>
        /// Gets or sets whether a pick inside a block reference gives the object of the block, with the references it went
        /// through in <see cref="SelectedObject.OptionalDetails"/>.
        /// </summary>
        public bool PrepareOptionalDetails { get; set; }

        /// <summary>Replaces the keywords with those of a list in brackets.</summary>
        /// <param name="keywords">The keywords typed, as "[Alpha/BEta]".</param>
        /// <param name="globalKeywords">The global names, split by spaces, in the same order.</param>
        public void SetKeywords(string keywords, string globalKeywords)
        {
            var parsed = new PromptKeywordOptions(keywords, globalKeywords);
            Keywords.Clear();

            foreach (Keyword keyword in parsed.Keywords)
            {
                Keywords.Add(keyword.GlobalName, keyword.LocalName);
            }
        }

        /// <summary>
        /// Narrows the question to Add, Remove, Undo and SIngle and the options named here; each call adds to the last.
        /// </summary>
        /// <param name="kwds">The options added.</param>
        public void AddKeywordsToMinimalList(AddedKeywords kwds) => _added |= kwds;

        /// <summary>Takes options away from the question; each call takes more.</summary>
        /// <param name="kwds">The options taken away.</param>
        public void RemoveKeywordsFromFullList(SubtractedKeywords kwds) => _subtracted |= kwds;

        internal bool HasKeywordHandlers => KeywordInput != null || UnknownInput != null;

        internal bool HasUnknownHandler => UnknownInput != null;

        internal void RaiseKeyword(SelectionTextInputEventArgs e) => KeywordInput?.Invoke(null, e);

        internal void RaiseUnknown(SelectionTextInputEventArgs e) => UnknownInput?.Invoke(null, e);

        // The options the question takes, as AutoCAD 2021 lists them (measured for each flag); null for all. The second
        // value says whether a point is among what it lists.
        internal (IReadOnlyCollection<string> Options, bool Point) Listed()
        {
            if (_added == 0 && _subtracted == 0)
            {
                return (null, true);
            }

            var set = new HashSet<string>(StringComparer.Ordinal);
            bool point;

            if (_added != 0)
            {
                set.UnionWith(new[] { "Add", "Remove", "Undo", "SIngle" });
                Add(AddedKeywords.LastAllPrevious, "Last", "ALL", "Previous");
                Add(AddedKeywords.All, "ALL");
                Add(
                    AddedKeywords.WindowCrossingBoxWPolygonCPolygon,
                    "Window",
                    "Crossing",
                    "BOX",
                    "WPolygon",
                    "CPolygon",
                    "AUto"
                );
                Add(AddedKeywords.Multiple, "Multiple");
                Add(AddedKeywords.CrossingCPolygon, "Crossing", "CPolygon");
                Add(AddedKeywords.Fence, "Fence");
                Add(AddedKeywords.Last, "Last");
                Add(AddedKeywords.Previous, "Previous");
                Add(AddedKeywords.WindowWPolygon, "Window", "WPolygon");
                Add(AddedKeywords.Group, "Group");
                point = (_added & (AddedKeywords.PickImplied | AddedKeywords.WindowCrossingBoxWPolygonCPolygon)) != 0;
            }
            else
            {
                set.UnionWith(
                    "Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Add/Remove/Multiple/Previous/Undo/AUto/SIngle".Split(
                        '/'
                    )
                );
                Take(SubtractedKeywords.LastAllGroupPrevious, "Last", "ALL", "Group", "Previous");
                Take(SubtractedKeywords.PickImplied, "BOX", "AUto");
                Take(SubtractedKeywords.All, "ALL");
                Take(SubtractedKeywords.BoxAuto, "BOX", "AUto");
                Take(SubtractedKeywords.Multiple, "Multiple");
                Take(SubtractedKeywords.CrossingCPolygon, "Crossing", "CPolygon", "BOX", "AUto");
                Take(SubtractedKeywords.Fence, "Fence");
                Take(SubtractedKeywords.Last, "Last");
                Take(SubtractedKeywords.Previous, "Previous");
                Take(SubtractedKeywords.WindowWPolygon, "Window", "WPolygon", "BOX", "AUto");
                Take(SubtractedKeywords.Group, "Group");
                Take(SubtractedKeywords.AddRemove, "Add", "Remove");
                point = (_subtracted & SubtractedKeywords.PickImplied) == 0;
            }

            return (set, point);

            void Add(AddedKeywords flag, params string[] names)
            {
                if ((_added & flag) != 0)
                {
                    set.UnionWith(names);
                }
            }

            void Take(SubtractedKeywords flag, params string[] names)
            {
                if ((_subtracted & flag) != 0)
                {
                    set.ExceptWith(names);
                }
            }
        }
    }

    /// <summary>A keyword or an unknown word typed at a question for objects.</summary>
    public sealed class SelectionTextInputEventArgs : EventArgs
    {
        internal SelectionTextInputEventArgs(string input) => Input = input;

        /// <summary>Gets the global name of the keyword, or the word typed.</summary>
        public string Input { get; }

        internal List<ObjectId> Added { get; } = new List<ObjectId>();

        internal bool Adds { get; private set; }

        internal string Error { get; private set; }

        /// <summary>Adds objects to the selection, which then says how many: "8 found".</summary>
        /// <param name="ids">The objects.</param>
        public void AddObjects(ObjectId[] ids)
        {
            Added.AddRange(ids ?? throw new ArgumentNullException(nameof(ids)));
            Adds = true;
        }

        /// <summary>Writes why the word is refused.</summary>
        /// <param name="errorMessage">The words.</param>
        public void SetErrorMessage(string errorMessage) => Error = errorMessage;
    }

    /// <summary>A handler of a word typed at a question for objects.</summary>
    /// <param name="sender">Null, as AutoCAD gives.</param>
    /// <param name="e">The word.</param>
    public delegate void SelectionTextInputEventHandler(object sender, SelectionTextInputEventArgs e);

    /// <summary>
    /// What a selection keeps, as AutoCAD's <c>SelectionFilter</c>: the list <c>ssget</c> takes, of group codes and values,
    /// with the groups of code -4 that join and compare them. The engine is that of AutoLISP's <c>ssget</c>.
    /// </summary>
    public sealed class SelectionFilter
    {
        private readonly TypedValue[] _values;

        /// <summary>Makes a filter; the array is kept, not copied, and read when a selection uses it.</summary>
        /// <param name="value">The groups.</param>
        public SelectionFilter(TypedValue[] value) => _values = value;

        /// <summary>Gets the groups.</summary>
        /// <returns>The array the filter was made of.</returns>
        public TypedValue[] GetFilter() => _values;
    }
}
