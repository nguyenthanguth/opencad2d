using System;
using OpenCAD2D.DatabaseServices;

namespace OpenCAD2D.ApplicationServices
{
    namespace Core
    {
        public abstract partial class Application
        {
            private static readonly EventList IdleHandlers = new EventList();
            private static readonly EventList BeginQuitHandlers = new EventList();
            private static readonly EventList QuitWillStartHandlers = new EventList();
            private static readonly EventList QuitAbortedHandlers = new EventList();
            private static readonly EventList EnterModalHandlers = new EventList();
            private static readonly EventList LeaveModalHandlers = new EventList();

            private static CadDocuments _heardForIdle;
            private static CadDocuments _heardForQuit;

            private static CadDocuments Drawings =>
                CadCodeHost.Documents?.Invoke() ?? HostApplicationServices.Here()?.Documents;

            private static void HearIdle(object sender, EventArgs e)
            {
                if (IdleHandlers.IsEmpty)
                {
                    // The window watches for its idle moments only while somebody listens.
                    _heardForIdle.Idle -= HearIdle;
                    _heardForIdle = null;
                    return;
                }

                IdleHandlers.Invoke(h => ((EventHandler)h)(null, EventArgs.Empty));
            }

            /// <summary>Raised each time the window has nothing to do.</summary>
            public static event EventHandler Idle
            {
                add
                {
                    IdleHandlers.Add(value);
                    CadDocuments drawings = Drawings;

                    if (_heardForIdle == null && drawings != null)
                    {
                        _heardForIdle = drawings;
                        drawings.Idle += HearIdle;
                    }
                }
                remove
                {
                    IdleHandlers.Remove(value);

                    if (IdleHandlers.IsEmpty && _heardForIdle != null)
                    {
                        _heardForIdle.Idle -= HearIdle;
                        _heardForIdle = null;
                    }
                }
            }

            private static readonly EventList BeginDoubleClickHandlers = new EventList();

            /// <summary>
            /// Raised as a drawing is double-clicked, before what the double click does; <c>Location</c> is the point of the
            /// space shown.
            /// </summary>
            public static event BeginDoubleClickEventHandler BeginDoubleClick
            {
                add => BeginDoubleClickHandlers.Add(value);
                remove => BeginDoubleClickHandlers.Remove(value);
            }

            internal static void DoubleClicked(CadDocument document, GeometryHelper.Geometry.GeoPoint2 at)
            {
                var args = new BeginDoubleClickEventArgs(new Geometry.Point3d(at.X, at.Y, 0.0));
                BeginDoubleClickHandlers.Invoke(h => ((BeginDoubleClickEventHandler)h)(null, args));
            }

            /// <summary>Raised when the app is about to close, before anything is asked; a handler may refuse.</summary>
            public static event BeginQuitEventHandler BeginQuit
            {
                add
                {
                    BeginQuitHandlers.Add(value);
                    CadDocuments drawings = Drawings;

                    if (drawings != null && !ReferenceEquals(drawings, _heardForQuit))
                    {
                        _heardForQuit = drawings;
                        drawings.BeginQuit += (s, e) =>
                        {
                            var args = new BeginQuitEventArgs(e);
                            BeginQuitHandlers.Invoke(h => ((BeginQuitEventHandler)h)(null, args));
                        };
                    }
                }
                remove => BeginQuitHandlers.Remove(value);
            }

            /// <summary>Raised once the drawings are let go, as the app ends.</summary>
            public static event EventHandler QuitWillStart
            {
                add => QuitWillStartHandlers.Add(value);
                remove => QuitWillStartHandlers.Remove(value);
            }

            /// <summary>Raised where the app stays open after all: a handler or the user refused.</summary>
            public static event EventHandler QuitAborted
            {
                add => QuitAbortedHandlers.Add(value);
                remove => QuitAbortedHandlers.Remove(value);
            }

            /// <summary>Raised as a tool's modal dialog opens.</summary>
            public static event EventHandler EnterModal
            {
                add => EnterModalHandlers.Add(value);
                remove => EnterModalHandlers.Remove(value);
            }

            /// <summary>Raised as a tool's modal dialog closes.</summary>
            public static event EventHandler LeaveModal
            {
                add => LeaveModalHandlers.Add(value);
                remove => LeaveModalHandlers.Remove(value);
            }

            internal static void Quitting(bool starts)
            {
                if (starts)
                {
                    Dialogs.KeepLeft();
                }

                Windows.PaletteSets.Quitting(starts);

                (starts ? QuitWillStartHandlers : QuitAbortedHandlers).Invoke(h =>
                    ((EventHandler)h)(null, EventArgs.Empty)
                );
            }

            internal static void Modal(bool enters) =>
                (enters ? EnterModalHandlers : LeaveModalHandlers).Invoke(h =>
                    ((EventHandler)h)(null, EventArgs.Empty)
                );
        }
    }
}
