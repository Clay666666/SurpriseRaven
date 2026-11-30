import hashlib
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).parents[1] / "tools"))
import prune_steam_mirrors as retention
from sync_steam_mirrors import verify_copy, write


class RetentionTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.library = Path(self.temp.name)
        self.root = self.library / "mirrors"
        self.root.mkdir()
        self.header = {"schema": 1, "app_id": 2868840, "depot_id": 2868841}
        write(self.root / ".sts2-managed-mirrors.json", self.header)
        self.entries = {}
        patcher = mock.patch.object(retention, "read_manifest",
                                    side_effect=lambda path, gid: self.entries[gid])
        patcher.start()
        self.addCleanup(patcher.stop)
        patcher = mock.patch.object(retention, "game_process_present", return_value=False)
        self.process = patcher.start()
        self.addCleanup(patcher.stop)
        self.current = {"public": self.snapshot("public", 300),
                        "public-beta": self.snapshot("public-beta", 601)}
        self.previous = {"public": self.snapshot("public", 400)}
        write(self.root / "current.json", {**self.header, "branches": self.current, "previous": self.previous})

    def snapshot(self, branch, number):
        gid = str(number + 1000)
        folder = self.root / branch / f"{number}-{gid}"
        folder.mkdir(parents=True)
        items = {
            "release_info.json": b'{"version":"v0.114.0"}',
            "data_sts2_windows_x86_64/sts2.runtimeconfig.json": b'{"runtimeOptions":{"tfm":"net9.0"}}',
            "SlayTheSpire2.exe": b"fictional game",
        }
        for filename, blob in items.items():
            p = folder / filename
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(blob)
        manifest = self.root / "manifests" / f"2868841_{gid}.manifest"
        manifest.parent.mkdir(parents=True, exist_ok=True)
        manifest.write_bytes(gid.encode())
        sha = hashlib.sha256(manifest.read_bytes()).hexdigest()
        self.entries[gid] = ({name: (len(data), hashlib.sha1(data).hexdigest()) for name, data in items.items()}, sha)
        record = {"directory": str(folder), "build_id": number, "manifest_id": gid, "manifest_sha256": sha}
        receipt = self.root / "receipts" / branch / f"{folder.name}.json"
        receipt.parent.mkdir(parents=True, exist_ok=True)
        write(receipt, {**self.header, "branch": branch, "snapshot": record})
        return record

    def test_reclaims_only_older_verified_versions_and_keeps_rollback(self):
        candidate = Path(self.snapshot("public", 500)["directory"])
        report = retention.prune_locked(self.root, self.library, verify_copy)
        self.assertEqual(report["removed"], [str(candidate)])
        self.assertFalse(candidate.exists())
        protected = self.current | {"rollback": self.previous["public"]}
        self.assertTrue(all(Path(record["directory"]).is_dir() for record in protected.values()))
        old = {**self.header, "branches": self.current, "previous": self.previous}
        changed = self.current | {"public": self.previous["public"]}
        self.assertEqual(retention.rollback_records(old, changed), {"public": self.current["public"]})

    def test_preserves_additional_missing_or_linked_files(self):
        extra = Path(self.snapshot("public", 700)["directory"])
        (extra / "user.log").write_text("keep")
        missing = Path(self.snapshot("public", 710)["directory"])
        (missing / "SlayTheSpire2.exe").unlink()
        linked = Path(self.snapshot("public", 720)["directory"])
        os.link(linked / "SlayTheSpire2.exe", self.library / "outside.exe")
        report = retention.prune_locked(self.root, self.library, verify_copy)
        self.assertEqual(report["removed"], [])
        self.assertEqual({row["directory"] for row in report["retained"]}, {str(extra), str(missing), str(linked)})
        self.assertEqual((extra / "user.log").read_text(), "keep")

    def test_preserves_while_a_game_is_running(self):
        candidate = Path(self.snapshot("public", 800)["directory"])
        self.process.return_value = True
        report = retention.prune_locked(self.root, self.library, verify_copy)
        self.assertEqual(report["removed"], [])
        self.assertEqual(report["retained"][0]["reason"], "A game process is running")
        self.assertTrue(candidate.is_dir())


if __name__ == "__main__":
    unittest.main()
