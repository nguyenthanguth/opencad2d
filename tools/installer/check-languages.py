#!/usr/bin/env python3
"""Checks that the setup (OpenCAD2D.iss) speaks the app's ten languages: python -I tools/installer/check-languages.py.

[Languages] lists the ten, English first; Windows' language is taken without a question, and an update does not keep the
language of the setup before it; every text of the setup's own is a custom message, defined in each of the ten with the
same placeholders; and the language files of tools/installer/languages hold the same messages as each other. Needs no
Inno Setup. Prints each fault and ends with 1 where there is one."""

import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent

# The names of [Languages] and their files, in the order of the app's list (CadLanguage.All).
LANGUAGES = [
    ("english", "compiler:Default.isl"),
    ("chinesesimplified", "languages\\ChineseSimplified.isl"),
    ("spanish", "compiler:Languages\\Spanish.isl"),
    ("brazilianportuguese", "compiler:Languages\\BrazilianPortuguese.isl"),
    ("french", "compiler:Languages\\French.isl"),
    ("german", "compiler:Languages\\German.isl"),
    ("japanese", "compiler:Languages\\Japanese.isl"),
    ("korean", "compiler:Languages\\Korean.isl"),
    ("russian", "compiler:Languages\\Russian.isl"),
    ("vietnamese", "languages\\Vietnamese.isl"),
]

# The custom messages every .isl of Inno Setup brings, which the .iss may use without defining them.
BUILT_IN = {"AdditionalIcons", "CreateDesktopIcon"}


def sections(text):
    """The lines of each section of an .iss or .isl, comments and empty lines left out."""
    found, current = {}, None
    for line in text.split("\n"):
        stripped = line.strip()
        heading = re.fullmatch(r"\[(\w+)\]", stripped)
        if heading:
            current = found.setdefault(heading.group(1), [])
        elif current is not None and stripped and not stripped.startswith((";", "//", "#")):
            current.append(stripped)
    return found


def placeholders(value):
    return sorted(re.findall(r"\{#\w+\}|%\d|%n|\.dxf|\.dwg", value))


def check_script(faults):
    text = (HERE / "OpenCAD2D.iss").read_text(encoding="utf-8")
    parts = sections(text)

    listed = []
    for line in parts.get("Languages", []):
        entry = re.fullmatch(r'Name: "(\w+)"; MessagesFile: "([^"]+)"', line)
        if entry:
            listed.append(entry.groups())
        else:
            faults.append(f"[Languages]: not understood: {line}")
    if listed != LANGUAGES:
        faults.append(f"[Languages] is {[n for n, _ in listed]}, expected {[n for n, _ in LANGUAGES]} with their files")

    setup = parts.get("Setup", [])
    for directive in ("ShowLanguageDialog=no", "UsePreviousLanguage=no", "LanguageDetectionMethod=uilanguage"):
        if directive not in setup:
            faults.append(f"[Setup] lacks {directive}")

    messages = {name: {} for name, _ in LANGUAGES}
    for line in parts.get("CustomMessages", []):
        entry = re.fullmatch(r"(\w+)\.(\w+)=(.*)", line)
        if not entry or entry.group(1) not in messages:
            faults.append(f"[CustomMessages]: no language of the ten in: {line}")
            continue
        language, key, value = entry.groups()
        if key in messages[language]:
            faults.append(f"[CustomMessages]: {language}.{key} twice")
        if not value.strip():
            faults.append(f"[CustomMessages]: {language}.{key} is empty")
        messages[language][key] = value

    used = set(re.findall(r"\{cm:(\w+)", text)) | set(re.findall(r"CustomMessage\('(\w+)'\)", text))
    every = (used - BUILT_IN) | {key for values in messages.values() for key in values}
    for key in sorted(every):
        if key not in used:
            faults.append(f"[CustomMessages]: {key} is used nowhere")
        for name, _ in LANGUAGES:
            if key not in messages[name]:
                faults.append(f"[CustomMessages]: {name}.{key} is missing")
            elif key in messages["english"] and placeholders(messages[name][key]) != placeholders(messages["english"][key]):
                faults.append(f"[CustomMessages]: {name}.{key} has other placeholders than English")

    # A text the user reads is a custom message, never words written into the entry.
    for section, lines in parts.items():
        for line in lines:
            for parameter, value in re.findall(r'(?<![\w])(Description|GroupDescription|StatusMsg|Comment): "([^"]*)"', line):
                if not re.fullmatch(r"\{cm:[\w,{}#]+\}", value):
                    faults.append(f"[{section}] {parameter} is written in the script: {value}")
    if re.search(r"\b(MsgBox|SuppressibleMsgBox|TaskDialogMsgBox)\(\s*'", text):
        faults.append("[Code] shows a text written in the script")


def check_files(faults):
    """Our own copies of language files: UTF-8 without BOM, LF, and the same messages in each."""
    keys = {}
    for name, file in LANGUAGES:
        if file.startswith("compiler:"):
            continue
        path = HERE.joinpath(*file.split("\\"))
        if not path.is_file():
            faults.append(f"{file} is missing")
            continue
        data = path.read_bytes()
        if data.startswith(b"\xef\xbb\xbf") or b"\r" in data:
            faults.append(f"{file} has a BOM or CR LF")
        parts = sections(data.decode("utf-8"))
        keys[file] = {
            f"[{section}] {line.split('=', 1)[0]}"
            for section in ("Messages", "CustomMessages")
            for line in parts.get(section, [])
        }
    for file, own in keys.items():
        for other, theirs in keys.items():
            for key in sorted(theirs - own):
                faults.append(f"{file} lacks {key}, which {other} has")


def main():
    faults = []
    check_script(faults)
    check_files(faults)
    for fault in faults:
        print(fault)
    if faults:
        print(f"{len(faults)} fault(s) in the languages of the setup")
        return 1
    print(f"The setup has the {len(LANGUAGES)} languages and each of its texts in each")
    return 0


if __name__ == "__main__":
    sys.exit(main())
