using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Core transparency of INPUTSEARCHOPTIONS and -INPUTSEARCHOPTIONS (and its alias AUTOCOMPLETEMODE) inside another command.
    /// </summary>
    public sealed class TransparentInputSearchOptionsTests
    {
        private static CadCommandSession LineWithInputSearchCommands(out List<string> ran)
        {
            var calls = new List<string>();
            ran = calls;
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.Registry.Add(new CadCommand("INPUTSEARCHOPTIONS", c =>
                {
                    calls.Add("INPUTSEARCHOPTIONS");
                    return Enumerable.Empty<CadPrompt>();
                }));
            session.Registry.Add(new CadCommand("-INPUTSEARCHOPTIONS", c =>
                {
                    calls.Add("-INPUTSEARCHOPTIONS");
                    return new[] { CadPrompt.ForKeyword("Enter an input search Option", new[] { "Delay" }) };
                }));
            return Run(session, "LINE", P(0, 0));
        }

        [Fact]
        public void InputSearchOptionsAndTypedForm_TypedDuringLine_RunTransparentlyAndResumeLine()
        {
            CadCommandSession session = LineWithInputSearchCommands(out List<string> ran);

            Run(session, "'INPUTSEARCHOPTIONS");
            Assert.DoesNotContain("** That command may not be invoked transparently **", session.History);
            Assert.False(session.IsTransparent);
            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal("Resuming LINE command.", session.History.Last());
            Assert.Equal("Specify next point or [Undo]:", session.PromptText);

            Run(session, "'-INPUTSEARCHOPTIONS");
            Assert.True(session.IsTransparent);
            Assert.Equal("-INPUTSEARCHOPTIONS", session.Current.Name);
            Assert.StartsWith(">>Enter an input search Option", session.PromptText, StringComparison.Ordinal);
            Run(session, Enter);
            Assert.False(session.IsTransparent);
            Assert.Equal("LINE", session.Current.Name);
            Assert.Equal("Resuming LINE command.", session.History.Last());

            Run(session, "'AUTOCOMPLETEMODE");
            Assert.True(session.IsTransparent);
            Assert.Equal("-INPUTSEARCHOPTIONS", session.Current.Name);
            Run(session, Enter);
            Assert.False(session.IsTransparent);
            Assert.Equal("LINE", session.Current.Name);

            Assert.Equal(new[] { "INPUTSEARCHOPTIONS", "-INPUTSEARCHOPTIONS", "-INPUTSEARCHOPTIONS" }, ran);
        }
    }
}
