"""Rebuild the three game-ready media archives. No Blender or Unity required."""
import argparse
import hashlib
from pathlib import Path
from zipfile import ZipFile, ZipInfo

CONTENT = Path(__file__).resolve().parents[1] / "project/SamSWAT.FireSupport/CopyToOutput/assets/content"


def pack(target, files, expected):
    items = sorted(files, key=lambda path: path.name)
    if len({p.name for p in items}) != expected or len(items) != expected:
        raise ValueError(f"{target} needs {expected} unique assets")
    output = CONTENT / target
    payloads = {path.name: path.read_bytes() for path in items}
    output.parent.mkdir(parents=True, exist_ok=True)
    with ZipFile(output, "w") as archive:
        for name, data in payloads.items():
            info = ZipInfo(name)  # Fixed timestamp, no compression or directory paths.
            info.create_system = 0
            archive.writestr(info, data)
    print(target, hashlib.sha256(output.read_bytes()).hexdigest().upper())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("inputs", type=Path, help="Folder containing UplinkUI, Harness and Recon")
    root = parser.parse_args().inputs
    ui = root / "UplinkUI"
    details = CONTENT / "ui/pilot-services"
    pack("ui/tsc_ui.tscdata", [*ui.glob("*.png"), ui / "type.bin",
                              details / "uh60-detail.png", details / "fulton-detail.png"], 33)
    pack("audio/tsc_harness.tscdata", (root / "Harness").glob("*.wav"), 20)
    pack("vehicles/tsc_recon.tscdata", [root / "Recon/recon.bin"], 1)
    (CONTENT / "ui/TypeNotices.txt").write_bytes((ui / "TypeNotices.txt").read_bytes())


if __name__ == "__main__":
    main()
