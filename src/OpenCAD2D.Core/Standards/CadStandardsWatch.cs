using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;

namespace OpenCAD2D
{
    /// <summary>The violations a <see cref="CadStandardsWatch"/> tells.</summary>
    public sealed class CadStandardsViolationEventArgs : EventArgs
    {
        internal CadStandardsViolationEventArgs(IReadOnlyList<CadDwsProblem> problems) => Problems = problems;

        /// <summary>Gets the new violations, in the order of a check.</summary>
        public IReadOnlyList<CadDwsProblem> Problems { get; }
    }

    /// <summary>
    /// Watches a drawing that has standards files for violations made while it is worked on, as AutoCAD's live notification does:
    /// a layer, linetype, text style or dimension style made, renamed or changed by an edit so that it breaks a file is told by
    /// <see cref="Violated"/>. What the drawing broke when the watch began, what an undo or redo brings back, what
    /// CHECKSTANDARDS does and what an external reference brings are not told. A drawing with no standards files costs one look
    /// at its named objects dictionary for an edit that changes a table.
    /// </summary>
    public sealed class CadStandardsWatch : IDisposable
    {
        private readonly Dictionary<string, KeyValuePair<DateTime, DxfDatabase>> _cache = new Dictionary<
            string,
            KeyValuePair<DateTime, DxfDatabase>
        >(StringComparer.OrdinalIgnoreCase);

        private List<string> _paths = new List<string>();
        private HashSet<string> _known = new HashSet<string>(StringComparer.Ordinal);
        private CadDwsCheck.Standards _standards;
        private string _found = string.Empty;

        /// <summary>Begins to watch a drawing.</summary>
        /// <param name="document">The drawing.</param>
        /// <exception cref="ArgumentNullException">Thrown when the drawing is null.</exception>
        public CadStandardsWatch(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Begin();
            Document.Changed += OnChanged;
        }

        /// <summary>Gets the drawing watched.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets whether the drawing has standards files associated, which the status bar shows an icon for.</summary>
        public bool HasStandards => _paths.Count > 0;

        /// <summary>Gets whether a violation was made since the last check.</summary>
        public bool HasViolation { get; private set; }

        /// <summary>Gets the standards files that are not found.</summary>
        public IReadOnlyList<CadDwsFile> Missing =>
            _standards == null
                ? (IReadOnlyList<CadDwsFile>)Array.Empty<CadDwsFile>()
                : _standards.Files.Where(f => !f.Found).ToList();

        /// <summary>Gets or sets the kinds that are checked; all four where null.</summary>
        public IReadOnlyCollection<CadDwsKind> Kinds { get; set; }

        /// <summary>Raised once an edit has made a violation.</summary>
        public event EventHandler<CadStandardsViolationEventArgs> Violated;

        /// <summary>Raised when <see cref="HasStandards"/>, <see cref="HasViolation"/> or <see cref="Missing"/> may have changed.</summary>
        public event EventHandler Changed;

        /// <summary>Says the violations have been looked at, as CHECKSTANDARDS does: <see cref="HasViolation"/> is off again.</summary>
        public void Acknowledge()
        {
            if (HasViolation)
            {
                HasViolation = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Stops watching.</summary>
        public void Dispose() => Document.Changed -= OnChanged;

        // What the drawing breaks now, told of no one.
        private void Begin()
        {
            _paths = CadDwsCheck.Paths(Document.Database);
            _standards = null;
            _found = string.Empty;
            _known = new HashSet<string>(StringComparer.Ordinal);

            if (_paths.Count > 0)
            {
                foreach (CadDwsProblem problem in Violations())
                {
                    _known.Add(Key(problem));
                }
            }
        }

        private IReadOnlyList<CadDwsProblem> Violations()
        {
            _standards = CadDwsCheck.Load(CadDwsCheck.Files(Document, false), _cache);
            _found = string.Join("|", _standards.Files.Where(f => f.Found).Select(f => f.FullPath));
            return CadDwsCheck.Check(Document, new CadDwsOptions { Kinds = Kinds }, _standards).Problems;
        }

        private static string Key(CadDwsProblem problem) =>
            (int)problem.Kind + "\u0001" + problem.Name.ToUpperInvariant() + "\u0001" + problem.Signature();

        private void OnChanged(object sender, CadDocumentChangedEventArgs e)
        {
            if (
                e.Kind == CadChangeKind.Regen
                || e.Kind == CadChangeKind.Saved
                || (e.Kind == CadChangeKind.Edit && !e.TablesChanged)
                // What a dry run makes is taken back again.
                || Document.IsDryRun
            )
            {
                return;
            }

            List<string> paths = CadDwsCheck.Paths(Document.Database);

            if (paths.Count == 0 && _paths.Count == 0)
            {
                return;
            }

            // Undo, redo, another list of files and CHECKSTANDARDS' own fixes are taken as they are.
            if (
                e.Kind != CadChangeKind.Edit
                || !paths.SequenceEqual(_paths, StringComparer.Ordinal)
                || string.Equals(e.StepName, "CHECKSTANDARDS", StringComparison.Ordinal)
            )
            {
                Begin();
                HasViolation &= _paths.Count > 0;
                Changed?.Invoke(this, EventArgs.Empty);
                return;
            }

            string found = _found;
            IReadOnlyList<CadDwsProblem> problems = Violations();

            // A file that came or went (a share that answered at last) changes what breaks it: nothing the edit did.
            List<CadDwsProblem> made =
                found == _found ? problems.Where(p => !_known.Contains(Key(p))).ToList() : new List<CadDwsProblem>();
            _known = new HashSet<string>(problems.Select(Key), StringComparer.Ordinal);

            if (made.Count > 0)
            {
                HasViolation = true;
                Changed?.Invoke(this, EventArgs.Empty);
                Violated?.Invoke(this, new CadStandardsViolationEventArgs(made));
            }
        }
    }
}
