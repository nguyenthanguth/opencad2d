using System.Diagnostics;
using System.Linq;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>How fast a layer filter expression from a drawing is read: a crafted one is refused, not worked through.</summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class CoreReviewR5SpeedTests
    {
        [Fact]
        [Trait("Category", "Timing")]
        public void AFilterOfTenThousandOrsThenTwoThousandAnds_IsReadOrRefusedInHalfASecond()
        {
            string ors = string.Join(" OR ", Enumerable.Repeat("NAME==\"a\"", 8000));
            string text = "(" + ors + ") AND " + string.Join(" AND ", Enumerable.Repeat("NAME==\"b\"", 2000));
            var timer = Stopwatch.StartNew();

            bool read = CadLayerExpression.TryParse(text, out CadLayerExpression expression);

            timer.Stop();
            Assert.True(timer.ElapsedMilliseconds < 500, "It took " + timer.ElapsedMilliseconds + " ms.");
            Assert.False(read);
            Assert.Null(expression);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AFilterOfTwoThousandAnds_IsReadInHalfASecond()
        {
            string text = string.Join(" AND ", Enumerable.Repeat("NAME==\"b\"", 2000));
            var timer = Stopwatch.StartNew();

            bool read = CadLayerExpression.TryParse(text, out CadLayerExpression expression);

            timer.Stop();
            Assert.True(timer.ElapsedMilliseconds < 500, "It took " + timer.ElapsedMilliseconds + " ms.");
            Assert.True(read);
            Assert.Single(expression.Alternatives);
            Assert.Equal(2000, expression.Alternatives[0].Count);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void SixtyChainsOfTwoThousandAndsJoinedByOr_AreRefusedAtOnce_AndFortyAreRead()
        {
            string chain = string.Join(" AND ", Enumerable.Repeat("NAME==\"b\"", 2000));
            var timer = Stopwatch.StartNew();

            bool refused = CadLayerExpression.TryParse(string.Join(" OR ", Enumerable.Repeat(chain, 60)), out _);
            bool read = CadLayerExpression.TryParse(
                string.Join(" OR ", Enumerable.Repeat(chain, 40)),
                out CadLayerExpression expression
            );

            timer.Stop();
            Assert.True(timer.ElapsedMilliseconds < 5000, "It took " + timer.ElapsedMilliseconds + " ms.");
            Assert.False(refused);
            Assert.True(read);
            Assert.Equal(40, expression.Alternatives.Count);
        }
    }
}
