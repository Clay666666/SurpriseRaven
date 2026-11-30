"""Retain the current and previous verified source snapshot of each Steam branch."""
import csv
import os
from pathlib import Path
import re
import subprocess

import ritsulib_check as checks
from steam_depot import APP_ID, BRANCHES, DEPOT_ID, read_manifest


def rollback_records(old, branches):
    """Track the prior publication, including when Steam rolls a branch back."""
    old = old or {}
    previous = {}
    for branch in BRANCHES:
        current = old.get("branches", {}).get(branch)
        if current and current["directory"] != branches[branch]["directory"]:
            previous[branch] = current
        elif current and branch in old.get("previous", {}):
            previous[branch] = old["previous"][branch]
    return previous


def game_process_present():
    if os.name != "nt":
        return False
    result = subprocess.run(
        ["tasklist.exe", "/FI", "IMAGENAME eq SlayTheSpire2.exe", "/FO", "CSV", "/NH"],
        capture_output=True, text=True, errors="replace", check=True, timeout=15,
        creationflags=subprocess.CREATE_NO_WINDOW,
    )
    return any(row and row[0].casefold() == "slaythespire2.exe" for row in csv.reader(result.stdout.splitlines()))


def verified_files(root, branch, directory, verify_copy):
    match = re.fullmatch(r"([1-9][0-9]*)-([1-9][0-9]*)", directory.name)
    if not match or directory != root / branch / directory.name:
        raise ValueError("Unexpected snapshot directory")
    checks.safe_path(directory)
    build, gid = match.groups()
    receipt_path = checks.safe_path(root, f"receipts/{branch}/{directory.name}.json")
    receipt = checks.read_json(receipt_path)
    snapshot = receipt["snapshot"]
    owner = (receipt["schema"], receipt["app_id"], receipt["depot_id"], receipt["branch"])
    identity = (snapshot["build_id"], snapshot["manifest_id"], Path(snapshot["directory"]))
    if owner != (1, APP_ID, DEPOT_ID, branch) or identity != (int(build), gid, directory):
        raise ValueError("Snapshot receipt does not match this directory")
    manifest = checks.safe_path(root, f"manifests/{DEPOT_ID}_{gid}.manifest")
    entries, digest = read_manifest(manifest, gid)
    if digest != snapshot["manifest_sha256"]:
        raise ValueError("Saved Steam manifest differs from the receipt")
    verify_copy(directory, entries)
    tree = [item for item in checks.regular_tree(directory) if item != directory]
    if any(item.is_file() and item.stat().st_nlink != 1 for item in tree):
        raise ValueError("Snapshot has hard links to a test instance or another directory")
    return tree, receipt_path


def prune_locked(root, library, verify_copy):
    """Reclaim only older, untouched source snapshots under the publisher's lock."""
    owner = {"schema": 1, "app_id": APP_ID, "depot_id": DEPOT_ID}
    if not root.is_absolute():
        raise ValueError("The managed mirror root must be absolute")
    for protected in (library / "steamapps", library / "sts2-mod-baselines",
                      library / "sts2-mod-tests", library / "sts2-test-evidence"):
        if root.is_relative_to(protected) or protected.is_relative_to(root):
            raise ValueError("Refusing to prune a protected Steam or test tree")
    if checks.read_json(checks.safe_path(root, ".sts2-managed-mirrors.json")) != owner:
        raise ValueError("Missing or inconsistent managed mirror marker")
    index_path = checks.safe_path(root, "current.json")
    index = checks.read_json(index_path)
    if any(index.get(key) != value for key, value in owner.items()) or set(index["branches"]) != set(BRANCHES):
        raise ValueError("Invalid current mirror index")
    protected_paths = set()
    for group in (index["branches"], index.get("previous", {})):
        for branch, record in group.items():
            path = Path(record["directory"])
            expected = root / branch / f"{record['build_id']}-{record['manifest_id']}"
            if branch not in BRANCHES or path != expected or not path.is_dir():
                raise ValueError("Invalid current or rollback mirror directory")
            protected_paths.add(checks.safe_path(path))
    result = {"removed": [], "retained": []}
    for branch in BRANCHES:
        for path in sorted(checks.safe_path(root, branch).iterdir()):
            if path in protected_paths or not re.fullmatch(r"[1-9][0-9]*-[1-9][0-9]*", path.name):
                continue
            try:
                if game_process_present():
                    raise ValueError("A game process is running")
                tree, receipt = verified_files(root, branch, path, verify_copy)
                if checks.read_json(index_path) != index:
                    raise ValueError("Current mirror index changed")
                for item in sorted(tree, key=lambda entry: len(entry.parts), reverse=True):
                    checks.safe_path(item)
                    if item.is_dir():
                        item.rmdir()
                    else:
                        item.unlink()
                path.rmdir()
                receipt.unlink()
                result["removed"].append(str(path))
            except (OSError, ValueError, KeyError, TypeError, subprocess.SubprocessError) as error:
                result["retained"].append({"directory": str(path), "reason": str(error)})
    return result
