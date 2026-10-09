"""Reject unreviewed or changed visual files in a final Trama Roads export."""
import argparse
import hashlib
import json
from pathlib import Path
import struct
import sys

ROOT = Path(__file__).resolve().parents[1]
VISUAL_SUFFIXES = {".png", ".jpg", ".jpeg", ".tga", ".exr", ".psd", ".tif", ".tiff", ".mat"}


def confined(value):
    path = (ROOT / value).resolve()
    path.relative_to(ROOT)
    return path


def validate(package_ids):
    manifest = json.loads((ROOT / "Reports/VisualQuality/approved-assets.json").read_text(encoding="utf-8"))
    if manifest.get("schemaVersion") != 1:
        raise ValueError("Unsupported visual approval manifest.")
    approvals = {entry["path"]: entry for entry in manifest["approvedAssets"]}
    problems = []
    inspected = 0
    for package_id in package_ids:
        package = confined("Packages/" + package_id)
        if package.parent != ROOT / "Packages" or not (package / "package.json").is_file():
            raise ValueError("Invalid package ID: " + package_id)
        for asset in sorted(package.rglob("*")):
            if not asset.is_file() or asset.suffix.lower() not in VISUAL_SUFFIXES:
                continue
            if any(part.endswith("~") for part in asset.relative_to(package).parts):
                # Ignored authoring folders are not imported production assets.
                continue
            inspected += 1
            relative = asset.relative_to(ROOT).as_posix()
            approval = approvals.get(relative)
            if not approval:
                problems.append(relative + ": lacks production review")
                continue
            digest = hashlib.sha256(asset.read_bytes()).hexdigest()
            if approval.get("sha256", "").lower() != digest:
                problems.append(relative + ": changed since review")
            for field in ("reviewer", "reviewedOn", "provenance", "captureUrp", "captureHdrp"):
                if not approval.get(field):
                    problems.append(relative + ": missing " + field)
            for field in ("pbrChannelsReviewed", "closeupReviewed", "scaleReviewed", "performanceReviewed"):
                if approval.get(field) is not True:
                    problems.append(relative + ": incomplete " + field)
            for field in ("captureUrp", "captureHdrp"):
                if approval.get(field) and not confined(approval[field]).is_file():
                    problems.append(relative + ": absent review capture")
            if asset.suffix.lower() == ".png":
                header = asset.read_bytes()[:24]
                if header[:8] != b"\x89PNG\r\n\x1a\n":
                    problems.append(relative + ": invalid PNG")
                    continue
                width, height = struct.unpack(">II", header[16:24])
                if width < 2048 or height < 2048 or width & (width - 1) or height & (height - 1):
                    problems.append(relative + ": production tile must be at least 2K and power-of-two")
                if approval.get("tileReviewed") is not True:
                    problems.append(relative + ": incomplete tiling review")
    return inspected, problems


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--package", action="append", dest="packages")
    args = parser.parse_args()
    packages = args.packages or [p.name for p in (ROOT / "Packages").iterdir() if (p / "package.json").is_file()]
    count, problems = validate(packages)
    print(f"Final visual release: inspected={count}, rejected={len(problems)}")
    for problem in problems[:25]:
        print("- " + problem)
    if len(problems) > 25:
        print(f"- ... and {len(problems) - 25} additional failures")
    if problems:
        print("Final export blocked. Development previews require explicit -DevelopmentPreview and are not approved final visuals.")
        return 1
    print("Visual asset review records match the selected export. This check does not certify a complete game as AAA.")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, KeyError, OSError) as error:
        print("Visual release validation failed: " + str(error), file=sys.stderr)
        sys.exit(2)
