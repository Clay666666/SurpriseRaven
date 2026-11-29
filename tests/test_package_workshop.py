"""Regression coverage for the offline Workshop handoff."""
import hashlib
import json
import shutil
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import package_workshop as pkg


class PackageWorkshopTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        self.template = self.root / "previous"
        self.content = self.root / "build" / "mods" / pkg.MOD
        self.evidence = self.root / "evidence"
        self.subscription = self.root / "subscription"
        self.report = self.root / "build" / "build-result.json"
        for p in (self.template / "content", self.template / "previews", self.content, self.evidence):
            p.mkdir(parents=True)
        self.manifest = {"id": pkg.MOD, "name": "惊喜渡鸦 / SurpriseRaven", "version": "0.4.8"}
        pkg.write_json(self.content / "SurpriseRaven.json", self.manifest)
        for ext in ("dll", "pck"):
            (self.content / ("SurpriseRaven." + ext)).write_bytes(b"new " + ext.encode())
        pkg.write_json(self.template / "content/SurpriseRaven.json", dict(self.manifest, version="0.4.7"))
        for ext in ("dll", "pck"):
            (self.template / "content" / ("SurpriseRaven." + ext)).write_bytes(b"old " + ext.encode())
        shutil.copytree(self.template / "content", self.subscription)
        (self.template / "mod_id.txt").write_text(pkg.ITEM + "\n")
        (self.template / "image.png").write_bytes(b"cover")
        for name in pkg.PREVIEWS:
            (self.template / "previews" / name).write_bytes(name.encode())
        pkg.write_json(self.template / "workshop.json",
                       {"title": self.manifest["name"], "dependencies": [pkg.DEPENDENCY],
                        "description": "Mod 0.4.7 · Windows Steam 版 0.111.0 / 0.113.1 · RitsuLib 0.6.14\n\n把遗物\n"
                                       "Mod 0.4.7 · Windows (Steam) 0.111.0 / 0.113.1 · RitsuLib 0.6.14\n\nDrag a relic"})
        self.build = {"source_commit": "b" * 40, "game_version": "0.111.1",
                      "payloads": [{"Files": pkg.hashes(self.content)}]}
        self.write_evidence("0.111.1")
        pkg.write_json(self.report, self.build)
        pkg.write_json(self.report.parent / "SurpriseRaven-pck-report.json", {"entries": []})
        pkg.write_json(self.evidence / "beta-missing.json", {"reason": "unavailable"})

    def write_evidence(self, game):
        files = pkg.hashes(self.content)
        game_hash = hashlib.sha256(game.encode()).hexdigest()
        refs = [{"name": "sts2", "sha256": game_hash}]
        for name in ("GodotSharp", "0Harmony"):
            refs.append({"name": name, "sha256": hashlib.sha256(name.encode()).hexdigest()})
        if game == self.build["game_version"]:
            self.build["reference_sha256"] = {r["name"] + ".dll": r["sha256"] for r in refs}
        modules = []
        for folder, names in (("shared", pkg.checks.SHARED), (f"compat/{pkg.GAMES[game]}", pkg.checks.VARIANT_MODULES)):
            for name in names:
                path = f"{folder}/{name}.dll"
                digest = hashlib.sha256(path.encode()).hexdigest()
                refs.append({"name": name, "version": "0.6.16.0", "sha256": digest})
                modules.append({"path": path, "sha256": digest})
        pkg.write_json(self.evidence / f"api-{game}.json", {
            "mod": {"sha256": files["SurpriseRaven.dll"], "name": pkg.MOD, "version": "0.4.8.0"},
            "references": refs, "scopes": ["sts2", "0Harmony", "GodotSharp", "STS2-RitsuLib*"],
            "status": "passed", "failures": [], "checked_members": 2, "checked_types": 1})
        pkg.write_json(self.evidence / f"runtime-{game}.json", {
            "checked_assemblies": modules, "status": "passed", "version": pkg.RUNTIME,
            "game_version": game, "compat_target": pkg.GAMES[game], "game_dll_sha256": game_hash,
            "main_dll_sha256": files["SurpriseRaven.dll"], "main_pck_sha256": files["SurpriseRaven.pck"],
            "main_manifest_sha256": files["SurpriseRaven.json"]})
        ref_hashes = {ref["name"]: ref["sha256"] for ref in refs}
        rows = [{"section": kind, "target": kind, "passed": True, "evidence": "checked"} for kind in
                ("harmony", "coordinate_il", "reflection", "ritsulib", "initialization")]
        pkg.write_json(self.evidence / f"audit-{game}.json", {"game_version": game, "game_dll_sha256": game_hash,
                       "mod_sha256": files["SurpriseRaven.dll"], "status": "passed", "details": rows,
                       "godot_sha256": ref_hashes["GodotSharp"], "ritsu_runtime_sha256": ref_hashes["STS2-RitsuLib.Runtime"]})

    def package_fixture(self):
        with patch.object(pkg, "read_build", return_value=(self.build, self.content, self.manifest)), \
             patch.object(pkg, "check_media"):
            return pkg.archive(self.report, self.template, self.root / "dist", self.evidence, self.subscription)

    def test_blocked_candidate_keeps_previous_files_and_is_repeatable(self):
        before = pkg.hashes(self.template)
        root, status = self.package_fixture()
        self.assertEqual((root.name, status), ("b" * 40, "blocked-candidate"))
        workspace = root / "workshop"
        self.assertEqual(set(p.name for p in root.iterdir()),
                         {"workshop", "verification", "SurpriseRaven-0.4.8.zip", "SHA256SUMS.txt", "RELEASE_NOTES.md"})
        self.assertEqual(set(p.name for p in workspace.iterdir()),
                         {"content", "workshop.json", "mod_id.txt", "image.png", "previews"})
        self.assertEqual(pkg.hashes(workspace / "content"), pkg.hashes(self.content))
        text = json.loads((workspace / "workshop.json").read_bytes())["description"]
        self.assertIn("0.111.1 离线检查通过", text)
        self.assertIn("0.114.0 game reference unavailable", text)
        self.assertNotIn("RitsuLib 0.6.14", text)
        self.assertEqual(before, pkg.hashes(self.template))
        with zipfile.ZipFile(root / "SurpriseRaven-0.4.8.zip") as player:
            self.assertEqual(player.read("mods/SurpriseRaven/SurpriseRaven.dll"), b"new dll")
            self.assertIn("LICENSE", player.namelist())
        sums = dict((path, digest) for digest, path in
                    (row.split("  ", 1) for row in (root / "SHA256SUMS.txt").read_text().splitlines()))
        self.assertEqual(sums, {k: v for k, v in pkg.hashes(root).items() if k != "SHA256SUMS.txt"})
        self.assertEqual(self.package_fixture(), (root, status))
        (root / "RELEASE_NOTES.md").write_text("external change")
        with self.assertRaisesRegex(ValueError, "Refusing to overwrite"):
            self.package_fixture()
        self.assertEqual((root / "RELEASE_NOTES.md").read_text(), "external change")

    def test_both_real_reports_pass_and_wrong_payload_is_rejected(self):
        (self.evidence / "beta-missing.json").unlink()
        self.write_evidence("0.114.0")
        self.assertEqual(pkg.check_evidence(self.evidence, self.content, "0.4.8", self.build),
                         {"0.111.1": "passed", "0.114.0": "passed"})
        path = self.evidence / "runtime-0.114.0.json"
        runtime = pkg.checks.read_json(path)
        runtime["main_pck_sha256"] = "0" * 64
        pkg.write_json(path, runtime)
        with self.assertRaisesRegex(ValueError, "Wrong runtime/payload"):
            pkg.check_evidence(self.evidence, self.content, "0.4.8", self.build)

    def test_missing_scope_or_reference_and_mismatched_audit_hash(self):
        path = self.evidence / "api-0.111.1.json"
        for field in ("scopes", "references"):
            self.write_evidence("0.111.1")
            api = pkg.checks.read_json(path)
            api[field].pop()
            pkg.write_json(path, api)
            with self.subTest(field=field), self.assertRaisesRegex(ValueError, "Missing required API"):
                pkg.check_evidence(self.evidence, self.content, "0.4.8", self.build)
        self.write_evidence("0.111.1")
        path = self.evidence / "audit-0.111.1.json"
        audit = pkg.checks.read_json(path)
        audit["godot_sha256"] = "0" * 64
        pkg.write_json(path, audit)
        with self.assertRaisesRegex(ValueError, "Audit and API reference hashes differ"):
            pkg.check_evidence(self.evidence, self.content, "0.4.8", self.build)

    def test_missing_or_failing_audit_rows_remain_incomplete(self):
        for remove in (True, False):
            self.write_evidence("0.111.1")
            path = self.evidence / "audit-0.111.1.json"
            audit = pkg.checks.read_json(path)
            if remove:
                audit["details"].pop()
            else:
                audit["details"][0]["passed"] = False
            pkg.write_json(path, audit)
            states = pkg.check_evidence(self.evidence, self.content, "0.4.8", self.build)
            self.assertEqual(states["0.111.1"], "offline review incomplete")

    def test_altered_copied_workshop_metadata_or_images_rejected(self):
        copyfile = shutil.copyfile
        for filename in ("mod_id.txt", "image.png", "01-landing.gif"):
            def alter(source, target):
                copyfile(source, target)
                if Path(source).name == filename:
                    Path(target).write_bytes(b"changed")
            with self.subTest(filename=filename), patch.object(shutil, "copyfile", side_effect=alter):
                with self.assertRaisesRegex(ValueError, "Workshop template checksum differs"):
                    self.package_fixture()


if __name__ == "__main__":
    unittest.main()
