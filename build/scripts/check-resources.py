"""Check Avalonia resources without changing translation files."""

from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET


SRC = Path(__file__).resolve().parents[2] / "src"
LOCALES = SRC / "Resources" / "Locales"
KEY = "{http://schemas.microsoft.com/winfx/2006/xaml}Key"
RESOURCE = re.compile(r"(?:Static|Dynamic)Resource\s+(Text\.[\w.-]+)")
APP_TEXT = re.compile(r'\bApp\.Text\(\s*"([\w.-]+)"\s*[,)]')
ARGUMENT = re.compile(r"(?<!\{)\{(\d+)(?=[:,}])")


def check():
    errors = []
    used = set()
    locales = {}
    views = 0
    for path in sorted(SRC.rglob("*")):
        if path.suffix not in (".axaml", ".cs") or {"bin", "obj"}.intersection(path.relative_to(SRC).parts):
            continue
        text = path.read_text(encoding="utf-8-sig")
        if path.suffix == ".cs":
            used.update("Text." + key for key in APP_TEXT.findall(text))
            continue

        views += 1
        used.update(RESOURCE.findall(text))
        try:
            root = ET.fromstring(text)
        except ET.ParseError as error:
            errors.append(f"{path.relative_to(SRC)}: {error}")
            continue
        if path.parent != LOCALES:
            continue

        entries = locales[path.stem] = {}
        for entry in root:
            key = entry.get(KEY)
            if not key:
                continue
            if key in entries:
                errors.append(f"{path.name}: duplicate key {key}")
            entries[key] = set(ARGUMENT.findall(entry.text or ""))

    english = locales.get("en_US", {})
    if not english:
        return errors + ["Missing English resources"]
    for key in sorted(used - english.keys()):
        errors.append(f"en_US.axaml: missing resource {key}")
    # Partial translations fall back to English. Translations may reorder arguments.
    for language, entries in locales.items():
        for key, args in entries.items():
            if key in english and args != english[key]:
                errors.append(f"{language}.axaml: {key} uses {sorted(args)}, expected {sorted(english[key])}")

    print(f"Checked {views} AXAML files, {len(locales)} locales and {len(used)} distinct resource references.")
    return errors


if __name__ == "__main__":
    problems = check()
    if problems:
        sys.exit("\n".join(problems))
