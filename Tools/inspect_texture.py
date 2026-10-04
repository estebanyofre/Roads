"""Read-only image provenance and edge diagnostics; never edits texture pixels."""
import argparse
import hashlib
import json
from pathlib import Path
import numpy as np
from PIL import Image

parser = argparse.ArgumentParser()
parser.add_argument("path", type=Path)
parser.add_argument("--output", type=Path)
args = parser.parse_args()
with Image.open(args.path) as source:
    data = np.asarray(source.convert("RGB"), dtype=np.float64) / 255.0
    width, height = source.size
    linear = np.where(data <= .04045, data / 12.92, ((data + .055) / 1.055) ** 2.4)
    metrics = {
        "path": args.path.as_posix(), "sha256": hashlib.sha256(args.path.read_bytes()).hexdigest(),
        "width": width, "height": height, "meanSrgbRgb": data.mean(axis=(0, 1)).tolist(),
        "meanLinearRgb": linear.mean(axis=(0, 1)).tolist(),
        "edgeMeanAbsoluteDifference01": {
            "leftRight": float(np.abs(data[:, 0] - data[:, -1]).mean()),
            "topBottom": float(np.abs(data[0] - data[-1]).mean())},
        "note": "Edge differences are diagnostics, not certification of seamless tiling or measured PBR. No pixels changed."
    }
result = json.dumps(metrics, indent=2)
print(result)
if args.output:
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(result + "\n", encoding="utf-8")
