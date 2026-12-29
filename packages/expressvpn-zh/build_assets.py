#!/usr/bin/env python3
"""Build and verify the public ExpressVPN 14.4 localization assets.

The repository intentionally does not contain ExpressVPN binaries or full
original translation resources. This script only regenerates our own Chinese
catalog (.qm) and a minimal .rcc that contains our Chinese catalog twice:
  * client.fi.qm   – selected through the reused Finnish slot
  * client.zh_CN.qm – kept for future compatibility

Building requires Qt's lrelease and rcc (for example from PySide6). Verification
uses only the Python standard library.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import re
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from collections import Counter
from pathlib import Path

BASE = Path(__file__).resolve().parent
LOCALES = BASE / "locales"
DATA = BASE / "data"
TS = LOCALES / "client.zh_CN.ts"
QM = LOCALES / "client.zh_CN.qm"
RCC = LOCALES / "translations.rcc"
PLACES = DATA / "place_names_zh.json"
LABEL = DATA / "label_patch.json"
BYPASS = DATA / "bypass_apps.json"
MANIFEST = BASE / "manifest.json"

PLACEHOLDER_RE = re.compile(r"%(?:\d+|[a-zA-Z%])|\{[^{}]+\}|\$\{[^}]+\}|\$\d+")
CJK_RE = re.compile(r"[\u3400-\u9fff]")


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def parse_ts() -> dict:
    root = ET.parse(TS).getroot()
    contexts = root.findall("context")
    messages = root.findall(".//message")
    nonempty = 0
    empty = 0
    placeholders = []
    keys = set()
    duplicates = []
    for context in contexts:
        name = context.findtext("name") or ""
        for message in context.findall("message"):
            source = message.findtext("source") or ""
            translation = message.findtext("translation") or ""
            if not source and not translation:
                continue
            if translation.strip():
                nonempty += 1
                if Counter(PLACEHOLDER_RE.findall(source)) != Counter(
                    PLACEHOLDER_RE.findall(translation)
                ):
                    placeholders.append({"context": name, "source": source, "translation": translation})
            else:
                empty += 1
            key = (name, source)
            if key in keys:
                duplicates.append({"context": name, "source": source})
            keys.add(key)
    return {
        "contexts": len(contexts),
        "messages_total": len(messages),
        "nonempty_translations": nonempty,
        "empty_translations": empty,
        "unique_translatable_keys": len(keys),
        "duplicate_keys": duplicates,
        "placeholder_mismatches": placeholders,
    }


def verify() -> tuple[bool, dict]:
    problems: list[str] = []
    ts = parse_ts()
    if ts["contexts"] != 220:
        problems.append(f"expected 220 contexts, got {ts['contexts']}")
    if ts["messages_total"] != 1554:
        problems.append(f"expected 1554 messages, got {ts['messages_total']}")
    if ts["nonempty_translations"] != 1553:
        problems.append(f"expected 1553 non-empty translations, got {ts['nonempty_translations']}")
    if ts["unique_translatable_keys"] != 1551:
        problems.append(
            f"expected 1551 unique translatable keys, got {ts['unique_translatable_keys']}"
        )
    if len(ts["duplicate_keys"]) != 2:
        problems.append(f"expected 2 duplicate keys, got {len(ts['duplicate_keys'])}")
    if ts["placeholder_mismatches"]:
        problems.append(f"{len(ts['placeholder_mismatches'])} placeholder mismatch(es)")
    if not QM.exists() or QM.read_bytes()[:4].hex() != "3cb86418":
        problems.append("client.zh_CN.qm is missing or has an invalid QM header")
    if not RCC.exists() or RCC.read_bytes()[:4] != b"qres":
        problems.append("translations.rcc is missing or has an invalid RCC header")
    if RCC.exists() and RCC.stat().st_size > 400_000:
        problems.append(
            "translations.rcc is unexpectedly large; it must only contain our Chinese catalogs"
        )

    places = json.loads(PLACES.read_text(encoding="utf-8"))
    names = places.get("names", {})
    if len(names) != 377:
        problems.append(f"expected 377 place names, got {len(names)}")
    if any(not CJK_RE.search(str(value)) for value in names.values()):
        problems.append("some place-name values contain no CJK characters")
    for expected in ["Oman", "Canada - Calgary", "Angola", "USA - Las Vegas", "Hong Kong"]:
        if expected not in names:
            problems.append(f"place-name mapping is missing {expected!r}")

    label = json.loads(LABEL.read_text(encoding="utf-8"))
    if len(label["original"].encode("utf-16-le")) != 16 or len(
        label["translation"].encode("utf-16-le")
    ) != 16:
        problems.append("label patch must replace exactly 8 UTF-16 code units with 8")

    bypass = json.loads(BYPASS.read_text(encoding="utf-8"))
    if len(bypass.get("apps", [])) != 14:
        problems.append("expected 14 verified bypass applications")

    report = {
        "ok": not problems,
        "problems": problems,
        "ts": ts,
        "places": {
            "count": len(names),
            "sample": {key: names.get(key) for key in ["Oman", "Canada - Calgary", "USA - Las Vegas"]},
        },
        "files": {
            path.name: {"sha256": sha256(path), "size": path.stat().st_size}
            for path in [TS, QM, RCC, PLACES, LABEL, BYPASS]
            if path.exists()
        },
    }
    return not problems, report


def find_tool(name: str) -> str | None:
    candidates = [f"pyside6-{name}", f"pyside6-{name}.exe", f"{name}6", name]
    for candidate in candidates:
        found = shutil.which(candidate)
        if found:
            return found
    return None


def build() -> None:
    lrelease = find_tool("lrelease")
    rcc = find_tool("rcc")
    if not lrelease or not rcc:
        raise SystemExit(
            "Qt lrelease/rcc not found. Install PySide6 (pip install pyside6) or use the "
            "checked-in assets. Building is optional; verification needs only Python."
        )
    subprocess.run([lrelease, str(TS), "-qm", str(QM)], check=True)
    with tempfile.TemporaryDirectory(prefix="hanhua-rcc-") as temporary:
        tmp = Path(temporary)
        shutil.copy2(QM, tmp / "client.fi.qm")
        shutil.copy2(QM, tmp / "client.zh_CN.qm")
        qrc = tmp / "translations_zh.qrc"
        qrc.write_text(
            '<RCC><qresource prefix="/translations">'
            '<file alias="client.fi.qm">client.fi.qm</file>'
            '<file alias="client.zh_CN.qm">client.zh_CN.qm</file>'
            "</qresource></RCC>\n",
            encoding="utf-8",
        )
        subprocess.run([rcc, "--binary", str(qrc), "-o", str(RCC)], check=True)


def write_manifest() -> None:
    ok, report = verify()
    if not ok:
        raise SystemExit("asset verification failed: " + "; ".join(report["problems"]))
    manifest = {
        "schema": 1,
        "product": "ExpressVPN 14.4 Windows Simplified Chinese adapter",
        "verified_version": "14.4.0+17595",
        "supported_version_range": "14.4.x (only 14.4.0+17595 tested)",
        "platform": "Windows 10/11 x64",
        "generated_at": "2026-12-29",
        "counts": {
            "ts_contexts": report["ts"]["contexts"],
            "messages_total": report["ts"]["messages_total"],
            "nonempty_translations": report["ts"]["nonempty_translations"],
            "unique_translatable_keys": report["ts"]["unique_translatable_keys"],
            "qm_messages": 1552,
            "qm_nonempty_translations": 1551,
            "place_names": report["places"]["count"],
            "bypass_apps": 14,
        },
        "notes": [
            "TS has 1,554 messages: 1,553 with Chinese text, 2 duplicate (context, source) key pairs in TimeProtectedCard, and one empty metadata entry. Qt's lrelease emits 1,552 QM messages: 1,551 non-empty translations plus one empty entry.",
            "The minimal public translations.rcc contains only our Chinese catalog under the fi and zh_CN aliases; it contains no original ExpressVPN language files.",
            "Only expressvpn-client.exe is patched at install time, in place, by replacing the 8 UTF-16 code units 'Suomeksi' with '简体中文（中国）'. No client binary is distributed here.",
            "Region names are merged into the installed data.json at install time and loaded by restarting ExpressVpnService.",
        ],
        "files": report["files"],
    }
    MANIFEST.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build", action="store_true", help="rebuild QM/RCC with Qt tools")
    parser.add_argument("--write-manifest", action="store_true", help="refresh manifest.json")
    parser.add_argument("--json", action="store_true", help="print the verification report as JSON")
    args = parser.parse_args()
    if args.build:
        build()
    if args.write_manifest:
        write_manifest()
    ok, report = verify()
    if args.json:
        print(json.dumps(report, ensure_ascii=False, indent=2))
    else:
        print(
            f"TS: {report['ts']['contexts']} contexts / {report['ts']['messages_total']} messages / "
            f"{report['ts']['nonempty_translations']} non-empty / "
            f"{report['ts']['unique_translatable_keys']} unique keys"
        )
        print(f"Place names: {report['places']['count']} / CJK verified")
        for name, meta in report["files"].items():
            print(f"{name}: {meta['size']} bytes  sha256={meta['sha256']}")
        print("OK" if ok else "FAILED: " + "; ".join(report["problems"]))
    sys.exit(0 if ok else 1)


if __name__ == "__main__":
    main()
