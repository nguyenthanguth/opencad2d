using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package ms1, four points measured in AutoCAD 2021 (accoreconsole, <c>.claude/scratch/ms1/MEASURE.md</c>): SELECT Multiple
    /// with two points on nothing, MLEADERSCALE while the current multileader style is modified, and the Annotative
    /// multileader style of a new drawing.
    /// </summary>
    public sealed class Ms1AcadMeasuresTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadDocument Lines()
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 5, 0), new GeoPoint3(10, 5, 0)));
            db.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(20, 0, 0), new GeoVector3(0, 0, 1), 3.0));
            return CadDocument.From(db, "lines.dxf");
        }

        // SELECT, Multiple ---------------------------------------------------------------------------------------------------

        [Theory]
        [InlineData("-3,-2")]
        [InlineData("12,8")]
        public void SelectMultiple_TwoPointsOnNothing_AreTwoMisses_AndNoWindow(string second)
        {
            // AutoCAD 2021 (ms1 m1b, cases 1 and 2): with M the points are gathered unlit, with no "Specify opposite corner:", and at
            // Enter both are misses ("0 found"), also where 12,8 and -4,-4 would hold two lines in a window.
            CadDocument document = Lines();
            CadCommandSession session = Session(document);

            Run(session, "SELECT", "M", "-4,-4", second, Enter);

            Assert.DoesNotContain(session.History, line => line.Contains("Specify opposite corner"));
            Assert.Contains("0 found", session.History.Select(line => line.Trim()));
            Assert.True(session.IsRunning);
            Assert.Equal("Select objects:", session.Prompt.Text);

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal(0, document.Selection.Count);
        }

        [Fact]
        public void SelectMultiple_TwoMissesAndAnObject_TakesTheObjectAlone()
        {
            // AutoCAD 2021 (ms1 m1b, case 4): "3 selected, 1 found", the two lines are not taken by a window.
            CadDocument document = Lines();
            CadCommandSession session = Session(document);

            Run(session, "SELECT", "M", "-4,-4", "12,8", "5,0", Enter);

            Assert.Contains("3 selected, 1 found", session.History.Select(line => line.Trim()));
            Run(session, Enter);
            Assert.Equal(1, document.Selection.Count);
        }

        // MLEADERSCALE and the current multileader style ----------------------------------------------------------------------

        private static CadDocument WithStyleOfFive()
        {
            CadDocument document = BlankWithMLeaderStyle();
            Assert.True(CadMLeaderStyleEditor.Add(document, "Five", "Standard").Succeeded);
            var five = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(document.Database, "Five"));
            five.Scale = 5;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Five", five).Succeeded);
            return document;
        }

        private static void Modify(CadDocument document, string name, Action<CadMLeaderStyleSettings> change)
        {
            var settings = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(document.Database, name));
            change(settings);
            Assert.True(CadMLeaderStyleEditor.Apply(document, name, settings).Succeeded);
        }

        /// <summary>What MLEADERSCALE says at its prompt: the default in the angle brackets.</summary>
        private static string Variable(CadCommandSession session)
        {
            Run(session, "MLEADERSCALE");
            string prompt = session.Prompt.Text;
            Run(session, Esc);
            Assert.False(session.IsRunning);
            return prompt.Substring(prompt.IndexOf('<') + 1).TrimEnd(':', '>');
        }

        [Fact]
        public void ModifyingTheScaleOfTheCurrentStyle_LeavesMLeaderscaleAsItIs_AsAutoCadDoes()
        {
            // AutoCAD 2021 (ms1 m3c W1, m3e A1 through the .NET API too): a new scale (142) of the current style leaves MLEADERSCALE
            // where it was; only making the style current again gives it the style's scale (m3b V3).
            CadDocument document = WithStyleOfFive();
            CadCommandSession session = Session(document);
            Run(session, "CMLEADERSTYLE", "Five");
            Run(session, "MLEADERSCALE", "2");
            Assert.Equal(2.0, document.Database.MLeaderscale);

            Modify(document, "Five", s => s.Scale = 3.0);

            Assert.Equal(2.0, document.Database.MLeaderscale);
            Assert.Equal("2.0000", Variable(session));
            Assert.Equal(3.0, CadMLeaderStyleEditor.Find(document.Database, "Five").Scale);

            Run(session, "CMLEADERSTYLE", "Five");
            Assert.Equal(3.0, document.Database.MLeaderscale);
        }

        [Fact]
        public void MakingTheCurrentStyleAnnotative_ReadsNought_AndKeepsWhatWasSet_ForWhenItIsNotAnnotativeAgain()
        {
            // AutoCAD 2021 (ms1 m3c W2-W6, m3e A5-A7): the variable reads 0 while the current style is annotative, at once; what it
            // held (2.5, not the style's 5) comes back when the style is no longer annotative; the file keeps that value (m3f).
            CadDocument document = WithStyleOfFive();
            CadCommandSession session = Session(document);
            Run(session, "CMLEADERSTYLE", "Five");
            Run(session, "MLEADERSCALE", "2.5");

            Modify(document, "Five", s => s.Annotative = true);
            Assert.Equal(0.0, CadMLeaderStyleEditor.ScaleVariable(document.Database));
            Assert.Equal(2.5, document.Database.MLeaderscale);

            Modify(document, "Five", s => s.Annotative = false);
            Assert.Equal(2.5, CadMLeaderStyleEditor.ScaleVariable(document.Database));

            // One undo step each: annotative again, then the first Modify undone too.
            Assert.True(document.Undo());
            Assert.Equal(0.0, CadMLeaderStyleEditor.ScaleVariable(document.Database));
            Assert.True(document.Undo());
            Assert.Equal(2.5, CadMLeaderStyleEditor.ScaleVariable(document.Database));
        }

        [Fact]
        public void AnAnnotativeStyleMadeCurrent_ReadsNought_AndGivesItsScaleOnceItIsNotAnnotative()
        {
            // AutoCAD 2021 (ms1 m3d Z1-Z4): Set Current of an annotative style of scale 7 reads 0, whatever its scale later
            // becomes while annotative (8 changes nothing), and ticking Annotative off gives 7, the scale it had when made current.
            CadDocument document = WithStyleOfFive();
            Modify(document, "Five", s => s.Annotative = true);
            Modify(document, "Five", s => s.Scale = 7.0);
            CadCommandSession session = Session(document);
            Run(session, "MLEADERSCALE", "2.5");

            Run(session, "CMLEADERSTYLE", "Five");
            Assert.Equal("0.0000", Variable(session));
            Assert.Equal(7.0, document.Database.MLeaderscale);

            Modify(document, "Five", s => s.Scale = 8.0);
            Modify(document, "Five", s => s.Annotative = false);
            Assert.Equal("7.0000", Variable(session));
        }

        [Fact]
        public void WhileTheCurrentStyleIsAnnotative_MLeaderscaleTakesNoughtOnly()
        {
            // AutoCAD 2021 (ms1 m3g G1, m3h H1-H4): 3 is "Cannot set MLEADERSCALE to that value." and *Invalid*, 0 is taken and
            // changes nothing (4 is there again at H5), and (setvar) of 6 is rejected.
            CadDocument document = WithStyleOfFive();
            CadCommandSession session = Session(document);
            Run(session, "CMLEADERSTYLE", "Five");
            Run(session, "MLEADERSCALE", "4");
            Modify(document, "Five", s => s.Annotative = true);

            Run(session, "MLEADERSCALE", "3");
            Assert.False(session.IsRunning);
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.Equal("Cannot set MLEADERSCALE to that value.", session.History[session.History.Count - 2]);
            Assert.Equal(4.0, document.Database.MLeaderscale);

            Run(session, "MLEADERSCALE", "0");
            Assert.False(session.IsRunning);
            Assert.NotEqual("*Invalid*", session.History.Last());
            Assert.Equal(4.0, document.Database.MLeaderscale);

            Run(session, "(setvar \"MLEADERSCALE\" 6.0)");
            Assert.Equal(4.0, document.Database.MLeaderscale);

            Modify(document, "Five", s => s.Annotative = false);
            Run(session, "MLEADERSCALE", "3");
            Assert.Equal(3.0, document.Database.MLeaderscale);
        }

        // the Annotative multileader style of a new drawing ------------------------------------------------------------------

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ANewDrawing_HasTheAnnotativeMultileaderStyle_BesideStandard_AsAcadDwtAndAcadisoDwtHaveIt(
            bool metric
        )
        {
            // AutoCAD 2021 (ms1 t4, acadiso.dwt and acad.dwt saved as DXF): ACAD_MLEADERSTYLE holds Annotative and Standard, the
            // same values, Annotative with group 296 = 1 (annotative) and a scale of 1; Standard stays the current style.
            DxfDatabase database = metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial();
            DxfMLeaderStyle standard = CadMLeaderStyleEditor.Find(database, "Standard");
            DxfMLeaderStyle annotative = CadMLeaderStyleEditor.Find(database, "Annotative");

            Assert.NotNull(annotative);
            Assert.Equal(DxfAnnotativeStates.True, annotative.Annotative);
            Assert.Equal(DxfAnnotativeStates.False, standard.Annotative);
            Assert.Equal(1.0, annotative.Scale);
            Assert.Equal(standard.ArrowSize, annotative.ArrowSize);
            Assert.Equal(standard.TextHeight, annotative.TextHeight);
            Assert.Equal(standard.LandingGap, annotative.LandingGap);
            Assert.Equal(standard.DoglegLength, annotative.DoglegLength);
            Assert.Equal(standard.BreakSize, annotative.BreakSize);
            Assert.Equal(standard.TextStyle, annotative.TextStyle);
            Assert.Equal(
                standard.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader),
                annotative.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
            );
            Assert.Equal("Standard", CadMLeaderStyleEditor.Current(database));
            Assert.Equal(metric ? 4.0 : 0.18, annotative.TextHeight, 9);

            DxfDatabase again = DxfDatabase.Parse(database.ToText());
            Assert.Equal(DxfAnnotativeStates.True, CadMLeaderStyleEditor.Find(again, "Annotative").Annotative);
            Assert.Equal(
                new[] { "Annotative", "Standard" },
                CadMLeaderStyleEditor.Styles(again).OrderBy(n => n, StringComparer.Ordinal)
            );
        }

        [Fact]
        public void TheAnnotativeStyleOfANewDrawing_IsPurgedAsAutoCadPurgesIt_AndStandardStays()
        {
            // AutoCAD 2021 (ms1 m4a): -PURGE All on a new drawing says Deleting multileader style "Annotative". and keeps Standard.
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");
            CadCommandSession session = Run(Session(document), "-PURGE", "All", "*", "No");

            Assert.False(session.IsRunning);
            Assert.Contains("Deleting multileader style \"Annotative\".", session.History.Select(l => l.Trim()));
            Assert.Null(CadMLeaderStyleEditor.Find(document.Database, "Annotative"));
            Assert.NotNull(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
        }

        [Fact]
        public void MakingAnnotativeCurrentInANewDrawing_ReadsNought_AndStandardAgainGivesItsScale()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");
            CadCommandSession session = Session(document);

            Run(session, "CMLEADERSTYLE", "Annotative");
            Assert.Equal("0.0000", Variable(session));
            Run(session, "CMLEADERSTYLE", "Standard");
            Assert.Equal("1.0000", Variable(session));
        }
    }
}
