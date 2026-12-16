"""Check the native resources used by the lamp without loading the game or Godot."""
import argparse
import hashlib
import json
import re
import struct
from pathlib import Path


def read_index(stream):
    if stream.read(4) != b"GDPC" or struct.unpack("<I", stream.read(4))[0] != 3:
        raise ValueError("Expected Godot PCK v3")
    stream.seek(24)
    base, directory = struct.unpack("<QQ", stream.read(16))
    stream.seek(directory)
    entries = {}
    for _ in range(struct.unpack("<I", stream.read(4))[0]):
        length, = struct.unpack("<I", stream.read(4))
        path = stream.read(length).rstrip(b"\0").decode()
        offset, size, digest, flags = struct.unpack("<QQ16sI", stream.read(36))
        entries[path] = (base + offset, size, digest, flags)
    return entries


SUPPORTED_GAMES = ("0.111.1", "0.114.0", "0.115.0")


def audit(pck, version):
    if version not in SUPPORTED_GAMES:
        raise ValueError(f"Unsupported game version: {version}")
    characters = ["ironclad", "silent", "regent", "necrobinder", "defect"]
    pets = ["byrdpip", "paels_legion", "osty"]
    if version in ("0.114.0", "0.115.0"):
        characters.append("fool")
        pets.extend(["byrdine_monster", "wuppy"])
    scenes = {f"scenes/rest_site/characters/{name}_rest_site.tscn": True for name in characters}
    scenes.update({f"scenes/creature_visuals/{name}.tscn": False for name in pets})
    verified = {}
    with pck.open("rb") as stream:
        entries = read_index(stream)

        def load(path):
            offset, size, digest, flags = entries[path]
            stream.seek(offset)
            data = stream.read(size)
            if flags or not data or hashlib.md5(data).digest() != digest:
                raise ValueError(f"Invalid resource entry: {path}")
            return data

        def references(text, kind):
            return re.findall(r'\[ext_resource type="' + kind + r'"[^\n]+?path="res://([^"]+)"', text)

        for scene, camp in scenes.items():
            text = load(scene).decode()
            spine_count = len(re.findall(r'\[node name="[^"]+" type="SpineSprite" parent="\."', text))
            data_files = references(text, "SpineSkeletonDataResource")
            if not data_files or spine_count != len(data_files):
                raise ValueError(f"Unexpected SpineSprite structure: {scene}")
            if camp and not re.search(r'\[node name="Hitbox" type="Control" parent="ControlRoot"', text):
                raise ValueError(f"Missing camp pose frame: {scene}")
            if not camp and not re.search(r'\[node name="Bounds" type="Control" parent="\."\]\s+unique_name_in_owner = true', text):
                raise ValueError(f"Missing companion visual bounds: {scene}")
            if "necrobinder_rest_site" in scene:
                if not all(f'name="{key}"' in text for key in ("Necro", "Osty", "OstyRightAnchor")):
                    raise ValueError("Missing native Necrobinder or Osty anchor")
            tracks = ["overgrowth_loop", "hive_loop", "glory_loop"] if camp else ["idle_loop"]
            for data_file in data_files:
                source = load(data_file).decode()
                for kind in ("SpineAtlasResource", "SpineSkeletonFileResource"):
                    [asset] = references(source, kind)
                    remap = load(asset + ".import").decode()
                    [payload] = re.findall(r'^path="res://([^"]+)"', remap, re.MULTILINE)
                    blob = load(payload)
                    if kind == "SpineSkeletonFileResource" and not all(
                            bytes([len(track) + 1]) + track.encode() in blob for track in tracks):
                        raise ValueError(f"Missing requested Spine track in {payload}")
            verified[scene] = {"skeletons": data_files, "tracks": tracks}
    return {"game_version": version, "status": "passed", "scenes": verified}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pck", type=Path)
    parser.add_argument("version", choices=SUPPORTED_GAMES)
    args = parser.parse_args()
    print(json.dumps(audit(args.pck, args.version), indent=2))
