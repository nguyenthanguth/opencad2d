using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace OpenCAD2D.ApplicationServices
{
    /// <summary>One file opened lately.</summary>
    public sealed class RecentDocument
    {
        internal RecentDocument(string path, bool closed)
        {
            Path = path;
            IsClosed = closed;
        }

        /// <summary>Gets the file.</summary>
        public string Path { get; }

        /// <summary>Gets whether it is not open now.</summary>
        public bool IsClosed { get; }
    }

    /// <summary>The files opened lately, the latest first, as they were when the list was asked for.</summary>
    public sealed class RecentDocumentCollection : ReadOnlyObservableCollection<RecentDocument>, IDisposable
    {
        private RecentDocumentCollection(IEnumerable<RecentDocument> files)
            : base(new ObservableCollection<RecentDocument>(files)) { }

        /// <summary>Gets the list.</summary>
        public static RecentDocumentCollection Instance
        {
            get
            {
                HashSet<string> open = new HashSet<string>(
                    Core.Application.DocumentManager.Cast<Document>().Select(d => d.Name),
                    StringComparer.OrdinalIgnoreCase
                );
                IReadOnlyList<string> files = CadCodeHost.RecentFiles?.Invoke() ?? Array.Empty<string>();
                return new RecentDocumentCollection(files.Select(f => new RecentDocument(f, !open.Contains(f))));
            }
        }

        /// <summary>Does nothing: the list holds nothing to let go.</summary>
        public void Dispose() { }
    }
}
