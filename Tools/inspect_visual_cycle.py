"""Read-only PNG comparison of the current visual fixture against its archived baseline."""
import json
from datetime import datetime, timezone
from pathlib import Path
import numpy as np
from PIL import Image

root = Path(__file__).resolve().parents[1]
folder = root / "Reports" / "VisualQA"
baseline = folder / "History" / "2026-10-03-before-surfaces-cycle"
results = []
for pipeline in ("urp", "hdrp"):
    for view in ("pedestrian", "driving", "bridge", "tunnel"):
        name = f"network-{pipeline}-night-{view}.png"
        current_path, old_path = folder / name, baseline / name
        if not current_path.exists() or not old_path.exists():
            continue
        data = np.asarray(Image.open(current_path).convert("RGB"), dtype=np.float64) / 255.
        old = np.asarray(Image.open(old_path).convert("RGB"), dtype=np.float64) / 255.
        if data.shape != old.shape:
            raise ValueError(f"Dimensions changed: {name}")
        # The lower central region is useful for roadway legibility, but is not an exact object mask.
        height, width = data.shape[:2]
        roi = np.s_[int(height * .55):int(height * .95), int(width * .25):int(width * .75)]
        weights = np.array([.2126, .7152, .0722])
        current_luma = data[roi] @ weights
        old_luma = old[roi] @ weights
        results.append({"pipeline": pipeline, "view": view,
            "currentPng": name, "currentModifiedUtc": datetime.fromtimestamp(
                current_path.stat().st_mtime, timezone.utc).isoformat(),
            "roiNormalized": [.25, .55, .75, .95],
            "meanSrgbLumaBefore": float(old_luma.mean()),
            "meanSrgbLumaAfter": float(current_luma.mean()),
            "nearBlackFractionBefore": float((old_luma < .01).mean()),
            "nearBlackFractionAfter": float((current_luma < .01).mean()),
            "changedPixelsOver8_255": int((np.abs(data - old).max(axis=2) > 8 / 255.).sum())})
report = {"note": "Not lux, photometric luminance, AAA approval or isolated causality. Includes texture, shader and rig changes; ROI is not an exact pavement mask. No pixels edited.", "comparisons": results}
path = root / "Reports" / "Validation" / "night-visual-comparison.json"
path.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print(json.dumps(report, indent=2))
