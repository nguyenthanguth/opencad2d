using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.GraphicsInterface
{
    /// <summary>
    /// Shows drawables over a drawing for a while, as AutoCAD's <c>TransientManager</c>: markers while a dialog is open, a
    /// preview beside the cursor, a list of found places. What is shown is of the drawing that was active when it was added,
    /// drawn over the drawing as it was then or at the last <see cref="UpdateTransient"/>, and is never saved, picked,
    /// snapped, plotted or counted in the extents. It goes with the drawing, and with the tool that is unloaded.
    /// </summary>
    public class TransientManager : DisposableWrapper
    {
        // One drawable shown, and what it drew.
        private sealed class Shown
        {
            public Drawable Drawable;
            public TransientDrawingMode Mode;
            public int Sub;
            public Assembly Owner;
            public readonly List<Drawable> Children = new();
            public IReadOnlyList<DisplayItem2> Items;
            public bool ByView;
            public (double, double, double, double) View;
        }

        // The transients of each drawing, in the order added; a drawing let go takes its own with it.
        private static readonly ConditionalWeakTable<CadDocument, List<Shown>> All = new();
        private static TransientManager s_current;

        /// <summary>Makes a manager.</summary>
        /// <param name="unmanagedPointer">Not used.</param>
        protected TransientManager(IntPtr unmanagedPointer)
            : base(true) { }

        /// <summary>Gets or sets the manager in use.</summary>
        public static TransientManager CurrentTransientManager
        {
            get => s_current ??= new TransientManager(IntPtr.Zero);
            set => s_current = value ?? throw new NullReferenceException();
        }

        /// <summary>
        /// Shows a drawable over the active drawing. One already shown stays as it was added. The viewport numbers are not
        /// used: it is shown in the view looked at.
        /// </summary>
        /// <param name="added">An entity, in a drawing or not, or a drawable of the tool's own.</param>
        /// <param name="mode">Where among what is shown: highlighted, over everything.</param>
        /// <param name="subDrawingMode">The order among those of the mode, the higher drawn later.</param>
        /// <param name="viewportNumbers">Not used, but not null.</param>
        /// <returns>False for <see cref="TransientDrawingMode.Count"/> and with no drawing.</returns>
        public bool AddTransient(
            Drawable added,
            TransientDrawingMode mode,
            int subDrawingMode,
            IntegerCollection viewportNumbers
        )
        {
            if (added == null || viewportNumbers == null)
            {
                throw new NullReferenceException();
            }

            CadDocument drawing = Active();

            if (mode == TransientDrawingMode.Count || drawing == null)
            {
                return false;
            }

            List<Shown> shown = All.GetOrCreateValue(drawing);

            if (Find(added) == null)
            {
                var one = new Shown
                {
                    Drawable = added,
                    Mode = mode,
                    Sub = subDrawingMode,
                    Owner = ToolOwner.Caller(),
                };
                Draw(drawing, one);
                shown.Add(one);
                CadTransients.Shown = Read;
                drawing.RaiseShownChanged();
            }

            return true;
        }

        /// <summary>Shows a drawable with one already shown, which it goes with.</summary>
        /// <param name="added">The drawable.</param>
        /// <param name="parent">The one it goes with.</param>
        /// <returns>True.</returns>
        public bool AddChildTransient(Drawable added, Drawable parent)
        {
            if (added == null || parent == null)
            {
                throw new NullReferenceException();
            }

            if (Find(parent) is (CadDocument drawing, Shown one) && !one.Children.Contains(added))
            {
                one.Children.Add(added);
                Draw(drawing, one);
                drawing.RaiseShownChanged();
            }

            return true;
        }

        /// <summary>Draws a transient again, as it is now.</summary>
        /// <param name="updated">The drawable; nothing happens where it is not shown.</param>
        /// <param name="viewportNumbers">Not used, but not null.</param>
        public void UpdateTransient(Drawable updated, IntegerCollection viewportNumbers)
        {
            if (updated == null || viewportNumbers == null)
            {
                throw new NullReferenceException();
            }

            if (Find(updated) is (CadDocument drawing, Shown one))
            {
                Draw(drawing, one);
                drawing.RaiseShownChanged();
            }
        }

        /// <summary>Draws a child transient again.</summary>
        /// <param name="updated">The child.</param>
        /// <param name="parent">The one it goes with.</param>
        public void UpdateChildTransient(Drawable updated, Drawable parent)
        {
            if (updated == null || parent == null)
            {
                throw new NullReferenceException();
            }

            if (Find(parent) is (CadDocument drawing, Shown one) && one.Children.Contains(updated))
            {
                Draw(drawing, one);
                drawing.RaiseShownChanged();
            }
        }

        /// <summary>Takes a transient away, with its children.</summary>
        /// <param name="erased">The drawable.</param>
        /// <param name="viewportNumbers">Not used, but not null.</param>
        /// <returns>False where it is not shown.</returns>
        public bool EraseTransient(Drawable erased, IntegerCollection viewportNumbers)
        {
            if (erased == null || viewportNumbers == null)
            {
                throw new NullReferenceException();
            }

            if (Find(erased) is (CadDocument drawing, Shown one))
            {
                All.GetOrCreateValue(drawing).Remove(one);
                drawing.RaiseShownChanged();
                return true;
            }

            return false;
        }

        /// <summary>Takes a child transient away.</summary>
        /// <param name="erased">The child.</param>
        /// <param name="parent">The one it goes with.</param>
        /// <returns>False where the parent is shown and has no such child; true where the parent is not shown.</returns>
        public bool EraseChildTransient(Drawable erased, Drawable parent)
        {
            if (erased == null || parent == null)
            {
                throw new NullReferenceException();
            }

            // AutoCAD 2021 answers true of a parent that is not shown.
            if (Find(parent) is not (CadDocument drawing, Shown one))
            {
                return true;
            }

            if (!one.Children.Remove(erased))
            {
                return false;
            }

            Draw(drawing, one);
            drawing.RaiseShownChanged();
            return true;
        }

        /// <summary>Takes away the transients of a mode and an order.</summary>
        /// <param name="mode">The mode.</param>
        /// <param name="subDrawingMode">The order.</param>
        /// <param name="viewportNumbers">Not used, but not null.</param>
        /// <returns>True, also where there was none.</returns>
        public bool EraseTransients(TransientDrawingMode mode, int subDrawingMode, IntegerCollection viewportNumbers)
        {
            ArgumentNullException.ThrowIfNull(viewportNumbers);
            CadDocument drawing = Active();

            if (
                drawing != null
                && All.TryGetValue(drawing, out List<Shown> shown)
                && shown.RemoveAll(s => s.Mode == mode && s.Sub == subDrawingMode) > 0
            )
            {
                drawing.RaiseShownChanged();
            }

            return true;
        }

        /// <summary>
        /// Gives an order of a mode to draw in: where 0 is given it becomes 128 and the answer is 2, else the order stays
        /// and the answer is 1, as AutoCAD 2021 answers.
        /// </summary>
        /// <param name="mode">The mode.</param>
        /// <param name="viewportNumbers">Not used, but not null.</param>
        /// <param name="subDrawingMode">The order wanted.</param>
        /// <returns>How many orders were given.</returns>
        public int GetFreeSubDrawingMode(
            TransientDrawingMode mode,
            IntegerCollection viewportNumbers,
            ref int subDrawingMode
        )
        {
            ArgumentNullException.ThrowIfNull(viewportNumbers);

            if (subDrawingMode != 0)
            {
                return 1;
            }

            subDrawingMode = 128;
            return 2;
        }

        private static CadDocument Active() =>
            HostApplicationServices.Here()?.Document ?? HostApplicationServices.ActiveDocument?.Invoke();

        // The transient of a drawable, of whatever drawing.
        private static (CadDocument, Shown)? Find(Drawable drawable)
        {
            foreach (KeyValuePair<CadDocument, List<Shown>> drawing in All)
            {
                Shown one = drawing.Value.FirstOrDefault(s => ReferenceEquals(s.Drawable, drawable));

                if (one != null)
                {
                    return (drawing.Key, one);
                }
            }

            return null;
        }

        private static (double, double, double, double) ViewKey(CadView view) =>
            view == null ? default : (view.CenterX, view.CenterY, view.PixelsPerUnit, view.Twist);

        // What a drawable and its children draw, kept.
        private static void Draw(CadDocument drawing, Shown one)
        {
            var picture = new ShapePicture(drawing.Database);
            var context = new ShapeContext(picture, Database.Of(drawing), false, false);
            one.ByView = false;

            foreach (Drawable drawable in one.Children.Prepend(one.Drawable))
            {
                try
                {
                    one.ByView |= !DrawOne(drawable, picture, context);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (System.Exception exception)
                {
                    HostApplicationServices
                        .SessionFor(drawing)
                        ?.WriteCode(
                            "\n; error in " + drawable.GetType().Name + ".WorldDraw: " + exception.Message + "\n"
                        );
                }
            }

            var builder = new DisplayBuilder(drawing.Database, drawing);
            one.Items = picture.Items(builder);
            one.View = ViewKey(OverruleDraw.ViewOf(drawing));
        }

        // False where what was drawn depends on the view.
        private static bool DrawOne(Drawable drawable, ShapePicture picture, ShapeContext context)
        {
            var traits = new ShapeTraits();

            // Overrules take the entities a tool shows as they take any others.
            if (drawable is Entity entity)
            {
                return OverruleDraw.Shows(entity, picture, context);
            }

            bool whole = true;
            OverruleDraw.Draws(drawable.GetType(), () =>
            {
                drawable.SetAttributes(traits);
                whole = drawable.WorldDraw(new ShapeWorldDraw(picture, traits, context));

                if (!whole)
                {
                    drawable.ViewportDraw(new ShapeViewportDraw(picture, traits, context));
                }
            });
            return whole;
        }

        // What is shown over a drawing, the lowest first: by mode, by order within it, then as added. What depends on the
        // view is drawn again where the view changed.
        private static IReadOnlyList<CadTransient> Read(CadDocument drawing)
        {
            if (!All.TryGetValue(drawing, out List<Shown> shown) || shown.Count == 0)
            {
                return null;
            }

            CadView view = OverruleDraw.ViewOf(drawing);

            foreach (Shown one in shown)
            {
                if (one.ByView && one.View != ViewKey(view))
                {
                    Draw(drawing, one);
                }
            }

            return shown
                .OrderBy(s => Rank(s.Mode))
                .ThenBy(s => s.Sub)
                .Select(s => new CadTransient { Items = s.Items, Highlight = s.Mode == TransientDrawingMode.Highlight })
                .ToList();
        }

        private static int Rank(TransientDrawingMode mode) =>
            mode == TransientDrawingMode.DirectTopmost ? 10 : (int)mode;

        // A tool that is unloaded leaves nothing shown.
        internal static void Forget(IReadOnlyList<Assembly> assemblies)
        {
            foreach (KeyValuePair<CadDocument, List<Shown>> drawing in All.ToArray())
            {
                if (drawing.Value.RemoveAll(s => assemblies.Contains(s.Owner)) > 0)
                {
                    drawing.Key.RaiseShownChanged();
                }
            }
        }
    }
}
