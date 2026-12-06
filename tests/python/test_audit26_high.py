"""Audit 26 HIGH rows (headless / local / parallel): #8, #10, #11, #12, #13."""

from __future__ import annotations

import subprocess
import sys
from pathlib import Path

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


def test_row11_run_many_timed_unpicklable_item_does_not_deadlock(tmp_path: Path) -> None:
    script = tmp_path / "run_unpicklable.py"
    script.write_text(
        "from opencad2d.parallel import run_many\n"
        "def work(item, seed):\n"
        "    return item\n"
        "if __name__ == '__main__':\n"
        "    outcomes = run_many(work, [lambda x: x, 42], workers=1, timeout=5.0)\n"
        "    assert len(outcomes) == 2\n"
        "    assert not outcomes[0].ok\n"
        "    assert outcomes[1].ok and outcomes[1].value == 42\n"
        "    print('OK')\n",
        encoding="utf-8",
    )
    proc = subprocess.run(
        [sys.executable, "-I", str(script)],
        capture_output=True,
        text=True,
        timeout=20,
    )
    assert proc.returncode == 0, f"stderr: {proc.stderr}\nstdout: {proc.stdout}"
    assert "OK" in proc.stdout


def test_row12_local_modify_and_edit_entity_returned_by_add_after_commit() -> None:
    from GeometryHelper.Geometry import GeoPoint3
    from opencad2d.cad import new_file

    d = new_file()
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


def test_row12_local_pre_commit_net_copy_does_not_silently_drop_edit() -> None:
    from GeometryHelper.Geometry import GeoPoint3
    from opencad2d.cad import new_file

    d = new_file()
    ln = d.add_line((0, 0), (100, 0))
    held = ln.net
    d.commit()
    held.EndPoint = GeoPoint3(200, 0, 0)
    with pytest.raises(RuntimeError, match="before commit"):
        d.modify(ln)


def test_row12_local_repeated_net_reads_after_commit_make_at_most_one_backend_read() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    ln = d.add_line((0, 0), (100, 0))
    d.commit()

    reads = 0
    real_read_one = d._backend.read_one  # type: ignore[attr-defined]

    def counting_read_one(handle: str):
        nonlocal reads
        reads += 1
        return real_read_one(handle)

    d._backend.read_one = counting_read_one  # type: ignore[attr-defined]
    for _ in range(100):
        _ = ln.net
    assert reads <= 1


def test_row13_add_hatch_accepts_single_dxf_entity() -> None:
    from GeometryHelper.Dxf import DxfCircle
    from GeometryHelper.Geometry import GeoPoint3, GeoVector3
    from opencad2d.cad import new_file

    d = new_file()
    circle = DxfCircle(GeoPoint3(0, 0, 0), GeoVector3(0, 0, 1), 10.0)
    hatch = d.add_hatch(circle)
    handles = d.commit()
    assert len(handles) == 1
    assert hatch.handle == handles[0]
    assert hatch.dxf_type == "HATCH"
