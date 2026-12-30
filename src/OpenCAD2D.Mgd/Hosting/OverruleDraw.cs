using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Runtime;

namespace OpenCAD2D.Hosting
{
    // The DrawableOverrules of tools, as the display of the app asks them.
    internal sealed class OverruleDraw : CadDrawOverrules
    {
        private static readonly OverruleDraw Instance = new();

        // How many calls of tools' drawing code this thread is in: what they draw is being made into a list, which a write
        // to the drawing would take apart.
        [ThreadStatic]
        private static int _drawing;

        // What was said once, not to be said at each object drawn.
        private static readonly HashSet<(Overrule, string)> Told = new();

        // Drawing code that calls itself (a drawable that draws itself, a transient shown from WorldDraw) is stopped this deep,
        // where the stack would overflow and take the app with it.
        private const int Deepest = 32;

        /// <summary>Gets whether a tool is being asked to draw, during which no drawing is written.</summary>
        internal static bool Drawing => _drawing > 0;

        // Calls a tool's code that draws.
        internal static void Draws(Type of, Action call)
        {
            if (_drawing >= Deepest)
            {
                throw new InvalidOperationException(of.Name + " is drawn from its own drawing without end.");
            }

            _drawing++;

            try
            {
                ToolOwner.Run(of.Assembly, call);
            }
            finally
            {
                _drawing--;
            }
        }

        // Puts in force what is added now, and draws every drawing shown again.
        internal static void Refresh()
        {
            bool any =
                Overrule.Overruling && Overrule.Added.Any(a => a.Overrule is DrawableOverrule or VisibilityOverrule);

            if (!any && Current == null)
            {
                return;
            }

            Set(any ? Instance : null);

            // Changed by code that draws: in force from the next drawing on, which is not asked for here, or an overrule that
            // adds one at every object would have the window draw for ever.
            if (!Drawing)
            {
                Told.Clear();
                Redraw();
            }
        }

        // Every drawing open is told that what it looks like changed with no edit.
        internal static void Redraw()
        {
            foreach (CadDocument drawing in Open())
            {
                drawing.RaiseShownChanged();
            }
        }

        // The overrules that take an object of a drawing, the first asked first.
        private static DrawableOverrule[] Of(DxfEntity entity, Func<RXObject> wrapper)
        {
            IReadOnlyList<(RXClass Target, Overrule Overrule)> added = Overrule.Added;
            RXClass kind = null;
            List<DrawableOverrule> taking = null;

            for (int i = 0; i < added.Count; i++)
            {
                if (
                    added[i].Overrule is DrawableOverrule overrule
                    && (kind ??= RXClasses.Of(entity)).IsDerivedFrom(added[i].Target)
                )
                {
                    // A filter of the app's own needs no guard: with one that takes nothing, 100,000 lines are listed in
                    // half the time.
                    bool takes = false;

                    if (overrule.AsksTool)
                    {
                        Told_Run(overrule, "IsApplicable", () => takes = overrule.Takes(entity, wrapper));
                    }
                    else
                    {
                        takes = overrule.Takes(entity, wrapper);
                    }

                    if (takes)
                    {
                        (taking ??= new List<DrawableOverrule>()).Add(overrule);
                    }
                }
            }

            return taking?.ToArray();
        }

        // The drawing being drawn, whose command line says what an overrule threw.
        [ThreadStatic]
        private static CadDocument _into;

        // A call of a tool whose failure is written on the command line once.
        private static bool Told_Run(Overrule overrule, string member, Action call)
        {
            try
            {
                Draws(overrule.GetType(), call);
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (System.Exception exception)
            {
                if (Told.Add((overrule, member)))
                {
                    GeometryHelperLog.Warn("OpenCAD2D.Mgd: an overrule threw.", exception);
                    CadDocument drawing = _into ?? HostApplicationServices.Here()?.Document;
                    (drawing == null ? null : HostApplicationServices.SessionFor(drawing))?.WriteCode(
                        "\n; error in " + overrule.GetType().Name + "." + member + ": " + exception.Message + "\n"
                    );
                }

                return false;
            }
        }

        internal override CadDrawnParts Draw(DxfEntity entity, CadOverruleContext context)
        {
            Database database = context.Document == null ? null : Database.Of(context.Document);

            // An entity of an external reference is one of that drawing: its handle names another object in this one.
            if (database != null && !ReferenceEquals(context.Database, context.Document.Database))
            {
                database = database.ReferenceOf(context.Database);
            }

            if (
                database == null
                || !ulong.TryParse(
                    entity.Handle,
                    NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture,
                    out ulong number
                )
            )
            {
                return null;
            }

            // Made where a filter or the drawing needs it.
            Entity made = null;
            Entity Wrapper()
            {
                if (made == null)
                {
                    made = database.Wrap(number, entity) as Entity;

                    if (made != null)
                    {
                        made.IsReadEnabled = true;
                    }
                }

                return made;
            }

            try
            {
                // Set before the filters are asked, so that one that throws is told where the drawing is.
                _into = context.Document;
                // What a VisibilityOverrule hides is not drawn.
                if (
                    Overrule.Added.Any(a => a.Overrule is VisibilityOverrule)
                    && Wrapper() is { } seen
                    && Overruled.First<VisibilityOverrule>(seen) is { } visibility
                )
                {
                    bool shown = true;
                    Told_Run(visibility, "Visibility", () => shown = visibility.Visibility(seen) == Visibility.Visible);

                    if (!shown)
                    {
                        return new CadDrawnParts { Parts = Array.Empty<CadDrawnPart>(), Done = () => { } };
                    }
                }

                DrawableOverrule[] chain = Of(entity, Wrapper);

                if (chain == null || Wrapper() == null)
                {
                    return null;
                }

                var picture = new ShapePicture(context.Database, entity);
                var shape = new ShapeContext(picture, database, context.IsPlot, context.InBlock);
                return Draw(chain, Wrapper(), picture, shape, out _);
            }
            catch (OperationCanceledException)
            {
                context.Stopped = true;
                return null;
            }
            finally
            {
                _into = null;
            }
        }

        // What the overrules of a chain draw for an object; whole is false where ViewportDraw was asked too.
        private static CadDrawnParts Draw(
            DrawableOverrule[] chain,
            Entity wrapper,
            ShapePicture picture,
            ShapeContext shape,
            out bool whole
        )
        {
            var traits = new ShapeTraits();
            traits.StartFrom(wrapper);
            var asked = new OverruleChain(chain, wrapper);
            traits.Chain = asked;
            DrawableOverrule first = chain[0];
            bool all = true;

            Told_Run(first, "SetAttributes", () => first.SetAttributes(wrapper, traits));
            var world = new ShapeWorldDraw(picture, traits, shape) { Chain = asked };

            if (!Told_Run(first, "WorldDraw", () => all = first.WorldDraw(wrapper, world)) && !picture.HasOwn)
            {
                picture.Own(picture.Target, Geometry.Matrix3d.Identity);
            }

            if (!all)
            {
                var view = new ShapeViewportDraw(picture, traits, shape) { Chain = asked };
                Told_Run(first, "ViewportDraw", () => first.ViewportDraw(wrapper, view));
            }

            whole = all;
            return new CadDrawnParts { Parts = picture.Parts, Done = picture.Done };
        }

        // An entity a tool shows for a while, as the overrules that take it draw it. False where what was drawn depends on
        // the view.
        internal static bool Shows(Entity entity, ShapePicture picture, ShapeContext context)
        {
            var own = (DxfEntity)entity.Dxf;
            DrawableOverrule[] chain = Current == null ? null : Of(own, () => entity);

            if (chain == null)
            {
                picture.Add(entity);
                return true;
            }

            // A new entity has the drawing's current values while the overrules read it, and they are taken off again.
            var undo = new List<Action>();
            entity.Shown(picture.Drawing, undo);

            try
            {
                var drawn = new ShapePicture(picture.Drawing, own);
                CadDrawnParts parts = Draw(chain, entity, drawn, context, out bool whole);

                foreach (CadDrawnPart part in parts.Parts)
                {
                    picture.Take(part, entity);
                }

                drawn.Done();
                return whole;
            }
            finally
            {
                for (int i = undo.Count - 1; i >= 0; i--)
                {
                    undo[i]();
                }
            }
        }

        // The view a drawing is looked at in, where a window shows it.
        internal static CadView ViewOf(CadDocument drawing)
        {
            CadCommandSession here = HostApplicationServices.Here();

            if (ReferenceEquals(here?.Document, drawing))
            {
                return here.View;
            }

            foreach (Document document in ApplicationServices.Core.Application.DocumentManager)
            {
                if (ReferenceEquals(document?.Session.Document, drawing))
                {
                    return document.Session.View;
                }
            }

            return null;
        }

        // The drawings open, the one a tool works in among them.
        private static IEnumerable<CadDocument> Open()
        {
            var open = new List<CadDocument>();

            foreach (Document document in ApplicationServices.Core.Application.DocumentManager)
            {
                if (document?.Session.Document is CadDocument drawing)
                {
                    open.Add(drawing);
                }
            }

            CadDocument here = HostApplicationServices.Here()?.Document;

            if (here != null && !open.Contains(here))
            {
                open.Add(here);
            }

            return open;
        }
    }
}
