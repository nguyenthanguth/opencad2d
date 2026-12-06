"""Audit 26 HIGH rows (headless / local): #8, #10."""

from __future__ import annotations

import pytest


def test_row8_modify_then_erase_same_commit_refuses_cleanly_without_crashing() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.add_line((0, 0), (10, 0))
    d.commit()
    ln = d.entities()[0]

    ln.color = 1
    d.erase(ln)
    with pytest.raises(RuntimeError, match="erased by the same commit"):
        d.commit()

    # Refusal must leave the drawing untouched.
    remaining = d.entities()
    assert len(remaining) == 1
    assert remaining[0].color == 256


def test_row8_double_erase_same_commit_refuses_cleanly_without_crashing() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.add_line((0, 0), (10, 0))
    d.commit()
    ln = d.entities()[0]

    d.erase(ln)
    d.erase(ln)
    with pytest.raises(RuntimeError, match="erased by the same commit"):
        d.commit()

    assert len(d.entities()) == 1


def test_row8_erase_then_move_same_entity_refuses_cleanly_without_erasing() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.add_line((0, 0), (10, 0))
    d.commit()
    ln = d.entities()[0]

    d.erase(ln)
    with pytest.raises(RuntimeError, match="erased by the same commit"):
        d.move([ln], (10, 0))

    remaining = d.entities()
    assert len(remaining) == 1
    assert float(remaining[0].net.StartPoint.X) == pytest.approx(0.0)


def test_row10_entity_canonicalises_handle_case_and_edit_renews_and_dedups() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    # Add enough entities to ensure at least one handle has a hex letter A-F.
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

    # Duplicate handles differing only in case must be copied once.
    before = len(d.entities())
    copies = d.copy([d.entity(hex_handle), d.entity(lower_handle)], (0, 10))
    assert len(copies) == 1
    assert len(d.entities()) == before + 1
