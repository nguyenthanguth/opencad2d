"""Audit 26 HIGH rows (remote): #9, #10, #12."""

from __future__ import annotations

from typing import Any

import pytest


def test_row9_remote_failed_enqueue_does_not_leak_phantom_ops_to_next_commit(app: Any) -> None:
    from opencad2d.cad import App

    with App(app) as cad_app:
        d = cad_app.new()
        d.add_line((0, 0), (10, 0))
        d.layers.add("X", linetype=None)  # type: ignore[arg-type]
        with pytest.raises(Exception):
            d.commit()

        # The next commit must only add the circle, with no phantom line from the failed commit.
        c = d.add_circle((50, 50), 10)
        handles = d.commit()
        assert len(handles) == 1
        assert c.handle == handles[0]
        entities = d.entities()
        assert [e.dxf_type for e in entities] == ["CIRCLE"]
        assert d.entity(c.handle).dxf_type == "CIRCLE"


def test_row10_remote_entity_canonicalises_handle_case_and_move_renews(app: Any) -> None:
    from opencad2d.cad import App

    with App(app) as cad_app:
        d = cad_app.new()
        for i in range(16):
            d.add_line((i * 10, 0), (i * 10 + 5, 0))
        handles = d.commit()
        hex_handle = next(h for h in handles if any(c.isalpha() for c in h))
        lower_handle = hex_handle.lower()
        assert lower_handle != hex_handle

        ln = d.entity(lower_handle)
        assert ln.handle == hex_handle

        start_x = float(ln.net.StartPoint.X)
        d.move([ln], (50, 0))
        assert float(ln.net.StartPoint.X) == pytest.approx(start_x + 50.0)


def test_row12_remote_modify_and_edit_entity_returned_by_add_after_commit(app: Any) -> None:
    from GeometryHelper.Geometry import GeoPoint3
    from opencad2d.cad import App

    with App(app) as cad_app:
        d = cad_app.new()
        ln = d.add_line((0, 0), (100, 0))
        d.commit()

        # Property setter + commit
        ln.color = 1
        d.commit()
        assert d.entity(ln.handle).color == 1

        # Mutating .net + modify + commit
        ln.net.EndPoint = GeoPoint3(200, 0, 0)
        d.modify(ln)
        d.commit()
        assert float(d.entity(ln.handle).net.EndPoint.X) == pytest.approx(200.0)

        # Edit call (move) on newly added entity
        d.move([ln], (10, 20))
        assert float(ln.net.StartPoint.X) == pytest.approx(10.0)
        assert float(d.entity(ln.handle).net.StartPoint.X) == pytest.approx(10.0)
