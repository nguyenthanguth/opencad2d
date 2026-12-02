using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// <see cref="CadRemoteDocument.Copy{T}(IEnumerable{T}, IEnumerable{GeoVector2})"/>, which makes the copies of several
    /// displacements in one commit, and the <c>ignoreSelection</c> flag of a typed command, which starts it with none of the
    /// user's selection implied. The drawing: two lines on layer 0, (0, 0) to (100, 0) and (0, 10) to (100, 10), and a third,
    /// (0, 20) to (100, 20), which the user has selected.
    /// </summary>
    public class RemoteCopyManyTests
    {
        private sealed class Scene : IDisposable
        {
            private readonly Harness _harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            public readonly CadRemoteDocument Remote;
            public readonly string[] Handles;

            public Scene()
            {
                var db = new DxfDatabase("AC1027");
                var handles = new List<string>();

                for (int i = 0; i < 3; i++)
                {
                    var line = new DxfLine(new GeoPoint3(0, 10 * i, 0), new GeoPoint3(100, 10 * i, 0));
                    db.ModelSpace.AppendEntity(line);
                    handles.Add(line.Handle);
                }

                Handles = handles.ToArray();
                Document = Host.Add(CadDocument.From(db, "A-101.dxf"));
                _harness.Serve(Host);
                Remote = _harness.Connect().Documents.Single();
            }

            public int Lines => Host.OnAppThread(() => Document.Database.ModelSpace.OfType<DxfLine>().Count());

            public void Dispose() => _harness.Dispose();
        }

        private static readonly GeoVector2[] Two = { new GeoVector2(0, 100), new GeoVector2(0, 200) };

        [Fact]
        public void CopyOfSeveralDisplacements_GivesTheCopiesOfTheFirstThenTheSecond_AsOneUndoStep()
        {
            using (var scene = new Scene())
            {
                var first = (DxfLine)scene.Remote.GetObject(scene.Handles[0]);
                var second = (DxfLine)scene.Remote.GetObject(scene.Handles[1]);

                IReadOnlyList<DxfLine> copies = scene.Remote.Copy(new[] { first, second }, Two);

                Assert.Equal(4, copies.Count);
                Assert.Equal(new[] { 100.0, 110.0, 200.0, 210.0 }, copies.Select(c => Math.Round(c.StartPoint.Y, 6)));
                Assert.Equal(
                    4,
                    copies.Select(scene.Remote.HandleOf).Distinct(StringComparer.OrdinalIgnoreCase).Count()
                );
                Assert.DoesNotContain(scene.Handles[0], copies.Select(scene.Remote.HandleOf));
                Assert.Equal(7, scene.Lines);
                Assert.Equal("REMOTE", scene.Host.OnAppThread(() => scene.Document.NextUndo.Name));

                // One undo takes all four back.
                Assert.True(scene.Host.OnAppThread(() => scene.Document.Undo()));
                Assert.Equal(3, scene.Lines);
            }
        }

        [Fact]
        public void CopyOfSeveralDisplacements_WithTheQueuedChanges_IsOneCommit()
        {
            using (var scene = new Scene())
            {
                var first = (DxfLine)scene.Remote.GetObject(scene.Handles[0]);
                scene.Remote.Insert(new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(10, 500, 0)));

                IReadOnlyList<DxfLine> copies = scene.Remote.Copy(new[] { first }, Two);

                Assert.Equal(2, copies.Count);
                Assert.Equal(6, scene.Lines);
                Assert.True(scene.Host.OnAppThread(() => scene.Document.Undo()));
                Assert.Equal(3, scene.Lines);
            }
        }

        [Fact]
        public void CopyOfNoDisplacements_MakesNoCopyAndSendsNothing()
        {
            using (var scene = new Scene())
            {
                var first = (DxfLine)scene.Remote.GetObject(scene.Handles[0]);
                scene.Remote.Insert(new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(10, 500, 0)));

                IReadOnlyList<DxfLine> copies = scene.Remote.Copy(new[] { first }, new GeoVector2[0]);

                Assert.Empty(copies);
                Assert.Equal(3, scene.Lines);
                Assert.Single(scene.Remote.CommitChanges());
                Assert.Equal(4, scene.Lines);
            }
        }

        [Fact]
        public void CopyOfSeveralDisplacements_RefusesWhatTheSingleCopyRefuses_AndAppliesNothing()
        {
            using (var scene = new Scene())
            {
                var first = (DxfLine)scene.Remote.GetObject(scene.Handles[0]);

                Assert.Throws<ArgumentNullException>(() =>
                    scene.Remote.Copy(new[] { first }, (IEnumerable<GeoVector2>)null)
                );
                Assert.Throws<ArgumentNullException>(() => scene.Remote.Copy((IEnumerable<DxfLine>)null, Two));
                Assert.Throws<ArgumentOutOfRangeException>(() =>
                    scene.Remote.Copy(new[] { first }, new[] { new GeoVector2(0, 1), new GeoVector2(double.NaN, 0) })
                );
                Assert.Throws<ArgumentException>(() => scene.Remote.Copy(new[] { new DxfLine() }, Two));
                Assert.Equal(3, scene.Lines);

                // A copy of an object another commit erased is refused whole: not even the first displacement is made.
                scene.Remote.Delete(scene.Handles[0]);
                scene.Remote.CommitChanges();
                Assert.Throws<CadRemoteException>(() => scene.Remote.Copy(new[] { first }, Two));
                Assert.Equal(2, scene.Lines);
            }
        }

        [Fact]
        public void ATypedCommandWithIgnoreSelection_AsksForItsObjects_AndLeavesTheUsersSelection()
        {
            using (var scene = new Scene())
            {
                scene.Remote.Select(new[] { scene.Handles[2] });

                CadRemoteTyped sent = scene.Remote.TypeScript("COPY\n", false, true);

                Assert.False(sent.Completed);
                Assert.DoesNotContain(sent.Output, l => l.Contains("1 found"));
                Assert.Contains(sent.Output, l => l.Contains("Select objects"));

                // The objects are answered by handle; the command ends, and the user's line is still selected.
                CadRemoteFeed fed = scene.Remote.FeedSelection(new[] { scene.Handles[0] });
                Assert.True(fed.Taken);
                CadRemoteTyped rest = scene.Remote.TypeScript("\n0,0\n0,100\n\n", true, true);
                Assert.True(rest.Completed, string.Join(" | ", rest.Output));
                Assert.Equal(4, scene.Lines);
                Assert.Equal(
                    scene.Handles[2],
                    scene.Host.OnAppThread(() => scene.Document.Selection.Handles.Single()),
                    ignoreCase: true
                );
            }
        }

        [Fact]
        public void ATypedCommandWithoutIgnoreSelection_TakesTheUsersSelection_AsItAlwaysDid()
        {
            using (var scene = new Scene())
            {
                scene.Remote.Select(new[] { scene.Handles[2] });

                CadRemoteTyped sent = scene.Remote.TypeScript("COPY\n", false);

                Assert.False(sent.Completed);
                Assert.Contains(sent.Output, l => l.Contains("1 found"));
                scene.Remote.SendCommand("\u001b", TimeSpan.Zero);
            }
        }

        [Fact]
        public void TheFeaturesOfTheApp_NameIgnoreSelection()
        {
            Assert.Contains("ignoreSelection", RemoteFeatures.All);
        }

        [Fact]
        public void CopyOfHandles_GivesTheHandlesOfTheCopiesInOrder_WithNoObjectRead_AsOneUndoStep()
        {
            using (var scene = new Scene())
            {
                IReadOnlyList<string> made = scene.Remote.CopyHandles(
                    new[] { scene.Handles[0], scene.Handles[1] },
                    Two
                );

                Assert.Equal(4, made.Count);
                Assert.Equal(4, made.Distinct(StringComparer.OrdinalIgnoreCase).Count());
                Assert.Equal(
                    new[] { 100.0, 110.0, 200.0, 210.0 },
                    made.Select(h =>
                        Math.Round(
                            scene.Host.OnAppThread(() => ((DxfLine)scene.Document.FindEntity(h)).StartPoint.Y),
                            6
                        )
                    )
                );
                Assert.Equal(7, scene.Lines);
                Assert.True(scene.Host.OnAppThread(() => scene.Document.Undo()));
                Assert.Equal(3, scene.Lines);
                Assert.Empty(scene.Remote.CopyHandles(new[] { scene.Handles[0] }, new GeoVector2[0]));
                Assert.Throws<CadRemoteException>(() => scene.Remote.CopyHandles(new[] { "FFFF" }, Two));
            }
        }
    }
}
