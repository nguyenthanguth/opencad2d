"""Regression tests for audit12 findings in ``src/python`` over the Remote backend."""

from __future__ import annotations

import threading
import time
from collections.abc import Iterator
from pathlib import Path
from typing import Any

import numpy as np
import pytest

from GeometryHelper.Dxf import DxfDatabase, DxfHatch, DxfHatchLoopTypes
from GeometryHelper.Geometry import GeoPoint2, GeoPoint3
from opencad2d.cad import App


@pytest.fixture
def cad_app(app: Any) -> Iterator[App]:
    with App(app) as made:
        yield made


def _answer_later(server: Any, text: str, delay: float = 0.4) -> tuple[threading.Timer, list[str]]:
    answers: list[str] = []
    timer = threading.Timer(delay, lambda: answers.append(server.send(text)))
    timer.start()
    return timer, answers


# ---- Row #2 (HIGH): Entity returned by add_* usable for modify / color / move after commit() over Remote ------------


def test_row2_added_entity_can_be_modified_and_moved_after_commit_on_remote(cad_app: App) -> None:
    """Row #2 & Round 3 Probes A-D: modifying color/layer/.net and calling move() on an Entity returned by add_*
    work on Remote without dropping edits or replacing .net."""
    drawing = cad_app.new()
    drawing.layers.add("Steel", color=3)
    drawing.commit()

    # Probe B: held = c.net; commit(); c.color = 3; held.Radius = 30; modify(c); commit()
    circle_b = drawing.add_circle((50, 50), 10)
    held_b = circle_b.net
    # Probe C: commit(); c.net.Radius = 30; c.color = 3; modify(c); commit()
    circle_c = drawing.add_circle((150, 50), 10)
    line = drawing.add_line((0, 0), (100, 0))
    drawing.commit()

    circle_b.color = 3
    held_b.Radius = 30.0
    drawing.modify(circle_b)

    circle_c.net.Radius = 30.0
    circle_c.color = 3
    drawing.modify(circle_c)

    line.color = 1
    line.layer = "Steel"
    drawing.commit()

    assert circle_b.net is held_b
    rb = drawing.entity(circle_b.handle)
    assert rb.net.Radius == pytest.approx(30.0)
    assert rb.color == 3

    rc = drawing.entity(circle_c.handle)
    assert rc.net.Radius == pytest.approx(30.0)
    assert rc.color == 3

    assert drawing.entity(line.handle).color == 1
    assert drawing.entity(line.handle).layer == "Steel"

    moved = drawing.move([line], (10, 5))
    assert len(moved) == 1
    assert moved[0].net.StartPoint.X == pytest.approx(10.0)
    assert moved[0].net.StartPoint.Y == pytest.approx(5.0)


def test_row2_round4_polyline_text_mtext_dimension_and_queue_survival_on_remote(cad_app: App) -> None:
    """Round 4 Lead #1: added LWPOLYLINE, TEXT, MTEXT and DIMENSION support .color and .net+modify() on Remote,
    and a carry failure raises ValueError without dropping other queued work."""
    drawing = cad_app.new()
    drawing.text_styles.add("NOTE", font="romans.shx")
    drawing.commit()

    poly = drawing.add_polyline([(0, 0), (10, 0)], closed=False)
    text = drawing.add_text("hi", (0, 20), 2.5)
    mtext = drawing.add_mtext("hello", (0, 40), 2.5)
    dim = drawing.add_aligned_dim((0, 0), (10, 0), (5, 5))
    boundary = drawing.add_circle((80, 80), 10)
    hatch = drawing.add_hatch(boundary)
    drawing.commit()

    # Batch 1: .color on all 4 entity kinds together with a newly queued line.
    poly.color = 3
    text.color = 2
    mtext.color = 4
    dim.color = 5
    batch_line = drawing.add_line((0, 60), (20, 60))
    batch_handles = drawing.commit()

    assert batch_handles == [batch_line.handle]
    assert drawing.entity(poly.handle).color == 3
    assert drawing.entity(text.handle).color == 2
    assert drawing.entity(mtext.handle).color == 4
    assert drawing.entity(dim.handle).color == 5
    assert drawing.entity(batch_line.handle).dxf_type == "LINE"

    # Batch 2: .net edits + modify() on LWPOLYLINE, TEXT (style), MTEXT (style), DIMENSION (point).
    poly.net.SetPointAt(1, GeoPoint2(25.0, 0.0))
    poly.net.AddVertexAt(2, GeoPoint2(25.0, 10.0), 0.0, 0.0, 0.0)
    drawing.modify(poly)

    text.net.TextStyleName = "NOTE"
    text.net.TextString = "updated"
    drawing.modify(text)

    mtext.net.TextStyleName = "NOTE"
    mtext.net.Contents = "updated"
    drawing.modify(mtext)

    dim.net.XLine2Point = GeoPoint3(20.0, 0.0, 0.0)
    drawing.modify(dim)

    drawing.commit()

    r_poly = drawing.entity(poly.handle).net
    assert r_poly.NumberOfVertices == 3
    assert r_poly.GetPoint2dAt(2).X == pytest.approx(25.0)
    assert r_poly.GetPoint2dAt(2).Y == pytest.approx(10.0)

    r_text = drawing.entity(text.handle).net
    assert r_text.TextStyleName == "NOTE"
    assert r_text.TextString == "updated"

    r_mtext = drawing.entity(mtext.handle).net
    assert r_mtext.TextStyleName == "NOTE"
    assert r_mtext.Contents == "updated"

    r_dim = drawing.entity(dim.handle).net
    assert r_dim.Measurement == pytest.approx(20.0)

    # Batch 3: a failure carrying one orphan must raise ValueError and leave a line queued in the same batch intact.
    surviving = drawing.add_line((0, 100), (30, 100))
    text.net.TextStyleName = "NO_SUCH_STYLE"
    drawing.modify(text)
    with pytest.raises(ValueError):
        drawing.commit()

    # The surviving line queued in that batch must still commit cleanly on the next commit().
    committed = drawing.commit()
    assert committed == [surviving.handle]
    assert drawing.entity(surviving.handle).dxf_type == "LINE"

    # Even complex .net mutations like DxfHatch.AppendLoop now carry over cleanly via Modify(handle, entity).
    import System

    assert isinstance(hatch.net, DxfHatch)
    before_loops = int(hatch.net.NumberOfLoops)
    hatch.net.AppendLoop(
        DxfHatchLoopTypes.Default,
        System.Array[GeoPoint2]([GeoPoint2(0.0, 0.0), GeoPoint2(5.0, 0.0), GeoPoint2(5.0, 5.0)]),
        System.Array[System.Double]([0.0, 0.0, 0.0]),
    )
    drawing.modify(hatch)
    drawing.commit()
    assert int(drawing.entity(hatch.handle).net.NumberOfLoops) == before_loops + 1


# ---- Row #22 (MEDIUM): _RemoteBackend.commit aligns handles by ticket when an earlier insert produces no handle ------


def test_row22_remote_commit_maps_handles_by_ticket_on_r12_drawing(cad_app: App, tmp_path: Path) -> None:
    """Row #22: in an R12 drawing where MTEXT yields no handle, the subsequent LINE must still receive its real handle."""
    r12_path = tmp_path / "r12.dxf"
    db = DxfDatabase("AC1027")
    db.Save(str(r12_path), "AC1009")

    drawing = cad_app.open(str(r12_path))
    mtext = drawing.add_mtext("hello", (0, 0), 5.0)
    line = drawing.add_line((0, 0), (10, 0))
    handles = drawing.commit()

    # MTEXT in R12 is exploded into TEXTs and gets no single handle; LINE must get the real handle, not stay '~2'.
    assert len(handles) == 1
    assert line.handle == handles[0]
    assert not line.handle.startswith("~")
    assert mtext.handle != line.handle


# ---- Row #23 (MEDIUM): failed to_coco must not leak stale _snapshot to subsequent render -----------------------------


def test_row23_remote_failed_to_coco_does_not_leak_stale_snapshot(cad_app: App, tmp_path: Path) -> None:
    """Row #23: a failed to_coco call on Remote must not leave a cached _snapshot that renders stale geometry."""
    drawing = cad_app.new()
    drawing.add_line((0, 0), (100, 0), color=1)
    drawing.commit()

    with pytest.raises(TypeError):
        drawing.to_coco(123)  # type: ignore[arg-type]

    # Add a bright green circle after the failed to_coco; render_png must include it, not use a stale snapshot.
    drawing.add_circle((50, 50), 40, color=3)
    drawing.commit()

    png_after = tmp_path / "after.png"
    drawing.render_png(str(png_after), width=200)
    fresh = drawing.render_image(width=200)

    # Check directly that green channel (color 3) appears in the PNG written right after failed to_coco.
    from test_k1_render_headless import _decode_png  # pyright: ignore[reportPrivateUsage]

    decoded = _decode_png(png_after.read_bytes())
    assert decoded[:, :, 1].max() > 100
    assert np.array_equal(decoded, fresh)


# ---- Row #26 (MEDIUM): Remote pick_object and pick_point return None on Enter ----------------------------------------


def test_row26_remote_pick_object_and_pick_point_return_none_on_enter(server: Any, cad_app: App) -> None:
    """Row #26: pressing Enter (empty pick) on Remote pick_object / pick_point must return None, matching Drawing API."""
    drawing = cad_app.new()
    drawing.add_line((0, 0), (100, 0))
    drawing.commit()

    t1, a1 = _answer_later(server, "type")
    picked_obj = drawing.pick_object("Pick an object")
    t1.join()
    assert a1 == ["DONE"]
    assert picked_obj is None

    t2, a2 = _answer_later(server, "type")
    picked_pt = drawing.pick_point("Pick a point")
    t2.join()
    assert a2 == ["DONE"]
    assert picked_pt is None
