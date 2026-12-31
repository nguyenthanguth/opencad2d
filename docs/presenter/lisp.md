# AutoLISP

The presenter reads and runs AutoLISP, the language AutoCAD's routines are written in. A line typed at the command line,
a file loaded with `(load)` or APPLOAD, and the files a drawing loads when it opens all run on an interpreter of the
presenter's own, one for each open drawing: [`LispInterpreter`](xref:OpenCAD2D.Lisp.LispInterpreter), which a
[`CadCommandSession`](xref:OpenCAD2D.CadCommandSession) makes the first time it is asked for. The values, the
printing and the error messages were measured against AutoCAD 2021, so a routine that runs there writes the same text here.

This covers five stages. The first is the core of the language: the data, the control forms, `defun` and the `c:` commands,
errors, and the functions for numbers, lists, strings and units. The second is the drawing: a routine can run the
presenter's commands with `command`, ask the user for points, distances and words, pick objects, select, read and change
entities and the tables, read and set system variables, and convert between coordinate systems. The third is Visual LISP's
library of [lists, strings and files](#strings-lists-and-files): `vl-sort`, the `vl-string-` functions, `open`, `read-line`
and `write-line`, `findfile`, the `vl-file-` functions, a store for `vl-registry-write`, the blackboard shared by the open
drawings, `getfiled`, and the pick-first selection. The fourth is Visual LISP's [ActiveX functions](#activex-objects):
`vl-load-com`, variants and safearrays, the `vlax-curve-` functions, and the objects of the drawing, which `vla-` and `vlax-`
names read and write: the document, its blocks and layers, the entities, their attributes and selection sets. The fifth is the
[dialogs](#dialogs-dcl): DCL files, `load_dialog`, `new_dialog` and `start_dialog`, and the 22 functions that fill a dialog
and read what the user did, shown in the presenter's window at the sizes AutoCAD 2021 draws. The rest of the
language's library comes in later stages and is listed [at the end](#what-is-not-there-yet).

The drawing stage was checked on seventeen routines written for AutoCAD by one user, each run in AutoCAD 2021's console and
in the presenter on the same blank drawing with the same typed answers: twelve write the same command line and leave the
same drawing, compared object by object and table by table, and the other five differ only in UNDO's settings line, the
patterns of the linetypes the presenter makes with its own file, the order of the two loops of one hatch, and quirks of
AutoCAD's console (a prompt written twice, a pick it misses outside its view, an arc length it kept from an earlier run).

The library stage was measured in nine probe files typed into AutoCAD 2021's console, and the 420 tests of the stage take
their expected values from them. The same routines then ran again: all 22 of the user's routines load alike in both
programs, and for the five that call the library, forms making the same calls on the same shapes of data (numbers with
repeats through `vl-sort`, a temporary dialog file written, read back and deleted, entity names filtered by type) were
typed into both. For the five the command line and the drawing come out the same, once the drawing's font search path finds the
font AutoCAD measures with: an MTEXT made by `entmake` lists the width and height its words take in the font, 24.1667 and
3.33333 for `mtext body` at 2.5 in txt, and `(42 . 0.0) (43 . 0.0)` where no font is found. A sixth feed, of the pick-first functions, differs in one row, [described
below](#pick-first-and-nentselp).

The ActiveX stage was measured in five probe files typed into AutoCAD 2021's console and in two runs of the full AutoCAD
2021, which has the object model the console lacks, and the 668 tests of the stage take their expected values from them or
from the ActiveX reference, as [described below](#activex-objects). The differences that are left are listed
[at the end of that section](#what-is-parked-in-the-activex-stage).

```csharp
var session = new CadCommandSession(document);

session.Feed("(setq a (+ 2147483647 1))");                  // Command: (setq a (+ 2147483647 1))
                                                            // -2147483648
session.Feed("(defun c:hello () (princ \"hello\") (princ))");
session.Feed("HELLO");                                      // Command: HELLO
                                                            // hello
session.Feed("(command \"CIRCLE\" '(0 0) 5)");              // Command: (command "CIRCLE" '(0 0) 5)
                                                            // CIRCLE
                                                            // Specify center point for circle or [3P/2P/Ttr (tan tan radius)]:
                                                            // Specify radius of circle or [Diameter]: 5
                                                            // Command: nil
```

## What runs

| Part | What is there |
|---|---|
| Data | lists and dotted pairs, symbols (kept in upper case), integers, reals, strings, `T` and `nil`, functions |
| Control | `quote`, `function`, `lambda`, `setq`, `if`, `cond`, `while`, `repeat`, `foreach`, `and`, `or`, `progn` |
| Definitions | `defun` and `defun-q`, with local variables after a slash: `(defun f (a / b) ...)` |
| Lists | `car`, `cdr` and the `c...r` forms, `cons`, `list`, `append`, `assoc`, `nth`, `member`, `reverse`, `length`, `subst`, `last`, `mapcar`, `apply`, `listp`, `atom`, `null`, `not` |
| Numbers | `+ - * /`, `rem`, `1+`, `1-`, `abs`, `min`, `max`, `fix`, `float`, `gcd`, `expt`, `sqrt`, `exp`, `log`, `sin`, `cos`, `atan`, `logand`, `logior`, `lsh`, `~`, `boole`, the comparisons, `minusp`, `zerop`, `numberp`, `vl-infp`, `vl-nanp` |
| Strings | `strcat`, `substr`, `strlen`, `strcase`, `ascii`, `chr`, `atoi`, `atof`, `itoa`, `wcmatch`, `vl-symbol-name`, `vl-princ-to-string`, `vl-prin1-to-string`, `snvalid`, `acad_strlsort`, `xstrcase` |
| Output | `princ`, `prin1`, `print`, `prompt`, `terpri` |
| Errors | `*error*`, `vl-catch-all-apply`, `vl-catch-all-error-p`, `vl-catch-all-error-message`, `exit`, `quit`, `*push-error-using-command*`, `*push-error-using-stack*`, `*pop-error-mode*` |
| Units | `rtos`, `angtos`, `distof`, `angtof`, which read the drawing's LUNITS, LUPREC, AUNITS, AUPREC, ANGBASE, ANGDIR, UNITMODE and DIMZIN; `cvunit`, which converts between units |
| Geometry | `angle`, `distance`, `polar`, `inters` |
| The rest | `type`, `eval`, `read`, `set`, `boundp`, `eq`, `equal`, `load`, `defun-q-list-ref`, `defun-q-list-set`, `vl-symbol-value`, `vl-symbolp`, `vl-consp`, `vl-load-com` (which defines the [ActiveX functions](#activex-objects)), `ver`, `autoload`, `atoms-family` |
| Visual LISP lists | `vl-sort`, `vl-sort-i`, `vl-position`, `vl-remove`, `vl-remove-if`, `vl-remove-if-not`, `vl-member-if`, `vl-member-if-not`, `vl-some`, `vl-every`, `vl-list*`, `vl-list-length` |
| Visual LISP strings | `vl-string-search`, `vl-string-subst`, `vl-string-position`, `vl-string-mismatch`, `vl-string-elt`, `vl-string-translate`, `vl-string-trim`, `vl-string-left-trim`, `vl-string-right-trim`, `vl-string->list`, `vl-list->string` |
| Files | `open`, `close`, `read-line`, `read-char`, `write-line`, `write-char`, `findfile`, `vl-filename-base`, `vl-filename-directory`, `vl-filename-extension`, `vl-filename-mktemp`, `vl-file-size`, `vl-file-systime`, `vl-file-directory-p`, `vl-file-copy`, `vl-file-rename`, `vl-file-delete`, `vl-mkdir`, `vl-directory-files`, `findtrustedfile` |
| Registry, blackboard, drawings | `vl-registry-read`, `vl-registry-write`, `vl-registry-delete`, `vl-registry-descendents`, `vl-bb-set`, `vl-bb-ref`, `vl-propagate`, `vl-load-all`, `vl-doc-ref`, `vl-doc-set`, and the VLX group (`vl-doc-export`, `vl-doc-import`, `vl-list-exported-functions`, `vl-vlx-loaded-p`, `vl-unload-vlx`, `vl-list-loaded-vlx`, `vl-get-resource`) |
| ActiveX variants and safearrays | after `vl-load-com`: `vlax-make-variant`, `vlax-variant-type`, `vlax-variant-value`, `vlax-variant-change-type`, `vlax-make-safearray`, `vlax-safearray-fill`, `vlax-safearray->list`, `vlax-safearray-get-element`, `vlax-safearray-put-element`, `vlax-safearray-get-dim`, `vlax-safearray-get-l-bound`, `vlax-safearray-get-u-bound`, `vlax-safearray-type`, `vlax-3d-point`, `vlax-tmatrix`, `variant-value`, `safearray-value`, and the constants `vlax-vbEmpty` to `vlax-vbArray`; `:vlax-true` and `:vlax-false` always, and their older names `safearray`, `safearray-get-dim`, `safearray-get-l-bound`, `safearray-get-u-bound`, `safearray-get-element`, `safearray-put-element`, `safearray-type`, `variant` and `variant-type` |
| Environment | `getenv`, `setenv`, `getcfg`, `setcfg` |
| Memory and the old interpreter | `gc`, `mem`, `alloc`, `expand`, `pragma`, `arx`, `ads`, which do nothing or give what an empty session gives |
| AutoCAD alone | `arxload`, `arxunload`, the twenty `vlisp-` functions, `vlax-add-cmd`, `vlax-remove-cmd`, `vlax-reg-app`, the three product keys, `vl-init`, `vlarts-init`, `vl-bt`, `vl-bt-on`, `vl-bt-off`, `c:vlide`, `c:vldebug`, `vl-vbaload`, `vl-vbarun` and `vl-arx-import`, which are defined and refused |
| Menus and help | `menugroup`, `vmon`, `help`, `setfunhelp`, `fnsplitl`, `acdimenableupdate`, and, in a drawing's interpreter, `menucmd` and `getcname`; `vl-exit-with-error` and `vl-exit-with-value` are with the errors |
| Commands | `command`, `vl-cmdf`, `command-s`, and the symbol `PAUSE` |
| Asking | `getpoint`, `getcorner`, `getdist`, `getangle`, `getorient`, `getint`, `getreal`, `getstring`, `getkword`, `initget`, `entsel`, `nentsel`, `nentselp`, `getfiled` |
| Selection sets | `ssget`, `sslength`, `ssname`, `ssadd`, `ssdel`, `ssmemb`, `ssnamex`, `sssetfirst`, `ssgetfirst` |
| Entities | `entget`, `entmod`, `entmake`, `entmakex`, `entdel`, `entupd`, `entnext`, `entlast`, `handent` |
| Tables | `tblsearch`, `tblnext`, `tblobjname` |
| Extended data and dictionaries | `regapp`, `xdroom`, `xdsize`, `namedobjdict`, `dictsearch`, `dictnext`, `dictadd`, `dictremove`, `dictrename` |
| Variables | `getvar`, `setvar` |
| The session | `trans`, `osnap`, `alert`, `grtext`, `grdraw`, `grvecs`, `grclear`, `grread`, `redraw`, `textbox`, `textscr`, `textpage`, `graphscr` |
| ActiveX data | `vlax-ldata-put`, `vlax-ldata-get`, `vlax-ldata-delete`, `vlax-ldata-list`, `vlax-ldata-test` (defined from the start; in AutoCAD 2021 after `vl-load-com`) |
| ActiveX curves | after `vl-load-com`: the eighteen `vlax-curve-` functions, `getStartParam` to `isPlanar` |
| ActiveX objects | after `vl-load-com`: `vlax-get-acad-object`, `vlax-ename->vla-object`, `vlax-vla-object->ename`, `vlax-get-property`, `vlax-put-property`, `vlax-invoke-method`, `vlax-get`, `vlax-put`, `vlax-invoke`, `vlax-for` (before it too), `vlax-map-collection`, `vlax-dump-object`, `vlax-property-available-p`, `vlax-method-applicable-p`, `vlax-object-released-p`, `vlax-release-object`, `vlax-erased-p`, `vlax-read-enabled-p`, `vlax-write-enabled-p`, `vlax-typeinfo-available-p`; refused with a message: `vlax-create-object`, `vlax-get-object`, `vlax-get-or-create-object`, `vlax-import-type-library` |
| ActiveX members | after `vl-load-com`: 279 `vla-get-`, `vla-put-` and method functions of the objects of the drawing |
| Reactors | the 46 `vlr-` functions, the nineteen constructors among them (`vlr-command-reactor`, `vlr-lisp-reactor`, `vlr-sysvar-reactor`, `vlr-dwg-reactor`, `vlr-editor-reactor`, `vlr-object-reactor`, `vlr-acdb-reactor` and twelve more), `vlr-add`, `vlr-remove`, `vlr-reactors`, `vlr-data`, `vlr-owner-add` and the rest, with `vl-load-reactors` and `vlax-queueexpr`: [Reactors](#reactors) |
| Dialogs | `load_dialog`, `unload_dialog`, `new_dialog`, `start_dialog`, `done_dialog`, `term_dialog`, `action_tile`, `get_tile`, `set_tile`, `mode_tile`, `get_attr`, `client_data_tile`, `start_list`, `add_list`, `end_list`, `start_image`, `fill_image`, `vector_image`, `slide_image`, `end_image`, `dimx_tile`, `dimy_tile`, and the variables `$key`, `$value`, `$reason`, `$data`, `$x` and `$y` inside an action |

The functions of the last fourteen rows read or change the drawing, so they exist in the interpreter of a drawing and not in a bare
[`LispInterpreter`](xref:OpenCAD2D.Lisp.LispInterpreter): `(getvar "OSMODE")` there is `; error: no function
definition: GETVAR`. The pure ones, `angle`, `distance`, `polar`, `inters` and `cvunit`, need no drawing and are in both, and
so are the Visual LISP rows of lists, strings, files and the registry, blackboard and drawings, and the ActiveX variants and
safearrays. What a bare interpreter lacks of those is what comes from a drawing: `getfiled`, `sssetfirst`, `ssgetfirst` and
`nentselp`, the folder of the drawing that `findfile` searches, and the line typed at the command line that `read-line` and
`read-char` read when they are given no file (they give `nil` there).

### Numbers

An integer is 32 bits and wraps, as AutoCAD's does: `(+ 2147483647 1)` is `-2147483648`, `(* 65536 65536)` is `0`, and
`(/ 7 2)` is `3` where `(/ 7 2.0)` is `3.5`. A number typed larger than 2 147 483 647 is read as a real. A real is printed
to six significant digits, and a whole value keeps a `.0`: `(/ 1 3.0)` writes `0.333333`, `(* 2 50000.0)` writes `100000.0`,
`123456789.0` writes `1.23457e+08`.

`rtos` writes a distance in the drawing's units: `(rtos 12.5 4 2)` is `1'-0 1/2"`, architectural units to a half inch, and
`(rtos 1.005 2 2)` is `"1.01"`, rounded half away from zero on the binary-normalized mantissa (matching AutoCAD 2021's
16th-digit rounding, so `(rtos (+ 1e15 0.5) 2 8)` is `"1000000000000000"`, `(rtos 9999999999999996.0 2 8)` is
`"9999999999999998"`, and `9999999999999998` switches to `"1.00E+16"`). DIMZIN decides which zeros are dropped, as it does
in AutoCAD: at 8 `(rtos 1.0 2 2)` is `"1"`. Scientific exponents are clamped to two digits (`E+99` / `E-99`:
`(rtos (* 1e99 1e99) 2 2)` is `"1.00E+99"` and `(rtos 1e-100 1 2)` is `"1.00E-99"`), and an infinity writes `0.00E+99` (to
the given places). In modes 3, 4 and 5, lengths above `119999000000` (such as `1e15`) or texts longer than 24 characters
fall back to scientific form (`(rtos 1e15 4 8)` and `(rtos 1e15 5 8)` are `"1.00000000E+15"`), fractional denominators wrap
with a 32-bit shift at precision 31 and above (`(rtos 0.3 5 31)` is `"-644245093/-2147483648"` and `(rtos 0.3 5 40)` is
`"77/256"`), and whole parts truncate to 32-bit integers (`(rtos 2147483648.0 5 2)` is `"-2147483648 -1/0"` and
`(rtos -2147483648 5 2)` is `"--2147483648 -1/0"`). A mode outside 1 to 5 (such as `6`, `7` or `-1`) raises `bad argument
value: rtos mode: <n>`, and a negative precision raises `bad argument value: rtos prec: <n>`.

`angtos` formats angles in all five modes across every precision (0 and above) using AutoCAD 2021's turn reduction,
honouring the drawing's `ANGBASE` and `ANGDIR` (as `angtof` does in reverse), and sharing the 16-digit decimal rounding of
`rtos`. At low and half-unit precisions (0 to 4), decimal degrees, grads and radians
follow the shared binary-normalized rounding — `(angtos (* 5.5 (/ pi 180.0)) 0 0)` is `"6"`, `(angtos (* 255.5 (/ pi 200.0)) 2 0)`
is `"256g"`, `(angtos 0.905 3 2)` is `"0.90r"`, and `(angtos 6.275 3 1)` is `"6.3r"` — while degrees/minutes/seconds (mode 1)
adds half a degree at precision 0 (`(angtos (* 11.5 (/ pi 180.0)) 1 0)` is `"11d"`), half a minute at precisions 1 and 2
(`(angtos (* (/ 2.5 60.0) (/ pi 180.0)) 1 2)` is `"0d2'"`), and formats seconds through the decimal rounder from precision 3 on
(`(angtos (* (/ 21.5 3600.0) (/ pi 180.0)) 1 4)` is `"0d0'22\""`). An angle rounding up to a full turn wraps to zero in modes 0
and 1 (`(angtos (- (* 2 pi) 1e-12) 0 8)` is `"0.00000000"` and `(angtos (- (* 2 pi) 1e-12) 1 8)` is `"0d0'0.0000\""`), while grads and radians keep
`"400g"` (`(angtos (- (* 2 pi) 1e-12) 2 0)`) and `"6.2832r"` (`(angtos (- (* 2 pi) 1e-12) 3 4)`). At high precisions (16 and
above), mode 1 writes up to 13 decimal places of seconds (from precision 17) and mode 4 up to 9 (from precision 13):
`(angtos 1.4 1 16)` is `"80d12'50.728745934866\""`, `(angtos 1.4 1 17)` is `"80d12'50.7287459348663\""`,
`(angtos 1.4 2 16)` is `"89.12676813146138g"`, and `(angtos 0.1 3 20)` is `"0.09999999999999998r"`.

In surveyor's units (mode 4), `angtos` writes a bearing in degrees from north or south: `(angtos 0.5 4 0)` is
`"N 61d E"`. From precision 1 a letter stands for the quarter where the bearing, rounded to the places the precision shows,
is the quarter: `(angtos 0.0 4 2)` is `"E"`, `(angtos 0.0087 4 2)` is `"N 89d30' E"`. At precision 0 AutoCAD 2021 adds half
a degree and writes a letter for east or west only where that lands on `90d0'` (bearings of 89d30' up to, not counting,
89d31' from north or south), and never one for north or south, and the presenter does the same: `(angtos (* 0.5 (/ pi 180.0)) 4 0)`
and `(angtos 0.0087 4 0)` are `"E"`, `(angtos (+ (* 0.5 (/ pi 180.0)) 1e-14) 4 0)` and `(angtos 0.0088 4 0)` are `"N 89d E"`,
and the quarters themselves are `(angtos 0.0 4 0)` `"N 90d E"`, `(angtos pi 4 0)` `"S 90d W"`, `(angtos (/ pi 2) 4 0)` `"N 0d W"`
and `(angtos (* 1.5 pi) 4 0)` `"S 0d E"`. The side comes from the angle as given, not from the quarter it is rounded to:
`(angtos 3.14159265358979 4 0)`, a hair under pi, is `"N 90d W"`, and a hair under a whole turn is `"S 90d E"`. `angtof` reads surveyor bearings with bare numbers in the given mode (`(angtof "N45E" 2)` is `49.5°` and `(angtof "N45E" 3)` is `nil`), accepts negative degree offsets (`(angtof "N-45dE" 0)` is `135°`), and shares `CadUnits.TryAngle` (as `distof` shares `CadUnits.TryLength`) with command-line input.

### Errors

An error stops the form and writes one line, as AutoCAD does: `(car 1)` writes `; error: bad argument type: consp 1`, and
`(foo)` with no function of that name writes `; error: no function definition: FOO`. A routine that defines `*error*` has it
called with the message instead, and sees the local variables of the function that failed. `vl-catch-all-apply` catches an
error and gives it back as a value:

```lisp
(setq r (vl-catch-all-apply 'car '(1)))
(vl-catch-all-error-p r)           ; T
(vl-catch-all-error-message r)     ; "bad argument type: consp 1"
```

The list of arguments may be left out: `(vl-catch-all-apply '(lambda () 5))` is `5`. A dotted argument list such as `(vl-catch-all-apply '+ '(1 . 2))` is caught as an error object whose message is `bad tail of lambda formal arguments list: 2`, matching AutoCAD 2021.

A routine that calls itself without end stops at 20 000 nested calls with `internal stack limit reached (simulated)`, as
AutoCAD's does at its own limit, and neither `*error*` nor `vl-catch-all-apply` sees it. The presenter keeps running. So
does a form of 20 000 open parentheses: the reader stops there with the same kind of error instead of running out of stack.

A fault inside the presenter's own code, a built-in that throws where AutoCAD would give a value, is not a crash: it is the
error `internal error: <what the code said>`, which `*error*` and `vl-catch-all-apply` see like any other and which gives
the local variables back as they were.

Esc while a routine asks the user is the error `Function cancelled`, and it is seen the same way: `*error*` is called
with it, with the locals of the function that asked.

`*error*` holds AutoCAD's own SUBR in a fresh session, as AutoCAD 2021 does: `(type *error*)` is `SUBR`, calling it by hand gives
`nil` and writes nothing, and an error that reaches the top writes `; error: message` as before. A routine that saves it, puts its own
function there and puts the saved one back (`(setq *error* old)`) leaves the session as it was; `(setq *error* nil)` leaves the same
default line. `vl-exit-with-error` and `vl-exit-with-value` end the evaluation quietly, with whatever argument: nothing is written, no
`*error*` is called, the rest of a handler that calls one does not run, and under `vl-catch-all-apply` the error object has no message
(`vl-catch-all-error-message` is `nil`).

### Speed

A loop of a million steps, `(repeat 1000000 (setq i (1+ i)))`, takes 48 ms here and 157 ms in AutoCAD 2021, both measured on
one machine, the presenter's a Release build.

Drawing functions keep up on large drawings (Release build, medians of 3 runs): adding, checking and removing 20 000
entities with `ssadd`/`ssmemb`/`ssdel` takes 46 ms; on a drawing of 20 000 entities, 1 000 `entget` calls on extended
records take 23 ms, 1 000 `handent` calls for missing handles 15 ms, making 1 000 lines with extended data by `entmakex`
137 ms, 500 `entmod` + `entupd` edits 328 ms, and `(ssget "X" '((0 . "LINE") (8 . "WALLS")))` 41 ms; walking 6 000
entities with a multi-column `MTEXT` by `entnext` takes 22 ms, and walking 2 000 layers by `tblnext` 14 ms.

## Typing at the command line

A line that starts with `(` or `!` is AutoLISP, at the Command prompt and at any prompt that does not ask for text. `!p`
writes the value of `p`. A form with an open parenthesis or string waits under the prompt `(_>`, one `(` more for each open
parenthesis and a `"` for an open string; Enter adds an empty line and Esc drops it. At a command's prompt, a value answers
it: a list of two or three numbers is a point, a number or a string is typed as it is, and nil asks again. `(defun
c:name ...)` makes `NAME` a command in either case: built-in names win, then `c:` commands, then aliases.

A form that asks for input, typed at a command's prompt, suspends the command and asks its own question, as AutoCAD does,
and the answer goes to the command as the value of the form. At the prompt of LINE after `0,0`, `(getpoint "X: ")` asks
`X: `; `5,5` answers it, and LINE takes the point `(5.0 5.0 0.0)` as its next point. A form that starts a command of its
own does not answer the prompt it was typed at.

A line is taken whole: Space types a space in it, and no word of it is read as an object snap. A bare word or number is
still a command: `1` at the Command prompt is not the number 1. A word that is no command writes `Unknown command "FOO".
Press F1 for help.`, with the name in capitals as AutoCAD writes it, whether it was typed or run by `command`.

What an evaluation writes comes first, then its value on the same line, as AutoCAD writes them: `(princ "hi")` writes
`hi"hi"`, where `(progn (princ "hi") (princ))` writes `hi` alone, the empty `(princ)` returning nothing to write. A new
line in the text starts a new line of the command line.

Text with no new line after it leaves its line open, and what comes next goes on that line, as in AutoCAD's console: the
echo of a command the routine starts (`(princ "A") (command "_.LINE" ...)` writes `A_.LINE`), the keys a `grread` loop
echoes with `princ` (`"\nType: "` and a key of `a`, `b`, `c` write `Type: abc`, not `Type:` over three lines), and the
prompt of a get function with the answer typed to it (`(princ "A") (getstring "q: ")` answered `x` writes `Aq: x`). With
CMDECHO 0 the command writes no echo, so the text before it and the text after it are one line. A new line, or any line
the command line writes, closes it: the text a routine writes after a get function was answered is a line of its own.

A `c:` command can be typed in either case and is offered by AutoComplete from its first letters. Enter repeats it, as it
does any command. A routine that runs no command and changes nothing leaves no undo step, and one whose command changes
nothing, `(command "DIST" ...)`, leaves a step of no edits that `U` writes as "GROUP name". It is the evaluation of its function, not a command
with a body of its own, so the function can run commands with [`command`](#commands-command-and-vl-cmdf) and ask the user
with the [get functions](#asking-the-user): while it waits, the prompt it asks is the one on the command line, and the
object snaps, transparent ZOOM and PAN, and the refusal messages work at it as at any prompt. Typing `'name` (or `'_name`,
`'_.name`) at a non-text prompt of another command runs `c:name` transparently with the outer command still active
(`CMDACTIVE = 1`, no `Resuming` line), feeding any returned point, number, string or selection back to the prompt (a
transparent built-in such as `'ID` still wins over `c:id`, while a non-transparent built-in such as `'CIRCLE` yields to
`c:circle`; inside `(command ...)` transparent `c:` calls do not reenter LISP).

## Loading

`(load "name")` reads the file and evaluates its forms one at a time, and gives back the value of the last. Any rooted
path — a full path, a root-relative path (`\tools.lsp`, `/tools.lsp`), or a drive-relative path (`D:tools.lsp`) — is
resolved directly against the current folder or drive rather than searching the support folders; any unrooted name is
looked for in the support folders, in order, those of Options › Files › Support File Search Path
and then [the Lisps folder](#the-lisps-folder) of the program, and `.lsp` is added where the name has no extension.
A name with a relative folder in it (`Sub/x`, `./x.lsp`, `..\x`) is looked for the same way, in the same folders in the
same order, so a subfolder of a support folder is reached by naming it; `./` does not mean the folder of
the program or of the process, but each of the folders searched. The folder of the drawing is not searched, and neither is the
current folder, unless LEGACYCODESEARCH is 1 ([Trusted folders and SECURELOAD](#trusted-folders-and-secureload)): AutoCAD does not
search them either (OpenCAD2D is stricter than AutoCAD 2021 for trailing dots, trailing spaces and NTFS alternate data streams
such as `payload.lsp.`, `payload.lsp ` and `payload.lsp:stream`, which are also kept out at 0; AutoCAD 2021 found `payload.lsp.`
and `payload.lsp `). A file that is not found is `; error: LOAD failed: "name"`, or the value of the second argument where
there is one; an error inside the file ends the load and leaves what ran before it.

```lisp
(load "tools")                     ; the first tools.lsp of the support folders, then of Lisps
(load "Sub/tools")                 ; the first Sub/tools.lsp of the same folders
(load "./tools.lsp")               ; the same as (load "tools")
(load "tools" "not found")         ; "not found", where there is none
```

Where the file is found and the gate refuses it, a name with a relative folder and an extension (`./Sub/x.lsp`) is
`; error: File load canceled: D:/Work/Sub/x.lsp`, the full path with forward slashes, as AutoCAD 2021 writes it; a name with
no extension (`Sub/x`) is passed over for the next folder and ends as `LOAD failed`, as a bare name does.

A file with a UTF-16 LE or BE BOM is read as UTF-16; a file with a UTF-8 BOM is read as UTF-8 (replacing invalid bytes
with `U+FFFD` and matching AutoCAD 2021's `;` comment line-break stride); otherwise valid UTF-8 is read as UTF-8 and
any other bytes as the machine's ANSI code page. Compiled files (`.fas` and `.vlx`) are refused.

### APPLOAD

APPLOAD (Manage tab, Applications, Load Manager) shows Load/Unload Applications, a window of 900 by 700 that waits over
the presenter until Close, so there is one place for AutoLISP files and plugins. What a file writes goes to the command line as it loads. The window has a toolbar, five chips and
one table.

**Load… (.lsp, .dll)** shows the Windows Open dialog, several files allowed, with the filters "Applications
(\*.lsp;requirements.txt;\*.dll;\*.csproj)" (the first), "Lisp files (\*.lsp)", "Python tools (requirements.txt)", "Plugins
(\*.dll)", "C# plugin (\*.csproj)" and "All files (\*.\*)". **Load folder…** beside it asks for a tool's folder instead: a
folder with a `.csproj` loads as a [C# plugin](plugins.md#a-plugin-as-c-source), one with a `requirements.txt` as a
[Python tool](python.md#where-tools-load-from). Load… opens in the folder of the last Load, which
the settings keep (`appLoadFolder` under `support`). Each file is loaded in the order chosen:

| File | What Load does |
|---|---|
| `tools.lsp` | loads it into the drawing shown, as `CadCommandSession.LoadLisp` does: what the file wrote, then `tools.lsp successfully loaded.`; a file with an error runs up to the error and writes the `; error:` line; it is listed, with the `c:` commands it defined before the error, where it defined any (they stay bound, and Unload takes them away), and has no row where it defined none |
| `CircleTools.dll` | goes to the [plugin manager](plugins.md), as NETLOAD does, which asks once about a file outside its trusted folders |
| `Stairs.csproj` | goes to the plugin manager as a .dll does, which compiles the plugin of its folder ([a plugin as C# source](plugins.md#a-plugin-as-c-source)), asking first whether to download the NuGet packages it names |
| `requirements.txt` | loads the Python tool of its folder as PYLOAD does: its commands and ribbon buttons come from its `plugin.json` and no Python starts ([Python commands and tools](python.md#where-tools-load-from)); the line is `Stairs loaded: STAIRSPY.` |
| `Rings.py` | refused: a lone `.py` is not a tool, and the line says to put it in `Pythons\Rings\` as `__init__.py` ([a lone `.py`](python.md#a-lone-py)) |
| `.arx`, `.dbx`, `.dvb`, `.fas`, `.vlx` | refused with `tools.fas cannot be loaded: .arx, .dbx, .dvb, .fas and .vlx files are not supported.` |
| any other file | refused with `readme.txt is not an AutoLISP file, a Python file or a plugin.` |

Every line goes to the command history, and a load that fails is also told in the window, by the
[load-result line](#the-load-result-line). **Reload** loads the rows chosen again: an AutoLISP file is
loaded as Load loads it, a plugin as PLUGINRELOAD does. **Unload** unloads the rows chosen, and so does the
Delete key: a plugin as PLUGINUNLOAD does; an AutoLISP file has the `c:` commands it defined removed from
the interpreter, so that typing one is an unknown command, though a name that is also an alias, such as `AA` for AREA, goes
back to the alias. The other functions it defined stay until the drawing is closed, as in AutoCAD, which cannot unload an
AutoLISP file either. The row of an AutoLISP file stays in the table, unticked, as the row of a plugin does, whether it was
unloaded by Unload, by Delete or by unticking its On box: a second click on the same box (a double click is two) ticks it
again and loads the file, and no other row moves. It stays in a new window too, and after the app is restarted, as AutoCAD
keeps its History list: every file loaded, by Load…, a drop, LISPLOAD, NETLOAD or `(load)`, is kept in the settings with the
commands it last defined (`knownApplications` under `support`, a path to its commands), and a file not loaded shows those
commands, so that a `pair.lsp` that defined `c:KEEP1` and `c:KEEP2` and was unloaded still lists `KEEP1, KEEP2`. A known file
that has gone from the disk still shows, with its path, and ticking it gives the load-failure line of any file that cannot be
loaded. A file of the `Lisps` folder (or the `Pythons` folder) is kept the same way, so that once unticked it stays in the table, off, in a new window and after a restart (it loads again at the next start). **Settings…**, the button after
Remove, opens Plugin Settings for the one row chosen that is a loaded plugin or Python tool declaring settings, and is greyed
otherwise, with a tooltip that says why; a small slider mark after the name of such a row shows it ([the settings](plugins.md#what-the-window-adds)).
**Remove**, the
button after Unload, with red text, unloads the rows chosen where they are loaded and takes them out of the table, out of the
known list and, for an AutoLISP file, out of the Startup Suite; for a plugin the plugin manager forgets it, its At start entry
too, so that it is gone until its file is loaded again. A file of the `Lisps`, `Pythons` or `Plugins` folder cannot leave the table, as
it loads at every start: Remove is greyed when only such rows are chosen, and its tooltip says so; with both kinds chosen it
acts on the others. Unload and Delete never take a row out. Reload and a tick of a box
keep the rows chosen. A file loaded again drops the `c:` commands it no longer defines: a `pair.lsp` that defined `c:KEEP1`
and `c:GONE1`, edited to define `c:KEEP1` only and reloaded, leaves `GONE1` an unknown command, so that no command stays bound
that no row lists.

The chips, **All 4**, **Lisp 3**, **Python 0**, **Plugins 1** and **C# source 0**, show the number of rows of each kind and
filter the table; **Plugins** counts the plugins built as a .dll, and **C# source** those given as source. The table
has the columns:

| Column | What it shows |
|---|---|
| On | whether the file is loaded; untick to unload it, tick to load it again |
| Name | the file name of an AutoLISP file, the name of a plugin |
| Kind | Lisp in green, Python in amber, Plugin in blue, C# source in light purple |
| Commands | the commands it defines, separated by commas, in the order defined; the tooltip has the full list |
| File | the full path, with an ellipsis where it is long, and the path as tooltip |
| At start | whether it loads at every start |

The rows are sorted by name and then by file, either case the same, and several can be chosen with Ctrl or Shift. A path
written with forward slashes, as a hand-edited suite may have it, is the same file as the one with backslashes, and has one
row. The commands of an AutoLISP file are the `c:` functions it defined while it loaded: a file that defines `c:AA` and `c:BB` shows
`AA, BB`, one that defines none shows nothing (`CadCommandSession.LispCommandsOf`). The list is that of the drawing shown,
as `LoadedLispFiles` is, whether the file came by Load, by `(load)` or as a startup file, and each drawing has its own. The
files of the [Startup Suite](#the-startup-suite) that are not loaded now stay in the table with On unticked, so that they can
be loaded or taken out of the suite.

**At start** is the Startup Suite: ticking it for an AutoLISP file puts the file at the end of the suite, saved at once, and
unticking takes it out (`lispStartupSuite`, so a suite from an earlier version carries over); for a plugin it is the startup
list of the plugin manager. A file in the `Lisps` folder, at any depth (`Lisps/Deep/deep.lsp` as much as `Lisps/tools.lsp`),
or a plugin in the `Plugins` folder, beside the app always loads, so its box is ticked and greyed. Files dragged from Explorer
onto the table are loaded in the order of the drop.

A window that shows no such dialog (`MainViewModel.ShowAppLoad` null) says `Load/Unload Applications cannot be shown here.`
for APPLOAD. The History list, Add to History, Files of type and the Startup Suite window of earlier versions are gone, and
the keys `appLoadHistory`, `appLoadFileType` and `appLoadAddToHistory` of a settings file are ignored when it is read.

#### LISPLOAD

LISPLOAD (Manage tab, Applications, Load Lisp) loads AutoLISP files without opening the window: it shows the Windows Open
dialog filtered to "Lisp files (\*.lsp)", several files allowed, opened in the folder of the last load (`appLoadFolder`), and
loads the files chosen in the order chosen, as Load… does, with the same lines on the command history; the folder of the last
file is kept for the next time. Cancelling the dialog loads nothing. A window with no Open dialog
(`MainViewModel.AskLispFiles` null) says `LISPLOAD needs a file dialog, which the window cannot show here.` Command Aliases and Keys (Options › User Preferences)
lists it as "Choose AutoLISP files to load". The Applications panel of the Manage tab has Load Plugin (NETLOAD,
the Open dialog for a plugin `.dll` or `.csproj`) and Load Python (PYLOAD, the Open dialog for the `requirements.txt` of a Python tool).

#### SHAREDOWNLOAD

SHAREDOWNLOAD (Manage tab, Applications, From Share) shows **Download from Share**, the window that brings a tool from
[opencad2d.com/share](https://opencad2d.com/share) into the app. Paste the link of the tool's page,
`https://opencad2d.com/share/stairs` (a trailing slash, a `www.` and a query are let go; the page in another language of the
site, such as `https://opencad2d.com/vi/share/stairs` or `https://opencad2d.com/zh-cn/share/stairs`, is the same link), and press **Find** (or Enter). The
window opens with the keyboard in the link box; when the box is empty and the clipboard holds a Share link, the link is put in
the box already, selected, and nothing is asked of Share until Find is pressed. Find makes the window ask
Share for the tool and its cover picture and shows the picture, the name and summary, the **Type** (AutoLISP, a Python tool,
or C# source compiled when it loads), the **Version** and author (`1.2, by archi_tools`), the **SHA-256** of the file
(`9c4e1b7a03f2…d41a7b3e90`; with several files the first one's and how many more), **On this PC**, the **Review** (Share shows
only tools its reviewers approved, with the day), the commands it **Adds** and the **File** with its size and the licence (every
tool on Share is MIT): `Stairs.cs, 6 KB, MIT licence`. A link that is not a tool's page says so (`That is not the link of a tool
on Share. Paste the address of its page, such as https://opencad2d.com/share/stairs.`) and asks nothing; a tool Share does not
have says `Share has no tool called "nothing".`; a server that cannot be reached, that is too slow, that redirects, or whose
answer is too big or is not the tool asked for says so in a sentence. Whatever else goes wrong ends as a sentence too, never as
a crash, and shows no tool. The window opens in the middle of the main window and stays there as it grows when a tool is found, until you drag it.

The app asks Share only when **Find** or **Download** is pressed: opening the window and typing a link ask nothing, and
there is no update check and no call in the background. Find is one request for the tool and one for its picture; Download is one
request for each file of the live version. Every request says `User-Agent: OpenCAD2D/<version>`, has a limit of 60 seconds for
the whole of it, body included (`Share did not answer in time, so the download broke off.`), and a limit of size: the tool's
answer 1 MB, the picture 5 MB, each file the size the API gave and never more than 64 MB (more bytes than that are refused as they
arrive). A redirect is an error, and the app's own client follows none; a file is fetched only from `opencad2d.com` or
`www.opencad2d.com`, and the slug in the answer must be a slug (lower-case letters, digits and hyphens) and the one in the link,
since the slug names the folder the tool is saved in. A connection that drops mid-file says `the download broke off`, and a disk
that cannot be written says `could not be written`: the two are told apart. **Close** cancels what is going on, and nothing is
loaded after it.

**On this PC** compares the copy this app installed with the live file by SHA-256. The install leaves `share.json` in the
tool's folder (the slug, the version, the name and SHA-256 of each file as Share gave them, and the path and SHA-256 of each file
written), and that is the copy: `Not on this PC` where there is none (or its files are gone); `1.1 (SHA-256 3f8a2c6e91d4…), the
same file` where the SHA-256 of each file is the live one's; `…, so this is a newer file` where the version on Share is later
than the copy's (`1.10` is later than `1.9`) and `…, so this is an older file` where it is earlier; `…, a different file of the
same version` where the number is equal and the bytes are not. Each file on disk is hashed against `share.json`, so a file you
edited, replaced or deleted shows `Changed on this PC: stairs.lsp (installed as 1.1 (SHA-256 3f8a2c6e91d4…))`. The main button
says what it will do: **Download**, **Update to 1.2**, **Download again** or **Replace with 1.0** (also for a changed copy), each
with `and load` while **Load it now, and at every start** is ticked.

**Nothing runs unless that box is ticked.** Ticked, **Save to** is the folder of the tool's kind beside `OpenCAD2D.Core.dll`,
under the tool's slug. Unticked, it is `Share\<slug>` beside the same folders: the app never loads from `Share`, so the tool is
only saved, and the result line says `Saved; not loaded. Load it from the Applications window.` The **…** button picks another
folder for the tool's own folder to be made in, whatever the box says (a new Find goes back to the kind's folder):

| Kind | Folder, box ticked | What the app does with it |
|---|---|---|
| AutoLISP | `Lisps\stairs\` | every `.lsp` in it loads into each drawing when it opens, at any depth; the window loads them now in name order |
| Python tool | `Pythons\rings\` | a folder directly in `Pythons` that holds a `requirements.txt` is a tool, loaded when the app starts; the window loads it as PYLOAD does |
| C# source | `Plugins\stairs\` | a folder with a `.csproj` is a plugin compiled when it loads; the window loads the folder as PLUGINLOAD does |

**Download** puts each file in a hidden staging folder, `Share\.share-tmp\<id>` (on the volume of the tool's folder; beside
the tool's folder as `.share-tmp` where that is on another volume), never inside `Lisps`, `Pythons` or `Plugins`, which the app
walks. Each file's SHA-256 is compared with the one Share's API gave (a difference is refused: `stairs.lsp from Share does not
match its SHA-256 (Share recorded 3f8a2c6e…, the download is 91d4a7b0…), so it was not installed.`), a `.zip` is unpacked with
every entry checked first, and the whole new tool folder is built there. Then the old folder is renamed aside, the new one
renamed into place and the old one deleted; where the second rename fails the first is undone, so a failure, a locked file or a
cancel leaves the old version as it was (or no folder, if there was none). Whatever an install cut off left in the staging folder
is cleaned at the next Find and the next install, and an old version whose folder is gone is given back.

**Your own files are never lost.** A file the install wrote that you changed, and any file of yours that stands where the tool
writes one, is kept beside the new one as `stairs.lsp.local-2026-11-28` (`-2`, `-3` for a second one the same day); any other
file of yours in the folder is carried over where it is. Where the copy is `Changed on this PC`, **Download**, **Update** and
**Download again** first ask, in a message box, whether to replace what you changed (`stairs.lsp is not as Share's install left
it in …`), and do nothing on No; going ahead keeps the copies, and the result line says so (`Your changes were kept as
stairs.lsp.local-2026-11-28.`). A file of the older version that the new one does not have is removed, after the same copy if
you had changed it.

What Share takes, and the app installs, is source: `.lsp`, `.dcl`, `.py`, `.cs`, `.csproj`, `.json`, `.txt` and `.md`. A name
(a file's or a zip entry's) is refused when it has a path out of the folder (`..\evil.cs`, `/etc/x`, `C:\x`), a stream
(`a.lsp:hidden`), a part Windows keeps for a device (`CON`, `PRN`, `AUX`, `NUL`, `COM1` to `COM9`, `LPT1` to `LPT9`, with any
extension: `con.lsp`), a part that starts with `.share-` (the staging's), or is not source (a `.dll`, a `.fas`, a zip inside a zip),
and when two names differ only in case (`Stairs.lsp` and `stairs.LSP`); a tool whose files and zips unpack to more than
64 MB or more than 2,000 entries in total is refused too, as is installing directly into a drive or share root. Concurrent
installs into the same tool folder wait their turn, and directory junctions or symbolic links in an existing folder are
skipped during carryover and cleanup so nothing outside the tool folder is copied or deleted.
Nothing is written then.

Loading goes through the loaders of Load/Unload Applications, so the tool shows there as any other does and a failure is
the loader's own line. A tool saved in the program's folder loads at every
start whether the box is ticked or not; one saved in a folder you picked with **…** is also put on the Startup Suite (the Python
Startup Suite for a Python tool, the plugin startup list for C# source) when the box is ticked. The result line says what
happened: `Stairs 1.2 replaced 1.1 and is loaded; its SHA-256 matches the one on Share. Type STAIRS to use it.`; for a new tool,
`Stairs 1.2 was saved to C:\...\Plugins\stairs and is loaded; ...`; and where the load fails, in red, `Stairs 1.2 was saved to
C:\...\Plugins\stairs, but it did not load: <the loader's line>.` The files stay saved. After a good install the card gives way
to the result line and the button reads **Done**, which closes the window. **Browse Share in the browser** opens
`https://opencad2d.com/share` in the default browser.

A window with no such dialog (`MainViewModel.ShowShareDownload` null) says `Download from Share cannot be shown here.` The
engine behind the window is `OpenCAD2D.Share` in `OpenCAD2D.Core`, internal to the app: `ShareClient` over an `HttpClient` it is
given, `ShareInstaller` and `ShareCopy`.

#### The load-result line

Above the hint at the foot of the table sits a red line, hidden until a load fails: a dark red fill, a red border and a round
error icon. It names the file in bold, then says `failed to load: ` and the error as the command history wrote it, so a
`bad.lsp` that stops at `(car 5)` reads **bad.lsp** `failed to load: ; error: bad argument type: consp 5`; for an AutoLISP file
that defined `c:` commands before the error it adds `(ERRONE was defined before the error)`, or `(AA, BB were defined before
the error)` for two. On the right, in grey, it says `Shown until the next load`. It is shown for a .lsp or a .dll that fails
from Load…, from a drop, from Reload or from the On box, for a file type that is refused (`old.arx cannot be loaded: ...`), and
for Load… with no drawing open (`Open a drawing to load tools.lsp.`). A C# source that does not compile reads
**Stairs.csproj** `did not compile: 2 errors. Stairs.cs(12,9): error CS0103: The name 'x' does not exist in the current
context`, the count and the first error, with `Every error is on the command line` on the right; its tooltip holds every
error, as the command line has them. Where several files fail in one Load…, it shows the last
one with `(and 1 more)`. A load with no failure hides it; a load that succeeds shows nothing, as no success banner is drawn.
The history keeps every line as before. In code, `AppLoadViewModel.HasLoadError`, `LoadErrorName` and `LoadErrorText` carry it.

#### Dropping a file on the window

A file dropped anywhere on the window (the drawing, the command line, the ribbon, the palettes) is taken as AutoCAD 2021
takes it, each file in the order of the drop. A `.lsp`, `.fas` or `.vlx` runs the line a drafter would type at the command
line of the drawing shown, `(LOAD "D:/x/tools.lsp")` (LOAD in capitals, the path with forward slashes), so the history
reads `Command: (LOAD "D:/x/tools.lsp")` and then what the file writes. The SECURELOAD question comes as for a typed
`load`: outside the trusted folders at SECURELOAD 1 it asks, Do Not Load leaves `; error: File load canceled:
D:/x/tools.lsp`, and Load Once holds for that file for the session. A `.fas` or `.vlx` gets the question too, then the
interpreter's refusal of compiled AutoLISP as its `; error:` line. The file
shows in Load/Unload Applications as every loaded file does. A `.scr` runs `_SCRIPT` and answers its file prompt with the path
in quotes, `Enter script file name <...>: "D:\x\draw.scr"`, with no question, as SCRIPT typed. A `.arx`, `.dbx` or `.dvb`
writes APPLOAD's refusal line, `tools.arx cannot be loaded: .arx, .dbx, .dvb, .fas and .vlx files are not supported.`; any
other file (`.dcl`, `.txt`, `.ghplugin`) gets a box titled Drag and Drop that reads `No association..D:\x\notes.txt`, with OK,
and nothing on the command line. A plugin dropped goes the way of Load… in Load/Unload Applications, as AutoCAD 2021 does not
do: a `.dll`, a `.csproj` or a folder with a `.csproj` is loaded by the plugin manager, which asks about a file outside its
trusted folders, so a `.dll` dropped from the Desktop raises the same warning. A `.dwg` or `.dxf`
goes by where it lands, as in AutoCAD. Dropped on the drawing area (the canvas, or anywhere in the window but the DRAWINGS
list and the title bar) it is inserted as a block: the history reads `Command: _-INSERT Enter block name or [?]:
"D:\x\plan.dwg"` and `Units: Millimeters   Conversion:    1.0000`, then the prompt asks for the insertion point, and the
scale and the rotation after it, as a typed `-INSERT` of a file does; Esc cancels. AutoCAD inserts one drawing at a time, so
of several dropped together the first is inserted and the rest are passed over without a word. With no drawing open there is
nothing to insert into, and the drawing opens, as AutoCAD opens it then. Dropped on the DRAWINGS list or the title bar a
drawing opens, and several dropped together all open. While a command or a routine waits for an answer, the files that
load, run or show the box, and a drawing dropped on the drawing area, are ignored with no word, as AutoCAD ignores them:
nothing is loaded or inserted, the command is not cancelled and nothing is queued; with no drawing open the files that load,
run or show the box are passed over too. A folder with a `requirements.txt` (a Python tool), or that file, loads as Load… of this
window loads it, with no typed line: the tool writes `Stairs loaded: STAIRSPY.`, or the reason it was not loaded. A `.py` is
refused with the line that says how to make it a tool.

### When a drawing opens

Each drawing that opens runs, in this order:

1. `acad.lsp`, the first one found along the search path (the support folders, then the Lisps folder), once for the run of
   the program, and not again for the drawings opened after the first (set `ACADLSPASDOC` to 1, or
   [`LispStartup.AcadLspAsDoc`](xref:OpenCAD2D.Lisp.LispStartup.AcadLspAsDoc) to `true`, to load it into every drawing instead);
2. `acaddoc.lsp`, the first one found along the search path, for every drawing;
3. each `.lsp` file in [the Lisps folder](#the-lisps-folder) and its subfolders, in the order of the walk;
4. each file of the Startup Suite, in order;
5. the function `S::STARTUP`, where one of these files defined it. It may be made with `defun` or with `defun-q`, which
   AutoCAD's documents recommend so that several routines can add to it; its value is not written.

What the files write goes to the command line, and an error in one is written and does not stop the next. A file that is
not found is no line for `acad.lsp` and `acaddoc.lsp`, which most machines do not have, and a `; error: LOAD failed:` line
for a file of the Startup Suite. [`LispStartup`](xref:OpenCAD2D.Lisp.LispStartup) does this for one run of the
program; the window gives it each drawing it opens, and each time it fills the Startup Suite from the settings. AutoCAD
has no step 3: it loads the files that come with a program, a menu's `.mnl`, between `acaddoc.lsp` and the Startup Suite,
and the Lisps folder takes that place.

### The Lisps folder

`Lisps` is the fourth default folder beside `OpenCAD2D.Core.dll`, with `Fonts`, `Hatches` and `Linetypes` (in the app,
beside the exe). Put AutoLISP files in it, and the `.dcl` files they use: every `.lsp` file in it, at any depth, is loaded
into each drawing when the drawing opens, so a folder of 12 routines is there for every drawing with no APPLOAD and no
Startup Suite entry.

- **Order.** The folder is walked depth first: its own files load in the order of their names, ignoring case, so
  `10-layers.lsp` comes before `20-dims.lsp` and `a-b.lsp` before `a.lsp`; name them with a number to say which first. Then
  come its subfolders, in the same name order, each walked the same way, so `Lisps\z.lsp` loads before `Lisps\Acme\a.lsp`
  and `Lisps\Acme\Old\x.lsp` after `Lisps\Acme\y.lsp`. A subfolder that is a junction or a symbolic link, or is hidden or a
  system folder, is not entered, and one that cannot be read is passed over. An error in a file is written and the next
  one loads. The extension must be exactly `.lsp`: `x.lspx` and `notes.txt` are left alone. A compiled `.fas` or `.vlx`
  writes the same refusal a `load` of it does, once for each drawing, and the rest load. `acad.lsp` and `acaddoc.lsp` put
  in the folder itself are found as those two files (steps 1 and 2) and load once, not again in step 3; a file of the same
  name in a support folder wins. One in a subfolder is an ordinary file and loads in its turn.
- **Search path.** The folder is on the search path after the support folders of Options › Files › Support File Search Path, where it exists, so
  `load`, `findfile` and `load_dialog` find a file in it by its bare name, and a routine can `(load "helpers")` the file
  beside it. Its subfolders are not on the path, so a file in one is named with its folder, `(load "Acme/helpers")`. It is
  not on the path of linetypes and hatch patterns. A folder you list yourself in Support File Search Path, the
  Lisps folder included, is searched once, where you put it.
- **Trusted.** The folder lies under the program folder, which [SECURELOAD](#trusted-folders-and-secureload) always
  trusts, so its files load with no question at SECURELOAD 1 and 2. A test or a host that places `Lisps` elsewhere gets the
  gate's answer for that folder.
- **Every drawing.** What is here runs for every drawing you open; ship nothing here that you would not want everywhere.
  The presenter ships one sample routine in it, `DrawingInfo.lsp`, [below](#the-sample-routine), and a `README.txt`. The Python wheel has no `Lisps` folder and runs no
  startup.

Options › Files lists the folder read-only under Working Support File Search Path with the other default folders; Browse… opens it in Explorer.

#### The sample routine

`DrawingInfo.lsp` ships in the folder. Loading it defines the command `LSPINFO` and writes nothing. `LSPINFO` only reads: it
writes the drawing's name and folder (`DWGNAME`, `DWGPREFIX`), `INSUNITS` and `LUNITS`, the current layer and text style, the
objects of model space counted by type (a selection of the whole database filtered by group 410), the number of layers and of
blocks (`tblnext`), and the extents (`EXTMIN`, `EXTMAX`). A drawing of two circles and a line in model space, with the layer
Steel current and the block BOLT, gives

```
Command: LSPINFO
Drawing: Plan.dwg in C:\Projects\
Units: INSUNITS 4, LUNITS 2
Current layer: Steel, text style: Standard
Model space: 3 objects
  CIRCLE   2
  LINE     1
Layers: 2, blocks: 1
Extents: (-10.00,-10.00) to (120.00,80.00)
```

It uses standard AutoLISP only, and AutoCAD 2021 writes the same lines, apart from the name and folder, for the same drawing.
Delete the file to remove the command, or copy it as a start for a routine of your own.

### The Startup Suite

The Startup Suite is the list of AutoLISP files loaded into every drawing that opens, in the order of the list: the
At start box of a row of [Load/Unload Applications](#appload) puts a file at the end of it and takes it out again. Each change
is saved to the settings file at once and applies to the drawings opened afterwards, not to those open now. The suite holds
AutoLISP files only. The list is kept in the settings file, under `support`, next to the search folders, and the
file can still be edited there.

```json
"support": {
  "searchFolders": [ "D:\\Lisp" ],
  "lispStartupSuite": [ "D:\\Lisp\\layers.lsp", "D:\\Lisp\\dims.lsp" ]
}
```

Blank entries are left out and a file named twice is loaded once.

### Trusted folders and SECURELOAD

Loading a file runs its code with the user's rights, so, as AutoCAD 2021 does, a file of code is loaded only from a trusted
folder unless the user says otherwise. The gate stands in front of `load` and everything built on it: APPLOAD, the files of
[When a drawing opens](#when-a-drawing-opens) and the Startup Suite, `autoload`, `vl-load-all` and the copy it brings into
another drawing. It does not stand in front of `load_dialog`, SCRIPT, `open` or `findfile`, nor of code typed at the
command line: AutoCAD 2021 loads an untrusted `.dcl` and runs an untrusted `.scr` with no question, also at SECURELOAD 2.
The plugin manager stands behind it too: a .dll or a C# plugin outside the `Plugins` folder is loaded as these variables say ([Trusted folders](plugins.md#loading-and-unloading)). Three system variables set it, readable and settable with
`getvar`, `setvar` and SETVAR, and kept in the settings file (Options › System › Security Options, [the Security page](app.md#the-security-page)):

| Variable | Values | In the app | In a session of the library |
|---|---|---|---|
| SECURELOAD | 0 loads from anywhere; 1 loads from the trusted folders and asks about any other file; 2 loads from the trusted folders only | 1, AutoCAD's initial value | 0 |
| TRUSTEDPATHS | the trusted folders, parted by `;` (`.` for none) | empty | empty |
| LEGACYCODESEARCH | 0 leaves the current folder and the drawing's out of a search for a file of code; 1 puts them in | 0 | 0 |

A session made by the library, with no window to ask, starts at SECURELOAD 0, so a program that loads routines headless
loads them as it did before; the window gives every drawing one shared
[`CadLoadSecurity`](xref:OpenCAD2D.CadLoadSecurity) built from the settings, so a SETVAR of SECURELOAD in one
drawing holds in the others and after a restart. `(setvar "SECURELOAD" 3)` is
`; error: AutoCAD variable setting rejected: "SECURELOAD" 3`.

A file is decided in this order: SECURELOAD 0 loads it; a file in a trusted folder loads; SECURELOAD 2 refuses it; at 1 a
file answered Load Once in this run of the app, or Always Load with the same content, loads, and any other is asked about.
The folder of the app and all its folders below are always trusted, as AutoCAD's program folders are: the presenter's
linetypes, hatch patterns and Python package lie there. TRUSTEDPATHS is read as AutoCAD 2021 reads it, each form measured
there with a `setvar` and a `load`:

| TRUSTEDPATHS | Trusts |
|---|---|
| `D:\Lisp` | the files in `D:\Lisp`, not those of `D:\Lisp\Old` |
| `D:\Lisp\...` | `D:\Lisp` and every folder below it, at any depth |
| `D:\Lisp\` or `d:\LISP` | `D:\Lisp` (a closing backslash and the case change nothing) |
| `D:\Lisp\Old\..` | `D:\Lisp`, the path worked out |
| `D:\Lisp;D:\Tools` or `  D:\Lisp  ;;` | both; the spaces around an entry and the empty entries are passed over |
| `%USERPROFILE%\Lisp` | `C:\Users\you\Lisp`: the variable is expanded when it is set, and `getvar` gives it expanded |
| `"D:\Lisp"`, `D:\Li*` | nothing: quotes are not taken off, and there are no wildcards |
| `D:\Work` | the files in `D:\Work`, not those of `D:\Work\Lisp` |

Only a backslash before `...` takes the folders below; `D:/Lisp/...` trusts `D:\Lisp` alone, as in AutoCAD. An entry that
is not a full drive (`D:\...`) or network share (`\\server\share`) path — including drive-relative paths (`\...`, `\Lisp`,
`D:Lisp`), incomplete shares (`\\`, `\\server\`, `\\...`) and wildcards (`*`, `?`) — is passed over
(plain relative entries such as `Lisp` too; AutoCAD 2021 was measured with the drive-relative forms, not with `\\`, `\\server\` or `?`). Paths written with `\\?\`, 8.3 short names or forward
slashes are matched against their canonical folder.

A refused file named with a folder is the error `File load canceled:` and the name as it was given, slashes and all, at
SECURELOAD 1 and 2 alike; the second argument of `load` is not given back for it, as in AutoCAD, so `vl-catch-all-apply`
catches it as any error:

```text
Command: (load "C:/Users/you/Downloads/tools.lsp")
; error: File load canceled: C:/Users/you/Downloads/tools.lsp
Command: (load "C:/Users/you/Downloads/tools.lsp" "none")
; error: File load canceled: C:/Users/you/Downloads/tools.lsp
```

A file refused in a search for a bare name is passed over and the search goes on; where nothing else is found the load is
`; error: LOAD failed: "tools"`, and there the second argument is given back. A `.fas` or `.vlx` outside the trusted
folders is cancelled as any file; one inside them is still refused as compiled AutoLISP. APPLOAD writes the line
of a refusal to the command line, and a startup file that is refused writes it and lets the next one run.

At SECURELOAD 1 the window asks with AutoCAD's own warning, **Security - Unsigned Executable File**: `The publisher of this
executable file could not be verified and the file is not located in a trusted folder. What do you want to do?`, the
file's name, `Unknown Publisher`, its folder, `None` for the issuer and its date, and three buttons. **Do Not Load**, the
default (Enter, Esc and the window's cross give it too), refuses the file as above. **Load Once** loads it, and the same
file is not asked about again until the app restarts, in any drawing. **Always Load** loads it and remembers the file with
its content, kept in the settings file across runs: AutoCAD 2021 asked again once one line was added to such a file, and
so does the presenter, which keeps a SHA-256 of its bytes. Always Load does not add the folder to TRUSTEDPATHS, and the
next file of that folder is asked about. At SECURELOAD 2 an Always Load answer does not count. A session with no window
refuses, as AutoCAD's console does.

`findfile` and `load_dialog` follow LEGACYCODESEARCH for the names of code. At 0, a name that is not a full path, bare or with
a relative folder, with the extension `.lsp`, `.fas`, `.vlx`, `.mnl`, `.scr`, `.dcl`, `.dll`, `.arx`, `.dvb`, `.cuix` or
`.py` is looked for in the support folders only, not in the current folder nor beside the drawing: with ten files
`ghl6f.<ext>` beside a drawing, AutoCAD 2021's `findfile` found the `.txt`, `.js`, `.lin` and `.pat` and none of those ten,
and `(findfile "mysub/mine.lsp")` of a file under the current folder was `nil` at 0 and found at 1, as `mine.txt` was at
both. As a stricter check than AutoCAD 2021, trailing dots, trailing spaces and NTFS alternate data stream names on the file
name (`payload.lsp.`, `payload.lsp `, `payload.lsp:stream`) are stripped before checking the extension, so they are also kept
out at 0 (AutoCAD 2021 returned `payload.lsp` for `payload.lsp.` and `payload.lsp `, and `nil` for `payload.lsp::$DATA`). At 1
the current folder, the folder of the drawing and then the support folders are searched for every name, by
`load` too, and a file under the current folder wins over the same relative name in a support folder. `load_dialog` of a bare
name leaves the two folders out at 0 for any name, since it adds `.dcl` to one with no extension.

**A function is given by its name or as a list.** As AutoCAD 2021, `apply`, `mapcar`, `vl-catch-all-apply`, `vl-sort`,
`vl-sort-i`, `vl-some`, `vl-every`, `vl-member-if`, `vl-remove-if` and `vl-remove-if-not` take no function value:
`(mapcar car pairs)`, `(apply + '(1 2))` and `(mapcar (lambda (x) x) items)` are `bad function: #<SUBR ...>`. Write
`(mapcar 'car pairs)`, `(apply '+ '(1 2))` and `(mapcar (function (lambda (x) x)) items)`, or quote the lambda. A variable
that holds a function is given by its name too: `(setq f car)` then `(apply 'f '((1 2)))`, or `(f '(1 2))`.

**A number at a point prompt.** `(command "LINE" "1,1" 3 "")` draws 3 long from (1, 1) towards the cursor, as AutoCAD's
direct distance entry, at the first point from the last point; where there is no cursor, as in a session with no window,
it is refused with `Point or option keyword required.`, as AutoCAD's console does before anything is zoomed.

## Commands: command and vl-cmdf

`(command "LINE" '(0 0) '(10 0) "")` runs LINE and gives it one argument for each prompt, in turn, as if the user had typed
it. With CMDECHO at its default of 1 the command line shows what AutoCAD 2021's shows: the name, each prompt as it is
answered, and then the value, `nil`:

```text
Command: (command "LINE" '(0 0) '(10 0) "")
LINE
Specify first point:
Specify next point or [Undo]:
Specify next point or [Undo]:
Command: nil
```

`vl-cmdf` does the same and gives `T`. `command` gives each argument to the command before it evaluates the next, so
`(command "_.LINE" "1,1" "2,2" (car 1))` fails with LINE waiting and its first segment drawn; `vl-cmdf`, `command-s` and
`(apply 'command ...)` evaluate them all first.

A get function among the arguments asks after the command's prompt, on its line, as AutoCAD 2021 writes it, and what
`princ` writes there follows it too:

```text
Command: (command "_.LINE" (getpoint "PA: ") "5,5" "")
_.LINE
Specify first point: PA: 30,1
Specify next point or [Undo]: 5,5
Specify next point or [Undo]:
Command: nil
```

The lines of a SCRIPT that `command` runs answer the questions the routine asks after it (`getpoint` and the other get
functions, `entsel`, `ssget`, `read-line`, a `PAUSE`); a line the prompt refuses stops the script and the user answers.
A second SCRIPT the routine runs takes the place of the first: its lines answer what is asked next.
The lines left are read once the routine is done, and until then CMDACTIVE has 4 in it.

As AutoCAD 2021, `command` is taken by its name alone: `apply` and `mapcar` take `'command`, and a lambda or a function
of your own may call it, but `vl-catch-all-apply`, `vl-some`, `vl-every`, `vl-member-if`, `vl-remove-if`,
`vl-remove-if-not`, `vl-sort` and `vl-sort-i` answer `; error: bad order function: COMMAND`, `(setq f command) (f)` is
`cannot apply special form: COMMAND`, also for a name `command` was given to (`(setq vl-cmdf command)`), while
`(setq command vl-cmdf)` runs. Each argument goes to whatever prompt is current:

| Argument | What it does |
|---|---|
| a string, no command running | starts the command of that name: a command, an alias, with the `_` and `.` prefixes (`"_.LINE"`), or a system variable typed alone (`"DIMSCALE"` asks `Enter new value for DIMSCALE <1.0000>:`). A command that has a command-line twin runs the twin, as AutoCAD runs it for a routine: `"layer"` asks -LAYER's prompts, and `"hatch"`, `"style"`, `"purge"` and `"insert"` those of -HATCH, -STYLE, -PURGE and -INSERT. The name is written as it was given |
| a string, at a prompt | typed text: a keyword, `"@5<0"`, `"end"`, `"0,90"`, `"All"`. It is never AutoLISP: `"(list 0 100)"` at LINE's first prompt is `Invalid point.` |
| `""` | Enter. Inside a routine, Enter at the Command prompt repeats the last command, and never a `c:` command: AutoCAD's own rule |
| an integer or a real | its text, so `5` and `2.5` are typed as they read; a real goes in at full precision, not to the six digits it prints with |
| a list of two or three numbers | a point, in the current UCS |
| an entity name | picks that entity at "Select objects:", or at a prompt that asks for one object |
| a list `(ename pt)` | picks `ename` with `pt` (a 2D or 3D point in the current UCS, as `entsel` returns) as the pick point at `"Select objects:"` or a single-object prompt (`OFFSET`, `TRIM`, `EXTEND`, `FILLET`, `CHAMFER`), and is refused at a point prompt (`Invalid point.`) |
| a selection set | gives its objects, still alive, at "Select objects:" (`1 found` for a set of two when one of them has been erased), and its first object at a prompt for one |
| `nil` | cancels the command running, and writes no `*Cancel*` line; with no command running it does nothing |
| `PAUSE` | the symbol, whose value is `"\\"`: waits for the user to answer the prompt the command is at, then goes on with the next argument when the command asks its next prompt or ends |
| anything else | in `command`, `; error: bad argument value: AutoCAD command: LINE`; in `vl-cmdf`, validated up front before starting any command: a bad list prints `Application ERROR: Invalid entity/point list.` and returns `nil`, `T` prints `Application ERROR: Invalid type sent as command input` and returns `nil`, and another symbol or function raises `invalid data type or data overflow: <value>` |

A name that is no command writes `<name> Unknown command "NAME".  Press F1 for help.` and `command` goes on with the next
argument, with no error. A `c:` command is not found by `command`: typing `GHP` runs a routine, but `(command "GHP")` is an
unknown command, as in AutoCAD. Where AutoCAD writes `Select objects:   1 found` on one line, the presenter writes the
prompt and `1 found` on two.

**Refusals.** A prompt that refuses an argument writes its refusal, `Invalid point.` or `Point or option keyword required.`.
`command` then fails with `Function cancelled` and leaves the command at its prompt; `vl-cmdf` writes the same refusal,
passes nothing more and gives `T`. `(command)` and `(vl-cmdf)` with no argument cancel the command running silently (returning
`nil` and `T`), or write `*Cancel*` when no command is active.

```text
Command: (command "LINE" "(list 0 100)" "10,100" "")
LINE
Specify first point: (list 0 100)
Invalid point.
; error: Function cancelled
```

**A command left running.** A command still asking after the last argument stays running, and the next `command` goes on
feeding it. When the routine ends with the command still running, it waits for the user at its prompt, and the text the
routine writes after it comes after that prompt: `(defun c:ghk () (command "LINE" '(0 0)) (princ "left"))` typed as `GHK`
ends at `Specify next point or [Undo]: left"left"`, and `4,4` typed then is LINE's next point. A routine that writes
nothing after the prompt, `(defun c:ee () (command "ucs" "e") (princ))`, writes the prompt as a line of its own where it
returns, as AutoCAD does (`Select object to align UCS:`), and Esc then ends the prompt shown again:
`Select object to align UCS: *Cancel*`. A command that would go on
asking for more of the same, TEXT's next line or COPY's next second point, takes one go and ends, so that it does not take
the routine's next command for an answer: `(command "TEXT" '(0 0) 2.5 0 "Hello")` ends with `Enter text: Hello` and then
`Command: nil`.

**Points at "Select objects:".** A point of `command` that lies on no object is not yet the first corner of a window, as in
AutoCAD 2021. It waits: the next argument of `command`, in the same call or a later one, makes it `0 found`, so
`(command "_.ERASE" "-3,-3" "12,8" "")` says `0 found` twice and erases nothing, and so do `(command "_.ERASE" "-3,-3")`
followed by `(command "12,8" "")`, a `PAUSE` and `(command)`. Where the routine ends, or fails, with the point still
waiting, the window starts: `Specify opposite corner:` is the user's to answer, or a later `command`'s. `getpoint`,
`getstring`, `ssget` and `entsel` in between start no window. Write `"_W"` or `"_C"` before the corners, or `"_AU"`, which
starts the window of the one point after it: `(command "_.SELECT" "_AU" "-3,-3" "12,8" "")` takes what the window holds, and
a point that picks uses `AUto` up.

**EXPLODE from a routine** asks `Select object:` and takes one answer, as AutoCAD 2021: an entity name, the list `entsel`
gives, a point, `L`, `ALL` or `Group`; of a selection set it explodes the last member only, and an object that cannot be
exploded is asked about again. `(command "_.EXPLODE" e)` is then finished, with no `""` after it. Typed, EXPLODE gathers
objects until Enter. Set QAFLAGS to 1 for a routine to gather them too: `(setvar "QAFLAGS" 1)`, then
`(command "_.EXPLODE" ss "")` explodes the whole set. The app keeps QAFLAGS for the next run, as AutoCAD keeps it.

**PAUSE.** `(defun c:ghp () (command "LINE" '(0 40) pause pause "") (princ))` typed as `GHP` stops at `Specify next point or
[Undo]:` for the user, who types `3,45`; LINE asks again, the user types `5,45`, and the routine goes on with `""`. Esc at a
PAUSE cancels the command and gives the routine `Function cancelled`, which a routine that defines `*error*` sees like any
other error: with `(defun *error* (m) (princ (strcat "E:" m)) (princ))`, Esc at the PAUSE of `(command "LINE" '(0 0) pause
"")` writes `Command: E:Function cancelled`. Text that starts with `(` or `!`, typed at a PAUSE, is plain input for the
prompt: AutoLISP is not read while a routine waits.

**CMDECHO.** At 0 the commands the routine runs write nothing, and a PAUSE writes only what the user typed: `5,5`, or
`*Cancel*`. The refusal lines and the `Unknown command` line are still written, so that a routine that fails says why. The
get functions write their prompts whatever CMDECHO is.

**Undo.** Each command `command` runs is an undo step of its own, as when it is typed: a routine that runs LINE and then
CIRCLE is undone by U one command at a time, and U writes the routine's words for them as AutoCAD 2021 does: the first
command of a `c:` routine is `GH9A GROUP` (the routine's name in capitals, however it was typed), each later one
`(Lisp Expression) GROUP`, and REDO writes them the other way round, `GROUP GH9A`; a command typed at the prompt is still
named by itself, `LINE`. `(command "_.U")` writes its names on the line of its echo, `Command: _.U GH9A GROUP`. What a routine changes outside any command, with `entmake`, `entmod`, `entdel`, `setvar` of a drawing variable or an
object function, goes with the step before it, as AutoCAD 2021 takes it: before the routine's first command that is the
command before the routine, so a routine of two `entmake` run after a LINE is taken back with the line by one U; after a
command of the routine it goes with that command. The exception is a command of `command` that changed nothing, as DIST,
ID, REGEN or one cancelled: what follows it is a step of its own, which U writes by the word of that command, and the
command's step is then `GROUP` alone. Forms typed at the Command prompt join in the same way, as
[described below](#undo-of-typed-forms). `UNDO BEgin` and `End`
run by `command` group what lies between them as when typed, and a change made after `BEgin` is not one step with what was
made before it. Where the routine leaves the group open, U stops at its start and says that `UNDO END` must be entered
([UNDO](editing.md)); a routine that fails should end its group in `*error*`. `UNDO Back` takes back what was made after `UNDO Mark` and nothing from before it, inside one evaluation as
well: after `entmake` of a line, `(command "_.UNDO" "_M")`, `entmake` of a second and `(command "_.UNDO" "_B")` the first
line is there. Where forms of AutoLISP change the drawing right after a mark, one U takes that change and the mark
together and writes `Mark encountered`, and REDO then puts the mark alone back (MREDO All both), as AutoCAD 2021 does; a
command run after a mark is taken back by itself, and the next U meets the mark. Where `UNDO BEgin` stands between the mark
and the change, U takes the change alone and leaves the mark, and a mark set inside a group is gone with `UNDO End`, as in
AutoCAD 2021. Esc at a routine's wait ends the routine's step; what `*error*`
then changes is a step of its own, and U undoes it first.


**The commands themselves.** A routine runs the presenter's commands, so it gets what they do. Its routines asked for some
of AutoCAD's command-line forms the presenter did not have, and they were added as AutoCAD 2021's console asks them:
-LAYER's Make, Color, Ltype, LWeight and Rename (`layer "m" "T1" "c" "3" "" ""` makes the layer, colours it green and makes
it current), UCS's hidden `E`, which aligns the UCS to an object, -PURGE's prompts and its line for each kind of object,
REVCLOUD's Arc length with its minimum and maximum, and DIMLINEAR's `Non-associative dimension created.` A drawing whose
DXF header leaves out the dimension variables, DIMSTYLE or CELTYPE, as AutoCAD's own blank drawing does, is read with the
values AutoCAD reads for it (DIMASZ 0.18, DIMSTYLE Standard, CELTYPE Continuous; CELTYPE ByLayer for a file with no HEADER
section at all), so that a routine sees the same settings in both programs. UNDO shows `Combine = No, Layer = No` in both, as AutoCAD 2021 reads them on the machine measured (UNDOCTL 5, and 13 inside
a group), where a profile without the settings starts with Yes and Yes.

### command-s

`command-s` takes the same arguments (including `(ename pt)` pick lists and `PAUSE`) and gives `nil`, but it feeds one command
and never lets the routine go on half way. The first argument names the command (validated up front even when another command is
already open: if a `(command)` is waiting at a prompt, `command-s` starts its own command cleanly rather than feeding the name
into the open prompt, resuming a same-evaluation `(command)` afterwards); each of the others answers its prompts in turn, with
`PAUSE` stopping at that prompt for the user before feeding the following arguments (and Esc ending with `nil`, not `Function
cancelled`). A prompt that refuses one writes its words and takes the next argument at the same prompt, where `command` would
give `Function cancelled`: `(command-s "_.CIRCLE" "0,0" "abc" "7")` writes `Requires numeric radius, point on circumference,
or "D".` and makes a circle of radius 7. When the command has ended, the arguments left (including any trailing `PAUSE`) are
dropped (`(command-s "_.POINT" "0,0" "_.POINT" "1,1")` makes one point); when the arguments run out first, the routine waits
until the command ends, whatever the user types going to it, and Esc gives `nil`, not `Function cancelled`. `(command-s)` with
no arguments is a no-op returning `nil`. A transparent command in the arguments (`"'_.ZOOM"`) runs inside the command. With
CMDECHO on, the value follows the last line the command wrote (`Specify radius of circle or [Diameter]: 5 nil`) where `command`
starts a Command prompt for it. Run while a `(command)` of the same routine waits, the command runs inside it, the same
command too (LINE inside LINE); one its arguments leave unfinished waits for the user as at the top, and the waiting one
goes on once it ends, by its last answer or by Esc.

A first argument that names no command, an empty one or a number is `; error: Unknown (command-s) failure.`, and `nil` and a
list that is neither a point nor an `(ename pt)` pair are written first as `Application ERROR: Invalid type sent as command
input` and `Application ERROR: Invalid entity/point list.`, before anything has run; a symbol or a function is `Invalid data
type for (command-s).`.

`command` and `vl-cmdf` are refused in `*error*` unless the routine said before the error that its handler uses them:

```text
Command: (defun *error* (m) (command "_.POINT" "0,0"))
Command: (c:myroutine)
Cannot invoke (command) from *error* without prior call to (*push-error-using-command*).
Converting (command) calls to (command-s) is recommended.
```

`(*push-error-using-command*)` in the routine, before the error, allows them; `(*push-error-using-stack*)` says the handler
uses `command-s`, which is always allowed; `(*pop-error-mode*)` takes the last back (it is `(*pop-error-mode*) underflow.` with
none pushed). The innermost mode counts, and the modes last to the end of the evaluation that pushed them, so one typed on a
line does not reach the next. A push inside the handler is too late. With no `*error*` at all and the command mode pushed, the
message is lost: AutoCAD writes `"INTERNAL error in FAIL\nmessage lost, reset to top"` and so does the presenter.

### NOMUTT

With NOMUTT at 1 and CMDECHO on, `command` writes no prompts: one line holds the name of the command and each argument as it
was typed, each followed by a space, and the value of the routine's form goes on the same line:

```text
Command: (command "_.CIRCLE" "0,0" "5")
_.CIRCLE 0,0 5 nil
```

A point, an empty string and `nil` are not written, an entity name or a selection set is two spaces, and text the routine had
written on the line stays in front (`a_.REGEN b_.REGEN c"c"` for `princ`es round two `command`s). An argument the prompt refuses
ends the line, and its words come under it; an unknown name is `NOSUCH Unknown command "NOSUCH".  Press F1 for help.` and `nil` on
the next line. With CMDECHO 0 nothing is written but the words of a refusal, as before. Left out: the prompts a muted call
leaves running are still shown to what the user types after it, and a `PAUSE` writes the line so far before the prompt.

## Asking the user

The get functions ask the user and give back what was answered. The prompt is shown as the routine gave it: the text up to
its last `\n` is written as lines and the rest is the prompt, so `"\nNext: "` asks `Next: `. The echo is the prompt followed
directly by what was typed:

```text
Command: (getpoint '(1 1) "\nNext: ")
Next: @2,0
(3.0 1.0 0.0)
```

| Function | Gives | Refusal, and the prompt again |
|---|---|---|
| `(getpoint [pt] [msg])` | a list of three reals in the UCS: `3,4` uses the current `ELEVATION` (or `PELEVATION` in paper space, `(3.0 4.0 0.0)` at elevation `0`), `3,4,5`, cylindrical (`10<0,7`, `@10<0,5`) and spherical (`10<0<30`, `@10<0<30`) points keep their Z, relative input (`@5,0`, `@`, `@10<0`) inherits `pt`'s Z or `LASTPOINT`'s Z when no base point is given, a single number enters direct distance from `pt` or `LASTPOINT` along the 3D ray toward the cursor on the current `ELEVATION` plane (staying planar at the origin's Z under `ORTHOMODE = 1` with a base point or when no cursor is set; winning over ambiguous numeric `initget` prefixes such as `(initget "10 12")` with `1`, unless `initget` bit `128` is set), WCS `*10,20,30` / `*1,2` subtracts the UCS origin's Z, and `LIMCHECK = 1` refuses out-of-limits points with `**Outside limits` unless `initget` bit `8` is set | `Invalid point.` (`Point or option keyword required.` with `initget` keywords) |
| `(getcorner pt [msg])` | the same, the opposite corner of a rectangle from `pt` (draws a rectangle box regardless of prompt text; enforces `LIMCHECK = 1` unless `initget` bit `8` is set; `(getcorner "msg")` raises `base point is required`) | `Invalid point.` (`Point or option keyword required.` with `initget` keywords) |
| `(getdist [pt] [msg])` | a real: a number (which wins over a matching or ambiguous `initget` keyword), or 3D Euclidean distance between two points (`0,0,0` then ` Specify second point: 3,4,12` gives `13.0`; with `(initget 64)`, 3D coordinates are refused and distance is projected to 2D; with `(initget 2)` or `(initget 6)`, coinciding points or `0` at ` Specify second point:` write `Value must be nonzero.` / `Value must be positive and nonzero.` and re-ask ` Specify second point:` clearing the first point, so `1,0`, `1,0`, `4,0`, `4,4` gives `4.0`, while `(initget 4)` alone accepts `0.0` and bit `128` returns arbitrary text at both the first and restarted second-point prompts); with a base point one point is enough (`6,8` from `(0 0)` gives `10.0`, `3,4` from `(0 0 10)` gives `11.1803` without bit `64` and `5.0` with bit `64`) | `Requires numeric distance or two points.` (`... or second point.` with base point; `, or option keyword.` with keywords) |
| `(getangle [pt] [msg])` | radians in `[0, 2π)` measured counter-clockwise from `ANGBASE`: typed angles (which win over matching or ambiguous `initget` keywords) follow `ANGBASE`/`ANGDIR` (e.g. `30` with `ANGDIR = 1` gives `5.75959`; `<<30` and `<<<30` bypass `ANGBASE`/`ANGDIR` and give `0.523599`), while picked points measure counter-clockwise from `ANGBASE` regardless of `ANGDIR` (`(1,0)` with `ANGBASE = pi/2` gives `4.71239`); with `(initget 2)` or `(initget 6)`, two points whose angle measures `0` re-ask ` Specify second point:` clearing the first point; bit `128` returns arbitrary text at both second-point prompts; negative angles such as `-45` normalize into `[0, 2π)` as `5.49779` | `Requires valid numeric angle or two points.` (`... or second point.` with base point; `, or option keyword.` with keywords) |
| `(getorient [pt] [msg])` | radians in `[0, 2π)` measured counter-clockwise from east: typed angles (which win over matching or ambiguous `initget` keywords) still honour `ANGBASE`/`ANGDIR` (`0` and `30` with `ANGBASE = pi/2, ANGDIR = 1` give `1.5708` and `1.0472`, `<<30` gives `0.523599`), while picked points measure counter-clockwise from east (same `(initget)` second-point behaviour as `getangle`) | as `getangle` |
| `(getint [msg])` | an integer from -32768 to 32767 (also takes `initget` keywords and transparent commands; a valid number typed wins over a numeric keyword or its abbreviation, so `(initget "10,1 20,2")` with `1` gives `1` and `(initget "2d 3d")` with `2` gives `2`; with `(initget 128)`, out-of-range integers return as text) | `Requires an integer value.` and `Requires an integer between -32768 and 32767.` (appending `or option keyword.` / `, or option keyword.` when `initget` keywords are set, including integers past 32 bits) |
| `(getreal [msg])` | a real: decimal, scientific with exponent in `[-99, 99]` (`1e-99`..`1e99`; `1e-100` and `1e100` are refused), or integer/mixed fraction (`1/2`, `-1/2`, `1-1/2`, never feet/inches even in `LUNITS` 3 or 4); also takes `initget` keywords and transparent commands, with valid numbers winning over matching keywords, and `(initget 2)`/`(initget 6)` accepting tiny nonzero values such as `1e-13` and `1e-99` | `Requires numeric value.` (`Requires numeric value or option keyword.` with keywords) |
| `(getstring [cr] [msg])` | the text (`"   "` when spaces are typed with `cr` non-nil); `""` for Enter; arguments may be passed as `(getstring msg cr)` too and non-string prompt values are ignored | none |
| `(getkword [msg])` | the keyword, as written in `initget` | `Invalid option keyword.` |

Enter gives `nil` (`""` for `getstring`, and `""` for all `get*` functions under `(initget 129)` where bits 1 and 128 combine). An argument of the wrong kind is the error AutoCAD gives: `(getpoint 5)` is
`bad argument type: point: 5`, `(getcorner "msg")` is `base point is required`, and `(getint 5)` is `bad argument type: stringp 5`. The base point and the message may be given either way round:
`(getpoint "Pick: " '(1 1))` is the same as `(getpoint '(1 1) "Pick: ")`. A get function leaves LASTPOINT as it was, the base
point and the answer alike; `@` measures from the base point during the prompt.

`getstring` without `cr` non-nil ends at a space, as at Enter, and the rest of the typed line is the next input:
`hello world` answers `Str: ` with `"hello"` and then runs `world` as a command, which is `Unknown command "WORLD"`; a
double-quoted token followed by more text (`"ab cd" ef`) keeps the spaces inside the quotes, returning `"ab cd"` and
running `ef` next. With `cr` not nil the line is taken whole, `"hello world"` (and spaces-only input such as `"   "` is
preserved rather than treated as Enter, and `(` / `!` input under `TEXTEVAL = 0` is returned without writing `Can't reenter LISP.`).
`getstring` accepts either argument order (`(getstring "PromptA: " T)` or `(getstring "PromptA: " nil)`) and ignores non-string prompt arguments (`(getstring 1 2)`). The window's Space follows that
([`CadPrompt.TakesSpaces`](xref:OpenCAD2D.CadPrompt.TakesSpaces)).

**initget** sets what the next get function, `entsel`, `nentsel` or interactive `ssget` takes, and is cleared by it, across
lines too. `(initget [bits] [string])`, the two in either order, gives `nil`. Calling `(initget bits)` with bits only updates the flags while preserving keywords set by an earlier `initget` (`(initget 1 "Yes No")` then `(initget 2)` keeps `"Yes No"` under bit 2), while `(initget)` with no arguments clears both bits and keywords. The bits:

| Bit | Meaning |
|---|---|
| 1 | Enter is refused, with the refusal of the function (`Invalid point.` without keywords, `Point or option keyword required.` with keywords; with bit 128 combined as `129`, Enter returns `""`) |
| 2 | zero is refused: `Value must be nonzero.` |
| 4 | a negative is refused: `Value must be positive.`; 2 and 4 together `Value must be positive and nonzero.` |
| 8 | skip `LIMCHECK` on `getpoint` and `getcorner` |
| 32 | draws a dashed rubber-band line or box for `getpoint`, `getcorner`, `getdist`, `getangle` and `getorient` |
| 64 | `getdist` in two dimensions (refuses 3D coordinates and projects distance to 2D) |
| 128 | any text is returned as a string, as `"hello"` (and numeric text such as `"10"` at `getpoint`/`getcorner` returns `"10"` rather than direct distance) |
| 16, 256, 512, 1024 | accepted and ignored |

The string is the keywords, separated by spaces, with the first contiguous uppercase/digit run marking the shortest form: `"Yes No"` takes `y`, `ye` and `yes`
for `Yes`; `"aBCdE"` takes `b`, `bc`, `bcd`, `abc`, `abcd` and `abcde` (not `a`, `ab` or `bce`); an unambiguous prefix shorter than the uppercase run (`"PLine"` with `p`, `"ALLUPPER"` with `a`, `"LTYPE,LT"` with `l`) matches, while an ambiguous prefix (`"LIne LAyer"` with `l`) writes `Ambiguous response, please clarify...` and asks `LIne or LAyer? ` (re-prompting on Enter and returning to the original prompt on invalid text). A keyword is typed in any case, and the function gives it as written in the
string. The first `_` anywhere in the string (`"Oui Non _ Yes No"`, `"Oui Non _Yes No"`, or mid-word `"A-B C_D"`) separates localized keywords from
their global counterparts so typing local `"Oui"` or explicit global `"_Yes"` returns `"Yes"` (while plain `"Yes"` is rejected
when it is not a local keyword, unmatched local positions return `""`, and swapped names like `"No Yes _ Yes No"` map plain `"Yes"` to `"No"` and `"_Yes"` to `"Yes"`).
`getstring` consumes any pending `initget` without translating its text, while interactive `nentselp` and `ssget` honour and clear
it just as `getkword` and `entsel` do.
A comma inside a word gives its abbreviation from the leading uppercase/digit characters matching the keyword start: `"LTYPE,LT"` names `LTYPE` from `l`/`lt` on, while an entry whose abbreviation shares no leading uppercase/digit prefix (`"Alpha,Z"`, `"ltype,lt"`) is disabled. A space followed by a comma (`"Red Blue , Hidden"` or `"Red Blue ,Hidden"`) begins a display-only tail that is not matched as keywords.

```text
Command: (initget "Yes No")
nil
Command: (getkword "Choose [Yes/No]: ")
Choose [Yes/No]: y
"Yes"
```

`(initget 1.5)` is `bad argument type: fixnump: 1.5`, and `(initget 1 nil)` / `(initget 1 2)` are `bad argument type: stringp: nil` / `bad argument type: stringp: 2`. `(exit ...)` and `(quit ...)` ignore any extra arguments and abort with `quit / exit abort`.

**Esc** while a routine runs, with no question open, as in an endless `(while T 1)`, stops it as AutoCAD 2021 does: the
error is `Function cancelled`, `*error*` is called with it (or `; error: Function cancelled` is written where the routine
has none), and the drawing stays open and usable. The window's thread is busy evaluating and cannot take the key as a
message, so while it waits for the routine it looks at the keyboard at least every 25 ms, also where the routine keeps
asking the window for work (`entlast`, `entget`, `getvar`, `entmod` in a loop). Esc counts while a window of the app is in
front, or the "(Not Responding)" window Windows shows over it after 5 seconds; an Esc typed in another program does not.
The request is seen at the next turn of a `while`, `repeat` or `foreach` or the next call of a function the routine
defined, not inside one long built-in, and a request that comes as the routine asks the user a question is dropped. A
routine that catches the error (`vl-catch-all-apply`) and loops again goes on until the next Esc. The key press that
stopped the routine is still in the window's queue when the evaluation ends: the window drops it, so that it does not
cancel the next question or clear the selection as well. Esc held down from the question that ended just before is not a
new press. Deep recursion keeps its own limit (`internal stack limit reached`).

**Esc** at a get function is `Function cancelled` in the routine, with the locals as they were, so `*error*` sees them. A
routine that catches it and asks again gets a new question: Esc cancels one question at a time. **A form typed at the
prompt** is not read as AutoLISP while a routine waits: `(list 1 2)` typed at `(getstring "S: ")` (or at `(getstring T "S: ")` when `TEXTEVAL` is `1`) is the answer `"(list 1 2)"`
after `Can't reenter LISP.`, whereas `(getstring T "S: ")` under `TEXTEVAL = 0` returns `"(list 1 2)"` and `"!var"` without that message; at a `getpoint` it is `Can't reenter LISP.` and `Invalid point.`. Host calls that would run
AutoLISP while a routine waits, APPLOAD or a startup file, are refused with the same line.

### entsel and nentsel

`(entsel [msg])` asks `Select object: ` and gives `(ename pt)` for the object nearest the pick, within the pick box, with the
point in the UCS: `0,0` on the end of a LINE gives `(<Entity name: ...> (0.0 0.0 0.0))`. `L` takes the last object. A pick
that finds nothing gives `nil` at once and does not ask again; Enter gives `nil`; a keyword of `initget` gives its string;
other text is `*Invalid selection*` and `Expects a point or Last`, and the prompt again. `nentsel` does the same for an object
of a space, and for one inside a block reference gives `(ename pt matrix (insert-ename))`, with the insert's name last. The matrix is
the 4 by 3 form of AutoCAD's documentation, as AutoCAD 2021 gave it in its window: the three transformed axes of the block as rows,
then the origin as the fourth row. A line in a block reference at (100, 0), picked at (125, 5), is `(<Entity name: ...>
(125.0 5.0 0.0) ((1.0 0.0 0.0) (0.0 1.0 0.0) (0.0 0.0 1.0) (100.0 0.0 0.0)) (<Entity name: ...>))`; in a reference scaled 2
and turned 90 degrees, inside a block put at (300, 50), it is `((0.0 2.0 0.0) (-2.0 0.0 0.0) (0.0 0.0 2.0) (300.0 50.0 0.0))`,
and the owners come innermost first for nested references. `nentselp` gives the 4 by 4 form, row by row with the translation in
the fourth column, whose 3 by 3 part is the transpose of `nentsel`'s: `((0.0 -2.0 0.0 300.0) (2.0 0.0 0.0 50.0) (0.0 0.0 2.0 0.0)
(0.0 0.0 0.0 1.0))` for the same pick. A pick on the
text of a visible attribute gives the ATTRIB itself and the point only, `(<Entity name: ...> (103.0 2.5 0.0))`, with no matrix and
no list of references after them, as AutoCAD 2021 does; `entsel` still gives the block reference for the same pick, and an
invisible attribute cannot be picked. `(entmod ...)` of that name changes the attribute.

## Selection sets

`(ssget)` asks `Select objects:` with every way of selecting the presenter has, point, `W`, `C`, `ALL`, `L`, `P`, `F`,
`WP`, `CP`, Remove and Undo, until Enter, and gives `nil` when nothing was selected, so `(while (setq s (ssget)) ...)`
ends. The first argument gives it a mode:

| Mode | The set |
|---|---|
| `"X"` or `"_X"` | the whole drawing, every space, the newest object first |
| `"A"` or `"_A"` | all objects of every space whose layer is not frozen (nor, in model space through a viewport, frozen in that viewport), the viewport of each sheet (69 = 1) among them, the newest object first. A command given such a set at `Select objects:` leaves the objects of other spaces (`1 was not in current space.`) and the sheet's viewport (`1 was the paper space viewport.`) |
| `"W"`, `"C"` | the window or crossing of two points (limited to the current view when one is open): `(ssget "W" '(-1 -1) '(11 1))` |
| `"WP"`, `"CP"`, `"F"` | a window polygon (limited to the current view when one is open), a crossing polygon or a fence through a list of points (crossing polygons and fences are not held to the current view, matching AutoCAD 2021) |
| `"L"`, `"P"` | the last selectable object (skipping off/frozen/viewport-frozen layers and paper viewport 1, keeping hidden objects), the previous selection |
| `"I"` | the objects selected before the command (PICKFIRST), which stay selected |
| `":S"` | one pick or one window ends the selection |
| `"+."`, as `"+.:E:S"` | points only: asks like the same modes after a colon, but a pick on nothing starts no window, and the options of a window are refused |
| `":L"` | leaves out the objects on a locked layer, and says how many |
| a point alone | picks at it: `(ssget '(0 0))` |

With objects selected before the routine (grips on, no command running) and PICKFIRST not 0, `(ssget)` with no mode, with `":S"`,
`":L"` or a filter does not ask: it takes the selected objects that pass the filter, as AutoCAD 2021 does. It writes `1 found`
(no line for `":S"`; with `":L"` also `1 was on a locked layer.` for each object it leaves out), the set becomes the Previous
selection, and the objects are no longer selected, so a second `(ssget)` asks. Where none passes the filter it writes `0 found`
and asks `Select objects:` as before, the selection gone either way. With PICKFIRST 0, or with nothing selected, it asks. A mode
of `"X"`, `"W"` and the rest never takes them. So a routine `(defun c:C1 () (ssget) (command "change" "p" "" "p" "la" "ColLayout"
""))` changes the layer of a line gripped before it is typed, with no question, and asks for objects when nothing is gripped.

The `Select objects:` of `(ssget)` takes the options ERASE's takes, but for `SUbobject` and `Object`: `SU` or `O` is
`*Invalid selection*`, listed without them, and `S` is taken and does nothing (it is not `SIngle`), as in AutoCAD 2021.

The `Select objects:` of a mode with `S` (`":S"`, `":S:E"`, `":E:S"`, `":S:L"`, with or without a filter) has fewer options
than that of `(ssget)`, as in AutoCAD 2021: `Window`, `Last`, `Crossing`, `BOX`, `ALL`, `Fence`, `WPolygon`, `CPolygon`,
`Group`, `Previous` and `AUto`. `SI`, `M`, `R`, `U`, `ADD`, `REMOVE` and any other text are `*Invalid selection*`, then
`Expects a point or Window/Last/Crossing/BOX/ALL/Fence/WPolygon/CPolygon/Group/Previous/AUto`, and the prompt is asked again.
An option is also taken by any start of its name that fits it alone (`B` for BOX, `AL` for ALL, `WPO` for WPolygon). `A`
fits two, so it asks `ALL or AUto?`: an option typed there is taken (`ALL`, but `L` too), `A` or Enter asks again (Enter
with `Invalid option keyword.`), and anything else, a typed point included, is `*Invalid selection*` and back to `Select objects:`.

With PICKSTYLE 1 or 3 an `ssget` with a point, a window, a crossing, a polygon, a fence or `"L"`, and one that asks, gives
the whole group of what it finds, and with 2 or 3 the boundary of an associative hatch with the hatch, as AutoCAD 2021
does. The filter is asked after: `(ssget '(5 0) '((62 . 1)))` at a white line gives the red line of its group. `ssnamex`
numbers the objects added so 9. `"X"`, `"A"`, `"P"` and `"I"` take what they name, and a `"+."` mode what is picked alone.

`"+."` is the mode of the common single-pick idiom `(ssget "_+.:E:S" '((0 . "LINE")))`. It asks `Select objects:` and takes a pick,
as the same letters after a colon do (`"+.:E:S"` asks as `":E:S"`, `"+.:S:L"` as `":S:L"`), with two differences that AutoCAD 2021's
console shows, besides taking no group. A point that lies on no object is not the first corner of a window: with `:S` the answer is `nil` at once (the
`Select objects: -3,-3` line, then nothing), and without it `0 found` is written and the prompt is asked again. `W`, `C`, `ALL`,
`L`, `P`, `F`, `WP` and `CP` are `*Invalid selection*` with `Expects a single object.` (`:S`) or `Expects a point or
Add/Remove/Undo/SIngle`; those four options (Add, Remove, Undo and SIngle) are the ones it keeps without `:S`, and with `:S` none is kept (`A`, `R`, `U` and `SI` are `Expects a single object.` too). `"+."` alone, with no letters,
is `; error: too few arguments`, as `":"` is. A colon or `"+."` mode takes at most the filter after it: `(ssget ":E:S" '(5 0) filter)`
and `(ssget ":S" filter 7)` are `; error: too many arguments`, and `(ssget ":S" '(5 0))` is `; error: bad point argument`. With `":S"`
a pick that the filter refuses, or a window that finds nothing, also ends the selection with `nil`: `(ssget ":S" '((0 . "CIRCLE")))`
with a pick of a line gives `nil` and writes nothing, and so does a point on nothing followed by an opposite corner round nothing.
An option typed ends such a selection the same way: `ALL`, `L`, `P` or `W` with its corners gives the set of what it took (or `nil`)
and writes no `found` line.
`(ssget ":E:S")` (or `":S:E"`) gives `nil` at once for a point on nothing, as AutoCAD's console does (the `Select objects: -3,-3`
line, then nothing, no `Specify opposite corner:`), where `(ssget ":S")` starts a window; a point on an object still ends it with
that object. `(ssget ":E")` (with or without `:L` or a filter) at a point on nothing says `0 found` and asks again, as AutoCAD's console does, where a window would start here: a second point on nothing says it again, Enter ends with `nil`, and every option typed (`W`, `C`, `ALL`, `L`, `A`, `SI`) still works, which `"+.:E"` refuses. The set of such a pick says `1` and the point for `ssnamex`. The prompt mode `":$"` is refused as
AutoCAD 2021's console refuses it (probe a7): `(ssget ":$" '("Pick lines:" "Remove lines:") filter)` is `; error: bad point argument`,
the pair of prompts being read as the filter, so a routine cannot give `ssget` its own prompts there either.

`":L"` and `":S"` combine as `":S:L"` and `":L:S"`. With `":L"` the objects on a locked layer are found, counted and left out of
the set, as AutoCAD 2021 does: in a drawing of three objects, one on a locked layer, `ALL` at `Select objects:` says `3 found`
and `1 was on a locked layer.` (`2 were on a locked layer.` for more) and the set holds the other two; a filter is applied first,
so `(ssget ":L" '((0 . "LINE")))` says `2 found` for the two lines of the three; a pick of the locked object says `1 found`
and `1 was on a locked layer.` and keeps nothing; and a pick after it says `1 found, 1 total`, the locked pick counting as
the first. `Previous` is left the same way. When nothing is left the answer is `nil`. With `":S"` no `found` line is written
and the pick or `ALL` ends the selection at once: only the locked message comes, and a pick of a locked object alone gives `nil`.
`(ssget "X:L")`, `(ssget ":SL")`, `(ssget "::S")`, `(ssget ":S:")` and invalid colon letters (`:B`, `:G`, `:I`, `:M`, `:R`, `:U`, `:V`, `:X`) are `; error: bad ssget mode string`; prompting colon letters are `:A`, `:D`, `:E`, `:L`, `:N`, `:P` and `:S`; any `:` or `+.` mode carrying `C` or `W` requires two points (`; error: bad point argument`, then `; error: bad ssget mode string`, except `+.:C`, `+.:C:S` and `+.:S:C` with two points which return `nil`, and `:C`, `:C:S` and `:S:C` with two points which still raise `; error: bad point argument` here where AutoCAD selects); otherwise one carrying `F` (without `X`, `L`, `P` or `I`) checks its point list like plain `"F"`, `"WP"` and `"CP"` (missing, `nil`, a single 2D/3D point such as `(ssget "F" '(0 0))` or a list holding an invalid point list raises `; error: bad list of points`, a non-list or non-list element raises `; error: bad point argument`, and a valid list in a `:`/`+.` mode raises `; error: bad ssget mode string`); empty, unknown single-letter or colon modes `:H`, `:J`, `:O`, `:Q`, `:T`, `:Y`, `:Z` (such as `(ssget "")` and `(ssget "Y")`) raise `; error: too few arguments`; missing or invalid points in `"W"`, `"C"`, `"WP"`, `"CP"`, `"F"` or pick calls raise `; error: bad point argument` or `; error: bad list of points` (while non-finite pick points return `nil`), extra arguments after `"X"`, `"A"`, `"L"`, `"P"`, `"I"`, `"WP"`, `"CP"`, `"F"`, a pick point, or `"W"`/`"C"` with a `nil` filter raise `; error: too many arguments`, and malformed filter lists raise `; error: bad point argument`, `; error: bad SSGET list`, `; error: bad SSGET list value` or `; error: bad argument type: consp` matching AutoCAD 2021 (while invalid `-4` logical groupings return `nil`). A selection with no `:L` keeps the locked objects, as before.

A filter list keeps only the objects that match, and with an interactive `ssget` counts only those: `(ssget '((0 . "CIRCLE")))`
at `Select objects: ALL` says `1 found` in a drawing that has one circle among five objects. The groups of a filter are:

| Group | Matches |
|---|---|
| `0` | the type, by `wcmatch` and in any case; `"DIMENSION"` takes every dimension kind |
| `8`, `2`, `1`, `7`, `410` | the layer, the block name, the text, the style, the space |
| `62` | the colour, with 256 for BYLAYER |
| `-4` | an operator for what follows: `"<AND"` ... `"AND>"`, `"<OR"` ... `"OR>"`, `"<XOR"` ... `"XOR>"`, `"<NOT"` ... `"NOT>"`, or a comparison for the next group: `"="`, `"!="`, `"/="`, `"<>"`, `"<"`, `"<="`, `">"`, `">="`, `"*"`, `"&"`, `"&="`, where a point takes `">,>,*"` |

The comparisons are for numbers and points: `=` and `/=` compare numbers within AutoCAD 2021's filter tolerance (`1e-10` relative, `1e-12` absolute floor near zero), while `<`, `<=`, `>` and `>=` compare strictly. A single `-4` operator on a point compares X only (omitted trailing coordinates default to `"*"`, so `(-4 . "/=") (10 5 5 0)` matches any point whose X differs from `5`, while `">,>,*"` compares X and Y independently), a comma-separated `-4` operator on a scalar number applies the first operator when every trailing slot is `"*"` (such as `">,*"` or `"*,*"`) and matches nothing otherwise, and on repeated group codes (such as polyline vertex bulges `42`), `"/="`, `"!="` and `"<>"` match an object when at least one occurrence differs from the value (for example, `'((0 . "LWPOLYLINE") (-4 . "/=") (42 . 0.0))` selects polylines with any curved segment). Before a group whose value is a string, `(1 . "xyz")` or `(0 . "LINE")`, even `"="` or
`"*"`, no object is taken, as in AutoCAD 2021's console: `'((0 . "TEXT") (-4 . "/=") (1 . "xyz"))` selects nothing, where
`'((0 . "TEXT") (-4 . "/=") (62 . 1))` takes the texts that are not red. Names (groups `0`, `2`, `6`, `7`, `8`, `410`, and `3` of a
DIMENSION, LEADER or TOLERANCE) ignore the case; the prompt `3` of an ATTDEF and the text `1` and `3` of an MTEXT keep it.

A filter that names only the type, the layer, the colour `62`, the linetype `6`, the lineweight `370`, the thickness `39`, the linetype scale `48`, the visibility `60`, the true colour `420`, the shadow mode `284` or the applications with extended data `-3` is judged on those groups read from the record, not on the whole list `entget` gives; the objects found are the same. A filter that names any other group is judged on the whole list. On 100 000 lines a filter on colour takes 0.12 s, against 0.28 s when the whole list was read and 0.05 s for a filter on the type.

```text
Command: (sslength (ssget "X" '((-4 . "<OR") (0 . "TEXT") (0 . "CIRCLE") (-4 . "OR>"))))
2
```

Every set `ssget` gives becomes the Previous selection, so `(ssget "P")` and `P` at the next command's prompt give it. Esc is
`Function cancelled`. `ALL` at `Select objects:` of any command lists the newest object first, as `"X"` does, with the
handle's text breaking a tie, as the selection engine of AutoCAD walks the drawing. So do `"W"`, `"C"`, `"WP"` and `"CP"`, a
window typed at the prompt and Previous after them: five lines at y 0 to 40 give 40, 30, 20, 10, 0 (AutoCAD 2021). A fence gives
its objects in the order it first crosses them, segment by segment from its first point: the same five lines are 40, 30, 20,
10, 0 to a fence drawn from y 45 down to y -5 and 0, 10, 20, 30, 40 to one drawn up, a fence that turns back (y 25 down to -5,
across, then up to 45) gives 20, 10, 0, 30, 40, and a polyline the fence crosses twice stands where it is first crossed and is
listed once. A fence typed at the `Select objects:` prompt of `ssget` keeps that order, and Previous after an `ssget` set is
that set in the same order; typed at the prompt of a command, as MOVE's, it is newest first like a window, which Previous
shows. Objects that meet the fence at one point have no order of AutoCAD's to follow (it follows the float error of the
crossings); the presenter lists them by their handles. With a view (the window has one, a script does not),
`"W"`, `"C"` and `"WP"` find only what the view shows, `"CP"` and `"F"` everything, as AutoCAD 2021's console did.

`(sslength ss)` is an integer, `(ssname ss i)` the i-th entity name (`nil` out of range, `-1` included), `(ssadd)` a new empty
set, `(ssadd e)` a new set with `e`, `(ssadd e ss)` adds to `ss` in place and gives it (`nil`, leaving `ss` unchanged, for table records, dictionaries, `XRECORD`, `BLOCK`/`ENDBLK`, block-definition entities and `SEQEND`, while accepting space entities, `VERTEX`, `ATTRIB` and erased space entities), `(ssdel e ss)` takes out in place, and
`(ssmemb e ss)` gives the name or `nil`. `(sslength nil)` is `bad argument type: lselsetp nil`. A set prints as
`<Selection set: 1d>`, a hexadecimal number that counts up for each set made.

`(ssnamex ss [index])` says how each entity of a set was selected: a list with one item for each, `(method name 0)`, or for the
one of the index (a real is cut to a whole number, `nil` or a negative index gives all of them, an index past the last `nil`);
`nil` for a set with no entity. Each entity keeps its own method, so one set may hold several, and it keeps it through
`Remove`, `ssdel`, Previous and a command the set is handed to. The third item is `0`, but for a polyline (LWPOLYLINE) taken
by a pick, a crossing or a fence it is the number of a segment, the first being 1: the lowest a pick lies on, the lowest a
crossing meets, the highest a fence crosses. It is read from the polyline as it is when `ssnamex` is asked. The method is:

| Method | Taken by | What follows the `0` of the item |
|---|---|---|
| 0 | `ALL`, `L`, `"X"`, `"A"`, `"L"`, `ssadd` | nothing |
| 1 | a pick, typed or clicked, `Multiple`, `(ssget point)` | the point, `(0 (5.0 0.0 0.0))` |
| 2 | a window, `BOX` left to right, `WP` | `-1`, the number of its window or polygon |
| 3 | a crossing, `BOX` right to left, `CP` | `-1`, the same |
| 4 | a fence | each place the fence crosses the entity, in order along the fence |
| 6 | handed over as a set or an entity name (`(command "_.SELECT" ss "")`), or selected before `ssget` (implied, `"I"`) | nothing |
| 9 | a group named at `G`, and the objects a program's `ssget` added for their group or hatch | nothing |

The windows and polygons follow the entities: `(-1 (0 (-1.0 6.0 0.0)) (0 (11.0 6.0 0.0)) (0 (11.0 -1.0 0.0)) (0 (-1.0 -1.0 0.0)))`,
a window's corners from the top left round, a polygon's points from the last back to the first. Two windows are numbered
`-1` and `-2` in the order of the entities listed and written the other way round, `(-2 ...) (-1 ...)`; asked for one entity,
its window is `-1`. A line picked and another taken by a crossing give
`((1 <name> 0 (0 (5.0 5.0 0.0))) (3 <name> 0 -1) (-1 ...))`. Points of an interactive selection are world points, as
AutoCAD's, those of a program's `ssget` too: under a UCS turned 90 degrees the pick `(ssget '(0 -5))` lists `(5.0 0.0 0.0)`.
A window's and a crossing's corners are half a pixel of the view outside those given, and cut to the view where the box
reaches past its edge, as AutoCAD 2021 lists them: in a view 120 high on a screen 534 pixels high the window from (-2, -5)
to (12, 7) has its corners 0.1124 further out; a polygon's points are as given. The corners say what was listed, not what
is taken: a window takes what lies inside the corners given, off the view too. A fence through a circle gives each place
once, where AutoCAD 2021's console gives some twice. `(ssnamex nil)` is `bad argument type: lselsetp nil`.

## Entities and tables

A **table** (`ACAD_TABLE`) is listed in the form of R2007 and later in a drawing of every version, as AutoCAD 2021 lists it: each cell with its value from `301 CELL_VALUE` to `304 ACVALUE_END` (a table of 4 rows and 3 columns in an R2004 drawing: 251 groups). `entmod` takes that list back and writes it in the form of the drawing's own version, and U undoes it. In a drawing of R2000 or R2004, a number or a whole number typed in a cell is listed as the text it was saved as (`90 4` with `1 "7"`, where AutoCAD lists `91 7`).

`(entget ename [apps])` gives the entity as an association list: `(-1 . ename)` first, then its groups in the order the
presenter holds them (when any leading `102` block such as `{ACAD_REACTORS` or `{ACAD_XDICTIONARY` is present, group `5`
precedes the `102` blocks and owner `330` follows them, as in AutoCAD 2021). The pointer groups (330-369, 390-399,
480-481) are entity names, the points (10-18, 110-112, 210, 1010-1013) lists of their coordinates, two for each vertex
`10` of an LWPOLYLINE, the integers and reals follow the group's
type, and the `102` groups are kept. Extended data is `(-3 ("APP" ...))` for the applications named in `apps`, and
`'("*")` gives every one. An erased or unknown entity gives `nil`. A group the presenter does not hold is not invented, except
the defaults AutoCAD 2021's list has for these types (measured in its console): an **ATTRIB** and an **ATTDEF** list the text's
groups (`50 0.0`, `41 1.0`, `51 0.0`, `7 "Standard"`, `71 0`, `72 0`, `11`, `210`), then `(100 . "AcDbAttribute")` or
`(100 . "AcDbAttributeDefinition")` with the version `(280 . 0)`, the prompt `3` of an ATTDEF, the tag `2`, the flags `70`, `73 0`,
`74 0` and the lock of the position `280` last; a **SEQEND** is `(100 . "AcDbEntity") (67 . 0) (410 . "Model") (8 . "0")`, the colour `62` and linetype `6` the drawing draws in
when it is made (CECOLOR and CELTYPE: not the INSERT's or its attributes') and `(-2 . the entity it ends)`; an **MTEXT** has `41 0.0`, `46 0.0`, `72 5`, the text direction `11 (1.0 0.0 0.0)`, its extents
`42` and `43` (worked out from its words each time, in the font the document's folders and the Fonts folder of Windows find,
whatever a list gave; AutoCAD's are 24.1667 and 3.33333 for `mtext body` at 2.5 in txt; where no font is found, those of the
record, `0.0` for an MTEXT made by `entmake`), `50 0.0`, `73 1` and `44 1.0`, its chunks of text `3` before the `1`; a **POLYLINE** is `(100 . "AcDb2dPolyline")` or
`"AcDb3dPolyline"` (flag 8), `66 1`, `10`, `70`, `40 0.0`, `41 0.0`, `210`, `71`, `72`, `73`, `74` and `75` as 0, and each
**VERTEX** `AcDbVertex` and `AcDb2dVertex` with `10`, `40`, `41`, `42 0.0`, `91 0`, `70` and `50 0.0`, or
`AcDb3dPolylineVertex` with `70 32` and `71` to `74`; the owner `330` of a vertex and of a SEQEND is its polyline; a **LAYER** ends, after the linetype, with the plot flag `290`
(1 where the record has none, 0 after -LAYER Plot No plot), the lineweight `370` (-3), the plot style `390`, and the material
`347` and visual style `348`, which name no object, as the presenter keeps neither (`entget` of `348` is `nil` in AutoCAD too;
`tblsearch` of a layer keeps its five groups). The
entities of a block definition have no `410`. An MTEXT's `50` is in radians and its `11` is the direction it reads along, and
`entmake`, `entmakex` and `entmod` keep the two in step as AutoCAD 2021 does: of the two groups in the list the **later**
one sets the rotation and the other is worked out from it. A `50` of 0.5 alone turns the text 0.5 radians, 28.65 degrees, and
the list then holds `(11 0.877583 0.479426 0.0) (50 . 0.5)` (it used to turn it half a degree); `(11 0.0 1.0 0.0)` alone
gives `(50 . 1.5708)`; `11` before `50` follows the `50`, `50` before `11` follows the `11`. The list of `entget` has the `11`
before the `50`, so an `entmod` that substitutes only the `50` turns the text and one that substitutes only the `11` leaves
it where the `50` puts it. Where an entity has several display properties, `AcDbEntity` header groups after layer `8` follow AutoCAD 2021's order (`62`, `420`, `430`, `6`, `440`, `48`, `60`, `370`). An **LWPOLYLINE** lists constant width `43` only when every vertex shares one uniform width (filling omitted per-vertex `40`/`41` from `43`) and omits `43` when vertex widths vary. Every **DIMENSION** subclass (`AcDbAlignedDimension`, `AcDbRadialDimension`, `AcDbDiametricDimension`, `AcDbOrdinateDimension`, `AcDb2LineAngularDimension`, `AcDb3PointAngularDimension`) lists all six subclass slots (`13`, `14`, `15`, `16`, `40`, `50`) with zero defaults where omitted, and **SOLID** and **TRACE** list default thickness `(39 . 0.0)` and extrusion `(210 0.0 0.0 1.0)`. The angles of a HATCH are radians, as an ARC's are: `53`, the angle of a pattern
line, is `0.785398` for ANSI31, `52` the pattern angle, and `50` and `51` the angles of an arc edge of its boundary. The
`(tblobjname "BLOCK" name)` of a block is the name of the BLOCK that opens its definition, not of its record, and its `entget` is
`((-1 . ename) (0 . "BLOCK") (330 . owner) (5 . handle) (100 . "AcDbEntity") (67 . 0) (8 . "0") (100 . "AcDbBlockBegin")
(70 . flags) (10 base point) (-2 . first entity) (2 . name) (1 . path))`; the path is the name a block made by `entmake` was given (`"*U"` for an anonymous one, whatever `1` the list
gave) and empty for a block of `-BLOCK`; a block with no entity has its ENDBLK as `-2`, whose `entget` is `((-1 . ename)
(0 . "ENDBLK") (330 . owner) (5 . handle) (100 . "AcDbEntity") (67 . 0) (8 . "0") (100 . "AcDbBlockEnd"))`. `(entnext name)` of the BLOCK
is the first entity of the block, `nil` for an empty block, and nothing follows the last entity or the ENDBLK.
`vlax-ename->vla-object` of that name is still the block. A BLOCK or ENDBLK with an extension dictionary lists
`(5 . handle) (102 . "{ACAD_XDICTIONARY") (360 . ename) (102 . "}") (330 . owner)`, as entities and records do. `entmod` of
a BLOCK's list as `entget` gives it is `nil`, as in AutoCAD 2021, for its group `70`. A list without `70` is given back, and
of it group `8` (a layer the drawing has not is made) and `10` (the base point) are taken; a list with another group (`4`,
`40`, `-3`, `999`, another `330`, `5` or `-2`) is `nil`; a `2` or `1` is left as it is and the list given back.

**A symbol table** is an object too: the owner (`330`) of any of its records,
`(cdr (assoc 330 (entget (tblobjname "STYLE" "Standard"))))`. Its `entget` lists `((-1 . ename) (0 . "TABLE") (2 . "STYLE")
(330 . <Entity name: 0>) (5 . handle) (100 . "AcDbSymbolTable") (70 . 2))`, with `{ACAD_XDICTIONARY}` as above where it has one,
`(100 . "AcDbDimStyleTable")` and its entries for DIMSTYLE, and `70` the number of records it has. `entmod` gives the list back
and writes only its extended data (`-3`); a `5` that is not its handle, `999`, `-4` or `-5` is `nil`. `entdel`, `entnext` and
`ssadd` of a table give nothing, and so do `entupd` and `vlax-ename->vla-object`.

`entmod` writes what the list changes. A group `entget` lists by default for an entity whose file has none, such as
`(50 . 0.0)` of a text written without its angle, is not written when the list gives it back, so `(entmod (entget e))`
leaves such a record without it; a group the entity has none of goes into its subclass, the `50` of an attribute definition
into `AcDbText`. The groups of the body are read by code, so a list sorted by code, or without its `100` markers, changes
nothing it does not change (AutoCAD 2021 gives `nil` for most such lists). Repeated groups of one code, the vertices of a
polyline, are taken in the order the list has them. A list turned end for end, as `(reverse (entget e))` gives it (its type
`0` right before its name `-1`), is read back to front up to the name, so a vertex moved in it keeps its place; AutoCAD 2021
answers `nil` for such a list of an LWPOLYLINE, an MTEXT, a SPLINE and others with a code repeated.

A list that gives the points (`10`) of an LWPOLYLINE, or the words (`1`) of an MTEXT, and lacks another code of theirs that
`entget` listed takes it out: with every `42` removed the polyline has no bulges, with the `3` groups removed the MTEXT is
the rest of its words. An MTEXT given a new normal (`210`) turns with it, its `11` and `50` with it. `entget` of an MTEXT in
columns in an R2018 drawing lists nothing of the object it embeds (`101`), and `entmod` keeps that object's direction, point,
width and height as the MTEXT's; the embedded MTEXT of an attribute of several lines is listed, as AutoCAD lists it. A text is
placed again only for a group that places it, so a new colour leaves the width of a Fit text as it was.

`(entmod list)` gives the list, or `nil` for a list with no `-1`, an unknown or erased entity, a change of group `0`, a group `5` handle that differs from the item's own handle, or group `999`/`-4`/`-5`. A non-pair element, non-integer group code, group code `>= 1000`, invalid negative code or wrong value type raises `; error: bad DXF group: ...` in `entmod`, `entmake` and `entmakex` (while `(-4 . "...")` is ignored in `entmake`/`entmakex` and returns `nil` in `entmod`). Switching group `67` between `0` and `1` moves an entity between Model Space and the active Paper Space layout (group `410` and non-0/1 values of `67` are ignored, matching AutoCAD 2021); the moved entity keeps its handle, and an associative dimension, an array and its path stay tied to it, as in AutoCAD 2021. Shrinking or growing repeated groups replaces surplus old groups in place on `LEADER` (`10`, syncing `76`) and `SPLINE` (knots `40`/`72`, control points `10`/`73`, weights `41`, fit points `11`/`74` when the count group is given). A `SPLINE` of fit points is the fit points: when a list changes its fit points `11`, tangents `12`/`13` (a list with fit points that leaves one out takes it out) or fit tolerance `44`, the control points, knots, counts and flags (`70`) are worked out anew through the points as `entmake` works them (AutoCAD 2021 refits), whatever control points, knots, degree, flags and counts the list gives; where the fit points, tangents and tolerance are as they were, control points, knots, flags, degree and counts the list changes are taken for nothing and the curve is kept as it was; a point moved onto its neighbour is one point, one fit point left of two or more is `nil`, and fit points given to a spline of control points, of square-root or uniform knots or a periodic one make a spline of fit points (the cubic by the chord, open). A fit tolerance above 1E-10 is kept but not fitted to. On an `ELLIPSE`, `entmod` normalizes end parameter `42` into `[41, 41 + 2π]` (shifting `42 < 41` upward by multiples of `2π`, clamping `42 > 41 + 2π` to `41 + 2π`, and returning `nil` when `|42 - 41| < 1e-6`). An entity on a locked layer (or an attribute or vertex whose block reference or polyline is) is not
changed: `nil`, and no layer the list names is made; `entdel` of it is `nil` too and the entity stays, as in AutoCAD 2021's console
(`entmake` on a locked layer works). An `entmod` of a linear, aligned, radius, diameter or jogged radius DIMENSION to a measured
value of 0 (`14` equal to `13`, or a chord point `15` on the centre `10`) gives the list, writes `0.0` to group `42` and draws a
dimension reading `0` (`R0`, `∅0`), as AutoCAD 2021 does; one whose picture cannot be drawn (parallel lines in a two-line angular
dimension, or an arc point on the vertex) gives `nil` and leaves the dimension and the block table as they were; so does one
whose points are so far apart that their distance overflows (a point at `1e200` and one at `-1e200`), which is OpenCAD2D's own
choice, not something AutoCAD 2021 was seen to do. An associative radius dimension whose chord point (`15`) is put on its
centre (`10`), or an associative diameter dimension whose `10` and `15` are both put on its circle's centre, stays tied and
reads 0 (`R0`, `∅0`), moving whole with the circle on `MOVE` and `SCALE` and untying on `ERASE`, as AutoCAD 2021 does
(moving a diameter dimension's `15` to its rim point `10` puts its midpoint off the circle's centre and unties it, printing `Dimension disassociated.` after the idle `Command:` prompt once the LISP evaluation finishes — or after the active command's next prompt when evaluated at a command prompt — as AutoCAD 2021 does); any other non-zero change of an associative radius dimension, a `SCALE` of the dimension alone about the
circle's centre included, leaves it tied and fits it back to the circle, as AutoCAD 2021 does. A group code the list gives twice has the last value, as in AutoCAD: `(entmod (append (entget e) '((62 . 5) (62 . 6))))`
makes the colour 6 and leaves one group `62`, which is also how `(entmod (append (entget e) '((62 . 6))))` changes the colour of an entity that
has one; a code the entity has several of, the vertices of a polyline or the knots of a spline, is not collapsed, and a colour
256 or a linetype ByLayer takes the entity's own group out. A partial list changes only the groups it has: `(entmod (list (cons -1 e) '(10 1.0 1.0 0.0)))` moves
the start of a LINE and nothing else. A list of common properties alone (`8`, `62`, `6`, `48`, `370`, `420`) with no
`(100 . "AcDbEntity")` recolours a LINE, a CIRCLE or an INSERT, but changes nothing on an LWPOLYLINE, MTEXT, SPLINE,
ELLIPSE, XLINE, RAY, MLINE, HATCH, WIPEOUT, LEADER, REGION, solid, BODY, MULTILEADER, table, TOLERANCE, image, helix, mesh,
light or plane surface, where `entmod` still gives the list, as AutoCAD 2021 does:
`(entmod (list (cons -1 e) '(100 . "AcDbEntity") '(62 . 2)))` changes those, but answers `nil`, as AutoCAD 2021 does, on an
MLINE, HATCH, REGION, BODY, mesh, light, table, attribute and attribute definition: a list has to have the entity's own
`100` markers there, or none. With no marker an MLINE, HATCH, REGION, BODY, mesh, light or table takes only the groups
every entity has (`6`, `8`, `38`, `39`, `48`, `60`, `62`, `67`, `284`, `370`, `380`, `390`, `410`, `420`, `430`) and
xdata, and answers `nil` to any other (`440` too), as to a list that `vl-remove-if` took the `100` groups out of; a
DIMENSION answers `nil` to `41`, `42`, `44`, `45`, `71`, `72` or `280` so given, and to any list that gives a marker twice.
An ELLIPSE, SPLINE, LWPOLYLINE, MTEXT or another kind that came after R12 answers `nil` to a list without its markers that
carries xdata beside groups of its own, and a LINE, CIRCLE, TEXT, INSERT or another older kind to a plot style (`390`) so
given. A SPLINE, LWPOLYLINE, MTEXT, ELLIPSE, RAY, XLINE or ATTDEF also answers `nil` to a list with a `100` marker twice, or
with xdata beside fewer than two different markers: `(entmod (append (entget e) (list '(100 . "AcDbEntity") xdata)))`.
A list of common properties and xdata with no marker sets the xdata alone: `(entmod (list (cons -1 spline) '(62 . 1) xdata))`
leaves the spline's colour. A TEXT's obliquing (`51`) is brought into one turn: 90 radians is kept as 2.03541. Give `entmod` what `entget` gave,
markers and all. `entmod` of a VIEWPORT is
`nil` whatever the list. A whole list keeps an attribute's or attribute definition's `50` as given, 90 radians too; a short
one turns it to 2.0354, as `entmake` does. On a `HATCH`, as in AutoCAD 2021, header groups (such as `8` and `62`) keep the
last value while `AcDbHatch` body groups (`52`, `41`, `53`, `40`, and the rest) are first-wins (trailing appended
duplicates are ignored), and a partial list carrying `AcDbHatch` or body groups without groups `2`, `70` and `91`
returns `nil`. A layer named in group `8` that does not exist is made, white and Continuous. A list whose knots (`40`) of a `SPLINE` of control points fall from one to the next is `nil`; a spline of fit points is fitted to them again. A changed DIMENSION gets
its picture made again, and a TEXT whose `72`, `73` or `11` change gets its `10` computed again, in the
fonts of the drawing, by the routine `vla-put-TextString` and `vla-put-Alignment` use too, so that a text changed through the
object and one changed by `entmod` start the same distance back from their second point. Where the font of its style is not
found, `entmake`, `entmod`, `setpropertyvalue` and `vla-put-TextString` place it by the words as they are drawn, as TEXT
does; AutoCAD 2021 measures it by the font it draws it in (FONTALT). A TEXT set to Fit (`72` of 5)
or Aligned (3) is fitted and turned anew by every `entmake` and `entmod`, as AutoCAD 2021 does (measured in its console):
whatever `41` or `40` the list gives, "iiii" 10 high in `opencad2d.shx` fitted from (7, 3) to (200, 0) gets a width factor of
26.4416 and a rotation of 6.2676, and aligned, at a width factor of 0.5, a height of 528.831. An attribute definition is
fitted by its tag and an attribute by its value. A text written backwards or upside down (`71`) and one with a vertical
mode (`73`, or `74` of an attribute) are fitted the same way and keep their mode, as in AutoCAD. The `10` of a justified
text written backwards is that of the same text written forwards, mirrored about `11` along the text, and of one upside
down mirrored across it: "Hello jy" of tahoma.ttf 10 high, right aligned at (200, 0), starts at (154.694, 0) and
backwards at (245.306, 0). `entmake` places a justified ATTRIB whose list has an `11` in the same way. Where the two points
coincide the width factor or height is kept as the list gives it; AutoCAD stores 0. A vertical SHX text set to Fit or
Aligned is left as the list gives it. **An ATTRIB** of a block reference is changed by `entmod` as AutoCAD 2021
changes it (measured in its console): `(entmod (subst (cons 1 "NEW") (assoc 1 e) e))` on the list of an attribute gives the list
and `(cdr (assoc 1 (entget att)))` is `"NEW"`, and a partial list such as `(list (cons -1 att) (cons 1 "PART"))` changes the text
alone. The text is placed as a TEXT's is; a group `10` moves the attribute and not the block reference (a reference at (10, 10)
stays there with its attribute at (20, 20)); and a layer named in `8` that is not there is made, colour 7 and Continuous. It is
one undo step, `(entupd ins)` of the reference gives its name and keeps the change, and a list of the wrong kind, or a change of
the group `0`, is `nil`. This is what a routine needs that picks an attribute with `nentsel` and edits its text.
`(entupd e)` gives the name and redraws; `SEQEND` (of a `POLYLINE` or `INSERT`), erased entities, table records and `OBJECTS` items return `nil`.

An INSERT given columns (`70`) or rows (`71`) other than 0 is a MINSERT, as in AutoCAD 2021, for `entmake` and
`entmakex`: `(70 . 3)` alone makes one of 3 columns and 1 row. A count of 0 is written as 1, where AutoCAD 2021 keeps the 0
and its AUDIT then reports it; a negative count is kept and draws as 1. The spacings
`44` and `45` go with them; without a count they are dropped. `entmod` changes all four of a MINSERT, keeps those a list
leaves out, and leaves it a MINSERT at counts of 1. It gives a plain INSERT none of them, where AutoCAD 2021 stops.

`(entmake list)` gives the list, or `nil` for a type the presenter cannot make or a required group that is missing:
`(entmake '((0 . "LINE") (10 0.0 0.0)))` is `nil`, a LINE with no end. The defaults are AutoCAD's (a TEXT is made with
rotation 0, width factor 1, style Standard, justification left, and the normal `(0 0 1)`), a height of 0 or below of a
TEXT, MTEXT or ATTDEF is TEXTSIZE, a layer that is missing is made (one named `x|y` too, which a saved DXF or DWG holds
as `x_y`: AutoCAD 2021 cannot open again the DXF it writes itself with such a layer), the entity goes into the current space (or into the layout group `410` names, see below), and `(entlast)` is it. A list with no group `6` takes the drawing's CELTYPE, so a LINE made on a blank drawing has `(6 . "Continuous")`, and
none where CELTYPE is ByLayer, and a list with no group `62` takes CECOLOR, `(62 . 1)` for colour 1 and `(62 . 0)` for
ByBlock, listed before the `6` (AutoCAD 2021, console, probe ph); a `(6 . "ByLayer")` or `(62 . 256)` the list gives is
dropped, as AutoCAD drops it, and the entity lists neither; a true colour `(420 . rgb)` always writes its nearest ACI
colour index in group `62`, overriding any given `62` or `CECOLOR`. A list straight from `entget` is taken: the leading
`-1`, and the `5` and `330` groups, are ignored, duplicate non-repeating groups take the last value (so appending
`(8 . "L2")`, `(62 . 256)` or `(66 . 0)` overrides earlier groups), and a two-dimensional point is completed. The
presenter makes LINE, POINT, CIRCLE, ARC, ELLIPSE, TEXT, MTEXT, ATTDEF, LWPOLYLINE, SOLID, TRACE, 3DFACE, RAY, XLINE,
SPLINE (by control points with knots or by two or more fit points `11`, which are the spline whatever control points, knots and flags come with them, as AutoCAD fits them again: the clamped cubic through the points, closed where the last point is the first again and open where not, never periodic, the flags of `70` taken for nothing as AutoCAD 2021 takes them; of one of control points the periodic flag 2048 is dropped where its knots are clamped, so that a 70 of 2059 reads 11, and the planar flag 8 is what the points say, as AutoCAD 2021 reads them from `entmake`, `entmod` and a DXF), HATCH (pattern hatches with `70=0` require
`52, 41, 77, 78` in that order after `76` and `78` complete pattern lines `53, 43, 44, 45, 46, 79` plus `79` dash
lengths `49`, and neither pattern nor solid hatches allow `47` before `98`), LEADER (two or more vertices here;
one-vertex leaders are left out below), DIMENSION (generating its anonymous `*D` picture block and measurement `42`, none for a 2-line angular of parallel lines,
keeping an explicit text point `11` when bit 128 of `70` is set and placing `11` at the style's default when bit 128 is
clear) and INSERT in one call, and by several calls what AutoCAD 2021 makes by several (probe pa). R13+ entity types
(`MTEXT`, `LWPOLYLINE`, `ELLIPSE`, `SPLINE`, `RAY`, `XLINE`, `LEADER` and `HATCH`) require `(100 . "AcDbEntity")`
followed by their subclass marker in exact case, a `DIMENSION` supplying any `100` marker requires its base and subtype
markers, and `SOLID`, `TRACE` and `3DFACE` require all four corner points (`10`–`13`). On an `ARC`, `entmake` and `entmod` wrap
start and end angles (`50` and `51`) into `[0, 2π)` (`[0, 360)` degrees in DXF), as AutoCAD 2021 does, and so they wrap
the rotation (`50`) of a TEXT, MTEXT, attribute, INSERT or POINT: a rotation of 90 radians is listed as 2.035 (AutoCAD 2021
keeps the number of an attribute changed by its whole list; here it is wrapped too). Of the
flags (`70`) of an LWPOLYLINE 1 (closed) and 128 (linetype generation) are kept, so 130 is listed as 128.
`entget` of a MULTILEADER lists what each leader line keeps of its own (`170`, `92`, `340`, `171`, `40`, `341`, `93`) and,
for a drawing older than R2010, `270` to `273` and `295`; that of a table lists `41` to `45`, `50`, `70`, `71` and `210`
after its point, as of any block reference. The start (`41`) of an ELLIPSE's arc is kept as given, 90 radians as 90, and
its end (`42`) is brought to within one turn above it, as AutoCAD 2021 does: `41` 3 with `42` 2 is listed as 3 and 8.2832,
`41` 1 with `42` 20 as 1 and 7.2832, and an end equal to the start is `nil`.

The space of an entity `entmake` and `entmakex` make follows groups `410` and `67` of the list, as AutoCAD 2021 does (probes a3 and a4
of the fp3 package), whichever tab is shown: `(entmakex '((0 . "LINE") (67 . 1) (410 . "Layout1") (10 0.0 0.0 0.0) (11 100.0 0.0
0.0)))` on the Model tab makes the line on Layout1, and `(cdr (assoc 410 (entget e)))` is `"Layout1"` where it was `"Model"`. Group
`410` names the layout, in any case, and `"Model"` is model space; it wins over `67`. A name no layout has is passed over, and the
entity goes where `67` or the current space says. Without `410`, `67` 0 is model space and any other whole number the layout last
shown: the one shown now on a layout tab, else the last one shown (Layout1 in a drawing that never showed another), so `(67 . 1)`
alone on the Model tab is the layout of the tab before it. A `410` that is not a string is `; error: bad DXF group: (410 . 5)`.
A POLYLINE with its VERTEX and SEQEND, and a block reference with its ATTRIB entities, go where the groups of the first record
(the POLYLINE or the INSERT) say. An entity made while a block is pending (between `BLOCK` and `ENDBLK`) belongs to the block and takes neither group. `entmod`
still ignores both groups.

A POLYLINE is begun by `(entmake '((0 . "POLYLINE") (66 . 1) (10 0.0 0.0 0.0) (70 . 0)))`, which gives its list and makes
nothing, then one `VERTEX` for each corner (`(42 . 0.5)` is the bulge, `40` and `41` the widths of that vertex), then
`(entmake '((0 . "SEQEND")))`, which gives `((0 . "SEQEND"))` and makes the polyline: one entity in the current space,
`(entlast)` naming it, `(entnext)` walking its vertices and its end. The group `66` is not needed. A `70` with flag 8 makes a
3D polyline (its vertices say `(70 . 32)`, and are given that where the list gives none), flag 1 a closed one; flags 16 and 64
(a mesh, a polyface mesh) are made as the DXF model takes them, which AutoCAD's probe did not measure. A SEQEND with no vertex
writes `Invalid POLYLINE object.` on its own line and gives `nil`; one vertex is enough. A VERTEX or a SEQEND with nothing
pending gives `nil` and writes nothing; a VERTEX with no point gives `nil` and drops the polyline; any other entity made
while the polyline is pending writes `Invalid complex object.` (with no line break after it, so the console shows
`Invalid complex object.nil`), is not made, and drops the polyline too. `(entmake)` with no argument gives `nil` and keeps what
is pending. What is pending is kept for the drawing, not for a routine: it stays after the routine ends, until the next
`entmake`.

An INSERT with `(66 . 1)` is begun the same way and takes `ATTRIB` lists (a tag, a value, a point and a height are needed; extrusion normal `210` and field length `73` are preserved, and an unknown linetype `6` or oversized extended data refuses the attribute and drops the pending insert) up
to the `SEQEND`, which makes the reference with its attributes; one with no ATTRIB is made too. An ATTRIB with no INSERT
pending gives `nil`. Of an attribute's flags the presenter keeps the invisible one. An ATTRIB takes CELTYPE and CECOLOR
as any entity does where its list gives no `6` or `62`, and the SEQEND takes the CELTYPE and CECOLOR of the moment it is made,
not the INSERT's or the ATTRIB's (with CELTYPE GHDASH, an INSERT given Continuous has an ATTRIB and a SEQEND of GHDASH); the
SEQEND of a block reference the -INSERT command makes takes them too, its attributes the look of their definitions.

An ATTRIB or ATTDEF of several lines is its own list, then `71` (2 for an ATTRIB, 4 for an ATTDEF), `72` and `11` of its
lines after the lock of the position (the second `280`), then `(101 . "Embedded Object")` and the groups of the MTEXT it is
made of: `10` point, `40` height, `41` width, `46`, `71`, `72`, `3` and `1` words, `7` style, `210` normal, `11` direction,
`42` and `43` measured width and height (0 for an ATTDEF), `50`, `73`, `44`. `entmake` takes the `101` and what follows it
(the markers `AcDbEntity`, `AcDbText` and `AcDbAttribute` or `AcDbAttributeDefinition` must stand before it, else `nil`): the
MTEXT stands at the alignment point with the attribute's height, style, plane and angle, so
`(101 . "Embedded Object") (1 . "first\\Psecond")` is enough. `entmod` works as AutoCAD 2021's. The attribute places its
lines: a new `11`, `40`, `7`, `50` or `210` of the attribute goes into them, while a `10`, `7`, `11`, `50` or `210` of the lines
themselves is passed over; their `41` is a width at their own `40`, so it scales with the attribute's height; a width factor
(`41` of the attribute) other than 1 opens the words with `\W0.8000;`; and the `72` and `74` of the attribute give the lines
their justification. The words, `41`, `71` to `73`, `44` and the background (`90`, `63`, `45`, `441`) are changed after the
`101`. A new text `1` of the attribute goes into the lines only where the list has no `101`, so
`(entmod (list (cons -1 e) '(1 . "PART")))` changes both. Words longer than 250 characters are listed in pieces, `3` and a last
`1`. One difference: AutoCAD empties the lines for a list with neither a `101` nor a `1`, such as a new colour alone; here they
keep their words. Columns are not made.

A `BLOCK` (a name in `2`, a base point in `10`, the flags in `70`) gives its list at once and makes nothing; the entities
made after it, ATTDEFs and polylines among them, go into the definition, not the space, and `(entlast)` does not change. Then
`(entmake '((0 . "ENDBLK")))` makes the block as -BLOCK does and gives its name, `"GHE1"`; a block named `*U` with `(70 . 1)`
is anonymous and gives `"*U1"`. A name the drawing has is made again, with `Redefining block "GHE1"` on a line of its own
first, and the references show the new definition. An empty block is made. A BLOCK with no point is `nil` at once; one with no
`70` is taken, but ENDBLK writes `Block flags missing` (no line break) and gives `nil` and makes nothing; an entity inside
that cannot be made gives `nil` and drops the block, so ENDBLK is `nil` too. ENDBLK with no block pending is `nil`.

The records of the tables are made by one call each: LAYER, LTYPE, STYLE, APPID, DIMSTYLE, UCS, VIEW and VPORT, each given the
two markers `(100 . "AcDbSymbolTableRecord")` and the table's own (`AcDbLayerTableRecord`, `AcDbLinetypeTableRecord`,
`AcDbTextStyleTableRecord`, `AcDbRegAppTableRecord`, `AcDbDimStyleTableRecord`, `AcDbUCSTableRecord`, `AcDbViewTableRecord`,
`AcDbViewportTableRecord`), without which the answer is `nil`. A name the table has, or one that cannot be a name (`a*b`), is
`nil` with nothing written. A layer that names a linetype the drawing has not writes `Error: Undefined line type NOSUCH in
LayerTableRecord GHL4` (no line break) and gives `nil`. What the list leaves out is AutoCAD's: a layer is colour 7 and
Continuous, a dimension style takes the drawing's imperial defaults for every variable not given. A layer's `70` of 5 is
frozen and locked, and its `62` of -2 is colour 2 turned off. A BLOCK_RECORD is `nil`; its `entget` lists the block's
beginning (`360`) after the name and, where the block is inserted, `{BLKREFS` with a `331` for each insert, which `entmod`
leaves as they are. A record made does not change
`(entlast)`, and is one undo step with the form that made it, as an entity is.

**Records of the tables** are changed by `entmod` as AutoCAD 2021 changes them (measured in its console). The list is the one `entget`
gives, with both subclass markers; a short one is `nil`. The groups it gives take the record's values, a group given twice taking the last.
A layer's `62` is its colour (negative for off, 0 and above 255 are `nil`), `70` freezes (bit 1) and locks (bit 4), the current layer too,
`6` names a loaded linetype (`nil` and the line `Error: Undefined line type HIDDEN in LayerTableRecord A1` for one that is not), `290`
is the plot flag (plotted on a layer named or renamed `Defpoints`, any case, is `nil` and changes nothing) and `370` the lineweight, a
value that is none being left out with the rest taken; group `2` renames the layer with its objects, not layer 0, not into a name
another has or one with a `<` in it, and `Defpoints` and the current layer are renamed. A text
style takes `3`, `4`, `40`, `41`, `50` (in radians, as `entget` gives it) and `71`, renames unless it is Standard, and is `nil` for a `70`
with the shape bit; a width of nought or less and a slant past 85 degrees, which AutoCAD takes, are `nil` here. A linetype takes its
description, length, dashes and name (not Continuous), a dimension style its variables and name (not Standard; its `70` is left as it is),
a UCS or a view its groups and name, an application nothing but the list back, and the active viewport `*Active` is `nil`. Each is one
step of undo with the form, and the layer box and the Layer manager follow. A `DICTIONARY` record is changed by `entmod` (flags `280`/`281`, entries `3` + `350`/`360`, and extended data `-3`; hard-owner dictionaries store entries under `360` and adopt entry objects); a `BLOCK_RECORD` is changed as the objects below are.

**Objects** that are in no space (a LAYOUT, a page setup, a GROUP, a multiline, multileader or table style, a scale, a
dictionary variable, a `BLOCK_RECORD`) are changed by `entmod` from the list `entget` gives, with its subclass markers; a list
whose markers differ is `nil`, and a LAYOUT list with none at all is given back with nothing changed. Each group takes the place
of the object's group of the same code after the same marker: `(7 . "monochrome.ctb")` after `(100 . "AcDbPlotSettings")` sets
the plot style table of a layout, undone by one `U`. A group left out keeps its value and one the object has not is not added;
a GROUP takes the members (`340`) the list gives, and keeps those it has where one of the list is erased or given twice. Group
`2` of a `BLOCK_RECORD` and the layout's group `1` rename the block or layout; a multiline style is not renamed (`nil`).

What differs from AutoCAD 2021 here, on purpose:

- a layout name that is taken, holds `< > / \ " : ; ? | , =` or a backtick, or has a space at either end, and renaming Model, are
  `nil`: AutoCAD takes such a name and keeps the dictionary's old key, so that `-LAYOUT Set` finds the old name only;
- a block name that another block has is `nil`: AutoCAD gives the list and leaves two blocks of one name;
- a multiline style given more or fewer elements (`49`) than it has is `nil`: AutoCAD adds them;
- the group `330` of a layout's block is left as it is.

**A VERTEX** of an old-style POLYLINE (in a space or inside a block definition) is changed by `entmod` and is at its new point at once, for `entget` and the curve functions alike;
its bulge `42` and widths `40` and `41` too, and an `ATTRIB` of an `INSERT` inside a block definition is changed the same way. The SEQEND is `nil`.

`(entdel e)` gives the name and erases; a second `entdel` of the same entity restores it, as AutoCAD's does. An entity a
command erased (ERASE, BLOCK, WBLOCK, EXPLODE, JOIN) comes back too, under its own handle and where it stood, and `OOPS`
then brings the rest of the last erase. An object U took back does not come back: `entdel` gives nil. (AutoCAD 2021 gives
the name, which `entget` reads, and puts nothing in the drawing: not selected, not drawn, not saved.) Where an evaluation brings back a hatch a command erased and not its
boundary, or the boundary and not the hatch, the two are no longer associative, as in AutoCAD 2021. On a locked layer it is left, and `entdel` gives nil. An entity name or a handle of
an object U took back never names another object: `entget` and `handent` give nil. The ATTRIB of a
block reference is not erased that way: `(entdel att)` gives `nil` and leaves it, as many times as it is asked, which is what
AutoCAD 2021 does. The extension dictionary of an entity erased stays in the drawing and can be read (`(entget d)`), and a second `entdel`
gives the entity that same dictionary and its data back (`(vlax-ldata-get e "K")` is its value again); the entity has a new handle, which
its old name reaches. `(entdel d)` of the extension dictionary by itself erases it, and the entity keeps its pointer. `(entnext)`
gives the first object of the drawing and `(entnext e)` the one after it, the sub-entities of a POLYLINE or an INSERT with
attributes following their owner, and `nil` after the last. The walk covers model space and the current layout (the last
layout shown when model space is current), skipping the other layouts: entities loaded from a DXF file walk in each
space's own list order (the current layout, then model space), followed by entities added in the session in ascending
handle/creation order, so a space's order does not change when the other space goes from empty to non-empty (matching
AutoCAD 2021). `(entnext e)` of an entity erased, by `entdel` or by ERASE (BLOCK, WBLOCK, EXPLODE and JOIN too), gives
the one that follows where it stood, also after U, REDO and another erase, which read the drawing again: the walk keeps the order it had, that of the file,
whatever the handles of a DXF another program wrote. An object `entdel` brought back is walked where it stood, before those
made while it was erased, until U or REDO reads the drawing again. `(entlast)` is the last main object in that walk, `(handent "1A")` the
name of the object with that handle (accepting optional leading ASCII spaces and leading zeros such as `"001A"`, and returning `nil` for trailing whitespace, tabs or non-hex input), or `nil`.

```text
Command: (entdel e1)
<Entity name: 1e4094de0e0>
Command: (entget e1)
nil
Command: (entdel e1)
<Entity name: 1e4094de0e0>
Command: (cdr (assoc 0 (entget e1)))
"LINE"
```

`(tblsearch table name [setnext])` gives the record of a layer, linetype, text style, dimension style, block, UCS, view,
viewport or application, the table and the name in any case: `(tblsearch "layer" "newlayer")` is `((0 . "LAYER") (2 .
"NEWLAYER") (70 . 0) (62 . 7) (6 . "Continuous"))`. The `62` of a layer that is off is negative, and its `70` is 1 for
frozen and 4 for locked. A record of BLOCK has its description `(4 . "")` after the flags and ends with `(-2 . ename)`, the first
entity of the block, or the ENDBLK of a block with none. A linetype's list has no `74` group where it is 0, a text style's `50` is the obliquing in radians
(`0.261799` for 15 degrees), a UCS ends with `(79 . 0) (146 . 0.0)`, a view returns its twist `50` in radians with 2D centre `10` in `tblsearch`/`tblnext` (3D in `entget`) and ends with `(72 . 0) (110 0.0 0.0 0.0) (111 1.0 0.0
0.0) (112 0.0 1.0 0.0) (79 . 0) (146 . 0.0)`, and a viewport returns its angles `50`/`51` in radians, 2D points `10`..`15` in `tblsearch`/`tblnext` (3D in `entget`), and ends with `(65 . 1) (110 0.0 0.0 0.0) (111 1.0 0.0 0.0) (112 0.0 1.0 0.0) (79 . 0) (146 . 0.0)` without `60`/`61`/`63`. An unknown table in `tblsearch` or `tblnext` is
`AutoCAD rejected function: invalid table function argument(s): "FOO" "x"` (with the default `nil` shown for one-argument `tblnext`), whereas `tblobjname` returns `nil` for an unknown table name after checking both arguments are strings. `(tblnext table [rewind])` walks the records in
the order of the table, from the first when `rewind` is `T`; for `LTYPE` it leaves out `ByBlock` and `ByLayer` (which `tblsearch`
still finds, and `(tblsearch "LTYPE" "ByLayer" T)` leaves the walk at `nil`), and for `VPORT` it leaves out `*Active` (which `tblsearch` still finds). `(tblobjname table name)` is the record's entity name (including `*Model_Space` and `*Paper_Space` for `BLOCK`, even though `tblsearch` returns `nil` for them), and `entget` of it gives the whole record.

At an annotation scale other than the one an annotative TEXT, ATTRIB, ATTDEF, MTEXT, INSERT or multileader was made at,
`entget` lists what that scale shows (the points, rotation and justification, and the height and width at that scale) and
`entmod` changes that scale's alone, as AutoCAD 2021 does: a text 25 high at 1:10 lists `40` as 5 at 1:2, and given 7
there it is 35 high at 1:10. A list given back unchanged writes nothing. The property functions read and write the same
scale.

### Property values

`getpropertyvalue`, `setpropertyvalue`, `ispropertyreadonly` and `dumpallproperties` are there without `(vl-load-com)`;
`(arxload "AcApp.crx")` answers with the name given. A property is named as AutoCAD names it, in any case:

```text
Command: (getpropertyvalue (entlast) "radius")
5.0
Command: (setpropertyvalue (entlast) "Radius" 7.0)
Command: (getpropertyvalue (tblobjname "LAYER" "0") "Name")
"0"
```

Every failure is `ADS request error`: a name the object has not, a value of the wrong kind or out of range, a read-only
property, and an object on a locked layer. The properties of an erased object are read, as in AutoCAD 2021 (an erased line
10 long still reads a `Length` of 10), and written: `entdel` brings the object back as written, and U takes the write back
(one erased by a command takes the write to no end). A layer takes a `Color` of -1 to -255, and is off; a `LineWeight` of
nil or T is ByLayer and of a point 0.00 mm; a table takes a number for `Rotation` and stays as it lies; `ScaleFactors` of
1e300 on a reference with attributes are written and its attributes left where they stand. A layer's `Name` with a `|`
and `Annotative` of a LEADER, which AutoCAD takes, are refused. Points are
in the world, a polyline's vertex in the polyline's plane. A turn set is kept within a whole one (7 is read back as 0.7168),
and a negative width of an MTEXT is 0. A TEXT given another `Justify` stays where it stands, held by the point it was
held by (one left, aligned or fitted by its first point), as AutoCAD 2021's property does and `vla-put-Alignment` does
not. Typed at the Command prompt, one U takes back the calls made since the last command
together with it, as after `entmod`. Of several name and value pairs AutoCAD 2021 takes the first alone, and so
does the presenter. The tables cover LINE, CIRCLE, ARC, ELLIPSE, SPLINE, POINT, LWPOLYLINE (with `Vertices`), TEXT,
ATTDEF, ATTRIB, MTEXT, INSERT (with its attributes by tag), dimensions, HATCH, LEADER, multileaders, REGION (`Area`, `Normal`, `Perimeter`, `TrimmedArea`, all read only), tables (`Rows`,
`Columns`, `Cells` and the breaks), 3D solids, viewports, layers, text styles, linetypes and dimension styles. `dumpallproperties` prints as AutoCAD
does, but lists only what the presenter has.

A table's breaks are `BreakEnabled`, `BreakFlowDirection` (1 right, 2 down, 4 left), `BreakOptions`, `BreakSpacing`,
`RepeatTopLabels`, `RepeatBottomLabels`, `AllowManualPositions`, `AllowManualHeights` and `TableBreakHeight`;
`(setpropertyvalue e "TableBreakHeight" 40.0)` breaks a table's pieces at 40. ActiveX has them as `BreaksEnabled`,
`TableBreakFlowDirection`, `TableBreakHeight`, `BreakSpacing`, the same four flags, `GetBreakHeight` and
`SetBreakHeight`. A 3D solid that is still a primitive has `SolidType` (read only), `SolidPosition`, the sizes of its
kind (`Length`, `Width`, `Height`, `Radius`, `BaseRadius`, `TopRadius`, `TorusRadius`, `TubeRadius`, `Sides`),
`ShowHistory` and `RecordHistory`, and every 3D solid `IsPrimitive`: `(setpropertyvalue e "Height" 40.0)` makes a box 40
high where it stands. An elliptical cylinder or cone shows no radius.

A value the drawing cannot hold is refused by the library before anything is written, and the refusal costs that call
alone: what a routine did before it stays and what it does after is done, whether the call is `setpropertyvalue`,
`vla-put-...`, `entmod` or `setvar`. Such are a line break in a text style's `FileName`, a linetype's `Comments` or
`DIMPOST` (AutoCAD 2021 takes them), and flags of a STYLE the library does not hold. Each refusal is written to the log.

Settable, as AutoCAD 2021 sets them: `Annotative` of words, hatches, attribute definitions, multileaders and dimensions
(the record keeps its height; a block reference's is read only); the `Normal` of a line, a point, a polyline, words, a
block reference and a hatch, the other numbers staying as they are (a circle, an arc and an ellipse refuse it); the flags
of an attribute definition and its `Tag`, kept as typed ("A b c"); `FlowDirection` of an MTEXT (1, 3 or 5); the
`Elevation` of a hatch; a multileader's `MText/Contents`, `ScaleFactor` and `TextLocation`; a text style's `Name`,
`FileName`, `TextSize`, `XScale` (0.01 to 100), `ObliquingAngle`, `PriorSize` and `FlagBits`; a linetype's `Name`,
`Comments` and `PatternLength`; a dimension style's `Name` and variables (the record is changed, the header
variables are not; the variables that name a block, a linetype or the text style are read only, and Standard is not
renamed). A dimension's `TextPosition` takes its dimension line along where `DIMTMOVE` is 0 (rotated and aligned),
and `DimLinePoint` is kept on the second extension line: (0, 545) under the line from (0, 500) to (100, 500) reads (100,
545). Also: a text style's `BigFontFileName`, `IsShapeFile`, `IsVertical` and `Annotative`; a layer's `LineWeight` of -1
(ByLayer) and -2 (ByBlock), which the Layer manager does not offer; a linetype's `IsScaledToFit`; a multileader's
`ExtendLeaderToText` and its words' `MText/TextHeight` (above 0), `MText/Width` (below 0 read back as 0),
`MText/LineSpacingFactor` (0.25 to 4), `MText/LineSpaceDistance` (that factor of five thirds of the height),
`MText/LineSpacingStyle` (1 or 2) and `MText/BackgroundFill`; a 3DFACE's `VisibilityEdge1` to `4`; a table's `Position`,
`Direction`, `TableStyle`, `Width` and `Height`, the columns and rows scaled in proportion and none below what its words
need (columns of 5, 5 and 15 given a width of 60 are 12, 12 and 36). A table's `FlowDirection` and a multileader's
`MText/FlowDirection` are read only here. A column or row of a table is set and read as AutoCAD 2021 does through these
functions: `"Columns" 1 "Width"` sets column 1 and every column after it, and reads the width of the last column, whatever
the number (columns 10 wide, column 1 given 5, are 10, 5, 5 and 5, and `"Columns" 0 "Width"` reads 5); `"Rows"` the same
with heights. Values AutoCAD takes are taken: a `LinetypeScale` of 0, a `Transparency` outside -2 to 90 as 100 (fully
transparent), a true colour "300,1,1" as 44,1,1, and a negative vertex width as it is.

A linetype's `NumDashes`, the words of table cells and leaders' `Annotative` are not set here, where AutoCAD 2021 sets
some of them. A `FlagBits` other than
0, 2, 4 and 6 is refused, and so is a `PriorSize` of 0. An `ObliquingAngle` of -0.3 reads 5.9832, as in AutoCAD.

### Extended data

`(regapp "APP")` registers an application name in the table of applications and gives the name; it gives `nil` where the table has
the name already (letters of either case the same, and `"ACAD"` is there), where the name is empty, and where it has one of the characters
`< > / \ " : ; ? * | ,` and `=` or a backtick in it. `(regapp "has space")` is registered. `(xdroom e)` is how many of the 16 383 bytes of
extended data an object can still take, for an entity, a record of a table and an object of the OBJECTS section alike, and
`nil` for a name that names nothing (resolving handles against the current document after `UNDO`). `(xdsize list)` counts the bytes a list would take, accepting both bare `(("APP" ...))` and the `(-3 ("APP" ...))` form returned by `(assoc -3 (entget e '("*")))`:

```text
Command: (regapp "GHAPP")
"GHAPP"
Command: (xdsize '(("GHAPP" (1000 . "abc"))))
12
Command: (entmod (append (entget e) '((-3 ("GHAPP" (1000 . "abc"))))))
Command: (xdroom e)
16371
```

AutoCAD counts 3 bytes for an application that has data, then for each group its code and value: a text 3 and two for each
letter (`"café"` is 11, letters beyond ASCII and all), a brace `{` or `}` 2, a layer's name 3, binary data 2 and a byte for each
two digits, a handle 9, a point, position, displacement or direction 25, a real, distance or scale 9, an integer 3 and a long
5; an application with no data takes none, and when the same application appears more than once (either as separate entries or via nested `1001` groups) its last occurrence stands. `xdsize` counts nested `1001` segments (returning `nil` if any nested application is not registered, and `3` bytes for a non-trailing empty segment), counts unescaped text characters just as `xdroom` does (`"a\nb"` and `"a^b"` both use `12` bytes), and gives `nil` for an
application that is not registered or a layer that is not in the drawing, and `; error: bad xdata list: ...` with the list for
a list that is none of extended data (a group of another code, a value of the wrong kind, a point of four numbers) and
`; error: invalid character in 1004 group` for binary data of other digits than hexadecimal. Group `1070` integers are narrowed to signed 16-bit values (`100000` stores as `-31072`).

`entmod` and `entmake` take a group `-3` as AutoCAD does. An application that is not registered writes `Invalid application
name in 1001 group` (no line break) and gives `nil`, and a layer name in `1003` that is not in the drawing writes
`Invalid layer name in 1003 group` and gives `nil`; an `entmake` of either makes nothing. Extended data over 16 383 bytes
writes `Too much extended object data - ignored` and gives `nil`; a group `1000` string longer than 255 characters gives
`nil`; a group `1004` binary chunk longer than 127 bytes writes `Binary data chunk length > 127 was ignored.` and keeps up
to 255 bytes (refusing chunks over 255 bytes cleanly with `nil` instead of crashing). Group `1005` stores `"0"` for
empty, zero or non-hex strings and rejects missing non-zero handles with `nil`; odd-length hexadecimal in group `1004`
drops its trailing nibble and uppercases (`"ABC"` stores as `"AB"`). A group that is not extended data of its
kind (a text of 1000 given a number, an integer of 1070 given a real) is `; error: bad DXF group: (-3 ...)` with the whole group;
a code of no meaning, 1099, writes `Unrecognized field type` and gives `nil`, a group `1002` string other than exact `"{"` or
`"}"` writes `Unrecognized control type` and gives `nil`, and a brace opened and not shut, or shut and not
opened, writes `Improper nesting in application data.` and gives `nil`. Repeating the same application name (letters of either
case the same, across entries, via a nested `1001` group, or across multiple `-3` groups) gives `nil`, while a nested `1001`
naming a distinct registered application switches to that application. A group `-3` changes the applications it names and no
others: the data written is put first among an entity's (`entget` with `'("*")` lists the application written last first), an
application given with no data after its name loses what it had, and a point given with two numbers, or whole numbers, is kept
with three reals. With two groups `-3` naming different applications in one list the applications of the last are written and
those of every one lose their data. `entget`'s second argument is a list of names: `(entget e '(5))` is `; error: not a string in the list: 5` and
`(entget e "APP")` `; error: bad list (or tail): "APP"`.

### Dictionaries and XRECORDs

`(namedobjdict)` is the name of the drawing's root dictionary, which names every other. `(entget d)` of a dictionary lists
`(280 . 0) (281 . 1)` and then each entry as `(3 . "name") (350 . ename)`, by `360` where the dictionary owns its entries hard
(`(280 . 1)`, as an extension dictionary does); the root's owner is the name `0`. The entries stand ordered by their names in
lower case (`"10"` before `"9"`, `"_x"` before `"Alpha"`), and a name is found in letters of either case.

| Form | What it does |
|---|---|
| `(dictsearch dict name [setnext])` | the list `entget` gives for the object of the entry; `nil` for none, or for a name that is no dictionary. With `setnext` the walk goes on after this entry |
| `(dictnext dict [rewind])` | the same for the next entry, each dictionary keeping its own cursor on the last returned entry across inserts, removals and renames (removing the current entry ends the walk); `nil` past the last; a second argument that is not `nil` starts again |
| `(dictadd dict name object)` | adds an entry, gives the name of the object; `nil` for a name the dictionary has, a name it refuses, an entity, or the dictionary itself |
| `(dictremove dict name)` | takes the entry out and gives the name of the object, which is not erased and keeps its owner |
| `(dictrename dict old new)` | gives the new name; `nil` for no entry of the old name, the same name, a name another entry has or one a dictionary refuses |

A name a dictionary takes is not empty, has no space at either end, none of the characters `< > / \ " : ; ? | ,` and `=` or a backtick, and a `*` only as
its first letter. An object added that has no owner takes the dictionary as its owner and its reactor; one with an owner keeps it.
`(entdel x)` of an object a dictionary holds erases it and its entry; of one no dictionary holds it gives the name and leaves it,
and of the root dictionary `nil`. As AutoCAD 2021, it is `nil` too, and the object stays, for a layout, a plot style
(`ACDBPLACEHOLDER`), a visual style, the materials ByBlock, ByLayer and Global and the dictionaries `ACAD_GROUP`, `ACAD_LAYOUT`, `ACAD_MATERIAL`,
`ACAD_MLINESTYLE`, `ACAD_PLOTSETTINGS`, `ACAD_PLOTSTYLENAME`, `ACAD_SCALELIST` and `ACAD_VISUALSTYLE`; a group, a style, a material
of your own, an XRECORD and any other dictionary are erased.

`(entmakex list)` makes what `entmake` makes and gives the name of it: an entity (the last of the space), the record of a table, an
XRECORD or a DICTIONARY, which `entmake` makes too and gives the list of. An object made has no owner: `(entget x)` lists
`(330 . <Entity name: 0>)`, and it is in the drawing, found by `handent`, until a dictionary takes it.
The list of an XRECORD or a DICTIONARY needs its subclass marker, `(100 . "AcDbXrecord")` or `(100 . "AcDbDictionary")`, or the
answer is `nil`; an XRECORD lists `(280 . 1)` ahead of its data, or takes a first `280` of the list for it, and its data is
the groups of the codes 1 to 369 and the like with the value of their kind: a point has three coordinates, a real is a real, and
a group of 60 to 79 or 270 to 289 is a short whole number (`(71 . 100000)` is `-31072`). A group of another kind is
`; error: bad DXF group: (70 . "x")` with the group; a second marker, a `0` or a `999` makes `nil`. A DICTIONARY made with entries
(`(3 . "k") (350 . ename)`) lists them by name and takes their objects for its own. For multi-step creations (`POLYLINE`,
`INSERT` with `66=1`, `BLOCK`, and entities queued inside a pending `BLOCK`), `entmakex` opens or advances the pending
state and returns `<Entity name: 0>`, returns the `SEQEND` entity name when finishing a complex entity in a space, and
completes the block while returning `nil` on `ENDBLK` (matching AutoCAD 2021).

`entmake` and `entmakex` make these objects too, each with its marker, as AutoCAD 2021 does; `dictadd` puts one in its
dictionary. A new drawing of OpenCAD2D has no `ACAD_MLINESTYLE` or `ACAD_MATERIAL` dictionary yet; a routine makes it with
`(dictadd (namedobjdict) "ACAD_MATERIAL" (entmakex '((0 . "DICTIONARY") (100 . "AcDbDictionary"))))`.
As in AutoCAD 2021, `dictadd` and `dictrename` give a material the key as its name (`1`), and give a multiline style put in
`ACAD_MLINESTYLE` the key in capitals (`2`), which is what MLINE then knows it by.

| Object (marker) | The list needs | What it gets when the list leaves it out |
|---|---|---|
| `SCALE` (`AcDbScale`) | `70`, `300`, `140`, `141`, `290`, all five | none; `290` is kept as 0 or 1 |
| `DICTIONARYVAR` (`DictionaryVariables`) | nothing more | `280` 0; no `1` |
| `MLINESTYLE` (`AcDbMlineStyle`) | nothing more | `2` and `3` empty, `70` 0, `62` 256, `51` and `52` 90 degrees; `71` elements (`49`), each `62` 0 and `6` Continuous (an unloaded linetype too) |
| `PLOTSETTINGS` (`AcDbPlotSettings`) | nothing more; a group a page setup does not have (`6`, `90`) makes nothing | every other group of a page setup: `2` `none_device` (AutoCAD puts the system's printer), `142` and `143` 1.0, `70` 688, `74` 5, `75` 16, `147` 1.0, `77` 2, `78` 300, the rest 0 or empty. Values are kept as given, but of `70` the bits of 32511, and a `142` of 0 is 1 |
| `DBCOLOR` (`AcDbColor`) | nothing more | `62` 256. The list is read in order: a `62` sets the index, a `420` after it the true colour and its nearest index, a `430` with a `$` after that the book's name; a `420` or `430` elsewhere is left out |
| `FIELD` (`AcDbField`) | nothing more; a value of text (`90` 4 after the `7`) or none | `1` and `2` empty, `90` 0, `97` 0, `91` 63, `92` 0, `94` 0, `95` 1, `96` 0, `300` empty and an empty value `ACFD_FIELD_VALUE`. Another data type, child fields (`360`) or objects (`331`) are `nil` here |
| `SORTENTSTABLE` (`AcDbSortentsTable`) | nothing more | it lists the block its `330` names with that block's own pairs, whatever pairs the list gives; with no `330`, `(330 . 0)` alone |
| `LAYOUT` (`AcDbPlotSettings`, then `AcDbLayout`) | both markers | the page setup's groups as `PLOTSETTINGS` has them, then `1` empty, `70` 1, `71` -1, `10` 0, `11` 12 by 9, `146` 0, the UCS the world's, `76` 0 and the block record `330` 0. Another group is `nil` |
| `VISUALSTYLE` (`AcDbVisualStyle`) | nothing more; only `2` and `70` | `2` empty, `70` 7, and AutoCAD's 122 groups of a new style |
| `IDBUFFER` (`AcDbIdBuffer`) | nothing more; only `330` | none |
| `LAYER_FILTER` (`AcDbFilter`, then `AcDbLayerFilter`) | both markers; only `8` | none |
| `GROUP` (`AcDbGroup`) | `340` members that are entities | `70` 0 (its first two bits are kept), `71` 1 (0 or 1); the members get the group as a reactor |
| `MATERIAL` (`AcDbMaterial`) | `1`, its name | every other group of a new material |
| `IMAGEDEF` (`AcDbRasterImageDef`) | nothing more | `90` 0, `1` empty, `10` 1 by 1, `11` 0 by 0, `280` and `281` 0. AutoCAD also reads the pixels of a file it finds; here the list's are kept |
| `MLEADERSTYLE` (`AcDbMLeaderStyle`) | nothing more | every other group of a new style (`42` 0.4, `43` 2.0, `44` 0.18, no text style `342` or linetype `340`). A description (`3`) sets `295` to 1; a colour (`91`, `93`, `94`) that is no raw colour is left out |
| `TABLESTYLE` (`AcDbTableStyle`) | nothing more; a first `280`, the version, is 0 | the style's groups and three cells (data, title, header), each begun by its text style (`7`): a cell group before the first `7`, or of a fourth cell, is left out. A description (`3`), a margin (`40`, `41`) or a `70` of 1 sets 8 in the `71` before it. A fill colour (`63`) turns the fill on (`283`), and a true colour (`420` to `427`) gives its colour the nearest index, where it stands right after that colour |

The angles `51` and `52` of a multiline style are radians in `entget`, `entmake` and `entmod`, from 10 to 170 degrees (`nil`
outside), and degrees in the file. Its elements are listed from the highest offset down, a later one first among equal
offsets. A material's map source (`72`, `77`, `171`, `175`, `179`, `273`) is 0 or 1 here (`nil` otherwise; AutoCAD takes 2 in
memory). `dictadd` puts a page setup in `ACAD_PLOTSETTINGS`, where PAGESETUP and PLOT list it, and a book colour in
`ACAD_COLOR`; a new drawing has both dictionaries, as AutoCAD's has (one opened from a file without them has none until
something makes it), and a DBCOLOR is kept but no entity is coloured by it. ACDBPLACEHOLDER, which AutoCAD 2021 does
not make, is `nil`.

A LAYOUT made this way has no paper space block: `-LAYOUT` does not list it and cannot make it current, and AutoCAD 2021,
opening the file, leaves it out of `ACAD_LAYOUT`, as it does its own; make a layout to draw on with the LAYOUT command. A
VISUALSTYLE is in the file, and a new drawing of OpenCAD2D has no `ACAD_VISUALSTYLE` dictionary yet. An IDBUFFER and a
LAYER_FILTER are kept by a DXF; a DWG does not hold them yet.

A routine copies a style as in AutoCAD: `(setq s (dictsearch styles "Standard"))`, the groups `-1`, `5`, `102` and `330` taken
out or left in, some of them changed, `(dictadd styles "Mine" (entmakex s))`, where `styles` is the name of
`ACAD_MLEADERSTYLE` or `ACAD_TABLESTYLE`.

`entmake` and `entmakex` make these entities too, from the list `entget` gives, so the usual copy, `(entmake (entget x))`,
works for them. Each needs `(100 . "AcDbEntity")` and its own marker, and the answer is `nil`, with the drawing as it was,
where the list lacks what is in the second column.

| Entity (marker) | The list needs | What it gets when the list leaves it out |
|---|---|---|
| `MLINE` (`AcDbMline`) | the style, by `340` or by its name (`2`); a drawing with none gets STANDARD. With vertices, `72` their count, `73` that of the elements (1 or more), and for each vertex `11`, `12`, `13` and per element `74` with as many `41`, then `75` with as many `42` | `2` STANDARD, `40` 1.0, `70` to `73` 0, `10` and `210` 0 0 0; a `75` left out is 0. The name follows the style of the `340`. Where the counts do not fit, `nil`: AutoCAD reads what is not there, or crashes |
| `WIPEOUT` (`AcDbWipeout`) | a boundary (`71` 1 with two corners `14`, or 2 with three) | `13` 1 by 1, `70` 7, `281` and `282` 50, `91` the count of its corners; the groups are read in any order. AutoCAD makes one with no boundary too, and crashes opening the file it saves it in |
| `TOLERANCE` (`AcDbFcf`) | nothing more | `3` the current dimension style (also for a style the drawing lacks), `1` empty, `210` 0 0 1, `11` 1 0 0; a direction (`11`) is given a length of one |
| `IMAGE` (`AcDbRasterImage`) | a boundary as a WIPEOUT's, or pixels (`13`, or those of its definition, `340`) | as a WIPEOUT but `13` 0 by 0; without a boundary, the rectangle of all the pixels (`71` 1). An image with a definition gets an IMAGEDEF_REACTOR of its own |
| `MULTILEADER` (`AcDbMLeader`) | the content, `(300 . "CONTEXT_DATA{")`, with every bracket (`300` to `305`) closed, and the words (`304`) or the block (`296`) it says it has | the groups of the content, the leaders and the entity, the current MLEADERSTYLE (`340`) among them |
| `ACAD_TABLE` (`AcDbBlockReference`) | `10`, `(100 . "AcDbTable")`, and as many `141`, `142` and `171` as the rows (`91`), the columns (`92`) and the cells | the table's groups, the current table style (`342`) among them; a list that names no block of its own gets the groups of the block reference too, and is drawn. A copy gets a table block of its own |
| `REGION` (`AcDbModelerGeometry`) | `70`, which is 1, and the lines of its solid (`1`), complete: as many records as the first line says, each naming the ones it needs, of a modeler no newer than AutoCAD 2021's | none; `290` and `2`, which say the solid is in the data store of the drawing it was in, are left out. `entget` lists the lines of a region of a drawing of AC1027 or later too. `entmod` gives it other lines on the same terms, and passes over lines given without the marker |
| `BODY`, `3DSOLID` (`AcDbModelerGeometry`) | as `REGION`; a `3DSOLID` list with the marker `AcDb3dSolid` needs a `350` too, whatever it holds (AutoCAD also wants the `2`, which a solid of a drawing of R2007 or R2010 does not list here), and a `BODY` with it is `nil` | none; the `290`, `2` and `350` of the drawing it was in are left out (the copy lists `350 . <Entity name: 0>`). `entget` lists the lines in a drawing of AC1027 or later |

`entmake` and `entmakex` make an `ARC_DIMENSION` and a `LARGE_RADIAL_DIMENSION` too, and draw their pictures, from the list
`entget` gives or from the points alone: `(100 . "AcDbEntity")`, `(100 . "AcDbDimension")`, `10`, `70`, then
`(100 . "AcDbArcDimension")` or `(100 . "AcDbRadialDimensionLarge")` with `13`, `14` and `15`. Without those markers the answer
is `nil`.

Where a group holds a 32-bit integer (`90` to `99`, `420` to `429`, `440` to `459`), `entmake` and `entmod` take a real and cut it
towards nought, as AutoCAD 2021 does: `(420 . 100.7)` is 100, and a number no 32-bit integer holds is 0. A real for a 16-bit
integer, `(62 . 2.0)`, is `bad DXF group`.
Of a colour (`420` to `429`) the low 24 bits are kept: `(420 . -5)` is `16777211` and `(420 . 16777216)` is `0`. An
LWPOLYLINE given a negative number of vertices (`90`) gives `nil`, to `entmake` and to `entmod`: AutoCAD never finishes
opening such a file. Of the `70` given to `entmake` for a jogged radius dimension only the bit of words put by hand (128)
is taken.

`entmod` of an MLINE answers `nil`, and leaves it as it was, where the elements do not fit the counts of vertices (`72`) and
elements (`73`, `74`, `75`). AutoCAD 2021 reads past such a list, or crashes. `entmod` of a table whose list lacks its style
(`342`) keeps the style. `entget` lists no proxy graphics (`92` or `160`, and `310`), as AutoCAD 2021 lists none.

The words of a text are written to the drawing in the caret form of a DXF, as AutoCAD 2021 writes them: a line break as `^J`, a tab as
`^I`, any other control character as the caret and the letter 64 above it, and a literal caret as `^` and a space, so that a string of
`a`, a line break and `b` is `a^Jb` in the file; `entget` gives the characters back. The groups that hold words are group 1 of a TEXT
and a TOLERANCE, groups 1 and 2 of an ATTRIB, groups 1, 2 and 3 of an ATTDEF, groups 1 and 3 of an MTEXT, group 304 of a MULTILEADER,
groups 1, 3 and 300 to 309 of an XRECORD, and the strings of group 1000 of
extended data. Groups 1 and 3 of other records hold names and paths (an IMAGEDEF's file, a DIMENSION's style, a font file) and are kept
as they are, a `^` in a path staying one. A name or another string group with a control character makes `entmake`, `entmakex` and
`entmod` give `nil`, and so does a real that is infinite or not a number (including `LTYPE` dash lengths whose sum overflows),
in an XRECORD or in extended data too. This is OpenCAD2D's DXF-safety rule and departs from AutoCAD 2021, which accepts
control characters in `STYLE` font paths, `LTYPE` descriptions and `DICTIONARY` entry names (and overflowing `LTYPE` dash
sums) in memory. A layer name the
drawing refuses (`"A<B>C"`) or a colour outside 0 to 256 gives `nil` too, a lineweight (`370`) that is not a standard one is stored as
`-3`, and `entmake` or `entmod` of a CIRCLE with a negative radius writes `Invalid circle radius (-5.0000) defaulted to 1.0000.` and
makes radius 1, an ARC the same with `Invalid arc radius (-5.0000) defaulted to 1.0000.`; a radius of 0 is kept with no message.

`entmod` of an XRECORD adds the groups after its `(100 . "AcDbXrecord")` to its data, as AutoCAD 2021 does, and never replaces or
removes any: `(entmod (subst (cons 1 "b") (assoc 1 r) r))` of a record of `(1 . "a") (70 . 5)` leaves `(1 . "a") (70 . 5) (1 . "b") (70 . 5)`,
a first `(280 . 0)` changes the flag in place, and a list of no `100` marker is `nil`. To replace the data a routine makes the record
again. `entmod` of a DICTIONARY gives `nil`, where AutoCAD replaces its entries by the list's (measured, and parked).

### Data kept in the drawing

`(vlax-ldata-put owner key data [private])` keeps data under a key and gives the data, `(vlax-ldata-get owner key [default])`
reads it (the default, `nil` if not given, where there is none), `(vlax-ldata-delete owner key)` gives `T` for a datum erased, and
`(vlax-ldata-list owner)` the data as `("key" . data)` pairs, the last entry of the dictionary first, a datum that is a list as
`("key" 1 2)`. `(vlax-ldata-test data)` is `T` for data that can be kept: whole numbers, reals, strings, symbols, entity names,
nil and lists of them, and `nil` for a selection set, a function, a variant or a safe array. The owner is a string, the name of a
dictionary in the root dictionary, which the first put makes, or an entity name or a VLA-OBJECT, whose extension dictionary the first
put makes (an entity, a record of a table, a dictionary, the root dictionary itself: its data is not among its entries). A key is
a string or a symbol, letters of either case the same; one an entry cannot be named by (empty, `bad<key`) gives the data back and keeps none.

```text
Command: (vlax-ldata-put "GHD1" "k1" '(1 2.5 "x"))
(1 2.5 "x")
Command: (vlax-ldata-get "GHD1" "k1")
(1 2.5 "x")
Command: (vlax-ldata-put e "ek1" 77)
77
Command: (vlax-ldata-list e)
(("ek1" . 77))
```

The data survives SAVE and OPEN as DXF or DWG: a datum is an XRECORD in the dictionary under its key, with the groups AutoCAD's
object holds: `(90 . -64512)`, `(91 . n)` the length of the text, `(92 . 0)` or `(92 . 1)` where the text names a real or an
entity, a group `40` for each real and `340` for each entity name, and in group `300` the text of the datum as `prin1`
prints it, `(&VLO-R . 0)` standing for the first real and `(&VLO-E . 0)` for the first entity name. AutoCAD's object is of a class
of its own, `VLO-VL_U`, which the DWG writer does not write; the XRECORD is what the presenter writes in its place, so that a
drawing saved here keeps its data here, and one saved by AutoCAD with the data in it shows the data to AutoCAD only. A selection
set is held for the session per stored record (so `U` restores an earlier selection set or `nil` cleanly) and not kept in the drawing. A function is `; error: Visual LISP: Illegal import/export object`, a
dictionary name that cannot be made or an erased entity passed to `vlax-ldata-put` is `; error: can't create dictionary: ...` (while `get`, `delete` and `list` return the default value or `nil` for invalid or non-dictionary names and erased entities), and `get`, `delete`, `list` and `test` take
one argument more than their documentation names, as AutoCAD's do.

## System variables

`(getvar name)` takes a string or a symbol, in any case, and gives the value: an integer, a real (angles in radians), a
string, or a point as a list of reals (three for LASTPOINT, UCSORG and VIEWCTR). A name the presenter has no variable of gives
`nil`: the ones AutoCAD has and the presenter lacks. `(getvar 5)` is `bad argument type: (or stringp symbolp): 5`.

`(setvar name value)` takes the value by the variable's own rules, as SETVAR does, and gives the value as it was given:
`(setvar "TEXTSIZE" 3)` gives `3` and `(getvar "TEXTSIZE")` then `3.0`. A value refused is the error `AutoCAD variable
setting rejected: "NAME" <value>`, for an unknown name, a read-only variable, a wrong kind, an out-of-range number or a
layer that is not there:

```text
Command: (setvar "LUPREC" 99)
; error: AutoCAD variable setting rejected: "LUPREC" 99
Command: (setvar "ACADVER" "x")
; error: AutoCAD variable setting rejected: "ACADVER" "x"
```

Variables added for routines:

| Variable | Value |
|---|---|
| `PRODUCT` | `"OpenCAD2D"`, read-only. AutoCAD gives `"AutoCAD"`, so `(= (getvar "PRODUCT") "AutoCAD")` tells a routine which program runs it |
| `PROGRAM` | `"acad"`, read-only (as in AutoCAD 2021, so routines that test `PROGRAM` take AutoCAD's path) |
| `PLATFORM` | `"Microsoft Windows NT Version 6.2 (x64)"`, read-only (as in AutoCAD 2021) |
| `ACADVER` | `"24.0"`, read-only: the AutoCAD version whose behaviour the presenter follows, so a routine that checks the version takes AutoCAD 2021's path |
| `ERRNO` | `0` to `32767` in `SETVAR` (`-32768` to `32767` in AutoLISP `setvar`), 0 at first, kept for the session without undo |
| `OSMODE` (headless) | `0` to `32767`, `0` at first (no running object snap, so typed points stay exact), registered automatically when a session has no window (replaced by the window's own `OSMODE` when hosted in WPF) |
| `OSNAPCOORD`, `OSOPTIONS` | `OSNAPCOORD` (`0`–`2`, default `2`) controls running object snap priority over scripted/typed coordinates; `OSOPTIONS` (`0`–`7`, default `3`) suppresses hatch-line snapping when bit `1` is set and the origin ends of dimension extension lines when bit `4` is; both undone by `U` |
| `PICKSTYLE` | `0` to `3` in `SETVAR`; AutoLISP `(setvar "PICKSTYLE" n)` accepts any integer without error and keeps the previous value when outside `0..3`, matching AutoCAD 2021 |
| `CMDACTIVE` | read-only: 1 while a command runs, 2 transparent, 4 a script |
| `CMDNAMES` | read-only: the name of the command running, `""` for none |
| `UCSXDIR`, `UCSYDIR` | read-only: the axes of the UCS |
| `LISPINIT` | `0` or `1`, 1 at first, undone by `U`, persisted in settings |
| `ACADLSPASDOC` | `0` or `1`, 0 at first (AutoCAD 2021: `(setvar "ACADLSPASDOC" 2)` is rejected), persisted in settings: 1 loads `acad.lsp` into every drawing that opens, 0 into the first only |
| `BLIPMODE`, `MENUECHO` | kept and without effect |
| `NOMUTT` | 0 or 1, kept for the session, 0 at first; with 1 and CMDECHO on, a routine's `command` writes [one line](#nomutt) and no prompts |
| every dimension variable | `DIMASZ`, `DIMTXSTY`, `DIMSAH`, `DIMBLK1` and the rest, as system variables of the drawing's header, typed alone or set with SETVAR with AutoCAD's prompts (`Enter new value for DIMSAH <OFF>:` takes ON or OFF); the name of an arrowhead (`DIMBLK`, `DIMBLK1`, `DIMBLK2`, `DIMLDRBLK`) is read without its underscore, `"_None"` as `"None"` and `"_DOT"` as `"Dot"`, a period is the default, `""` is refused and an unknown block writes `Block "nosuch" not defined` before the refusal |

## Geometry, units and the session

`(angle p1 p2)` is the angle of the line in the XY plane, `(angle '(0 0) '(1 1))` is `0.785398` and `(angle '(1 1) '(1 1))`
is `0.0`. `(distance p1 p2)` is three-dimensional when both points are, otherwise two-dimensional: `(distance '(0 0) '(1 2
2))` is `2.23607`. `(polar pt ang dist)` keeps the dimension and the Z of the point: `(polar '(1 1 3) (/ pi 2) 2)` is `(1.0
3.0 3.0)`, and `(polar '(0 0) pi 1)` is `(-1.0 1.22465e-16)` as AutoCAD writes it. `(inters a b c d [onseg])` takes
the segments by default, so `(inters '(0 0) '(1 0) '(5 -5) '(5 5))` is `nil` and with `nil` as the fifth argument the lines
meet at `(5.0 0.0)`; parallel lines and skew lines in space give `nil`, and two-dimensional points give a two-dimensional
point. A point of the wrong kind is `bad argument type: 2D/3D point: 5` for `(polar 5 0 1)`, and for `inters`, `distance`, `angle` and `cvunit`; a point with any coordinate above `1e99` in magnitude raises `invalid point`.

`(cvunit value from to)` converts a number or a 2D/3D point with a shared `acad.unt`-based table (also used by `CAL`):
lengths (`mm`, `cm`, `dm`, `m`, `km`, `micron`, `mil`, `in`/`inch`/`"`, `ft`/`foot`/`'`, `yd`/`yard`, `mi`/`mile`), angles
(`degree`, `radian`, `grad`, `circle`, `quadrant`), areas (`square <length>`, `sq_ft`, `sq_in`, `sq_inch`, `sq_mm`, `sq_m`,
`square_feet`, `square_inches`, `acre`, `hectare`), volumes (`cubic <length>`, `cu_ft`, `cu_in`, `cu_inch`, `cu_mm`,
`cubic_feet`, `cubic_yards`, `liter`, `gallon`, `cc`, `ml`), masses (`g`, `kg`, `lb`, `oz`, `ton`, `tonne`), times
(`sec`/`second`, `min`/`minute`, `hr`/`hour`, `day`, `week`, `year`) and temperatures (`kelvin`/`k`,
`celsius`/`centigrade`/`c`, `rankine`, `fahrenheit`). `(cvunit 1 "inch" "mm")` is `25.4`, `(cvunit 1 "sq_inch" "sq_mm")` is
`645.16`, `(cvunit 1 "square foot" "square inch")` is `144.0`, `(cvunit '(1 2) "inch" "mm")` is `(25.4 50.8)`, and a unit
that is unknown or does not match, `(cvunit 1 "inch" "gallon")`, is `nil`. Temperatures use AutoCAD's `acad.unt` factors
and offsets, so that `(cvunit 100 "celsius" "fahrenheit")` is `212.0` (211.9999999920584 to 15 places, the noise of
AutoCAD's constants, which are used as they are), `(cvunit 0 "kelvin" "fahrenheit")` is `-459.67`, and a temperature and a
length give `nil`.

`(cal expr)` evaluates a geometry calculator expression string in the current session (matching AutoCAD 2021's
`geomcal.arx`), reading and assigning AutoLISP variables and returning an integer, real or 3D point list; a calculator error
writes `Error:` and the reason and returns `nil`, and non-string or wrong-arity arguments return `nil`. Interactive picking
functions (`cur`, snap functions such as `end`, `rad`, `nor`, `mee`/`dee`/`vee`/`vee1`/`ille`) do not prompt for picks
from `(cal)` here; expressions such as `(cal "cur")` and `(cal "end")` write `Error:` / `No object picked.` and return `nil`.

`(trans pt from to [disp])` converts a point or a vector between systems: 0 is the WCS, 1 the UCS, 2 the DCS (the same as the
WCS here, since the presenter's views are in plan), 3 the paper space DCS, an entity name its ECS, or a 2D/3D extrusion vector as a list (a zero extrusion vector maps points to `(0.0 0.0 0.0)`; `+Z` of any length is the WCS, another extrusion vector up to
`1e-10` long is used as it is, not made a unit vector, and between two extrusion vectors within `1e-10` of each other the
point comes back unchanged, as in AutoCAD 2021; an invalid system raises `bad argument type: coordinate system specification`). With
`disp` not nil the origin is left out, so that a vector is converted. A two-dimensional point gives a three-dimensional one.
With the UCS moved to `10,10`:

```text
Command: (trans '(1 2 0) 0 1)
(-9.0 -8.0 0.0)
Command: (trans '(1 2 0) 1 0)
(11.0 12.0 0.0)
Command: (trans '(1 2 0) 1 0 T)
(1.0 2.0 0.0)
```

`(osnap pt modes)` gives the nearest snap of the modes, comma separated and with or without the `_` (`end`, `mid`, `cen`, `nod`,
`qua`, `int`, `ins`, `per`, `tan`, `nea`, `gce`/`gcen`/`gcenter`, `app`, `non`; `"geometric"` is not a valid prefix and returns `nil`), from any object whose visible geometry enters a square box of
`APERTURE` pixels around `pt` at the current view's scale (`APERTURE / PixelsPerUnit`, returning the snap point however far
from `pt` it lies, keeping the snapped entity's Z unless `OSNAPZ` is `1`, and honouring `OSOPTIONS` bit `1` for hatch lines), or `nil`. A session with no window registers `APERTURE` (1 to 50, 10 by default) and starts its 942 by
534 console view from the drawing's saved `*Active` VPORT centre and height (falling back to 10 units high about the origin
when none is saved), as AutoCAD 2021's console does, so `(osnap)` on an opened drawing uses the saved view scale without
zooming first (for example, with `*Active` VPORT at `(5000, 5000)` and height `1000`, `(osnap '(5050 5005) "_end")` returns
`(5000.0 5000.0 0.0)` and `(osnap '(5050 5030) "_end")` returns `nil`). For a LINE from `0,0` to `100,0` at `ZOOM Extents`,
`(osnap '(50 5) "_end")` is `nil` with `APERTURE 10` and `(0.0 0.0 0.0)` with `APERTURE 50`, hits with `APERTURE 10` after
`ZOOM 0.01x`, and misses with `APERTURE 50` after `ZOOM 100x`; for a LINE from `0,0` to `10,0` at the default view,
`(osnap '(1 0.1) "end")` is `(0.0 0.0 0.0)` and `(osnap '(4 0.1) "mid")` is `(5.0 0.0 0.0)`. A point whose aperture box
meets no geometry, or a mode that is no mode, gives `nil`.

`(alert text)` shows the text and gives `nil`: the window shows a message box with OK, titled OpenCAD2D and owned by the
window, and a session with no window writes the lines of the text on the command line. `(grtext [box text [hl]])` gives the
text, `nil` with no arguments, and has no effect. `(redraw [ename [mode]])` gives `nil`; `(redraw nil 3)` is `bad argument
type: lentityp nil`.

`(grdraw from to color [highlight])` draws one vector on the canvas, `(grvecs list [matrix])` a list of them, and `(grclear)`
is defined too; all three give `nil`. The points are in the current UCS, in millimetres, two or three coordinates. A colour is a
whole number: 1 to 255 are AutoCAD's colours, 7 is white on a dark background and black on a light one, and 0 or less, AutoCAD's
XOR colour, is drawn as 7 is. A `highlight` that is not 0 draws the vector dashed. The vectors are one pixel wide, over the
drawing and under the grips and the cursor, and stay until REDRAW, REDRAWALL, REGEN or `(redraw)` with no argument
takes them off; a zoom or a pan does not, and neither does `(grclear)`, which clears nothing in AutoCAD 2021 either (it calls the function obsolete, and the pixels of a `grdraw` were the same before and after it). A
session with no window keeps them and draws nothing. The list of `grvecs` is made of vectors, each two points, with a whole
number before one giving its colour and the colour of those after it, white where none is given:
`(grvecs '(1 (0 0) (10 10) 3 (5 5) (6 6)))`; a negative colour draws highlighted (dashed) in its absolute colour (`-1` is
highlighted red). The matrix is four rows of four numbers, each point moved by it (the last number of a
row is the shift, divided by the homogeneous weight of row 4 when non-zero) before it is taken as a point of the UCS: `'((2 0 0 5) (0 2 0 5) (0 0 2 0) (0 0 0 1))` takes `(0 0)` to `(5 5)`.
A point left with no end is `; error: grvecs missing endpoint`, a list that is none `bad argument type: consp nil`, a
matrix of three rows, or `nil`, `bad argument type: matrix: nil`, and an item that is neither a whole number nor a
point `bad argument type: 2D/3D point: 1.5` (in `grdraw`, a colour or highlight that is no whole number is
`bad argument type: fixnump: 1.5`; a `grvecs` matrix containing `NaN` or `Infinity` returns `nil` and draws nothing)
(AutoCAD 2021, probe g1; its console draws nothing and says `nil`, so the drawing of the canvas is the presenter's own,
tested against its colours).

### Layouts, dialogs and other programs

`(layoutlist)` gives the names of the layouts of the drawing but Model, in the order of their tabs: `("Layout1" "Second")` in a
drawing with those two tabs (the order is the documented one; the console has no `layoutlist` to measure it). `(initdia)` makes
the next command the routine starts run as one typed at the prompt: `(initdia) (command "_.SAVEAS")` shows the Save As dialog, which
a command a routine starts asks on the command line otherwise (see [Commands: command and
vl-cmdf](#commands-command-and-vl-cmdf)), and after it HATCH asks "Pick internal point", MTEXT writes in its editor and a
command that has a form for the command line, as LAYER has -LAYER, keeps its dialog. TEXT has no dialog and takes one line as
before. FILEDIA 0 still keeps a file on the command line, `(initdia 0)` takes the request back, it lasts for one command only,
and a routine that ends without running a command takes it back. It gives `nil`. `(acad_colordlg colour [flag])` shows the window's Select Color dialog on an index colour, 0 (ByBlock) to 256
(ByLayer), without the ByLayer and ByBlock buttons when the flag is `nil`, and gives the index chosen, or `nil` when the user
gives up, when no window shows the dialog (as AutoCAD's console, which has no dialogs) and for a colour outside 0 to 256; a true
colour picked in the dialog is not an index and gives `nil`. `(acad_truecolordlg colour [allowbylayer [layercolour]])` opens
the same dialog on `(62 . index)`, `(420 . rgb)` or `(430 . "name")` (a colour book name starts on ByLayer) and gives
`((62 . 5))` for an index, `((62 . 30) (420 . 16744448))` for a true colour with its nearest index, or `nil`; the third
argument is not shown. `(initcommandversion [version])` is taken and gives `nil`: no command here has a second version. A host that draws its own dialog handles the request
`"ACADCOLORDLG"` of [`CadCommandSession.UiRequested`](xref:OpenCAD2D.CadCommandSession), whose
[`CadUiRequestEventArgs.ColorDialog`](xref:OpenCAD2D.CadUiRequestEventArgs.ColorDialog) is a
[`CadColorDialogRequest`](xref:OpenCAD2D.CadColorDialogRequest), and puts the index in `Answer`. `(startapp program [file])`
starts a Windows program, with the file (or the arguments) after its name, and gives 33 where it started and `nil` where it did not
or where no window starts programs. AutoCAD 2021's console has none of these four functions (`; error: bad function:
INITDIA`), so what they give follows AutoCAD's reference and is not measured; the same holds for the values written here.

### grread

`(grread [track [allkeys [curtype]]])` waits for one key, one click or one move of the cursor and gives it as a list, which is how
the loops that draw with `grdraw` and `grvecs` follow the mouse. The wait shows no words and writes no line: the command line
shows nothing typed while it lasts, and each answer runs the routine's loop once.

| The list | What gave it |
|---|---|
| `(2 code)` | a key: the character's code for a printable one (`(2 65)` for A), 13 for Enter, 32 for Space, 8 for Backspace, 9 for Tab, 6 for F3 (AutoCAD's Ctrl-F), with `allkeys` 0 or 2 alike |
| `(3 (x y z))` | a click of the left button: the point under the cursor, in the current UCS, on the grid where SNAPMODE is on (`SNAPUNIT 10` gives `(40.0 30.0 0.0)` for a click at 41.7, 25.8), never on an object snap and never held by ortho; z is the current space's elevation (`ELEVATION` in model space, `PELEVATION` in paper space) |
| `(5 (x y z))` | a move of the cursor, only with `track` not nil or the bit 1 of `allkeys`; the point as for a click |
| `(25 x)` | a click of the right button with the default shortcut menu on (the bit 1 of SHORTCUTMENU, which 11 has): `x` is the cursor's column in device pixels; no menu opens and no Enter is made of it |
| `(11 0)`, then `(12 (x y z))` | a click of the right button with SHORTCUTMENU 0: two answers for the one click, the second at the next call, with the point as for a left click |

A move that comes before the routine has asked again takes the place of the one before it, so a loop slower than the mouse never
falls behind it: a loop that calls `grvecs` at each move took 19 ms for 1 000 moves headless. Keys and clicks are not dropped; they
wait their turn in the order they came. The middle button and the wheel pan and zoom as ever and give the routine nothing, and so
do Ctrl and Alt with a key, the arrow keys, Home, Delete and the function keys but F3, which keep their meaning in the window (the bit 2 of `allkeys` changes nothing, as in AutoCAD 2021's window). Esc ends the wait with
`Function cancelled`, which `vl-catch-all-apply` and `*error*` see as they see it at any get function. `allkeys` and `curtype`
must be whole numbers (`; error: bad argument type: fixnump: "a"`); their other bits are not used.

A host that has no window answers through the session: `Feed` with a text gives the keys of its characters, one for each call of
`grread`, then 13 (`abc` is `(2 97)`, `(2 98)`, `(2 99)`, `(2 13)`), and a point is a click. What is left over when the routine
stops reading is dropped.

Known differences from AutoCAD 2021's window, measured and left alone: its first `grread` of a loop gives an undocumented `(26 10)` before anything else; it gives no move until the drawing has been clicked once; and it gives a `(5 (x y z))` after each key and each click, which the presenter does not. A routine that skips what it does not know, as the usual loops do, runs the same on both.

## Strings, lists and files

Visual LISP's functions for lists, strings, files, the registry and the other open drawings, and the pick-first selection.
Their values, and the text of their errors, were measured in AutoCAD 2021's console, and the examples below are what the
presenter writes for them. Lists, strings, files and the registry exist in every interpreter; only `getfiled`, the
selection functions and the line typed at the command line come from a drawing.

### Lists

`(vl-sort list f)` gives a new list in the order `f` says: `f` is called with two items and answers non-nil when the first
comes before the second. The list given is not changed, and the sort is stable, so items `f` ranks alike keep the order they
had. As in AutoCAD, it also drops an integer or a symbol that repeats the one just before it in the result, and a real zero
that repeats a zero, where every other repeated real, and every string and list, stays:

```text
Command: (vl-sort '(3 1 2 3 1) '<)
(1 2 3)
Command: (vl-sort '(100.0 0.0 200.0 100.0 0.0 200.0) '<)
(0.0 100.0 100.0 200.0 200.0)
Command: (vl-sort '("b" "a" "c" "a") '<)
("a" "a" "b" "c")
Command: (vl-sort '((1 . "a") (2 . "b") (1 . "c") (2 . "d") (1 . "e")) '(lambda (a b) (< (car a) (car b))))
((1 . "a") (1 . "c") (1 . "e") (2 . "b") (2 . "d"))
```

`(vl-sort-i list f)` gives the positions of the items in that order, and drops nothing; of items that rank alike the last
one comes first: `(vl-sort-i '(3 1 2 3 1) '<)` is `(4 1 2 3 0)`, and for `'("b" "a" "c" "a")` it is `(3 1 0 2)`. Items the function
cannot compare are its error: `(vl-sort '(1 "a") '<)` is `; error: bad argument type for compare: "a" 1`. A list that is no
list is `bad argument type: listp 5`, and a function that is none is `bad function: NOSUCH`.

`vl-position` and `vl-remove` compare with the type: an integer with an integer, a real with a real exactly, a string in
its own case, a symbol by identity, a list item by item. So `(vl-position 3.0 '(1 2 3))` is `nil` where `member` takes `1.0`
for `1` and gives `(1 2)` for `(member 1.0 '(1 2))`, as in AutoCAD. `(vl-position 3 '(1 2 3 3))` is `2`, `(vl-remove 1.0 '(1 2
1.0 3))` is `(1 2 3)`, and `(vl-remove "a" '("a" "b" "A"))` is `("b" "A")`.

| Function | Gives | Example |
|---|---|---|
| `(vl-remove-if f list)` | the items `f` answers nil for | `(vl-remove-if 'minusp '(1 -2 3 -4))` is `(1 3)` |
| `(vl-remove-if-not f list)` | the items `f` answers non-nil for | `(vl-remove-if-not 'minusp '(1 -2 3 -4))` is `(-2 -4)` |
| `(vl-member-if f list)` | the tail from the first item `f` accepts, or `nil` | `(vl-member-if 'minusp '(1 -2 3))` is `(-2 3)` |
| `(vl-member-if-not f list)` | the tail from the first item `f` refuses | `(vl-member-if-not 'minusp '(-1 -2 3 4))` is `(3 4)` |
| `(vl-some f list ...)` | the first value of `f` that is not nil | `(vl-some '(lambda (x) (if (> x 1) (* x 10))) '(1 2 3))` is `20` |
| `(vl-every f list ...)` | `T` when `f` is non-nil for every item, else `nil` | `(vl-every 'numberp '(1 a))` is `nil` |
| `(vl-list* a b ... list)` | a list of the items, the last argument as its tail | `(vl-list* 1 2 3)` is `(1 2 . 3)`, `(vl-list* 1 '(2 3))` is `(1 2 3)` |
| `(vl-list-length list)` | the length, `nil` for a dotted list, `0` for `nil` | `(vl-list-length '(1 2 . 3))` is `nil` |

`vl-some` and `vl-every` take several lists and stop at the shortest: `(vl-every '= '(1 2) '(1 2 3))` is `T`. A list that is no
list is `bad argument type: listp 5`, and a dotted one is an error too: `(vl-position 1 '(0 . 1))` is `bad list: 1`.

### Strings and Unicode

Wherever one of these functions takes a string, a symbol stands for its name in capitals: `(vl-string-search "B" 'abc)` is
`1`, and any other value is `bad argument type: (or stringp symbolp): 1`. `vl-string->list` is the exception (as in AutoCAD
2021): it requires a string, so `(vl-string->list 'abc)` is `bad argument type: stringp ABC` and `(vl-string->list 1)` is
`bad argument type: stringp 1`. Positions count from 0.

| Function | Gives | Example |
|---|---|---|
| `(vl-string-search pattern string [start])` | where the pattern is first found from `start`, or `nil` | `(vl-string-search "cd" "abcdcd" 3)` is `4` |
| `(vl-string-subst new old string [start])` | the string with the first `old` from `start` replaced | `(vl-string-subst "X" "b" "abcb" 2)` is `"abcX"` |
| `(vl-string-position code string [start [from-end]])` | the position of the first character with that code at or after `start`, or of the last where `from-end` is not nil | `(vl-string-position 98 "abcb" 0 T)` is `3` |
| `(vl-string-mismatch s1 s2 [p1 [p2 [ignore-case]]])` | the length of the common start of the two from `p1` and `p2` | `(vl-string-mismatch "abcd" "ABcd" 0 0 T)` is `4` |
| `(vl-string-elt string i)` | the code of the character at `i` | `(vl-string-elt "abc" 1)` is `98` |
| `(vl-string-translate source target string)` | the string with the i-th character of `source` made the i-th of `target`, where `target` has one | `(vl-string-translate "abc" "AB" "aabbcc")` is `"AABBcc"` |
| `(vl-string-trim chars string)` | the string without those characters at both ends | `(vl-string-trim " " "  a b  ")` is `"a b"` |
| `vl-string-left-trim`, `vl-string-right-trim` | the same at one end | `(vl-string-left-trim "ab" "abbacab")` is `"cab"` |
| `(vl-string->list string)` | the codes of its characters | `(vl-string->list "abc")` is `(97 98 99)` |
| `(vl-list->string codes)` | the string of those codes | `(vl-list->string '(97 98 99))` is `"abc"` |

A search that starts past the end is `bad argument value: string position out of range 9`, one that starts below 0 is `bad
argument value: non-negative: -1`, and a start equal to the length finds nothing and gives `nil`. `(vl-string-elt "abc" 3)`
is `bad argument value: string position out of range 3`.

Strings are Unicode. `chr` gives the character of any code from 1 to 65535: `(strlen (chr 273))` is `1` and `(ascii (chr
273))` is `273`; a code of 65536 or more, or of 0 or less, gives `""`. (Before this stage `chr` gave `""` for 256 and up.)
`strlen`, `substr`, `ascii`, `vl-string-elt` and `vl-string-search` count UTF-16 units, and `strcase` changes the letters
beyond ASCII too, `(ascii (strcase (chr 273)))` is `272`. The seven characters of `\U+0111` stay seven characters, as in
AutoCAD: `(strlen "\U+0111x")` is `8` and `(ascii "\U+0111")` is `92`, the backslash. Only `vl-string->list` reads them as one
character, `(vl-string->list "\U+0111x")` is `(273 120)`. `vl-list->string` makes characters of the codes from 1 to 65535 and
leaves out the others: `(strlen (vl-list->string '(97 0 98)))` is `2`, and a code that is no integer is `bad char code in
list: 1.5`.

The escape becomes the character in two places, as in AutoCAD 2021 (measured with accoreconsole). What is **shown** does:
`princ`, `prin1`, `print`, `prompt`, `alert` and the message of `getpoint`, `getcorner`, `getdist`, `getangle`, `getorient`,
`getint`, `getreal`, `getstring`, `getkword` and `entsel`, on the command line, in the history and in the box of dynamic
input: `(getpoint "\nCh\U+1ECDn \U+0111i\U+1EC3m :")` asks `Chọn điểm :`. What a routine **hands to the drawing** does: the
text of an `entmake`, `entmod` or `command` TEXT or MTEXT, a layer or block name, extended data, and a name looked up with
`tblsearch` or `tblobjname`, so `(entmake '((0 . "TEXT") (10 0.0 0.0 0.0) (40 . 2.5) (1 . "a\U+0111b")))` holds the three
characters `a`, `đ`, `b` and `(strlen (cdr (assoc 1 (entget (entlast)))))` is `3`. The same escape typed at the prompt of
`TEXT` or `-LAYER` is the character too, but text typed to a get function (`(getstring)`) stays its seven characters. Exactly
four hex digits count, in either case, with `\U` or `\u`: `\U+01111` is `đ1` and `\U+1F600` is `ὠ0` (the digits `1F60`, then
a `0`); fewer digits or letters that are not hex (`\U+011`, `\U+ZZZZ`) read as `UU+011`, `UU+ZZZZ`; `\M+10111` is `M+10111`;
`\U+0000` ends a stored text.

### Files

`(open name mode [encoding])` gives a file value, `nil` for a file that cannot be opened (missing to read, a folder that is
missing, a file in use). The mode is `"r"`, `"w"` or `"a"`, in either case; any other text that starts with one of those
letters gives `nil` (`"rw"`) and any other is `; error: unknown open mode: "x"`. The encoding is `"utf8"` or `"utf8-bom"`, in
either case; any other is the same error with the encoding in it. `"w"` empties a file that exists. A name with no folder is
taken from the process's current folder, the one the presenter was started in, which is not the folder of the drawing.

```text
Command: (setq f (open "C:/work/notes.txt" "w"))
#<file "C:/work/notes.txt">
Command: (type f)
FILE
Command: (write-line "line one" f)
"line one"
Command: (write-line (strcat "caf" (chr 233)) f)
"café"
Command: (write-line (chr 273) f)
"đ"
Command: (close f)
nil
Command: !f
#<FILE internal>
```

A file prints as `#<file "name">`, the name as it was given, and as `#<FILE internal>` once it is closed. Two opens of one
file are two values that are not `eq`, and `(close f)` of a file already closed gives `nil` again.

**What is written.** Every `\n` becomes a carriage return and a line feed, so the three lines above are 25 bytes. A file is
written in the machine's ANSI code page unless it says otherwise, and a character the code page does not have is written as
`\U+` and four hex digits in capitals: the é is one byte, and the đ is the seven characters `\U+0111`. A string that holds
those seven characters is written as those seven in every encoding.

| Opened | Written as |
|---|---|
| `"w"` | ANSI, with `\U+XXXX` for what the code page lacks |
| `"a"` to a new or empty file, or one that is not valid UTF-8 | ANSI |
| `"a"` to a file that has text and is valid UTF-8, plain ASCII included | UTF-8 with no byte order mark: the file stays what it was |
| `"w"` or `"a"` with `"utf8"` | UTF-8 with no byte order mark: `caféđ` and its line end are 9 bytes, and a second `đ` appended makes 13 |
| `"w"` with `"utf8-bom"` | UTF-8 with a byte order mark: `x` and its line end are 6 bytes, and `"a"` after it adds no second mark (9 bytes with `y`) |

**What is read.** A file with a UTF-8 or UTF-16 byte order mark is read as that; one without is read as UTF-8 when the whole
of it is valid UTF-8, and otherwise in the ANSI code page. With `"utf8"` or `"utf8-bom"` a file is read as UTF-8, a byte
order mark is skipped, and each byte that is no valid UTF-8 becomes a `?`. A line ends at a carriage return and line feed, at
a line feed, or at a carriage return alone; the last line needs no end, and a line of 1 000 characters reads whole.

```text
Command: (setq f (open "C:/work/notes.txt" "r"))
#<file "C:/work/notes.txt">
Command: (read-line f)
"line one"
Command: (vl-string->list (read-line f))
(99 97 102 233)
Command: (setq s (read-line f))
"đ"
Command: (list (strlen s) (vl-string->list s))
(7 (273))
Command: (read-line f)
nil
```

`(read-line f)` gives `nil` at the end, again and again. `(read-char f)` gives the code of the next character, `10` for a
line end of any kind, and `nil` at the end. `(write-line string f)` gives the string, `(write-char code f)` the code (the two halves
of a character beyond plane 0, `(write-char 55357 f)` and `(write-char 56832 f)`, are written as the one character, as `write-line`
writes it, and a first half that nothing follows is written as the lone half when the file is closed), and
`princ`, `prin1` and `print` given a file as their last argument write there and nothing on the screen (`print` writes the
line end before and a space after, as it does on the screen). `(write-line "screen")` and `(write-char 66)`, with no file or
with `nil`, write on the screen.

**The line typed.** `(read-line)` and `(read-char)` with no file read what the user types at the command line, as AutoCAD's
console does. The prompt is empty, the line is taken whole with its spaces, and text that starts with `(` is text and not
AutoLISP, with no `Can't reenter LISP.`; the line is echoed on a line of its own. `(read-line)` and then `hello world` gives
`"hello world"`, and `(setq x (read-line))` and then `(1 2)` gives `"(1 2)"`. A line typed is kept for the calls that follow:
`(read-char)` and then `ab` gives `97`, the next `(read-char)` gives `98`, and `(read-line)` then gives `""`, the rest of
the line, with no question. Esc is `Function cancelled`, as at every question. A bare `LispInterpreter` has no command line,
and gives `nil`.

**The errors** depend on what the file was opened for, and on whether it is open. `(read-line 5)` is `bad argument type:
FILE 5` and `(write-line "x" 5)` is `bad argument type: output-streamp: 5`. A file opened `"r"` and written to is `bad
argument type: output-streamp: #<file "C:/work/notes.txt">`; one opened `"w"` and read is the same with `input-streamp`.
After `close`:

| Call on a closed file | Opened `"r"` | Opened `"w"` or `"a"` |
|---|---|---|
| `read-line`, `read-char` | `stream is closed: #<FILE internal>` | `bad argument type: FILE #<FILE internal>` |
| `write-line`, `write-char` | `bad argument type: output-streamp: #<FILE internal>` | `stream is closed: #<FILE internal>` |
| `princ`, `prin1`, `print` | `bad argument type: FILE #<FILE internal>` | `stream is closed: #<FILE internal>` |

`(close nil)` is `bad argument type: streamp nil`, and `(open 5 "r")` and `(open "x.txt" 5)` are `bad argument type: stringp 5`.

A file a routine leaves open stays open, and locked, until the drawing is closed or reloaded, which closes it; a routine
that opens a file should close it.

### Finding and naming files

`(findfile name)` gives the full path of a file or folder, with backslashes, or `nil`. A full path is checked where it
points. Any other name, a bare one or one with a relative folder like `files/notes.txt` or `./notes.txt`, is looked for in
the current folder, then in the folder of the drawing (none for a drawing that was never saved), then in the support folders
in order, those of Options › Files › Support File Search Path, then in [the Lisps folder](#the-lisps-folder). The first place that
has it wins: a file `Sub/x.txt` is found in a support folder's `Sub`, as AutoCAD 2021 finds `en-us/3d.lsp` of its
support folder. A name of a file of code (`.lsp`, `.dcl`, `.fas` and eight more, `.py` among them) skips the first two places while
LEGACYCODESEARCH is 0, its initial value, as in AutoCAD 2021 ([Trusted folders and
SECURELOAD](#trusted-folders-and-secureload)). `(findfile "C:/work/notes.txt")` is `"C:\\work\\notes.txt"`, and `""`, a
name that ends in a separator, and a name nothing has give `nil`. `load` looks in the support folders and not in the folder
of the drawing, as AutoCAD does, so a routine that loads a file beside its drawing names the folder.

The names are worked out from the text alone, with `\` and `/` both taken as separators:

| Function | `"C:\\a\\b.c.txt"` | `"C:\\a.d\\b"` | `".txt"` | `"b.txt"` |
|---|---|---|---|---|
| `vl-filename-base` | `"b.c"` | `"b"` | `""` | `"b"` |
| `vl-filename-directory` | `"C:\\a"` | `"C:\\a.d"` | `""` | `""` |
| `vl-filename-extension` | `".txt"` | `nil` | `".txt"` | `".txt"` |

A name that ends in a separator has the base `"."` and its folder as the directory: `(vl-filename-directory "C:\\a\\")`
is `"C:\\a"` and `(vl-filename-directory "C:\\")` is `"C:"`, while a file directly under a root keeps its separator:
`(vl-filename-directory "C:\\file.dwg")` is `"C:\\"` and `(vl-filename-directory "\\file.dwg")` is `"\\"`.

`(vl-filename-mktemp [pattern [dir [ext]]])` makes up a name and creates nothing. The pattern is `"$VL~~"` where none is
given; five letters of its name and a three-digit counter make the name, the extension is `ext` or else the pattern's, and
the folder is `dir` or else the pattern's own or else the temporary folder. The counter starts at 1 in each interpreter, and
a call takes the next number that has no file of that name:

```text
Command: (setq t1 (vl-filename-mktemp "EditText.dcl"))
"C:\\Users\\you\\AppData\\Local\\Temp\\EditT001.dcl"
Command: (vl-filename-base (vl-filename-mktemp "EditText.dcl"))
"EditT002"
Command: (findfile t1)
nil
```

| Function | Gives |
|---|---|
| `(vl-file-size name)` | the size in bytes, `0` for a folder, `nil` for a file that is not there |
| `(vl-file-systime name)` | `(year month weekday day hour minute second millisecond)` in local time, the weekday 0 for Sunday; `nil` for a folder or a missing file |
| `(vl-file-directory-p name)` | `T` for a folder, a trailing separator or not |
| `(vl-file-copy from to [append])` | the bytes copied; `nil` when `to` exists, unless `append` is not nil and the file goes on at its end, when `to` is a folder, or when `from` is missing |
| `(vl-file-rename from to)` | `T`, replacing a file that is already `to`, as AutoCAD 2021 does; `nil` when `from` is missing |
| `(vl-file-delete name)` | `T` for a file or an empty folder; `nil` for one that is missing, or a folder with files in it |
| `(vl-mkdir name)` | `T`, also for a folder that is there; `nil` when its parent is missing |
| `(vl-directory-files [dir [pattern [flag]]])` | the names in `dir` (the current folder where there is none) that match `pattern` (`*` and `?`, case ignored, `*.*` where there is none); positive `flag` the files, negative `flag` the folders, `nil` or 0 both |

`vl-directory-files` lists `.` and `..` first wherever it lists folders (except at a drive root), and the rest by name, case ignored and then
ordinal. For a folder `C:/work/dir` that holds `a.lsp`, `b.txt`, `C.TXT` and a folder `sub1`:

```text
Command: (vl-directory-files "C:/work/dir")
("." ".." "a.lsp" "b.txt" "C.TXT" "sub1")
Command: (vl-directory-files "C:/work/dir" "*.txt")
("b.txt" "C.TXT")
Command: (vl-directory-files "C:/work/dir" nil 1)
("a.lsp" "b.txt" "C.TXT")
Command: (vl-directory-files "C:/work/dir" nil -1)
("." ".." "sub1")
```

A missing folder or no match is `nil`. `(vl-file-copy "C:/work/dir/a.lsp" "C:/work/dir/copy.lsp")` of a file of 9 bytes is
`9`, and the same again is `nil`; with `T` after it the file grows to 18.

`(getfiled title default ext flags)` shows the window's file dialog and gives the path the user chose, or `nil` when the
user cancelled. `title` is the dialog's title, `default` the file or folder it starts at, `ext` the kinds of file offered
without dots (`"dwg;dxf"`, several with a semicolon or a bar; `""` for any), and `flags` is a sum: 1 a new file, which makes it a save
dialog that asks before it replaces a file unless 32 is added, 4 any extension, 16 `default` is a folder. A session with no
window gives `nil`, as AutoCAD's console does: `(getfiled "Select a file" "" "txt" 0)` is `nil`. FILEDIA is not read. A host
that draws its own dialog handles the request `"GETFILED"` of [`CadCommandSession.UiRequested`](xref:OpenCAD2D.CadCommandSession),
whose [`CadUiRequestEventArgs.GetFile`](xref:OpenCAD2D.CadUiRequestEventArgs.GetFile) is a
[`CadGetFileRequest`](xref:OpenCAD2D.CadGetFileRequest) with the four arguments, and puts the path in `Answer`; the
window does it through `MainViewModel.AskGetFile`.

### The registry, the blackboard and other drawings

**The registry.** `vl-registry-write`, `-read`, `-delete` and `-descendents` do not touch the Windows registry. They keep
their keys and values in a store of the presenter's own, the file `lisp-registry.txt` in the folder of the settings file
(`%AppData%\OpenCAD2D`), which every open drawing reads before it looks and writes after it changes, so they share
what is in it. A host sets [`LispInterpreter.RegistryFile`](xref:OpenCAD2D.Lisp.LispInterpreter.RegistryFile) to
pick the file; left null, as in a bare interpreter, the values live in memory for that interpreter alone. The file is UTF-8
text, a line for each value, with the key, the name, `S` or `I` and the value separated by tabs.

A routine that reads Windows' own keys, or AutoCAD's, gets `nil`: they are not in the store. What a routine writes first and
then reads back works as it does in AutoCAD:

```text
Command: (vl-registry-write "HKEY_CURRENT_USER\\Software\\Demo" "Name" "text")
"text"
Command: (vl-registry-write "HKEY_CURRENT_USER\\Software\\Demo" "Count" 42)
42
Command: (vl-registry-write "HKEY_CURRENT_USER\\Software\\Demo\\Sub" "" "def")
"def"
Command: (vl-registry-read "HKEY_CURRENT_USER\\Software\\Demo" "Count")
42
Command: (vl-registry-read "HKEY_CURRENT_USER\\Software\\Demo\\Sub")
"def"
Command: (vl-registry-descendents "HKEY_CURRENT_USER\\Software\\Demo")
("Sub")
Command: (vl-registry-descendents "HKEY_CURRENT_USER\\Software\\Demo" T)
("Count" "Name")
Command: (vl-registry-delete "HKEY_CURRENT_USER\\Software\\Demo")
nil
Command: (vl-registry-delete "HKEY_CURRENT_USER\\Software\\Demo\\Sub")
T
Command: (vl-registry-delete "HKEY_CURRENT_USER\\Software\\Demo")
T
```

The key starts with `HKEY_CURRENT_USER`, `HKEY_LOCAL_MACHINE`, `HKEY_CLASSES_ROOT`, `HKEY_USERS` or `HKEY_CURRENT_CONFIG`, in
capitals; `"HKCU\\Software\\Demo"` is `; error: bad registry key name: "HKCU\\Software\\Demo"`. The names below the root
are compared in any case, as Windows does. A value is a string or an integer: `(vl-registry-write key "Ratio" 1.5)` is
`bad argument value: unsupported registry value: "Ratio"`. Passing only the key, omitting the value, or passing `nil` as the
value creates the key without writing a value and returns `T`; `""` as the name in a three-argument `write` (or omitting the
name in `read`) uses the key's default value.
`descendents` gives the names of the sub-keys (also when the second argument is `nil`), or with a non-nil second
argument the names of the values, the values newest first and the sub-keys in descending order of name. `delete` of a
value is `T`; of a key that has sub-keys it is `nil` and removes nothing; of a key without them, or a key that is not
there, it is `T`.

**The blackboard.** `(vl-bb-set 'cutoff 5)` stores a value under a symbol or a string and gives it back, and `(vl-bb-ref
'cutoff)` reads it, `nil` for a name that was never set. The blackboard is one for the whole process, and no drawing's
variable: `(boundp 'cutoff)` stays `nil` after the `vl-bb-set`. Values stored on the blackboard or propagated are detached
from the source drawing so closed drawings are never kept in memory: symbols are interned again by name, lists are copied
deeply, and safearrays, variants, selection sets, files, reactors and VLA objects (`VLA-OBJECT`) are refused with
`; error: Visual LISP: Illegal inter-doc import/export object ...` (leaving any previous blackboard value unchanged),
as in AutoCAD 2021. An entity name is refused too, alone or inside a list (`; error: Visual LISP: Illegal
inter-doc import/export object <Entity name: 2875b6eb8d0>`, measured in accoreconsole), by `vl-bb-set` and `vl-propagate`
alike: a name is valid in its own drawing only, and one that crossed would stand for the object with the same handle in the
other drawing, which an `entdel` there would erase. Known difference (D118): unlike AutoCAD 2021, which refuses functions on
the blackboard (`Illegal inter-doc import/export object #<SUBR ...>`), the presenter stores them — a function written in
AutoLISP is rebuilt from its parameters and body, and a built-in is the other drawing's own of that name.

**Other drawings.** Each drawing has its own variables (see [below](#each-drawing-its-own-variables)); two functions reach
across. `(vl-propagate 'ghd)` sets `ghd` in every other open drawing to the value it has here, and in every drawing opened
afterwards, and gives that value; `(vl-propagate 'nosuchvar)` is `nil` and sends nothing. `(vl-load-all "file.lsp")` loads
the file here as `load` does, and in every other drawing. The other drawings take it when they next run AutoLISP, and the
one opened later at its first form; AutoCAD reaches them at once, which a routine can see only by switching drawings. What
the file and the reactors it raises print there is written in that drawing before what its next evaluation writes.
`(vl-doc-set 'ghd2 9)` sets a variable in the drawing and `(vl-doc-ref "ghd")` reads one, a symbol or a string, which is all
a drawing's own namespace needs, since the presenter has no other kind.

**VLX, VBA and ObjectARX.** There are no VLX applications, and the functions about them answer as AutoCAD does with none
loaded: `vl-doc-export` gives `T` and remembers the name, `vl-list-exported-functions` lists the names in capitals (`("FOO")`
after `(vl-doc-export 'foo)`), `vl-doc-import` and `vl-unload-vlx` are `; error: LISP Application is not found foo`,
and `vl-vlx-loaded-p`, `vl-list-loaded-vlx` and `vl-get-resource` give `nil`. `.fas` and `.vlx` files are still refused by
`load`. `vl-exit-with-error` and `vl-exit-with-value` end the evaluation quietly, as [the errors](#errors) say. What belongs to
AutoCAD alone is refused, not ignored: `vl-vbaload` and `vl-vbarun` write `; error: vl-vbarun: VBA is not supported by
OpenCAD2D`, and `vl-arx-import` writes `; error: vl-arx-import: ObjectARX is not supported by OpenCAD2D`.
`vl-acad-defun` offers a function to a tool's `Application.Invoke` and gives a number; `vl-acad-undefun` takes it back.

### Pick-first and nentselp

The pick-first selection is the set of objects selected while no command runs. `(sssetfirst gripset [pickset])` sets it, as
AutoCAD 2021 does: the first argument, the objects with grips, is ignored, and the value is a list of two, `nil` and the
selection set. `(sssetfirst nil (ssadd e))` gives `(nil <Selection set: 6>)`, `(sssetfirst nil nil)` gives `(nil nil)`, `(sssetfirst
nil)` gives `(nil)`, and `(sssetfirst 5)` is `bad argument type: lselsetp 5`. `(ssgetfirst)` gives `(nil set)` of the objects
that are selected now, a new set each time over the same objects, or `(nil nil)` where none is. A selection made by `sssetfirst` keeps the order of the set it was given, as AutoCAD 2021 does (a set of the entity at 150 and then the one at 0 gives them as 150, 0), and the order of the drawing once the selection is changed otherwise. A command started after
`sssetfirst` takes the set as if it had been selected before the command, while PICKFIRST is not 0: with a line from 0,0
to 10,0 selected, `(sssetfirst nil (ssadd e))` and then `(command "ERASE")` writes `1 found` and erases it.

A command a routine starts takes the set only where nothing else of the call answers it: `(command "ERASE")` alone writes `1 found`
as the call returns and erases it, but `(command "_.ERASE" "p" "")`, `vl-cmdf` and `command-s` with answers, or a `PAUSE` after the
name, ask `Select objects:` and give the answer to it, so the `p` is the Previous selection (AutoCAD
2021: `Select objects: p 3 found` with one object selected and three in the Previous selection). `(ssget)` takes the set first,
so `(ssget) (command "_.ERASE" "p" "")` erases what was selected and nothing else.

`(nentselp [msg] [pt])` is `nentsel` that can take its point from the routine. With a point, `(nentselp '(5 0))` picks
there with no question and gives `(<Entity name: ...> (5.0 0.0 0.0))` for that line, and `(nentselp '(50 50))` gives `nil`
where nothing is; the message and the point may come in either order. With no point it asks as `nentsel` does, `Select
object: ` or the message, and Enter gives `nil`; for an object inside a block reference it gives the 4 by 4 matrix, where `nentsel` gives the 4 by 3 one. A DIMENSION
gives it too, the primitive of the dimension's block under the point and the dimension as the container, with the identity for a
matrix, as AutoCAD 2021 does: a DIMLINEAR from (100, 80) to (130, 80) with its line through (115, 95) gives `(4 "LINE" ("DIMENSION"))`
by `(nentselp '(115 95 0))`, at (115 96 0) and on an extension line at (100 87 0). The text of the dimension is picked only where
no other primitive is within the aperture (ours; a pick on the text itself was not measured).
One case differs from AutoCAD: a point exactly on the insertion corner of a TEXT picks the text, where AutoCAD 2021 gave
`nil` in the one measurement made. The pick is the selection engine's, shared with `entsel`.

## ActiveX objects

Visual LISP's ActiveX functions: the `vlax-` names, the `vla-` names that read and write the members of an object, and the
`vlax-curve-` functions. In AutoCAD they reach the drawing through COM; here they reach the presenter's own objects, so a
routine reads and changes the drawing the commands change, and nothing outside the process is started. What an object
can do, the values it gives, and the text of its errors were measured in two ways. Five probe files of 469 forms were
typed into AutoCAD 2021's console, which has no object model (`(vlax-get-acad-object)` is `nil` there, and every object
function of it says `bad argument type: VLA-OBJECT nil`), so they measured the variants and safearrays, the constants, the
curve functions, and the errors for a value that is no object. The objects themselves were measured in two runs of the full
AutoCAD 2021, 523 forms each written with its value to a file. The 668 tests of the stage say beside each expected value
whether AutoCAD gave it, the ActiveX reference gives it, or it is the presenter's own choice.

There are 279 `vla-` functions (126 `vla-get-`, 69 `vla-put-` and 84 for methods), 57 `vlax-` functions in the ActiveX stage
(18 of them `vlax-curve-`; 69 `vlax-` functions in all including `vlax-ldata-*`, `vlax-queueexpr` and the AutoCAD-alone refusals),
the 11 `vlax-vb` constants and the 11 old variant and safearray names (`variant-value`, `safearray-value`, `variant`,
`variant-type`, `safearray`, `safearray-get-dim`, `safearray-get-l-bound`, `safearray-get-u-bound`, `safearray-get-element`,
`safearray-put-element` and `safearray-type`). Everything is
headless: a routine that runs here in a session with no window reads the same objects.

### vl-load-com and what exists before it

AutoCAD 2021 has one ActiveX name before `(vl-load-com)`, `vlax-for`: `(type vlax-make-variant)` is `nil` and `(type
vlax-for)` is `SUBR`. In the presenter, `vlax-for`, the five `vlax-ldata-*` functions, the `vlr-*` reactor functions and
`vlax-queueexpr` are also defined from the start, so routines that call them without `(vl-load-com)` still run. The symbols `:vlax-true` and `:vlax-false` evaluate to
themselves always. `(vl-load-com)` defines the rest, once for each drawing (a second call does nothing more) and writes
nothing. The constants it sets are ordinary symbols: `(setq vlax-vbDouble 99)` changes one. So are the 898 constants of the
enumerations of the ActiveX library, `acSelectionSetAll` (5), `acActiveViewport`, `acPaperSpace`, `acAttachmentPointTopLeft`,
`acAlignmentCenter`, `acTrue` (1), `acFalse` (0), `acRed` and the rest, bound by the first `(vl-load-com)`; a symbol a
routine gave a value before it keeps that value. The functions it defines print in the case AutoCAD registers them in, also
for a symbol read before the load: `(vl-prin1-to-string '(vla-get-Name vlax-get-acad-object vlax-for vlax-invoke foo))` is
`"(vla-get-Name vlax-get-acad-object VLAX-FOR vlax-invoke FOO)"`, `vlax-for` staying in capitals because it exists before the
load, and `vlax-curve-getEndParam`, `vlax-map-Collection` and `vlax-vbDouble` carrying their capitals. `textbox`, which belongs to the
drawing stage and is described [below](#text-boxes), exists before it, as it does in AutoCAD.

```text
Command: (type vlax-make-variant)
nil
Command: (type vlax-for)
SUBR
Command: !:vlax-true
:vlax-true
Command: (vl-load-com)
Command: (type vlax-make-variant)
SUBR
```

### Variants and safearrays

A variant is a value with a type, a safearray an array with bounds; the ActiveX functions take and give a point as a variant
that holds a safearray of three doubles. `(type v)` of either is the symbol `VARIANT` or `SAFEARRAY`, printed in lower case
as AutoCAD prints it, and a value prints as `#<variant 3 5>` (the type number, then the value), as `#<variant 1 ...>` for
`vlax-vbNull`, as `#<variant 8197 ...>` for an array and `#<safearray...>` for a safearray. Doubles and singles follow OLE
formatting: fixed-point up to 15 (double) or 7 (single) integer or fractional digits (`0.00001` and `1e-15` stay decimal;
`1.5e-15`, `1e-16` and `1e15` use `E`). `equal` compares scalar variants and safearrays by type and exact value (ignoring
its fuzz argument, as in AutoCAD 2021); AutoCAD 2021 returns `T` for two array variants of the same type whatever they hold,
and stops with an access violation on `vlax-vbVariant` arrays, whereas OpenCAD2D compares their elements exactly. On
VLA-OBJECTs, `equal` distinguishes released objects from live ones and distinct `IAcadAcCmColor` copies from one another
(unmeasured in AutoCAD GUI; follows COM pointer identity); `eq` compares identity. The types are numbers, and `vlax-vbArray`,
8192, is added to the type of an element: 8197 is an array of doubles.

| Constant | Type | Constant | Type |
|---|---|---|---|
| `vlax-vbEmpty` | 0 | `vlax-vbString` | 8 |
| `vlax-vbNull` | 1 | `vlax-vbObject` | 9 |
| `vlax-vbInteger` | 2 | `vlax-vbBoolean` | 11 |
| `vlax-vbLong` | 3 | `vlax-vbVariant` | 12 |
| `vlax-vbSingle` | 4 | `vlax-vbArray` | 8192 |
| `vlax-vbDouble` | 5 | | |

`(vlax-make-variant [value [type]])` gives a variant of the value's own type, an integer 3, a real 5, a string 8, `nil` 0 and
`T` or `:vlax-true` 11 (`:vlax-false` is 11 too, with 0), and an array 8192 plus the type of its elements; given a type it
validates the source value and converts it (even for `vlax-vbEmpty` and `vlax-vbNull`). A symbol, an entity name or a list
is `lisp value has no coercion to VARIANT with this type:` and the value, with two spaces after the colon.
`(vlax-variant-change-type v type)` converts and returns a fresh copy even when the type is unchanged: a real to 2 or 3
rounds half to even, so 2.5 is 2 and 3.5 is 4; a numeric string accepts thousands commas (`"1,000"`), VB `&H` hex and `&O`
octal literals, and `D` exponents; a Boolean string matches `"True"`/`"False"` (and `"#TRUE#"`/`"#FALSE#"`) without
trimming whitespace; a number to 8 is its text, with the exponent as AutoCAD writes it; a string that is no number, a
`vlax-vbNull` to another type, and an array to a scalar type give `nil`. `vlax-variant-type` is the type and
`vlax-variant-value` the value as LISP: integers and reals, strings, `:vlax-true` and `:vlax-false` for a Boolean, `nil` for
an empty or null variant, and the safearray for an array.

```text
Command: (setq p (vlax-3d-point 1 2 3))
#<variant 8197 ...>
Command: (type p)
variant
Command: (vlax-variant-type p)
8197
Command: (vlax-safearray->list (vlax-variant-value p))
(1.0 2.0 3.0)
Command: (vlax-safearray->list (vlax-variant-value (vlax-3d-point '(4 5))))
(4.0 5.0 0.0)
Command: (vlax-make-variant 5)
#<variant 3 5>
Command: (vlax-make-variant 1.5)
#<variant 5 1.5>
Command: (vlax-make-variant "abc")
#<variant 8 abc>
Command: (vlax-make-variant nil)
#<variant 0 >
Command: (vlax-variant-value (vlax-make-variant T))
:vlax-true
Command: (vlax-variant-value (vlax-make-variant 7 5))
7.0
Command: (vlax-variant-value (vlax-variant-change-type (vlax-make-variant 7) 8))
"7"
Command: (vlax-variant-value (vlax-variant-change-type (vlax-make-variant 2.5) vlax-vbInteger))
2
Command: (vlax-variant-value (vlax-variant-change-type (vlax-make-variant 3.5) vlax-vbLong))
4
Command: (vlax-variant-change-type (vlax-make-variant "abc") vlax-vbInteger)
nil
Command: (vlax-variant-value (vlax-variant-change-type (vlax-make-variant 1e20) vlax-vbString))
"1E+20"
Command: (vlax-make-variant 'abc)
; error: lisp value has no coercion to VARIANT with this type:  ABC
Command: (vlax-variant-type 5)
; error: bad argument type: variantp 5
Command: (equal (vlax-3d-point 1 2 3) (vlax-3d-point 1 2 3))
T
Command: (princ (vlax-make-variant "a b"))
#<variant 8 a b>#<variant 8 a b>
```

`(vlax-3d-point x y [z])`, or a list of two or three numbers, is a variant of three doubles, with Z 0.0 when it is left out.
`(vlax-3d-point 1)` and `(vlax-3d-point nil)` give `bad 3D point:`, a dotted list gives `bad list:`, and `'(1 2 3 4)` gives
`bad 3D point list: (1 2 3 4)`. `(vlax-tmatrix list)` takes four lists of four numbers and gives a variant of a 4 by 4 array
of doubles; non-lists give `bad argument type: listp`, dotted lists give `bad list:`, non-number cells give `bad argument
type: numberp:`, and wrong row/column counts give `bad transform matrix list:`.

`(vlax-make-safearray type '(lower . upper) ...)` makes an array of that element type, with one pair of bounds for each
dimension. Its elements start as 0.0 for doubles, 0 for the integer types, `""` for strings, `:vlax-false` for Booleans, an
empty variant for variants and `nil` for objects. `(vlax-safearray-fill a list)` takes exactly one value for each element,
nested by dimension, and converts each to the element type: a 1 given to an array of strings is `"1"`, a 1.6 given to
integers is 2, `nil` coerces to 0, 0.0, `""` or `:vlax-false` for scalar types and fails for `vlax-vbObject`, and `"a"`
given to doubles is the coercion error above. `vlax-safearray->list` gives the elements, nested by dimension.
`vlax-safearray-get-element` and `-put-element` take one index for each dimension (wrong index count gives
`safearray-get-element failed. Wrong count of indexes:` for get and `Illegal count of array indices. ` for put); `-get-dim`,
`-get-l-bound`, `-get-u-bound` (the dimension counts from 1) and `-type` tell its shape. The 11 old names without the
`vlax-` prefix do what the same functions do, each as a function of its own with a lower-case print name, as in AutoCAD 2021:
`variant`, `variant-type`, `variant-value`, `safearray`, `safearray-value` (for `vlax-safearray->list`), `safearray-get-dim`,
`safearray-get-l-bound`, `safearray-get-u-bound`, `safearray-get-element`, `safearray-put-element` and `safearray-type`.
`(vl-prin1-to-string variant-type)` is `#<SUBR @... variant-type>` and `(eq variant-type vlax-variant-type)` is `nil`. After
`(vl-load-com)` every `vlax-` function prints in lower case (`#<SUBR @... vlax-get-acad-object>`, `vlax-ldata-get`,
`vlax-queueexpr`), and so do their symbols, except the 18 `vlax-curve-` functions (`vlax-curve-getArea`, `vlax-curve-isClosed`),
`vlax-dump-Object` and `vlax-map-Collection`, which print with the capitals AutoCAD registers, and `vlax-for`, `vlax-add-cmd` and
`vlax-remove-cmd`, which AutoCAD has before the load and which stay in upper case (`VLAX-FOR`, `VLAX-ADD-CMD`,
`VLAX-REMOVE-CMD`).

```text
Command: (setq a (vlax-make-safearray vlax-vbDouble '(0 . 2)))
#<safearray...>
Command: (vlax-safearray-fill a '(1 2 3))
#<safearray...>
Command: (vlax-safearray-put-element a 1 9.5)
9.5
Command: (vlax-safearray->list a)
(1.0 9.5 3.0)
Command: (vlax-safearray-get-u-bound a 1)
2
Command: (vlax-safearray-type a)
5
Command: (vlax-safearray-get-element a 5)
; error: ActiveX Server returned an error: Invalid index
Command: (vlax-safearray-fill a '(1 2))
; error: vlax-safearray-fill failed.  Invalid initialization list. #<safearray...> (1 2)
Command: (setq g (vlax-make-safearray vlax-vbDouble '(1 . 2) '(0 . 2)))
#<safearray...>
Command: (vlax-safearray-put-element g 2 1 7)
7
Command: (vlax-safearray->list g)
((0.0 0.0 0.0) (0.0 7.0 0.0))
Command: (vlax-safearray-get-element g 2)
; error: safearray-get-element failed. Wrong count of indexes: 1
Command: (vlax-make-safearray vlax-vbDouble '(2 . 1))
; error: Upper bound in SAFEARRAYBOUND occurred to be less than lower.
Command: (vlax-make-safearray vlax-vbDouble 5)
; error: Array specification (bounds) is not a dotted pair.
Command: (vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbVariant '(0 . 1)) '(1 "a")))
(#<variant 3 1> #<variant 8 a>)
Command: (vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbString '(0 . 1)) '("a" 1)))
("a" "1")
Command: (vlax-safearray->list (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1)) '("a" 1)))
; error: lisp value has no coercion to VARIANT with this type:  "a"
Command: (vlax-3d-point 1)
; error: bad 3D point: 1
Command: (vlax-tmatrix '((1 0 0 5) (0 1 0 0) (0 0 1 0) (0 0 0 1)))
#<variant 8197 ...>
Command: (vlax-safearray->list (vlax-variant-value (vlax-tmatrix '((1 0 0 5) (0 1 0 0) (0 0 1 0) (0 0 0 1)))))
((1.0 0.0 0.0 5.0) (0.0 1.0 0.0 0.0) (0.0 0.0 1.0 0.0) (0.0 0.0 0.0 1.0))
```

Every line above is what AutoCAD 2021's console wrote for the same form.

### The curve functions

The eighteen `vlax-curve-` functions take an entity name or the VLA-OBJECT of an entity: `getStartParam`, `getEndParam`,
`getStartPoint`, `getEndPoint`, `getPointAtParam`, `getParamAtPoint`, `getDistAtParam`, `getParamAtDist`, `getDistAtPoint`,
`getPointAtDist`, `getClosestPointTo`, `getClosestPointToProjection`, `getFirstDeriv`, `getSecondDeriv`, `getArea`,
`isClosed`, `isPeriodic` and `isPlanar`. A curve is a LINE, ARC, CIRCLE, ELLIPSE, LWPOLYLINE, POLYLINE (two- and
three-dimensional, not a mesh), SPLINE, XLINE or RAY. Any other entity, a TEXT or a POINT or an INSERT, or an erased one, is
`bad argument value: AcDbCurve 261`. The number is AutoCAD's own counter there (48 to 51 in the console's runs) and the
decimal value of the entity's handle here. A value that is no entity is `unable to get ObjectID:` and the value. Points
are in the WCS, in and out, whatever the UCS; a two-dimensional point takes a Z of 0.

The parameter is where the curves differ:

| Curve | The parameter runs |
|---|---|
| LINE | from 0 to its length: the parameter is the distance |
| CIRCLE | from 0 to 2π, and it is periodic in both directions (negative and past 2π): the parameter 7.0 on a circle of radius 10 is the point at angle 7.0, at distance 70.0, and derivatives wrap too |
| ARC | from its start angle to its end angle in absolute radians: an arc from 90 to 180 degrees runs from 1.5708 to 3.14159; parameters shifted by multiples of 2π (including angles in `[0, EndAngle]` on an arc crossing 0) are accepted, and `getDistAtParam` / `getParamAtDist` scale linearly with the radius |
| ELLIPSE | the ellipse's own parameter (groups 41 and 42): an arc from 45 to 135 degrees of an ellipse with semi-axes 10 and 4 runs from 1.19029 to 1.9513; both full and partial ellipses report `isPeriodic` `T`, evaluate points and derivatives at any finite parameter, clamp `getDistAtParam` to `[0, length]`, and wrap `getParamAtDist` / `getPointAtDist` by the full perimeter |
| LWPOLYLINE, POLYLINE | the number of the vertex, linear in the length on a straight segment and in the angle on a bulge, so 1.5 on a bulged segment is its middle; a closed one ends at the number of its vertices (closed `LWPOLYLINE` reports `isPeriodic` `T`, while out-of-range parameters and distances still give `nil`) |
| SPLINE | its knot parameter: a fit spline through four points a few units apart runs to 42.4264 and is 44.2385 long |
| XLINE | no start and no end (`nil`), and the parameter is the signed distance from its base point (`getDistAtParam` and `getDistAtPoint` return the absolute distance, while `getPointAtDist` and `getParamAtDist` accept negative values) |
| RAY | from 0, with no end; negative parameters and distances evaluate along the reverse direction (with absolute `getDistAtParam`), while `getParamAtPoint` and `getDistAtPoint` return `nil` behind the base point |

A parameter or distance past an end gives `nil` on bounded non-periodic curves, except `getDistAtParam`,
`getParamAtDist` and derivatives of a LINE (and `getDistAtParam`/`getParamAtDist` of an ARC), which evaluate directly
as in AutoCAD 2021. `getParamAtPoint` and `getDistAtPoint` give `nil` for a point that is off the curve: as measured in
AutoCAD 2021, LINE, XLINE, RAY and 2D and 3D POLYLINE accept points within `<= 1E-10`, CIRCLE and ARC within `<= 1E-10 * max(1, max|coord|)` (the largest coordinate of the given point and its nearest point on the curve),
and LWPOLYLINE, SPLINE and ELLIPSE within a fixed `< 1E-6`. `getClosestPointTo pt
[extend]` extends a line, an arc and the ends of an open polyline when `extend` is
true. `getClosestPointToProjection pt normal [extend]` projects the point along `normal` first. `getFirstDeriv` and
`getSecondDeriv` are per unit of the parameter of the segment, and at a vertex the next segment's. `getArea` is the area
the curve and its chord close: 50.0 for an open L of two segments of 10, 7.13495 for a quarter circle of radius 5, 0.0 for
a line, and the width of a polyline does not count.

```text
Command: (vlax-curve-getEndParam ci)
6.28319
Command: (vlax-curve-getDistAtParam ci pi)
15.708
Command: (vlax-curve-getPointAtParam ci (/ pi 2))
(20.0 5.0 0.0)
Command: (vlax-curve-getParamAtPoint ci '(15 0 0))
3.14159
Command: (vlax-curve-getClosestPointTo ci '(30 0 0))
(25.0 0.0 0.0)
Command: (vlax-curve-getArea ci)
78.5398
Command: (vlax-curve-isPeriodic ci)
T
Command: (vlax-curve-getFirstDeriv ci 0)
(0.0 5.0 0.0)
Command: (vlax-curve-getSecondDeriv ci 0)
(-5.0 0.0 0.0)
Command: (vlax-curve-getEndParam ar)
1.5708
Command: (vlax-curve-getArea ar)
7.13495
Command: (vlax-curve-getEndParam pl)
2.0
Command: (vlax-curve-getPointAtParam pl 1.5)
(10.0 25.0 0.0)
Command: (vlax-curve-getParamAtDist pl 15)
1.5
Command: (vlax-curve-getClosestPointTo pl '(12 35 0) T)
(10.0 30.0 0.0)
Command: (vlax-curve-getArea pl)
50.0
Command: (vlax-curve-getEndParam cp)
3.0
Command: (vlax-curve-getDistAtParam cp 3)
34.1421
Command: (vlax-curve-getDistAtParam cp 3.5)
nil
Command: (vlax-curve-getParamAtPoint l1 '(5 1 0))
nil
Command: (vlax-curve-getClosestPointTo l1 '(15 1 0))
(10.0 0.0 0.0)
Command: (vlax-curve-getClosestPointTo l1 '(15 1 0) T)
(15.0 0.0 0.0)
Command: (vlax-curve-getClosestPointToProjection l1 '(5 1 7) '(0 0 1))
(5.0 0.0 0.0)
Command: (vlax-curve-getStartParam el)
1.19029
Command: (vlax-curve-getEndParam el)
1.9513
Command: (vlax-curve-getEndParam sp)
42.4264
Command: (vlax-curve-getPointAtParam xl 2)
(1.41421 1.41421 0.0)
Command: (vlax-curve-getStartPoint tx)
; error: bad argument value: AcDbCurve 261
Command: (vlax-curve-getStartPoint 5)
; error: unable to get ObjectID: 5
Command: (vlax-curve-getPointAtParam l1 "a")
; error: bad argument type: numberp: "a"
Command: (vlax-curve-getPointAtParam l1)
; error: too few arguments
Command: (vlax-curve-getClosestPointTo l1 5)
; error: bad argument type: 2D/3D point: 5
```

The drawing of these examples has a line `l1` from 0,0 to 10,0, a circle `ci` of radius 5 at 20,0, an arc `ar` of radius 5 at
40,0 from 0 to 90 degrees, an open polyline `pl` through 0,20, 10,20 and 10,30, a closed one `cp` through 20,20, 30,20 and
30,30, a text `tx`, an elliptical arc `el`, a spline `sp` and an xline `xl`. Each value above is what AutoCAD 2021's console
gave for the same shape in its probes, except the number after `AcDbCurve`.

### The object model

A VLA-OBJECT stands for an object of the drawing: `(type o)` is `VLA-OBJECT`, and it prints as `#<VLA-OBJECT IAcadLine
000001e4a7f3c720>`, the name of its interface and an address that stands for nothing. These examples use one drawing: the
layers Off (green, switched off) and Locked (red, locked) beside layer 0, a block `Tag` of an attribute definition `TAG1`
(prompt `Prompt`, default `dflt`), a constant one `CTAG` and a line, a block `Dot` of a circle, and in model space the lines
`l1`, `l2` and `l3` at 0, 10 and 12, a line `lk` on Locked at 14, a text `tx` `abc` at 0,20, an MTEXT `mt`, a circle `ci`
of radius 5 at 50,0, an arc `ar` of radius 5 at 70,0 from 90 to 180 degrees, a polyline `pl` through 0,40, 10,40 and 10,50,
and the references `bi` of `Tag`, at 100,0 at scale 2 with the attribute value `v30`, and `bi2` of `Dot` at 120,0. Each of
those names holds the entity name of its object. What AutoCAD 2021 gave for the same forms is what is written here, except
where the [list at the end](#what-is-parked-in-the-activex-stage) says otherwise.

#### Reaching the objects

`(vlax-get-acad-object)` is the application and its `ActiveDocument` the document of the session; `vlax-ename->vla-object`
gives the object of an entity name, and `vlax-vla-object->ename` the name of an entity's object back.

```text
Command: (setq app (vlax-get-acad-object))
#<VLA-OBJECT IAcadApplication 000001e4a7f3c060>
Command: (setq doc (vla-get-ActiveDocument app))
#<VLA-OBJECT IAcadDocument 000001e4a7f3c0c0>
Command: (vla-get-ActiveSpace doc)
1
Command: (setq ms (vla-get-ModelSpace doc))
#<VLA-OBJECT IAcadModelSpace 000001e4a7f3c120>
Command: (vla-get-Name ms)
"*Model_Space"
Command: (vla-get-Count ms)
11
Command: (setq o (vlax-ename->vla-object l1))
#<VLA-OBJECT IAcadLine 000001e4a7f3c180>
Command: (vla-get-ObjectName o)
"AcDbLine"
Command: (equal (vlax-vla-object->ename o) l1)
T
Command: (vlax-ename->vla-object 5)
; error: bad argument type: lentityp 5
Command: (vla-get-Name 5)
; error: bad argument type: VLA-OBJECT 5
```

The document's `ActiveSpace` is 1 (`acModelSpace`) in model space and 0 (`acPaperSpace`) in a layout and is writable
(in OpenCAD2D, `vla-put-ActiveSpace` delegates to `TILEMODE` and leaves a floating viewport when set to 0, refusing
values other than 0 and 1 as the presenter's own choice), and `PaperSpace` is the block of the current layout.
Its `Name` is the file name with its extension, `FullName` the path with the name, and `Path` the folder with no
separator at its end. Setting `ActiveLayer` to a layer's object makes it the current layer, as SETVAR of CLAYER does.
`ReadOnly` is `:vlax-true` for a drawing [opened read-only](app.md#drawings-in-use-and-read-only-drawings), whose
`Save`, and `SaveAs` to its own file, give `Automation Error. Error saving the document`; the variable `WRITESTAT`
reads 0 there and 1 otherwise.

#### Collections

`Blocks`, `Layers`, `TextStyles`, `Linetypes` and `DimStyles` of the document are collections, and so is `SelectionSets`. A
collection has `Count`, and `Item` takes an index from 0, as an integer, a real or a variant, or a name in any case. An
index out of range is `Automation Error. Description was not provided.` and a name that is not there `Automation Error. Key
not found`. `vlax-for` and `vlax-map-collection` go through the items in order: the blocks in the order of the block table,
`*Model_Space` and `*Paper_Space` first and then the definitions as they were made, the layers and the other tables in the
order of their table. A model space or a block definition is a collection of its entities too, in the order `entnext` walks
them, with the attribute definitions of a block among them.

```text
Command: (setq blks (vla-get-Blocks doc))
#<VLA-OBJECT IAcadBlocks 000001e4a7f3c1e0>
Command: (vla-get-Count blks)
4
Command: (progn (vlax-for b blks (princ (vla-get-Name b)) (princ " ")) (princ))
*Model_Space *Paper_Space Tag Dot 
Command: (vla-get-IsLayout (vla-Item blks 0))
:vlax-true
Command: (vla-get-Name (vla-Item blks "tag"))
"Tag"
Command: (vla-Item blks "NoSuch")
; error: Automation Error. Key not found
Command: (vla-Item blks 99)
; error: Automation Error. Description was not provided.
Command: (setq lays (vla-get-Layers doc))
#<VLA-OBJECT IAcadLayers 000001e4a7f3c480>
Command: (progn (vlax-for l lays (princ (vla-get-Name l)) (princ " ")) (princ))
0 Off Locked 
Command: (vla-get-Color (vla-Item lays "Off"))
3
Command: (vla-get-LayerOn (vla-Item lays "Off"))
:vlax-false
Command: (vla-get-Lock (vla-Item lays "Locked"))
:vlax-true
Command: (vla-get-ObjectName (vla-Item lays "0"))
"AcDbLayerTableRecord"
Command: (vla-get-ObjectName lays)
"AcDbLayerTable"
Command: (vla-get-Name lays)
; error: ActiveX Server returned the error: unknown name: Name
Command: (progn (vlax-for e (vla-Item blks "Tag") (princ (vla-get-ObjectName e)) (princ " ")) (princ))
AcDbAttributeDefinition AcDbAttributeDefinition AcDbLine 
Command: (vlax-for x o (princ x))
; error: bad argument type: VLA-object collection: #<VLA-OBJECT IAcadLine 000001e4a7f3c180>
Command: (vlax-map-collection o 'princ)
; error: not a collection: #<VLA-OBJECT IAcadLine 000001e4a7f3c180>
```

#### The members

A function is defined for each member a routine can use, and it is named as the reference writes the member: `vla-get-Color`,
`vla-put-Color`, `vla-GetBoundingBox`. The name space is shared, so `vla-get-Name` works on any object that has a `Name`
and an object that has none gives `ActiveX Server returned the error: unknown name: Name`, with the name as the function or
the argument gives it (`Name` for `vla-get-Name`, `NAME` for `(vlax-get-property o 'name)`, a string as it is written). The
older `vlax-get-property`, `vlax-put-property` and `vlax-invoke-method`, and the oldest `vlax-get`, `vlax-put` and
`vlax-invoke`, take the member as a symbol or a string in any case. `vlax-property-available-p`,
`vlax-method-applicable-p` and `vlax-typeinfo-available-p` ask whether an object has a member. Too many arguments to a
`vla-` function is `Too many actual parameters`, too few `too few actual parameters`.

| Object | Properties | Methods |
|---|---|---|
| application | `ActiveDocument`, `Application` | `Update`, `ZoomExtents`, `ZoomAll`, `ZoomWindow`, `ZoomCenter`, `ZoomScaled`, `ZoomPrevious` |
| document | `Application`, `ActiveSpace` (writable), `ActiveLayer` (writable), `ModelSpace`, `PaperSpace`, `Blocks`, `Layers`, `TextStyles`, `Linetypes`, `DimStyles`, `SelectionSets`, `ActiveSelectionSet`, `PickfirstSelectionSet`, `Layouts`, `ActiveLayout` (writable), `Name`, `FullName`, `Path`, `ReadOnly` | `StartUndoMark`, `EndUndoMark`, `GetVariable`, `SetVariable`, `Regen`, `HandleToObject`, `ObjectIdToObject`, `PurgeAll`, `Save`, `SaveAs`, `SendCommand` |
| a collection | `Count`, `Application`, `ObjectName` and `Handle` of a table | `Item`; `Add` of `SelectionSets`, `Layers`, `Blocks` (`Origin`, `Name`), `TextStyles`, `Linetypes`, `DimStyles` and `Layouts` |
| a layout | `Name`, `TabOrder`, `ModelType`, `Block`, `Application` | |
| a selection set | `Name`, `Count`, `Application` | `Item`, `Clear`, `Delete`, `AddItems`, `RemoveItems`, `Select`, `SelectAtPoint`, `Highlight`, `Update` |
| a block, model space, a layout | `Name` (writable on non-layout blocks), `Count`, `IsLayout`, `IsXRef`, `IsDynamicBlock`, `Origin` (writable), and what every object has | `Item`, `AddLine`, `AddCircle`, `AddArc`, `AddLightWeightPolyline`, `AddText`, `AddMText`, `AddPoint`, `InsertBlock`, `AddPolyline`, `AddEllipse`, `AddRay`, `AddXline`, `AddSolid`, `AddAttribute`, `AddDimAligned`, `AddDimRotated`, `AddDimRadial`, `AddDimDiametric`, `AddSpline`, `AddHatch`, `AddLeader`, `AddMInsertBlock`, `Add3DPoly`, `Add3DFace`, `AddTable`, `AddMLine`, `AddDimAngular`, `AddDim3PointAngular`, `AddDimOrdinate`, `AddDimArc` |
| every record, block and entity | `Application`, `Document`, `Handle`, `ObjectName`, `ObjectID`, `OwnerID` | |
| a layer | `Name`, `Color`, `TrueColor`, `Linetype`, `Lineweight`, `LayerOn`, `Freeze`, `Lock`, `Plottable`, `Description` (all writable) | |
| a text style, a linetype, a dimension style | `Name` (writable on a linetype or dimension style, read only on a text style); `FontFile`, `Height`, `Width`, `ObliqueAngle` (all writable) of a text style; `Description` (writable) of a linetype | |
| a colour | `ColorIndex`, `ColorMethod` and `EntityColor` (writable), `Red`, `Green`, `Blue` | `SetRGB` |
| every entity | `Layer`, `Color`, `Linetype`, `LinetypeScale`, `Lineweight`, `Visible`, `TrueColor` (all writable) | `Delete`, `Erase`, `GetBoundingBox`, `Update`, `Highlight`, `Move`, `Copy`, `Rotate`, `ScaleEntity`, `Mirror`, `TransformBy`, `IntersectWith`; `Offset` on offsettable curves; `Explode` on explodable entities |
| a line | `StartPoint`, `EndPoint`, `Thickness` (writable), `Length`, `Angle`, `Delta` | |
| a circle | `Center`, `Radius`, `Diameter`, `Circumference`, `Area` (all writable) | |
| an arc | `Center`, `Radius`, `StartAngle`, `EndAngle` (writable), `StartPoint`, `EndPoint`, `ArcLength`, `TotalAngle`, `Area` | |
| a light-weight polyline | `Coordinates`, `Coordinate` (indexed by vertex), `ConstantWidth`, `Closed`, `Elevation` (all writable), `Length`, `Area` | `GetBulge`, `SetBulge`, `GetWidth`, `SetWidth`, `AddVertex` |
| a point | `Coordinates` (writable) | |
| an ellipse | `Center`, `MajorAxis`, `MajorRadius`, `MinorRadius`, `RadiusRatio`, `StartAngle`, `EndAngle` (writable), `MinorAxis`, `StartPoint`, `EndPoint`, `Area` | |
| a spline | `ControlPoints`, `FitPoints` (writable), `Degree`, `Closed`, `Area`, `IsPeriodic`, `IsPlanar` | |
| a region | `Area`, `Perimeter`, `Centroid` (two numbers in the UCS; `Region is not on the UCS plane` where it is off that plane), `Normal`, none writable | |
| a text | `TextString`, `Height`, `Rotation`, `StyleName`, `InsertionPoint`, `TextAlignmentPoint`, `Alignment`, `ScaleFactor`, `ObliqueAngle` (all writable; `Rotation` read only on aligned and fitted words, as in `setpropertyvalue`) | `FieldCode` |
| an MText | `TextString`, `Height`, `Rotation`, `StyleName`, `InsertionPoint`, `Width`, `AttachmentPoint` (all writable) | `FieldCode` |
| a block reference | `Name`, `InsertionPoint`, `Rotation`, `XScaleFactor`, `YScaleFactor`, `ZScaleFactor` (all writable), `EffectiveName`, `HasAttributes`, `IsDynamicBlock` | `GetAttributes`, `GetConstantAttributes`, `GetDynamicBlockProperties`, `ResetBlock`, `ConvertToStaticBlock` |
| a property of a dynamic block reference | `PropertyName`, `Description`, `ReadOnly`, `Show`, `UnitsType`, `AllowedValues`, `Value` (writable) | |
| an attribute of a reference | `TagString`, `TextString`, `Height`, `Rotation`, `InsertionPoint`, `StyleName`, `Invisible` (all writable), `Constant` | |
| an attribute definition | the same, and `PromptString` (writable) | |
| a dimension, a leader, a tolerance, a multileader, a table | `StyleName` (writable): a dimension is drawn in the style given with its overrides gone, even the style it has; a leader and a tolerance keep their overrides, and a multileader its own values while it takes the rest from the new style; a table is drawn anew, its rows grown to the words; a style the drawing has not is `Key not found` | |

An ellipse given a `MajorRadius` below its minor radius, or a `MinorRadius` above its major one, is refused with `Automation Error. General modeling failure` and left as it was (AutoCAD 2021, measured in acad.exe: a 10 by 5 ellipse given `MajorRadius` 3 or `MinorRadius` 12, whole or an arc, stays 10 by 5); a radius equal to the other makes a circle, and one over it by no more than 1E-7 of it is taken as equal (`MajorRadius` 4.9999999 gives 4.9999999 by 4.9999999, 4.999999 is refused). A radius of 0 or less is `Automation Error. Description was not provided.`; a `RadiusRatio` over 1 + 1E-7 or under 0 is `Automation Error. Invalid input`, 0 is `Automation Error. Degenerate geometry`, one up to 1 + 1E-7 is 1. `MajorRadius` and `MinorRadius` keep the angles (`StartAngle`, `EndAngle`) of an arc and move its parameters (`MinorRadius` 2 on the arc of parameters 0.5 to 2 of a 10 by 5 ellipse along (8, 6) keeps the angles 0.266647 and 2.312009 and gives the parameters 0.938788 and 1.751855), where `RadiusRatio` keeps the parameters and moves the angles.

Table collections (`Layers`, `Blocks`, `TextStyles`, `Linetypes` and `DimStyles`) support `vla-Add` (following the ActiveX reference, unmeasured in AutoCAD GUI: returning an existing record unchanged when one of that name is already present, including `Blocks`), and the properties of layers, text styles, linetypes, dimension styles and blocks are writable through the drawing's undo step, reusing the presenter's table editors (`CadLayerEditor`, `CadBlocks`, `CadLinetypes`, `CadTextStyleEditor`, `CadDimStyleEditor`) and their refusal rules (layer `0` cannot be renamed, the current layer cannot be frozen, `Continuous`/`ByLayer`/`ByBlock` and xref-dependent linetypes cannot be renamed, and `IAcadTextStyle.Name` stays read only). The entity creation (`Add*`, `InsertBlock`), transform (`Move`, `Copy`, `Rotate`, `ScaleEntity`, `Mirror`, `TransformBy`), `Offset`, `Explode`, `IntersectWith`, `Erase` and `IAcadPoint`/`IAcadEllipse`/`IAcadSpline`/`IAcadLWPolyline` members follow the ActiveX reference and OpenCAD2D's own choices (unmeasured in AutoCAD GUI: `vla-Mirror` honours `MIRRTEXT` alike in spaces and block definitions, in-block `vla-Copy` and `vla-Mirror` keep dynamic block parameter representations and XCLIP spatial filters through the same copy path as spaces, and error messages are OpenCAD2D's own). A member the table does not list is not defined as a `vla-` function. `vlax-dump-object` [lists the members it does](#vlax-dump-object) (showing `...Indexed contents not shown...` for indexed properties such as `Coordinate`, unmeasured in AutoCAD GUI).

```text
Command: (setq ly (vla-Add lays "Walls"))
#<VLA-OBJECT IAcadLayer 000001e4a7f3c180>
Command: (vla-put-Color ly 2)
nil
Command: (vla-put-LayerOn ly :vlax-false)
nil
Command: (vla-get-Description (vla-Item (vla-get-Linetypes doc) "Continuous"))
"Solid line"
```

#### Reading and writing

A property gives the value of its type: a Double a real, an integer property and an enumeration an integer, a String a string,
a Boolean `:vlax-true` or `:vlax-false`, a point or an array a variant, and an object a VLA-OBJECT. `GetAttributes` gives a
variant of type 8201, an array of objects. The old `vlax-get` and `vlax-invoke` give a variant or a safearray as a list and
a Boolean as -1 or 0.

```text
Command: (vla-get-Length o)
10.0
Command: (vla-get-StartPoint o)
#<variant 8197 ...>
Command: (vlax-safearray->list (vlax-variant-value (vla-get-StartPoint o)))
(0.0 0.0 0.0)
Command: (vlax-get o 'StartPoint)
(0.0 0.0 0.0)
Command: (vla-get-Visible o)
:vlax-true
Command: (vlax-get o 'Visible)
-1
Command: (vlax-get-property o "visible")
:vlax-true
Command: (vla-get-Name o)
; error: ActiveX Server returned the error: unknown name: Name
```

What a property takes depends on its type. A Double takes an integer or a real. An integer property takes a real or a
number in a string too and converts it as `vlax-variant-change-type` does, so `(vla-put-Color o 1.5)` sets 2, and a value
out of range is `Automation Error. Invalid argument color in IAcadEntity::put_Color`. A Boolean takes `:vlax-true` or `T` or
-1 for true and `:vlax-false` or 0 for false, and `nil` is `ActiveX Server returned an error: Parameter not optional`. A
point takes a variant or a safearray of three doubles; a list is `lisp value has no coercion to VARIANT with this type:` and
the list, and a safearray of two numbers is `Automation Error. Incorrect number of elements in SafeArray`. `vlax-put` of a
point is `Exception occurred` as it is in AutoCAD 2021, while `vlax-put` of a number or a Boolean works. A read-only
property written is `ActiveX Server returned an error: Type mismatch`. A layer, linetype, text style or block that is not
in the drawing is `Automation Error. Key not found`, where `entmod` would make the layer, and a layer is found by its name
in any case.

```text
Command: (vla-put-Color o 1)
nil
Command: (cdr (assoc 62 (entget l1)))
1
Command: (vla-put-Color o 256)
nil
Command: (assoc 62 (entget l1))
nil
Command: (vla-put-Color o 1.5)
nil
Command: (vla-get-Color o)
2
Command: (vla-put-Color o 300)
; error: Automation Error. Invalid argument color in IAcadEntity::put_Color
Command: (vla-put-Layer o "NoSuch")
; error: Automation Error. Key not found
Command: (vla-put-Layer o "off")
nil
Command: (vla-get-Layer o)
"Off"
Command: (vla-put-Layer o "0")
nil
Command: (vla-put-Visible o nil)
; error: ActiveX Server returned an error: Parameter not optional
Command: (vla-put-Visible o 0)
nil
Command: (vla-get-Visible o)
:vlax-false
Command: (vla-put-Visible o :vlax-true)
nil
Command: (vla-put-StartPoint o '(1 2 3))
; error: lisp value has no coercion to VARIANT with this type:  (1 2 3)
Command: (vla-put-StartPoint o (vlax-3d-point 1 2 0))
nil
Command: (cdr (assoc 10 (entget l1)))
(1.0 2.0 0.0)
Command: (vla-put-StartPoint o (vlax-make-safearray vlax-vbDouble '(0 . 2)))
nil
Command: (cdr (assoc 10 (entget l1)))
(0.0 0.0 0.0)
Command: (vla-put-StartPoint o (vlax-safearray-fill (vlax-make-safearray vlax-vbDouble '(0 . 1)) '(3 4)))
; error: Automation Error. Incorrect number of elements in SafeArray
Command: (vlax-put o 'StartPoint '(0 0 0))
; error: Exception occurred
Command: (vlax-put o 'Color 3)
nil
Command: (vlax-put-property o 'Length 5.0)
; error: ActiveX Server returned an error: Type mismatch
Command: (vla-put-Color o)
; error: too few actual parameters
Command: (vla-get-Color o o)
; error: Too many actual parameters
```

An entity's `TrueColor` is a copy of its colour, a new colour object at each read. `ColorMethod` is 192 for ByLayer, 193 for
ByBlock, 195 for an index and 194 for an RGB colour (with `Red`, `Green` and `Blue`), and `EntityColor` of a ByLayer colour
is -1073741824. `(vla-SetRGB tc 10 20 30)` makes the copy an RGB colour, and `Red`, `Green` and `Blue` read it. Changing
the copy changes nothing until it is put back with `vla-put-TrueColor`.

```text
Command: (vla-put-Color o 256)
nil
Command: (setq tc (vla-get-TrueColor o))
#<VLA-OBJECT IAcadAcCmColor 000001e4a7f3c900>
Command: (vla-get-ColorMethod tc)
192
Command: (vla-get-EntityColor tc)
-1073741824
Command: (vla-put-ColorIndex tc 5)
nil
Command: (vla-get-Color o)
256
Command: (vla-put-TrueColor o tc)
nil
Command: (vla-get-Color o)
5
```

`(vla-GetBoundingBox o 'lo 'hi)` sets the two quoted symbols to safearrays of three doubles, the lower and upper corners of
the entity's extents in the WCS, and gives `nil`; `vlax-invoke-method o 'GetBoundingBox 'lo 'hi` does the same. The old
`vlax-invoke` gives `nil` and sets nothing, and an argument that is no symbol sets nothing and is no error.

```text
Command: (vla-GetBoundingBox o 'lo 'hi)
nil
Command: (vlax-safearray->list lo)
(0.0 0.0 0.0)
Command: (vlax-safearray->list hi)
(10.0 0.0 0.0)
```

#### Identity, erased and released objects

Every read gives a new VLA-OBJECT, as AutoCAD 2021 does: `(eq o (vlax-ename->vla-object l1))` is `nil`, also for the
application, the document and the collections, and `equal` of two values of one object is `T`. A value stands for its
object, not for what the object was: `vla-Delete` erases the entity and the value then gives `Automation Error. Object was
erased`, `vlax-erased-p` is `T` and `vlax-vla-object->ename` is `nil`, while `entdel` of the name brings the object back and
the same value works again. `vlax-ename->vla-object` of an erased entity gives `nil`. `vlax-erased-p`, `vlax-read-enabled-p`
and `vlax-write-enabled-p` also accept non-entity drawing objects that carry handles (dictionaries, xrecords, layouts).

`vlax-release-object` gives 0 and the value is released: it prints as `#<VLA-OBJECT 0000000000000000>`,
`vlax-object-released-p` is `T`, and a read through it is `null interface pointer:` and that print. On a locked layer
`vlax-write-enabled-p` is `nil` and `vlax-read-enabled-p` `T`; a put or a `Delete` is `Automation Error. On locked layer`.

```text
Command: (eq o (vlax-ename->vla-object l1))
nil
Command: (equal o (vlax-ename->vla-object l1))
T
Command: (setq o2 (vlax-ename->vla-object l2))
#<VLA-OBJECT IAcadLine 000001e4a7f3ca20>
Command: (vla-Delete o2)
nil
Command: (vlax-erased-p o2)
T
Command: (vla-get-Layer o2)
; error: Automation Error. Object was erased
Command: (vlax-vla-object->ename o2)
nil
Command: (vlax-ename->vla-object l2)
nil
Command: (entdel l2)
<Entity name: 111>
Command: (vla-get-Layer o2)
"0"
Command: (setq o3 (vlax-ename->vla-object l3))
#<VLA-OBJECT IAcadLine 000001e4a7f3ca80>
Command: (vlax-release-object o3)
0
Command: (vlax-object-released-p o3)
T
Command: (vla-get-Layer o3)
; error: null interface pointer: #<VLA-OBJECT 0000000000000000>
Command: (setq ok (vlax-ename->vla-object lk))
#<VLA-OBJECT IAcadLine 000001e4a7f3cae0>
Command: (list (vlax-write-enabled-p ok) (vlax-read-enabled-p ok))
(nil T)
Command: (vla-put-Color ok 2)
; error: Automation Error. On locked layer
Command: (vla-Delete ok)
; error: Automation Error. On locked layer
Command: (vlax-curve-getEndPoint ok)
(10.0 14.0 0.0)
```

`ObjectID` and `OwnerID` are the value of the object's handle and of its owner's, so they are unique and stay as they are in
the drawing; AutoCAD's are small numbers it hands out as the drawing is opened.

#### Text, blocks and attributes

A TEXT is changed through its own fields and realigned as `entmod` does; a TextString that holds a field code makes a field,
and `FieldCode` gives the text with its codes, or the text itself where it has none. An MTEXT's `TextString` keeps its
format codes. A circle's `Area` is writable (the radius follows), a light-weight polyline's `Coordinates` takes a variant of
2n doubles and sets the vertices, and the `StartPoint` and `EndPoint` of an arc are read only.

```text
Command: (setq t1 (vlax-ename->vla-object tx))
#<VLA-OBJECT IAcadText 000001e4a7f3cb40>
Command: (vla-get-TextString t1)
"abc"
Command: (vla-FieldCode t1)
"abc"
Command: (vla-put-TextString t1 "abcd")
nil
Command: (cdr (assoc 1 (entget tx)))
"abcd"
Command: (vla-put-Height t1 5)
nil
Command: (cdr (assoc 40 (entget tx)))
5.0
Command: (vla-put-StyleName t1 "NoSuch")
; error: Automation Error. Key not found
Command: (vla-put-TextAlignmentPoint t1 (vlax-3d-point 9 20 0))
; error: Automation Error. Not applicable
Command: (setq c1 (vlax-ename->vla-object ci))
#<VLA-OBJECT IAcadCircle 000001e4a7f3cba0>
Command: (list (vla-get-Diameter c1) (vla-get-Circumference c1) (vla-get-Area c1))
(10.0 31.4159 78.5398)
Command: (vla-put-Area c1 100.0)
nil
Command: (vla-get-Radius c1)
5.6419
Command: (setq a1 (vlax-ename->vla-object ar))
#<VLA-OBJECT IAcadArc 000001e4a7f3cc00>
Command: (list (vla-get-TotalAngle a1) (vla-get-ArcLength a1) (vla-get-Area a1))
(1.5708 7.85398 7.13495)
Command: (vlax-get a1 'StartPoint)
(70.0 5.0 0.0)
Command: (vla-put-StartPoint a1 (vlax-3d-point 0 0 0))
; error: ActiveX Server returned an error: Type mismatch
Command: (setq p1 (vlax-ename->vla-object pl))
#<VLA-OBJECT IAcadLWPolyline 000001e4a7f3cc60>
Command: (vlax-get p1 'Coordinates)
(0.0 40.0 10.0 40.0 10.0 50.0)
Command: (vla-put-Closed p1 :vlax-true)
nil
Command: (vla-get-Length p1)
34.1421
```

A block reference gives `Name`, and `EffectiveName`, which is the name of a dynamic block's definition where `Name` is its
anonymous block (and `Name` otherwise). `GetAttributes` gives the reference's attributes as a variant of an array of objects;
`vlax-safearray->list` of its value is the list, and `vlax-invoke` gives the list at once. A reference with none gives an
array with upper bound -1, which `vlax-safearray->list` refuses with `Invalid index` while `vlax-invoke` gives `nil`.
`GetConstantAttributes` gives the constant attribute definitions of its block, as attribute objects. Writing an
attribute's `TextString` changes the ATTRIB of its reference, as the Properties palette does, and moving a reference
(`InsertionPoint`) moves its attributes. `vlax-ename->vla-object` of the name of an ATTRIB gives its object, and `entmod` of the
ATTRIB [changes it too](#entities-and-tables).

```text
Command: (setq bo (vlax-ename->vla-object bi))
#<VLA-OBJECT IAcadBlockReference 000001e4a7f3ccc0>
Command: (vla-get-ObjectName bo)
"AcDbBlockReference"
Command: (list (vla-get-Name bo) (vla-get-EffectiveName bo) (vla-get-HasAttributes bo) (vla-get-XScaleFactor bo))
("Tag" "Tag" :vlax-true 2.0)
Command: (setq at (vla-GetAttributes bo))
#<variant 8201 ...>
Command: (setq atl (vlax-safearray->list (vlax-variant-value at)))
(#<VLA-OBJECT IAcadAttributeReference 000001e4a7f3cd20>)
Command: (vlax-invoke bo 'GetAttributes)
(#<VLA-OBJECT IAcadAttributeReference 000001e4a7f3cd80>)
Command: (setq a (car atl))
#<VLA-OBJECT IAcadAttributeReference 000001e4a7f3cd20>
Command: (list (vla-get-ObjectName a) (vla-get-TagString a) (vla-get-TextString a) (vla-get-Height a))
("AcDbAttribute" "TAG1" "v30" 5.0)
Command: (vla-put-TextString a "NEW")
nil
Command: (cdr (assoc 1 (entget (entnext bi))))
"NEW"
Command: (setq ca (vlax-safearray->list (vlax-variant-value (vla-GetConstantAttributes bo))))
(#<VLA-OBJECT IAcadAttribute 000001e4a7f3ce40>)
Command: (list (vla-get-TagString (car ca)) (vla-get-Constant (car ca)))
("CTAG" :vlax-true)
Command: (setq bo2 (vlax-ename->vla-object bi2))
#<VLA-OBJECT IAcadBlockReference 000001e4a7f3cea0>
Command: (vla-get-HasAttributes bo2)
:vlax-false
Command: (vlax-safearray-get-u-bound (vlax-variant-value (vla-GetAttributes bo2)) 1)
-1
Command: (vlax-safearray->list (vlax-variant-value (vla-GetAttributes bo2)))
; error: ActiveX Server returned an error: Invalid index
Command: (vlax-invoke bo2 'GetAttributes)
nil
Command: (vla-put-Name bo "NoSuch")
; error: Automation Error. Key not found
```

#### Dynamic blocks

`GetDynamicBlockProperties` of a block reference gives the properties of the dynamic block it places as a variant of type 8201,
an array of `IAcadDynamicBlockReferenceProperty` objects, every property the block has, those the Properties palette hides
among them (the `Origin` of a linear parameter, shown by none); a reference that places no dynamic block gives an array with
upper bound -1 and no error, as `vlax-invoke` gives `nil` for it. A property has `PropertyName`, `Description` (`""` where the
parameter gives none), `ReadOnly`, `Show`, `UnitsType` (0 none, 1 an angle, 2 a distance, 3 an area), `AllowedValues` (a variant
8204 of variants: the visibility states or lookup labels, a flip's 0 and 1, none for a distance, which `vlax-get` gives as `nil`)
and `Value`, the only one that is written. The value is a variant of a double 5 for a distance or an angle in radians, of a string 8
for a visibility state or a lookup's label, of an integer 2 for a flip's state and of an array of two doubles 8197 for an `Origin`.
Each read gives new objects, so two reads of a property are not `equal`, and `vlax-erased-p` of one says `unable to get ObjectID`,
as AutoCAD's does; a property of a reference that was erased is `Automation Error. Object was erased`.

`vla-put-Value` takes a real or a variant of a double for a distance or an angle, a string for a state or a label and a variant of
an integer for a flip, and takes a distance to the parameter's value set as AutoCAD does: a door whose Width is 600 to 1 200 in
steps of 100 given 1130 reads 1100, given 5 reads 600 and given 99999 reads 1200, at once and before `vla-Update`, the reference
then placing an anonymous `*U` block (`EffectiveName` stays `DOOR`). A value of another type, an integer given for a distance
and a read only property are `Automation Error. Invalid input` (but a property a block properties table to match holds,
whose column repeats a value, reads read only and is set, as AutoCAD 2021 sets it), a label a lookup lacks too, while a state a visibility parameter
lacks is passed over with no error and nothing changed (AutoCAD 2021 does so); a reference on a locked layer is `Automation Error.
On locked layer` (AutoCAD 2021 gives that error but still changes the value, which here is left unchanged; `ResetBlock` and `ConvertToStaticBlock` on such a reference are refused the same way). `vlax-write-enabled-p` and `vlax-read-enabled-p` of a property are `unable to get ObjectID`, as AutoCAD answers: a property has no ID, ask the block reference. A put is one undo step of the evaluation. `ResetBlock` puts every property back to the block's own and the
reference back to the dynamic block (`Name` is `DOOR` again); on a reference that places no dynamic block it does nothing.
`ConvertToStaticBlock(name)` makes the reference place a new block of that name that draws what it draws now, and it is
no dynamic block's (`IsDynamicBlock` false, no property); an empty name makes an anonymous `*U` block, and so does a name that
starts with `*` (`*X`) while `*U9` and the like are `Automation Error. Invalid input`, as AutoCAD 2021 answers them. A name of a block
the drawing has (either case) is `Automation Error. Duplicate key`, one a block cannot have (`a/b`) `Automation Error. Invalid
input`, and on a reference that places no dynamic block it places a copy of its block under the name, keeping the block's
attribute flag, comments and extended data.

```text
Command: (setq ps (vlax-safearray->list (vlax-variant-value (vla-GetDynamicBlockProperties door))))
(#<VLA-OBJECT IAcadDynamicBlockReferenceProperty 000001e4a7f3cf00> #<VLA-OBJECT IAcadDynamicBlockReferenceProperty 000001e4a7f3cf60>)
Command: (mapcar 'vla-get-PropertyName ps)
("Width" "Origin")
Command: (vla-put-Value (car ps) (vlax-make-variant 1130.0 vlax-vbDouble))
nil
Command: (list (vlax-get (car ps) 'Value) (vla-get-EffectiveName door) (vla-get-IsDynamicBlock door))
(1100.0 "DOOR" :vlax-true)
Command: (vla-put-Value (car ps) (vlax-make-variant "abc" vlax-vbString))
; error: Automation Error. Invalid input
Command: (vla-ResetBlock door)
nil
Command: (vla-get-Name door)
"DOOR"
```

These rows match the full AutoCAD 2021 on DOOR, SIGN, NEEDLE and PANEL made by `define_dynamic_block`, but for the number of an
anonymous block (AutoCAD names the first `*U2`, a drawing here `*U1`) and for `ConvertToAnonymousBlock`, which is not built; an
integer given where AutoCAD turns it to the text `"5"` for the name of `ConvertToStaticBlock` is a type error here.

#### Text boxes

`(textbox elist)` is the box of the words of a TEXT, ATTRIB or ATTDEF (measured by its tag, group `2`, as in AutoCAD 2021; `MTEXT` returns `nil`, including synthetic MTEXT lists) — including entities in block definitions, synthetic text lists without an entity name such as `'((1 . "Hello") (40 . 2.5))` using `TEXTSIZE` and `TEXTSTYLE` defaults, group `71` backwards/upside-down flips, aligned text normalized to its local baseline, and overrides such as `subst` of group `1`, `3`, `40`, `41`, `51` or `7` (or group `2` for an ATTDEF, where group `1` is ignored) — as though it stood unturned at its insertion point: the lower
left and upper right corners, relative to that point. AutoCAD 2021 gives `((0.0 0.0 0.0) (6.66667 2.5 0.0))` for `abc` 2.5
high in the font `txt`. The box of a TrueType text is the ink of its letters, not the run of the pen, from the left of
the first letter to the right of the last, though a letter between them reaches farther ("f." in Times New Roman Italic ends
at its dot); words of
spaces alone give `((0.0 0.0 0.0) (0.0 0.0 0.0))`. The presenter measures the words in the fonts of the drawing, its support folders and Windows'
Fonts folder, so the same text in Arial 2.5 high gives `((0.0 -0.0409277 0.0) (5.63097 2.5 0.0))`; a letter the TrueType font
lacks takes the box AutoCAD 2021 gives it (`\U+2205` 100 high in Arial reaches 104.8 by 87.3), and a font of symbols is
measured as it is drawn (the corners may differ from AutoCAD's: 100 high, measured, by under 0.1 in Wingdings and up to 5.4
in Symbol). A TrueType font that is not found
gives a box guessed from the height and the count of letters (0.6 of the height a letter). It gives `nil` for words in an
SHX font it cannot find and for something that is no text, and `bad DXF group` for a list with invalid group entries.
`vla-GetBoundingBox` of a TEXT, MTEXT, ATTRIB, ATTDEF or block reference borrows the same fonts so its box matches the words,
falling back to the insertion point where no font is found. The fonts include the Fonts folder shipped beside the program, so a style in the built-in
`opencad2d.shx` is measured as AutoCAD 2021 measures it: the box takes the points the arcs of its letters reach, as well
as their strokes, so `ABC123` 10 high gives `((1.0 -0.629921 0.0) (42.2488 10.7063 0.0))` and 100 high
`((10.0 -6.29921 0.0) (422.488 107.063 0.0))`, the arcs of the C, 2 and 3 running 0.63 below the baseline and 0.71 above
the capitals' top.

#### Selection sets

The `SelectionSets` of the document are sets that a routine names, kept apart from the sets of `ssget` and from the drawing.
`(vla-Add sets name)` makes an empty one (a name already there is `Automation Error. The named selection set exists`, and
names are case-sensitive: `"ghss"` is another set than `"GHSS"`), and `Item` takes the name or an index. `Count`, `Item` and
`vlax-for` read the set. `Clear` empties it, and `Delete` takes it out of the collection, after which its value is `Automation
Error. Selection Set was deleted`. `AddItems` takes a variant and `RemoveItems` a safearray of objects.
`SelectAtPoint pt [types data]` adds the object a pick at the point finds, once however often it is called; the point is a
variant or a safearray, a list being the coercion error. `Select mode [p1 [p2 [types data]]]` takes 0 for a window, 1 for a
crossing, 3 for the previous selection, 4 for the last and 5 for all, with the filter as a safearray of integer codes and
one of values; the fence and polygon modes are not there. The names `acSelectionSetAll` and the like are the constants `(vl-load-com)` binds:
`(vla-Select ss acSelectionSetAll)` selects every entity.

```text
Command: (setq sss (vla-get-SelectionSets doc))
#<VLA-OBJECT IAcadSelectionSets 000001e4a7f3cf00>
Command: (setq ss (vla-Add sss "GHSS"))
#<VLA-OBJECT IAcadSelectionSet 000001e4a7f3cf60>
Command: (vla-Add sss "GHSS")
; error: Automation Error. The named selection set exists
Command: (vla-SelectAtPoint ss (vlax-3d-point 5 0 0))
nil
Command: (vla-SelectAtPoint ss (vlax-3d-point 5 0 0))
nil
Command: (vla-get-Count ss)
1
Command: (vla-Item ss 0)
#<VLA-OBJECT IAcadLine 000001e4a7f3cfc0>
Command: (vla-SelectAtPoint ss '(5 0 0))
; error: lisp value has no coercion to VARIANT with this type:  (5 0 0)
Command: (vla-Clear ss)
nil
Command: (vla-Select ss 5)
nil
Command: (vla-get-Count ss)
11
Command: (vla-Clear ss)
nil
Command: (vla-Select ss 0 (vlax-3d-point -1 -1 0) (vlax-3d-point 11 3 0))
nil
Command: (vla-get-Count ss)
1
Command: (vla-Clear ss)
nil
Command: (vla-Select ss 5 nil nil (vlax-safearray-fill (vlax-make-safearray vlax-vbInteger '(0 . 0)) '(0)) (vlax-safearray-fill (vlax-make-safearray vlax-vbVariant '(0 . 0)) '("LINE")))
nil
Command: (vla-get-Count ss)
4
Command: (vla-Delete ss)
nil
Command: (vla-get-Count ss)
; error: Automation Error. Selection Set was deleted
Command: (vla-Item sss "GHSS")
; error: Automation Error. Key not found
```

`ActiveSelectionSet` of the document is a set named `"CURRENT"` that holds the last selection `ssget` or a command made, a new
value at each read: FDVAL's iteration after an `ssget` reads it. `PickfirstSelectionSet` is `"PICKFIRST"` and holds the
pick-first selection. Reading either adds it to `SelectionSets`. `vla-Delete` of the active set does no harm: the next read
holds the previous selection again.

```text
Command: (setq gx (ssget "_X"))
<Selection set: 2>
Command: (setq ass (vla-get-ActiveSelectionSet doc))
#<VLA-OBJECT IAcadSelectionSet 000001e4a7f3d020>
Command: (list (vla-get-Name ass) (vla-get-Count ass))
("CURRENT" 11)
Command: (setq gw (ssget "_W" '(-1 -1) '(11 3)))
<Selection set: 3>
Command: (vla-get-Count (vla-get-ActiveSelectionSet doc))
1
Command: (vla-get-Name (vla-get-PickfirstSelectionSet doc))
"PICKFIRST"
```

#### Layouts, variables and the view

`Layouts` of the document is a collection of the tabs, Model first at index 0, then the layouts in the order of their tabs:
`(vla-get-Count (vla-get-Layouts doc))` is 3 in a drawing with the layouts Layout1 and Second (Model, Layout1, Second), `Item` takes a name in any case or an index
(`Key not found` and `Description was not provided.` as for the other collections), and `Add` with a name makes a layout at the end,
the sheet `ISO A3` on its side as `-LAYOUT New` makes it, and does not show it; a name in use is an `Automation Error.` with the
words of the refusal. A layout has `Name`, `TabOrder` (Model 0), `ModelType` (`:vlax-true` for Model) and `Block`, the block of its
sheet. `ActiveLayout` is the layout of the tab shown; put with a layout it shows that tab, as setting CTAB does.

`(vla-GetVariable doc "LTSCALE")` is a variant of the type the variable has: 2 for a whole number (3 where it is beyond 16 bits), 5 for a
real, 8 for a text, an array of doubles for a point; a name no variable has is `Automation Error. Invalid argument`.
`(vla-SetVariable doc "LTSCALE" 2.5)` takes a number, a text or a variant of one and sets the variable as `setvar` does, the same
refusals being the same `Automation Error. Invalid argument`. `(vla-Regen doc acAllViewports)` gives `nil` and does nothing: the
window draws every change as it is made. `(vla-ZoomExtents app)` shows the drawing as ZOOM Extents does, one step of undo.
The other zooms are ZOOM's own: `ZoomAll`, `(vla-ZoomWindow app p1 p2)`, `(vla-ZoomCenter app center height)`,
`(vla-ZoomScaled app n type)` with `acZoomScaledAbsolute` (ZOOM n), `acZoomScaledRelative` (nX) or
`acZoomScaledRelativePSpace` (nXP), and `ZoomPrevious`.

#### Handles, saving, purging and commands

`(vla-HandleToObject doc handle)` gives the object of a handle and `(vla-ObjectIdToObject doc id)` of an `ObjectID` (here
the number of the handle); a handle nothing has is `Automation Error. Unknown handle`. `(vla-PurgeAll doc)` purges every
named object nothing uses, nested ones too, as -PURGE All with no verifying; registered applications and objects of no length
stay. `(vla-Save doc)` saves to the drawing's file (`The drawing has no file yet: save it with SaveAs.` where it has none),
and `(vla-SaveAs doc path [type])` to another, replacing a file that is there: the `acSaveAsType` numbers of DXF R12 and of
DWG and DXF 2000 to 2018 are written, with no type the extension decides (`.dxf`, else a DWG of 2018), and any other type,
templates among them, is `Invalid argument`, as is a path that ends in a separator, or a `.dwt` or `.dws` name with no type. The third
argument, `vSecurityParams`, is left out or `nil`: passwords and signatures are not supported. What the DWG or DXF left out
is told as QSAVE and SAVEAS tell it. In the app, `vla-SaveAs` is the window's Save As without its questions: a file open as
another drawing is refused (`... is open as another drawing; close it first.`), and the drawing is listed under its new file
with the autosave copies of the old one removed. The Block Editor, REFEDIT and a dry run refuse these as they refuse the
commands.

`(vla-SendCommand doc text)` types the text on the command line once the routine has ended, a space and the end of a line each
Enter, as in a script; the end of the text is an Enter too, where AutoCAD leaves a last word typed with none. The characters
27 (Esc) and 3 (Ctrl+C) cancel, dropping a word no space has entered: `(strcat (chr 27) (chr 27) "_.LINE 0,0 5,0  ")` leaves
the open command and draws the line. A word that is refused says why and the next one is read, as when typed ahead. An empty
text does nothing. More than 100 texts, one sending the next, are stopped with a line that says so. A text sent by a reactor
from inside an event, as `vlr-saveComplete` of the window's own save, is held: it is typed when a command or routine ends
and the Command prompt is free, never into a command you have open, and is dropped if the drawing closes first. What
`vlr-lispWillStart`, `vlr-sysVarWillChange` or `vlr-unknownCommand` sends is typed after the form, the change or the line;
what `vlr-beginClose` sends is dropped. Where a script's routine sends a text that starts another script, the rest of the
text is typed once that script has run.

`ModelSpace`, `PaperSpace` and a block also make `AddPolyline` (a heavy polyline from a flat array of points, at the
elevation of the first), `AddEllipse`, `AddRay`, `AddXline`, `AddSolid`, `AddAttribute` (height, mode, prompt, point, tag,
value; a mode of 32, several lines, is refused) and the dimensions `AddDimAligned`, `AddDimRotated`, `AddDimRadial` and `AddDimDiametric`, in the current dimension
style and with their pictures. AutoCAD's console has no object model, so these follow the ActiveX reference and the type
library of AutoCAD 2021, and the words of their errors are the presenter's.

They also make, with the parameters in AutoCAD's order: `AddSpline` (fit points and the two end tangents, a tangent of
`(0 0 0)` being none; the spline `SPLINE` makes), `AddHatch` (pattern type 0 to 2, name, associative; no gradient object)
with `AppendOuterLoop`, `AppendInnerLoop` (an array of objects that bound an area) and `Evaluate`, `AddLeader` (points, an
MTEXT, tolerance or block reference or `nil`, the type 0 to 3 of `acLineNoArrow` to `acSplineWithArrow`), `AddMInsertBlock`,
`Add3DPoly`, `Add3DFace`, `AddTable` (point, rows, columns, row height, column width, in the current table style),
`AddMLine` (in the current multiline style, scale and justification) and the dimensions `AddDimAngular` (vertex, two end
points, point of the words), `AddDim3PointAngular`, `AddDimOrdinate` (point, end of the leader, `:vlax-true` for the X
datum) and `AddDimArc`. The picture of an ordinate dimension made here has its words on the leader, where `DIMORDINATE`
puts them beside it. `Alignment` and `TextAlignmentPoint` are those of attributes and attribute definitions too.

What is added is read and filled: a dimension gives its `Measurement` (an angle in radians: 1.5708 for a right angle), a
hatch its `NumberOfLoops` and `Area`, and a table its `Rows` and `Columns`, with `GetText` and `SetText` of a cell, counted from
nought: `(vla-SetText table 1 2 "Parts")`.

```text
Command: (setq h (vla-AddHatch ms 1 "ANSI31" :vlax-true))
Command: (vla-AppendOuterLoop h (vlax-safearray-fill (vlax-make-safearray vlax-vbObject '(0 . 0)) (list circle)))
```

`Documents` of the application holds the drawing the routine runs in (`Count`, `Item`, `vlax-for`). `Dictionaries` of the
document are the entries of the named object dictionary (`Count`, `Item` by name or index, `Add` of an empty one); a
dictionary has `Name`, `Count`, `Item` and `GetObject`. `Preferences` of the application has `Files` (`SupportPath`,
`PrinterStyleSheetPath`, `TemplateDwgPath`, `TempFilePath`, read only; `TemplateDwgPath` is the folder of the templates
that come with the program), `Selection` (`PickFirst`, `PickAdd`, `PickAuto`, `DisplayGrips`, `GripSize`,
`GripColorSelected`, `GripColorUnselected`, `PickBoxSize`) and `Display` (`CursorSize`). Each of the latter is the system
variable of that setting: `PickBoxSize` and `CursorSize` are the app's, not there in a session with no window.

AutoCAD 2021's console has no object model, so these members follow AutoCAD's reference and the probes of the other members;
the words of the errors above are the presenter's, not measured.

#### The current layer and the undo marks

`ActiveLayer` put with a layer's object sets CLAYER. `StartUndoMark` and `EndUndoMark` are UNDO Begin and End: the steps
between them are one `U`, and an `EndUndoMark` with none open does nothing.

```text
Command: (vla-put-ActiveLayer doc (vla-Item (vla-get-Layers doc) "Off"))
nil
Command: (getvar "CLAYER")
"Off"
Command: (vla-put-ActiveLayer doc (vla-Item (vla-get-Layers doc) "0"))
nil
Command: (vla-EndUndoMark doc)
nil
```

### Undo of typed forms

The changes made by forms typed one after the other at the Command prompt, with no command between them, are **one** undo
step, as AutoCAD 2021 gave it, whatever made them: `entmake`, `entdel`, `setvar` of a drawing variable, `entmod` and the
object functions. Two `vla-put-Color` forms typed in turn, two `entmake` forms, `setvar DIMSCALE 2` then `3`, an `entmake`
and a `vla-put-Color` after it, or a `setvar` and an `entmod`, are each taken back by one `U`. A command between two forms
ends the run, and what is typed after the command is part of that command's step, as AutoCAD 2021 does: REGEN, `entmake`,
LINE, `entmake` and three `U` take the LINE and the `entmake` after it, then the first `entmake`, then everything earlier. A
command that changes nothing, `REGEN` for one, leaves a step of no edits, as AutoCAD counts it, and the form after it joins
that step: REGEN, `entmake` and `U` take the `REGEN` and the `entmake` together. A command that changes nothing and that AutoLISP ran with `command` is the exception: the form
after it is a step of its own. `U` and `REDO` make no step: the forms typed after them
join the step that is last again, and the next `U` takes both. What forms change before the drawing has a step or an UNDO
Mark belongs to the drawing as it was opened: `U` takes it back and writes `Everything has been undone`, and `REDO`
typed after that `U` answers `REDO must immediately follow the U or UNDO command.`. Nothing is lost: the Redo button and
Ctrl+Y (`MREDO 1`) and `MREDO All` put it back, the first of them together with the step undone before it, and so does the
`REDO` of an `UNDO 10` or an `UNDO Back` that took commands with it (AutoCAD 2021). `setvar` in AutoLISP, of any variable
and of the value it has already, does leave nothing to redo, as there: after `U`, a routine, a reactor or a typed form
that calls `setvar` takes the Redo with it. Commands, the ribbon and the palettes call no `setvar`, so drawing with the
mouse alone never loses a Redo this way. `StartUndoMark` and `EndUndoMark` around forms make one step
of those too. A form that changes nothing between two forms does not separate them. What a `c:` command changes outside any command, and the forms typed after it, join the steps before them in the same way.

```text
Command: (setq o (vlax-ename->vla-object l1))
#<VLA-OBJECT IAcadLine 000001e4a7f3c060>
Command: (vla-get-Color o)
256
Command: (vla-put-Color o 3)
nil
Command: (vla-put-Color o 4)
nil
Command: U
(Lisp Expression)
Command: (vla-get-Color o)
256
Command: (vla-put-Color o 5)
nil
Command: REGEN
Regenerating model.
Command: (vla-put-Color o 6)
nil
Command: U
(Lisp Expression)
Command: (vla-get-Color o)
5
Command: U
(Lisp Expression)
Command: (vla-get-Color o)
256
```

No undo group stays open between the forms, so autosave, the remote server and the block editor see a drawing at rest, and an
edit of the Properties palette made between two forms is a step of its own.

### COM to other programs is refused

`vlax-get-or-create-object`, `vlax-create-object` and `vlax-get-object` start or reach another program, Excel for one, and
the presenter does not. Each is an error that says so, with the function's name and the program given:

```text
Command: (vlax-get-or-create-object "Excel.Application")
; error: vlax-get-or-create-object: COM to other programs is not supported by OpenCAD2D: "Excel.Application"
Command: (vl-catch-all-error-message (vl-catch-all-apply 'vlax-create-object '("Excel.Application")))
"vlax-create-object: COM to other programs is not supported by OpenCAD2D: \"Excel.Application\""
Command: (vlax-import-type-library :tlb-filename "x.tlb")
; error: vlax-import-type-library: type libraries are not supported by OpenCAD2D
Command: (vlax-get-or-create-object 5)
; error: bad argument type: (or stringp symbolp): 5
```

It is an error and not `nil` for every program, where AutoCAD gives `nil` for one it cannot find, so that a routine's
`*error*` runs and says why; a routine that tests the result for `nil` and carries on without Excel needs
`vl-catch-all-apply`. The `vlax-put-property`, `vlax-invoke-method` and `vla-put-Visible` calls such a routine makes on
Excel's objects are never reached.

### vlax-dump-object

`(vlax-dump-object obj)` writes the interface of an object, what it is, and each property it has with its value, in
alphabetical order, `(RO)` after a name that cannot be set, and gives `T`; a second argument that is not `nil` adds the methods
with the number of their parameters:

```text
Command: (vlax-dump-object (vlax-ename->vla-object (entlast)) T)
; IAcadLine: AutoCAD Line Interface
; Property values:
;   Angle (RO) = 0.463648
;   Application (RO) = #<VLA-OBJECT IAcadApplication 000001e4a7f3c2a0>
;   Delta (RO) = (10.0 5.0 0.0)
;   EndPoint = (10.0 5.0 0.0)
;   Layer = "0"
;   Length (RO) = 11.1803
;   Visible = -1
; Methods supported:
;   Delete (0)
;   GetBoundingBox (2)
;   Highlight (1)
;   Update (0)
T
```

The values are written as `prin1` writes them: a Boolean as -1 or 0, a point as a list, a string in quotes. The line after the
interface's name is the one AutoCAD's type library gives (`A logical grouping of data, similar to transparent acetate overlays
on a drawing` for a layer, `An AutoCAD drawing` for the document); an interface not listed in the source is worded as
`AutoCAD Arc Interface` is. AutoCAD lists every member of an interface and the presenter those of its own object model (the
table of this section), so a dump has fewer lines. An empty property value prints as `nil`, and a property whose getter raises
an error (`LispException`) is skipped. A value that is no object is `bad argument type: VLA-OBJECT 5`.

### What is parked in the ActiveX stage

The `vlr-` functions, with `vl-load-reactors` and `vlax-queueexpr`, are [built](#reactors). The `vlax-ldata-` functions are
[built](#data-kept-in-the-drawing). These are not defined, and a call is `; error: no function definition: NAME`: the others
listed here.
`vlax-add-cmd`, `vlax-remove-cmd` and the product keys are [defined and refused](#functions-of-autocad-alone). `GetXData` and `SetXData`,
`SelectOnScreen`, a selection by fence or polygon and `Utility` are not there either: a `vla-` function of
one of them is not defined, or where its name is defined for another object, it is `unknown name`.

Where the presenter differs from the full AutoCAD 2021 that measured it:

- A typed form, or a routine, whose `(command ...)` changed nothing leaves its undo group open until the next command, as
  AutoCAD 2021 (see the editing guide). Not as there: in a script the group closes at the next command of the script,
  where AutoCAD keeps it until the script ends, and a command a form ran that did change something is worded as that
  command (`SETVAR`), where AutoCAD writes `(Lisp Expression) GROUP`.
- `vla-put-Length` and its like are defined for the writable members of the objects listed above only; AutoCAD defines a
  `vla-put-` name once any object has a writable member of it, so `(type vla-put-Length)` is `SUBR` there and `nil` here.
- `Item` of a model space or a block takes an integer; AutoCAD also takes a handle in a string.
- A `c:` routine that runs several commands, some of which change nothing, is worded and divided by AutoCAD 2021 by a rule the
  presenter does not have (measured with a routine of `(command "ID")`, `(command "DIST")` and `(command "LINE")` in
  every order): an empty command is a step of its own here, worded "GROUP name" for the first and "GROUP (Lisp Expression)"
  for the later ones, and `U` takes one step at a time. AutoCAD joins an empty command with the changing one after it in
  some places (ID, LINE: one `U` for both, "(Lisp Expression) GROUP name"; ID, ID, LINE: three) and writes the word GROUP before
  the second empty command of a routine in some orders and not in others (ID, DIST: "(Lisp Expression)" for the DIST;
  ID, DIST, ID: "GROUP (Lisp Expression)" for the last). Eight orders were measured and no rule that fits them all was found, so
  the presenter words an empty command by one rule and divides it the same way everywhere; a routine of one command, or
  of commands that all change something, is as AutoCAD words it.
- `ObjectID` and `OwnerID` are handle values, and a TEXT of a font the presenter cannot find has no box.
- A ProgID that does not exist is `nil` in AutoCAD and an error here, as above.

## Reactors

A reactor is a list of reactions that Visual LISP keeps for a drawing: an event name and the function that answers it. The 46
`vlr-` functions are defined, with the arguments, the messages and the print forms AutoCAD 2021 gave them. AutoCAD has them only
after `(vl-load-com)`, and the presenter has them from the start, so that a routine that opens with `(vl-load-com)` and one that
does not both load. The keywords they take (`:vlr-command-reactor`, `:vlr-commandWillStart`) evaluate to themselves, as in
AutoCAD, and print in the case AutoCAD spells them in, whatever case they were typed in.

```
Command: (setq r (vlr-command-reactor "tag" '((:vlr-commandWillStart . cb) (:vlr-commandEnded . cb))))
#<VLR-Command-Reactor>
Command: (vlr-reactions r)
((:VLR-commandEnded . CB) (:VLR-commandWillStart . CB))
Command: (vlr-type r)
:VLR-Command-Reactor
```

The nineteen constructors make a reactor and add it, so that `vlr-added-p` is `T` straight away; `(vlr-add r)` of a reactor that is
added gives `nil`, and `(vlr-remove r)` gives the reactor and leaves it usable, `vlr-add` putting it back. The data and the
reactions are optional: `(vlr-command-reactor)` is a reactor with none. `vlr-reactors` lists the reactors added as a list of
groups, each the kind's keyword and then its reactors, the newest first and the kind of the newest first; the reactors of a kind
answer an event oldest first, and one added again goes last. `vlr-reactions` lists the reactions the last one set first, with
the callback as an upper-case symbol; a callback given as a string is the symbol of that name, and the function is looked up when
the event comes, so a function defined or changed later is the one called. `(vlr-reaction-set reactor event callback)` sets
or replaces one reaction and gives the callback's name as an upper-case string. A reaction a kind does not have is
`invalid reaction name: :VLR-modified`, `vlr-reaction-names` lists the names of a kind or of a reactor, and `(vlr-types)`
lists all nineteen reactor kind keywords. `vlr-remove-all`
removes every reactor, or those of a kind, and gives what it removed in the shape of `vlr-reactors`.

### The events that fire

| Reactor | Events | The callback gets |
|---|---|---|
| command, editor | `:vlr-commandWillStart` before the first prompt, `:vlr-commandEnded`, `:vlr-commandCancelled` (Esc), `:vlr-unknownCommand` before the message of an unknown name | `(reactor ("LINE"))`: the name of the command in capitals, without `_`, `.` or the alias; also for a command a routine starts with `command`, and for a transparent `'ZOOM`, which has its own pair |
| lisp, editor | `:vlr-lispWillStart`, `:vlr-lispEnded`, `:vlr-lispCancelled` | `(reactor ("(+ 1 2)"))` and `(reactor nil)`: the text of the form as typed, once for each form of a line, `("(C:T1)")` for a function typed as a command, `("(load \"x.lsp\")")` for a load, and for no form inside a loaded file; lispEnded comes with or without an error, lispCancelled only for Esc at a get function, before it |
| sysvar, editor | `:vlr-sysVarWillChange`, `:vlr-sysVarChanged` | `(reactor ("LTSCALE"))` and `(reactor ("LTSCALE" T))`; a `setvar` of the same value fires both, one of a variable that is read only, unknown or given a value it refuses (`(setvar "LTSCALE" "abc")`, `(setvar "PICKBOX" -5)`) fires none |
| dwg, editor | `:vlr-beginSave`, `:vlr-saveComplete`, `:vlr-beginClose` | `(reactor ("C:\\dwg\\a.dxf"))` with the full path, and `(reactor nil)` for the close |
| object | `:vlr-modified`, `:vlr-erased`, `:vlr-unerased` of an object it owns | `(object reactor nil)`: the VLA object first |
| acdb | `:vlr-objectAppended`, `:vlr-objectModified`, `:vlr-objectErased`, `:vlr-objectUnErased` | `(reactor (object))`; the object is an entity, or a layer, style, block record... or an entity of a block definition |
| docmanager | `:vlr-documentCreated`, `:vlr-documentToBeActivated`, `:vlr-documentBecameCurrent`, `:vlr-documentToBeDeactivated`, `:vlr-documentToBeDestroyed` | `(reactor (document))`: one VLA drawing object, that of the reactor's own drawing; the events of every drawing are heard |
| deepclone | `:vlr-beginDeepClone` before the copies are made, `:vlr-beginDeepCloneXlation` once they are and `:vlr-endDeepClone` after it, for each copy of `COPY`, `MIRROR`, `ROTATE` or `SCALE` that keeps the original, `-BLOCK`, `-WBLOCK`, `-INSERT` of a file, XBIND, and an external reference attached, reloaded or bound; `:vlr-abortDeepClone` where the copy failed | `(reactor (db))` for the first (this drawing's object, where AutoCAD gives its database), `(reactor (0))` for the second (AutoCAD gives a pointer to the id map, which AutoLISP cannot use), `(reactor nil)` for the third |
| insert | `:vlr-beginInsert`, `:vlr-otherInsert`, `:vlr-endInsert` of `-INSERT` of a file, the INSERT dialog and the pastes (`PASTECLIP`, `PASTEBLOCK`, `PASTEORIG`); `:vlr-abortInsert` where the insert failed | `(reactor (db "grid" nil))` for the first (this drawing, the block's name, nil for the other drawing), `(reactor (db nil))` for the second, `(reactor (db))` for the third |
| wblock | `:vlr-wblockNotice`, `:vlr-beginWblockId` (a block), `:vlr-beginWblockPt` (objects) or `:vlr-beginWblock` (the whole drawing), `:vlr-otherWblock`, `:vlr-endWblock` of `-WBLOCK`, `WBLOCK` and `COPYCLIP`; `:vlr-abortWblock` where it failed | `(reactor (db))` for the notice; `(reactor (nil db handle))` for a block (the block record's handle as a whole number), `(reactor (nil db (x y z)))` for objects (the base point), `(reactor (nil db))` for the whole drawing and for `:vlr-otherWblock`; `(reactor (nil))` for the end. AutoCAD gives the drawing written first and the open drawing second; the drawing written is nil here, as is the parameter of the `:vlr-beginDeepClone` of a wblock |
| xref | `:vlr-xrefSubcommandAttachItem`, `OverlayItem`, `ReloadItem`, `UnloadItem`, `DetachItem`, `BindItem` and `PathItem`; for an attach, an overlay and a reload `:vlr-beginAttach`, `:vlr-otherAttach` and `:vlr-endAttach` | `(reactor (phase ...))`: the phase 0 at the start of the operation, 2 and 3 around each reference, 4 at the end, 5 and 6 where an attach stopped; see below. `(reactor (db "path" nil))` for `:vlr-beginAttach` (the path the reference saves), `(reactor (db nil))` for `:vlr-otherAttach`, `(reactor (db))` for `:vlr-endAttach` |
| undo | `:vlr-undoSubcommandNumber`, `Mark`, `Back`, `Begin`, `End`, `Auto`, `Control` | `(reactor (0 3))` for `U` and `UNDO 3` (0 and the number of steps), `(reactor (0))` for the options Mark, Back, Begin and End, `(reactor (4 T))` for Auto On (`nil` for Off), `(reactor (4 2))` for Control All (1 One, 0 None) |

Every other reaction name of the nineteen kinds is accepted and stored, and never fires: the DXF, window, toolbar, mouse, linker, miscellaneous and
document manager lock mode events (`:vlr-documentLockModeChanged`: AutoCAD raises them for every command and form), the open and DXF events of the
drawing, `:vlr-beginInsertM`, `:vlr-beginWblockObjects`, the xref reactions `:vlr-beginRestore`, `:vlr-endRestore`, `:vlr-abortRestore`, `:vlr-redirected` and
`:vlr-comandeered` (AutoCAD raises them for the references it restores or moves ids of, which have no counterpart here), and the object events the presenter does not raise
(`:vlr-openedForModify`, `:vlr-subObjModified`, `:vlr-copied`, `:vlr-goodbye` ...). A callback for them is never called. AutoCAD 2021's console raised the insert, wblock and
begin and end xref reactions too but could not deliver them (the callbacks crashed with an access violation, as its console has no database object to give); its window did, and the
order and parameters here are the window's (probe ev5, `gui/ev_run_full.txt`).

The deep clone, insert, wblock and xref reactions come between `:vlr-commandWillStart` and `:vlr-commandEnded` and after the handlers of C# of the same moment
([the copy events](plugins.md#copy-events)). `COPY` of one line gives `:vlr-commandWillStart`, `:vlr-beginDeepClone`, `:vlr-beginDeepCloneXlation`, `:vlr-endDeepClone`,
`:vlr-commandEnded`, and a `COPY` of several copies one pair for each. `-INSERT` of a file gives `:vlr-beginInsert`, `:vlr-beginDeepClone`, `:vlr-otherInsert`, the
Xlation, `:vlr-endDeepClone`, `:vlr-endInsert`; `-WBLOCK` gives `:vlr-wblockNotice`, `:vlr-beginDeepClone`, `:vlr-beginWblockId` (or `Pt`, or the plain one), `:vlr-otherWblock`, the
Xlation, `:vlr-endDeepClone`, `:vlr-endWblock`. The database of these reactions is this drawing's object (`(vla-get-fullname db)` names it), and the other drawing, which
AutoCAD gives its second database, is `nil` here; of a wblock the drawing written, which AutoCAD gives first, is `nil`. The xref reaction of an operation has the phase as its first parameter, as AutoCAD 2021 gave it
(measured in its window): for `-XREF Attach` and `Overlay` `(0 nil)` when the operation starts, then `(2 "C:\\x\\grid.dxf")` with `:vlr-beginAttach`, the deep clone events,
`(3 "C:\\x\\grid.dxf")`, `:vlr-otherAttach` and `:vlr-endAttach`, all before the insertion point is asked, and `(4 nil)` at the end; where the attach stopped (Esc at the insertion point)
`(5 nil) (6 nil)` come in its place; for `Reload` `(0 0)`, `(2 handle)`, `:vlr-beginAttach`, the deep clone, `:vlr-otherAttach`, `(3 handle)`, `:vlr-endAttach`, `(4 0)`, where handle is the
handle of the reference's block record as a whole number (AutoCAD gives an id of its own that AutoLISP cannot use either: the handle `64` is `100`), and for a file that is gone
`(0 0) (2 handle) (6 handle) (4 0)` and nothing else (AutoCAD also reports `commandFailed` for that reload, where the command here does not fail); for `Detach` `(0 0)`, `(2 handle)`, `(3 handle)`, `(4 0)`; for `Bind` `(0 0)`, `:vlr-beginDeepClone`, `(2 handle)`, `(3 handle)`, the
Xlation and end, `(4 0)`; XBIND gives the same with the phase 8 in the place of 2 for a layer and 7 for a block (what AutoCAD put after the phase of an XBIND was 42 and 43 where the records' handles were 166 and 1C hex, an id of AutoCAD's own: the value here is the record's handle and is not pinned) (a dimension style, a linetype and a text style give the operation and the
deep clone only: their phase is not measured); `Path` gives `(0 0 nil)`, `(2 handle path)`, `(3 handle path)` and `(4 0 nil)`, where AutoCAD also reloads the reference inside them, which here is not done.
AutoCAD's `Unload` also raised `ReloadItem` between its own phases, which here is not raised. The undo reactions are told before the steps are taken back (a callback of
`:vlr-undoSubcommandNumber` reads the drawing as it was) and `REDO` fires none; AutoCAD .NET has no event for them, so they are for AutoLISP only. `UNDO Control` Combine and Layer fire none.

The command events hold for every command, typed, started by a routine or by a script. `:vlr-commandFailed` fires when a command
stops with an error of the presenter (`*Error* ...` in the history); AutoCAD 2021 fired it for a `-XREF` that failed
(`commandFailed ("-XREF")`), and which other failures fire it there has not been measured, so what fails here is not matched
to what fails there. An object reactor hears an entity changed by an edit, an erase and the undo
of one (`U` after ERASE is `:vlr-unerased`); an erased owner stays in the reactor until it is removed. A database reactor hears
the same for every entity of the drawing: an entity made, an entity changed, an erase, an undo. A routine that brings an
entity back with a second `entdel` makes a new object, which is `:vlr-objectAppended`. The records of the tables (a layer made by `-LAYER Make`
or `entmake`, a text or dimension style, a view, a block record) and the entities inside the block definitions (what `-BLOCK` copies into one, a file inserted,
`entmake` of a BLOCK) are told too: `:vlr-objectAppended` for what is new, `:vlr-objectErased` for what is gone (`-PURGE`, a layer deleted), `:vlr-objectUnErased` for what
`U` brings back, and the callback gets the layer, style or block record as a VLA object; a record that is changed and stays (a layer given a colour) is not
told, and the dictionaries are not. The database reactors and the C# events `CadDocument.ObjectAppended`, `ObjectModified` and
`ObjectErased` are told by one rule ([Object events](plugins.md#object-events)), so that they never disagree: an entity there both before
and after a step is modified, one only there after it is appended, one only there before it is erased, one a step adds and erases again
is not reported, and the entities of one step are heard by handle in numeric order (`9`, `A`, `10`). A step taken back before its command
ended (the Undo option inside `OFFSET`, `TRIM` or `FILLET`, a command that fails, `BCLOSE` discarding what the Block Editor drew) is heard as the
undo of what it had raised, as `U` is (the Undo option inside `LINE` erases the segment as an edit, so it is an ordinary `:vlr-objectErased`); an
object put in the place of one of its own handle (`PEDIT` making a POLYLINE lightweight, `JOIN`, `PLINE` at `PLINETYPE` 0) is `:vlr-objectModified`;
the handlers of C# are called first.

A system variable set by the SETVAR command, typed alone or set by the command named after it (`LTSCALE`, `PDMODE`) fires the
two events one after the other once its value is set, with the value already changed in the first, and only where the value
changed: AutoCAD fires them for the same value too, which here `setvar` and `CadEditor.SetVariable` do. `setvar` and `CadEditor.SetVariable`
check the value first: one the variable refuses fires neither event (`sysVarChanged` is never given `nil`), and the callback of
`:vlr-sysVarWillChange` of a `setvar` that runs while a form is evaluated is queued, so it reads the value already changed
(`(getvar "LTSCALE")` gives 3.0 in the callback of `(setvar "LTSCALE" 3.0)`, where AutoCAD 2021 gave 1.0). A variable whose own
setter checks and writes a text or point in one step (`CLAYER`, `DIMBLK`, `SNAPUNIT`) or that AutoLISP may write though SETVAR may not
(`TEXTJUSTIFY`) runs `:vlr-sysVarWillChange` after the write when set through `CadEditor.SetVariable` or Remote (earlier builds ran it before
the write, the callback reading the old value). The
variables a command changes itself fire both too, once the step of the command has written them and between `:vlr-commandWillStart` and `:vlr-commandEnded`, as AutoCAD 2021 does
(`CLAYER` by `-LAYER Set` or `Make`, `CECOLOR` by `-COLOR`, `CELTYPE`, `TEXTSTYLE`, `FILLETRAD`, `CHAMFERA` and `CHAMFERB`, `PLINEWID`, `UCSNAME`, `TILEMODE` by `-LAYOUT Set` and
the others [Events](plugins.md#events) lists): a variable whose value the step left as it was fires nothing, `:vlr-sysVarWillChange` reads the new value, and the variables AutoCAD
changes in passing (`QTEXTMODE`, `ANGDIR`) and `CLAYOUT` (not a variable here) fire none.

The events of C# are raised at the same points, whether or not a reactor exists, and a handler of C# runs before the callbacks of
the reactors for the same event ([Events](plugins.md#events)).

### When a callback runs

- An event raised while nothing is evaluated (a command typed at the Command prompt) runs its callbacks at once, as an
  evaluation of their own: no line is echoed, what they write goes to the command line, and what they change joins the step of the
  command that is running or is one step named after the event. `:vlr-commandWillStart` runs before the command asks anything, so a
  callback that sets `CLAYER` puts what the command makes on that layer.
- An event raised while a routine is evaluated, by a `command`, an `entmod`, a `setvar`, is queued and its callbacks run as soon as
  that call returns, before the routine's next form: in `(progn (princ "A") (command "_.LINE" "0,0" "10,0" "") (princ "B"))` the
  callback of `:vlr-commandWillStart` writes between `A` and `B`, and so does that of `:vlr-commandEnded`, after the line is made.
- An event raised while a routine waits at a get function is answered before the routine goes on.
- An event a callback raises (a `setvar` in a callback of `:vlr-sysVarChanged`) waits until the callback is done, so that callbacks
  never nest; a chain of more than 1 000 callbacks in one run is stopped with `; error: reactor cascade stopped` and a line in the
  log (AutoCAD has no limit and would go on).
- An error in a callback is what it is anywhere: `*error*` is called with the message where the routine defined it, and otherwise
  `; error: divide by zero` is written after what the callback wrote. The command that raised the event goes on, and the reactor
  stays. A callback of the wrong number of arguments is `; error: too few arguments` or `too many arguments`, and one that names
  no function `; error: no function definition: NAME`.
- A callback may not start a command: `command` is `; error: AutoCAD command rejected: "_.POINT"` and `command-s` is
  `; error: Unknown (command-s) failure.`, while `vl-cmdf` gives `nil`, starts nothing and lets the callback go on (AutoCAD 2021's
  console). Everything else works, `entmake`, `setvar` and `entmod` among it. A get function in a
  callback that runs inside an evaluation waits for the user, as AutoCAD's does; in one that runs at once, for an event of a typed
  command, it is `AutoCAD rejected function` (AutoCAD waits there, the presenter cannot).

### The rest of the functions

`vlr-data` and `vlr-data-set` keep any value with the reactor. `vlr-owners`, `vlr-owner-add` and `vlr-owner-remove` are for an
object reactor, the owners objects of the drawing (`vlr-owner-add` and `vlr-owner-remove` return the owner object): any other reactor is `bad argument type: Object reactor: #<VLR-Command-Reactor>`,
and an owner that is no object `parameter is not a valid dispatch interface (IDispatch) argument: 1`. `vlr-pers` marks a reactor
persistent and `vlr-pers-p`, `vlr-pers-list` and `vlr-pers-release` read and clear the mark (`vlr-pers-release` returns `nil` when the reactor is not persistent). **The mark is kept for the session
only**: nothing is written to the drawing and nothing is read back, so a routine must make its reactors again when it loads, as
the common ones do. `vlr-pers-dictname` is `"VL-REACTORS"`, `(vlr-pers-activate ...)` gives `nil`, and `(vlr-document r)`
checks that `r` is a reactor and gives `nil`. `vlr-notification` and `vlr-set-notification` keep
`active-document-only` or `all-documents` and do nothing with it: a reactor belongs to the drawing whose routine made it, as
AutoCAD's does when the notification is `active-document-only`. `vlr-trace-reaction` writes `; Reaction: :VLR-commandWillStart;
argument list: (...)`, `vlr-beep-reaction` writes nothing, `vlr-current-reaction-name` is the keyword of the callback running and
`nil` outside one. `vl-load-reactors` gives the symbol with no name and does nothing, and `vlax-queueexpr` takes a string and gives
`nil` without running it: AutoCAD's console never did, and its window's idle loop was not measured.

What is parked: the mouse (double click) and document manager lock mode events, the events of the other kinds that never fire, and reactors saved
in the drawing.

## Dialogs (DCL)

The fifth stage is the dialogs of a routine. A routine writes a DCL file (Dialog Control Language, the text AutoCAD reads
a dialog from), loads it with `load_dialog`, makes a dialog with `new_dialog`, fills it with `set_tile` and `start_list`,
says what each tile does with `action_tile`, and runs it with `start_dialog`. The window shows it at once, drawn in the
presenter's own colours at the sizes AutoCAD 2021 draws a dialog, and the routine goes on when the dialog ends.

AutoCAD 2021's console cannot open a dialog: `load_dialog` gives `-1` for every file there and `new_dialog` gives `nil`. So
what a dialog does was measured in two ways. Five probe files typed into the console (the 22 functions are all SUBRs, the
text of their argument errors, their values where no dialog is open, the `$` variables, and `entmod` of an attribute) and
three runs of the full AutoCAD 2021 with its window, with clicks and keys sent to the dialogs it showed and a screenshot
and the position of every control written out (loading errors, the values of every tile kind, the exits, the actions, nested
dialogs, errors in an action, and the size of every tile). Where neither measured a thing, the test beside it says so: it
follows AutoCAD's own DCL help, or it is the presenter's choice. The 435 tests of the dialog, attribute and `nentsel` classes of the
Cad suite and the 71 of the window take their expected values from those runs, and each says in a comment which.

### The language

A DCL file is a list of definitions, `name : parent { ... }`, and `@include "file"` lines (a trailing `;` is optional, as in AutoCAD 2021). Inside the braces come
attributes (`label = "Text:";`), tiles (`: edit_box { ... }`) and the names of tiles with nothing of their own added
(`ok_cancel;`). Comments are `// ...` to the end of the line and `/* ... */`; white space is free; names are letters,
digits and `_`, not starting with a digit, and, as in AutoCAD, **upper and lower case are different**: `get_tile "Text"`
does not find the key `text`. A value is a string in double quotes (with `\"`, `\\`, `\n` and `\t`), a whole number
(with optional `+`/`-`), a real (including scientific notation such as `5e-1` or `1.5e2`) or a bare name (`true`,
`centered`, `left`). A file is read as UTF-16 (when marked by a UTF-16 BOM), UTF-8, or the machine's ANSI code page
where it is not UTF-8, which is how `write-line` has written it.

A definition's parent is a tile kind or another definition, and a tile takes its parent's attributes and children and
lays its own over them: after `my_ok : ok_button { label = "Go"; }` the tile `my_ok;` is the OK button with the label
`Go`, still with the key `accept`. `default_dcl_settings` is predefined alongside the standard tiles so
`dcl_settings : default_dcl_settings { audit_level = 3; }` loads cleanly, and disabling a cluster disables every tile
inside it. `@include "other.dcl"` reads another file, looked for as the including file's folder
first, then as `load_dialog` looks, exposing definitions written before the `@include` and from earlier includes to later ones; `.dcl` is added where the
name has no extension. `@include "base.dcl"` adds nothing,
since the predefined tiles are always there, and `@include "acad.dcl"` reads AutoCAD's own `acad.dcl` where the
support folders have one (the presenter ships none).

The predefined tiles are written out for the presenter from the description in AutoCAD's help, not copied: `row`, `column`,
`boxed_row`, `boxed_column`, `radio_row`, `radio_column`, `boxed_radio_row`, `boxed_radio_column`, `concatenation`,
`paragraph`, `text_part`, `spacer_0` and `spacer_1`, the buttons `default_button`, `retirement_button`, `ok_button` (key
`accept`, label `"  OK  "`, `is_default`), `cancel_button` (key `cancel`, `is_cancel`), `help_button` and `info_button`, the
exit rows `ok_only`, `ok_cancel`, `ok_cancel_help`, `ok_cancel_help_info`, `ok_cancel_help_errtile` and `ok_cancel_err`,
`errtile` (a text with the key `error`), `image_block`, `icon_image`, `edit12_box` and `edit32_box`. **A file that defines
one of these names is refused**, as AutoCAD refuses its own `base.dcl` when it is loaded again.

Every tile kind of AutoCAD's DCL is read:

| Kind | What it is | `get_tile` gives |
|---|---|---|
| `dialog` | the window; `label` is its title, `initial_focus` the key of the tile that starts with the focus | |
| `row`, `column`, `boxed_row`, `boxed_column` | clusters that lay their tiles left to right or top to bottom; a boxed one has a border and its label | `nil` |
| `radio_row`, `radio_column`, `boxed_radio_row`, `boxed_radio_column` | a cluster of `radio_button`s of which one is on | the key of the button that is on, `""` for none |
| `concatenation`, `paragraph` | text parts laid side by side or one over the other | `nil` |
| `button` | a push button; `is_default` and `is_cancel` mark the exits | `nil` |
| `edit_box` | a line of text; `edit_width` characters wide, `edit_limit` characters long (132 where not given), `password_char` hides it | its text |
| `list_box` | a list; `multiple_select`, `tabs`, `tab_truncate`, `allow_accept` | the chosen items from 0, `"0 2"`; `""` for none |
| `popup_list` | a drop-down list | one index from 0, `"0"` before a choice where it has items |
| `toggle` | a check box | `"0"` or `"1"` |
| `radio_button` | a button of a radio cluster | `"0"` or `"1"` |
| `text`, `text_part`, `errtile` | text; `is_bold` | what it shows: its `value` once it has one, else its `label`; an `errtile` `""` |
| `image`, `image_button` | a picture the routine draws with `fill_image` and `vector_image`; `aspect_ratio` | `nil` |
| `slider` | a bar between `min_value` (0) and `max_value` (10000) with `small_increment` and `big_increment`; vertical with `layout = vertical` | an integer in range |
| `spacer`, `spacer_0`, `spacer_1` | room between tiles | `nil` |

`width` and `height` count characters, 6 pixels wide and 13 high as AutoCAD counts them: a list box with `width = 20` is
120 pixels wide and an image with `height = 4` is 52 high. `fixed_width`, `fixed_height`, `alignment`,
`children_alignment`, `children_fixed_width`, `children_fixed_height`, `horizontal_margin`, `vertical_margin`, `is_enabled`,
`is_tab_stop`, `mnemonic` and `action` are read. An attribute the presenter does not know is kept, and `get_attr` still
gives it.

### Loading a file and its messages

`(load_dialog file)` gives a whole number, 1 for the first file of a drawing and one more for each file loaded after it (a
file loaded twice gets two numbers, as in AutoCAD), and `-1` for a file that is not there. A full path is that file; any
other name, with a relative folder or without, is looked for in the support folders and the Lisps folder, and first in the
current folder and beside the drawing where LEGACYCODESEARCH is 1 ([Trusted folders and
SECURELOAD](#trusted-folders-and-secureload)), so a `.dcl` beside a routine in `Lisps` is found; `.dcl` is added
where the name has no extension. `(unload_dialog id)` forgets the file and gives `nil`; dialogs already made from it keep
their own copy.

A file with a mistake is not loaded: the presenter shows AutoCAD's message in an alert, which a window shows as a box and a
headless session writes on the command line, and `load_dialog` gives `-1`. The words are AutoCAD's, measured in the full
AutoCAD 2021, where it has them: a syntax error is `syntax error.` and the symbol, a `;` left out is `missing semicolon.`,
and a tile that is not defined is a semantic error. A file that defines a predefined name is
`warning: redefining object.` with the name.

```text
Command: (load_dialog "stray.dcl")          ; the second line is  label = Edit;;
Error in dialog file
"C:\Users\you\AppData\Local\Temp\stray.dcl", line 2:
syntax error.
Symbol: ";".
-1
Command: (load_dialog "nosemi.dcl")         ; an edit_box { key = "x" } with no ; before its brace
Error in dialog file
"C:\Users\you\AppData\Local\Temp\nosemi.dcl", line 2:
missing semicolon.
-1
Command: (load_dialog "nothing.dcl")        ; the file is  d : nothing { }
Semantic error(s) in DCL file C:\Users\you\AppData\Local\Temp\nothing.dcl.
Tile "nothing" is not defined.
-1
Command: (load_dialog "row.dcl")            ; the file is  row : column { }
Error in dialog file
"C:\Users\you\AppData\Local\Temp\row.dcl", line 1:
warning: redefining object.
Symbol: "row".
-1
```

AutoCAD's second line of the semantic error is `See file acad.dce for details.`, and it writes that file; the presenter
writes no `acad.dce` and says which tile it could not find instead. A name that is not on the search path is `-1` with no
message, as in AutoCAD.

A session with no window, as the console, has no dialogs: `(new_dialog "name" id)` gives `nil` whatever the file. Unlike
the console, `load_dialog` there still reads the file and finds its mistakes, so a routine can be checked for them
headless.

### The 22 functions

An argument of the wrong kind is checked before anything else, with or without a dialog, and is AutoCAD's own error
(measured in the console): `(get_tile 5)` is `bad argument type: stringp 5`, `(mode_tile "a" 1.5)` is `bad argument type:
fixnump: 1.5`, `(get_tile)` is `too few arguments`, `(get_tile "a" "b")` is `too many arguments`.

| Function | What it does | What it gives |
|---|---|---|
| `(load_dialog file)`, `(unload_dialog id)` | read a file, forget it | the number, `-1`; `nil` |
| `(new_dialog name id [action [point]])` | makes the dialog `name` of file `id`; `action` is the action of every tile that has none, `point` a list of two numbers for the top left corner on the screen, `'(-1 -1)` the centre | `T`; `nil` for an unknown name or number, for a dialog with no exit tile (no key `accept` or `cancel`, no `is_default` or `is_cancel`), and in a session with no window |
| `(start_dialog)` | shows the dialog and waits for it to end | the status, below |
| `(done_dialog [status])` | ends the dialog when the action that calls it returns | the top left corner of the window in screen pixels, `(743 461)`; `(100 120)` for a dialog given that point; `(0 0)` with no dialog |
| `(term_dialog)` | ends every open dialog | `nil` |
| `(action_tile key "forms")` | the forms to run when the tile is used; `""` takes the action away | `T`, for a missing key too |
| `(get_tile key)`, `(set_tile key value)` | read or put a tile's value as a string | the value; the value given |
| `(mode_tile key mode)` | 0 enables, 1 disables, 2 gives the focus, 3 selects the text of an edit box, 4 turns the highlight of an image button over; another number does nothing | `nil` |
| `(get_attr key attribute)` | the attribute as the DCL file has it: `(get_attr "txt" "label")` is `"&Text:"` and `(get_attr "txt" "edit_width")` is `"20"`, a prototype's too, a string's `\n` a real new line | the text; `""` for an attribute that is not there |
| `(client_data_tile key data)` | keeps a string, given to the tile's actions as `$data` | the data |
| `(start_list key [operation [index]])`, `(add_list item)`, `(end_list)` | fill a list box or popup list: 3 starts a new list (the default), 2 appends, 1 replaces the item at `index` | the key, for any tile with one; the item; `nil` |
| `(start_image key)`, `(fill_image x y width height colour)`, `(vector_image x1 y1 x2 y2 colour)`, `(slide_image x y width height name)`, `(end_image)` | draw in an image, in pixels from its top left corner, in an ACI colour 0 to 255 or `-2` (the background of the picture), `-15` (the dialog's), `-16` (its text), `-18` (its lines) | the key; the colour; the colour; `nil`; `nil` |
| `(dimx_tile key)`, `(dimy_tile key)` | the width and height of a tile in pixels as the dialog lays it out | a whole number; `0` for a missing key |

With no dialog open, which is also where `new_dialog` gave `nil`: `get_tile`, `set_tile`, `action_tile`, `mode_tile`,
`client_data_tile`, the list and the image functions give `nil`, `get_attr` gives `""`, `dimx_tile` and `dimy_tile` give `0`,
`done_dialog` gives `(0 0)`, `start_dialog` gives `0` and `term_dialog` gives `nil`. With a dialog open, a key that no tile has
gives the same values except for `action_tile` (which returns `T`), `start_image` (which returns the key string), and
`fill_image` / `vector_image` (which return the colour integer while drawing nothing).
All of this is AutoCAD's console's own, measured. In a dialog the values are those the full AutoCAD 2021 gave:

- A `toggle` keeps any text set in it (`"7"` reads back as `"7"`); a `slider` clamps to its range (500 in a slider up to
  100 is `"100"`, -5 is `"0"`).
- A multiple-selection `list_box` **adds** to its choice when set: `"0 2"` and then `"4 1"` read back as `"0 1 2 4"`; an index
  past the end is ignored and `""` clears the choice. A `radio_button` set to `"1"` moves the cluster's value, and the
  cluster set to a key moves the buttons.
- `set_tile` on a button gives the value but `get_tile` of a button is still `nil`. `set_tile` of a key no tile has is `nil`.
- `start_list` with operation 3 or 2 keeps a popup's `"0"`; operation 1, replacing item 0, makes it `""`.
- `edit_limit` stops typing, not `set_tile`: a text put in is not cut.

`slide_image` draws nothing and gives `nil`; see [what is not there](#what-is-parked-in-the-dialog-stage).

### Running a dialog

`(start_dialog)` shows the dialog and runs what the user does until it ends, then gives the status: 1 for OK, 0 for Cancel
or Esc, the number given to `done_dialog`, and -1 where `term_dialog` ended it. Each use of a tile first puts its value
into the tile, so `get_tile` in the action sees it, and then finds the action: the tile's `action_tile` forms, else its
`action` attribute in the DCL, else for a radio button its cluster's, else the `action` given to `new_dialog`. The forms
are read and run in the routine's environment: an action sees the routine's local variables, as in AutoCAD, which scopes
dynamically.

```lisp
(defun c:ed ( / path f id text status)
  (setq path (vl-filename-mktemp "ed.dcl") f (open path "w"))
  (write-line "ed : dialog { label = \"Edit text\";" f)
  (write-line "  : edit_box { key = \"txt\"; label = \"&Text:\"; edit_width = 60; allow_accept = true; }" f)
  (write-line "  ok_cancel; }" f)
  (close f)
  (setq id (load_dialog path))
  (if (new_dialog "ed" id)
    (progn
      (set_tile "txt" "old text")
      (action_tile "accept" "(setq text (get_tile \"txt\")) (done_dialog 1)")
      (setq status (start_dialog))
      (princ (strcat "\nstatus " (itoa status) ", text " (vl-prin1-to-string text))))
    (princ "\nno dialog"))
  (unload_dialog id)
  (vl-file-delete path)
  (princ))
```

Typing `new text` into the box and pressing OK prints `status 1, text "new text"`. Pressing Cancel prints `status 0, text
nil`: the routine's `accept` action never ran, and Cancel closed the dialog with 0 without any action of its own. The same
dialog on the command line of a session with no window prints `no dialog`.

**How a dialog ends** (the full AutoCAD 2021, g1 to g3):

- A tile with `is_default` or the key `accept` and no action ends the dialog with 1; with an action, the action runs and the
  dialog ends only if the action calls `done_dialog`. An accept action that does not call it **keeps the dialog open**, for
  Enter and for a click.
- **`(done_dialog)` with no status gives 0**, also from the OK action: a routine that means 1 writes `(done_dialog 1)`. The
  status is the dialog's, and the position `done_dialog` gives is that of the window when it closed.
- A tile with `is_cancel` or the key `cancel` runs its action, if it has one, and then closes the dialog with 0 if the action
  did not end it: a cancel action that only restores a value, and never calls `done_dialog`, still closes the dialog. Esc
  and the close box of the window do the same. `ok_only` is an OK that is also `is_cancel`, so Esc in it closes with 1.
- The `action` given to `new_dialog` serves OK and Cancel when they have none: OK runs it and the dialog stays open,
  Esc runs it and closes with 0.
- Enter in an edit box without `allow_accept` runs the box's action with `$reason` 1 and the dialog stays; with
  `allow_accept` it presses the default tile, whose action sees `$key` `"accept"` and `$reason` 1. Enter elsewhere presses
  the button that has the focus, else the default one.
- A box whose text was changed and which still has the focus when the dialog closes gets its action first, with `$reason` 2.
  (The order after the exit tile's action is the presenter's choice.)
- `(done_dialog)` before `(start_dialog)` gives `(0 0)` and does nothing; the dialog is then shown. Calling `(start_dialog)`
  again after the dialog has ended gives `0` without showing it again, since closing removes it from the open-dialog stack.
- `(done_dialog)` called by an action ends the dialog whose action it is, also where the action has made another dialog with
  `new_dialog` since (its tile functions then work on the new one, but the status and the end are the action's dialog's), and
  where it started one that has ended; with dialogs shown inside one another each action ends its own.

**What an action sees.** Inside an action, `$key` is the tile's key, `$value` its value after the use, `$reason` why it ran,
`$data` the client data or `nil`, and `$x` and `$y` the point of a click in an image button, in the pixels of the tile, and
0 for every other tile. They are unbound again when the action ends, and unbound before any dialog, as in AutoCAD.
`$reason` is 1 for a tile picked, a box left by Enter, and a choice made, 2 for an edit box left with a changed text, 3 for
a slider dragged, and 4 for a double click in a list box or an image button.

```lisp
(setq *log* nil)
(defun note (s) (setq *log* (cons s *log*)))
(defun c:pick ( / path f id status)
  (setq path (vl-filename-mktemp "pk.dcl") f (open path "w"))
  (foreach l '("pk : dialog { label = \"Pick\";"
               "  : list_box { key = \"tags\"; label = \"Tags\"; multiple_select = true; width = 20; height = 6; }"
               "  : toggle { key = \"all\"; label = \"All blocks\"; }"
               "  : radio_row { key = \"mode\";"
               "    : radio_button { key = \"a\"; label = \"A\"; }"
               "    : radio_button { key = \"b\"; label = \"B\"; } }"
               "  ok_cancel; }")
    (write-line l f))
  (close f)
  (setq id (load_dialog path))
  (new_dialog "pk" id)
  (start_list "tags")
  (mapcar 'add_list '("PART" "MARK" "LEN" "QTY"))
  (end_list)
  (set_tile "mode" "b")
  (foreach k '("tags" "all" "mode")
    (action_tile k "(note (list $key $value $reason))"))
  (action_tile "accept" "(note (list $key (get_tile \"tags\") (get_tile \"all\") (get_tile \"mode\"))) (done_dialog 1)")
  (setq status (start_dialog))
  (princ (strcat "\nstatus " (itoa status)))
  (princ "\nlog: ") (prin1 (reverse *log*))
  (princ "\nafter: ") (prin1 (list $key $value))
  (princ))
```

With the first and third items chosen, the toggle turned on, the first radio button clicked and OK pressed, it prints

```text
status 1
log: (("tags" "0 2" 1) ("all" "1" 1) ("mode" "a" 1) ("accept" "0 2" "1" "a"))
after: (nil nil)
```

The two radio buttons have no action of their own, so the cluster's action ran, with `$key` the cluster's key `"mode"` and
`$value` the key of the button on, `"a"`; a radio button with an `action` of its own runs that one only. A button's
action sees `$value` `"1"`, and a click puts `$x` and `$y` in it (66 and 11 for the centre of a button 132 by 22).

### Dialogs inside dialogs, and errors

`new_dialog` and `start_dialog` inside an action open a child over its parent, which stays shown and takes no input until
the child ends. `(term_dialog)` in the child's action ends both, and both `start_dialog` calls give -1:

```text
Command: NEST
outer -1, inner -1
no dialog now: (nil (0 0) 0 nil)
```

A routine that must pick a point while its dialog is open does what AutoCAD's routines do: the action calls `(done_dialog 2)`,
`start_dialog` gives 2, the routine calls `getpoint`, and makes the dialog again.

**An error in an action, and input in an action, end the whole evaluation**, as they do in AutoCAD 2021 (g2, g3): every open
dialog is closed and the routine is stopped, and a `vl-catch-all-apply` around `start_dialog`, or around the call inside the
action, does not catch it. An action `(car 5)` in a routine that runs `(vl-catch-all-apply 'start_dialog nil)` prints
`; error: bad argument type: consp 5` and the forms after it in the routine never run. The same ends a routine that calls
`command`, `vl-cmdf`, a `get` function, `entsel`, `nentsel`, `nentselp` without a point or an interactive `ssget` while a
dialog is open: `; error: AutoCAD rejected function`. `alert` and `getfiled` work in an action, since they are windows of
their own. (`getpoint` in an action was not measured and is treated as `command`; `*error*` is not run after such an
error, which the full AutoCAD run did not reach either.)

### The window

A dialog is a window over the presenter's own, owned by it and not in the taskbar, titled with the dialog's `label` and
placed at the point given to `new_dialog` or centred over the window (a maximized window on a second monitor has it centred on that
monitor's work area, not the first's). Every other window of the app takes no input while a dialog is shown, as AutoCAD's dialogs are
modal to the whole application: a floating palette cannot start a command and the taskbar cannot close the window under a routine that waits,
and each has its input back when the dialog ends (a window that took none before the dialog still takes none after it). A dialog opened from an action is shown over the one it came from. The tiles are laid out at AutoCAD 2021's
sizes and drawn as the presenter draws its own dialogs: the buttons, boxes and lists of the application's theme, text in
Segoe UI 12 pixels, a default button in the primary colour, disabled tiles greyed, and an image without a colour
dark. Tab goes through the tiles in the order of the file (not `is_tab_stop = false` ones), `&` in a label marks the access
key, and an edit box that has the initial focus shows its text selected, as AutoCAD's does.

The sizes were measured in the full AutoCAD 2021, in pixels, with the border and title of the window counted:

- Heights: a button 22, an edit box 19, a popup list 21, a toggle 15, a radio button 19 (a row of them in a box 48), a
  text 13, a slider 17, a line of a list 13 (a list `height = 6` with a label has a tile 68 high and a list 54).
- An OK button is 49 by 22 and a Cancel 55 by 22: the text and 16, or `width` characters and 1 if that is more. An
  `edit_box` with `edit_width = 60` has a box 372 wide, after its label; with `edit_width = 20`, 132, and the label `&Text:`
  is 31 wide, so the tile is 163 by 19. Tiles of a column that are not fixed stretch to its width; an image, an image
  button and buttons keep theirs.
- A dialog of an edit box with its label `Text:`, a `spacer_1` and `ok_cancel` is 433 by 109, with the box at 47,37, OK at
  151,73 and Cancel at 228,73 in the window. A dialog of a text 219 wide, a `spacer`, a multiple-selection list box, a `spacer` and
  `ok_cancel` is 249 by 227. `ok_cancel` alone is 162 by 93, with OK at 16,46 and Cancel at 93,46, 28 pixels apart; a
  dialog with a tile of every kind is 339 by 438.
- The room between tiles, as AutoCAD gives it: a `spacer_1` takes 9 pixels, a bare `spacer` 4, and a spacer has no margin
  above or below; a text stands 2 pixels from the top of its slot and 6 from the bottom; an exit row has 15 pixels above and
  17 below it in a dialog of many tiles, and the error tile of an exit row stands 28 below OK.
- `dimx_tile` and `dimy_tile` give the tile's size as the window draws it: 49 for OK. A window-less
  session lays out with a font it does not have and gives 52 for the same OK, and 402 for the edit box with `edit_width =
  60` and the label `&Text:`, where the window gives 403.

AutoCAD's own dialog text is about 0.9 of the width of Segoe UI 12 pixels, so a text of a dialog is a little wider here
than in AutoCAD (a text of 219 pixels there is 242 here). The sizes of the controls and their positions are AutoCAD's.

### Driving a dialog from a script

Only the presenter's window shows dialogs. A program that hosts a `CadCommandSession` in a window of its own gets `nil`
from `new_dialog`, as the console does. For tests, and to run a routine that has a dialog headless, the library has an
internal script host that answers a dialog from a list of steps instead of from the user, one to a line: `type key
"text"`, `enter [key]`, `click key [x y]`, `dblclick key [index]`, `select key [index ...]`, `slide key value [drag]`,
`esc`, `close` and `dump`. It logs `open`, `dump` (every tile with a key and its value), `close` with the status and
`refused` for a step on a tile that is missing or disabled; a dialog still open when the steps run out is closed as Esc
does. The 22 functions behave as they do with a window, and a routine that is run with it ends the way it would for a
user who does those things. The test projects reach it through `InternalsVisibleTo`, and the comparison harness of the
repository runs a routine in AutoCAD 2021 with a stand-in of the 22 functions and in the presenter with this host, and
compares the drawings and the transcripts.

### What is parked in the dialog stage

- `slide_image` draws nothing and gives `nil`, writing `slide_image: slides are not supported by OpenCAD2D yet`
  once for the dialog; the presenter has no slide reader. A dialog with an icon still works.
- The colour tiles and dialogs of `acad.dcl` (its own file, read where it is found), `audit_level`, the file `acad.dce`,
  `fixed_width_font` (kept for `get_attr` only; controls always draw in Segoe UI), the DIASTAT variable, and
  dialogs larger than the screen.
- Measured with real mouse clicks in the full AutoCAD 2021 on a probe dialog of our own (L9): a `multiple_select` list is an
  extended list (a plain click replaces the choice, Ctrl toggles an item, Shift takes a range, the value always lists the
  items from 0 up), a double click gives `$reason` 1 and then 4 (4 alone is never sent), and a slider dragged gives `$reason`
  3 once for each move of the thumb (values 7, 13, 19, 25, 31, 37 for six moves of 10 pixels) and 1 with the last value when
  it is let go. Each click on a list item, or below the last item of a `multiple_select` list, gives a `$reason` 1 even when
  the choice did not change; the presenter does the same (it used to report a change only).
- Not measured, so as AutoCAD's help says or as the presenter chose: `$x` and `$y` of a real click in an image button, the
  effect of `mode_tile` 2 and 3, `getpoint` in an action (AutoCAD's help forbids input while a dialog is active, so a routine
  that works there never does it), and `*error*` after an error in an action. The keys of a slider differ a little: one
  arrow-key step is `small_increment`, where AutoCAD's scroll bar moves 0.6 of a value for a range of 0 to 100.
- Making the dialog model public, for windows of other programs, is a later choice: the host is internal.

## While a routine waits

A routine that asks the user is suspended, and the presenter goes on: the window never blocks, and a headless session returns
from `Feed` where the routine waits and goes on with the next `Feed`. Only one thing runs at a time, so a routine and the
presenter never change the drawing together. What follows is for the window and for a host that drives a session itself.

- The prompt a routine asks is a prompt of the session's own, so object snaps, OSMODE, FROM and M2P, transparent ZOOM and PAN, and
  the rubber band work at it, and Esc ends the question with `Function cancelled`. `grread` is the exception: its prompt has no
  words, no rubber band, no dynamic input and no snap, and every key, click and move of the window is its answer
  ([grread](#grread)).
- A line typed that starts with `(` or `!` is plain input while the routine waits, with `Can't reenter LISP.` at a get
  function and with no message at a command's prompt reached by a PAUSE.
- Closing a drawing, reloading it, or closing all of them ends the routine that waits in it first: Esc is pressed until the
  session is idle, and a routine that catches `Function cancelled` and asks again is aborted, its next question a hard error
  that nothing in it can catch. A drawing closed does not leave a routine behind, and neither does the process: the thread
  that evaluates is a background thread.
- Hosts that call `Run`, `RunCommand` or `Load` while a routine waits are refused with `Can't reenter LISP.`; `LoadLisp` gives
  `false`.

## Each drawing its own variables

A variable or function a routine defines belongs to the drawing it was loaded into, as AutoCAD's does with LISPINIT at 1:
`(setq a 1)` in one drawing, and `!a` in another writes `nil`. A routine that serves every drawing is in a startup file,
which loads into each as it opens. The `c:` commands of a drawing are those of its own interpreter, and the other drawing
types them as an unknown command until it has loaded the file too. A value that must reach the other drawings is sent with
`vl-propagate`, a file with `vl-load-all`, and a value that is shared rather than copied lives on the
[blackboard](#the-registry-the-blackboard-and-other-drawings).

## The environment, AutoCAD's own functions and autoload

### getenv, setenv, getcfg and setcfg

AutoCAD keeps what a routine sets with `setenv` and `setcfg` in its registry, so that it is there in the next drawing and the
next session. Here the library keeps them in memory, and the app keeps them in the Global settings file (`lispEnvironment`),
shared by every open drawing and saved at each change, so that `(setenv "MyToolDir" "C:/Work")` in one drawing is read by
`(getenv "MyToolDir")` in another and after a restart. The name's case does not matter. A name never set is the Windows
environment variable of that name, as AutoCAD falls back to Windows' variables, and `nil` where there is none; setting a name to
the empty text takes it away, so `getenv` goes back to Windows' value:

```text
Command: (setenv "ZZMyVar" "hello")
"hello"
Command: (getenv "zzmyvar")
"hello"
Command: (setenv "ZZMyVar" "")
""
Command: (getenv "ZZMyVar")
nil
Command: (getenv "COMPUTERNAME")
"STUDIO-PC-07"
```

`getcfg` and `setcfg` take a path with a folder in it, `AppData/MyTool/Last`: the text before the last slash is the folder and
the rest the value. `setcfg` gives the value back, the empty text too, which `getcfg` then gives (not `nil`); a path with no
folder and name (`"MyTool"`, `"AppData/MyTool/"`) is not kept and `setcfg` gives `nil`. `getcfg` of a name in a folder that
holds some value is the empty text where the value was never set, and `nil` where the folder holds nothing. What AutoCAD's own
profile holds (`(getenv "MaxArray")` is `"100000"` there, `(getenv "ACAD")` its search path) is not here.

### autoload

`(autoload "app" '("cmd1" "cmd2"))` defines `C:CMD1` and `C:CMD2` as stubs that load the file `app` the first time one is run,
and then run the command the file defined, as AutoCAD 2021's `acad2021doc.lsp` makes them (a command that is defined already
is left alone). The first run writes `Initializing...`, then what the file writes; a file that is not on the search path
writes `The file app(.lsp/.exe/.arx) was not found in your search path folders.` and the next line, and the command gives
`nil`. While a stub works `*error*` is `*merrmsg*`, which writes the message alone, with no `; error:`. A file that does not
define the command makes the stub load it again and again, until the stack limit. `ai_ffile`, `ai_nofile`, `_autoload` and
`*merrmsg*` are there for the stubs, as in AutoCAD.

### Functions of AutoCAD alone

An ObjectARX application, the Visual LISP compiler and projects, AutoCAD's command table and registry, and its debugger and
editor are not here. Their functions are defined, so that a routine written for AutoCAD finds the name, and a call is an error
that says what it is and why, which `vl-catch-all-apply` catches like any other:

```text
Command: (arxload "geomcal")
; error: ARXLOAD is not available: ObjectARX applications load only in AutoCAD.
Command: (vlisp-compile 'st "a.lsp")
; error: VLISP-COMPILE is not available: Visual LISP compiles and makes projects only in AutoCAD.
```

They are `arxload` and `arxunload`, the twenty `vlisp-` functions (`vlisp-compile` to `vlisp-read-project-xdv-list`),
`vlax-add-cmd`, `vlax-remove-cmd`, `vlax-reg-app`, `vlax-product-key`, `vlax-machine-product-key`, `vlax-user-product-key`,
`vl-init`, `vlarts-init`, `vl-bt`, `vl-bt-on`, `vl-bt-off`, `c:vlide` and `c:vldebug`. `arxload` and `arxunload` keep
AutoCAD's second argument, what to give when the load fails: `(arxload "geomcal" nil)` is `nil` and `(arxload "x" 1)` is `1`,
so a routine that tests for an application and goes on without it runs. `(arx)` and `(ads)` give `nil`, as no application is
loaded (AutoCAD gives the list of what it has loaded; its console, which the measurements are from, writes an error for `ads`).
`gc` gives `nil` and counts a collection; `mem` writes the shape of AutoCAD's report with the figures of a session just
started; `alloc` gives the size it had and keeps the new one; `expand` gives the number of segments it was asked for; `pragma`
checks its argument and does nothing. The refusals before `(vl-load-com)` are as in AutoCAD: all but `vlax-reg-app` and the
product keys exist then.

### Names, numbers and the screen

`(snvalid "a|b")` is `nil`, and `(snvalid "a|b" 1)` is `T`: a name is valid when it is not empty, does not start or end in a
space, and has none of the characters `"`, `*`, `,`, `/`, `:`, `;`, `<`, `=`, `>`, `?` and `\`, none of the reverse quote, and no control character; a vertical bar is allowed inside it, but not at
either end, when the second argument is a number other than 0. `acad_strlsort` sorts a list of strings by the codes of their
lower-case letters, one after the other, so `_` stands between `9` and `a` and `a10` comes before `a2`; words that differ only in
case come in the reverse of the order they were given (`("b" "a" "C" "c" "A")` gives `("A" "a" "b" "c" "C")`); a list with
anything but strings in it gives `nil`. `(xstrcase "Hello")` is `"HELLO"`. `(ver)` is `"Visual LISP 2021 (en)"`. `(atoms-family format [names])` lists every interned
symbol in ordinal order (or, with a list of name strings, the ones that exist and `nil` for the rest), as strings when
`format` is `1` and as symbols otherwise.

**Menus and help.** The presenter loads no menu groups, and these answer as AutoCAD 2021's console does. `(menucmd "M=$(getvar,clayer)")`
gives the DIESEL result as a string (`"0"`; `"M=abc"` is `"abc"`), and any other string, `"P1=*"` or `"GACAD.ID_Line=~"`, gives `nil`.
A DIESEL call that cannot be worked out gives AutoCAD's words, with a space each side: a function that does not exist
`$(foo)` is `" $(FOO)?? "` (the name in capitals, as typed, spaces included, and no arguments), a function given too few or too many arguments
`$(strlen)` is `" $(STRLEN,??) "`, a word where a number is needed `$(+,1,abc)` is `" $(+,??) "`, and `$(=,a,b)` too (the comparisons take two numbers), a
variable that does not exist `$(getvar,nosuch)` is `" $(GETVAR,??) "`, a division by nought `$(/,6,0)` is `" $(/,??) "`; `$(upper)` and `$(substr)` with no
argument are empty. A number is the longest one at the start of the text (`1abc` is 1) and an exponent has two digits (`1e400` is 1e40, so
`$(+,1e400,1)` is `"1.00000000E+40"`); `and`, `or` and `xor` work bit by bit (`$(and,6,3)` is 2). Arithmetic results format through
the shared `rtos` formatter (decimal, 8 places, trailing zeros dropped): 16-digit values up to `9999999999999996` are written in
full (not in scientific form), rounded at the 16th digit as AutoCAD 2021 rounds them (`$(+,1e15,0.5)` is `"1000000000000000"`, `$(+,9999999999999996,0)`
is `"9999999999999998"`, `$(+,1234567890123456,0)` is `"1234567890123456"`), from `9999999999999998` (`1E+16 - 2`) up they
use scientific form with eight places (`$(+,9999999999999998,0)`
is `"1.00000000E+16"`, `$(*,1e9,1e9)` is `"1.00000000E+18"`), exponents clamp at `E+99` (`$(*,1e99,1e99)` is `"1.00000000E+99"`),
and an overflow beyond a double (`$(*,1e99,1e99,1e99,1e99)`) writes `"0.00000000E+99"` (`NaN` writes `"0"`, division by zero stays
`" $(/,??) "`). `$(edtime,0,picture)` formats the current date and time as AutoCAD 2021 does. DIESEL `$(rtos,val[,mode[,prec]])` uses the same formatter and defaults omitted arguments from `LUNITS`, `LUPREC`
and `DIMZIN`: a mode past 5 (`6`, `7`) falls through to architectural (`4`), a negative mode (`-1` to `-5`) uses its magnitude with
`DIMZIN` ignored, mode `0` gives `" $(RTOS,??) "`, and a negative precision clamps to `0`. In a field, where no session is asked for the system variables (the drawing opened or saved, a table cell), a `getvar` of one
the drawing's header lacks (`cdate`) leaves the field showing the words it had (a new one, with no words yet, shows the error text); REGEN, plotting, the attribute dialogs and Insert Field in a table cell ask the session, and `loginname` is the
login.
`(menugroup "ACAD")` and `(vmon)` give `nil`; a non-string is `bad argument type: stringp`. `(getcname "LINE")` is `"_LINE"` and
`(getcname "_LINE")` is `"LINE"` (capitals, the dot dropped), `nil` for an alias (`"L"`), a name no command has and a routine's `c:` command.
`(setfunhelp "c:abc" "x.chm" "topic")` and `(help "x.chm" "topic")` give their first argument, every argument having to be a string; `help` looks for
a `.chm`, `.htm`, `.html` or `.pdf` file in the current, drawing and support folders, opens it on the window thread with the program Windows gives its type, and for any other or invalid path opens nothing.
`(acdimenableupdate)` gives the flag it had, T or nil, and sets it to T for any argument but nil and to nil for nil; a dimension is
drawn again at once whatever it says. `(fnsplitl "c:/a/b.lsp")` is `("C:\\a\\" "b" ".lsp")`: the folder as a full path with backslashes and
the drive in capitals (`"a/b.lsp"` starts from the current folder), the name and the extension from its last dot; a name with no folder
gives `""` for it, and a folder, `".lsp"`, an empty string and a drive alone give `nil`.

`vl-infp` is `T` for an infinity; `vl-nanp` gives `nil` for every number, as AutoCAD 2021 does for each not-a-number a routine can
make (`-nan(ind).0`, `nan.0`). Both give `bad argument type: numberp:` for what is no number.

`(textscr)` and `(textpage)` show the text window, as F2 does, and `(graphscr)` puts it away; each gives `nil`, and does
nothing where no window shows one. `(findtrustedfile "name")` is `findfile` for the files that lie in a trusted folder
(the program's, and those of TRUSTEDPATHS), `nil` for any other and for a folder; at SECURELOAD 0 every file is trusted.

## What is not there yet

AutoLISP is built in stages, and a function that belongs to a later one is not defined yet. Calling it writes what AutoCAD
writes for a name it does not know, `; error: no function definition: NAME`, so a routine that uses only what is listed
above runs, and one that reaches for a later stage stops at its first such call. A routine that defines its commands loads
whole, and their names are offered by AutoComplete, whatever their bodies need.

The drawing, the library, the ActiveX functions and the dialogs are built, with these left out. Of the library, `trace`,
`untrace`, `tablet`, `vports`, `setview`, `report` and the `_vl-` internals are not defined. Of the ActiveX functions,
the `Add` methods and the editing methods of the spaces
and a few more are parked, and a few measured differences remain; both lists are
[at the end of that section](#what-is-parked-in-the-activex-stage). Of the dialogs, `slide_image` draws nothing, and the
colour tiles of `acad.dcl`, `audit_level` and the `acad.dce` file are left out, as
[that section](#what-is-parked-in-the-dialog-stage) says. A `vl-sort` function that is no ordering can give
another list than AutoCAD's: for `'(2 1 2 1)` and a function that always answers `nil` AutoCAD gave `(1 2 1)` and the presenter
gives `(2 1 2 1)`, and for `'(1 2 3 2 1)` and one that always answers `T`, `(1 2 3 1)` and `(1 2 3 2 1)`. `vl-list->string` leaves out the codes
outside 1 to 65535 where AutoCAD printed other text, Unicode typed at the command line reaches `read-line` through the
ANSI code page, `entmake`/`entmakex` of a single-vertex `LEADER` returns `nil` because GeometryHelper's `DxfLeader`
requires at least two vertices (AutoCAD 2021 creates a 1-vertex leader), and `entmake`/`entmakex` of a radial
`DIMENSION` with bit 128 set (`70=164`, `DIMTMOVE=0`) keeps the given `11` in the entity record where AutoCAD 2021
projects `11` onto the radial line (`(11 3.0 0.0 0.0)` instead of `(11 3.0 3.0 0.0)`). Every stage of the plan is built;
the trusted folders of the last, L6, are [above](#trusted-folders-and-secureload).

A routine that opens with `(vl-load-com)` loads, and has the [ActiveX functions](#activex-objects) after it.
