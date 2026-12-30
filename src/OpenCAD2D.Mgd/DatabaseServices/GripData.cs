using System;
using System.Collections;
using System.Collections.Generic;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using Point3d = OpenCAD2D.Geometry.Point3d;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>
    /// One grip a <see cref="GripOverrule"/> gives an entity, as AutoCAD's <c>GripData</c>: where it is, and what it does
    /// as the cursor rests on it, as it is clicked and how it is drawn. A tool derives its own class from it.
    /// </summary>
    public partial class GripData : DisposableWrapper
    {
        /// <summary>Makes a grip at the origin.</summary>
        protected GripData() { }

        /// <summary>Gets or sets where the grip is, in world coordinates.</summary>
        public Point3d GripPoint { get; set; }

        /// <summary>Gets or sets the base point of the grip edit of this grip, in place of <see cref="GripPoint"/>.</summary>
        public Point3d? AlternateBasePoint { get; set; }

        /// <summary>Gets or sets whether a click on the grip opens its menu in place of a grip edit.</summary>
        public bool HotGripInvokesRightClick { get; set; }

        /// <summary>Gets or sets whether a click only asks <see cref="OnHotGrip"/>, with no grip edit after it.</summary>
        public bool TriggerGrip { get; set; }

        /// <summary>Gets the words shown with the cursor on the grip.</summary>
        /// <returns>Null for none.</returns>
        public virtual string GetTooltip() => null;

        /// <summary>Told as the grip is dragged and the drag ends.</summary>
        /// <param name="entityId">The entity.</param>
        /// <param name="newStatus">What happened.</param>
        public virtual void OnGripStatusChanged(ObjectId entityId, Status newStatus) { }

        /// <summary>Told as the grip is clicked.</summary>
        /// <param name="entityId">The entity.</param>
        /// <param name="contextFlags">What else is hot.</param>
        /// <returns>
        /// <see cref="ReturnValue.Ok"/> from the base: the grip edit starts. <see cref="ReturnValue.GripHotToWarm"/> and
        /// <see cref="ReturnValue.GetNewGripPoints"/> end the click here.
        /// </returns>
        public virtual ReturnValue OnHotGrip(ObjectId entityId, Context contextFlags) => ReturnValue.Ok;

        /// <summary>Told as the cursor comes to rest on the grip.</summary>
        /// <param name="entityId">The entity.</param>
        /// <param name="contextFlags">What else is hot.</param>
        /// <returns><see cref="ReturnValue.Ok"/> from the base.</returns>
        public virtual ReturnValue OnHover(ObjectId entityId, Context contextFlags) => ReturnValue.Ok;

        /// <summary>Gives the items the grip's menu has beside its modes.</summary>
        /// <param name="hotGrips">The grips.</param>
        /// <param name="entities">Their entities.</param>
        /// <returns>Null from the base, for none.</returns>
        public virtual IEnumerable<IMenuItem> OnRightClick(GripDataCollection hotGrips, ObjectIdCollection entities) =>
            null;

        /// <summary>Draws the grip in place of its square.</summary>
        /// <param name="worldDraw">What it draws with, in world coordinates.</param>
        /// <param name="entityId">The entity.</param>
        /// <param name="type">Whether it is warm, under the cursor or hot.</param>
        /// <param name="imageGripPoint">Null.</param>
        /// <param name="dGripSize">The size of a grip in drawing units.</param>
        /// <returns>True where it was drawn; false from the base, for the square.</returns>
        public virtual bool WorldDraw(
            WorldDraw worldDraw,
            ObjectId entityId,
            DrawType type,
            Point3d? imageGripPoint,
            double dGripSize
        ) => false;

        /// <summary>Draws the grip in place of its square, asked before <see cref="WorldDraw"/>.</summary>
        /// <param name="worldDraw">What it draws with.</param>
        /// <param name="entityId">The entity.</param>
        /// <param name="type">Whether it is warm, under the cursor or hot.</param>
        /// <param name="imageGripPoint">Null.</param>
        /// <param name="gripSizeInPixels">GRIPSIZE.</param>
        /// <returns>True where it was drawn; false from the base.</returns>
        public virtual bool ViewportDraw(
            ViewportDraw worldDraw,
            ObjectId entityId,
            DrawType type,
            Point3d? imageGripPoint,
            int gripSizeInPixels
        ) => false;
    }

    /// <summary>A list of <see cref="GripData"/>.</summary>
    public sealed class GripDataCollection : DisposableWrapper, ICollection<GripData>
    {
        private readonly List<GripData> _items = new List<GripData>();

        /// <summary>Makes an empty list.</summary>
        public GripDataCollection() { }

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Count;

        /// <summary>Gets false.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets a grip by its place.</summary>
        /// <param name="i">The place, from 0.</param>
        public GripData this[int i] => _items[i];

        /// <summary>Adds a grip at the end.</summary>
        /// <param name="gripData">The grip.</param>
        public void Add(GripData gripData)
        {
            ArgumentNullException.ThrowIfNull(gripData);
            _items.Add(gripData);
        }

        /// <summary>Takes every grip away.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Gets whether a grip is among them.</summary>
        /// <param name="gripData">The grip.</param>
        /// <returns>True when it is.</returns>
        public bool Contains(GripData gripData) => _items.Contains(gripData);

        /// <summary>Copies the grips into an array.</summary>
        /// <param name="A_0">The array.</param>
        /// <param name="A_1">The place in it of the first.</param>
        public void CopyTo(GripData[] A_0, int A_1) => _items.CopyTo(A_0, A_1);

        /// <summary>Takes a grip away.</summary>
        /// <param name="gripData">The grip.</param>
        /// <returns>True where it was there.</returns>
        public bool Remove(GripData gripData) => _items.Remove(gripData);

        /// <summary>Walks the grips in order.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator<GripData> GetEnumerator() => _items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }

    /// <summary>One of the ways a grip can be dragged, as AutoCAD's <c>GripMode</c>: a row of the grip's menu.</summary>
    public partial class GripMode : DisposableWrapper
    {
        /// <summary>Makes a mode of the number 1, with no words.</summary>
        public GripMode() { }

        /// <summary>Gets or sets the number that tells the mode from the grip's others.</summary>
        public uint ModeId { get; set; } = 1;

        /// <summary>Gets or sets the words of the menu.</summary>
        public string DisplayString { get; set; } = string.Empty;

        /// <summary>Gets or sets what choosing it does: a drag, or the move at once.</summary>
        public ActionType Action { get; set; }
    }

    /// <summary>A list of <see cref="GripMode"/>.</summary>
    public sealed class GripModeCollection : DisposableWrapper, ICollection<GripMode>
    {
        private readonly List<GripMode> _items = new List<GripMode>();

        /// <summary>Makes an empty list.</summary>
        public GripModeCollection() { }

        /// <summary>Gets how many there are.</summary>
        public int Count => _items.Count;

        /// <summary>Gets false.</summary>
        public bool IsReadOnly => false;

        /// <summary>Gets a mode by its place.</summary>
        /// <param name="i">The place, from 0.</param>
        public GripMode this[int i] => _items[i];

        /// <summary>Adds a mode at the end.</summary>
        /// <param name="gripMode">The mode.</param>
        public void Add(GripMode gripMode)
        {
            ArgumentNullException.ThrowIfNull(gripMode);
            _items.Add(gripMode);
        }

        /// <summary>Takes every mode away.</summary>
        public void Clear() => _items.Clear();

        /// <summary>Gets whether a mode is among them.</summary>
        /// <param name="gripMode">The mode.</param>
        /// <returns>True when it is.</returns>
        public bool Contains(GripMode gripMode) => _items.Contains(gripMode);

        /// <summary>Copies the modes into an array.</summary>
        /// <param name="A_0">The array.</param>
        /// <param name="A_1">The place in it of the first.</param>
        public void CopyTo(GripMode[] A_0, int A_1) => _items.CopyTo(A_0, A_1);

        /// <summary>Takes a mode away.</summary>
        /// <param name="gripMode">The mode.</param>
        /// <returns>True where it was there.</returns>
        public bool Remove(GripMode gripMode) => _items.Remove(gripMode);

        /// <summary>Walks the modes in order.</summary>
        /// <returns>The walker.</returns>
        public IEnumerator<GripMode> GetEnumerator() => _items.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => _items.GetEnumerator();
    }

    /// <summary>
    /// The modes of the grips of a class of objects, as AutoCAD's <c>MultiModesGripPE</c>, given the class by
    /// <see cref="RXClass.AddX"/>. It goes with a <see cref="GripOverrule"/> that gives <see cref="GripData"/>.
    /// </summary>
    public abstract partial class MultiModesGripPE : RXObject
    {
        /// <summary>Makes one.</summary>
        public MultiModesGripPE()
            : base(true) { }

        /// <summary>Adds the modes of a grip to a list, and says which is current.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="gripData">The grip.</param>
        /// <param name="modes">Where the modes are added.</param>
        /// <param name="curMode">The number of the current mode.</param>
        /// <returns>True where the grip has modes; false from the base.</returns>
        public virtual bool GetGripModes(
            Entity entity,
            GripData gripData,
            GripModeCollection modes,
            ref uint curMode
        ) => false;

        /// <summary>Gets the number of the current mode of a grip.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="gripData">The grip.</param>
        /// <returns>What <see cref="GetGripModes"/> says.</returns>
        public virtual uint CurrentModeId(Entity entity, GripData gripData)
        {
            uint current = 0;
            using var modes = new GripModeCollection();
            GetGripModes(entity, gripData, modes, ref current);
            return current;
        }

        /// <summary>Gets the current mode of a grip.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="gripData">The grip.</param>
        /// <returns>The mode of <see cref="CurrentModeId"/>; null where there is none.</returns>
        public virtual GripMode CurrentMode(Entity entity, GripData gripData)
        {
            uint current = 0;
            var modes = new GripModeCollection();

            if (!GetGripModes(entity, gripData, modes, ref current))
            {
                return null;
            }

            current = CurrentModeId(entity, gripData);

            foreach (GripMode mode in modes)
            {
                if (mode.ModeId == current)
                {
                    return mode;
                }
            }

            return null;
        }

        /// <summary>Told as a mode is chosen from a grip's menu.</summary>
        /// <param name="entity">The entity.</param>
        /// <param name="gripData">The grip.</param>
        /// <param name="curMode">The number of the mode.</param>
        /// <returns>True where the mode is taken; false from the base.</returns>
        public virtual bool SetCurrentMode(Entity entity, GripData gripData, uint curMode) => false;
    }
}
