"""C52: ``linetypes.load`` knows AutoCAD's acad.lin and acadiso.lin, which do not ship here, as LINETYPE Load does: the
built-in set in the units of the file named. No app."""

import pytest

from opencad2d.cad import new_file


@pytest.mark.parametrize(("file", "dash"), [("acadiso.lin", 12.7), ("acad.lin", 0.5)])
def test_a_linetype_of_autocads_own_file_comes_from_the_built_in_set(file: str, dash: float) -> None:
    drawing = new_file()

    assert drawing.linetypes.load("dashed", file=file) == "DASHED"
    drawing.commit()

    dashed = drawing.net.Database.LinetypeTable["DASHED"]
    assert dashed.DashLengthAt(0) == pytest.approx(dash)


def test_a_name_the_set_lacks_is_refused_for_autocads_file_too() -> None:
    with pytest.raises(ValueError, match="NOPE"):
        new_file().linetypes.load("NOPE", file="acadiso.lin")
