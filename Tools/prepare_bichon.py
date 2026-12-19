"""Prepare Bichon on a new Jev v111 data copy. Never edit a running installation."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import struct
import tempfile

FIXES = Path(__file__).resolve().parents[1] / "Bichon"
DATABASE = "37358b0d95eafe458b060c1db2ebc0524757fe524fb93125ccb98d9b4a8ef78b"
CORRECTED = "cbbd70f48cc4d155c260238a8c965bb6677e007aea4fec3952f8e796a692df2b"
TOWN_MAP = "ed4783215ffa989658f79892c2dd6720753fb111e1102cb14da8e6182d88d7f6"
COURT_MAP = "a2f6533351d63a1547b051cce4acdabf828d58b6bbca9bfe555913e02ce9472b"
TRANSPORTER = {
    "source": "4e866f96b0f876b8808430ae31f86760f26aa353f8e60ee4aab138ca200fff23",
    "updated": "e8423dee6f606bbe1d352e8115f2a542f5c7e4e0881ea301874d2755614ffc74",
}


def verified(path, expected):
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != expected:
        raise ValueError(f"Unexpected file {path}. Use the pinned Jev archive with original line endings.")
    return data


def fix_james(source):
    # The full database hash pins NPCInfo 54. The new town tile is walkable.
    data = bytearray(verified(source / "Server.MirDB", DATABASE))
    anchor = b"SubjagationManager_James" + struct.pack("<ii", 343, 182)
    if data.count(anchor) != 1:
        raise ValueError("Expected one original James record")
    struct.pack_into("<ii", data, data.index(anchor) + len(anchor) - 8, 339, 186)
    if hashlib.sha256(data).hexdigest() != CORRECTED:
        raise ValueError("Unexpected change to the James record")
    return data


def scripts():
    records = json.loads((FIXES / "scripts.json").read_text(encoding="utf-8"))
    if len(records) != 46 or sum("updated" in v for v in records.values()) != 8:
        raise ValueError("Incomplete Bichon script manifest")
    for name, hashes in records.items():
        yield Path(name), hashes, FIXES / "NPCs" / name
    for index in range(10):
        court = f"GA{index}"
        name = Path("GuildTerritory") / court / f"GTTeleporter-{court}.txt"
        yield name, TRANSPORTER, FIXES / "NPCs/GTTeleporter.txt"


def check(root, installed):
    verified(root / "Server.MirDB", CORRECTED if installed else DATABASE)
    verified(root / "Maps/0.map", TOWN_MAP)
    for index in range(10):
        verified(root / "Maps" / f"GA{index}.map", COURT_MAP)
    for name, hashes, _ in scripts():
        expected = hashes.get("updated", hashes["source"]) if installed else hashes["source"]
        verified(root / "Envir/NPCs" / name, expected)


def prepare(source, output):
    if output.exists() or output.is_symlink():
        raise ValueError("Choose a new output directory. Existing installations are never updated.")
    output = output.resolve()
    if source.resolve() in output.parents or FIXES.parent in output.parents:
        raise ValueError("Choose a destination outside the Jev and Crystal source trees.")
    if not output.parent.is_dir():
        raise ValueError("Create the parent directory first.")
    check(source, installed=False)
    # Prepare on the same volume so a failed check never publishes half an installation.
    with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
        stage = Path(tmp) / "data"
        stage.mkdir()
        (stage / "Server.MirDB").write_bytes(fix_james(source))
        for name in ("Configs", "Envir", "Maps"):
            shutil.copytree(source / name, stage / name)
        for name, hashes, replacement in scripts():
            if "updated" in hashes:
                (stage / "Envir/NPCs" / name).write_bytes(verified(replacement, hashes["updated"]))
        check(stage, installed=True)
        stage.rename(output)
    print(f"Verified 46 Bichon scripts, eight replacements, ten court menus and James at (339, 186) in {output}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("jev", type=Path, help="Untouched Jev v111 folder from Crystal.Database a19f6dca")
    parser.add_argument("output", type=Path, help="New directory outside the source trees")
    args = parser.parse_args()
    try:
        prepare(args.jev, args.output)
    except (OSError, ValueError) as exc:
        parser.exit(1, f"{exc}\n")
