"""Read the local Valve AppInfo v41 cache and Windows SteamPipe depot manifests."""
import hashlib
import io
import re
import struct
import zipfile
from pathlib import Path

APP_ID = 2868840
DEPOT_ID = 2868841
BRANCHES = ("public", "public-beta")
APPINFO_V41 = 0x07564429
PAYLOAD, METADATA, SIGNATURE, END = 0x71F617D0, 0x1F4812BE, 0x1B81B817, 0x32C415AB


class Reader:
    def __init__(self, data: bytes):
        self.data = data
        self.pos = 0

    def take(self, size: int) -> bytes:
        if size < 0 or size > len(self.data) - self.pos:
            raise ValueError("Truncated Steam metadata")
        start = self.pos
        self.pos += size
        return self.data[start:self.pos]

    def uint(self, size: int) -> int:
        return int.from_bytes(self.take(size), "little")

    def string(self) -> str:
        end = self.data.find(b"\0", self.pos)
        if end < 0:
            raise ValueError("Unterminated AppInfo string")
        return self.take(end - self.pos + 1)[:-1].decode("utf-8")

    def varint(self) -> int:
        value = 0
        for shift in range(0, 64, 7):
            byte = self.uint(1)
            if shift == 63 and byte > 1:
                break
            value |= (byte & 127) << shift
            if byte < 128:
                return value
        raise ValueError("Invalid protobuf uint64")


def _app_fields(reader: Reader, keys: list[str], depth: int = 0) -> dict:
    if depth > 100:
        raise ValueError("AppInfo key nesting is too deep")
    result = {}
    while (kind := reader.uint(1)) != 8:
        index = reader.uint(4)
        if index >= len(keys):
            raise ValueError("Invalid AppInfo key index")
        key = keys[index]
        if kind == 0:
            value = _app_fields(reader, keys, depth + 1)
        elif kind == 1:
            value = reader.string()
        elif kind in (2, 7):
            value = reader.uint(4 if kind == 2 else 8)
        elif kind == 3:
            value = struct.unpack("<f", reader.take(4))[0]
        else:
            raise ValueError(f"Unsupported AppInfo KeyValues type {kind}")
        if key in result:
            raise ValueError(f"Duplicate AppInfo key {key!r}")
        result[key] = value
    return result


def _identifier(value, maximum: int) -> int:
    if not re.fullmatch(r"[1-9][0-9]{0,19}", str(value)) or int(value) > maximum:
        raise ValueError(f"Invalid Steam identifier {value!r}")
    return int(value)


def read_branches(appinfo_path) -> dict:
    """Return build IDs and Windows depot manifest IDs for both game branches."""
    reader = Reader(Path(appinfo_path).read_bytes())
    if reader.uint(4) != APPINFO_V41:
        raise ValueError("Unsupported Valve appinfo.vdf format (expected v41)")
    reader.take(4)  # Steam universe
    key_offset = reader.uint(8)
    if not 16 <= key_offset < len(reader.data):
        raise ValueError("Invalid AppInfo key table offset")
    table = Reader(reader.data[key_offset:])
    keys = [table.string() for _ in range(table.uint(4))]
    records = Reader(reader.data[reader.pos:key_offset])
    while (app_id := records.uint(4)) != 0:
        entry = records.take(records.uint(4))
        if app_id != APP_ID:
            continue
        record = Reader(entry)
        record.take(60)  # state, last update, access token, text hash, change number and binary hash
        tree = _app_fields(record, keys)
        if record.pos != len(entry):
            raise ValueError("Trailing data in AppInfo record")
        try:
            app = tree["appinfo"]
            if _identifier(app["appid"], 2**32 - 1) != APP_ID:
                raise ValueError("Inconsistent AppInfo app ID")
            depots = app["depots"]
            manifests = depots[str(DEPOT_ID)]["manifests"]
            return {
                branch: {
                    "build_id": _identifier(depots["branches"][branch]["buildid"], 2**32 - 1),
                    "manifest_id": str(_identifier(manifests[branch]["gid"], 2**64 - 1)),
                }
                for branch in BRANCHES
            }
        except (KeyError, TypeError) as exc:
            raise ValueError("Incomplete public/public-beta Windows depot records") from exc
    raise ValueError(f"App {APP_ID} is absent from Steam's cache")


def _proto(data: bytes) -> dict:
    reader = Reader(data)
    result = {}
    while reader.pos < len(data):
        tag = reader.varint()
        field, wire = divmod(tag, 8)
        if not 0 < field < 2**29:
            raise ValueError("Invalid protobuf field number")
        if wire == 0:
            value = reader.varint()
        elif wire in (1, 5):
            value = reader.uint(8 if wire == 1 else 4)
        elif wire == 2:
            value = reader.take(reader.varint())
        else:
            raise ValueError(f"Unsupported SteamPipe protobuf wire type {wire}")
        result.setdefault(field, []).append(value)
    return result


def _one(fields, number, expected, default=None):
    values = fields.get(number, [default])
    if len(values) != 1 or not isinstance(values[0], expected):
        raise ValueError(f"Missing, duplicated or malformed manifest field {number}")
    return values[0]


def _relative_name(raw: bytes) -> str:
    name = raw.decode("utf-8").replace("\\", "/")
    for part in name.split("/"):
        device = part.split(".", 1)[0].rstrip(" ")
        if (not part or part in (".", "..") or part.endswith((" ", "."))
                or re.search(r'[\x00-\x1f<>:"|?*]', part)
                or re.fullmatch(r"CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(?:COM|LPT)[1-9¹²³]", device, re.I)):
            raise ValueError(f"Unsafe Windows depot path: {name!r}")
    return name


def _manifest_content(raw: bytes) -> bytes:
    if not raw.startswith(b"PK\x03\x04"):
        return raw
    try:
        with zipfile.ZipFile(io.BytesIO(raw)) as archive:
            files = archive.infolist()
            if len(files) != 1 or files[0].is_dir() or files[0].file_size > 128 * 1024 * 1024:
                raise ValueError("Expected one SteamPipe manifest in the ZIP wrapper")
            return archive.read(files[0])
    except (zipfile.BadZipFile, RuntimeError, NotImplementedError) as exc:
        raise ValueError("Unreadable ZIP-wrapped SteamPipe manifest") from exc


def read_manifest(path, gid) -> tuple[dict, str]:
    """Read one unencrypted SteamPipe manifest. Return safe paths and original-file SHA-256."""
    raw = Path(path).read_bytes()
    reader = Reader(_manifest_content(raw))
    sections = {}
    for expected in (PAYLOAD, METADATA, SIGNATURE):
        if reader.uint(4) != expected:
            raise ValueError("Invalid SteamPipe manifest sections")
        sections[expected] = reader.take(reader.uint(4))
    if reader.uint(4) != END or reader.pos != len(reader.data):
        raise ValueError("Invalid SteamPipe manifest end marker")
    meta = _proto(sections[METADATA])
    if _one(meta, 1, int) != DEPOT_ID or _one(meta, 2, int) != _identifier(gid, 2**64 - 1):
        raise ValueError("Unexpected Windows depot ID or manifest ID")
    if _one(meta, 4, int, 0):
        raise ValueError("Encrypted depot filenames cannot be verified from the local manifest")

    entries = {}
    spellings = {}
    files = set()
    directories = set()
    for mapping in _proto(sections[PAYLOAD]).get(1, []):
        if not isinstance(mapping, bytes):
            raise ValueError("Invalid file mapping")
        info = _proto(mapping)
        name = _relative_name(_one(info, 1, bytes))
        flags = _one(info, 3, int, 0)
        if flags & (512 | 4) or _one(info, 7, bytes, b""):
            raise ValueError(f"Symlink or encrypted depot entry {name!r}")
        if name in entries:
            raise ValueError(f"Duplicate depot entry {name!r}")
        parts = name.split("/")
        for count in range(1, len(parts) + 1):
            prefix = "/".join(parts[:count])
            if spellings.setdefault(prefix.casefold(), prefix) != prefix:
                raise ValueError(f"Case collision at depot path {prefix!r}")
            if count < len(parts):
                directories.add(prefix)
        size = _one(info, 2, int, 0)
        if flags & 64:
            if size:
                raise ValueError(f"Nonzero size for directory {name!r}")
            directories.add(name)
            entries[name] = None
        else:
            digest = _one(info, 5, bytes)
            if len(digest) != 20:
                raise ValueError(f"Invalid SHA-1 for {name!r}")
            files.add(name)
            entries[name] = (size, digest.hex())
    if not files or files & directories:
        raise ValueError("Empty depot or file/directory conflict")
    if 5 in meta and sum(size for size, _ in filter(None, entries.values())) != _one(meta, 5, int):
        raise ValueError("Depot file sizes do not match manifest metadata")
    return entries, hashlib.sha256(raw).hexdigest()
