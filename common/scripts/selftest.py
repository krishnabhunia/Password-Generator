#!/usr/bin/env python3
"""Run the app's self-test and report its result as GitHub annotations.

Usage: python selftest.py --title "Self-test (macOS)" --shots <folder> [--zip <file>] [--timeout 300]
                          [--expect <text>] -- command arg ...

The command is the app with "--smoke-test <the same folder>". The app writes smoke-result.txt there: PASSED or
FAILED on the first line, then one line for everything it checked. This script

  * fails when the app fails, does not finish in time or writes no result,
  * fails when the result lacks a text that --expect asks for (the kind of processor the app ran on, say),
  * shows the result as a notice (job logs are not always readable from outside GitHub, annotations are),
  * shows every check the app had to leave out (a line with SKIPPED) as a warning, so a check that did not
    run is never mistaken for one that passed,
  * packs the pictures the app saved into one ZIP.
"""
from __future__ import annotations

import argparse
import subprocess
import sys
import zipfile
from pathlib import Path

RESULT = "smoke-result.txt"


def escape(text: str) -> str:
    return text.replace("%", "%25").replace("\r", "").replace("\n", "%0A")


def report(title: str, result: str | None, code: int | None, expect: list[str] | None = None) -> tuple[bool, list[str]]:
    """The annotations for one self-test run. code is None when the app had to be stopped."""
    if code is None:
        return False, [f"::error title={title} failed::The app did not finish in time and was stopped"]
    if result is None:
        return False, [f"::error title={title} failed::No result file was written (exit code {code})"]
    if code != 0 or not result.startswith("PASSED"):
        return False, [f"::error title={title} failed::{escape(result)}"]
    missing = [text for text in expect or [] if text not in result]
    if missing:
        return False, [f"::error title={title} failed::The result does not say {' or '.join(repr(m) for m in missing)}:%0A{escape(result)}"]
    lines = [f"::notice title={title}::{escape(result)}"]
    for line in result.splitlines():
        if "SKIPPED" in line:
            lines.append(f"::warning title={title}, a check did not run::{escape(line.strip())}")
    return True, lines


def pack(shots: Path, archive: Path) -> int:
    pictures = sorted(shots.glob("*.png"))
    archive.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(archive, "w", zipfile.ZIP_DEFLATED) as bundle:
        for picture in pictures:
            bundle.write(picture, picture.name)
    return len(pictures)


def main(argv: list[str]) -> int:
    if "--" not in argv:
        print(__doc__, file=sys.stderr)
        return 2
    split = argv.index("--")
    parser = argparse.ArgumentParser()
    parser.add_argument("--title", default="Self-test")
    parser.add_argument("--shots", required=True)
    parser.add_argument("--zip", default="")
    parser.add_argument("--timeout", type=int, default=300)
    parser.add_argument("--expect", action="append", default=[])
    args = parser.parse_args(argv[:split])
    command = argv[split + 1:]
    shots = Path(args.shots)

    code: int | None
    process = subprocess.Popen(command)
    try:
        code = process.wait(timeout=args.timeout)
    except subprocess.TimeoutExpired:
        process.kill()
        process.wait()
        code = None

    file = shots / RESULT
    result = file.read_text(encoding="utf-8", errors="replace") if file.is_file() else None
    ok, lines = report(args.title, result, code, args.expect)
    print("\n".join(lines))
    if args.zip and shots.is_dir():
        print(f"{pack(shots, Path(args.zip))} pictures packed into {args.zip}")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
