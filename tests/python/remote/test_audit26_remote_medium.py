"""Audit 26 MEDIUM rows (remote): #44, #45, #48."""

from __future__ import annotations

import threading
import time
from pathlib import Path
from typing import Any

import pytest


def test_row44_remote_r12_commit_aligns_handles_via_tickets(app: Any, tmp_path: Path) -> None:
    from opencad2d.cad import App, new_file

    r12 = tmp_path / "r12.dxf"
    blank = new_file()
    blank.save_as(str(r12), version="AC1009")

    with App(app) as cad_app:
        d = cad_app.open(str(r12))
        m = d.add_mtext("hi", (0, 0), 5.0)
        ln = d.add_line((0, 0), (10, 0))
        handles = d.commit()
        # MTEXT produces no handle in R12; ln must receive its real handle, NOT stay "~2".
        assert len(handles) == 1
        assert m.handle == "~1"
        assert ln.handle == handles[0]
        assert d.entity(ln.handle).dxf_type == "LINE"


def test_row45_remote_to_coco_bad_path_does_not_leak_snapshot(app: Any, tmp_path: Path) -> None:
    from opencad2d.cad import App

    with App(app) as cad_app:
        d = cad_app.new()
        d.add_line((0, 0), (100, 0))
        d.commit()

        with pytest.raises(TypeError):
            d.to_coco(123)  # type: ignore[arg-type]

        # Next render_png must not use a leaked stale snapshot: add a big red solid fill and render.
        assert d._backend._snapshot is None  # type: ignore[attr-defined]


def test_row48_remote_pick_object_and_pick_point_return_none_on_enter(server: Any, app: Any) -> None:
    from opencad2d.cad import App

    with App(app) as cad_app:
        d = cad_app.new()
        d.add_line((0, 0), (100, 0))
        d.commit()

        answers: list[str] = []
        timer = threading.Timer(0.5, lambda: answers.append(server.send("type")))
        timer.start()
        picked = d.pick_object("Pick a line")
        timer.join()
        assert answers == ["DONE"]
        assert picked is None

        answers2: list[str] = []
        timer2 = threading.Timer(0.5, lambda: answers2.append(server.send("type")))
        timer2.start()
        pt = d.pick_point("Pick a point")
        timer2.join()
        assert answers2 == ["DONE"]
        assert pt is None
