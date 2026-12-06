"""Audit 26 MEDIUM rows (headless / local / parallel): #40, #41, #42, #43, #45, #46, #47, #49, #50."""

from __future__ import annotations

import importlib.util
import math
from pathlib import Path

import pytest


def test_row40_local_cannot_freeze_current_layer() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.layers["0"].is_frozen = True
    with pytest.raises(RuntimeError, match="CURRENT layer"):
        d.commit()
    assert not d.layers["0"].is_frozen


def test_row41_dimstyle_supports_arrow_char_color_and_validates_variable_overrides() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.dimension_styles.add(
        "ARCH",
        Dimblk="Architectural tick",
        Dimdsep=",",
        Dimclrd=1,
    )
    d.commit()
    arch = d.dimension_styles["ARCH"]
    assert arch.Dimblk is not None
    assert str(arch.Dimdsep) == ","
    assert int(arch.Dimclrd.ColorIndex) == 1

    # Passing negative/non-positive Dimscale/Dimtxt/Dimasz via **variables must be rejected.
    with pytest.raises(ValueError):
        d.dimension_styles.add("BAD_SCALE", Dimscale=-1.0)
    with pytest.raises(ValueError):
        d.dimension_styles.add("BAD_TXT", Dimtxt=0.0)
    with pytest.raises(ValueError):
        d.dimension_styles.add("BAD_ASZ", Dimasz=-2.0)


def test_row42_staged_records_apply_in_dependency_order() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.dimension_styles.add("PLAN", text_style="NOTE")
    d.text_styles.add("NOTE", font="txt")
    d.commit()
    assert "NOTE" in d.text_styles
    assert "PLAN" in d.dimension_styles
    assert str(d.dimension_styles["PLAN"].Dimtxsty.Name).upper() == "NOTE"


def test_row43_check_reads_standard_json_with_utf8_bom(tmp_path: Path) -> None:
    from opencad2d.cad import new_file

    std = tmp_path / "company_bom.json"
    std.write_bytes(b'\xef\xbb\xbf{"schema":"opencad2d.standard","version":1,"textHeights":{"paper":[2.5]}}')
    d = new_file()
    d.add_text("A", (0, 0), 2.5)
    d.commit()
    result = d.check(std)
    assert result.total == pytest.approx(1.0)


def test_row45_render_options_validates_width_height_box_before_commit() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.add_line((0, 0), (100, 0))

    with pytest.raises(ValueError):
        d.render_image(width=0)
    with pytest.raises(ValueError):
        d.render_image(height=0)
    with pytest.raises(ValueError):
        d.render_image(width=-10)
    with pytest.raises(ValueError):
        d.render_image(box=(0, 0, 100))  # type: ignore[arg-type]

    # None of the invalid calls above may have committed the queued line.
    assert len(d.entities()) == 0


def test_row46_bare_string_rejected_by_spatial_and_handle_sequences() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    d.add_line((0, 5), (100, 5))
    d.add_text("HI", (10, 4), 5.0)
    handles = d.commit()

    with pytest.raises(ValueError):
        d.fits((10, 0, 20, 10), kinds="LINE")  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        d.free_space((0, 0, 100, 50), kinds="LINE")  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        d.overlaps(kinds="TEXT")  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        d.overlaps(over="LINE")  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        d.select(handles[0])  # type: ignore[arg-type]


def test_row47_argument_validation_in_drawing_and_parallel() -> None:
    from opencad2d.cad import _answer, new_file  # type: ignore[attr-defined]
    from opencad2d.parallel import run_many

    d = new_file()
    with pytest.raises(ValueError):
        d.add_circle((0, 0), -5.0)
    with pytest.raises(ValueError):
        d.add_circle((0, 0), 0.0)
    with pytest.raises(ValueError):
        d.add_circle((0, 0), float("nan"))
    with pytest.raises(ValueError):
        d.add_arc((0, 0), -1.0, 0.0, 1.0)
    with pytest.raises(ValueError):
        d.add_text("A", (0, 0), 0.0)
    with pytest.raises(ValueError):
        d.add_mtext("A", (0, 0), -2.0)
    with pytest.raises(ValueError):
        d.add_line((float("nan"), 0), (10, 0))
    with pytest.raises(ValueError):
        d.add_linear_dim((0, 0, float("nan")), (10, 0, 0), (5, 5, 0))
    with pytest.raises(ValueError):
        d.add_aligned_dim((0, 0, float("nan")), (10, 0, 0), (5, 5, 0))
    with pytest.raises(ValueError):
        d.add_angular_dim((0, 0, float("nan")), (10, 0, 0), (0, 10, 0), (5, 5, 0))

    d.add_line((0, 0), (10, 0))
    d.commit()
    with pytest.raises(ValueError):
        d.check({"schema": "opencad2d.standard", "version": 1}, model_scale="-1:-100")
    with pytest.raises(ValueError):
        d.check({"schema": "opencad2d.standard", "version": 1}, model_scale=True)  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        d.to_graph(tolerance=True)  # type: ignore[arg-type]

    # _answer rejects non-finite coordinates including Z
    with pytest.raises(ValueError):
        _answer((1.0, 2.0, math.nan))

    # run_many validates workers/timeout before consuming the iterator and rejects bool/float workers
    consumed = False

    def gen():
        nonlocal consumed
        consumed = True
        yield 1

    with pytest.raises(ValueError):
        run_many(lambda x, s: x, gen(), workers=0)
    assert not consumed
    with pytest.raises(ValueError):
        run_many(lambda x, s: x, [1], workers=True)  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        run_many(lambda x, s: x, [1], workers=1.5)  # type: ignore[arg-type]
    with pytest.raises(ValueError):
        run_many(lambda x, s: x, [1], timeout=True)  # type: ignore[arg-type]


def test_row49_pyinstaller_hook_includes_opencad2d_cad() -> None:
    from opencad2d._pyinstaller import get_hook_dirs

    hook_path = Path(get_hook_dirs()[0]) / "hook-opencad2d.py"
    spec = importlib.util.spec_from_file_location("hook_opencad2d_test", hook_path)
    assert spec is not None and spec.loader is not None
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    assert "opencad2d.cad" in mod.hiddenimports


def test_row50_local_layers_add_rejects_invalid_dxf_layer_name() -> None:
    from opencad2d.cad import new_file

    d = new_file()
    with pytest.raises(ValueError):
        d.layers.add("bad*name")
    with pytest.raises(ValueError):
        d.layers.add("xref|wall")
