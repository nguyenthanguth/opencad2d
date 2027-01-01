using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The lines of the command line's history as the screen shows them: the list itself in English; in another language a
    /// view of it in which each line is asked for in that language. The list keeps the engine's lines, which Remote, plugins
    /// and AutoLISP read.
    /// </summary>
    internal sealed class CadShownLines : IList<string>
    {
        private readonly IList<string> _lines;

        // A line is made up once for each language: replacing a line counts the characters of all those above it.
        private ConditionalWeakTable<string, string> _shown = new ConditionalWeakTable<string, string>();
        private CadLanguage _language;

        private CadShownLines(IList<string> lines) => _lines = lines;

        private static readonly ConditionalWeakTable<IList<string>, CadShownLines> Views =
            new ConditionalWeakTable<IList<string>, CadShownLines>();

        /// <summary>Gets the lines as they are shown.</summary>
        public static IList<string> Of(IList<string> lines) =>
            CadUiLanguage.Current == CadLanguage.English ? lines : Views.GetValue(lines, l => new CadShownLines(l));

        /// <summary>Gets lines taken off the list as they were shown.</summary>
        public static IList<string> Removed(IEnumerable removed) =>
            removed.Cast<string>().Select(CadUiLanguage.Show).ToList();

        public string this[int index]
        {
            get
            {
                if (_language != CadUiLanguage.Current)
                {
                    _language = CadUiLanguage.Current;
                    _shown = new ConditionalWeakTable<string, string>();
                }

                return _shown.GetValue(_lines[index], CadUiLanguage.Show);
            }
            set => throw new NotSupportedException();
        }

        public int Count => _lines.Count;

        public bool IsReadOnly => true;

        public IEnumerator<string> GetEnumerator()
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                yield return this[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public int IndexOf(string item)
        {
            for (int i = 0; i < _lines.Count; i++)
            {
                if (this[i] == item)
                {
                    return i;
                }
            }

            return -1;
        }

        public bool Contains(string item) => IndexOf(item) >= 0;

        public void CopyTo(string[] array, int arrayIndex)
        {
            foreach (string line in this)
            {
                array[arrayIndex++] = line;
            }
        }

        public void Add(string item) => throw new NotSupportedException();

        public void Clear() => throw new NotSupportedException();

        public void Insert(int index, string item) => throw new NotSupportedException();

        public bool Remove(string item) => throw new NotSupportedException();

        public void RemoveAt(int index) => throw new NotSupportedException();
    }
}
