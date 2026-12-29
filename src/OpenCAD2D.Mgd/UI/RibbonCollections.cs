using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using OpenCAD2D.Hosting;

namespace OpenCAD2D.UI
{
    /// <summary>The tabs of a ribbon, left to right: AutoCAD's <c>RibbonTabCollection</c>.</summary>
    public class RibbonTabCollection : ObservableCollection<RibbonTab>
    {
        private readonly RibbonControl _control;

        /// <summary>Makes a list of tabs of no ribbon.</summary>
        public RibbonTabCollection() { }

        internal RibbonTabCollection(RibbonControl control) => _control = control;

        /// <inheritdoc/>
        protected override void InsertItem(int index, RibbonTab item)
        {
            Own(item);
            base.InsertItem(index, item);
        }

        /// <inheritdoc/>
        protected override void SetItem(int index, RibbonTab item)
        {
            RibbonTab old = this[index];
            Own(item);
            base.SetItem(index, item);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void RemoveItem(int index)
        {
            RibbonTab old = this[index];
            base.RemoveItem(index);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void ClearItems()
        {
            RibbonTab[] old = this.ToArray();
            base.ClearItems();

            foreach (RibbonTab tab in old)
            {
                Leave(tab);
            }
        }

        /// <inheritdoc/>
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnCollectionChanged(e);
            ToolRibbon.Changed();
        }

        private void Own(RibbonTab tab)
        {
            if (tab == null)
            {
                throw new ArgumentNullException("item");
            }

            tab.Owner = ToolOwner.Caller();

            if (_control != null)
            {
                tab.RibbonControl = _control;
            }
        }

        private void Leave(RibbonTab tab)
        {
            if (_control != null && !Contains(tab))
            {
                _control.Left(tab);
                tab.RibbonControl = null;
            }
        }
    }

    /// <summary>The panels of a ribbon tab, left to right: AutoCAD's <c>RibbonPanelCollection</c>.</summary>
    public class RibbonPanelCollection : ObservableCollection<RibbonPanel>
    {
        private readonly RibbonTab _tab;

        /// <summary>Makes a list of panels of no tab.</summary>
        public RibbonPanelCollection() { }

        internal RibbonPanelCollection(RibbonTab tab) => _tab = tab;

        /// <inheritdoc/>
        protected override void InsertItem(int index, RibbonPanel item)
        {
            Own(item);
            base.InsertItem(index, item);
        }

        /// <inheritdoc/>
        protected override void SetItem(int index, RibbonPanel item)
        {
            RibbonPanel old = this[index];
            Own(item);
            base.SetItem(index, item);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void RemoveItem(int index)
        {
            RibbonPanel old = this[index];
            base.RemoveItem(index);
            Leave(old);
        }

        /// <inheritdoc/>
        protected override void ClearItems()
        {
            RibbonPanel[] old = this.ToArray();
            base.ClearItems();

            foreach (RibbonPanel panel in old)
            {
                Leave(panel);
            }
        }

        /// <inheritdoc/>
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnCollectionChanged(e);
            ToolRibbon.Changed();
        }

        private void Own(RibbonPanel panel)
        {
            if (panel == null)
            {
                throw new ArgumentNullException("item");
            }

            panel.Owner = ToolOwner.Caller();

            if (_tab != null)
            {
                panel.Tab = _tab;
            }
        }

        private void Leave(RibbonPanel panel)
        {
            if (_tab != null && panel.Tab == _tab && !Contains(panel))
            {
                panel.Tab = null;
            }
        }
    }

    /// <summary>
    /// The items of a panel or a row panel, in their order: AutoCAD's <c>RibbonItemCollection</c>. A null item may be in the
    /// list and is not drawn.
    /// </summary>
    public class RibbonItemCollection : ObservableCollection<RibbonItem>
    {
        /// <summary>Makes a list of items of no panel.</summary>
        public RibbonItemCollection() { }

        /// <inheritdoc/>
        protected override void InsertItem(int index, RibbonItem item)
        {
            Own(item);
            base.InsertItem(index, item);
        }

        /// <inheritdoc/>
        protected override void SetItem(int index, RibbonItem item)
        {
            Own(item);
            base.SetItem(index, item);
        }

        /// <inheritdoc/>
        protected override void OnCollectionChanged(NotifyCollectionChangedEventArgs e)
        {
            base.OnCollectionChanged(e);
            ToolRibbon.Changed();
        }

        private static void Own(RibbonItem item)
        {
            if (item != null)
            {
                item.Owner = ToolOwner.Caller();
            }
        }
    }

    // Whose code put something on the ribbon, so that unloading a tool takes away what it made: the nearest caller that is a
    // tool, told by its reference to this library. What the app's own code adds has no owner.
    internal static class ToolOwner
    {
        private static readonly ConditionalWeakTable<Assembly, object> Known =
            new ConditionalWeakTable<Assembly, object>();

        internal static Assembly Caller()
        {
            var trace = new StackTrace(false);
            Assembly library = typeof(ToolOwner).Assembly;

            for (int i = 0; i < trace.FrameCount; i++)
            {
                Assembly assembly = trace.GetFrame(i).GetMethod()?.DeclaringType?.Assembly;

                if (assembly != null && assembly != library && IsTool(assembly))
                {
                    return assembly;
                }
            }

            return null;
        }

        private static bool IsTool(Assembly assembly) =>
            (bool)
                Known.GetValue(assembly, a =>
                    a.GetReferencedAssemblies().Any(r => r.Name == typeof(ToolOwner).Assembly.GetName().Name)
                );
    }
}
