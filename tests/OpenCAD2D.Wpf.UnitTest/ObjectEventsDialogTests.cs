using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The object events of a document (EV-2) for the edit of a dialog command of the window: the Replace of FIND changes a text
    /// while the command FIND is running, so its <see cref="CadDocument.ObjectModified"/> falls between the command's
    /// <see cref="CadCommandSession.CommandWillStart"/> and <see cref="CadCommandSession.CommandEnded"/>, which the guide says
    /// of an edit a command makes. The dialog is driven through its view model, with no window shown.
    /// </summary>
    public sealed class ObjectEventsDialogTests
    {
        [Fact]
        public void TheReplaceOfFind_RaisesObjectModifiedInsideTheCommandFind()
        {
            var model = new MainViewModel();
            var document = CadDocument.From(new DxfDatabase("AC1027"), "ev2.dxf");
            model.OpenDocument(document);
            model.Execute("TEXT");
            model.Execute("0,0");
            model.Execute("2.5");
            model.Execute("0");
            model.Execute("AA");
            model.Execute(string.Empty);
            string handle = document.ModelSpace.Block.OfType<DxfDBText>().Single().Handle;
            var log = new List<string>();
            model.Session.CommandWillStart += (s, e) => log.Add("WillStart:" + e.GlobalCommandName);
            model.Session.CommandEnded += (s, e) => log.Add("Ended:" + e.GlobalCommandName);
            document.ObjectModified += (s, e) => log.Add("Modified:" + e.Handle + ":" + e.Cause);
            model.ShowFindReplace = dialog =>
            {
                dialog.FindWhat = "AA";
                dialog.ReplaceWith = "BB";
                Assert.True(dialog.Replace().Succeeded);
            };

            model.Execute("FIND");

            Assert.Equal(new[] { "WillStart:FIND", "Modified:" + handle + ":Edit", "Ended:FIND" }, log);
        }
    }
}
