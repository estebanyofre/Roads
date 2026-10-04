"""Read-only comparisons of Unity's four surface-state PNGs; never edits pixels."""
import hashlib
import json
from datetime import datetime, timezone
from pathlib import Path

import numpy as np
from PIL import Image

root = Path(__file__).resolve().parents[1]
results = []
for pipeline in ("urp", "hdrp"):
    images, sources = {}, {}
    for state in ("dry", "wet", "dirt", "puddles"):
        path = root / "Reports" / "VisualQA" / f"network-{pipeline}-surface-{state}.png"
        with Image.open(path) as source:
            if source.size != (1280, 720):
                raise ValueError(f"Unexpected capture dimensions: {path}")
            images[state] = np.asarray(source.convert("RGB"), dtype=np.int16)
        sources[state] = {
            "path": path.relative_to(root).as_posix(),
            "modifiedUtc": datetime.fromtimestamp(path.stat().st_mtime, timezone.utc).isoformat(),
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest(),
        }
    pairs = []
    for before, after in (("dry", "wet"), ("dry", "dirt"), ("wet", "puddles")):
        delta = np.abs(images[after] - images[before]).max(axis=2)
        count = int((delta > 8).sum())
        pairs.append({"before": before, "after": after, "changedPixelsOver8_255": count,
                      "maxChannelDifference": int(delta.max()), "visibleChangeObserved": count > 0})
    results.append({"pipeline": pipeline, "sources": sources, "comparisons": pairs})
report = {
    "generatedUtc": datetime.now(timezone.utc).isoformat(),
    "note": "Same camera and lighting per pipeline, independently controlled surface states. Whole-image differences confirm visible changes, not an exact road mask, photometric parity or physical simulation. No pixels edited.",
    "pipelines": results,
}
output = root / "Reports" / "Validation" / "surface-state-comparison.json"
output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print(json.dumps(report, indent=2))
