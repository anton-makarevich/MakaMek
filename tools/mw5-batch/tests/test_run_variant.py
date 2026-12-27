"""Unit tests for the MW5 batch orientation and assembly guards."""

from __future__ import annotations

import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

MODULE_PATH = Path(__file__).resolve().parents[1] / "run-variant.py"
SPEC = importlib.util.spec_from_file_location("run_variant", MODULE_PATH)
run_variant = importlib.util.module_from_spec(SPEC)
assert SPEC.loader is not None
SPEC.loader.exec_module(run_variant)


class RenderYawTests(unittest.TestCase):
    def test_source_space_board_uses_board_facing_yaw(self) -> None:
        self.assertEqual(run_variant.render_yaw("mw5-source", "board"), 90.0)

    def test_source_space_canonical_views_use_view_yaw(self) -> None:
        self.assertEqual(run_variant.render_yaw("mw5-source", "preview"), -90.0)
        self.assertEqual(run_variant.render_yaw("mw5-source", "prone"), -90.0)

    def test_canonical_models_need_no_yaw(self) -> None:
        for view in ("board", "preview", "prone"):
            with self.subTest(view=view):
                self.assertEqual(run_variant.render_yaw("canonical", view), 0.0)

    def test_board_prefers_reported_yaw(self) -> None:
        assembly = {"modelSpace": "mw5-source", "modelYawDegrees": 45}
        self.assertEqual(run_variant.assembly_render_yaw(assembly, "board"), 45.0)

    def test_preview_ignores_board_facing_reported_yaw(self) -> None:
        assembly = {"modelSpace": "mw5-source", "modelYawDegrees": 90}
        self.assertEqual(run_variant.assembly_render_yaw(assembly, "preview"), -90.0)


class AssemblyCompletenessTests(unittest.TestCase):
    def base_report(self) -> dict:
        return {
            "modelSpace": "mw5-source",
            "modelYawDegrees": 90,
            "vertexCount": 100,
            "triangleCount": 50,
            "parts": [
                {
                    "kind": "body",
                    "assetPath": "body",
                    "glbPath": r"C:\old\body.glb",
                    "vertexCount": 80,
                    "triangleCount": 40,
                },
                {
                    "kind": "cockpit",
                    "assetPath": "cockpit",
                    "glbPath": r"C:\old\cockpit.glb",
                    "bone": "Cockpit",
                    "vertexCount": 20,
                    "triangleCount": 10,
                },
            ],
            "warnings": [],
        }

    def test_intact_assembly_passes(self) -> None:
        self.assertIsNone(run_variant.assembly_completeness_problem(self.base_report()))

    def test_invalid_model_space_fails(self) -> None:
        report = self.base_report()
        report["modelSpace"] = "unknown"
        self.assertIn("modelSpace", run_variant.assembly_completeness_problem(report))

    def test_missing_cockpit_fails(self) -> None:
        report = self.base_report()
        report["parts"] = [part for part in report["parts"] if part["kind"] != "cockpit"]
        self.assertIn("cockpit", run_variant.assembly_completeness_problem(report))

    def test_empty_cockpit_fails(self) -> None:
        report = self.base_report()
        report["parts"][1]["vertexCount"] = 0
        self.assertIn("geometry", run_variant.assembly_completeness_problem(report))

    def test_missing_bone_warning_fails(self) -> None:
        report = self.base_report()
        report["warnings"] = ["cockpit: bone 'Cockpit' not found; part placed at the origin"]
        self.assertIn("missing part", run_variant.assembly_completeness_problem(report))

    def test_missing_blueprint_warning_passes(self) -> None:
        report = self.base_report()
        report["warnings"] = [
            "cockpit blueprint 'Cockpit' not found; cockpit placed at its bone without offset",
        ]
        self.assertIsNone(run_variant.assembly_completeness_problem(report))

    def test_static_and_animated_parts_must_match(self) -> None:
        static = self.base_report()
        animated = self.base_report()
        for part in animated["parts"]:
            part["glbPath"] = part["glbPath"].replace(r"C:\old", r"C:\new")
        self.assertIsNone(run_variant.assembly_pair_problem(static, animated))
        animated["parts"][1]["triangleCount"] = 9
        self.assertIsNotNone(run_variant.assembly_pair_problem(static, animated))


class MaskPaletteTests(unittest.TestCase):
    def test_matching_palettes_in_different_key_order_pass(self) -> None:
        top_down = {"LeftArm": 102, "RightArm": 119, "LeftLeg": 153, "RightLeg": 170}
        preview = {"RightLeg": 170, "LeftLeg": 153, "RightArm": 119, "LeftArm": 102}
        prone = {"LeftLeg": 153, "LeftArm": 102, "RightLeg": 170, "RightArm": 119}

        self.assertIsNone(run_variant.mask_palette_mismatch(
            {"top-down": top_down, "preview": preview, "prone": prone}))

    def test_swapped_ids_report_differing_view_and_mappings(self) -> None:
        top_down = {"LeftArm": 1, "RightArm": 2, "LeftLeg": 3, "RightLeg": 4}
        preview = {"LeftArm": 2, "RightArm": 1, "LeftLeg": 3, "RightLeg": 4}

        problem = run_variant.mask_palette_mismatch({"top-down": top_down, "preview": preview})

        self.assertIsNotNone(problem)
        self.assertIn("preview", problem)
        self.assertIn("top-down", problem)
        self.assertIn("'LeftArm': 2", problem)

    def test_load_mask_palette_artifact_reads_root_palette(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary) / "unit-mask-palette.json"
            path.write_text(json.dumps({"palette": {"LeftArm": 102}}), encoding="utf-8")

            self.assertEqual({"LeftArm": 102}, run_variant.load_mask_palette_artifact(path))

    def test_overflowing_palette_id_is_reported_as_unreadable(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for name in ("unit-mask-palette.json", "unit-preview-mask-palette.json",
                         "unit-prone-mask-palette.json"):
                (root / name).write_text(json.dumps({"palette": {"LeftArm": 102}}),
                                         encoding="utf-8")
            (root / "unit-mask-palette.json").write_text(
                '{"palette":{"LeftArm":1e400}}', encoding="utf-8")

            problem = run_variant.Runner.mask_palette_problem(
                object(), {"sheet": root, "preview": root})

            self.assertIsNotNone(problem)
            self.assertIn("top-down", problem)
            self.assertIn("unreadable", problem)


if __name__ == "__main__":
    unittest.main()
