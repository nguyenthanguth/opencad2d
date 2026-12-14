using System;
using System.Collections.Generic;
using System.Linq;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The system variables a command changes by itself (EV-1b): <c>-LAYER Set</c>, <c>-COLOR</c>, <c>FILLET</c> Radius and the others
    /// raise <see cref="CadCommandSession.SystemVariableChanging"/> and <see cref="CadCommandSession.SystemVariableChanged"/>
    /// between the command's start and its end, as AutoCAD 2021 does (probes of 2026-12-14 in accoreconsole: <c>-LAYER Set</c> tells
    /// CLAYER, <c>-COLOR</c> CECOLOR, <c>-LINETYPE Set</c> CELTYPE, <c>FILLET</c> Radius FILLETRAD, <c>CHAMFER</c> Distance CHAMFERA and
    /// CHAMFERB, <c>-STYLE</c> TEXTSTYLE, <c>PLINE</c> Width PLINEWID, <c>UCS Save</c> UCSNAME, <c>MLINE</c> Justification and Scale
    /// CMLJUST and CMLSCALE; <c>LINE</c>, <c>OFFSET</c>, <c>ID</c> and <c>AREA</c> tell none).
    /// </summary>
    public sealed class CommandSystemVariableEventsTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        // A session of a drawing with a polyline in it, that writes the command events and the variable events to the list.
        private static CadCommandSession Watching(List<string> seen)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "LINE", P(0, 0), P(30, 0), P(30, 30), Enter);
            session.CommandWillStart += (s, e) => seen.Add("Start:" + e.GlobalCommandName);
            session.CommandEnded += (s, e) => seen.Add("End:" + e.GlobalCommandName);
            session.CommandCancelled += (s, e) => seen.Add("Cancel:" + e.GlobalCommandName);
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + e.Name);
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name);
            return session;
        }

        [Fact]
        public void LayerMake_TellsClayerBetweenTheStartAndTheEndOfTheCommand()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "-LAYER", "M", "L2", Enter);

            Assert.Equal(new[] { "Start:-LAYER", "Changing:CLAYER", "Changed:CLAYER", "End:-LAYER" }, seen);
            Assert.Equal("L2", session.Editor.GetVariable("CLAYER"));
        }

        [Fact]
        public void LayerSet_TellsClayerOnlyWhereTheLayerIsAnotherOne()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);
            Run(session, "-LAYER", "M", "L2", Enter);
            seen.Clear();

            Run(session, "-LAYER", "S", "L2", Enter);
            Run(session, "-LAYER", "S", "0", Enter);

            Assert.Equal(
                new[]
                {
                    "Start:-LAYER",
                    "End:-LAYER",
                    "Start:-LAYER",
                    "Changing:CLAYER",
                    "Changed:CLAYER",
                    "End:-LAYER",
                },
                seen
            );
        }

        [Fact]
        public void Color_TellsCecolor()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "-COLOR", "1");

            Assert.Equal(new[] { "Start:-COLOR", "Changing:CECOLOR", "Changed:CECOLOR", "End:-COLOR" }, seen);
        }

        [Fact]
        public void FilletRadiusAndChamferDistances_TellTheirVariablesInTheOrderOfTheirNames()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "FILLET", "R", "3", Esc);
            Run(session, "CHAMFER", "D", "2", "2", Esc);

            Assert.Equal(
                new[]
                {
                    "Start:FILLET",
                    "Changing:FILLETRAD",
                    "Changed:FILLETRAD",
                    "Cancel:FILLET",
                    "Start:CHAMFER",
                    "Changing:CHAMFERA",
                    "Changed:CHAMFERA",
                    "Changing:CHAMFERB",
                    "Changed:CHAMFERB",
                    "Cancel:CHAMFER",
                },
                seen
            );
        }

        [Fact]
        public void TextStylePolylineWidthMultilineAndUcs_TellTheirVariables()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "-STYLE", "MYS", "Arial", "0", "1", "0", "N", "N", "N");
            Run(session, "PLINE", P(0, 30), "W", "1", "1", P(10, 30), Enter);
            Run(session, "MLINE", "J", "B", "S", "2", Esc);
            Run(session, "UCS", "NA", "S", "U1");

            Assert.Equal(
                new[]
                {
                    "Start:-STYLE",
                    "Changing:TEXTSTYLE",
                    "Changed:TEXTSTYLE",
                    "End:-STYLE",
                    "Start:PLINE",
                    "Changing:PLINEWID",
                    "Changed:PLINEWID",
                    "End:PLINE",
                    "Start:MLINE",
                    "Changing:CMLJUST",
                    "Changed:CMLJUST",
                    "Changing:CMLSCALE",
                    "Changed:CMLSCALE",
                    "Cancel:MLINE",
                    "Start:UCS",
                    "Changing:UCSNAME",
                    "Changed:UCSNAME",
                    "End:UCS",
                },
                seen
            );
        }

        [Fact]
        public void Units_TellsTheUnitsAndAngleVariablesItChangesInTheOrderOfTheirNames()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "-UNITS", "1", "3", "2", "2", "90", "Y");

            Assert.Equal(
                new[]
                {
                    "Start:-UNITS",
                    "Changing:ANGBASE",
                    "Changed:ANGBASE",
                    "Changing:ANGDIR",
                    "Changed:ANGDIR",
                    "Changing:AUNITS",
                    "Changed:AUNITS",
                    "Changing:AUPREC",
                    "Changed:AUPREC",
                    "Changing:LUNITS",
                    "Changed:LUNITS",
                    "Changing:LUPREC",
                    "Changed:LUPREC",
                    "End:-UNITS",
                },
                seen
            );
        }

        [Fact]
        public void HatchWithANewAngle_TellsHpang()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "-HATCH", "P", "ANSI31", "1", "45", Esc);

            Assert.Equal(new[] { "Start:-HATCH", "Changing:HPANG", "Changed:HPANG", "Cancel:-HATCH" }, seen);
        }

        [Fact]
        public void UnitsToRadiansWithAnglesUntouched_DoNotTellHpangOrAnAngleThatKeptItsValue()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);
            Run(session, "SETVAR", "HPANG", "45");
            seen.Clear();

            // Decimal, 4 places, radians, 4 places, angle 0 to the east, anticlockwise: the base and the direction are what they were.
            Run(session, "-UNITS", "2", "4", "3", "4", "0", "N");

            Assert.Equal(
                new[]
                {
                    "Start:-UNITS",
                    "Changing:AUNITS",
                    "Changed:AUNITS",
                    "Changing:AUPREC",
                    "Changed:AUPREC",
                    "End:-UNITS",
                },
                seen
            );
            Assert.Equal(Math.PI / 4, Convert.ToDouble(session.Editor.GetVariable("HPANG")), 10);
        }

        [Fact]
        public void TheWatchedVariables_AreInOrdinalOrderOfTheirNamesAndAreAllVariablesOfTheSession()
        {
            var names = (string[])
                typeof(CadCommandSession)
                    .GetField(
                        "WatchedVariables",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static
                    )
                    .GetValue(null);
            CadCommandSession session = Session(Blank());

            Assert.Equal(names.OrderBy(n => n, StringComparer.Ordinal), names);
            Assert.Equal(names.Distinct(), names);

            // The ones the app brings (OSMODE, GRIDMODE) are not in a session of the library alone; every other name is a variable.
            Assert.All(names.Where(n => n != "OSMODE" && n != "GRIDMODE"), n =>
                Assert.NotNull(session.Registry.FindVariableByName(n))
            );
        }

        [Fact]
        public void LayoutSetFromTheModelToALayout_TellsTilemode()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "-LAYOUT", "S", "Layout1");

            Assert.Equal(new[] { "Start:-LAYOUT", "Changing:TILEMODE", "Changed:TILEMODE", "End:-LAYOUT" }, seen);
        }

        [Fact]
        public void CommandsThatChangeNoVariableOfTheList_TellNothing()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);

            Run(session, "LINE", P(1, 1), P(9, 1), Enter);
            Run(session, "OFFSET", "2", Esc);
            Run(session, "ID", P(3, 4));

            Assert.DoesNotContain(seen, s => s.StartsWith("Changing:", StringComparison.Ordinal));
            Assert.DoesNotContain(seen, s => s.StartsWith("Changed:", StringComparison.Ordinal));
        }

        [Fact]
        public void AVariableTypedByTheUser_IsToldOnceByItsOwnPromptAndNotAgainByTheWatchOfTheStep()
        {
            var seen = new List<string>();
            CadCommandSession session = Watching(seen);
            Run(session, "-LAYER", "M", "L2", Enter);
            seen.Clear();

            Run(session, "CLAYER", "0");

            Assert.Equal(new[] { "Start:CLAYER", "Changing:CLAYER", "Changed:CLAYER", "End:CLAYER" }, seen);
        }

        [Fact]
        public void AHandlerThatReadsTheVariable_GetsTheNewValueInBothEvents()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanging += (s, e) => seen.Add("Changing:" + session.Editor.GetVariable("CLAYER"));
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + session.Editor.GetVariable("CLAYER"));

            Run(session, "-LAYER", "M", "L2", Enter);

            Assert.Equal(new[] { "Changing:L2", "Changed:L2" }, seen);
        }

        [Fact]
        public void TheReactorsOfAutoLisp_HearTheVariableBetweenCommandWillStartAndCommandEnded()
        {
            CadCommandSession session = Session(Blank());
            Run(
                session,
                "(setq log nil)",
                "(defun cb (r a) (setq log (cons (strcat (substr (vl-princ-to-string (vlr-current-reaction-name)) 6) \":\" (car a)) log)))",
                "(vlr-command-reactor nil '((:vlr-commandWillStart . cb) (:vlr-commandEnded . cb)))",
                "(vlr-sysvar-reactor nil '((:vlr-sysVarWillChange . cb) (:vlr-sysVarChanged . cb)))"
            );

            Run(session, "-LAYER", "M", "L2", Enter);

            List<object> items = LispInterpreter.ItemsOf(session.Lisp.GetValue("LOG"));
            items.Reverse();
            Assert.Equal(
                new[]
                {
                    "commandWillStart:-LAYER",
                    "sysVarWillChange:CLAYER",
                    "sysVarChanged:CLAYER",
                    "commandEnded:-LAYER",
                },
                items.Select(i => LispInterpreter.Print(i, false)).ToArray()
            );
        }

        [Fact]
        public void ACommandOfAFormOfAutoLisp_TellsTheVariableToo()
        {
            CadCommandSession session = Session(Blank());
            var seen = new List<string>();
            session.SystemVariableChanged += (s, name) => seen.Add("Changed:" + name);

            Run(session, "(command \"_.-LAYER\" \"M\" \"L3\" \"\")");

            Assert.Equal(new[] { "Changed:CLAYER" }, seen);
        }
    }
}
