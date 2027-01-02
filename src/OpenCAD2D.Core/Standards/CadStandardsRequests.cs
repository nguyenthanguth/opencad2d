using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// STANDARDS, the Configure Standards window, as data its command and the window share: the standards files of the drawing,
    /// added, removed and moved in <see cref="Paths"/>, and given to the drawing by <see cref="Apply"/> when the window closes
    /// with OK.
    /// </summary>
    public sealed class CadStandardsConfigureRequest
    {
        private readonly List<string> _paths;

        internal CadStandardsConfigureRequest(CadDocument document)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            _paths = CadDwsCheck.Paths(document.Database);
        }

        /// <summary>Gets the drawing.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets the files as the window lists them, the first winning where two differ.</summary>
        public IReadOnlyList<string> Paths => _paths;

        private string _messageText;

        /// <summary>Gets what the last change said where it was refused; null where it was made.</summary>
        public string Message
        {
            get => _messageText;
            private set => _messageText = CadTexts.Lasting(value); // shown long after it was made
        }

        /// <summary>Gets or sets what the window closed with; Cancel until set.</summary>
        public CadDialogAction Action { get; set; }

        /// <summary>Gets or sets whether the window closed by Check Standards, so that CHECKSTANDARDS follows.</summary>
        public bool CheckNext { get; set; }

        /// <summary>Adds standards files after those listed; one that is no .dws or has a name already listed is left out.</summary>
        /// <param name="paths">The files.</param>
        /// <returns>How many were added; <see cref="Message"/> says why the last one left out was.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the list is null.</exception>
        public int Add(IEnumerable<string> paths)
        {
            if (paths == null)
            {
                throw new ArgumentNullException(nameof(paths));
            }

            int added = 0;
            Message = null;

            foreach (string path in paths)
            {
                if (string.IsNullOrWhiteSpace(path) || !CadDrawingFile.IsStandardsName(path))
                {
                    Message = CadTexts.Format("cmd.standards-requests.was-not-added-because-it-is", path);
                }
                else if (_paths.Any(p => SameName(p, path)))
                {
                    Message = CadTexts.Get("cmd.standards-requests.duplicate-file-name-a-standards-file");
                }
                else
                {
                    _paths.Add(path);
                    added++;
                }
            }

            return added;
        }

        /// <summary>Takes the file at a position out of the list.</summary>
        /// <param name="index">The position, from 0; one outside the list does nothing.</param>
        public void Remove(int index)
        {
            if (index >= 0 && index < _paths.Count)
            {
                _paths.RemoveAt(index);
                Message = null;
            }
        }

        /// <summary>Moves the file at a position one place up (-1) or down (1).</summary>
        /// <param name="index">The position, from 0.</param>
        /// <param name="step">-1 or 1.</param>
        /// <returns>The file's position afterwards.</returns>
        public int Move(int index, int step)
        {
            int to = index + Math.Sign(step);

            if (index < 0 || index >= _paths.Count || to < 0 || to >= _paths.Count)
            {
                return index;
            }

            string path = _paths[index];
            _paths.RemoveAt(index);
            _paths.Insert(to, path);
            Message = null;
            return to;
        }

        /// <summary>Gives the drawing the files listed, as one undo step.</summary>
        /// <returns>What came of it.</returns>
        public CadEditResult Apply()
        {
            CadEditResult result = CadDwsCheck.SetFiles(Document, _paths);
            Message = result.Succeeded ? null : result.Message;
            return result;
        }

        private static bool SameName(string a, string b) =>
            string.Equals(
                System.IO.Path.GetFileName(a),
                System.IO.Path.GetFileName(b),
                StringComparison.OrdinalIgnoreCase
            );
    }

    /// <summary>
    /// CHECKSTANDARDS, the Check Standards window, as data its command and the window share: the problems one after the other,
    /// each fixed, passed over or marked to be ignored, and the totals of the check. A drawing with 7 problems of which 2 were
    /// fixed unasked, 3 by hand and 1 ignored has 1 left as it is.
    /// </summary>
    public sealed class CadCheckStandardsRequest
    {
        private List<CadDwsProblem> _problems = new List<CadDwsProblem>();
        private CadDwsReport _report;

        internal CadCheckStandardsRequest(CadDocument document) =>
            Document = document ?? throw new ArgumentNullException(nameof(document));

        /// <summary>Gets the drawing.</summary>
        public CadDocument Document { get; }

        /// <summary>Gets whether the drawing has standards files associated.</summary>
        public bool HasFiles => CadDwsCheck.Paths(Document.Database).Count > 0;

        /// <summary>Gets what the check is asked for: the kinds of the plug-ins and whether ignored problems show.</summary>
        public CadDwsOptions Options { get; } = new CadDwsOptions();

        /// <summary>Gets or sets whether problems whose name agrees are fixed without asking when the check starts.</summary>
        public bool FixAutomatically { get; set; }

        /// <summary>Gets or sets the standards file the automatic fixes take their values from; null for any.</summary>
        public string PreferredFile { get; set; }

        /// <summary>Gets or sets the name kept with a mark to ignore.</summary>
        public string User { get; set; } = Environment.UserName;

        /// <summary>Gets the report of the check running; null before <see cref="Start"/>.</summary>
        public CadDwsReport Report => _report;

        /// <summary>Gets the problem shown; null where the check is complete.</summary>
        public CadDwsProblem Problem => Index < _problems.Count ? _problems[Index] : null;

        /// <summary>Gets the position of the problem shown among those of the check, from 0.</summary>
        public int Index { get; private set; }

        /// <summary>Gets how many problems the check has to show.</summary>
        public int Count => _problems.Count;

        /// <summary>Gets whether every problem has been passed.</summary>
        public bool IsComplete => Problem == null;

        /// <summary>Gets how many problems the check found.</summary>
        public int Found { get; private set; }

        /// <summary>Gets the names fixed without asking.</summary>
        public IReadOnlyList<string> FixedAutomatically { get; private set; } = Array.Empty<string>();

        /// <summary>Gets the names fixed by hand.</summary>
        public IReadOnlyList<string> FixedByHand => _byHand;

        /// <summary>Gets the names marked to be ignored in this check.</summary>
        public IReadOnlyList<string> IgnoredInCheck => _ignored;

        private readonly List<string> _byHand = new List<string>();
        private readonly List<string> _ignored = new List<string>();

        /// <summary>Gets the names passed over without a fix or a mark.</summary>
        public IReadOnlyList<string> Left
        {
            get
            {
                var done = new HashSet<CadDwsProblem>(_done);
                return _problems.Where(p => !done.Contains(p)).Select(p => p.Name).ToList();
            }
        }

        private readonly List<CadDwsProblem> _done = new List<CadDwsProblem>();

        private string _messageText;

        /// <summary>Gets what the last change said where it was refused; null where it was made.</summary>
        public string Message
        {
            get => _messageText;
            private set => _messageText = CadTexts.Lasting(value); // shown long after it was made
        }

        /// <summary>Checks the drawing from the start, fixing what <see cref="FixAutomatically"/> says first.</summary>
        public void Start()
        {
            _byHand.Clear();
            _ignored.Clear();
            _done.Clear();
            Message = null;
            _report = CadDwsCheck.Check(Document, Options);
            Found = _report.Problems.Count;
            var automatic = new List<string>();

            if (FixAutomatically)
            {
                IReadOnlyList<CadDwsProblem> done = CadDwsCheck.FixRecommended(Document, _report, PreferredFile);
                automatic.AddRange(done.Select(p => p.Name));
                _problems = _report.Problems.Where(p => !done.Contains(p)).ToList();
            }
            else
            {
                _problems = _report.Problems.ToList();
            }

            FixedAutomatically = automatic;
            Index = 0;
        }

        /// <summary>Fix: replaces the problem's object with a replacement and goes to the next problem.</summary>
        /// <param name="replacement">One of the problem's <see cref="CadDwsProblem.Replacements"/>.</param>
        /// <returns>Whether it was fixed; <see cref="Message"/> says why not.</returns>
        /// <exception cref="ArgumentNullException">Thrown when the replacement is null.</exception>
        public bool Fix(CadDwsReplacement replacement)
        {
            CadDwsProblem problem = Problem;

            if (problem == null)
            {
                return false;
            }

            CadEditResult result = CadDwsCheck.Fix(Document, problem, replacement);

            if (!result.Succeeded)
            {
                Message = result.Message;
                return false;
            }

            Message = null;
            _byHand.Add(problem.Name);
            _done.Add(problem);
            Advance();
            return true;
        }

        /// <summary>Next: goes on without a fix, the problem marked to be ignored first where it is asked.</summary>
        /// <param name="ignore">Whether Mark this problem as ignored is ticked.</param>
        public void Next(bool ignore)
        {
            CadDwsProblem problem = Problem;

            if (problem == null)
            {
                return;
            }

            Message = null;

            if (ignore != problem.IsIgnored)
            {
                CadEditResult result = CadDwsCheck.Ignore(Document, problem, ignore, User);

                if (!result.Succeeded)
                {
                    Message = result.Message;
                }
                else if (ignore)
                {
                    _ignored.Add(problem.Name);
                    _done.Add(problem);
                }
            }

            Advance();
        }

        // A problem whose object an earlier fix took away is passed.
        private void Advance()
        {
            do
            {
                Index++;
            } while (Problem != null && CadDwsCheck.Record(Document.Database, Problem.Kind, Problem.Name) == null);
        }
    }
}
