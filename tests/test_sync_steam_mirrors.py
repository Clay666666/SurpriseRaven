"""Offline coverage for publication and Steam download coordination."""
import hashlib
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).parents[1] / "tools"))
import sync_steam_mirrors as mirrors


class SynchronizationTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        home = Path(temp.name)
        self.steam = home / "Steam"
        self.library = home / "Library"
        self.root = self.library / "sts2-mod-mirrors"
        (self.steam / "appcache").mkdir(parents=True)
        (self.steam / "appcache/appinfo.vdf").touch()
        (self.library / "steamapps").mkdir(parents=True)
        (self.library / "steamapps/appmanifest_2868840.acf").touch()
        self.live, self.depot = mirrors.layout(self.steam, self.library)
        self.targets = {"public": {"build_id": 10, "manifest_id": "100"},
                        "public-beta": {"build_id": 20, "manifest_id": "200"}}
        self.entries = {}
        self.add_patch("read_branches", side_effect=lambda path: self.targets)
        self.add_patch("manifest_for", side_effect=lambda steam, library, root, gid: self.entries[gid])
        self.add_patch("steam_session", return_value="test.session")
        self.dispatch = self.add_patch("dispatch")
        self.payload(self.depot, "100", "0.111.1")
        self.payload(self.live, "200", "0.114.0")

    def add_patch(self, *args, **kwargs):
        patcher = mock.patch.object(mirrors, *args, **kwargs)
        self.addCleanup(patcher.stop)
        return patcher.start()

    def payload(self, origin, gid, version):
        content = {
            "SlayTheSpire2.exe": b"test",
            "SlayTheSpire2.pck": b"game assets",
            "release_info.json": json.dumps({"version": "v" + version}).encode(),
            mirrors.DATA + "/sts2.runtimeconfig.json": b'{"runtimeOptions":{"tfm":"net9.0"}}',
        }
        for name, data in content.items():
            path = origin / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
        self.entries[gid] = ({name: (len(data), hashlib.sha1(data).hexdigest()) for name, data in content.items()},
                             hashlib.sha256(gid.encode()).hexdigest())

    def sync(self, **kwargs):
        return mirrors.sync(self.steam, self.library, self.root, **kwargs)

    def test_publish_and_replace_after_both_branches_verify(self):
        extras = self.live / "mods" / "user.conf"
        extras.parent.mkdir()
        extras.write_text("user")
        first = self.sync()
        self.assertEqual(first["status"], "updated")
        beta = Path(first["branches"]["public-beta"]["directory"])
        self.assertFalse((beta / "mods").exists())
        self.assertFalse((beta / "SlayTheSpire2.exe").samefile(self.live / "SlayTheSpire2.exe"))
        self.assertEqual(self.sync(verify=True)["status"], "unchanged")
        original_index = (self.root / "current.json").read_bytes()
        self.targets["public-beta"] = {"build_id": 21, "manifest_id": "201"}
        self.payload(self.live, "201", "0.115.0")
        (self.live / "SlayTheSpire2.pck").write_bytes(b"wrong bytes")
        with self.assertRaises(mirrors.Waiting):
            self.sync()
        self.assertEqual((self.root / "current.json").read_bytes(), original_index)
        self.dispatch.assert_not_called()
        self.payload(self.live, "201", "0.115.0")
        update = self.sync()
        self.assertEqual(update["status"], "updated")
        self.assertEqual(update["previous"]["public-beta"], first["branches"]["public-beta"])
        self.assertEqual(update["branches"]["public-beta"]["game_version"], "0.115.0")
        self.assertTrue(beta.is_dir())
        self.assertEqual(extras.read_text(), "user")

    def test_missing_content_submits_only_one_explicit_request(self):
        (self.depot / "SlayTheSpire2.pck").unlink()
        with self.assertRaises(mirrors.Waiting):
            self.sync()
        self.dispatch.assert_not_called()
        with self.assertRaises(mirrors.Waiting):
            self.sync(download=True)
        self.dispatch.assert_called_once_with(self.steam, "100")
        with self.assertRaises(mirrors.Waiting):
            self.sync(download=True)
        self.dispatch.assert_called_once_with(self.steam, "100")
        self.assertFalse((self.root / "current.json").exists())

    def test_steam_log_tracks_only_the_requested_manifest(self):
        log = self.steam / "logs/console_log.txt"
        log.parent.mkdir()
        log.touch()
        job = {"manifest_id": "100", "log_cursor": mirrors.log_cursor(log)}
        with log.open("a") as stream:
            stream.write("ExecCommandLine: steam -console +download_depot 2868840 2868841 200\n")
            stream.write("Downloading depot 2868841  \n")
            stream.write("Depot download complete : depot_2868841 (manifest 200)\n")
        self.assertEqual(mirrors.download_outcome(self.steam, job), "unacknowledged")
        with log.open("a") as stream:
            stream.write("ExecCommandLine: steam -console +download_depot 2868840 2868841 100\n")
        self.assertEqual(mirrors.download_outcome(self.steam, job), "pending")
        with log.open("a") as stream:
            stream.write("Depot download complete : depot_2868841 (manifest 100)\n")
        self.assertEqual(mirrors.download_outcome(self.steam, job), "completed")


if __name__ == "__main__":
    unittest.main()
