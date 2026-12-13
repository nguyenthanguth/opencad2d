"""F24: a justified text made on a file with no app is saved with the start of its baseline as its first point (group 10), the
point AutoCAD draws a TEXT from, as the app, the Remote server and the MCP server save it (fix3-txt1): AutoCAD does not work
group 10 out again from the point the text stands about (group 11), so a text left with its first point at that point opens
shifted by its width and height.

The start is checked without knowing where it ought to be: the same words laid on their baseline at the first point of the text
fill a box whose left side is the left side of the justified text, whatever the justification. The two sides differ by the
gap a justified text leaves before its first letter (0.25 mm for these words); a first point left at the point the text stands
about is out by half the width of the words or more (15 mm and over), so a tolerance of 1 mm tells the two apart.
"""

from pathlib import Path

import pytest

from opencad2d.cad import Drawing, new_file, open_file

_WORDS = "Plate A-12"
_HEIGHT = 5.0
_SLACK = 1.0


def _drawing() -> Drawing:
    drawing = new_file()
    drawing.text_styles.add("NOTE", font="romans.shx")
    drawing.commit()
    return drawing


def _left_of_words_on_their_baseline_at(drawing: Drawing, x: float, y: float) -> float:
    measured = drawing.measure_text(_WORDS, (x, y), _HEIGHT, style="NOTE")
    assert measured.box is not None
    return float(measured.box[0])


@pytest.mark.parametrize("justify", ["center", "right", "middle", "TC", "TR", "MC", "MR", "BC", "BR"])
def test_a_text_added_on_a_file_starts_where_its_words_start(justify: str) -> None:
    drawing = _drawing()
    drawing.add_text(_WORDS, (100, 100), _HEIGHT, text_style="NOTE", justify=justify)
    drawing.commit()

    text = drawing.entities("TEXT")[0]
    assert text.bounds is not None

    assert (text.net.AlignmentPoint.X, text.net.AlignmentPoint.Y) == pytest.approx((100.0, 100.0), abs=1e-6)
    assert text.net.Position.X < 99.0
    start = _left_of_words_on_their_baseline_at(drawing, text.net.Position.X, text.net.Position.Y)
    assert start == pytest.approx(float(text.bounds[0]), abs=_SLACK)


@pytest.mark.parametrize("justify", ["center", "MC", "BR"])
def test_a_justified_text_saved_and_opened_again_keeps_the_start_of_its_baseline(justify: str, tmp_path: Path) -> None:
    drawing = _drawing()
    drawing.add_text(_WORDS, (100, 100), _HEIGHT, text_style="NOTE", justify=justify)
    drawing.commit()
    path = tmp_path / "text.dxf"

    drawing.save_as(str(path))
    again = open_file(str(path)).entities("TEXT")[0]

    assert again.net.Position.X < 99.0
    assert (again.net.AlignmentPoint.X, again.net.AlignmentPoint.Y) == pytest.approx((100.0, 100.0), abs=1e-6)


def test_a_justified_text_whose_height_is_changed_on_a_file_starts_where_its_words_start() -> None:
    drawing = _drawing()
    drawing.add_text(_WORDS, (100, 100), _HEIGHT, text_style="NOTE", justify="MC")
    drawing.commit()
    text = drawing.entities("TEXT")[0]
    before = float(text.net.Position.X)

    text.net.Height = 2 * _HEIGHT
    drawing.modify(text)
    drawing.commit()

    again = drawing.entities("TEXT")[0]
    assert again.bounds is not None
    assert again.net.Height == pytest.approx(2 * _HEIGHT)
    assert float(again.net.Position.X) < before - 1.0
    measured = drawing.measure_text(_WORDS, (again.net.Position.X, again.net.Position.Y), 2 * _HEIGHT, style="NOTE")
    assert measured.box is not None
    assert float(measured.box[0]) == pytest.approx(float(again.bounds[0]), abs=_SLACK)


def test_a_text_on_its_baseline_and_a_line_keep_their_points_on_a_file() -> None:
    drawing = _drawing()
    drawing.add_text(_WORDS, (100, 100), _HEIGHT, text_style="NOTE")
    drawing.add_line((0, 0), (10, 0))
    drawing.commit()

    text = drawing.entities("TEXT")[0]

    assert (text.net.Position.X, text.net.Position.Y) == pytest.approx((100.0, 100.0), abs=1e-9)
