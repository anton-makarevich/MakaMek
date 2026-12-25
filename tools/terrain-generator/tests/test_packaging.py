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

from terrain_generator import overlays, preview, validation
from terrain_generator.config import REPO_ROOT, BiomeConfig, load_config
from terrain_generator.packaging import write_mmtx_package, write_unpacked_tree
from terrain_generator.sprites import SpriteLibrary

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

    def test_supported_terrains_are_preserved_in_unpacked_and_packed_manifests(self) -> None:
        config = make_config({"supportedTerrains": ["clear", "rough"]})

        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            files = write_unpacked_tree(config, [], root / "unpacked")
            unpacked = json.loads((root / "unpacked" / "manifest.json").read_text(encoding="utf-8"))
            package_path = root / "test.mmtx"
            write_mmtx_package(files, package_path)
            with zipfile.ZipFile(package_path) as archive:
                packed = json.loads(archive.read("manifest.json").decode("utf-8"))

        self.assertEqual(unpacked["supportedTerrains"], ["clear", "rough"])
        self.assertEqual(packed["supportedTerrains"], ["clear", "rough"])

    def test_supported_terrains_field_is_read_case_insensitively(self) -> None:
        config = make_config({"SupportedTerrains": ["clear", "rough"]})

        self.assertEqual(config.supported_terrains, frozenset({"clear", "rough"}))
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir)
            write_unpacked_tree(config, [], root / "unpacked")
            unpacked = json.loads((root / "unpacked" / "manifest.json").read_text(encoding="utf-8"))

        self.assertEqual(unpacked["supportedTerrains"], ["clear", "rough"])
        self.assertNotIn("SupportedTerrains", unpacked)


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


class SupportedTerrainsManifestValidationTests(unittest.TestCase):
    def validate_manifest(self, manifest: dict) -> validation.ValidationReport:
        files = {"manifest.json": json.dumps(manifest).encode("utf-8")}
        report = validation.ValidationReport(package="test")
        validation._validate_manifest(files, report)
        return report

    def test_valid_supported_terrains_lists_pass(self) -> None:
        for value in (["clear"], ["clear", "rough"], list(validation.SUPPORTED_TERRAIN_NAMES)):
            with self.subTest(value=value):
                report = self.validate_manifest(make_config({"supportedTerrains": value}).manifest)
                self.assertTrue(report.ok, report.errors)

    def test_supported_terrains_is_optional(self) -> None:
        report = self.validate_manifest(make_config({}).manifest)
        self.assertTrue(report.ok, report.errors)

    def test_supported_terrains_must_include_clear(self) -> None:
        report = self.validate_manifest(make_config({"supportedTerrains": ["rough"]}).manifest)
        self.assertFalse(report.ok)
        self.assertTrue(any("must include 'clear'" in error for error in report.errors), report.errors)

    def test_single_supported_terrains_field_is_case_insensitive(self) -> None:
        manifest = make_config({}).manifest
        manifest["SupportedTerrains"] = ["clear", "rough"]

        report = self.validate_manifest(manifest)

        self.assertTrue(report.ok, report.errors)

    def test_conflicting_case_variants_of_supported_terrains_fail(self) -> None:
        manifest = make_config({
            "supportedTerrains": ["clear", "rough"],
            "SupportedTerrains": ["clear", "water"],
        }).manifest

        report = self.validate_manifest(manifest)

        self.assertFalse(report.ok)
        self.assertTrue(any("conflicting case variants" in error for error in report.errors), report.errors)

    def test_invalid_supported_terrains_shapes_and_values_fail(self) -> None:
        invalid_values = (
            None,
            "clear",
            {},
            [],
            [1],
            [None],
            ["unknown"],
            ["Clear"],
            ["clear", "clear"],
            ["rough", 1],
        )
        for value in invalid_values:
            with self.subTest(value=value):
                report = self.validate_manifest(make_config({"supportedTerrains": value}).manifest)
                self.assertFalse(report.ok, f"expected rejection for {value!r}")

    def test_grasslands_may_not_declare_restricted_support(self) -> None:
        manifest = make_config({
            "id": validation.GRASSLANDS_ID,
            "supportedTerrains": ["clear", "rough"],
        }).manifest
        report = self.validate_manifest(manifest)
        self.assertFalse(report.ok)
        self.assertTrue(any("reserved universal biome" in error for error in report.errors), report.errors)

    def test_grasslands_may_declare_full_support(self) -> None:
        manifest = make_config({
            "id": validation.GRASSLANDS_ID,
            "supportedTerrains": list(validation.SUPPORTED_TERRAIN_NAMES),
        }).manifest
        report = self.validate_manifest(manifest)
        self.assertTrue(report.ok, report.errors)


class SupportedTerrainsPackageValidationTests(unittest.TestCase):
    def package_files(self, name: str) -> dict[str, bytes]:
        return validation.load_package_files(REPO_ROOT / "data" / "hexes" / "biomes" / name)

    def validate_files(self, files: dict[str, bytes]) -> validation.ValidationReport:
        with tempfile.TemporaryDirectory() as temp_dir:
            root = Path(temp_dir) / "package"
            for name, data in files.items():
                path = root / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
            return validation.validate_package(root)

    def test_shipped_desert_and_moon_packages_validate_with_declared_support(self) -> None:
        for name in ("desert.mmtx", "moon.mmtx"):
            with self.subTest(name=name):
                report = validation.validate_package(REPO_ROOT / "data" / "hexes" / "biomes" / name)
                self.assertTrue(report.ok, report.errors)
                self.assertEqual(report.checks["supportedTerrains"], ["clear", "rough"])
                self.assertEqual(report.checks["waterMasks"], 0)
                self.assertEqual(report.checks["roadMasks"], 0)

    def test_shipped_snow_package_keeps_legacy_validation(self) -> None:
        report = validation.validate_package(REPO_ROOT / "data" / "hexes" / "biomes" / "snow.mmtx")
        self.assertTrue(report.ok, report.errors)
        self.assertNotIn("supportedTerrains", report.checks)
        self.assertEqual(report.checks["waterMasks"], 14)
        self.assertEqual(report.checks["roadMasks"], 14)

    def test_explicit_package_missing_declared_overlay_fails(self) -> None:
        files = self.package_files("desert.mmtx")
        for name in ("terrains/rough-1.png", "terrains/rough-2.png"):
            files.pop(name)
        report = self.validate_files(files)
        self.assertFalse(report.ok)
        self.assertTrue(any("rough" in error and "3 variants" in error for error in report.errors), report.errors)

    def test_explicit_package_declaring_water_without_masks_fails(self) -> None:
        files = self.package_files("desert.mmtx")
        manifest = json.loads(files["manifest.json"].decode("utf-8"))
        manifest["supportedTerrains"] = ["clear", "rough", "water"]
        files["manifest.json"] = json.dumps(manifest).encode("utf-8")
        report = self.validate_files(files)
        self.assertFalse(report.ok)
        self.assertTrue(any("terrains/water is missing canonical masks" in error for error in report.errors), report.errors)

    def test_explicit_package_emitting_unsupported_family_fails(self) -> None:
        files = self.package_files("snow.mmtx")
        manifest = json.loads(files["manifest.json"].decode("utf-8"))
        manifest["supportedTerrains"] = ["clear", "rough"]
        files["manifest.json"] = json.dumps(manifest).encode("utf-8")
        report = self.validate_files(files)
        self.assertFalse(report.ok)
        self.assertTrue(any("is not declared in supportedTerrains" in error for error in report.errors), report.errors)

    def test_conflicting_case_variants_fail_package_validation(self) -> None:
        files = self.package_files("desert.mmtx")
        manifest = json.loads(files["manifest.json"].decode("utf-8"))
        manifest["SupportedTerrains"] = ["clear", "water"]
        files["manifest.json"] = json.dumps(manifest).encode("utf-8")

        report = self.validate_files(files)

        self.assertFalse(report.ok)
        self.assertTrue(any("conflicting case variants" in error for error in report.errors), report.errors)

    def test_legacy_manifest_still_requires_all_families(self) -> None:
        files = self.package_files("desert.mmtx")
        manifest = json.loads(files["manifest.json"].decode("utf-8"))
        manifest.pop("supportedTerrains")
        files["manifest.json"] = json.dumps(manifest).encode("utf-8")
        report = self.validate_files(files)
        self.assertFalse(report.ok)
        self.assertTrue(any("lightwoods" in error for error in report.errors), report.errors)
        self.assertTrue(any("terrains/water is missing canonical masks" in error for error in report.errors), report.errors)


class SupportedTerrainsGeneratorTests(unittest.TestCase):
    def test_desert_and_moon_configs_emit_only_declared_overlay_families(self) -> None:
        for name in ("desert.json", "moon.json"):
            with self.subTest(name=name):
                config = load_config(TOOL_ROOT / "configs" / name)
                self.assertEqual(config.supported_terrains, frozenset({"clear", "rough"}))
                library = SpriteLibrary(config)
                generated = overlays.generate_overlay_variants(config, library)
                names = [asset_name for asset_name, _ in generated]
                self.assertTrue(names)
                self.assertTrue(all(asset_name.startswith("terrains/rough") for asset_name in names), names)

    def test_preview_map_data_uses_filtered_supported_layout(self) -> None:
        desert = make_config({"id": "makamek.biomes.desert", "supportedTerrains": ["clear", "rough"]})
        legacy = make_config({"id": "makamek.biomes.snow"})

        desert_types = {
            terrain["Type"]
            for hex_data in preview.build_preview_map_data(desert)["HexData"]
            for terrain in hex_data["Terrains"]
        }
        legacy_types = {
            terrain["Type"]
            for hex_data in preview.build_preview_map_data(legacy)["HexData"]
            for terrain in hex_data["Terrains"]
        }

        self.assertEqual(desert_types, {preview.TERRAIN_TYPE["clear"], preview.TERRAIN_TYPE["rough"]})
        self.assertTrue(desert_types < legacy_types)
        self.assertIn(preview.TERRAIN_TYPE["water"], legacy_types)
        self.assertIn(preview.TERRAIN_TYPE["road"], legacy_types)
        self.assertIn(preview.TERRAIN_TYPE["heavywoods"], legacy_types)


if __name__ == "__main__":
    unittest.main()
