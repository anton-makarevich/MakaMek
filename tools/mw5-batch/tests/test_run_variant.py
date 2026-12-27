"""Unit tests for the MW5 batch orientation and assembly guards."""

from __future__ import annotations

import importlib.util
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
        assembly = {"modelSpace": "mw5-source", "modelYawDegrees": 90}
        self.assertEqual(run_variant.assembly_render_yaw(assembly, "board"), 90.0)

    def test_preview_ignores_board_facing_reported_yaw(self) -> None:
        assembly = {"modelSpace": "mw5-source", "modelYawDegrees": 90}
        self.assertEqual(run_variant.assembly_render_yaw(assembly, "preview"), -90.0)


class AssemblyCompletenessTests(unittest.TestCase):
    def base_report(self) -> dict:
        return {
            "vertexCount": 100,
            "triangleCount": 50,
            "parts": [
                {"kind": "body", "assetPath": "body", "vertexCount": 80, "triangleCount": 40},
                {
                    "kind": "cockpit",
                    "assetPath": "cockpit",
                    "bone": "Cockpit",
                    "vertexCount": 20,
                    "triangleCount": 10,
                },
            ],
            "warnings": [],
        }

    def test_intact_assembly_passes(self) -> None:
        self.assertIsNone(run_variant.assembly_completeness_problem(self.base_report()))

    def test_missing_cockpit_fails(self) -> None:
        report = self.base_report()
        report["parts"] = [part for part in report["parts"] if part["kind"] != "cockpit"]
        self.assertIn("cockpit", run_variant.assembly_completeness_problem(report))

    def test_empty_cockpit_fails(self) -> None:
        report = self.base_report()
        report["parts"][1]["vertexCount"] = 0
        self.assertIn("geometry", run_variant.assembly_completeness_problem(report))

    def test_missing_part_warning_fails(self) -> None:
        report = self.base_report()
        report["warnings"] = ["bone 'Cockpit' not found; part skipped"]
        self.assertIn("missing part", run_variant.assembly_completeness_problem(report))

    def test_static_and_animated_parts_must_match(self) -> None:
        static = self.base_report()
        animated = self.base_report()
        self.assertIsNone(run_variant.assembly_pair_problem(static, animated))
        animated["parts"][1]["triangleCount"] = 9
        self.assertIsNotNone(run_variant.assembly_pair_problem(static, animated))


if __name__ == "__main__":
    unittest.main()
