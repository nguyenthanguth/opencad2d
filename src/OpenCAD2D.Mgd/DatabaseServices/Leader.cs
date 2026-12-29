using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.Colors;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;
using Plane = OpenCAD2D.Geometry.Plane;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// A leader, as AutoCAD's <c>Leader</c>: a path from an arrowhead to an annotation, a multiline text, a tolerance or a
    /// block reference. A new one has no vertices.
    /// </summary>
    public class Leader : Curve
    {
        private Database _named;

        /// <summary>Makes a leader with no vertices, in no drawing, of the current dimension style.</summary>
        public Leader()
            : base(new DxfLeader { HasArrowHead = false })
        {
            string current = HostApplicationServices.WorkingDatabase?.Drawing.Dimstyle;

            if (current != null)
            {
                Path.DimensionStyleName = current;
            }
        }

        internal Leader(Database database, ulong handle)
            : base(database, handle) { }

        private DxfLeader Path => (DxfLeader)Dxf;

        private Database Naming => Home ?? _named ?? HostApplicationServices.WorkingDatabase;

        /// <summary>Gets how many vertices the leader has.</summary>
        public virtual int NumVertices => Path.NumVertices;

        /// <summary>Gets the point of the arrowhead; the origin where there is no vertex.</summary>
        public virtual Point3d FirstVertex => Path.NumVertices == 0 ? default : Wrapping.From(Path.FirstVertex);

        /// <summary>Gets the last vertex; the origin where there is none.</summary>
        public virtual Point3d LastVertex => Path.NumVertices == 0 ? default : Wrapping.From(Path.LastVertex);

        /// <summary>Gets a vertex; the origin for an index of none, as AutoCAD 2021.</summary>
        /// <param name="value">The index from 0.</param>
        /// <returns>The vertex in world coordinates.</returns>
        public virtual Point3d VertexAt(int value) =>
            value < 0 || value >= Path.NumVertices ? default : Wrapping.From(Path.VertexAt(value));

        /// <summary>Adds a vertex at the end.</summary>
        /// <param name="pointToAdd">The vertex, projected onto the leader's plane.</param>
        /// <returns>False where it is where the last one is.</returns>
        public virtual bool AppendVertex(Point3d pointToAdd)
        {
            RequireWrite();
            GeoPoint3 point = Wrapping.To(pointToAdd);

            if (Path.NumVertices > 0)
            {
                GeoVector3 normal = Path.Normal;
                GeoVector3 off = point - Path.FirstVertex;
                double height = (off.X * normal.X) + (off.Y * normal.Y) + (off.Z * normal.Z);
                point = point - (normal * height);

                if ((point - Path.LastVertex).Length <= GeometryHelper.Tolerance.Default.EqualPoint)
                {
                    return false;
                }
            }

            bool added = false;
            Change<DxfLeader>(l => added = l.AppendVertex(point));
            return added;
        }

        /// <summary>Moves a vertex; an index of none changes nothing.</summary>
        /// <param name="index">The index from 0.</param>
        /// <param name="pointValue">Where it goes.</param>
        /// <returns>True, as AutoCAD 2021 answers for any index.</returns>
        public virtual bool SetVertexAt(int index, Point3d pointValue)
        {
            if (index >= 0 && index < Path.NumVertices)
            {
                Change<DxfLeader>(l => l.SetVertexAt(index, Wrapping.To(pointValue)));
            }

            return true;
        }

        /// <summary>Takes the last vertex away.</summary>
        public virtual void RemoveLastVertex()
        {
            if (Path.NumVertices > 0)
            {
                Change<DxfLeader>(l => l.RemoveLastVertex());
            }
        }

        /// <summary>Gets or sets whether an arrowhead is drawn at the first vertex.</summary>
        public virtual bool HasArrowHead
        {
            get => Path.HasArrowHead;
            set => Change<DxfLeader>(l => l.HasArrowHead = value && l.NumVertices > 0);
        }

        /// <summary>Gets whether a level line runs from the last vertex to the annotation.</summary>
        public virtual bool HasHookLine => Path.HasHookLine;

        /// <summary>Gets or sets whether the path is a spline through the vertices.</summary>
        public virtual bool IsSplined
        {
            get => Path.IsSplined;
            set => Change<DxfLeader>(l => l.IsSplined = value);
        }

        /// <summary>Gets the normal of the leader's plane.</summary>
        public virtual Vector3d Normal => Wrapping.From(Path.Normal);

        /// <summary>Puts the leader onto a plane.</summary>
        /// <param name="value">The plane.</param>
        public virtual void SetPlane(Plane value)
        {
            ArgumentNullException.ThrowIfNull(value);
            var plane = new GeoPlane3(Wrapping.To(value.PointOnPlane), Wrapping.To(value.Normal));
            Change<DxfLeader>(l => l.SetPlane(plane));
        }

        // ---- The annotation ----

        /// <summary>Gets the kind of the annotation.</summary>
        public AnnotationType AnnoType => (AnnotationType)Path.AnnoType;

        /// <summary>Gets the height of the annotation, as the leader last found it.</summary>
        public double AnnoHeight => Path.AnnoHeight;

        /// <summary>Gets the width of the annotation, as the leader last found it.</summary>
        public double AnnoWidth => Path.AnnoWidth;

        /// <summary>Gets or sets the offset of the annotation from the last vertex.</summary>
        public virtual Vector3d AnnotationOffset
        {
            get => Wrapping.From(Path.AnnotationOffset);
            set => Change<DxfLeader>(l => l.AnnotationOffset = Wrapping.To(value));
        }

        /// <summary>Gets or sets the multiline text, tolerance or block reference the leader points to.</summary>
        /// <exception cref="Runtime.Exception">eInvalidInput for another kind of entity, eNotApplicable in no drawing.</exception>
        public virtual ObjectId Annotation
        {
            get =>
                Home == null || Path.Annotation is not DxfEntity note || note.IsErased
                    ? ObjectId.Null
                    : Home.IdOf(note);
            set
            {
                RequireWrite();

                if (Home == null)
                {
                    throw new Exception(ErrorStatus.NotApplicable);
                }

                DxfEntity note = Wrapping.Record<DxfEntity>(value, Home);

                if (note != null)
                {
                    Home.OnOwner(() => Home.Changing(note));
                }

                Change<DxfLeader>(l => l.Annotation = note);
                EvaluateLeader();
            }
        }

        /// <summary>Makes the end and the hook line again from the annotation.</summary>
        /// <exception cref="Runtime.Exception">eNotApplicable for a leader in no drawing.</exception>
        public virtual void EvaluateLeader()
        {
            if (Home == null)
            {
                throw new Exception(ErrorStatus.NotApplicable);
            }

            if (Path.Annotation is DxfEntity note && !note.IsErased)
            {
                Change<DxfLeader>(l =>
                {
                    int count = l.NumVertices;
                    CadLeaderNotes.Reshape(l, note);

                    // The app's LEADER keeps where the hook line starts as a vertex of its own; AutoCAD 2021's
                    // EvaluateLeader moves the last vertex to the annotation and keeps the number of them.
                    if (l.NumVertices == count + 1)
                    {
                        l.SetVertexAt(count - 1, l.LastVertex);
                        l.RemoveLastVertex();
                    }
                });
            }
        }

        // ---- The style ----

        /// <summary>Gets or sets the dimension style; the null id gives the current one.</summary>
        public virtual ObjectId DimensionStyle
        {
            get
            {
                string name = Path.DimensionStyleName;
                Database drawing = Naming;
                return drawing != null && !string.IsNullOrEmpty(name) && drawing.Drawing.DimStyleTable.Has(name)
                    ? drawing.IdOf(drawing.Drawing.DimStyleTable[name])
                    : ObjectId.Null;
            }
            set
            {
                if (value.IsNull)
                {
                    value = Naming?.Dimstyle ?? ObjectId.Null;
                }

                DxfDimStyleTableRecord record = Wrapping.Record<DxfDimStyleTableRecord>(value, Home);

                if (record != null)
                {
                    _named = value.Database;
                    Change<DxfLeader>(l => l.DimensionStyleName = record.Name);
                }
            }
        }

        /// <summary>Gets or sets the dimension style by its name.</summary>
        /// <exception cref="Runtime.Exception">eNullObjectPointer for a name of no style.</exception>
        public string DimensionStyleName
        {
            get => Path.DimensionStyleName;
            set
            {
                if (value == null)
                {
                    throw new Exception(ErrorStatus.InvalidInput);
                }

                Database drawing = Naming;

                if (drawing == null || value.Length == 0 || !drawing.Drawing.DimStyleTable.Has(value))
                {
                    throw new Exception(ErrorStatus.NullObjectPointer);
                }

                DimensionStyle = drawing.IdOf(drawing.Drawing.DimStyleTable[value]);
            }
        }

        /// <summary>Gets the variables the leader is drawn with, as a dimension style in no drawing.</summary>
        /// <returns>The data.</returns>
        public DimStyleTableRecord GetDimstyleData()
        {
            DxfDimStyleTableRecord own = Path.GetDimstyleData();
            own.Name = string.Empty;
            var data = (DimStyleTableRecord)Detached(own);
            data.NamedIn(Naming);
            return data;
        }

        /// <summary>Writes the variables of a dimension style as overrides of the leader, its style kept.</summary>
        /// <param name="style">The data.</param>
        public void SetDimstyleData(DimStyleTableRecord style)
        {
            ArgumentNullException.ThrowIfNull(style);
            var data = (DxfDimStyleTableRecord)style.Dxf;
            Change<DxfLeader>(l => l.SetDimstyleData(data));
        }

        // ---- The variables ----

        /// <summary>Gets or sets the size of the arrowhead (DIMASZ).</summary>
        public virtual double Dimasz
        {
            get => Path.Dimasz;
            set
            {
                Wrapping.NotBelow0(value);
                Change<DxfLeader>(l => l.Dimasz = value);
            }
        }

        /// <summary>Gets or sets the gap round the annotation (DIMGAP).</summary>
        public virtual double Dimgap
        {
            get => Path.Dimgap;
            set => Change<DxfLeader>(l => l.Dimgap = value);
        }

        /// <summary>Gets or sets the overall scale of the sizes (DIMSCALE).</summary>
        public virtual double Dimscale
        {
            get => Path.Dimscale;
            set
            {
                Wrapping.NotBelow0(value);
                Change<DxfLeader>(l => l.Dimscale = value);
            }
        }

        /// <summary>Gets or sets the height of the annotation's words (DIMTXT).</summary>
        public virtual double Dimtxt
        {
            get => Path.Dimtxt;
            set
            {
                Wrapping.Above0(value);
                Change<DxfLeader>(l => l.Dimtxt = value);
            }
        }

        /// <summary>Gets or sets where the words stand against the hook line (DIMTAD).</summary>
        public virtual int Dimtad
        {
            get => Path.Dimtad;
            set
            {
                Wrapping.From0To4(value);
                Change<DxfLeader>(l => l.Dimtad = value);
            }
        }

        /// <summary>Gets or sets whether each arrowhead has a block of its own (DIMSAH).</summary>
        public virtual bool Dimsah
        {
            get => Path.Dimsah;
            set => Change<DxfLeader>(l => l.Dimsah = value);
        }

        /// <summary>Gets or sets the lineweight of the path (DIMLWD).</summary>
        public virtual LineWeight Dimlwd
        {
            get => (LineWeight)Path.Dimlwd;
            set
            {
                Wrapping.Weight(value);
                Change<DxfLeader>(l => l.Dimlwd = (DxfLineWeight)value);
            }
        }

        /// <summary>Gets or sets the colour of the path (DIMCLRD); one of red, green and blue is kept as the nearest of the index.</summary>
        public virtual Color Dimclrd
        {
            get => Color.Of(Path.Dimclrd);
            set => Change<DxfLeader>(l => l.Dimclrd = Dimension.Indexed(value));
        }

        /// <summary>Gets or sets the block of the arrowhead (DIMLDRBLK).</summary>
        public virtual ObjectId Dimldrblk
        {
            get => Path.Dimldrblk is DxfBlockTableRecord block ? Naming?.IdOf(block) ?? ObjectId.Null : ObjectId.Null;
            set
            {
                DxfBlockTableRecord block = Wrapping.Record<DxfBlockTableRecord>(value, Home);
                _named = value.Database ?? _named;
                Change<DxfLeader>(l => l.Dimldrblk = block);
            }
        }

        /// <summary>Gets or sets the text style of the annotation (DIMTXSTY).</summary>
        public virtual ObjectId TextStyleId
        {
            get =>
                Path.GetDimstyleData().Dimtxsty is DxfTextStyleTableRecord style
                    ? Naming?.IdOf(style) ?? ObjectId.Null
                    : ObjectId.Null;
            set
            {
                DxfTextStyleTableRecord style = Wrapping.Record<DxfTextStyleTableRecord>(value, Home);

                if (style == null)
                {
                    return;
                }

                Change<DxfLeader>(l =>
                {
                    DxfDimStyleTableRecord data = l.GetDimstyleData();
                    data.Dimtxsty = style;
                    l.SetDimstyleData(data);
                });
            }
        }
    }
}
