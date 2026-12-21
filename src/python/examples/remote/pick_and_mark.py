"""Asks you to pick a point in a running OpenCAD2D, and draws a circle of radius 50 there.

Run outside the app, with "Allow other programs to connect" on in Options (OpenCAD2D tab): python pick_and_mark.py
It waits up to a minute for you to click on the canvas or type a point, then zooms to the extents. Esc in the app
cancels the pick: the script says so and returns 1.
"""

import sys

from opencad2d.cad import App, connect
from OpenCAD2D.Remote import CadRemoteException
from System import TimeSpan  # a CLR namespace imports only once opencad2d has started .NET, so below it

PICK_TIMEOUT = TimeSpan.FromSeconds(60)  # a pick with no time limit would wait for ever, and Ctrl+C cannot end it


def main(cad: App) -> int:
    drawing = cad.active_drawing
    if drawing is None:  # the app has no drawing open
        drawing = cad.new()
    try:
        # drawing.net is the CadRemoteDocument: its PickPoint takes the time limit that drawing.pick_point does not.
        centre = drawing.net.PickPoint("Pick the centre", timeout=PICK_TIMEOUT)
    except CadRemoteException as error:
        if not error.IsCancelled:
            raise
        print("Cancelled.")
        return 1
    drawing.add_circle(centre, 50)
    drawing.commit()
    cad.run_command(drawing, "ZOOM E\n")  # "\n" is Enter
    print(f"circle at {centre.X:.3f},{centre.Y:.3f}")
    return 0


if __name__ == "__main__":
    with connect() as cad:
        sys.exit(main(cad))
