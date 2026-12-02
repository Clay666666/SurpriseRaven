"""Seal a verified local build and its evidence for an existing Steam Workshop item."""
import argparse
import hashlib
import json
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

import ritsulib_check as checks

ROOT = Path(__file__).resolve().parents[1]
MOD = "SurpriseRaven"
ITEM = "3842780794"
DEPENDENCY = 3747602295
RUNTIME = "0.6.16"
GAMES = {"0.111.1": "0.111.0", "0.114.0": "0.114.0"}
PREVIEWS = {"01-landing.gif", "02-offering.jpg", "03-candles.jpg"}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def write_json(path, value):
    path.write_text(json.dumps(value, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")


def hashes(directory):
    return {p.relative_to(directory).as_posix(): checks.digest(p)
            for p in sorted(checks.regular_tree(directory)) if p.is_file()}


def packaging_commit(source_commit, revalidating):
    def git(*args):
        return subprocess.check_output(["git", "-C", str(ROOT), *args], text=True).strip()

    head = git("rev-parse", "HEAD")
    require(not git("status", "--porcelain"), "Packaging requires a clean checkout")
    if head != source_commit:
        require(revalidating, "Build source differs from the packaging checkout")
        git("merge-base", "--is-ancestor", source_commit, head)
        changes = git("diff", "--name-only", "--no-renames", "-z", source_commit, head)
        allowed = {"README.md", "README_en.md", "tools/package_workshop.py", "tests/test_package_workshop.py"}
        for path in changes.rstrip("\0").split("\0") if changes else []:
            require(path in allowed or (path.startswith("docs/") and path.endswith(".md")),
                    f"Revalidation checkout includes a change outside packaging or documentation: {path}")
    return head


def verify_previous(previous, build, version):
    actual = hashes(previous)
    manifest_digest = actual.pop("SHA256SUMS.txt")
    declared = {}
    for line in (previous / "SHA256SUMS.txt").read_text(encoding="utf-8").splitlines():
        match = re.fullmatch(r"([0-9a-f]{64})  (.+)", line)
        require(match and match[2] not in declared, "Invalid or duplicate entry in previous SHA256SUMS.txt")
        declared[match[2]] = match[1]
    require(declared == actual, "Previous archive file set or checksum differs from SHA256SUMS.txt")
    expected = build["payloads"][0]["Files"]
    status = checks.read_json(previous / "verification/status.json")
    require(checks.read_json(previous / "verification/build-result.json") == build and
            status["source_commit"] == build["source_commit"] and status["version"] == version and
            status["status"] == "blocked-candidate" and status["targets"].get("0.111.1") == "passed" and
            status["targets"].get("0.114.0") != "passed" and
            status["payload_sha256"] == expected == hashes(previous / "workshop/content"),
            "Previous stable candidate does not match this build and payload")
    with zipfile.ZipFile(previous / f"{MOD}-{version}.zip") as player:
        members = [p for p in player.namelist() if p.startswith("mods/")]
        require(sorted(members) == sorted(f"mods/{MOD}/{name}" for name in expected),
                "Previous player ZIP has a different set of mod files")
        for name, digest in expected.items():
            require(hashlib.sha256(player.read(f"mods/{MOD}/{name}")).hexdigest() == digest,
                    f"Previous player ZIP differs from the build: {name}")
    return manifest_digest


def pck_entries(path):
    """Read the unencrypted standalone PCK v3 written by the pinned Godot packer."""
    data = path.read_bytes()
    require(data[:4] == b"GDPC" and struct.unpack_from("<I", data, 4)[0] == 3,
            "Expected a Godot PCK v3")
    flags, base, index = struct.unpack_from("<IQQ", data, 20)
    require(flags == 2 and 40 <= base < index <= len(data) - 4, "Invalid PCK offsets or flags")
    count, = struct.unpack_from("<I", data, index)
    require(0 < count <= (len(data) - index - 4) // 40, f"Invalid PCK directory count {count}")
    cursor = index + 4
    result = {}
    for _ in range(count):
        length, = struct.unpack_from("<I", data, cursor)
        cursor += 4
        name = data[cursor:cursor + length].rstrip(b"\0").decode("utf-8")
        cursor += length
        offset, size, md5, entry_flags = struct.unpack_from("<QQ16sI", data, cursor)
        cursor += 36
        require(name not in result and not entry_flags and 0 < size <= index - base - offset,
                f"Invalid PCK entry {name}")
        blob = data[base + offset:base + offset + size]
        require(hashlib.md5(blob).digest() == md5, f"Invalid PCK checksum for {name}")
        result[name] = blob
    require(cursor == len(data), "Unexpected trailing PCK directory data")
    return result


def check_media(content, template, pck_report, manifest):
    files = pck_entries(content / f"{MOD}.pck")
    previous = pck_entries(template / "content" / f"{MOD}.pck")
    spec = checks.read_json(ROOT / "assets/raven/raven-assets.json")
    prefix = f"{MOD}/raven/"
    metadata = json.loads(files[prefix + "manifest.json"])
    media = {entry["target"]: entry for entry in spec["assets"]}
    declared = {entry["path"]: entry for entry in metadata["assets"]}
    require(len(media) == len(metadata["assets"]) == len(spec["assets"]) and media.keys() == declared.keys(),
            "Media manifest differs from the tracked asset specification")
    expected_files = {"mod_manifest.json", prefix + "frontend.json", prefix + "manifest.json"}
    require(files.keys() == expected_files | {prefix + name for name in media}, "Unexpected PCK file set")
    sizes = {"res://" + key: len(data) for key, data in files.items()}
    report_entries = checks.read_json(pck_report)["entries"]
    require(len(report_entries) == len(sizes) and
            {e["path"]: e["size"] for e in report_entries} == sizes, "PCK report differs from pack")
    inner = json.loads(files["mod_manifest.json"])
    require(all(inner[key] == manifest[key] for key in ("pck_name", "version", "author", "name", "description")),
            "Packed manifest differs from the player manifest")
    require(json.loads(files[prefix + "frontend.json"]) == checks.read_json(ROOT / "assets/raven/raven-frontend.json"),
            "Frontend config differs from the source checkout")
    for name, entry in media.items():
        blob = files[prefix + name]
        reference = ((ROOT / "assets/raven" / entry["source"]).read_bytes()
                     if entry.get("origin") == "project" else previous[prefix + name])
        require(blob == reference and hashlib.sha256(blob).hexdigest() == declared[name]["sha256"]
                and len(blob) == declared[name]["size"], f"Media differs from its source or manifest: {name}")


def read_build(report):
    build = checks.read_json(report)
    commit = build["source_commit"]
    require(re.fullmatch("[0-9a-f]{40}", commit) and build["source_clean"] is True and
            build["deployed"] is False and build["configuration"] == "Release" and
            build["baseline_game_version"] == "0.111.0" and build["target_framework"] == "net9.0",
            "Expected a clean Release BuildOnly result for the 111 baseline")
    require(len(build["payloads"]) == 1, "Expected only the main mod in the build")
    payload = build["payloads"][0]
    content = Path(payload["Directory"])
    require(payload["Id"] == MOD and payload["CompileApiTarget"] == "0.111.0" and
            content.resolve() == (report.parent / "mods" / MOD).resolve(),
            "Expected the build report from the corresponding staging directory")
    checks.check_payload(content)
    require(hashes(content) == payload["Files"], "Payload checksum differs from the build report")
    manifest = checks.read_json(content / f"{MOD}.json")
    require(checks.digest(content / f"{MOD}.json") == checks.digest(ROOT / "src" / f"{MOD}.json"),
            "Source manifest differs from the built manifest")
    require(re.fullmatch(r"\d+\.\d+\.\d+", manifest["version"]), "Invalid release version")
    # ECMA-335 serialized AssemblyMetadataAttribute(string key, string value).
    stamp = b"\x01\x00\x11RavenSourceCommit\x28" + commit.encode("ascii") + b"\x00\x00"
    require(stamp in (content / f"{MOD}.dll").read_bytes(), "DLL source-commit metadata does not match")
    return build, content, manifest


def check_evidence(folder, payload, version, build):
    expected = hashes(payload)
    dll_hash = expected[f"{MOD}.dll"]
    states = {}
    for game, variant in GAMES.items():
        api_file = folder / f"api-{game}.json"
        runtime_file = folder / f"runtime-{game}.json"
        audit_file = folder / f"audit-{game}.json"
        if game == "0.114.0" and not api_file.exists() and (folder / "beta-missing.json").is_file():
            require(bool(checks.read_json(folder / "beta-missing.json")), "Expected beta availability evidence")
            states[game] = "missing game reference"
            continue
        api = checks.read_json(api_file)
        runtime = checks.read_json(runtime_file)
        audit = checks.read_json(audit_file)
        refs = {r["name"]: r for r in api["references"]}
        scopes = {"sts2", "GodotSharp", "0Harmony", "STS2-RitsuLib*"}
        required_refs = {"sts2", "GodotSharp", "0Harmony"} | checks.SHARED | checks.VARIANT_MODULES
        require(scopes <= set(api.get("scopes", [])) and required_refs <= refs.keys(),
                f"Missing required API scopes or reference assemblies for {game}")
        if game == build["game_version"]:
            for name in ("sts2", "GodotSharp", "0Harmony"):
                require(refs[name]["sha256"].lower() == build["reference_sha256"][name + ".dll"].lower(),
                        f"Build and API reference hashes differ for {game}: {name}")
        require(api["mod"]["sha256"] == dll_hash and api["mod"]["name"] == MOD and
                api["mod"]["version"] == version + ".0", f"Wrong mod in {api_file.name}")
        require(runtime["game_version"] == game and runtime["compat_target"] == variant and
                runtime["version"] == RUNTIME and runtime["status"] == "passed" and
                runtime["main_dll_sha256"] == dll_hash and
                runtime["main_manifest_sha256"] == expected[f"{MOD}.json"] and
                runtime["main_pck_sha256"] == expected[f"{MOD}.pck"], f"Wrong runtime/payload in {runtime_file.name}")
        require(audit["mod_sha256"].lower() == dll_hash and audit["game_version"] == game and
                audit["game_dll_sha256"].lower() == refs["sts2"]["sha256"].lower() == runtime["game_dll_sha256"].lower(),
                f"Game or mod hashes differ across reports for {game}")
        require(audit["ritsu_runtime_sha256"].lower() == refs["STS2-RitsuLib.Runtime"]["sha256"].lower() and
                audit["godot_sha256"].lower() == refs["GodotSharp"]["sha256"].lower(),
                f"Audit and API reference hashes differ for {game}")
        modules = {r["path"].replace("\\", "/"): r["sha256"] for r in runtime["checked_assemblies"]}
        for branch, names in ((f"compat/{variant}", checks.VARIANT_MODULES), ("shared", checks.SHARED)):
            for name in names:
                require(refs[name]["version"] == RUNTIME + ".0" and
                        refs[name]["sha256"].lower() == modules[f"{branch}/{name}.dll"].lower(),
                        f"Wrong RitsuLib reference for {game}: {name}")
        require(api["checked_members"] > 0 and api["checked_types"] > 0, f"Empty ApiCompat report for {game}")
        required_sections = {"harmony", "coordinate_il", "reflection", "ritsulib", "initialization"}
        rows = audit["details"]
        complete = (required_sections <= {row["section"] for row in rows} and
                    all(row.get("passed") is True and row.get("target") and row.get("evidence") for row in rows))
        states[game] = ("passed" if api["status"] == audit["status"] == "passed" and not api["failures"]
                        and complete else "offline review incomplete")
    return states


def workshop_files(template, workspace, content, version, states):
    require((template / "mod_id.txt").read_text(encoding="utf-8-sig").strip() == ITEM,
            "Wrong existing Workshop item")
    previous = checks.read_json(template / "content" / f"{MOD}.json")
    prior = previous["version"]
    require(previous["id"] == MOD and re.fullmatch(r"\d+\.\d+\.\d+", prior)
            and tuple(map(int, prior.split("."))) < tuple(map(int, version.split("."))),
            "Expected a Workshop template from an earlier release of this mod")
    config = checks.read_json(template / "workshop.json")
    require(config["dependencies"] == [DEPENDENCY] and config["title"] == previous["name"],
            "Workshop title or dependency differs from the existing item")
    labels = {"passed": ("离线检查通过", "offline checks passed"),
              "missing game reference": ("缺游戏引用，待核验", "game reference unavailable, verification pending"),
              "offline review incomplete": ("离线检查待完成", "offline review incomplete")}
    zh = "。".join(f"{key} {labels[value][0]}" for key, value in states.items()) + "。待手动游戏验收。"
    en = ". ".join(f"{key} {labels[value][1]}" for key, value in states.items()) + ". In-game acceptance is pending."
    dual = all(value == "passed" for value in states.values())
    zh_targets = "稳定版 0.111.1 / 公测版 0.114.0" if dual else "稳定版 0.111.1"
    en_targets = "stable 0.111.1 / public-beta 0.114.0" if dual else "stable 0.111.1"
    multiplayer = tuple(map(int, version.split("."))) >= (0, 4, 9)
    modes = ("单人和多人", "Single-player and multiplayer") if multiplayer else ("单人", "Single-player")
    for windows, header, status in (
        ("Windows Steam", f"Windows Steam {zh_targets} · {modes[0]} · 简体中文界面 · 需要 RitsuLib {RUNTIME}", zh),
        ("Windows (Steam)", f"Windows (Steam) {en_targets} · {modes[1]} · In-game text in Simplified Chinese · Requires RitsuLib {RUNTIME}", en),
    ):
        # Replace just the old release header and its generated verification line.
        pattern = rf"(?m)^(?:\[b\])?Mod {re.escape(prior)} · {re.escape(windows)}[^\n]*(?:\n0\.111\.1 [^\n]*)?"
        config["description"], count = re.subn(pattern, f"[b]Mod {version} · {header}[/b]\n{status}", config["description"])
        require(count == 1, f"Expected one {windows} header for Mod {prior}")
    if multiplayer:
        config["description"] = config["description"].replace("单人冒险中，", "冒险中，").replace("In single-player runs,", "During a run,")
    change = ("新增多人共享路灯、投入者优先领取与宝箱猜拳。", "Shared multiplayer lamp, contributor priority and chest tiebreaks.")
    config["changeNote"] = (f"{version} · {change[0] if multiplayer else ''}{zh}\n"
                            f"{version} · {change[1] + ' ' if multiplayer else ''}{en}")
    workspace.mkdir(parents=True)
    write_json(workspace / "workshop.json", config)
    require(set(hashes(template / "previews")) == PREVIEWS, "Existing three Workshop previews required")
    for name in ["mod_id.txt", "image.png", *["previews/" + name for name in sorted(PREVIEWS)]]:
        source = template / name
        if name != "mod_id.txt":
            require(0 < source.stat().st_size < 1_000_000, f"Invalid Workshop image size: {name}")
        target = workspace / name
        target.parent.mkdir(exist_ok=True)
        shutil.copyfile(source, target)
        require(checks.digest(source) == checks.digest(target), f"Workshop template checksum differs: {name}")
    shutil.copytree(content, workspace / "content")
    require(hashes(content) == hashes(workspace / "content"), "Workshop copy failed checksum validation")
    return f"{zh_targets}。{zh}", f"{en_targets}. {en}"


def player_zip(root, content, version, zh, en):
    name = f"{MOD}-{version}.zip"
    notes = f"# 惊喜渡鸦 / SurpriseRaven {version}\n\nWindows Steam · RitsuLib {RUNTIME}\n\n{zh}\n\n{en}\n"
    if version == "0.4.9":
        notes += ("\n联机时，每位玩家须启用同一份 0.4.9。角色围坐灯旁，获得的宠物在主人脚边播放待机动作。"
                  "有人拾取合格遗物后，全队共用一次路灯机会。"
                  "每轮先拖动的人献祭，投入者可以领取产物或放弃优先。其他队友都表态后，多人想要时按宝箱规则猜拳。"
                  "原件只归投入者，额外三选一只发一件。投入者断线 30 秒后，队友可以报名。\n"
                  "\nUse this same 0.4.9 build on every peer. Characters pose around the lamp, and acquired pets idle at their owner's feet. "
                  "Each qualifying pickup gives the party one shared visit. "
                  "The first player to start a drag offers a relic. They can claim the reward or pass it to their teammates. "
                  "After everyone responds, contested rewards use the chest tiebreak. Originals stay with their owner, "
                  "and a bonus draft awards one item. A disconnected contributor has 30 seconds to reconnect.\n")
    (root / "RELEASE_NOTES.md").write_text(notes, encoding="utf-8")
    install_zh = "订阅并启用完整工坊版 RitsuLib，退出游戏，把 ZIP 中的 mods 文件夹复制到游戏目录。通过工坊订阅惊喜渡鸦时只保留一份。"
    install_en = ("Subscribe to the full RitsuLib Workshop runtime and enable it. Close the game, then copy the mods folder "
                  "from this ZIP into the game directory. Keep a single copy of SurpriseRaven when using the Workshop.")
    dependency_url = f"https://steamcommunity.com/sharedfiles/filedetails/?id={DEPENDENCY}"
    entries = {"README.md": (notes + "\n" + install_zh + "\n\n" + dependency_url + "\n").encode(),
               "README_en.md": (notes + "\n" + install_en + "\n\n" + dependency_url + "\n").encode(),
               "RELEASE_NOTES.md": (root / "RELEASE_NOTES.md").read_bytes(),
               **{doc: (ROOT / doc).read_bytes() for doc in ["LICENSE", "THIRD_PARTY_NOTICES.md"]},
               **{f"mods/{MOD}/{f.name}": f.read_bytes() for f in content.iterdir()}}
    with zipfile.ZipFile(root / name, "x") as archive:
        for entry, data in sorted(entries.items()):
            info = zipfile.ZipInfo(entry)
            archive.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED)
    with zipfile.ZipFile(root / name) as archive:
        require(sorted(archive.namelist()) == sorted(entries) and
                all(archive.read(path) == data for path, data in entries.items()), "Player ZIP verification failed")


def archive(build_report, template, dist, evidence, subscription, previous=None):
    build, content, manifest = read_build(build_report)
    version = manifest["version"]
    destination = dist / version / build["source_commit"]
    packager = packaging_commit(build["source_commit"], previous is not None)
    previous_digest = None
    if previous is not None:
        require(previous == destination, "Previous archive must be the original version and source-commit directory")
        previous_digest = verify_previous(previous, build, version)
        destination = previous.with_name(previous.name + "-dual-" + "-".join(GAMES))
    inputs = (template, subscription, evidence, build_report.parent)
    for folder in inputs:
        require(not dist.is_relative_to(folder) and not folder.is_relative_to(destination),
                "Output must be separate from build, evidence and Workshop inputs")
    before = {"workshop": hashes(template), "subscription": hashes(subscription)}
    require(hashes(template / "content") == before["subscription"],
            "Installed Workshop content differs from the stored workspace")
    pck_report = build_report.parent / f"{MOD}-pck-report.json"
    check_media(content, template, pck_report, manifest)
    states = check_evidence(evidence, content, version, build)
    status = "offline-ready" if all(s == "passed" for s in states.values()) else "blocked-candidate"
    if previous is not None:
        require(status == "offline-ready" and not (evidence / "beta-missing.json").exists(),
                "Dual revalidation requires passing evidence for both targets")
    destination.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".package-", dir=destination.parent) as temporary:
        staging = Path(temporary) / "candidate"
        zh, en = workshop_files(template, staging / "workshop", content, version, states)
        player_zip(staging, content, version, zh, en)
        reports = staging / "verification"
        evidence_hashes = hashes(evidence)
        require(evidence_hashes and all(Path(k).suffix.lower() in {".md", ".json", ".txt", ".log"} for k in evidence_hashes),
                "Evidence directory must contain only offline reports")
        shutil.copytree(evidence, reports / "offline")
        require(hashes(reports / "offline") == evidence_hashes, "Evidence changed during packaging")
        shutil.copyfile(build_report, reports / "build-result.json")
        shutil.copyfile(pck_report, reports / "pck-report.json")
        require(checks.read_json(reports / "build-result.json") == build and
                hashes(staging / "workshop" / "content") == build["payloads"][0]["Files"] == hashes(content),
                "Staged build changed while archiving")
        after = {"workshop": hashes(template), "subscription": hashes(subscription)}
        require(before == after, "Existing Workshop files changed during packaging")
        write_json(reports / "protected-inputs.json", {"before": before, "after": after})
        approval = {"status": status, "source_commit": build["source_commit"], "packaging_commit": packager,
                    "version": version, "targets": states, "runtime": "untested", "gui": "untested",
                    "payload_sha256": hashes(content)}
        if previous is not None:
            require(verify_previous(previous, build, version) == previous_digest, "Previous archive changed while packaging")
            approval["previous_archive"] = {"directory": previous.name, "sha256sums_sha256": previous_digest}
        write_json(reports / "status.json", approval)
        sums = hashes(staging)
        (staging / "SHA256SUMS.txt").write_text("".join(f"{v}  {k}\n" for k, v in sums.items()),
                                            encoding="utf-8", newline="\n")
        require(packaging_commit(build["source_commit"], previous is not None) == packager,
                "Packaging checkout changed while archiving")
        if destination.exists():
            require(hashes(destination) == hashes(staging), f"Refusing to overwrite a different archive: {destination}")
        else:
            staging.rename(destination)
    return destination, status


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ("build", "template", "dist", "evidence", "subscription"):
        parser.add_argument("--" + flag, type=Path, required=True)
    parser.add_argument("--previous-archive", type=Path,
                        help="Revalidate the unchanged payload of the existing stable-only archive for both targets.")
    args = parser.parse_args()
    try:
        previous = checks.safe_path(args.previous_archive).resolve() if args.previous_archive else None
        result, state = archive(*(checks.safe_path(p).resolve() for p in
                                  (args.build, args.template, args.dist, args.evidence, args.subscription)), previous=previous)
        print(f"{state}  {result}")
    except (ValueError, OSError, KeyError, struct.error, subprocess.CalledProcessError) as error:
        sys.exit(f"Packaging failed: {error}")
