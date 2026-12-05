"""Regression tests for audit12 findings in ``src/python`` (headless / local backend)."""

from __future__ import annotations

import importlib.util
import math
import subprocess
import sys
import threading
import time
from pathlib import Path
from typing import Any

import numpy as np
import pytest

import opencad2d
import opencad2d.cad as cad
import parallel_scenarios as work
from GeometryHelper.Dxf import DxfCircle, DxfPolyline
from GeometryHelper.Geometry import GeoPoint2, GeoPoint3, GeoVector3
from opencad2d import _folder, parallel, synth
from opencad2d.cad import Drawing, new_file

ROOT = Path(__file__).resolve().parents[2]


# ---- Row #1 (HIGH): parallel._run_timed deadlock on unpicklable item and hire() pipe leak ----------------------------


def test_row1_run_many_timed_does_not_deadlock_on_unpicklable_items() -> None:
    """Row #1: unpicklable items with timeout must return an error Outcome instead of hanging forever."""
    for items in ([lambda x: x], [lambda x: x, 42]):
        result: list[Any] = []
        done = threading.Event()

        def target(batch: list[Any] = items, out: list[Any] = result, flag: threading.Event = done) -> None:
            out.extend(parallel.run_many(work.flaky, batch, workers=1, timeout=5.0))
            flag.set()

        thread = threading.Thread(target=target, daemon=True)
        thread.start()
        finished = done.wait(timeout=15.0)
        assert finished, f"run_many deadlocked with timeout on items {items!r}"
        assert len(result) == len(items)
        assert not result[0].ok
        if len(items) == 2:
            assert result[1].ok and result[1].value is not None


def test_row1_hire_closes_both_pipes_when_process_start_fails(monkeypatch: pytest.MonkeyPatch) -> None:
    """Row #1: if process.start() fails inside hire(), both ends of the pipe must be closed."""
    closed: list[str] = []

    class FakeConn:
        def __init__(self, label: str) -> None:
            self.label = label

        def close(self) -> None:
            closed.append(self.label)

    class FakeProcess:
        def __init__(self, *args: Any, **kwargs: Any) -> None:
            pass

        def start(self) -> None:
            raise RuntimeError("boom on start")

    class FakeContext:
        def Pipe(self) -> tuple[FakeConn, FakeConn]:
            return FakeConn("mine"), FakeConn("theirs")

        def Process(self, *args: Any, **kwargs: Any) -> FakeProcess:
            return FakeProcess()

    monkeypatch.setattr(parallel.multiprocessing, "get_context", lambda name: FakeContext())

    with pytest.raises(RuntimeError, match="boom on start"):
        parallel.run_many(work.flaky, [1], workers=1, timeout=5.0)

    assert sorted(closed) == ["mine", "theirs"]


# ---- Row #2 (HIGH): Entity returned by Drawing.add_* usable for modify / property edits after commit() ---------------


def test_row2_added_entity_can_be_modified_after_commit_on_local_backend() -> None:
    """Row #2: setting color/layer/linetype and modify() on an Entity returned by add_* work after commit()."""
    drawing = new_file()
    drawing.layers.add("Steel", color=3)
    drawing.commit()

    line = drawing.add_line((0, 0), (100, 0))
    circle = drawing.add_circle((50, 50), 10)
    drawing.commit()

    line.color = 1
    line.layer = "Steel"
    circle.net.Radius = 25.0
    drawing.modify(circle)
    drawing.commit()

    reloaded_line = drawing.entity(line.handle)
    assert reloaded_line.color == 1
    assert reloaded_line.layer == "Steel"
    assert drawing.entity(circle.handle).net.Radius == pytest.approx(25.0)

    # A second property edit on the same object must keep working too.
    line.color = 5
    drawing.commit()
    assert drawing.entity(line.handle).color == 5


def test_row2_round3_probes_a_b_c_d_never_drop_net_edits_on_local() -> None:
    """Round 3 Blocking #1: Probes A, B, C, D must apply .net edits without silently dropping them or swapping .net."""
    # Probe A: held = c.net; commit(); held.Radius = 30; modify(c); commit()
    d = new_file()
    c = d.add_circle((0, 0), 10)
    held = c.net
    d.commit()
    held.Radius = 30.0
    d.modify(c)
    d.commit()
    assert c.net is held
    assert d.entity(c.handle).net.Radius == pytest.approx(30.0)

    # Probe B: held = c.net; commit(); c.color = 3; held.Radius = 30; modify(c); commit()
    d = new_file()
    c = d.add_circle((0, 0), 10)
    held = c.net
    d.commit()
    c.color = 3
    held.Radius = 30.0
    d.modify(c)
    d.commit()
    assert c.net is held
    reloaded = d.entity(c.handle)
    assert reloaded.net.Radius == pytest.approx(30.0)
    assert reloaded.color == 3

    # Probe C: commit(); c.net.Radius = 30; c.color = 3; modify(c); commit()
    d = new_file()
    c = d.add_circle((0, 0), 10)
    d.commit()
    c.net.Radius = 30.0
    c.color = 3
    d.modify(c)
    d.commit()
    reloaded = d.entity(c.handle)
    assert reloaded.net.Radius == pytest.approx(30.0)
    assert reloaded.color == 3

    # Probe D: commit(); c.net.Radius = 30; modify(c); commit()
    d = new_file()
    c = d.add_circle((0, 0), 10)
    d.commit()
    c.net.Radius = 30.0
    d.modify(c)
    d.commit()
    assert d.entity(c.handle).net.Radius == pytest.approx(30.0)


def test_row2_round2_reading_net_after_commit_does_not_hydrate(monkeypatch: pytest.MonkeyPatch) -> None:
    """Round 2 Blocking #2: reading .net on newly added entities after commit() must not call backend.read_one."""
    drawing = new_file()
    lines = [drawing.add_line((i, 0), (i, 10)) for i in range(50)]
    drawing.commit()

    calls = 0
    real_read_one = drawing._backend.read_one  # pyright: ignore[reportPrivateUsage]

    def spy_read_one(handle: str) -> Any:
        nonlocal calls
        calls += 1
        return real_read_one(handle)

    monkeypatch.setattr(drawing._backend, "read_one", spy_read_one)  # pyright: ignore[reportPrivateUsage]

    total = sum(line.net.Length for line in lines)
    assert total == pytest.approx(500.0)
    assert calls == 0


# ---- Row #20 (HIGH): Drawing.add_hatch with a single GeometryHelper.Dxf entity ---------------------------------------


def test_row20_add_hatch_accepts_a_single_dxf_circle_or_closed_polyline() -> None:
    """Row #20: add_hatch must accept a single DxfCircle or closed DxfPolyline, matching its docstring."""
    drawing = new_file()
    circle = DxfCircle(GeoPoint3(0.0, 0.0, 0.0), GeoVector3(0.0, 0.0, 1.0), 10.0)
    poly = DxfPolyline()
    for idx, (x, y) in enumerate([(0.0, 0.0), (20.0, 0.0), (20.0, 10.0), (0.0, 10.0)]):
        poly.AddVertexAt(idx, GeoPoint2(x, y), 0.0, 0.0, 0.0)
    poly.Closed = True

    h1 = drawing.add_hatch(circle, pattern="SOLID")
    h2 = drawing.add_hatch(poly, pattern="ANSI31")
    handles = drawing.commit()

    assert len(handles) == 2
    assert h1.dxf_type == "HATCH" and h2.dxf_type == "HATCH"


# ---- Row #23 (MEDIUM): render_options width/height == 0, box length before commit, to_coco path ----------------------


def test_row23_render_rejects_zero_width_or_height_and_bad_box_before_commit() -> None:
    """Row #23: width=0 / height=0 must raise ValueError; invalid box must raise ValueError without committing."""
    drawing = new_file()
    drawing.add_line((0, 0), (100, 100))

    with pytest.raises(ValueError, match="width"):
        drawing.render_image(width=0)
    with pytest.raises(ValueError, match="height"):
        drawing.render_image(height=0)
    with pytest.raises(ValueError, match="box"):
        drawing.render_image(box=(0, 0, 100))  # type: ignore[arg-type]
    with pytest.raises(ValueError, match="box"):
        drawing.render_image(box=(0, 0, 100, 100, 5))  # type: ignore[arg-type]

    # None of those invalid calls should have committed the queued line.
    assert drawing.entities() == []
    assert len(drawing.commit()) == 1


def test_row23_to_coco_validates_image_path_before_committing() -> None:
    """Row #23: invalid image_path type in to_coco must fail before commit/render."""
    drawing = new_file()
    drawing.add_line((0, 0), (100, 100))

    with pytest.raises(TypeError):
        drawing.to_coco(123)  # type: ignore[arg-type]

    assert drawing.entities() == []


# ---- Row #24 (MEDIUM): bare str rejected in overlaps/free_space/fits/select/zoom_objects -----------------------------


def test_row24_sequence_arguments_reject_bare_strings() -> None:
    """Row #24: kinds, over, of and handle lists must reject a bare str instead of iterating its characters."""
    drawing = new_file()
    line = drawing.add_line((0, 5), (100, 5))
    drawing.commit()

    with pytest.raises(ValueError):
        drawing.overlaps(kinds="TEXT")
    with pytest.raises(ValueError):
        drawing.overlaps(over="LINE")
    with pytest.raises(ValueError):
        drawing.overlaps(of=line.handle)
    with pytest.raises(ValueError):
        drawing.free_space((0, 0, 100, 10), kinds="LINE")
    with pytest.raises(ValueError):
        drawing.fits((10, 0, 20, 10), kinds="LINE")
    with pytest.raises(ValueError):
        drawing.select(line.handle)
    with pytest.raises(ValueError):
        drawing.zoom_objects(line.handle)


# ---- Row #25 (MEDIUM): missing/inconsistent argument validation ------------------------------------------------------


def test_row25_add_geometry_validates_radii_heights_and_non_finite_coordinates() -> None:
    """Row #25: add_circle/add_arc/add_line/add_text/add_mtext/add_*_dim must reject invalid sizes and NaN/Inf."""
    drawing = new_file()

    with pytest.raises(ValueError):
        drawing.add_circle((0, 0), -5.0)
    with pytest.raises(ValueError):
        drawing.add_circle((0, 0), 0.0)
    with pytest.raises(ValueError):
        drawing.add_circle((0, 0), math.nan)
    with pytest.raises(ValueError):
        drawing.add_arc((0, 0), -1.0, 0.0, 1.0)
    with pytest.raises(ValueError):
        drawing.add_arc((0, 0), 5.0, math.nan, 1.0)
    with pytest.raises(ValueError):
        drawing.add_line((math.nan, 0), (10, 0))
    with pytest.raises(ValueError):
        drawing.add_text("hi", (0, 0), -2.0)
    with pytest.raises(ValueError):
        drawing.add_mtext("hi", (0, 0), 0.0)
    with pytest.raises(ValueError):
        drawing.add_linear_dim((0, 0, math.nan), (10, 0, 0), (5, 5))
    with pytest.raises(ValueError):
        drawing.add_aligned_dim((0, 0, 0), (10, 0, math.inf), (5, 5))
    with pytest.raises(ValueError):
        drawing.add_angular_dim((0, 0, math.nan), (10, 0), (0, 10), (5, 5))


def test_row25_model_scale_to_graph_answer_and_run_many_validation() -> None:
    """Row #25: _model_scale, to_graph, _answer, and run_many must reject bad types/values."""
    drawing = new_file()
    drawing.add_line((0, 0), (10, 0))
    drawing.commit()

    # _model_scale rejects negative-over-negative and bool
    standard = {"schema": "opencad2d.standard", "version": 1}
    with pytest.raises(ValueError):
        drawing.check(standard, model_scale="-1:-100")
    with pytest.raises(ValueError):
        drawing.check(standard, model_scale=True)  # type: ignore[arg-type]

    # to_graph rejects bool tolerance with ValueError (not pythonnet TypeError)
    with pytest.raises(ValueError):
        drawing.to_graph(tolerance=True)  # type: ignore[arg-type]

    # _answer validates Z coordinate of 3-tuples and GeoPoint3
    with pytest.raises((ValueError, TypeError)):
        cad._answer((0, 0, "abc"))  # pyright: ignore[reportPrivateUsage]
    with pytest.raises(ValueError):
        cad._answer((0, 0, math.nan))  # pyright: ignore[reportPrivateUsage]
    with pytest.raises(ValueError):
        cad._answer(GeoPoint3(0.0, 0.0, math.nan))  # pyright: ignore[reportPrivateUsage]

    # run_many rejects bool/float workers, bool timeout, and validates before exhausting generator
    with pytest.raises(ValueError):
        parallel.run_many(work.flaky, [1], workers=True)  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        parallel.run_many(work.flaky, [1], workers=1.5)  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        parallel.run_many(work.flaky, [1], timeout=True)  # type: ignore[arg-type]

    consumed = 0

    def gen() -> Any:
        nonlocal consumed
        consumed += 1
        yield 1

    with pytest.raises(ValueError):
        parallel.run_many(work.flaky, gen(), workers=0)
    assert consumed == 0


def test_row25_round2_run_many_accepts_numpy_integral_workers() -> None:
    """Round 2 Non-blocking #3: run_many(workers=...) must accept any numbers.Integral (such as np.int64)."""
    outcomes = parallel.run_many(work.flaky, [1, 2], workers=np.int64(1))  # type: ignore[arg-type]
    assert [o.ok for o in outcomes] == [True, True]


# ---- Row #27 (MEDIUM): PyInstaller hook includes opencad2d.cad -------------------------------------------------------


def test_row27_pyinstaller_hook_includes_opencad2d_cad() -> None:
    """Row #27: hook-opencad2d.py must declare opencad2d.cad in hiddenimports because __init__.py lazy-imports it."""
    hook_path = Path(opencad2d.__file__).resolve().parent / "_pyinstaller" / "hook-opencad2d.py"
    spec = importlib.util.spec_from_file_location("hook_opencad2d_test", hook_path)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)

    assert "opencad2d.cad" in module.hiddenimports


# ---- Row #28 (MEDIUM): Layers.add validates DXF layer names ----------------------------------------------------------


def test_row28_layers_add_rejects_invalid_dxf_layer_names() -> None:
    """Row #28: Layers.add must reject invalid DXF characters, control chars, and names over 255 chars on local too."""
    drawing = new_file()

    for bad in ("bad*name", "a<b", "a/b", "a,b", "a\tb", "x" * 256):
        with pytest.raises(ValueError):
            drawing.layers.add(bad)

    assert drawing.commit() == []
    assert [layer.name for layer in drawing.layers] == ["0"]


# ---- Row #84 (LOW, src/python bullets): _folder, synth duplicate lines, examples -------------------------------------


def test_row84_folder_import_by_path_errors_rollback_collisions_and_lazy(tmp_path: Path) -> None:
    """Row #84: _folder.py missing folder raises ImportError, rollback clears submodules, my-tool != my.tool."""
    # Missing folder raises ImportError (not FileNotFoundError)
    with pytest.raises(ImportError):
        _folder.import_by_path(tmp_path / "does_not_exist")

    # Submodule cleanup on failed import
    broken = tmp_path / "broken_pkg"
    broken.mkdir()
    (broken / "sub.py").write_text("X = 1\n", encoding="utf-8")
    (broken / "__init__.py").write_text("from . import sub\nraise RuntimeError('fail')\n", encoding="utf-8")
    with pytest.raises(RuntimeError, match="fail"):
        _folder.import_by_path(broken)
    assert not any(k.startswith(f"{_folder.PREFIX}broken_pkg") for k in sys.modules)

    # Distinct module names for my-tool vs my.tool
    dash = tmp_path / "my-tool"
    dot = tmp_path / "my.tool"
    dash.mkdir()
    dot.mkdir()
    (dash / "__init__.py").write_text("TAG = 'dash'\n", encoding="utf-8")
    (dot / "__init__.py").write_text("TAG = 'dot'\n", encoding="utf-8")
    m_dash = _folder.import_by_path(dash)
    m_dot = _folder.import_by_path(dot)
    assert m_dash.__name__ != m_dot.__name__
    assert m_dash.TAG == "dash" and m_dot.TAG == "dot"
    sys.modules.pop(m_dash.__name__, None)
    sys.modules.pop(m_dot.__name__, None)

    # Lazy.__call__ does not grow the traceback across repeated calls
    lazy = _folder.Lazy(str(tmp_path / "missing_lazy"), f"{_folder.PREFIX}missing_lazy", "fn")
    depths: list[int] = []
    for _ in range(3):
        try:
            lazy()
        except ImportError as exc:
            depth = 0
            tb = exc.__traceback__
            while tb is not None:
                depth += 1
                tb = tb.tb_next
            depths.append(depth)
    assert len(depths) == 3 and len(set(depths)) == 1


def test_row84_synth_does_not_draw_duplicate_title_box_lines_on_sheet() -> None:
    """Row #84: synth.make_drawing should not duplicate the 4 lines of the 160x35 title box under the TITLE insert."""
    drawing = synth.make_drawing(0)
    sheet_lines = drawing.entities("LINE", layout=synth.SHEET)
    # Only the 4 outer border lines should be on the sheet directly; the 160x35 title box lives inside the TITLE block.
    assert len(sheet_lines) == 4


def test_row84_examples_handle_empty_error_message_and_zero_vertex_polyline(
    tmp_path: Path, monkeypatch: pytest.MonkeyPatch
) -> None:
    """Row #84: coordinates_numpy handles 0-vertex polylines; batch_folder/convert handle empty exception messages."""
    # Create a DXF with one empty polyline (0 vertices)
    drawing = new_file()
    drawing.add(DxfPolyline())
    drawing.commit()
    path = tmp_path / "empty_poly.dxf"
    drawing.save_as(str(path))

    script = ROOT / "src" / "python" / "examples" / "library" / "coordinates_numpy.py"
    ran = subprocess.run([sys.executable, str(script), str(path)], capture_output=True, text=True, timeout=60)
    assert ran.returncode == 0, ran.stderr

    # batch_folder.py handles an exception with an empty message without IndexError
    batch_spec = importlib.util.spec_from_file_location(
        "batch_folder_example_test", ROOT / "src" / "python" / "examples" / "library" / "batch_folder.py"
    )
    assert batch_spec is not None and batch_spec.loader is not None
    batch_mod = importlib.util.module_from_spec(batch_spec)
    batch_spec.loader.exec_module(batch_mod)
    folder = tmp_path / "batch"
    folder.mkdir()
    (folder / "bad.dxf").write_text("", encoding="utf-8")
    monkeypatch.setattr(batch_mod, "open_drawing", lambda p: (_ for _ in ()).throw(RuntimeError("")))
    report = tmp_path / "report.csv"
    assert batch_mod.main([str(folder), str(report)]) == 1
    assert "RuntimeError" in report.read_text(encoding="utf-8")


def test_row84_round2_coordinates_numpy_handles_coincident_vertex_polyline(tmp_path: Path) -> None:
    """Round 2 Non-blocking #6: coordinates_numpy handles a polyline with two identical vertices without crashing."""
    drawing = new_file()
    poly = DxfPolyline()
    poly.AddVertexAt(0, GeoPoint2(5.0, 5.0), 0.0, 0.0, 0.0)
    poly.AddVertexAt(1, GeoPoint2(5.0, 5.0), 0.0, 0.0, 0.0)
    drawing.add(poly)
    drawing.commit()
    path = tmp_path / "coincident_poly.dxf"
    drawing.save_as(str(path))

    script = ROOT / "src" / "python" / "examples" / "library" / "coordinates_numpy.py"
    ran = subprocess.run([sys.executable, str(script), str(path)], capture_output=True, text=True, timeout=60)
    assert ran.returncode == 0, ran.stderr
