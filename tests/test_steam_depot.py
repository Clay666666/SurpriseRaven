import hashlib
import io
from pathlib import Path
import struct
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import steam_depot as depot


def u32(value):
    return struct.pack("<I", value)


def app_cache(branches=None, manifest_branches=None, payload_app_id=depot.APP_ID):
    branches = {"public": {"buildid": 100}, "public-beta": {"buildid": 101}} if branches is None else branches
    manifests = {"public": {"gid": "123"}, "public-beta": {"gid": "124"}} if manifest_branches is None else manifest_branches
    info = {"appinfo": {"appid": payload_app_id, "depots": {"branches": branches, "2868841": {"manifests": manifests}}}}
    keys = []

    def encode(obj):
        out = bytearray()
        for key, value in obj.items():
            if key not in keys:
                keys.append(key)
            kind = 0 if isinstance(value, dict) else 2 if isinstance(value, int) else 1
            out.extend(bytes([kind]) + u32(keys.index(key)))
            if kind == 0:
                out.extend(encode(value))
            elif kind == 2:
                out.extend(u32(value))
            else:
                out.extend(value.encode() + b"\0")
        return bytes(out) + b"\x08"

    record = bytes(60) + encode(info)
    unrelated = u32(7) + u32(60) + bytes(60)
    records = unrelated + u32(depot.APP_ID) + u32(len(record)) + record + u32(0)
    table = u32(len(keys)) + b"".join(k.encode() + b"\0" for k in keys)
    return struct.pack("<IIQ", depot.APPINFO_V41, 1, 16 + len(records)) + records + table


def varint(x):
    out = bytearray()
    while x >= 128:
        out.append(128 | (x & 127))
        x >>= 7
    out.append(x)
    return bytes(out)


def field(number, value):
    if isinstance(value, int):
        return varint(number * 8) + varint(value)
    return varint(number * 8 + 2) + varint(len(value)) + value


SHA = hashlib.sha1(b"abc").digest()


def mapping(name, size=3, flags=0, digest=SHA, link=None):
    result = field(1, name.encode()) + field(2, size) + field(3, flags) + field(5, digest)
    if link is not None:
        result += field(7, link)
    return result


def manifest(mappings, depot_id=2868841, gid=123, encrypted=0, total=None):
    metadata = field(1, depot_id) + field(2, gid) + field(4, encrypted)
    if total is not None:
        metadata += field(5, total)
    sections = ((depot.PAYLOAD, b"".join(field(1, entry) for entry in mappings)),
                (depot.METADATA, metadata), (depot.SIGNATURE, b""))
    return b"".join(struct.pack("<II", key, len(body)) + body for key, body in sections) + u32(depot.END)


class DepotTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.path = Path(temp.name) / "cache"

    def parse(self, raw, gid="123"):
        self.path.write_bytes(raw)
        return depot.read_manifest(self.path, gid)

    def test_public_and_beta_appinfo_v41(self):
        self.path.write_bytes(app_cache())
        self.assertEqual(depot.read_branches(self.path),
                         {"public": {"build_id": 100, "manifest_id": "123"},
                          "public-beta": {"build_id": 101, "manifest_id": "124"}})

    def test_unknown_appinfo_format_missing_branch_and_wrong_app(self):
        valid = app_cache()
        for raw in (u32(0) + valid[4:], valid[:15], valid[:-3],
                    app_cache(payload_app_id=7), app_cache(branches={"public": {"buildid": 100}}),
                    app_cache(manifest_branches={"public": {"gid": "0"}, "public-beta": {"gid": "124"}})):
            with self.subTest(raw=raw[:12]):
                self.path.write_bytes(raw)
                with self.assertRaises(ValueError):
                    depot.read_branches(self.path)

    def test_read_plain_and_zip_wrapped_file_mapping(self):
        raw = manifest([mapping("assets", size=0, flags=64, digest=bytes(20)),
                        mapping(r"assets\entry.bin")], total=3)
        zipped = io.BytesIO()
        with zipfile.ZipFile(zipped, "w", zipfile.ZIP_DEFLATED) as archive:
            archive.writestr("file.manifest", raw)
        for serialized in (raw, zipped.getvalue()):
            entries, identity = self.parse(serialized)
            self.assertEqual(entries, {"assets": None, "assets/entry.bin": (3, SHA.hex())})
            self.assertEqual(identity, hashlib.sha256(serialized).hexdigest())

    def test_wrong_section_identity_size_digest_or_encryption(self):
        sample = [mapping("test")]
        valid = manifest(sample)
        for raw in (manifest(sample, depot_id=5), manifest(sample, gid=124), manifest(sample, total=6),
                    manifest(sample, encrypted=1), manifest([mapping("file", flags=4)]),
                    manifest([mapping("file", digest=bytes(3))]), valid[:-1], valid + b"x",
                    u32(depot.SIGNATURE) + valid[4:], valid[:12] + bytes([255]) * 15):
            with self.subTest(raw=raw[:12]), self.assertRaises(ValueError):
                self.parse(raw)

    def test_invalid_or_ambiguous_windows_names(self):
        for name in ("", "dir/../file", "/evil", r"C:\file", r"\\host\share", r"\\?\C:\path",
                     "dir//x", "abc:stream", "con.txt", "LPT¹.log", "a/NUL .dat", "folder/x ",
                     "dot.", "x*", "x|", "a/<child>", "a/\x00", "a/\x15"):
            with self.subTest(name=name), self.assertRaises(ValueError):
                self.parse(manifest([mapping(name)]))
        for names in (("x", "x"), ("a/x", "A/y"), ("A", "a"), ("file", "file/child"),
                      ("file/child", "file")):
            with self.subTest(names=names), self.assertRaises(ValueError):
                self.parse(manifest([mapping(n) for n in names]))

    def test_reject_links_and_ambiguous_archives(self):
        for entry in (mapping("link", flags=512), mapping("link", link=b"target")):
            with self.assertRaises(ValueError):
                self.parse(manifest([entry]))
        buf = io.BytesIO()
        with zipfile.ZipFile(buf, "w") as archive:
            for name in ("a.manifest", "b.manifest"):
                archive.writestr(name, manifest([mapping("file")]))
        with self.assertRaises(ValueError):
            self.parse(buf.getvalue())


if __name__ == "__main__":
    unittest.main()
