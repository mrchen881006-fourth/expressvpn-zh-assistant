from __future__ import annotations

import json
import re
import sys
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

BASE = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(BASE))

import build_assets  # noqa: E402

PLACEHOLDER_RE = re.compile(r"%(?:\d+|[a-zA-Z%])|\{[^{}]+\}|\$\{[^}]+\}|\$\d+")


class ExpressVpnAssetTests(unittest.TestCase):
    def test_ts_counts(self) -> None:
        report = build_assets.parse_ts()
        self.assertEqual(report["contexts"], 220)
        self.assertEqual(report["messages_total"], 1554)
        self.assertEqual(report["nonempty_translations"], 1553)
        self.assertEqual(report["unique_translatable_keys"], 1551)
        self.assertEqual(report["empty_translations"], 0)
        self.assertEqual(len(report["duplicate_keys"]), 2)

    def test_placeholders_preserved(self) -> None:
        root = ET.parse(build_assets.TS).getroot()
        for context in root.findall("context"):
            for message in context.findall("message"):
                source = message.findtext("source") or ""
                target = message.findtext("translation") or ""
                if not target:
                    continue
                from collections import Counter

                self.assertEqual(
                    Counter(PLACEHOLDER_RE.findall(source)),
                    Counter(PLACEHOLDER_RE.findall(target)),
                    f"placeholder mismatch in {source!r} -> {target!r}",
                )

    def test_place_names_complete(self) -> None:
        data = json.loads(build_assets.PLACES.read_text(encoding="utf-8"))
        names = data["names"]
        self.assertEqual(len(names), 377)
        self.assertEqual(data["counts"]["total"], 377)
        self.assertEqual(data["counts"]["base"], 270)
        self.assertEqual(data["counts"]["added"], 107)
        for key in ["Oman", "Canada - Calgary", "Angola", "USA - Las Vegas", "Hong Kong", "Côte d’Ivoire"]:
            self.assertIn(key, names)
            self.assertRegex(names[key], r"[\u3400-\u9fff]")
        for key, value in names.items():
            self.assertRegex(value, r"[\u3400-\u9fff]", key)

    def test_label_patch_is_equal_length(self) -> None:
        label = json.loads(build_assets.LABEL.read_text(encoding="utf-8"))
        old = label["original"].encode("utf-16-le")
        new = label["translation"].encode("utf-16-le")
        self.assertEqual(len(old), 16)
        self.assertEqual(len(new), 16)
        self.assertEqual(label["utf16_code_units"], 8)

    def test_qm_and_rcc_headers(self) -> None:
        self.assertEqual(build_assets.QM.read_bytes()[:4].hex(), "3cb86418")
        rcc = build_assets.RCC.read_bytes()
        self.assertEqual(rcc[:4], b"qres")
        self.assertLess(len(rcc), 400_000, "minimal RCC must not include original language catalogs")
        self.assertGreater(len(rcc), 100_000)

    def test_bypass_apps(self) -> None:
        data = json.loads(build_assets.BYPASS.read_text(encoding="utf-8"))
        self.assertEqual(len(data["apps"]), 14)
        self.assertEqual(len(set(data["apps"])), 14)
        for expected in ["Weixin.exe", "QQ.exe", "douyin.exe", "wps.exe", "360se.exe"]:
            self.assertIn(expected, data["apps"])

    def test_full_verification_passes(self) -> None:
        ok, report = build_assets.verify()
        self.assertTrue(ok, report["problems"])
        self.assertEqual(report["places"]["sample"]["Oman"], "阿曼")
        self.assertEqual(report["ts"]["placeholder_mismatches"], [])

    def test_manifest_matches_files(self) -> None:
        manifest = json.loads(build_assets.MANIFEST.read_text(encoding="utf-8"))
        for name, meta in manifest["files"].items():
            path = build_assets.LOCALES / name if name in {"client.zh_CN.ts", "client.zh_CN.qm", "translations.rcc"} else build_assets.DATA / name
            self.assertEqual(build_assets.sha256(path), meta["sha256"], name)
            self.assertEqual(path.stat().st_size, meta["size"], name)

    def test_no_proprietary_binaries_in_package(self) -> None:
        rejected = {"expressvpn-client.exe", "expressvpn-service.exe", "translations.original.rcc"}
        for path in BASE.rglob("*"):
            if path.is_file() and path.name.lower() in rejected:
                self.fail(f"proprietary file must not be committed: {path}")


if __name__ == "__main__":
    unittest.main()
