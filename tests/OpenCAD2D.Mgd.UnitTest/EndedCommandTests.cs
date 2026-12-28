using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>A tool that fails, is stopped, or goes on after its command or its drawing has ended.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EndedCommandTests : Drawings
    {
        // A command of plain code, as a tool's is: ToolRun keeps its run with it.
        private void CodeCommand(Action code)
        {
            System.Exception failure = null;
            Session.Start(new CadCommand("CODE", context => CadCodeRun.Body(context, () =>
                    {
                        try
                        {
                            code();
                        }
                        catch (System.Exception thrown)
                        {
                            failure = thrown;
                        }
                    })));
            Assert.Null(failure);
        }

        private static void Draw(Database db, Transaction tr, double y)
        {
            var line = NewLine(y);
            Space(tr, db, OpenMode.ForWrite).AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        private double[] Drawn() =>
            Document
                .Database.ModelSpace.OfType<GeometryHelper.Dxf.DxfLine>()
                .Where(l => !l.IsErased)
                .Select(l => l.StartPoint.Y)
                .ToArray();

        private static void Refused(Action call) =>
            Assert.Equal(ErrorStatus.NotOpenForWrite, Assert.Throws<Exception>(call).ErrorStatus);

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AToolThatThrowsOrIsStopped_KeepsWhatItCommitted_AndItsOpenTransactionsAreAborted(bool stopped)
        {
            CodeCommand(() =>
            {
                // Open since before the tool: not the tool's to abort.
                using Transaction before = Db.TransactionManager.StartTransaction();
                Draw(Db, before, 0);

                try
                {
                    ToolRun.Run(() =>
                    {
                        Append(Db, NewLine(1));
                        Transaction open = Db.TransactionManager.StartTransaction();
                        Draw(Db, open, 2);
                        Append(Db, NewLine(3));
                        Draw(Db, Db.TransactionManager.StartTransaction(), 4);
                        throw stopped ? new OperationCanceledException() : new InvalidOperationException("boom");
                    });
                }
                catch (System.Exception thrown)
                    when (thrown is OperationCanceledException || thrown is InvalidOperationException) { }

                Assert.Equal(1, Db.TransactionManager.NumberOfActiveTransactions);
                Assert.Equal(new double[] { 0, 1 }, Drawn());
                before.Commit();
            });

            Assert.True(Document.Undo());
            Assert.Empty(Drawn());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CommitAbortAndWrites_AfterTheCommandOrTheDrawingEnded_AreRefused_AndWriteNothing(bool closed)
        {
            ObjectId kept = Append(Db, NewLine(0));

            CodeCommand(() =>
                ToolRun.Run(() =>
                {
                    Transaction tr = Db.TransactionManager.StartTransaction();
                    var line = (Line)tr.GetObject(kept, OpenMode.ForWrite);
                    var space = Space(tr, Db, OpenMode.ForWrite);
                    Draw(Db, tr, 1);

                    if (closed)
                    {
                        Db.Closed();
                    }
                    else
                    {
                        ToolRun.Current.End();
                    }

                    byte[] then = State();
                    Refused(() => line.ColorIndex = 1);
                    Refused(() => line.Erase());
                    Refused(() => space.AppendEntity(NewLine(2)));
                    Refused(() => Db.Clayer = Db.LayerZero);
                    Refused(() => tr.GetObject(kept, OpenMode.ForRead));
                    Refused(() => tr.Commit());
                    Refused(() => tr.Abort());
                    tr.Dispose();

                    // What the code starts after it reads, and writes nothing either.
                    using (Transaction after = Db.TransactionManager.StartTransaction())
                    {
                        var again = (Line)after.GetObject(kept, OpenMode.ForWrite);
                        Assert.Equal(10.0, again.Length);
                        Refused(() => again.ColorIndex = 1);
                        after.Commit();
                    }

                    Assert.Equal(then, State());

                    // A drawing of the tool's own, opened in the background, is written still.
                    using (var side = new Database(true, true))
                    {
                        Assert.False(Append(side, NewLine(3)).IsNull);
                    }

                    Assert.Equal(0, Db.TransactionManager.NumberOfActiveTransactions);
                })
            );

            if (!closed)
            {
                Assert.Equal(new double[] { 0 }, Drawn());
                Change(Db, kept, l => l.ColorIndex = 2);
                Assert.Equal(2, Line(Db, kept).ColorIndex);
            }
        }
    }
}
