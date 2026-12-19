"""Packaging tests for generated terrain manifests."""

from __future__ import annotations

import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

TOOL_ROOT = Path(__file__).resolve().parents[1]
if str(TOOL_ROOT) not in sys.path:
    sys.path.insert(0, str(TOOL_ROOT))

from terrain_generator import validation
from terrain_generator.config import BiomeConfig
from terrain_generator.packaging import write_mmtx_package, write_unpacked_tree

PREVIEW_COLORS = {
    "clear": "#ffffff",
    "lightWoods": "#ccddaa",
    "heavyWoods": "#88aa66",
    "rough": "#bbaa88",
    "water": "#336699",
    "road": "#999999",
    "rubble": "#777777",
    "background": "#101010",
    "elevationAbove": "#ffffff",
    "elevationBelow": "#000000",
}


def make_config(manifest_overrides: dict) -> BiomeConfig:
    manifest = {
        "id": "makamek.biomes.test",
        "name": "Test",
        "version": "1.0.0",
        "requiredMakaMekVersion": "0.69.11",
        "description": "Test biome",
        "author": "MakaMek",
        "provenance": "Generated test fixture.",
        "labelsColor": "#000000",
    }
    manifest.update(manifest_overrides)
    return BiomeConfig(path=Path("test.json"), data={"manifest": manifest})


class PackagingManifestTests(unittest.TestCase):
    def test_preview_colors_are_preserved_in_unpacked_and_packed_manifests(self) -> None:
        config = make_config({"previewColors": PREVIEW_COLORS})

        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            files = write_unpacked_tree(config, [], root / "unpacked")
            unpacked = json.loads((root / "unpacked" / "manifest.json").read_text(encoding="utf-8"))
            package_path = root / "test.mmtx"
            write_mmtx_package(files, package_path)
            with zipfile.ZipFile(package_path) as archive:
                packed = json.loads(archive.read("manifest.json").decode("utf-8"))

        self.assertEqual(unpacked["previewColors"], PREVIEW_COLORS)
        self.assertEqual(packed["previewColors"], PREVIEW_COLORS)

    def test_preview_colors_are_omitted_when_not_configured(self) -> None:
        config = make_config({})

        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            files = write_unpacked_tree(config, [], root / "unpacked")
            unpacked = json.loads((root / "unpacked" / "manifest.json").read_text(encoding="utf-8"))
            package_path = root / "test.mmtx"
            write_mmtx_package(files, package_path)
            with zipfile.ZipFile(package_path) as archive:
                packed = json.loads(archive.read("manifest.json").decode("utf-8"))

        self.assertNotIn("previewColors", unpacked)
        self.assertNotIn("previewColors", packed)


class ManifestPreviewColorsValidationTests(unittest.TestCase):
    def validate_manifest(self, manifest: dict) -> validation.ValidationReport:
        files = {"manifest.json": json.dumps(manifest).encode("utf-8")}
        report = validation.ValidationReport(package="test")
        validation._validate_manifest(files, report)
        return report

    def test_full_and_partial_preview_color_palettes_are_valid(self) -> None:
        for preview_colors in (PREVIEW_COLORS, {"background": "#c2d5e1"}):
            with self.subTest(preview_colors=preview_colors):
                report = self.validate_manifest(make_config({"previewColors": preview_colors}).manifest)
                self.assertTrue(report.ok, report.errors)

    def test_preview_colors_are_optional(self) -> None:
        report = self.validate_manifest(make_config({}).manifest)
        self.assertTrue(report.ok, report.errors)

    def test_preview_colors_must_be_an_object(self) -> None:
        report = self.validate_manifest(make_config({"previewColors": ["#101010"]}).manifest)
        self.assertFalse(report.ok)
        self.assertTrue(
            any("previewColors must be a JSON object" in error for error in report.errors),
            report.errors,
        )

    def test_preview_colors_must_be_opaque_hex_colors(self) -> None:
        report = self.validate_manifest(
            make_config({"previewColors": {**PREVIEW_COLORS, "background": "#abc"}}).manifest
        )
        self.assertFalse(report.ok)
        self.assertTrue(
            any("previewColors.background" in error and "#abc" in error for error in report.errors),
            report.errors,
        )


if __name__ == "__main__":
    unittest.main()
