using System;
using System.Collections.Generic;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>What a routine waits for: the kind of a <see cref="LispAsk"/>.</summary>
    internal enum LispAskKind
    {
        /// <summary><c>getpoint</c>: a point, in the UCS, answered as a list of three reals.</summary>
        Point,

        /// <summary><c>getcorner</c>: the opposite corner of a box from a base point.</summary>
        Corner,

        /// <summary><c>getdist</c>: a distance, typed or as two points, answered as a real.</summary>
        Distance,

        /// <summary><c>getangle</c>: an angle counted from ANGBASE in ANGDIR's sense, in radians.</summary>
        Angle,

        /// <summary><c>getorient</c>: an angle from east, counter-clockwise, in radians.</summary>
        Orient,

        /// <summary><c>getint</c>: a whole number from -32768 to 32767.</summary>
        Integer,

        /// <summary><c>getreal</c>: a real.</summary>
        Real,

        /// <summary><c>getstring</c>: a text.</summary>
        String,

        /// <summary><c>getkword</c>: one of the keywords <c>initget</c> gave.</summary>
        Keyword,

        /// <summary>
        /// <c>read-line</c> and <c>read-char</c> with no file: a whole line from the keyboard, with no prompt text, taken as typed
        /// (spaces kept, a line that starts with a parenthesis is text), answered as the string typed.
        /// </summary>
        Line,

        /// <summary><c>entsel</c>: one object picked, answered as <c>(ename (x y z))</c>.</summary>
        Entity,

        /// <summary><c>nentsel</c>: one object, or one inside a block reference, picked.</summary>
        NestedEntity,

        /// <summary><c>ssget</c> with no mode: "Select objects:" until Enter, answered as the handles taken.</summary>
        Selection,

        /// <summary>
        /// <c>grread</c>: one key, click or move of the cursor, answered as <c>(2 code)</c>, <c>(3 (x y z))</c>, <c>(5 (x y z))</c>,
        /// <c>(11 0)</c>, <c>(12 (x y z))</c> or <c>(25 x)</c>; the window answers it with the keys and the mouse, never as a line of the command line.
        /// </summary>
        Input,

        /// <summary>
        /// A question a tool's <c>[LispFunction]</c> asks: <see cref="LispAsk.Prompt"/> is asked as it is, and the answer is
        /// the <see cref="CadInput"/> itself.
        /// </summary>
        Code,

        /// <summary>The <c>PAUSE</c> of <c>command</c>: the user answers the prompt the command running asks; nothing is answered to the wait.</summary>
        Pause,
    }

    /// <summary>
    /// One wait of a routine for the user, as a built-in hands it over with <see cref="LispInterpreter.Ask"/>: what is asked,
    /// the message the routine gave, and what <c>initget</c> said about it. The session asks it as a prompt and answers with
    /// <see cref="LispInterpreter.Resume"/>; the answer is a LISP value of the kind <see cref="Kind"/> says (a list of three
    /// reals for a point, a real for a distance, an angle or a real, an int for an integer, a string for a text or a keyword,
    /// the list of <c>entsel</c> or nil for an object, a list of handles for a selection), or the string of a keyword
    /// whatever the kind.
    /// </summary>
    internal sealed class LispAsk
    {
        /// <summary>Gets or sets what is asked.</summary>
        internal LispAskKind Kind { get; set; }

        /// <summary>Gets or sets, for a <see cref="LispAskKind.Code"/>, the prompt asked.</summary>
        internal CadPrompt Prompt { get; set; }

        /// <summary>Gets or sets the message as the routine gave it, <c>\n</c> included; null for none.</summary>
        internal string Message { get; set; }

        /// <summary>Gets or sets the base point of <c>getpoint</c>, <c>getcorner</c>, <c>getdist</c>, <c>getangle</c> and <c>getorient</c>, in the UCS; null for none.</summary>
        internal GeoPoint3? BasePoint { get; set; }

        /// <summary>Gets or sets the <c>initget</c> bits in force for this ask.</summary>
        internal int Flags { get; set; }

        /// <summary>Gets or sets the keywords <c>initget</c> gave, as written (<c>Yes</c> is typed as Y, YE or YES).</summary>
        internal IReadOnlyList<string> Keywords { get; set; } = Array.Empty<string>();

        /// <summary>
        /// Gets or sets, for each of <see cref="Keywords"/> in the same order, the shortest start of it that <c>initget</c> said
        /// is enough (<c>"LTYPE,LT"</c> is the keyword LTYPE, typed from LT on); null for a keyword that gave none. Empty where no
        /// keyword did.
        /// </summary>
        internal IReadOnlyList<string> Abbreviations { get; set; } = Array.Empty<string>();

        /// <summary>Gets or sets the local/global keyword map from <c>initget</c> (<c>"local _ global"</c>), used to display global names during ambiguity clarification; null when none.</summary>
        internal IReadOnlyDictionary<string, string> KeywordMap { get; set; }

        /// <summary>Gets or sets, for a <see cref="LispAskKind.Pause"/>, whether the routine waits until the command ends, as <c>command-s</c> does, and not only until it asks its next prompt, as <c>PAUSE</c> does; Esc then gives the routine nil, not <c>Function cancelled</c>.</summary>
        internal bool UntilEnd { get; set; }

        /// <summary>Gets or sets, for a <see cref="LispAskKind.Pause"/>, whether the pause came from <c>command-s</c>, where Esc ends the command and returns nil rather than raising <c>Function cancelled</c>.</summary>
        internal bool FromStack { get; set; }

        /// <summary>Gets or sets, for a <see cref="LispAskKind.Pause"/>, whether it waits for a tool's code and not for the user.</summary>
        internal bool ForCode { get; set; }

        /// <summary>Gets or sets, for a <see cref="LispAskKind.Input"/>, whether the moves of the cursor are answered too, as <c>(grread T)</c> asks.</summary>
        internal bool Moves { get; set; }

        /// <summary>Gets or sets whether a space is part of the text, as in <c>(getstring T)</c>.</summary>
        internal bool Spaces { get; set; }

        /// <summary>Gets or sets whether one pick or one window ends the selection, as <c>(ssget ":S")</c> does.</summary>
        internal bool Single { get; set; }

        /// <summary>
        /// Gets or sets whether the selection takes points only, as <c>(ssget "+.:S")</c> does: a pick on nothing does not start a
        /// window, and no option but Add, Remove, Undo and SIngle is taken.
        /// </summary>
        internal bool PointOnly { get; set; }

        /// <summary>
        /// Gets or sets whether a pick on nothing ends a single selection with nil at once, as <c>(ssget ":E:S")</c> does, where
        /// <c>(ssget ":S")</c> would ask for the opposite corner of a window; every other option stays as it is.
        /// </summary>
        internal bool MissEnds { get; set; }

        /// <summary>
        /// Gets or sets whether a pick on nothing starts no window, as <c>(ssget ":E")</c> does in AutoCAD 2021: it says <c>0 found</c>
        /// and asks again, with every option still typed (<c>"+."</c> takes none of them).
        /// </summary>
        internal bool Edge { get; set; }

        /// <summary>Gets or sets what a selection keeps: whether an object, by its handle, matches the filter of <c>ssget</c>; null for every object.</summary>
        internal Func<string, bool> Accepts { get; set; }

        /// <summary>Gets or sets whether an object, by its handle, is on a locked layer, for <c>ssget</c> with <c>:L</c>, which leaves such objects out and says how many it did; null for a selection that keeps them.</summary>
        internal Func<string, bool> Locked { get; set; }

        // What follows is asked for by a tool's GetSelection and GetEntity alone (OpenCAD2D.Mgd); AutoLISP sets none of it.

        /// <summary>Gets or sets whether an object may be taken more than once, each time kept in the order of the picks.</summary>
        internal bool Duplicates { get; set; }

        /// <summary>Gets or sets whether a pick takes every object under it, not the newest alone.</summary>
        internal bool Aperture { get; set; }

        /// <summary>Gets or sets whether ALL takes the objects of every space, as AutoCAD 2021's <c>(ssget "A")</c>.</summary>
        internal bool AllSpaces { get; set; }

        /// <summary>
        /// Gets or sets whether an object, by its handle, is outside the current space and to be left out, which is said:
        /// "1 was not in current space."; null to keep them.
        /// </summary>
        internal Func<string, bool> Elsewhere { get; set; }

        /// <summary>Gets or sets the message of "Remove objects:", without a colon; null for those words.</summary>
        internal string RemoveMessage { get; set; }

        /// <summary>Gets or sets what takes a word typed that is a keyword of the tool's: true where it was one.</summary>
        internal Func<string, bool> Word { get; set; }

        /// <summary>Gets or sets what takes a word that names nothing, in place of "*Invalid selection*": true where it did.</summary>
        internal Func<string, bool> UnknownWord { get; set; }

        /// <summary>
        /// Gets or sets what is told the objects about to be added to the set (false) or taken out of it (true), with those
        /// gathered before and how each was taken; it gives those to add or take out.
        /// </summary>
        internal Func<
            bool,
            List<string>,
            IReadOnlyList<string>,
            Func<string, CadSelectionHow>,
            List<string>
        > Offered { get; set; }

        /// <summary>Gets or sets whether the last pick at a question for one object lay on nothing.</summary>
        internal bool Missed { get; set; }

        /// <summary>
        /// Gets or sets the options "Select objects:" takes, by their names (<c>"Window"</c>, <c>"ALL"</c>); null for all
        /// of them. A tool narrows them with AutoCAD's keyword lists.
        /// </summary>
        internal IReadOnlyCollection<string> Options { get; set; }

        /// <summary>Gets or sets whether the options listed at a wrong word are "Valid keywords:", with no point among them.</summary>
        internal bool NoPointListed { get; set; }

        /// <summary>Gets or sets whether what took a word or an object has given the selection up, as a handler that threw.</summary>
        internal bool Abandoned { get; set; }
    }
}
