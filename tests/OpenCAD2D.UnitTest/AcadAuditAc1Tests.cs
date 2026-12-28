using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The rows AC-01, AC-03, AC-04, AC-05, AC-07, AC-08 and AC-09 of the audit that compared OpenCAD2D with AutoCAD 2021's
    /// console (accoreconsole): the radius a new drawing starts FILLET with, the distance XLINE Offset and OFFSET share, the
    /// words JOIN, TRIM and EXTEND ask their next round of objects with, Last at FILLET's and CHAMFER's polyline prompt, Esc
    /// inside -LAYER, Undo after a refused trim, and the system variables TRACEWID, INSNAME, HPMAXLINES, HPOBJWARNING,
    /// HPINHERIT, BLOCKEDITLOCK, ATTIPE and MAXSORT.
    /// </summary>
    public sealed class AcadAuditAc1Tests
    {
        private static CadDocument MetricDocument() => CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");

        private static DxfLine AddLine(CadDocument document, double x1, double y1, double x2, double y2)
        {
            var line = new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));
            document.Database.ModelSpace.AppendEntity(line);
            return line;
        }

        /// <summary>A selection of the objects, as one input of <see cref="EditingDrawings.Run"/> (an array alone would be taken for all its inputs).</summary>
        private static object Pick(params DxfEntity[] entities) => entities.Select(e => e.Handle).ToArray();

        private static string Value(CadCommandSession session, string name) =>
            session.Registry.FindVariable(name).GetValue(session);

        private static string Lisp(CadCommandSession session, string expression)
        {
            Run(session, expression);
            return session.History.Last();
        }

        [Fact]
        public void TheTemplates_StartWithFilletRadiusNought_AsAcadAndAcadisoDo()
        {
            Assert.Equal(0.0, CadTemplate.CreateMetric().Filletrad);
            Assert.Equal(0.0, CadTemplate.CreateImperial().Filletrad);
            Assert.Equal(0.0, CadTemplate.CreateSample().Filletrad);
        }

        [Fact]
        public void AFirstFilletOfANewDrawing_SaysRadiusNought_AndLeavesThePolylineWithFourVertices()
        {
            CadDocument document = MetricDocument();
            AddPlate(document);
            CadCommandSession session = Session(document);

            Run(session, "FILLET");
            Assert.Contains("Current settings: Mode = TRIM, Radius = 0.0000", session.History);
            Run(session, "P", P(50, 300));

            Assert.Equal(4, All<DxfPolyline>(document.ModelSpace).Single().NumberOfVertices);
        }

        [Fact]
        public void TheImperialTemplate_StartsTraceWidthAtFiveHundredths_AndTheMetricOneAtOne()
        {
            var imperial = CadDocument.From(CadTemplate.CreateImperial(), "imperial.dxf");
            CadCommandSession session = Session(imperial);
            Assert.Equal("0.0500", Value(session, "TRACEWID"));
            Assert.Equal("0.05", Lisp(session, "(getvar \"TRACEWID\")"));

            session = Session(MetricDocument());
            Assert.Equal("1.0000", Value(session, "TRACEWID"));
        }

        [Fact]
        public void XlineOffsetAndOffset_ShareOffsetdist_BothWays()
        {
            CadDocument document = MetricDocument();
            DxfLine line = AddLine(document, 0, 0, 100, 0);
            CadCommandSession session = Session(document);

            Run(session, "OFFSET", "7", Esc);
            Run(session, "XLINE", "O");
            Assert.Equal("Specify offset distance or [Through] <7.0000>:", session.PromptText);
            Run(session, "5", Esc);
            Assert.Equal("5.0", Lisp(session, "(getvar \"OFFSETDIST\")"));

            Run(session, "OFFSET");
            Assert.Equal("Specify offset distance or [Through/Erase/Layer] <5.0000>:", session.PromptText);
            Run(session, Esc);
            Assert.NotNull(line);
        }

        [Fact]
        public void Join_AsksItsNextRoundOfObjects_AsSelectObjectsToJoin()
        {
            CadDocument document = MetricDocument();
            DxfLine first = AddLine(document, 0, 0, 10, 0);
            DxfLine second = AddLine(document, 10, 0, 20, 0);
            CadCommandSession session = Session(document);

            Run(session, "JOIN");
            Assert.Equal("Select source object or multiple objects to join at once:", session.PromptText);
            Run(session, Pick(first));
            Assert.Equal("Select objects to join:", session.PromptText);
            Run(session, Esc);
            Assert.NotNull(second);
        }

        [Theory]
        [InlineData("TRIM", "Select objects or [mOde] <select all>:")]
        [InlineData("EXTEND", "Select objects or [mOde] <select all>:")]
        public void TrimAndExtendInStandardMode_AskTheirNextRoundOfEdges_AsSelectObjects(string command, string first)
        {
            CadDocument document = MetricDocument();
            DxfLine edge = AddLine(document, 5, -10, 5, 10);
            CadCommandSession session = Session(document);
            Run(session, "TRIMEXTENDMODE", "0", command);
            Assert.Equal(first, session.PromptText);

            Run(session, Pick(edge));
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void TheCuttingEdgesOption_AsksItsNextRoundOfEdges_AsSelectObjects()
        {
            CadDocument document = MetricDocument();
            DxfLine edge = AddLine(document, 5, -10, 5, 10);
            AddLine(document, 0, 0, 3, 0);
            CadCommandSession session = Session(document);
            Run(session, "TRIMEXTENDMODE", "0", "TRIM", Enter);
            Run(session, "cuTting edges");
            Assert.Equal("Select objects or <select all>:", session.PromptText);

            Run(session, Pick(edge));
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void TheEdgesPromptGoesBackToItsFirstWords_WhenWhatWasPickedIsTakenBack()
        {
            CadDocument document = MetricDocument();
            DxfLine edge = AddLine(document, 5, -10, 5, 10);
            CadCommandSession session = Session(document);
            Run(session, "TRIMEXTENDMODE", "0", "TRIM", Pick(edge));
            Assert.Equal("Select objects:", session.PromptText);

            Run(session, "R", Pick(edge));
            Assert.Equal("Remove objects:", session.PromptText);

            // Everything taken out again by Remove: Add goes back to the command's prompt, which asks as it did at first.
            Run(session, "A");
            Assert.Equal("Select objects or [mOde] <select all>:", session.PromptText);

            // And Undo of the one pick takes the prompt back to its first words as well.
            Run(session, Pick(edge));
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, "U");
            Assert.Equal("Select objects or [mOde] <select all>:", session.PromptText);
            Run(session, Esc);
        }

        [Theory]
        [InlineData("FILLET", "R")]
        [InlineData("CHAMFER", "D")]
        public void LastAtThePolylinePrompt_TakesThePolylineMadeLast(string command, string option)
        {
            CadDocument document = MetricDocument();
            AddPlate(document);
            CadCommandSession session = Session(document);

            Run(session, command, option, "5");

            if (command == "CHAMFER")
            {
                Run(session, "4");
            }

            Run(session, "P", "L");

            Assert.DoesNotContain("*Invalid selection*", session.History);
            Assert.False(session.IsRunning);
            Assert.Equal(8, All<DxfPolyline>(document.ModelSpace).Single().NumberOfVertices);
        }

        [Fact]
        public void LastAtTheFilletPolylinePrompt_OfAnObjectThatIsNoPolyline_SaysSoAndAsksAgain()
        {
            CadDocument document = MetricDocument();
            AddLine(document, 0, 0, 10, 0);
            CadCommandSession session = Session(document);

            Run(session, "FILLET", "P", "L");

            Assert.Contains("Object selected is not a 2D polyline", session.History);
            Assert.Equal("Select 2D polyline or [Radius]:", session.PromptText);
        }

        [Fact]
        public void TextAtThePolylinePrompt_IsRefusedAsAutoCadRefusesIt_NamingLast()
        {
            CadDocument document = MetricDocument();
            AddPlate(document);
            CadCommandSession session = Session(document);

            Run(session, "FILLET", "P", "foo");

            Assert.Contains("*Invalid selection*", session.History);
            Assert.Contains(
                "Expects a point or Window/Last/Crossing/BOX/Fence/WPolygon/CPolygon/Radius]:",
                session.History
            );
            Assert.Equal("Select 2D polyline or [Radius]:", session.PromptText);
        }

        [Theory]
        [InlineData("S", "Select object:")]
        [InlineData("OFF", "Select objects:")]
        public void EscAtTheSelectionOfLayerSetAndOff_GoesBackToTheLayerOptionPrompt(string option, string asked)
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);

            Run(session, "-LAYER", option, Enter);
            Assert.Equal(asked, session.PromptText);

            Run(session, Esc);
            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter an option [?/Make/Set/New/Rename/ON/OFF/", session.PromptText);
            Assert.Contains(asked + " *Cancel*", session.History);

            // The next word is a -LAYER option: M asks for the name of a new layer, as it does in AutoCAD.
            Run(session, "M");
            Assert.Equal("Enter name for new layer (becomes the current layer) <0>:", session.PromptText);
            Run(session, Esc);
            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter an option [", session.PromptText);

            Run(session, Esc);
            Assert.False(session.IsRunning);
        }

        [Fact]
        public void EscAtAnyPromptOfLayer_GoesBackToTheOptionPrompt_AndTheCurrentLayerIsToldOnce()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);

            Run(session, "-LAYER", "TR", Esc, "?", Esc, Esc);

            Assert.False(session.IsRunning);
            Assert.Single(session.History, "Current layer:  \"0\"");
            Assert.Contains("Enter transparency value (0-90): *Cancel*", session.History);
            Assert.Contains("Enter layer name(s) to list <*>: *Cancel*", session.History);
        }

        [Fact]
        public void AnUndoIsOffered_AfterAPickThatDidNotIntersectTheCuttingEdge_AndTakesItBack()
        {
            CadDocument document = MetricDocument();
            DxfLine edge = AddLine(document, 100, 100, 110, 100);
            DxfLine target = AddLine(document, 0, 0, 10, 0);
            CadCommandSession session = Session(document);

            Run(session, "TRIMEXTENDMODE", "0", "TRIM", Pick(edge), Enter);
            Assert.EndsWith("eRase]:", session.PromptText);

            Run(session, P(5, 0));
            Assert.Contains("Does not intersect with the cutting edge.", session.History);
            Assert.EndsWith("eRase/Undo]:", session.PromptText);

            Run(session, "Undo");
            Assert.Contains("Command has been completely undone.", session.History);
            Assert.EndsWith("eRase]:", session.PromptText);
            Assert.NotNull(target);
            Run(session, Esc);
        }

        [Fact]
        public void TheEightVariablesAutoCadHasAndWeLacked_AreThereWithAutoCadsStartingValues()
        {
            CadCommandSession session = Session(MetricDocument());

            Assert.Equal("100000", Lisp(session, "(getvar \"HPMAXLINES\")"));
            Assert.Equal("10000", Lisp(session, "(getvar \"HPOBJWARNING\")"));
            Assert.Equal("0", Lisp(session, "(getvar \"HPINHERIT\")"));
            Assert.Equal("0", Lisp(session, "(getvar \"BLOCKEDITLOCK\")"));
            Assert.Equal("0", Lisp(session, "(getvar \"ATTIPE\")"));
            Assert.Equal("1000", Lisp(session, "(getvar \"MAXSORT\")"));
            Assert.Equal("\"\"", Lisp(session, "(getvar \"INSNAME\")"));
            Assert.Equal("1.0", Lisp(session, "(getvar \"TRACEWID\")"));
        }

        [Theory]
        [InlineData("HPMAXLINES", "99")]
        [InlineData("HPMAXLINES", "10000001")]
        [InlineData("HPMAXLINES", "0")]
        [InlineData("HPOBJWARNING", "0")]
        public void ARangeAutoCadRefuses_IsRefusedWithCannotSetAndInvalid_AndTheValueStays(string name, string typed)
        {
            CadCommandSession session = Session(MetricDocument());
            string before = Value(session, name);

            Run(session, name, typed);

            Assert.Contains("Cannot set " + name + " to that value.", session.History);
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.False(session.IsRunning);
            Assert.Equal(before, Value(session, name));
            Assert.Equal(
                "T",
                Lisp(
                    session,
                    "(vl-catch-all-error-p (vl-catch-all-apply (quote setvar) (quote (\""
                        + name
                        + "\" "
                        + typed
                        + "))))"
                )
            );
        }

        [Theory]
        [InlineData("HPMAXLINES", "-5", "Requires an integer value.")]
        [InlineData("HPMAXLINES", "1.5", "Requires an integer value.")]
        [InlineData("HPOBJWARNING", "abc", "Requires an integer value.")]
        [InlineData("HPINHERIT", "2", "Requires 0 or 1 only.")]
        [InlineData("BLOCKEDITLOCK", "-1", "Requires 0 or 1 only.")]
        [InlineData("ATTIPE", "2", "Requires 0 or 1 only, or option keyword.")]
        [InlineData("MAXSORT", "32768", "Requires an integer between 0 and 32767.")]
        public void AWordAutoCadAsksAgainAt_IsAnsweredWithItsWords_AndTheValueIsAskedAgain(
            string name,
            string typed,
            string words
        )
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, name, typed);

            Assert.Contains(words, session.History);
            Assert.StartsWith("Enter new value for " + name + " <", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void TheValuesOfTheEightVariables_AreTakenInTheirRanges_AndTheAppOnesAreKeptByTheApp()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "HPMAXLINES", "100");
            Assert.Equal("100", Value(session, "HPMAXLINES"));
            Run(session, "HPMAXLINES", "10000000");
            Assert.Equal("10000000", Value(session, "HPMAXLINES"));
            Run(session, "HPOBJWARNING", "1");
            Assert.Equal("1", Value(session, "HPOBJWARNING"));
            Run(session, "HPINHERIT", "1", "BLOCKEDITLOCK", "1", "MAXSORT", "32767");
            Assert.Equal("1", Value(session, "HPINHERIT"));
            Assert.Equal("1", Value(session, "BLOCKEDITLOCK"));
            Assert.Equal("32767", Value(session, "MAXSORT"));

            Run(session, "ATTIPE");
            Assert.Equal("Enter new value for ATTIPE <OFF>:", session.PromptText);
            Run(session, "1");
            Assert.Equal("ON", Value(session, "ATTIPE"));
            Assert.Equal("1", Lisp(session, "(getvar \"ATTIPE\")"));

            CadVariableStorage Storage(string name) => session.Registry.FindVariable(name).Storage;
            Assert.Equal(CadVariableStorage.App, Storage("HPMAXLINES"));
            Assert.Equal(CadVariableStorage.App, Storage("ATTIPE"));
            Assert.Equal(CadVariableStorage.App, Storage("MAXSORT"));
            Assert.Equal(CadVariableStorage.NotSaved, Storage("HPOBJWARNING"));
            Assert.Equal(CadVariableStorage.NotSaved, Storage("HPINHERIT"));
            Assert.Equal(CadVariableStorage.NotSaved, Storage("BLOCKEDITLOCK"));
            Assert.Equal(CadVariableStorage.NotSaved, Storage("INSNAME"));
            Assert.Equal(CadVariableStorage.Drawing, Storage("TRACEWID"));
        }

        [Fact]
        public void Tracewid_IsTheWidthTraceStartsWith_AndTheDrawingKeepsIt()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);

            Run(session, "(setvar \"TRACEWID\" 0.5)");
            Assert.Equal(0.5, document.Database.Tracewid, 9);
            Run(session, "TRACE");
            Assert.Equal("Specify trace width <0.5000>:", session.PromptText);
            Run(session, Esc);

            document.Database.Tracewid = 2.0;
            Assert.Equal("2.0", Lisp(session, "(getvar \"TRACEWID\")"));
            Assert.Equal(
                "T",
                Lisp(session, "(vl-catch-all-error-p (vl-catch-all-apply 'setvar '(\"TRACEWID\" -1.0)))")
            );
        }

        [Fact]
        public void Insname_IsTheBlockInsertOffers_AnInsertSetsIt_AndItTakesAutoCadsNames()
        {
            CadDocument document = MetricDocument();
            var block = new DxfBlockTableRecord { Name = "B1" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5, 0, 0)));
            CadCommandSession session = Session(document);

            Run(session, "-INSERT", "B1", P(50, 50), "1", "1", "0");
            Assert.Equal("\"B1\"", Lisp(session, "(getvar \"INSNAME\")"));

            Run(session, "INSNAME");
            Assert.Equal("Enter new value for INSNAME, or . for none <\"B1\">:", session.PromptText);
            Run(session, "A*B");
            Assert.Contains("Cannot set INSNAME to that value.", session.History);
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.Equal("\"B1\"", Value(session, "INSNAME"));

            Run(session, "INSNAME", "*B2");
            Assert.Equal("\"*B2\"", Value(session, "INSNAME"));
            Run(session, "-INSERT");
            Assert.Equal("Enter block name or [?] <*B2>:", session.PromptText);
            Run(session, Esc);

            Run(session, "INSNAME", ".");
            Assert.Equal("\"\"", Lisp(session, "(getvar \"INSNAME\")"));
            Assert.Equal(
                "T",
                Lisp(session, "(vl-catch-all-error-p (vl-catch-all-apply 'setvar '(\"INSNAME\" \"a|b\")))")
            );
        }

        [Fact]
        public void EscapeAll_EndsALayerThatAnEscOnlyTookBackToItsOptionPrompt()
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "-LAYER", "S", Enter);
            Assert.Equal("Select object:", session.PromptText);

            session.EndCommands(CadEndReason.Cancel);

            Assert.False(session.IsRunning);
            Assert.Contains("Select object: *Cancel*", session.History);
        }

        [Theory]
        [InlineData("mOde")]
        [InlineData("O")]
        public void TheModeKeyword_IsNotTakenAfterTheFirstEdgeIsPicked_AsAutoCadDoesNotTakeIt(string typed)
        {
            CadDocument document = MetricDocument();
            DxfLine edge = AddLine(document, 5, -10, 5, 10);
            CadCommandSession session = Session(document);
            Run(session, "TRIMEXTENDMODE", "0", "TRIM", Pick(edge));
            Assert.Equal("Select objects:", session.PromptText);

            Run(session, typed);

            Assert.DoesNotContain("Enter a trim mode option [Quick/Standard] <Standard>:", session.History);
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void EscWhereARoutineWaitsAtPauseInLayer_CancelsTheRoutine_AndIsNotTakenBackToTheOptionPrompt()
        {
            CadDocument document = MetricDocument();
            CadCommandSession session = Session(document);

            Run(session, "(command \"-LAYER\" \"S\" pause \"M\" \"PX\" \"\")");
            Assert.True(session.IsRunning);
            Assert.Equal("Enter layer name to make current or <select object>:", session.PromptText);

            Run(session, Esc);

            Assert.False(session.IsRunning);
            Assert.False(document.Database.LayerTable.Has("PX"));
            Assert.Contains(session.History, l => l.Contains("Function cancelled"));
        }

        [Fact]
        public void ALoopOfCommandLayerPause_IsStoppedByEsc_AndByEscapeAll()
        {
            foreach (bool all in new[] { false, true })
            {
                CadCommandSession session = Session(MetricDocument());
                Run(session, "(while t (command \"-LAYER\" \"S\" pause \"\"))");
                Assert.True(session.IsRunning);

                if (all)
                {
                    session.EndCommands(CadEndReason.Cancel);
                }
                else
                {
                    Run(session, Esc);
                }

                Assert.False(session.IsRunning);
                Assert.False(session.IsLispWaiting);
            }
        }

        [Theory]
        [InlineData(false, "Specify first corner:")]
        [InlineData(true, "Specify opposite corner:")]
        public void EscAtACornerOfAWindowInLayerOff_GoesBackToTheOptionPrompt(bool afterFirstCorner, string asked)
        {
            CadCommandSession session = Session(MetricDocument());

            Run(session, "-LAYER", "OFF", Enter, "W");

            if (afterFirstCorner)
            {
                Run(session, P(0, 0));
            }

            Assert.Equal(asked, session.PromptText);

            Run(session, Esc);

            Assert.True(session.IsRunning);
            Assert.StartsWith("Enter an option [?/Make/Set/New/Rename/ON/OFF/", session.PromptText);
            Assert.Contains(asked + " *Cancel*", session.History);

            Run(session, Esc);
            Assert.False(session.IsRunning);
        }
    }
}
