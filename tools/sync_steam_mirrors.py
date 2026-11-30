"""Synchronize verified Windows source mirrors. Does not launch or configure the game."""
import argparse
from contextlib import contextmanager, ExitStack
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time
import uuid

import ritsulib_check as checks
from steam_depot import read_branches, read_manifest
from prune_steam_mirrors import prune_locked, rollback_records

APP, DEPOT = 2868840, 2868841
BRANCHES = ("public", "public-beta")
DATA = "data_sts2_windows_x86_64"
REQUIRED = {"SlayTheSpire2.exe", "SlayTheSpire2.pck", "release_info.json",
            *(f"{DATA}/{name}" for name in ("sts2.dll", "sts2.runtimeconfig.json", "GodotSharp.dll", "0Harmony.dll"))}


class Incomplete(ValueError):
    """A candidate source does not have all of this manifest's bytes."""


class Waiting(Exception):
    def __init__(self, reason, **details):
        self.result = {"status": "pending", "reason": reason, **details}


def safe(path):
    if not path.is_absolute() or ".." in path.parts:
        raise ValueError(f"Expected an absolute path without traversal: {path}")
    return checks.safe_path(path)


def load(path, fallback=None):
    return checks.read_json(safe(path)) if path.exists() else fallback


def atomic_bytes(path, data):
    safe(path)
    temporary = path.with_name(".tmp-" + uuid.uuid4().hex)
    try:
        with temporary.open("xb") as out:
            out.write(data)
            out.flush()
            os.fsync(out.fileno())
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def write(path, value):
    atomic_bytes(path, (json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))


def check_roots(steam, library, root):
    for path in (steam, library, root):
        safe(path)
    for protected in (steam, library / "steamapps", library / "sts2-mod-tests",
                      library / "sts2-mod-baselines", library / "sts2-test-evidence"):
        if root.is_relative_to(protected) or protected.is_relative_to(root):
            raise ValueError(f"Mirror root overlaps a protected Steam or test path: {root}")
    if not (steam / "appcache/appinfo.vdf").is_file() or not (library / f"steamapps/appmanifest_{APP}.acf").is_file():
        raise ValueError("Select the Steam client and the library containing this game's appmanifest")


@contextmanager
def manager(root):
    root.mkdir(parents=True, exist_ok=True)
    marker = safe(root / ".sts2-managed-mirrors.json")
    owner = {"schema": 1, "app_id": APP, "depot_id": DEPOT}
    if not marker.exists() and any(p.name != ".sync.lock" for p in root.iterdir()):
        raise ValueError(f"Refusing a nonempty, unmarked mirror root: {root}")
    # OS-backed, automatically released on process termination; no stale lock-file timeout.
    with safe(root / ".sync.lock").open("a+b") as lock:
        lock.seek(0)
        try:
            if os.name == "nt":
                import msvcrt
                msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
            else:
                import fcntl
                fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except OSError:
            raise Waiting("another sync holds the mirror lock") from None
        if marker.exists():
            if load(marker) != owner:
                raise ValueError(f"Unexpected mirror root ownership marker: {marker}")
        else:
            write(marker, owner)
        yield


def layout(steam, library):
    """All source candidates and bookkeeping paths are fixed by the app and depot."""
    common = library / "steamapps/common/Slay the Spire 2"
    cache = steam / f"steamapps/content/app_{APP}/depot_{DEPOT}"
    return [safe(common), safe(cache)]


def manifest_for(steam, library, root, gid):
    name = f"{DEPOT}_{gid}.manifest"
    saved = safe(root / "manifests" / name)
    for path in (steam / "depotcache" / name, library / "steamapps/depotcache" / name, saved):
        if not safe(path).is_file():
            continue
        entries, digest = read_manifest(path, gid)
        if not REQUIRED <= {name for name, meta in entries.items() if meta is not None}:
            raise ValueError("Official Windows depot lacks required game resources")
        if not saved.exists():
            data = path.read_bytes()
            if hashlib.sha256(data).hexdigest() != digest:
                raise ValueError("Steam manifest changed during reading")
            saved.parent.mkdir(exist_ok=True)
            atomic_bytes(saved, data)
        elif checks.digest(saved) != digest:
            raise ValueError(f"Conflicting cached Steam manifest for {gid}")
        return entries, digest
    raise Incomplete(f"Steam manifest {gid} is unavailable")


def verify_copy(source, entries, out=None):
    """Read/copy only listed paths. An installed game may also contain user mods."""
    if not source.is_dir():
        raise Incomplete(f"Source not present: {source}")
    for name, meta in entries.items():
        p = checks.safe_path(source, name)
        if meta is None:
            if not p.is_dir():
                raise Incomplete(f"Missing official directory: {p}")
        elif not p.is_file() or p.stat().st_size != meta[0]:
            raise Incomplete(f"Missing or incomplete official file: {p}")
    # Check the smallest identity file before copying the large game PCK.
    release = source / "release_info.json"
    if hashlib.sha1(release.read_bytes()).hexdigest() != entries["release_info.json"][1]:
        raise Incomplete(f"Different game release at {source}")
    for name, meta in entries.items():
        actual = source / name
        if out is not None:
            target = out / name
            if meta is None:
                target.mkdir(parents=True, exist_ok=True)
                continue
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(actual, target)
            actual = target
        if meta is not None:
            if out is not None and actual.stat().st_nlink != 1:
                raise ValueError(f"Mirror file must be an independent copy: {actual}")
            with actual.open("rb") as stream:
                if hashlib.file_digest(stream, "sha1").hexdigest() != meta[1]:
                    raise Incomplete(f"Wrong official file checksum: {actual}")
    checked = out if out is not None else source
    expected_paths = set(entries)
    for name in entries:
        expected_paths.update(p.as_posix() for p in Path(name).parents if p != Path("."))
    actual_paths = {p.relative_to(checked).as_posix() for p in checks.regular_tree(checked) if p != checked}
    if expected_paths != actual_paths:
        raise ValueError(f"Additional or missing entries in managed mirror: {checked}")
    info = checks.read_json(checked / "release_info.json")
    version = info["version"].removeprefix("v")
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        raise ValueError(f"Invalid release_info version: {version}")
    framework = checks.read_json(checked / DATA / "sts2.runtimeconfig.json")["runtimeOptions"]["tfm"]
    return {"game_version": version, "release": info, "target_framework": framework}


def fingerprints(directory):
    """The ordinary pass checks the exact tree and file identities before reusing its verified hashes."""
    result = {}
    for path in checks.regular_tree(directory):
        if path == directory:
            continue
        key = path.relative_to(directory).as_posix()
        st = path.stat()
        result[key] = None if path.is_dir() else [st.st_size, st.st_mtime_ns, st.st_ctime_ns, st.st_ino]
    return result


def prepare(branch, target, steam, library, root, force):
    gid, build = target["manifest_id"], target["build_id"]
    entries, digest = manifest_for(steam, library, root, gid)
    destination = safe(root / branch / f"{build}-{gid}")
    receipt_path = safe(root / "receipts" / branch / f"{build}-{gid}.json")
    receipt = load(receipt_path, {})
    if destination.exists():
        stored = receipt.get("snapshot", {})
        if (not force and receipt.get("branch") == branch and receipt.get("app_id") == APP and
                receipt.get("depot_id") == DEPOT and stored.get("build_id") == build and
                stored.get("manifest_id") == gid and stored.get("manifest_sha256") == digest and
                stored.get("directory") == str(destination) and receipt.get("file_stats") == fingerprints(destination)):
            return stored
        try:
            info = verify_copy(destination, entries)
            for source in layout(steam, library):
                for name, meta in entries.items():
                    actual = destination / name
                    if meta is not None and actual.stat().st_nlink > 1:
                        origin = checks.safe_path(source, name)
                        if origin.exists() and actual.samefile(origin):
                            raise ValueError(f"Managed mirror shares a file with Steam: {actual}")
        except Incomplete as error:
            raise ValueError(f"Existing immutable mirror failed verification: {error}") from error
    else:
        destination.parent.mkdir(parents=True, exist_ok=True)
        reasons = []
        for source in layout(steam, library):
            with tempfile.TemporaryDirectory(dir=destination.parent, prefix=".prepare-") as temporary:
                stage = Path(temporary) / "game"
                stage.mkdir()
                try:
                    info = verify_copy(source, entries, stage)
                except Incomplete as error:
                    reasons.append(str(error))
                    continue
                stage.rename(destination)
                break
        else:
            raise Incomplete("; ".join(reasons))
    files = [meta for meta in entries.values() if meta is not None]
    record = {**target, **info, "directory": str(destination), "manifest_sha256": digest,
              "files_count": len(files), "size_bytes": sum(size for size, _ in files)}
    receipt_path.parent.mkdir(parents=True, exist_ok=True)
    updated = {"schema": 1, "app_id": APP, "depot_id": DEPOT, "branch": branch,
               "snapshot": record, "file_stats": fingerprints(destination)}
    if receipt != updated:
        write(receipt_path, updated)
    return record


def steam_session(steam):
    if os.name != "nt":
        return None
    # Ask only for the Steam process identity. No account, tokens or depot keys are used.
    script = ("@(Get-Process -Name steam -ErrorAction SilentlyContinue | "
              "ForEach-Object { @{ id=$_.Id; path=$_.Path; start=$_.StartTime.ToUniversalTime().Ticks.ToString() } }) "
              "| ConvertTo-Json -Compress")
    command = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
                             capture_output=True, text=True, check=True, timeout=15,
                             creationflags=subprocess.CREATE_NO_WINDOW)
    processes = json.loads(command.stdout) if command.stdout.strip() else []
    if isinstance(processes, dict):
        processes = [processes]
    for p in processes:
        if p.get("path") and Path(p["path"]) == steam / "steam.exe":
            return f"{p['id']}.{p['start']}"
    return None


def dispatch(steam, gid):
    subprocess.run([str(safe(steam / "steam.exe")), "-ifrunning", "-console",
                    "+download_depot", str(APP), str(DEPOT), gid], check=True,
                   timeout=30, creationflags=subprocess.CREATE_NO_WINDOW)


def log_cursor(path):
    if not path.exists():
        return [0, 0]
    stats = safe(path).stat()
    return [stats.st_ino, stats.st_size]


def download_outcome(steam, job):
    """Use only lines following this request. A rotated console log is supported."""
    log = steam / "logs/console_log.txt"
    inode, offset = job["log_cursor"]
    relevant = False
    state = "unacknowledged"
    for path in (log.with_name("console_log.previous.txt"), log):
        if not safe(path).is_file():
            continue
        stat = path.stat()
        if path != log and stat.st_ino != inode:
            continue
        with path.open("rb") as stream:
            if stat.st_ino == inode and stat.st_size >= offset:
                stream.seek(offset)
            for raw in stream:
                line = raw.decode("utf-8", "replace")
                command = re.search(r"\+?download_depot\s+(\d+)\s+(\d+)\s+(\d+)", line, re.I)
                if command:
                    relevant = command.groups() == (str(APP), str(DEPOT), job["manifest_id"])
                    if relevant:
                        state = "pending"
                if (f"(manifest {job['manifest_id']})" in line and "Depot download complete" in line
                        and f"depot_{DEPOT}" in line):
                    state = "completed"
                elif relevant and re.search(r"Depot download failed|Failed to download depot", line, re.I):
                    state = "failed"
    return state


def handle_download(steam, root, branch, target, job, enabled, reason):
    path = root / "pending.json"
    gid = target["manifest_id"]
    session = steam_session(steam) if enabled or job else None
    now = time.time()
    tries = 0
    if job:
        outcome = download_outcome(steam, job)
        same_session = session is None or session == job["steam_session"]
        if outcome == "pending" and same_session and not job.get("acknowledged"):
            job["acknowledged"] = True
            write(path, job)
        silent = outcome == "unacknowledged"
        if ((outcome == "pending" or (silent and (job.get("acknowledged") or now - job["requested_at"] < 600)))
                and same_session and job.get("delivery_error") is None):
            if now - job["requested_at"] >= 4 * 3600:
                raise ValueError(f"Steam has not completed depot manifest {job['manifest_id']} in four hours. "
                                 "Check Steam downloads and its console log. Sync will recover when the depot is complete "
                                 "or a restarted Steam session can safely retry.")
            raise Waiting("Steam depot download is still pending", manifest_id=job["manifest_id"],
                          attempt=job["attempt"], requested_at=job["requested_at"])
        if job["manifest_id"] == gid:
            tries = job["attempt"]
            delay = min(3600, 60 * 2 ** min(tries, 6))
            if now - job["requested_at"] < delay:
                raise Waiting("waiting to retry Steam depot download", manifest_id=gid, attempt=tries,
                              retry_after=job["requested_at"] + delay, detail=reason)
    if not enabled or session is None:
        raise Waiting("verified source unavailable; Steam download requires --download and a running Steam client",
                      manifest_id=gid, detail=reason)
    job = {**target, "branch": branch, "attempt": tries + 1, "requested_at": now,
           "steam_session": session, "log_cursor": log_cursor(steam / "logs/console_log.txt")}
    # Write before dispatch, so simultaneous or interrupted calls cannot submit another manifest.
    write(path, job)
    try:
        dispatch(steam, gid)
    except subprocess.TimeoutExpired:
        # The running client may have received the command even if the forwarding process timed out.
        raise Waiting("Steam command outcome pending", manifest_id=gid) from None
    except (OSError, subprocess.CalledProcessError) as error:
        write(path, {**job, "delivery_error": str(error)})
        raise
    raise Waiting("requested Steam depot download", manifest_id=gid, attempt=job["attempt"])


def sync(steam, library, root, download=False, inspect=False, verify=False):
    check_roots(steam, library, root)
    appinfo = safe(steam / "appcache/appinfo.vdf")
    index = root / "current.json"
    coordination = library / "sts2-mod-mirrors"
    # The client shares one download folder regardless of the selected mirror output.
    pending = coordination / "pending.json"
    if inspect:
        return {"status": "inspected", "targets": read_branches(appinfo), "current": load(index), "pending": load(pending)}
    with ExitStack() as locks:
        if download and coordination != root:
            check_roots(steam, library, coordination)
            locks.enter_context(manager(coordination))
        locks.enter_context(manager(root))
        try:
            targets = read_branches(appinfo)
            job = load(pending)
            branches = {}
            missing = {}
            # Capture all ready sources before requesting anything that can overwrite their shared depot cache.
            for branch in BRANCHES:
                try:
                    branches[branch] = prepare(branch, targets[branch], steam, library, root, verify)
                except Incomplete as error:
                    missing[branch] = str(error)
            if missing:
                branch = next((b for b in missing if job and targets[b]["manifest_id"] == job["manifest_id"]),
                              next(iter(missing)))
                if not download:
                    raise Waiting("verified source unavailable; --download is required to request it",
                                  manifest_id=targets[branch]["manifest_id"], detail=missing[branch])
                handle_download(steam, coordination, branch, targets[branch], job, download, missing[branch])
            if read_branches(appinfo) != targets:
                raise Waiting("Steam branch metadata changed during validation; rerun sync")
            old = load(index)
            record = {"schema": 1, "app_id": APP, "depot_id": DEPOT, "branches": branches,
                      "previous": rollback_records(old, branches)}
            changed = old != record
            if changed:
                if old is not None:
                    write(root / "previous.json", old)
                write(index, record)
            if job and (coordination == root or download) and (download_outcome(steam, job) in ("completed", "failed") or
                        (steam_session(steam) not in (None, job["steam_session"]))):
                safe(pending).unlink()
            retention = prune_locked(root, library, verify_copy)
            return {"status": "updated" if changed else "unchanged", **record, "retention": retention}
        except Waiting:
            raise
        except Exception as error:
            logs = safe(root / "diagnostics")
            logs.mkdir(exist_ok=True)
            write(logs / f"{time.time_ns()}-{uuid.uuid4().hex[:8]}.json", {"status": "failed", "error": str(error)})
            raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--steam-root", type=Path, required=True)
    parser.add_argument("--library", type=Path, required=True)
    parser.add_argument("--mirror-root", type=Path)
    parser.add_argument("--download", action="store_true", help="Request missing content from the already running Steam client")
    parser.add_argument("--inspect", action="store_true", help="Read desired and current state without changing files")
    parser.add_argument("--verify", action="store_true", help="Recheck every file's SHA-1 even when its recorded identity matches")
    args = parser.parse_args()
    try:
        result = sync(args.steam_root, args.library, args.mirror_root or args.library / "sts2-mod-mirrors",
                      args.download, args.inspect, args.verify)
        print(json.dumps(result, ensure_ascii=False, indent=2))
    except Waiting as wait:
        print(json.dumps(wait.result, ensure_ascii=False))
        sys.exit(2)
    except (ValueError, OSError, KeyError, subprocess.SubprocessError) as error:
        print(json.dumps({"status": "failed", "error": str(error)}, ensure_ascii=False), file=sys.stderr)
        sys.exit(1)
