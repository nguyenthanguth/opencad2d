using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using AcException = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>TypedValue and ResultBuffer as AutoCAD 2021 answers, measured with the same source in accoreconsole.</summary>
    public sealed class ResultBufferTests : Drawings
    {
        private static TypedValue Back(int code, object value) =>
            Assert.Single(new ResultBuffer(new TypedValue(code, value)).AsArray());

        [Theory]
        [InlineData("-4,0,9,100,102,105,300,309,320,329,410,419,430,439,470,479,999,1003,1005,5005", "String 12")]
        [InlineData("38,59,140,149,460,469,1040,1042,5001,5004,5008", "Double 12")]
        [InlineData("60,79,170,179,270,279,280,299,370,389,400,409,1070,5003", "Int16 12")]
        [InlineData("90,99,420,429,440,459,1071,5010", "Int32 12")]
        [InlineData("160,169", "Int64 12")]
        public void AText_IsReadAsTheTypeOfTheCode(string codes, string expected)
        {
            foreach (int code in codes.Split(',').Select(c => int.Parse(c, CultureInfo.InvariantCulture)))
            {
                object value = Back(code, "12").Value;
                Assert.Equal(
                    expected,
                    value.GetType().Name + " " + Convert.ToString(value, CultureInfo.InvariantCulture)
                );
            }
        }

        [Theory]
        [InlineData(10)]
        [InlineData(17)]
        [InlineData(110)]
        [InlineData(210)]
        [InlineData(1010)]
        [InlineData(1013)]
        [InlineData(5009)]
        public void APointCode_TakesAPointAlone(int code)
        {
            Assert.Equal(new Point3d(1, 2, 3), Back(code, new Point3d(1, 2, 3)).Value);
            Assert.Throws<NullReferenceException>(() => Back(code, "1,2,3"));
            Assert.Throws<NullReferenceException>(() => Back(code, null));
        }

        [Theory]
        [InlineData(18)]
        [InlineData(37)]
        [InlineData(80)]
        [InlineData(103)]
        [InlineData(106)]
        [InlineData(113)]
        [InlineData(150)]
        [InlineData(180)]
        [InlineData(220)]
        [InlineData(480)]
        [InlineData(1006)]
        [InlineData(1014)]
        [InlineData(1043)]
        [InlineData(1072)]
        [InlineData(5000)]
        [InlineData(5011)]
        [InlineData(5015)]
        [InlineData(5020)]
        [InlineData(10000)]
        public void ACodeOfNoType_IsAnInvalidResultBuffer(int code)
        {
            var refused = Assert.Throws<AcException>(() => Back(code, 1));
            Assert.Equal(Runtime.ErrorStatus.InvalidResultBuffer, refused.ErrorStatus);
        }

        [Fact]
        public void Ids_Points2d_Bytes_AndTheMarksOfLisp()
        {
            ObjectId table = Db.BlockTableId;

            Assert.Equal(table, Back(-1, table).Value);
            Assert.Equal(table, Back(330, table).Value);
            Assert.Equal(table, Back(390, table).Value);
            Assert.Equal(table, Back(5006, table).Value);
            Assert.Equal(
                Runtime.ErrorStatus.NullObjectId,
                Assert.Throws<AcException>(() => Back(330, ObjectId.Null)).ErrorStatus
            );
            Assert.Throws<NullReferenceException>(() => Back(330, "12"));
            Assert.Equal(new Point2d(4, 5), Back(5002, new Point2d(4, 5)).Value);
            Assert.Equal(new byte[] { 1, 2 }, Back(310, new byte[] { 1, 2 }).Value);
            Assert.Equal(new byte[] { 1, 2 }, Back(1004, new byte[] { 1, 2 }).Value);
            Assert.Throws<IndexOutOfRangeException>(() => Back(310, Array.Empty<byte>()));
            Assert.Throws<InvalidCastException>(() => Back(310, 1));
            Assert.Throws<TargetException>(() => Back(5007, 1));
            Assert.Equal(-1, Back(5016, null).Value);
            Assert.Equal(-1, Back(5017, "x").Value);
            Assert.Equal(-1, Back(5014, 7).Value);
            Assert.Equal(true, Back(5021, null).Value);
            Assert.Null(Back(5019, 7).Value);
            Assert.Null(Back(-3, "x").Value);
            Assert.Null(Back(-5, "x").Value);
        }

        [Fact]
        public void Numbers_AreConvertedAsConvertDoes()
        {
            Assert.Equal((short)2, Back(70, 2.5).Value);
            Assert.Equal((short)4, Back(70, 3.5).Value);
            Assert.Equal(15.0, Back(40, "1,5").Value);
            Assert.Equal((short)255, Back(290, 255).Value);
            Assert.Equal((short)1, Back(290, true).Value);
            Assert.Equal("2.5", Back(1, 2.5).Value);
            Assert.Equal("(1,2,3)", Back(1, new Point3d(1, 2, 3)).Value);
            Assert.Equal(string.Empty, Back(1, null).Value);
            Assert.Equal("a", Back(1, "a\0b").Value);
            Assert.Equal(0.0, Back(40, null).Value);
            Assert.Throws<OverflowException>(() => Back(70, 32768));
            Assert.Throws<OverflowException>(() => Back(280, 256));
            Assert.Throws<OverflowException>(() => Back(290, -1));
            Assert.Throws<FormatException>(() => Back(70, "1.5"));
        }

        [Fact]
        public void TypedValue_KeepsWhatItIsGiven_AndWritesItInTheCultureOfTheThread()
        {
            Assert.Equal(70000, new TypedValue(1, 70000).Value);
            Assert.Equal((short)4464, new TypedValue(70000).TypeCode);
            Assert.Null(new TypedValue(40).Value);
            Assert.Equal("(0,)", default(TypedValue).ToString());
            Assert.Equal(
                "(10,(1,2.5,3))",
                new TypedValue(10, new Point3d(1, 2.5, 3)).ToString(CultureInfo.InvariantCulture)
            );
            Assert.Equal("(40,0.333333333333333)", new TypedValue(40, 1.0 / 3).ToString(CultureInfo.InvariantCulture));
            Assert.Equal("(40,2,5)", new TypedValue(40, 2.5).ToString(new CultureInfo("de-DE")));
        }

        [Fact]
        public void TypedValues_AreEqualByCodeTypeAndValue()
        {
            Assert.True(new TypedValue(1, "a") == new TypedValue(1, "a"));
            Assert.False(new TypedValue(1, "a") != new TypedValue(1, "a"));
            Assert.False(new TypedValue(1, "a") == new TypedValue(2, "a"));
            Assert.False(new TypedValue(70, (short)1) == new TypedValue(70, 1));
            Assert.True(new TypedValue(310, new byte[] { 1 }) == new TypedValue(310, new byte[] { 1 }));
            Assert.False(new TypedValue(310, new byte[] { 1 }) == new TypedValue(310, new byte[] { 2 }));
            Assert.False(new TypedValue(1, "a").Equals("a"));
            Assert.Throws<NullReferenceException>(() => new TypedValue(1, null) == new TypedValue(1, "a"));
        }

        [Fact]
        public void ResultBuffer_WritesItsValues_WithTheFormatOnTheCodesToo()
        {
            var buffer = new ResultBuffer(
                new TypedValue(1, "a b"),
                new TypedValue(40, 2.5),
                new TypedValue(10, new Point3d(1, 2.5, 3)),
                new TypedValue(70, (short)3)
            );

            Assert.Equal("((1,a b)(40,2.5)(10,(1,2.5,3))(70,3))", buffer.ToString());
            Assert.Equal(
                "((1.00,a b)(40.00,2.50)(10.00,(1.00,2.50,3.00))(70.00,3.00))",
                string.Format(CultureInfo.InvariantCulture, "{0:F2}", buffer)
            );
            Assert.Equal("()", new ResultBuffer().ToString());
            Assert.Equal("((290,1))", new ResultBuffer(new TypedValue(290, true)).ToString());
        }

        [Fact]
        public void ResultBuffer_Adds_Refuses_AndIsEqualByContent()
        {
            var buffer = new ResultBuffer(new TypedValue(1, "q"));

            Assert.Throws<AcException>(() => buffer.Add(new TypedValue(18, 1)));
            Assert.Throws<NullReferenceException>(() => buffer.Add((object)"x"));
            buffer.Add((object)new TypedValue(70, 2));
            Assert.Equal("((1,q)(70,2))", buffer.ToString());
            Assert.NotSame(buffer.AsArray(), buffer.AsArray());
            Assert.True(new ResultBuffer(new TypedValue(70, 1)) == new ResultBuffer(new TypedValue(70, (short)1)));
            Assert.False(new ResultBuffer(new TypedValue(70, 1)) == new ResultBuffer(new TypedValue(70, 2)));
            Assert.False(new ResultBuffer() == null);
            Assert.True((ResultBuffer)null == null);
            Assert.False(buffer.Equals("x"));
            Assert.Throws<NullReferenceException>(() => new ResultBuffer((TypedValue[])null));
        }

        [Fact]
        public void TheEnumerator_StartsAgainAfterItsEnd_AndSeesWhatIsAdded()
        {
            var buffer = new ResultBuffer(new TypedValue(1, "a"));
            ResultBufferEnumerator walk = buffer.GetEnumerator();

            Assert.Throws<InvalidOperationException>(() => walk.Current);
            Assert.True(walk.MoveNext());
            buffer.Add(new TypedValue(1, "b"));
            Assert.True(walk.MoveNext());
            Assert.False(walk.MoveNext());
            Assert.Throws<InvalidOperationException>(() => walk.Current);
            Assert.True(walk.MoveNext());
            Assert.Equal("a", walk.Current.Value);
            walk.MoveNext();
            walk.Reset();
            walk.MoveNext();
            Assert.Equal("a", walk.Current.Value);
            Assert.Equal(2, ((System.Collections.IEnumerable)buffer).Cast<TypedValue>().Count());
        }

        [Fact]
        public void ADisposedBuffer_IsEmpty_AndTakesValuesAgain()
        {
            var buffer = new ResultBuffer(new TypedValue(1, "a"));
            ResultBufferEnumerator walk = buffer.GetEnumerator();
            buffer.Dispose();

            Assert.Empty(buffer.AsArray());
            Assert.False(walk.MoveNext());
            buffer.Add(new TypedValue(1, "b"));
            Assert.Equal("((1,b))", buffer.ToString());
            buffer.Dispose();
            buffer.Dispose();
        }
    }
}
