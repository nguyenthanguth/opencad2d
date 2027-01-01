using System;
using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>The implied window of the Command prompt and of "Select objects:", as AutoCAD 2021's.</summary>
    public sealed partial class CadCommandSession
    {
        private static readonly string[] WindowKeywords = { "Fence", "WPolygon", "CPolygon" };

        private CadCommand _windowCommand;
        private CadPrompt _windowFirst;

        // The implied window runs inside "Select objects:" or "Remove objects:", whose words its prompt is written after.
        private bool _windowInSelection;
        private string _windowAfter;

        // The canvas ended the window inside "Select objects:" and wrote its line: the box it gives next writes none of its own.
        private bool _windowWritten;

        /// <summary>
        /// Starts the implied window, as a click on nothing at the Command prompt starts AutoCAD's: the command line asks
        /// "Specify opposite corner or [Fence/WPolygon/CPolygon]:", a point given as a click or typed ends the box, left to
        /// right a window and right to left a crossing, and the objects it takes are selected. F, WP or CP turns the box into a
        /// fence or a polygon whose first point is the corner, asking "Specify next fence point or [Undo]:" or "Specify
        /// endpoint of line or [Undo]:" until Enter. A box from (0, 0) with the opposite corner typed 110,110 selects the lines
        /// wholly inside it. The history keeps the prompt after "Command:", as AutoCAD's does, and Esc ends it with
        /// "*Cancel*". The command run last stays the one Enter runs again.
        /// <para>
        /// At a command's "Select objects:" (or "Remove objects:") the same window is asked inside the command, as AutoCAD
        /// asks it there: the history keeps "Select objects: Specify opposite corner or [Fence/WPolygon/CPolygon]: 110,60",
        /// what the box, fence or polygon takes is gathered for the command (or taken out), and "Select objects:" is asked
        /// again. ERASE with a box from (-10, -10) to (110, 60) over two lines of 100 and 50 gathers both, "2 found". Esc there
        /// cancels the command.
        /// </para>
        /// </summary>
        /// <param name="corner">The first corner, in the coordinates of the space.</param>
        /// <returns>
        /// False, starting nothing, where a command is running and asks no objects, or asks the points of one of the options
        /// of "Select objects:".
        /// </returns>
        public bool StartWindow(GeoPoint2 corner)
        {
            ThrowIfInEventHandler(nameof(StartWindow));

            if (IsRunning)
            {
                return StartWindowInSelection(corner);
            }

            if (_lispText != null)
            {
                return false;
            }

            _windowCommand = new CadCommand("SELECT", c => WindowBody(c, corner));
            Run(_windowCommand, Array.Empty<string>());
            return true;
        }

        /// <summary>Gets whether the implied window runs (<see cref="StartWindow"/>), at its opposite corner or as the fence or polygon it was turned into: the canvas snaps none of its points.</summary>
        public bool IsWindowing => _windowInSelection || (Current != null && ReferenceEquals(Current, _windowCommand));

        /// <summary>
        /// Gets whether the only thing running is the implied window of the Command prompt (<see cref="StartWindow"/>), which
        /// a click on nothing starts and the next click ends; false while a command runs, even where it asks a window of its
        /// own inside "Select objects:". A double click on the paper inside a viewport works through it where the first click
        /// has started this window, and ends it.
        /// </summary>
        public bool IsImpliedWindow => Current != null && ReferenceEquals(Current, _windowCommand);

        /// <summary>Gets whether the implied window asks its opposite corner, "Specify opposite corner or [Fence/WPolygon/CPolygon]:".</summary>
        public bool IsWindowOpen => IsWindowing && ReferenceEquals(Prompt, _windowFirst);

        /// <summary>
        /// Ends the implied window at its opposite corner without selecting, the prompt kept in the history as a click answers
        /// it: the canvas that picked the corner selects with the box it shows, Shift and a twisted viewport with it.
        /// </summary>
        /// <returns>Whether the window was open.</returns>
        public bool EndWindow()
        {
            ThrowIfInEventHandler(nameof(EndWindow));

            if (!IsWindowOpen)
            {
                return false;
            }

            Write(Prompt.Text);

            // Inside "Select objects:" the command goes on: the box the canvas gives next answers it on that line.
            if (_windowInSelection)
            {
                EndOption();
                _windowWritten = true;
                Changed();
                return true;
            }

            Finish(CadCommandOutcome.Completed);
            return true;
        }

        /// <summary>
        /// The implied window at a command's "Select objects:": the opposite corner asked as an option of the selection, a box
        /// from the corner, which F, WP or CP turns into a fence or a polygon (<see cref="WindowOption"/>).
        /// </summary>
        private bool StartWindowInSelection(GeoPoint2 corner)
        {
            if (
                Prompt == null
                || Prompt.Kind != CadPromptKind.Selection
                || _option != null
                || _multiple != null
                || PointOnlyAsk
                || EdgeAsk
            )
            {
                return false;
            }

            RememberPoint(corner);
            _windowCorner = corner;
            _windowAfter = CadTexts.Lasting(Prompt.Text);
            _windowInSelection = true;
            _windowWritten = false;
            _windowFirst = (
                Prompt.OpensWindowOnMiss
                    ? CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner")).Hiding(WindowKeywords)
                    : CadPrompt.ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), null, WindowKeywords)
            ).Filtering(Prompt.EntityFilter);
            _windowFirst.Band = new CadSelectionBand(CadSelectionBandKind.Box, new List<GeoPoint2> { corner });
            BeginOption("BOX", _windowFirst);
            _band.Add(corner);
            return true;
        }

        /// <summary>
        /// A point typed, or given by a modifier, at "Select objects:" that lies on no object: the point is the first corner of
        /// the implied window, as AutoCAD 2021 takes it. Where it lies on an object, nothing starts and it picks as a click does.
        /// A point of a routine's <c>command</c> waits for what comes next, and only after AUto starts the window at once.
        /// </summary>
        /// <param name="point">The point, in the coordinates of the space.</param>
        /// <param name="echo">The line to write first, the prompt and the point typed; null where the modifier wrote its own.</param>
        /// <returns>Whether the point was taken as a first corner, of a window started or of one still waiting.</returns>
        private bool StartWindowAt(GeoPoint2 point, string echo)
        {
            if (
                Prompt == null
                || Prompt.Kind != CadPromptKind.Selection
                || _option != null
                || _multiple != null
                || PointOnlyAsk
                || EdgeAsk
            )
            {
                return false;
            }

            // AUto typed by command lasts for the one point it gives next, whether that picks or misses.
            bool auto = _auto;
            _auto = _auto && !_lispFeeding;

            if (Document.GetPickIndex(Document.WorkingSpace).Pick(point.X, point.Y, PickAperture).Count > 0)
            {
                return false;
            }

            if (echo != null)
            {
                Write(echo);
            }

            _trackPoints.Clear();

            // The point is LASTPOINT, unless a routine's ssget asks (AutoCAD 2021, c52).
            if (!ProgramSelects)
            {
                SetLastPoint(new GeoPoint3(point.X, point.Y, CadCommands.DrawingElevation(this)));
            }

            if (_lispFeeding && !auto)
            {
                RememberPoint(point);
                _missPoint = point;
                _missBody = _body;
                return true;
            }

            return StartWindowInSelection(point);
        }

        /// <summary>Another argument of <c>command</c> came after a point that lies on nothing: the point took "0 found".</summary>
        private void DropPendingMiss()
        {
            if (_missBody == null || !ReferenceEquals(_missBody, _body))
            {
                return;
            }

            _missBody = null;

            if (!Prompt.QuietMiss && CommandEchoOn && !PromptsMuted)
            {
                Write(Prompt.MissText ?? CadCommandContext.Found(0));
            }
        }

        /// <summary>
        /// The routine gave control back with a point of <c>command</c> still waiting, at its end or by an error: the point is
        /// the first corner of a window. A get function, <c>ssget</c> and <c>entsel</c> are no such end (AutoCAD 2021, ss4).
        /// </summary>
        private void OpenPendingWindow()
        {
            if (_missBody == null || !ReferenceEquals(_missBody, _body) || Lisp.IsWaiting)
            {
                return;
            }

            _missBody = null;

            if (StartWindowInSelection(_missPoint))
            {
                Changed();
            }
        }

        /// <summary>
        /// F, WP or CP typed at the opposite corner of the window inside "Select objects:": the fence or polygon from the
        /// corner; Enter (no words) is refused there, as at the Command prompt. False for anything else.
        /// </summary>
        private bool WindowOption(string typed, string echo)
        {
            if (!_windowInSelection || !IsWindowOpen)
            {
                return false;
            }

            if (typed == null)
            {
                Write(Prompt.Text);
                Write(CadTexts.Get("cmd.common.invalid-window"));
                Changed();
                return true;
            }

            string keyword = Prompt.MatchKeyword(typed);

            if (keyword == null)
            {
                return false;
            }

            Echo(echo);
            _option = keyword;
            _windowFirst = null;
            _windowCorner = null;
            AskNextPoint();
            return true;
        }

        /// <summary>Forgets the implied window inside "Select objects:" once its option has ended.</summary>
        private void EndWindowInSelection()
        {
            if (_windowInSelection)
            {
                _windowInSelection = false;
                _windowFirst = null;
            }
        }

        /// <summary>The words the implied window's prompt is written after: "Command:", or the selection's "Select objects:".</summary>
        private string WindowAfter => _windowInSelection ? _windowAfter : CommandWord;

        /// <summary>The body of the implied window: the opposite corner, or the fence or polygon a keyword turns it into.</summary>
        private IEnumerable<CadPrompt> WindowBody(CadCommandContext c, GeoPoint2 corner)
        {
            var points = new List<GeoPoint2> { corner };
            CadInput input;

            while (true)
            {
                _windowFirst = CadPrompt
                    .ForPoint(CadTexts.Get("cmd.common.specify-opposite-corner"), null, WindowKeywords)
                    .Refusing(CadTexts.Get("cmd.common.invalid-window"));
                _windowFirst.Band = new CadSelectionBand(CadSelectionBandKind.Box, new List<GeoPoint2>(points));
                yield return _windowFirst;
                input = c.Input;

                if (input.IsPoint || input.Kind == CadInputKind.Keyword)
                {
                    break;
                }

                c.Write(CadTexts.Get("cmd.common.invalid-window"));
            }

            _windowFirst = null;
            PickIndex index = Document.GetPickIndex(Document.WorkingSpace);

            if (input.IsPoint)
            {
                GeoPoint2 far = input.Point;
                var box = new DisplayBox(
                    Math.Min(corner.X, far.X),
                    Math.Min(corner.Y, far.Y),
                    Math.Max(corner.X, far.X),
                    Math.Max(corner.Y, far.Y)
                );
                SelectWhole(TakenByWindow(far.X < corner.X ? index.Crossing(box) : index.Window(box), true));
                yield break;
            }

            bool fence = input.Is("Fence");
            CadSelectionBandKind kind =
                fence ? CadSelectionBandKind.Fence
                : input.Is("WPolygon") ? CadSelectionBandKind.WindowPolygon
                : CadSelectionBandKind.CrossingPolygon;

            while (true)
            {
                CadPrompt next = CadPrompt.ForPoint(
                    fence
                        ? CadTexts.Get("cmd.window.specify-next-fence-point")
                        : CadTexts.Get("cmd.window.specify-endpoint-of-line"),
                    points[points.Count - 1],
                    new[] { "Undo" }
                );
                next.Band = new CadSelectionBand(kind, new List<GeoPoint2>(points));
                yield return next;
                input = c.Input;

                if (input.IsPoint)
                {
                    points.Add(input.Point);
                }
                else if (input.Is("Undo"))
                {
                    if (points.Count > 1)
                    {
                        points.RemoveAt(points.Count - 1);
                    }
                }
                else
                {
                    break;
                }
            }

            if (fence && points.Count >= 2)
            {
                SelectWhole(TakenByWindow(index.Fence(points), false));
            }
            else if (!fence && points.Count >= 3)
            {
                bool windowPolygon = kind == CadSelectionBandKind.WindowPolygon;
                SelectWhole(
                    TakenByWindow(
                        windowPolygon ? index.WindowPolygon(points) : index.CrossingPolygon(points),
                        windowPolygon
                    )
                );
            }
        }

        /// <summary>Selects the objects the implied window took, with their groups: with PICKADD 0 in place of those selected, else added to them.</summary>
        private void SelectWhole(IEnumerable<string> found)
        {
            if (Document.PickAdd == 0)
            {
                Document.Selection.Clear();
            }

            Document.Selection.Add(Document.WithGroups(found));
        }
    }
}
