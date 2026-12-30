using System;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Hosting;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What a tool sets as <c>WorkingDatabase</c> and for how long it holds, as AutoCAD 2021 was measured: until the
    /// command that set it ends, the commands it runs inside it included, and not past another drawing made current.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class WorkingDatabaseTests
    {
        private static HeadlessDrawing Drawing()
        {
            var drawing = new HeadlessDrawing();
            drawing.Load(typeof(SampleTool.Working).Assembly);
            return drawing;
        }

        [Fact]
        public void A_command_starts_with_its_own_drawing_after_one_that_left_another()
        {
            using HeadlessDrawing drawing = Drawing();

            Assert.Contains("leaves=side.", drawing.Run("WDLEAVE"));
            Assert.Contains("reads=document.", drawing.Run("WDREAD"));
        }

        [Fact]
        public void A_tool_that_set_it_back_in_one_drawing_leaves_a_command_in_another_its_own()
        {
            using HeadlessDrawing first = Drawing();
            using HeadlessDrawing second = Drawing();

            first.Run("WDRESTORE");

            Assert.Contains("reads=document.", second.Run("WDREAD"));
        }

        [Fact]
        public void A_lisp_function_starts_with_its_own_drawing()
        {
            using HeadlessDrawing drawing = Drawing();

            drawing.Run("(wdleave)");

            Assert.Contains("lisp=document.", drawing.Run("(wdread)"));
        }

        [Fact]
        public void A_command_run_inside_another_finds_what_the_outer_one_set()
        {
            using HeadlessDrawing drawing = Drawing();

            string said = drawing.Run("WDNEST");

            Assert.Contains("reads=side.", said);
            Assert.Contains("outer=side.", said);
            Assert.Contains("after=side.", said);
            Assert.Contains("reads=document.", drawing.Run("WDREAD"));
        }

        [Fact]
        public void A_command_that_waits_keeps_its_own_while_another_drawing_runs_one()
        {
            using HeadlessDrawing first = Drawing();
            using HeadlessDrawing second = Drawing();

            first.Run("WDWAIT");

            Assert.Contains("reads=document.", second.Run("WDREAD"));
            Assert.Contains("waited=side.", first.Run("x"));
        }

        [Fact]
        public void A_thread_of_the_tool_finds_what_its_command_set()
        {
            using HeadlessDrawing drawing = Drawing();

            Assert.Contains("thread=side.", drawing.Run("WDTHREAD"));
        }

        [Fact]
        public void Another_drawing_made_current_takes_back_what_was_set()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1032"));
            var session = new CadCommandSession(document);
            var host = new ApplicationDocumentTests.FakeHost(session);
            var documents = new CadDocuments(host, null) { ReadOnlyOpener = host.Read };
            session.Documents = documents;
            CadCodeHost.ActiveSession = () => host.SessionOf(host.ActiveDocument);
            CadCodeHost.Documents = () => documents;
            using var side = new Database(true, true);

            try
            {
                MgdHost.Register();
                HostApplicationServices.WorkingDatabase = side;
                Assert.Same(side, HostApplicationServices.WorkingDatabase);

                CadDocument other = documents.Add();
                documents.RaiseActivated(other);
                Assert.Same(Database.Of(other), HostApplicationServices.WorkingDatabase);

                documents.Active = document;
                documents.RaiseActivated(document);
                Assert.Same(Database.Of(document), HostApplicationServices.WorkingDatabase);
            }
            finally
            {
                HostApplicationServices.WorkingDatabase = null;
                CadCodeHost.ActiveSession = null;
                CadCodeHost.Documents = null;
            }
        }

        [Fact]
        public void Outside_a_command_what_is_set_is_what_is_got()
        {
            using var side = new Database(true, true);

            try
            {
                HostApplicationServices.WorkingDatabase = side;
                Assert.Same(side, HostApplicationServices.WorkingDatabase);
            }
            finally
            {
                HostApplicationServices.WorkingDatabase = null;
            }
        }
    }
}
