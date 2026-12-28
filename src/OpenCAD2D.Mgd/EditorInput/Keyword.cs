using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D.EditorInput
{
    /// <summary>One keyword of a question.</summary>
    public sealed class Keyword
    {
        internal Keyword() { }

        /// <summary>Gets or sets the name <see cref="PromptResult.StringResult"/> gives, whatever the language.</summary>
        public string GlobalName { get; set; }

        /// <summary>Gets or sets the name typed, its capital letters the short form.</summary>
        public string LocalName { get; set; }

        /// <summary>Gets or sets the name written in the brackets.</summary>
        public string DisplayName { get; set; }

        /// <summary>Gets or sets whether it is written; one that is not can still be typed.</summary>
        public bool Visible { get; set; } = true;

        /// <summary>Gets or sets whether it can be typed; one that cannot is not written either.</summary>
        public bool Enabled { get; set; } = true;

        /// <summary>Gets whether it can not be changed: false.</summary>
        public bool IsReadOnly => false;
    }

    /// <summary>The keywords of a question, in the order added.</summary>
    public sealed class KeywordCollection : ICollection
    {
        private readonly List<Keyword> _keywords = new List<Keyword>();
        private Keyword _default;

        /// <summary>Makes a list with no keyword.</summary>
        public KeywordCollection() { }

        /// <summary>Gets the number of keywords.</summary>
        public int Count => _keywords.Count;

        /// <summary>Gets whether it can not be changed: false.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets or sets the global name of the keyword Enter takes; empty for none.</summary>
        /// <exception cref="ArgumentException">Thrown when set to a name that is no keyword of the list.</exception>
        public string Default
        {
            get => _default?.GlobalName ?? string.Empty;
            set =>
                _default = string.IsNullOrEmpty(value)
                    ? null
                    : _keywords.Find(k => string.Equals(k.GlobalName, value, StringComparison.OrdinalIgnoreCase))
                        ?? throw new ArgumentException("Value does not fall within the expected range.");
        }

        /// <summary>Gets a keyword by its place.</summary>
        /// <param name="index">The place, from 0.</param>
        public Keyword this[int index] => _keywords[index];

        internal Keyword DefaultKeyword => _default;

        bool ICollection.IsSynchronized => false;

        object ICollection.SyncRoot => this;

        /// <summary>Adds a keyword of one name.</summary>
        /// <param name="globalName">The name.</param>
        public void Add(string globalName) => Add(globalName, globalName, globalName, true, true);

        /// <summary>Adds a keyword.</summary>
        /// <param name="globalName">The name the result gives.</param>
        /// <param name="localName">The name typed.</param>
        public void Add(string globalName, string localName) => Add(globalName, localName, localName, true, true);

        /// <summary>Adds a keyword.</summary>
        /// <param name="globalName">The name the result gives.</param>
        /// <param name="localName">The name typed.</param>
        /// <param name="displayName">The name written.</param>
        public void Add(string globalName, string localName, string displayName) =>
            Add(globalName, localName, displayName, true, true);

        /// <summary>Adds a keyword.</summary>
        /// <param name="globalName">The name the result gives.</param>
        /// <param name="localName">The name typed.</param>
        /// <param name="displayName">The name written.</param>
        /// <param name="visible">Whether it is written.</param>
        /// <param name="enabled">Whether it can be typed.</param>
        /// <exception cref="ArgumentNullException">Thrown when a name is null.</exception>
        public void Add(string globalName, string localName, string displayName, bool visible, bool enabled) =>
            _keywords.Add(
                new Keyword
                {
                    GlobalName = globalName ?? throw new ArgumentNullException(nameof(globalName)),
                    LocalName = localName ?? throw new ArgumentNullException(nameof(localName)),
                    DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName)),
                    Visible = visible,
                    Enabled = enabled,
                }
            );

        /// <summary>Takes every keyword out.</summary>
        public void Clear()
        {
            _keywords.Clear();
            _default = null;
        }

        /// <summary>Copies the keywords into an array.</summary>
        /// <param name="array">The array.</param>
        /// <param name="index">The first place written.</param>
        public void CopyTo(Keyword[] array, int index) => _keywords.CopyTo(array, index);

        void ICollection.CopyTo(Array array, int index) => ((ICollection)_keywords).CopyTo(array, index);

        /// <summary>Gives the keywords in turn.</summary>
        /// <returns>The enumerator.</returns>
        public IEnumerator GetEnumerator() => _keywords.GetEnumerator();

        /// <summary>Writes the keywords as a question does: "[Yes/No] &lt;No&gt;".</summary>
        /// <param name="showNoDefault">Whether the default is left out.</param>
        /// <returns>The text.</returns>
        public string GetDisplayString(bool showNoDefault)
        {
            string shown = "[" + string.Join("/", Shown.Select(k => k.DisplayName)) + "]";
            return showNoDefault || _default == null ? shown : shown + " <" + _default.DisplayName + ">";
        }

        internal IEnumerable<Keyword> Shown => _keywords.Where(k => k.Visible && k.Enabled);

        internal IEnumerable<Keyword> Typed => _keywords.Where(k => k.Enabled);
    }
}
