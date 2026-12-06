"""Audit 26 HIGH rows (remote): #10."""

from __future__ import annotations

from typing import Any

import pytest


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
