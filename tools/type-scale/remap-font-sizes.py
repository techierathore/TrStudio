#!/usr/bin/env python3
"""Raise every px font size in the shared stylesheet, the Razor pages and the mockups to the owner's floor.

Owner run of 21 Nov 2026, point 1.1: at actual size no text is smaller than 13 px and body text is 15 px or
more. One rule, applied to the app and the mockups together so the mockup check compares like with like:

    under 13 px      -> 13 px   (captions, badges, hints)
    13 to under 15   -> 15 px   (body text: labels, menu entries, table cells, buttons)
    15 px and over   -> unchanged (headings)

Usage: python3 tools/type-scale/remap-font-sizes.py [--check] <file>...
--check changes nothing and exits 1 when any file still holds a size under the floor.
"""
import re
import sys

FONT_SIZE = re.compile(r"(font-size\s*:\s*)([0-9]*\.?[0-9]+)px")
TW_ARBITRARY = re.compile(r"(text-\[)([0-9]*\.?[0-9]+)px(\])")


def raise_size(px: float) -> float:
    if px < 13:
        return 13
    if px < 15:
        return 15
    return px


def fmt(px: float) -> str:
    return str(int(px)) if float(px).is_integer() else str(px)


def main(argv):
    check = "--check" in argv
    files = [a for a in argv if a != "--check"]
    low = []
    changed = 0
    for path in files:
        with open(path, encoding="utf-8") as handle:
            text = handle.read()
        for pattern in (FONT_SIZE, TW_ARBITRARY):
            for match in pattern.finditer(text):
                if float(match.group(2)) < 15 and float(match.group(2)) != 13:
                    low.append(f"{path}: {match.group(0)}")
        if check:
            continue
        new = FONT_SIZE.sub(lambda m: m.group(1) + fmt(raise_size(float(m.group(2)))) + "px", text)
        new = TW_ARBITRARY.sub(lambda m: m.group(1) + fmt(raise_size(float(m.group(2)))) + "px" + m.group(3), new)
        if new != text:
            changed += 1
            with open(path, "w", encoding="utf-8") as handle:
                handle.write(new)
    if check:
        under = [line for line in low if float(re.findall(r"([0-9]*\.?[0-9]+)px", line)[-1]) < 13]
        print("\n".join(under) or "no font size under 13 px")
        return 1 if under else 0
    print(f"remapped {changed} file(s)")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
