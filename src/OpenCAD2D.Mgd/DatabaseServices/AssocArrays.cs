using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Matrix3d = OpenCAD2D.Geometry.Matrix3d;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// The place of one item of an associative array, as AutoCAD's <c>ItemLocator</c>: its column (or its place round the
    /// centre or along the path), its row and its level, each from 0.
    /// </summary>
    public struct ItemLocator
    {
        /// <summary>Makes a place.</summary>
        /// <param name="itemIndex">The column, or the place round the centre or along the path.</param>
        /// <param name="rowIndex">The row.</param>
        /// <param name="levelIndex">The level.</param>
        public ItemLocator(int itemIndex, int rowIndex, int levelIndex)
        {
            ItemIndex = itemIndex;
            RowIndex = rowIndex;
            LevelIndex = levelIndex;
        }

        /// <summary>Gets or sets the column, or the place round the centre or along the path.</summary>
        public int ItemIndex { get; set; }

        /// <summary>Gets or sets the row.</summary>
        public int RowIndex { get; set; }

        /// <summary>Gets or sets the level.</summary>
        public int LevelIndex { get; set; }
    }

    /// <summary>
    /// A vertex an array is made from, as AutoCAD's <c>VertexRef</c>: here a point alone, which is the base point of the
    /// objects arrayed.
    /// </summary>
    public class VertexRef : RXObject
    {
        /// <summary>Makes a vertex at the origin.</summary>
        public VertexRef()
            : base(true) { }

        /// <summary>Makes a vertex at a point.</summary>
        /// <param name="point">The point.</param>
        public VertexRef(Point3d point)
            : base(true) => Point = point;

        /// <summary>Gets the point.</summary>
        public Point3d Point { get; }
    }

    /// <summary>The curve a path array follows, as AutoCAD's <c>EdgeRef</c>: here an entity of the drawing that is a curve.</summary>
    public class EdgeRef : RXObject
    {
        /// <summary>Makes an edge of nothing.</summary>
        public EdgeRef()
            : base(true) { }

        /// <summary>Makes the edge of a curve.</summary>
        /// <param name="entity">The curve.</param>
        /// <exception cref="Runtime.Exception">eInvalidInput for an entity that is no curve a path array follows.</exception>
        public EdgeRef(Entity entity)
            : base(true)
        {
            ArgumentNullException.ThrowIfNull(entity);

            if (entity.Dxf is not DxfCurve curve || !CadArrays.CanBePath(curve))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Entity = entity;
        }

        internal Entity Entity { get; }

        /// <summary>Gets the curve as geometry; null for an edge of nothing.</summary>
        public Curve3d Curve => (Entity as Curve)?.GetGeCurve();
    }

    /// <summary>
    /// The parameters of an associative array, as AutoCAD's <c>AssocArrayParameters</c>. Parameters made by a tool are
    /// given to <see cref="AssocArray.CreateArray"/>; those of an array, from <see cref="AssocArray.GetParameters"/>, are
    /// changed and then <see cref="Commit"/> writes the array anew.
    /// </summary>
    public abstract class AssocArrayParameters : RXObject
    {
        internal AssocArrayParameters(CadAssocArray model, AssocArray owner)
            : base(true)
        {
            Model = model;
            Owner = owner;
        }

        /// <summary>Gets the array the parameters are of; null for parameters a tool made.</summary>
        public AssocArray Owner { get; }

        internal CadAssocArray Model { get; }

        // The curve a path array is to follow, where the tool gave one.
        internal EdgeRef PathGiven { get; set; }

        /// <summary>Writes the array anew with the parameters as they are; nothing for parameters of no array.</summary>
        public void Commit() => Owner?.Write(this);
    }

    /// <summary>
    /// What the three kinds of associative array have, as AutoCAD's <c>AssocArrayCommonParameters</c>: rows and levels.
    /// The expressions of the setters are empty, as there are none here: an expression given is refused.
    /// </summary>
    public abstract class AssocArrayCommonParameters : AssocArrayParameters
    {
        internal AssocArrayCommonParameters(CadAssocArray model, AssocArray owner)
            : base(model, owner) { }

        /// <summary>Gets or sets the number of rows.</summary>
        public int RowCount
        {
            get => Model.Rows;
            set => Model.Rows = Count(value);
        }

        /// <summary>Gets or sets the number of levels.</summary>
        public int LevelCount
        {
            get => Model.Levels;
            set => Model.Levels = Count(value);
        }

        /// <summary>Gets or sets the distance between rows.</summary>
        public double RowSpacing
        {
            get => Model.RowSpacing;
            set => Model.RowSpacing = Spacing(value);
        }

        /// <summary>Gets or sets the distance between levels.</summary>
        public double LevelSpacing
        {
            get => Model.LevelSpacing;
            set => Model.LevelSpacing = Spacing(value);
        }

        /// <summary>Gets or sets how much higher each row is than the one before.</summary>
        public double RowElevation
        {
            get => Model.RowElevation;
            set => Model.RowElevation = Finite(value);
        }

        /// <summary>Gets or sets the normal of the array, the Z axis.</summary>
        public Vector3d BaseNormal
        {
            get => Vector3d.ZAxis;
            set
            {
                if (!value.GetNormal().IsEqualTo(Vector3d.ZAxis))
                {
                    throw new Exception(ErrorStatus.NotImplementedYet, "An array is made in the XY plane.");
                }
            }
        }

        /// <summary>
        /// Gets or sets the point of the array its objects are held from. An array read from a drawing gives the origin, as
        /// AutoCAD 2021 does; setting one moves what the items hold the other way.
        /// </summary>
        public VertexRef BasePoint
        {
            get => new(Held);
            set => Held = (value ?? throw new NullReferenceException()).Point;
        }

        // The base point a tool gave, from the source block's origin.
        internal Point3d Held { get; set; }

        /// <summary>Gets the number of rows and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The number.</returns>
        public int GetRowCount(out string expression, out string evaluatorId) =>
            Get(RowCount, out expression, out evaluatorId);

        /// <summary>Gets the number of levels and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The number.</returns>
        public int GetLevelCount(out string expression, out string evaluatorId) =>
            Get(LevelCount, out expression, out evaluatorId);

        /// <summary>Gets the distance between rows and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The distance.</returns>
        public double GetRowSpacing(out string expression, out string evaluatorId) =>
            Get(RowSpacing, out expression, out evaluatorId);

        /// <summary>Gets the distance between levels and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The distance.</returns>
        public double GetLevelSpacing(out string expression, out string evaluatorId) =>
            Get(LevelSpacing, out expression, out evaluatorId);

        /// <summary>Gets the rise of each row and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The rise.</returns>
        public double GetRowElevation(out string expression, out string evaluatorId) =>
            Get(RowElevation, out expression, out evaluatorId);

        /// <summary>Sets the number of rows.</summary>
        /// <param name="count">The number.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetRowCount(int count, string expression, string evaluatorId)
        {
            NoExpression(expression);
            RowCount = count;
        }

        /// <summary>Sets the number of levels.</summary>
        /// <param name="count">The number.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetLevelCount(int count, string expression, string evaluatorId)
        {
            NoExpression(expression);
            LevelCount = count;
        }

        /// <summary>Sets the distance between rows.</summary>
        /// <param name="spacing">The distance.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetRowSpacing(double spacing, string expression, string evaluatorId)
        {
            NoExpression(expression);
            RowSpacing = spacing;
        }

        /// <summary>Sets the distance between levels.</summary>
        /// <param name="spacing">The distance.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetLevelSpacing(double spacing, string expression, string evaluatorId)
        {
            NoExpression(expression);
            LevelSpacing = spacing;
        }

        /// <summary>Sets the rise of each row.</summary>
        /// <param name="value">The rise.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetRowElevation(double value, string expression, string evaluatorId)
        {
            NoExpression(expression);
            RowElevation = value;
        }

        internal static T Get<T>(T value, out string expression, out string evaluatorId)
        {
            expression = string.Empty;
            evaluatorId = string.Empty;
            return value;
        }

        internal static void NoExpression(string expression)
        {
            if (!string.IsNullOrEmpty(expression))
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "An array here has no expressions.");
            }
        }

        // AutoCAD 2021's refusals of a count and of a distance.
        internal static int Count(int value) =>
            value < 1 ? throw new Exception(ErrorStatus.MustBePositive)
            : value >= CadAssocArray.MostItems ? throw new Exception(ErrorStatus.ExcessiveItemCount)
            : value;

        internal static double Spacing(double value) =>
            Finite(value) == 0.0 ? throw new Exception(ErrorStatus.MustBeNonZero) : value;

        internal static double Finite(double value) =>
            double.IsFinite(value) ? value : throw new Exception(ErrorStatus.InvalidInput);

        internal const double Degree = Math.PI / 180.0;
    }

    /// <summary>
    /// The parameters of an array by columns and rows, as AutoCAD's <c>AssocArrayRectangularParameters</c>: 3 columns 20
    /// apart and 2 rows 30 apart are six items. The angle between the axes is in degrees.
    /// </summary>
    public class AssocArrayRectangularParameters : AssocArrayCommonParameters
    {
        /// <summary>Makes one item: one column, row and level, 1 apart, the axes square.</summary>
        public AssocArrayRectangularParameters()
            : base(
                new CadAssocArray
                {
                    Kind = CadArrayKind.Rectangular,
                    ColumnSpacing = 1.0,
                    RowSpacing = 1.0,
                    LevelSpacing = 1.0,
                    RowElevation = 1.0,
                },
                null
            ) { }

        /// <summary>Makes the parameters of an array.</summary>
        /// <param name="columnSpacing">The distance between columns.</param>
        /// <param name="rowSpacing">The distance between rows.</param>
        /// <param name="levelSpacing">The distance between levels.</param>
        /// <param name="columnCount">The number of columns.</param>
        /// <param name="rowCount">The number of rows.</param>
        /// <param name="levelCount">The number of levels.</param>
        /// <param name="rowElevation">How much higher each row is.</param>
        /// <param name="axesAngle">The angle of the rows to the columns, in degrees.</param>
        public AssocArrayRectangularParameters(
            double columnSpacing,
            double rowSpacing,
            double levelSpacing,
            int columnCount,
            int rowCount,
            int levelCount,
            double rowElevation,
            double axesAngle
        )
            : this()
        {
            ColumnSpacing = columnSpacing;
            RowSpacing = rowSpacing;
            LevelSpacing = levelSpacing;
            ColumnCount = columnCount;
            RowCount = rowCount;
            LevelCount = levelCount;
            RowElevation = rowElevation;
            AxesAngle = axesAngle;
        }

        internal AssocArrayRectangularParameters(CadAssocArray model, AssocArray owner)
            : base(model, owner) { }

        /// <summary>Gets or sets the number of columns.</summary>
        public int ColumnCount
        {
            get => Model.Columns;
            set => Model.Columns = Count(value);
        }

        /// <summary>Gets or sets the distance between columns.</summary>
        public double ColumnSpacing
        {
            get => Model.ColumnSpacing;
            set => Model.ColumnSpacing = Spacing(value);
        }

        /// <summary>Gets or sets the angle of the row axis to the column axis, in degrees.</summary>
        public double AxesAngle
        {
            get => Model.AxesAngle / Degree;
            set
            {
                double angle = Finite(value) * Degree;
                Model.AxesAngle =
                    Math.Abs(Math.Sin(angle)) > 1e-9 ? angle : throw new Exception(ErrorStatus.InvalidInput);
            }
        }

        /// <summary>Gets or sets the direction of the columns.</summary>
        public Vector3d XAxisDirection
        {
            get => Along(Model.RowAngle);
            set => Model.RowAngle = AngleOf(value);
        }

        /// <summary>Gets or sets the direction of the rows.</summary>
        public Vector3d YAxisDirection
        {
            get => Along(Model.RowAngle + Model.AxesAngle);
            set => AxesAngle = (AngleOf(value) - Model.RowAngle) / Degree;
        }

        /// <summary>Gets the number of columns and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The number.</returns>
        public int GetColumnCount(out string expression, out string evaluatorId) =>
            Get(ColumnCount, out expression, out evaluatorId);

        /// <summary>Gets the distance between columns and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The distance.</returns>
        public double GetColumnSpacing(out string expression, out string evaluatorId) =>
            Get(ColumnSpacing, out expression, out evaluatorId);

        /// <summary>Gets the angle between the axes, in degrees, and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The angle.</returns>
        public double GetAxesAngle(out string expression, out string evaluatorId) =>
            Get(AxesAngle, out expression, out evaluatorId);

        /// <summary>Sets the number of columns.</summary>
        /// <param name="count">The number.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetColumnCount(int count, string expression, string evaluatorId)
        {
            NoExpression(expression);
            ColumnCount = count;
        }

        /// <summary>Sets the distance between columns.</summary>
        /// <param name="spacing">The distance.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetColumnSpacing(double spacing, string expression, string evaluatorId)
        {
            NoExpression(expression);
            ColumnSpacing = spacing;
        }

        /// <summary>Sets the angle between the axes.</summary>
        /// <param name="val">The angle in degrees.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetAxesAngle(double val, string expression, string evaluatorId)
        {
            NoExpression(expression);
            AxesAngle = val;
        }

        private static Vector3d Along(double angle) => new(Math.Cos(angle), Math.Sin(angle), 0.0);

        private static double AngleOf(Vector3d direction)
        {
            if (Math.Abs(direction.Z) > Tolerance.Global.EqualVector || direction.IsZeroLength())
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            return Math.Atan2(direction.Y, direction.X);
        }
    }

    /// <summary>
    /// The parameters of an array round a centre, as AutoCAD's <c>AssocArrayPolarParameters</c>: angles in degrees; 4 items
    /// 90 degrees apart fill 360.
    /// </summary>
    public partial class AssocArrayPolarParameters : AssocArrayCommonParameters
    {
        /// <summary>Makes one item, 15 degrees to the next, at radius 1.</summary>
        public AssocArrayPolarParameters()
            : base(
                new CadAssocArray
                {
                    Kind = CadArrayKind.Polar,
                    Between = 15.0 * Degree,
                    BasePoint = new GeoPoint3(1.0, 0.0, 0.0),
                    RowSpacing = 1.0,
                    LevelSpacing = 1.0,
                },
                null
            ) { }

        /// <summary>Makes the parameters of an array.</summary>
        /// <param name="angle">The angle between items, in degrees.</param>
        /// <param name="rowSpacing">The distance between rows.</param>
        /// <param name="levelSpacing">The distance between levels.</param>
        /// <param name="itemCount">The number of items round.</param>
        /// <param name="rowCount">The number of rows.</param>
        /// <param name="levelCount">The number of levels.</param>
        /// <param name="rowElevation">How much higher each row is.</param>
        public AssocArrayPolarParameters(
            double angle,
            double rowSpacing,
            double levelSpacing,
            int itemCount,
            int rowCount,
            int levelCount,
            double rowElevation
        )
            : this()
        {
            Model.Items = Count(itemCount);
            AngleBetweenItems = angle;
            RowSpacing = rowSpacing;
            LevelSpacing = levelSpacing;
            RowCount = rowCount;
            LevelCount = levelCount;
            RowElevation = rowElevation;
        }

        internal AssocArrayPolarParameters(CadAssocArray model, AssocArray owner)
            : base(model, owner) { }

        /// <summary>Gets or sets the number of items round; the angle they fill stays.</summary>
        public int ItemCount
        {
            get => Model.Items;
            set
            {
                double fill = Model.Fill;
                Model.Items = Count(value);
                Spread(fill);
            }
        }

        /// <summary>Gets or sets the angle between the items, in degrees.</summary>
        public double AngleBetweenItems
        {
            get => Model.Between / Degree;
            set => Model.Between = Spacing(value) * Degree;
        }

        /// <summary>Gets or sets the angle the items fill, in degrees; the number of items stays.</summary>
        public double FillAngle
        {
            get => Model.Fill / Degree;
            set => Spread(Spacing(value) * Degree);
        }

        /// <summary>Gets or sets the distance of the items from the centre.</summary>
        public double Radius
        {
            get => Model.Radius;
            set => Place(Spacing(value), Model.StartAngle);
        }

        /// <summary>Gets or sets where the first item stands round the centre, in degrees.</summary>
        public double StartAngle
        {
            get => Model.StartAngle / Degree;
            set => Place(Model.Radius, Finite(value) * Degree);
        }

        /// <summary>Gets or sets which way round the items go.</summary>
        public ArcDirection Direction
        {
            get => Model.Clockwise ? ArcDirection.Clockwise : ArcDirection.CounterClockwise;
            set => Model.Clockwise = value == ArcDirection.Clockwise;
        }

        /// <summary>Gets or sets whether the items are turned as they go round.</summary>
        public bool RotateItems
        {
            get => Model.Rotate;
            set => Model.Rotate = value;
        }

        /// <summary>Gets the number of items and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The number.</returns>
        public int GetItemCount(out string expression, out string evaluatorId) =>
            Get(ItemCount, out expression, out evaluatorId);

        /// <summary>Gets the angle between the items and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The angle in degrees.</returns>
        public double GetAngleBetweenItems(out string expression, out string evaluatorId) =>
            Get(AngleBetweenItems, out expression, out evaluatorId);

        /// <summary>Gets the angle filled and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The angle in degrees.</returns>
        public double GetFillAngle(out string expression, out string evaluatorId) =>
            Get(FillAngle, out expression, out evaluatorId);

        /// <summary>Gets the radius and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The radius.</returns>
        public double GetRadius(out string expression, out string evaluatorId) =>
            Get(Radius, out expression, out evaluatorId);

        /// <summary>Gets the start angle and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The angle in degrees.</returns>
        public double GetStartAngle(out string expression, out string evaluatorId) =>
            Get(StartAngle, out expression, out evaluatorId);

        /// <summary>Sets the number of items.</summary>
        /// <param name="count">The number.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetItemCount(int count, string expression, string evaluatorId)
        {
            NoExpression(expression);
            ItemCount = count;
        }

        /// <summary>Sets the angle between the items.</summary>
        /// <param name="val">The angle in degrees.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetAngleBetweenItems(double val, string expression, string evaluatorId)
        {
            NoExpression(expression);
            AngleBetweenItems = val;
        }

        /// <summary>Sets the angle filled.</summary>
        /// <param name="val">The angle in degrees.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetFillAngle(double val, string expression, string evaluatorId)
        {
            NoExpression(expression);
            FillAngle = val;
        }

        /// <summary>Sets the radius.</summary>
        /// <param name="val">The radius.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetRadius(double val, string expression, string evaluatorId)
        {
            NoExpression(expression);
            Radius = val;
        }

        /// <summary>Sets the start angle.</summary>
        /// <param name="val">The angle in degrees.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetStartAngle(double val, string expression, string evaluatorId)
        {
            NoExpression(expression);
            StartAngle = val;
        }

        // The items share a whole turn, or the last one stands at the end of the angle.
        private void Spread(double fill)
        {
            bool whole = Math.Abs(Math.Abs(fill) - (2.0 * Math.PI)) <= 1e-9;
            Model.Between = Model.Items <= 1 ? fill : fill / (whole ? Model.Items : Model.Items - 1);
        }

        private void Place(double radius, double angle) =>
            Model.BasePoint = new GeoPoint3(
                Model.Origin.X + (radius * Math.Cos(angle)),
                Model.Origin.Y + (radius * Math.Sin(angle)),
                Model.Origin.Z
            );
    }

    /// <summary>
    /// The parameters of an array along a curve, as AutoCAD's <c>AssocArrayPathParameters</c>. The items have no start or
    /// end offset here.
    /// </summary>
    public partial class AssocArrayPathParameters : AssocArrayCommonParameters
    {
        /// <summary>Makes one item of a measured path array, 1 from the next, turned with the path.</summary>
        public AssocArrayPathParameters()
            : base(
                new CadAssocArray
                {
                    Kind = CadArrayKind.Path,
                    Spacing = 1.0,
                    RowSpacing = 1.0,
                    LevelSpacing = 1.0,
                },
                null
            ) { }

        /// <summary>Makes the parameters of an array, to which <see cref="Path"/> is given.</summary>
        /// <param name="itemSpacing">The distance between items along the path.</param>
        /// <param name="rowSpacing">The distance between rows.</param>
        /// <param name="levelSpacing">The distance between levels.</param>
        /// <param name="itemCount">The number of items along the path.</param>
        /// <param name="rowCount">The number of rows.</param>
        /// <param name="levelCount">The number of levels.</param>
        /// <param name="rowElevation">How much higher each row is.</param>
        public AssocArrayPathParameters(
            double itemSpacing,
            double rowSpacing,
            double levelSpacing,
            int itemCount,
            int rowCount,
            int levelCount,
            double rowElevation
        )
            : this()
        {
            ItemSpacing = itemSpacing;
            RowSpacing = rowSpacing;
            LevelSpacing = levelSpacing;
            ItemCount = itemCount;
            RowCount = rowCount;
            LevelCount = levelCount;
            RowElevation = rowElevation;
        }

        internal AssocArrayPathParameters(CadAssocArray model, AssocArray owner)
            : base(model, owner) { }

        /// <summary>Gets or sets the number of items along the path.</summary>
        public int ItemCount
        {
            get => (int)Model.AcrossItems;
            set => Model.Items = Count(value);
        }

        /// <summary>Gets or sets the distance between items along the path.</summary>
        public double ItemSpacing
        {
            get =>
                Model.Divide && Model.Path != null
                    ? CadPathArray.DivideSpacing(Model.PathLength, Model.PathClosed, Model.Items)
                    : Model.Spacing;
            set => Model.Spacing = Spacing(value);
        }

        /// <summary>Gets or sets whether the items are shared over the path or set a distance apart.</summary>
        public MethodType Method
        {
            get => Model.Divide ? MethodType.Divide : MethodType.Measure;
            set
            {
                Model.Spacing = ItemSpacing;
                Model.Divide = value == MethodType.Divide;
                Model.FillPath = false;
            }
        }

        /// <summary>Gets or sets whether the items are turned to follow the path.</summary>
        public bool AlignItems
        {
            get => Model.Align;
            set => Model.Align = value;
        }

        /// <summary>Gets or sets the curve the items follow.</summary>
        public EdgeRef Path
        {
            get => PathGiven ?? (Owner?.PathEdge());
            set => PathGiven = value ?? throw new NullReferenceException();
        }

        /// <summary>Sets whether the items run from the start of the path to its end.</summary>
        public bool PathDirection
        {
            set => Model.FromEnd = !value;
        }

        /// <summary>Gets or sets how far from the start the first item stands: 0 alone.</summary>
        public double StartOffset
        {
            get => 0.0;
            set => Offset(value);
        }

        /// <summary>Gets or sets how far from the end the last item stops: 0 alone.</summary>
        public double EndOffset
        {
            get => 0.0;
            set => Offset(value);
        }

        /// <summary>Gets the number of items and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The number.</returns>
        public int GetItemCount(out string expression, out string evaluatorId) =>
            Get(ItemCount, out expression, out evaluatorId);

        /// <summary>Gets the distance between items and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>The distance.</returns>
        public double GetItemSpacing(out string expression, out string evaluatorId) =>
            Get(ItemSpacing, out expression, out evaluatorId);

        /// <summary>Gets the start offset and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>0.</returns>
        public double GetStartOffset(out string expression, out string evaluatorId) =>
            Get(StartOffset, out expression, out evaluatorId);

        /// <summary>Gets the end offset and its expression.</summary>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        /// <returns>0.</returns>
        public double GetEndOffset(out string expression, out string evaluatorId) =>
            Get(EndOffset, out expression, out evaluatorId);

        /// <summary>Sets the number of items.</summary>
        /// <param name="count">The number.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetItemCount(int count, string expression, string evaluatorId)
        {
            NoExpression(expression);
            ItemCount = count;
        }

        /// <summary>Sets the distance between items.</summary>
        /// <param name="spacing">The distance.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetItemSpacing(double spacing, string expression, string evaluatorId)
        {
            NoExpression(expression);
            ItemSpacing = spacing;
        }

        /// <summary>Sets the start offset.</summary>
        /// <param name="offset">0.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetStartOffset(double offset, string expression, string evaluatorId)
        {
            NoExpression(expression);
            StartOffset = offset;
        }

        /// <summary>Sets the end offset.</summary>
        /// <param name="offset">0.</param>
        /// <param name="expression">Empty.</param>
        /// <param name="evaluatorId">Empty.</param>
        public void SetEndOffset(double offset, string expression, string evaluatorId)
        {
            NoExpression(expression);
            EndOffset = offset;
        }

        private static void Offset(double value)
        {
            if (value != 0.0)
            {
                throw new Exception(ErrorStatus.NotImplementedYet, "The items of a path array have no offset here.");
            }
        }
    }

    /// <summary>
    /// An associative array, as AutoCAD's <c>AssocArray</c>: one INSERT of a block of items, whose parameters make them
    /// again when changed. One made by <see cref="CreateArray"/> stands at the origin, its items holding the source objects
    /// from the base point; the sources stay in the drawing.
    /// </summary>
    public sealed class AssocArray
    {
        private readonly Database _database;

        private AssocArray(Database database, ulong handle)
        {
            _database = database;
            EntityId = new ObjectId(database, handle);
        }

        /// <summary>Gets the id of the array's INSERT.</summary>
        public ObjectId EntityId { get; }

        /// <summary>Gets whether an entity is an associative array.</summary>
        /// <param name="entity">The entity.</param>
        /// <returns>True for one.</returns>
        /// <exception cref="Runtime.Exception">eNullObjectId for the null id.</exception>
        public static bool IsAssociativeArray(ObjectId entity)
        {
            if (entity.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            return !entity.IsErased
                && entity.Database.Find(entity.Number) is DxfEntity found
                && CadArrays.Holds(entity.Database.Drawing)
                && CadArrays.Find(entity.Database.Drawing, found) != null;
        }

        /// <summary>Gets the associative array an entity is; null for any other entity.</summary>
        /// <param name="entity">The entity.</param>
        /// <returns>The array.</returns>
        public static AssocArray GetAssociativeArray(ObjectId entity) =>
            IsAssociativeArray(entity) ? new AssocArray(entity.Database, entity.Number) : null;

        /// <summary>
        /// Makes an associative array of entities: the block of its items holds them as they stand from the base point, at
        /// the origin, and they stay in the drawing. The array stands in the space of the first.
        /// </summary>
        /// <param name="sourceEntities">The entities.</param>
        /// <param name="basePoint">The base point.</param>
        /// <param name="parameters">Rectangular, polar or path parameters; a path one has its path.</param>
        /// <returns>The array.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for no entity, or a path array without a curve.</exception>
        public static AssocArray CreateArray(
            ObjectIdCollection sourceEntities,
            VertexRef basePoint,
            AssocArrayParameters parameters
        )
        {
            ArgumentNullException.ThrowIfNull(sourceEntities);
            ArgumentNullException.ThrowIfNull(basePoint);
            ArgumentNullException.ThrowIfNull(parameters);

            if (sourceEntities.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            Database database = sourceEntities[0].Database ?? throw new Exception(ErrorStatus.NullObjectId);
            List<DxfEntity> sources = sourceEntities.Cast<ObjectId>().Select(id => Source(database, id)).ToList();
            CadAssocArray array = Copy(parameters.Model);
            GeoPoint3 given = Wrapping.To(basePoint.Point);
            ulong made = 0;
            database.ArrayEdit(null, (document, scope) =>
            {
                DxfEntity first = sources[0];
                CadSpace space = document.FindSpace(first.Handle)
                    ?? throw new Exception(ErrorStatus.InvalidInput, "The entities are not in a space.");

                if (array.Kind == CadArrayKind.Path)
                {
                    Follow(array, parameters.PathGiven, database);
                }
                else if (array.Kind == CadArrayKind.Rectangular)
                {
                    array.Origin = GeoPoint3.Origin;
                    array.BasePoint = GeoPoint3.Origin;
                }

                // The source block is made from the array's base point: the objects are given it where theirs is. AutoCAD
                // 2021 turns the objects of a path array made by a tool with the path, the first item too: a line along X on a
                // path going up stands upright. The app turns them back from the way the path begins, so they are turned
                // forward here first.
                GeoTransform3 to =
                    GeoTransform3.Translation(array.BasePoint - GeoPoint3.Origin)
                    * GeoTransform3.RotationZ(-array.SourceTurn())
                    * GeoTransform3.Translation(GeoPoint3.Origin - given);
                List<DxfEntity> held = sources
                    .Select(e => CadEntityCopy.Remember(e.GetTransformedCopy(to), e))
                    .ToList();
                DxfBlockReference insert = CadArrays.Make(scope, space, array, held, made =>
                    CadCommands.CurrentIn(database.Drawing, made)
                );
                made = database.IdOf(insert).Number;
            });
            return new AssocArray(database, made);
        }

        /// <summary>
        /// Breaks an array into copies of its objects, one of each for every item, in the space of the array, which is
        /// erased.
        /// </summary>
        /// <param name="entity">The array.</param>
        /// <returns>The ids of the copies.</returns>
        /// <exception cref="Runtime.Exception">eInvalidInput for an entity that is no array.</exception>
        public static ObjectIdCollection Explode(ObjectId entity)
        {
            AssocArray array = GetAssociativeArray(entity) ?? throw new Exception(ErrorStatus.InvalidInput);
            var ids = new ObjectIdCollection();
            array.Edit(
                (document, record, insert, scope) =>
                {
                    CadSpace space = document.FindSpace(insert.Handle);
                    List<DxfEntity> pieces = CadArrays.Explode(document, record, insert);
                    var added = new List<DxfEntity>();

                    foreach (DxfEntity piece in pieces)
                    {
                        added.Add(scope.Append(space, piece));
                    }

                    CadEntityCopy.KeepClips(added);
                    CadArrays.Release(document, record);
                    insert.Erase();

                    foreach (DxfEntity piece in added)
                    {
                        ids.Add(array._database.IdOf(piece));
                    }
                }
            );
            return ids;
        }

        /// <summary>Gets the parameters as they are; changed, they are written by their <see cref="AssocArrayParameters.Commit"/>.</summary>
        /// <returns>The parameters.</returns>
        public AssocArrayParameters GetParameters()
        {
            CadAssocArray array = Parameters();
            return array.Kind switch
            {
                CadArrayKind.Rectangular => new AssocArrayRectangularParameters(array, this),
                CadArrayKind.Polar => new AssocArrayPolarParameters(array, this),
                _ => new AssocArrayPathParameters(array, this),
            };
        }

        /// <summary>Gets the objects each item is made of: entities of the array's own block.</summary>
        public ObjectIdCollection SourceEntities
        {
            get
            {
                DxfBlockTableRecord source = SourceBlock();
                var ids = new ObjectIdCollection();

                foreach (DxfEntity entity in source.Where(e => !e.IsErased))
                {
                    ids.Add(_database.IdOf(entity));
                }

                return ids;
            }
        }

        /// <summary>Adds a copy of an entity to what each item is made of.</summary>
        /// <param name="sourceEntity">The entity, which stays.</param>
        /// <param name="basePoint">The point of it that stands where the items do.</param>
        public void AddSourceEntity(ObjectId sourceEntity, Point3d basePoint)
        {
            DxfEntity entity = Source(_database, sourceEntity);
            Change(
                (source, _) =>
                {
                    DxfEntity copy = entity.GetTransformedCopy(
                        GeoTransform3.Translation(GeoPoint3.Origin - Wrapping.To(basePoint))
                    );
                    source.AppendEntity(copy);
                    CadEntityCopy.KeepClip(copy, entity);
                }
            );
        }

        /// <summary>Takes one of <see cref="SourceEntities"/> out of the items.</summary>
        /// <param name="sourceEntity">The entity.</param>
        /// <exception cref="Runtime.Exception">eKeyNotFound for one the items are not made of.</exception>
        public void RemoveSourceEntity(ObjectId sourceEntity) =>
            Change(
                (source, _) =>
                {
                    DxfEntity entity = source.FirstOrDefault(e => !e.IsErased && _database.IdOf(e) == sourceEntity)
                        ?? throw new Exception(ErrorStatus.KeyNotFound);
                    entity.Erase();
                }
            );

        /// <summary>Gives each of the items the objects given in place of the source objects.</summary>
        /// <param name="indices">The items.</param>
        /// <param name="substEntities">The objects, copies of which the items take.</param>
        /// <param name="basePoint">The point of them that stands where each item does.</param>
        public void ReplaceItems(ItemLocator[] indices, ObjectIdCollection substEntities, VertexRef basePoint)
        {
            ArgumentNullException.ThrowIfNull(indices);
            ArgumentNullException.ThrowIfNull(substEntities);
            ArgumentNullException.ThrowIfNull(basePoint);
            List<DxfEntity> entities = substEntities.Cast<ObjectId>().Select(id => Source(_database, id)).ToList();

            if (entities.Count == 0)
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            (_, List<CadArrayItem> items) = Read();

            foreach (ItemLocator index in indices)
            {
                Item(items, index);
            }

            GeoTransform3 to = GeoTransform3.Translation(GeoPoint3.Origin - Wrapping.To(basePoint.Point));
            var places = indices.ToArray();
            (CadAssocArray array, _) = Read();
            Edit(
                (document, record, insert, scope) =>
                {
                    List<DxfEntity> copies = entities
                        .Select(e => CadEntityCopy.Remember(e.GetTransformedCopy(to), e))
                        .ToList();
                    DxfBlockTableRecord block = CadArrays.ItemsBlock(document.Database, copies);
                    CadEntityCopy.KeepClips(copies);
                    var taken = new Dictionary<string, DxfBlockTableRecord>(StringComparer.Ordinal);

                    foreach (ItemLocator at in places)
                    {
                        taken[CadArrays.ItemKey(at.ItemIndex, at.RowIndex, at.LevelIndex)] = block;
                    }

                    CadArrays.Rebuild(document, record, array, insert, array.SourceTurn(), false, taken);
                }
            );
        }

        /// <summary>Takes away every change made to one item: erased, moved or replaced.</summary>
        public void ResetItems()
        {
            (CadAssocArray array, _) = Read();
            Edit(
                (document, record, insert, scope) =>
                    CadArrays.Rebuild(document, record, array, insert, array.SourceTurn(), true)
            );
        }

        /// <summary>Erases an item of the array, or brings an erased one back.</summary>
        /// <param name="index">The item.</param>
        /// <param name="bErase">True to erase.</param>
        /// <exception cref="Runtime.Exception">eKeyNotFound for an item the array has not.</exception>
        public void DeleteItem(ItemLocator index, bool bErase) => Alter(index, item => item.Erased = bErase);

        /// <summary>Gets whether an item is erased.</summary>
        /// <param name="index">The item.</param>
        /// <returns>True for an erased one.</returns>
        public bool IsErased(ItemLocator index)
        {
            (_, List<CadArrayItem> items) = Read();
            return Item(items, index).Erased;
        }

        /// <summary>Gets the transformation from the source objects to an item, as it is drawn.</summary>
        /// <param name="index">The item.</param>
        /// <returns>The transformation, in the frame of the array.</returns>
        public Matrix3d GetItemTransform(ItemLocator index)
        {
            (_, List<CadArrayItem> items) = Read();
            return Wrapping.From(Item(items, index).Placed);
        }

        /// <summary>
        /// Moves one item by itself, in world coordinates, as AutoCAD 2021: moved 3 along X it goes 3 along X, however
        /// the array is turned. It stays that far from its place when the parameters change.
        /// </summary>
        /// <param name="index">The item.</param>
        /// <param name="transform">The transformation.</param>
        public void TransformItemBy(ItemLocator index, Matrix3d transform)
        {
            (DxfBlockReference insert, _) = Open();
            GeoTransform3 array = insert.BlockTransform;
            GeoTransform3 within = array.Inverse(GeometryHelper.Tolerance.Default) * Wrapping.To(transform) * array;
            Alter(index, item =>
            {
                GeoTransform3 own = within * item.Placed * item.Matrix.Inverse(GeometryHelper.Tolerance.Default);
                var numbers = new double[16];

                for (int i = 0; i < 16; i++)
                {
                    numbers[i] = own[i / 4, i % 4];
                }

                item.Own = numbers;
            });
        }

        /// <summary>Gets the items, column by column or round or along, then by rows and levels.</summary>
        /// <param name="skipErased">Whether the erased ones are left out.</param>
        /// <returns>The places.</returns>
        public ItemLocator[] getItems(bool skipErased)
        {
            (_, List<CadArrayItem> items) = Read();
            return items
                .Where(i => !skipErased || !i.Erased)
                .Select(i => new ItemLocator(i.Index, i.Row, i.Level))
                .ToArray();
        }

        internal EdgeRef PathEdge()
        {
            DxfDatabase drawing = _database.Drawing;
            (_, CadArrays.Record record) = Open();
            return
                record.PathHandle != null
                && drawing.TryGetObject(record.PathHandle, out DxfDBObject found)
                && found is DxfEntity path
                ? new EdgeRef((Entity)_database.IdOf(path).GetObject(OpenMode.ForRead))
                : null;
        }

        // Writes the array anew with parameters changed, what was done to one item kept.
        internal void Write(AssocArrayParameters parameters)
        {
            var common = parameters as AssocArrayCommonParameters;
            CadAssocArray array = parameters.Model;
            Edit(
                (document, record, insert, scope) =>
                {
                    if (parameters.PathGiven != null)
                    {
                        Follow(array, parameters.PathGiven, _database);
                    }

                    if (common != null && !common.Held.IsEqualTo(Point3d.Origin))
                    {
                        GeoTransform3 back = GeoTransform3.Translation(GeoPoint3.Origin - Wrapping.To(common.Held));

                        foreach (DxfEntity entity in CadArrays.SourcesOf(_database.Drawing, record, insert))
                        {
                            entity.TransformBy(back);
                        }

                        common.Held = Point3d.Origin;
                    }

                    // The objects stay as they are held: AutoCAD 2021 does not turn them where the path or its way changes.
                    CadArrays.Rebuild(document, record, array, insert, array.SourceTurn());
                }
            );
        }

        private static DxfEntity Source(Database database, ObjectId id)
        {
            if (id.IsNull)
            {
                throw new Exception(ErrorStatus.NullObjectId);
            }

            if (!ReferenceEquals(id.Database, database))
            {
                throw new Exception(ErrorStatus.WrongDatabase);
            }

            if (id.IsErased)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            return database.Find(id.Number) as DxfEntity ?? throw new Exception(ErrorStatus.NotAnEntity);
        }

        // Ties the parameters of a path array to its curve, as ARRAYPATH takes the one picked.
        private static void Follow(CadAssocArray array, EdgeRef path, Database database)
        {
            if (path?.Entity is not { } entity || !ReferenceEquals(entity.Database, database))
            {
                throw new Exception(ErrorStatus.InvalidInput, "A path array follows a curve of the drawing.");
            }

            var curve = (DxfCurve)entity.Dxf;
            double total = CadCommands.CurveLength(curve);

            if (!(total > 0.0))
            {
                throw new Exception(ErrorStatus.InvalidInput);
            }

            array.Path = curve;
            array.PathEntity = null;
            array.PathUnlinked = false;
            array.PathLength = total;
            array.PathClosed =
                curve.Closed || curve.StartPoint.DistanceTo(curve.EndPoint) <= 1E-10 * Math.Max(1.0, total);
            array.Origin = GeoPoint3.Origin;
            array.BasePoint = array.FirstPoint();
        }

        private static CadAssocArray Copy(CadAssocArray from) => from.Copy();

        private (DxfBlockReference, CadArrays.Record) Open()
        {
            DxfDatabase drawing = _database.Drawing;

            if (EntityId.IsErased || _database.Find(EntityId.Number) is not DxfBlockReference insert)
            {
                throw new Exception(ErrorStatus.WasErased);
            }

            return (
                insert,
                CadArrays.Find(drawing, insert) ?? throw new Exception(ErrorStatus.InvalidInput, "Not an array.")
            );
        }

        private (CadAssocArray, List<CadArrayItem>) Read()
        {
            (_, CadArrays.Record record) = Open();
            CadAssocArray array = CadArrays.ReadArray(_database.Drawing, record, out List<CadArrayItem> items)
                ?? throw new Exception(ErrorStatus.InvalidInput, "The array is not one this program reads.");
            return (array, items);
        }

        // The parameters alone, without reading the items of a large array.
        private CadAssocArray Parameters()
        {
            (_, CadArrays.Record record) = Open();
            return CadArrays.ReadArray(_database.Drawing, record, out _, readItems: false)
                ?? throw new Exception(ErrorStatus.InvalidInput, "The array is not one this program reads.");
        }

        private DxfBlockTableRecord SourceBlock()
        {
            (DxfBlockReference insert, CadArrays.Record record) = Open();
            return CadArrays.SourceBlock(_database.Drawing, record, insert)
                ?? throw new Exception(ErrorStatus.InvalidInput);
        }

        // One edit of the array's objects.
        private void Edit(Action<CadDocument, CadArrays.Record, DxfBlockReference, CadEditScope> change)
        {
            (DxfBlockReference insert, _) = Open();
            _database.ArrayEdit(insert, (document, scope) =>
            {
                (DxfBlockReference now, CadArrays.Record record) = Open();
                change(document, record, now, scope);
            });
        }

        private void Change(Action<DxfBlockTableRecord, CadAssocArray> change)
        {
            (CadAssocArray array, _) = Read();
            DxfBlockTableRecord source = SourceBlock();
            Edit(
                (document, record, insert, scope) =>
                {
                    change(source, array);
                    CadArrays.Rebuild(document, record, array, insert, array.SourceTurn());
                }
            );
        }

        private void Alter(ItemLocator index, Action<CadArrayItem> change)
        {
            (CadAssocArray array, List<CadArrayItem> items) = Read();
            Item(items, index);
            Edit(
                (document, record, insert, scope) =>
                    CadArrays.Rebuild(document, record, array, insert, array.SourceTurn(), alter: made =>
                        change(Item(made, index))
                    )
            );
        }

        private static CadArrayItem Item(List<CadArrayItem> items, ItemLocator index) =>
            items.Find(i => i.Index == index.ItemIndex && i.Row == index.RowIndex && i.Level == index.LevelIndex)
            ?? throw new Exception(ErrorStatus.KeyNotFound);
    }
}
