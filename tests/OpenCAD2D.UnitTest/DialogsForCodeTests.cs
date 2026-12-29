using System;
using System.Collections.Generic;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dialog is shown to the user at the screen alone: a routine, a script, a program (Remote, a Python tool, MCP) and a
    /// command nested in a tool's ask on the command line, as AutoCAD 2021's scripts and (command) do.
    /// </summary>
    public class DialogsForCodeTests
    {
        public static IEnumerable<object[]> Commands() =>
            Each(
                "PURGE",
                "LAYER",
                "LINETYPE",
                "COLOR",
                "STYLE",
                "DIMSTYLE",
                "UNITS",
                "BLOCK",
                "INSERT",
                "WBLOCK",
                "RENAME",
                "VPORTS",
                "VIEW",
                "TABLE",
                "PLOT",
                "XATTACH",
                "SCALELISTEDIT"
            );

        private static IEnumerable<object[]> Each(params string[] names)
        {
            foreach (string name in names)
            {
                yield return new object[] { name };
            }
        }

        // A window that answers every request, noting what it was asked to show.
        private static CadCommandSession Window(List<string> shown)
        {
            CadCommandSession session = Session(Blank());
            session.UiRequested += (sender, e) =>
            {
                if (e.Name != "GETFILED")
                {
                    shown.Add(e.Name);
                    e.Handled = true;
                }
            };
            return session;
        }

        [Theory]
        [MemberData(nameof(Commands))]
        public void TypedByTheUser_ShowsItsDialog(string name)
        {
            var shown = new List<string>();

            Window(shown).Feed(name);

            Assert.Contains(name, shown);
        }

        [Theory]
        [MemberData(nameof(Commands))]
        public void FedByAProgram_ShowsNoDialog(string name)
        {
            var shown = new List<string>();
            CadCommandSession session = Window(shown);

            session.FeedForProgram(() => session.Feed(name));

            Assert.DoesNotContain(name, shown);
        }

        [Theory]
        [MemberData(nameof(Commands))]
        public void ReadFromAScript_ShowsNoDialog(string name)
        {
            var shown = new List<string>();
            CadCommandSession session = Window(shown);
            string file = Path.Combine(Path.GetTempPath(), "dialogs-" + Guid.NewGuid().ToString("N") + ".scr");
            File.WriteAllText(file, name + "\n");

            try
            {
                Run(session, "FILEDIA", "0", "SCRIPT", file);
            }
            finally
            {
                File.Delete(file);
            }

            Assert.DoesNotContain(name, shown);
        }

        [Theory]
        [MemberData(nameof(Commands))]
        public void RunByARoutine_ShowsNoDialog(string name)
        {
            var shown = new List<string>();

            Run(Window(shown), "(command \"_." + name + "\")");

            Assert.DoesNotContain(name, shown);
        }

        [Theory]
        [MemberData(nameof(Commands))]
        public void NestedInAToolsCommand_ShowsNoDialog(string name)
        {
            var shown = new List<string>();
            CadCommandSession session = Window(shown);
            session.Feed("LINE");

            Assert.True(session.BeginNested(session.Current, session.Registry.Find(name)));

            Assert.DoesNotContain(name, shown);
        }

        // A file dialog too: the nested command asks its first prompt before anything feeds it.
        [Theory]
        [InlineData("PNGOUT")]
        [InlineData("SAVEAS")]
        public void NestedInAToolsCommand_ShowsNoFileDialog(string name)
        {
            var shown = new List<string>();
            CadCommandSession session = Window(shown);
            session.Feed("LINE");

            Assert.True(session.BeginNested(session.Current, session.Registry.Find(name)));

            Assert.Empty(shown);
        }

        // AUTOCONSTRAIN's Settings has no prompts of its own: a routine is told, as by CONSTRAINTSETTINGS, not left to guess.
        [Fact]
        public void SettingsOfAutoConstrain_RunByARoutine_SaysWhyNoDialogShows()
        {
            var shown = new List<string>();
            CadCommandSession session = Window(shown);

            Run(session, "(command \"_.AUTOCONSTRAIN\" \"_Settings\")");

            Assert.DoesNotContain("CONSTRAINTSETTINGS", shown);
            Assert.Contains("The Constraint Settings dialog needs the window.", session.History);
        }

        // MVIEW NAmed gives the viewport the view's target and twist, as -VIEW Restore in a viewport and AutoCAD 2021 do.
        [Fact]
        public void MViewNamed_TakesTheViewsTargetAndTwist()
        {
            CadDocument document = Blank();
            document.Database.ViewTable.Add(
                new DxfViewTableRecord
                {
                    Name = "Turned",
                    CenterPoint = new GeoPoint2(40.0, 30.0),
                    Height = 50.0,
                    Width = 100.0,
                    Target = new GeoPoint3(100.0, 50.0, 0.0),
                    ViewTwist = Math.PI / 6.0,
                }
            );
            CadCommandSession session = Session(document);

            Run(session, "TILEMODE", "0", "MVIEW", "NAmed", "Turned", new GeoPoint2(100.0, 100.0));

            DxfViewport made = null;

            foreach (DxfViewport viewport in document.CurrentSpace.Layout.GetViewports())
            {
                made = viewport.Number != 1 ? viewport : made;
            }

            Assert.NotNull(made);
            Assert.Equal(100.0, made.ViewTarget.X, 6);
            Assert.Equal(50.0, made.ViewTarget.Y, 6);
            Assert.Equal(Math.PI / 6.0, made.TwistAngle, 6);
            Assert.Equal(40.0, made.ViewCenter.X, 6);
            Assert.Equal(30.0, made.ViewCenter.Y, 6);
        }
    }
}
