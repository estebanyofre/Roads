"""Read-only native map/hash/channel/seam diagnostics. Never modifies images."""
import hashlib
import json
from pathlib import Path
import struct
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
MANIFEST = ROOT / 'ArtSource/Textures/ProductionCandidates/PBR-v1/manifest.json'
manifest = json.loads(MANIFEST.read_text(encoding='utf-8'))
report = {'date': '2026-10-08', 'status': 'candidate-not-approved', 'maps': [], 'problems': []}
for surface in manifest['surfaces']:
    for channel, record in surface['maps'].items():
        path = (ROOT / record['path']).resolve()
        path.relative_to(ROOT)
        raw = path.read_bytes()
        width, height = struct.unpack('>II', raw[16:24])
        if hashlib.sha256(raw).hexdigest() != record['sha256']:
            report['problems'].append(record['path'] + ': source hash changed')
        if (width, height) != (2048, 2048): report['problems'].append(record['path'] + ': not native 2K')
        with Image.open(path) as source:
            source.verify()
        with Image.open(path) as source:
            pixels = np.asarray(source.convert('RGBA'), dtype=np.float32) / 255
        rgb = pixels[:, :, :3]
        dx = float(np.abs(rgb[:, 1:] - rgb[:, :-1]).mean())
        dy = float(np.abs(rgb[1:] - rgb[:-1]).mean())
        edge_x = float(np.abs(rgb[:, 0] - rgb[:, -1]).mean())
        edge_y = float(np.abs(rgb[0] - rgb[-1]).mean())
        entry = {'path': record['path'], 'channel': channel, 'width': width, 'height': height,
            'pngBitDepth': raw[24], 'meanRgba01': pixels.mean(axis=(0, 1)).tolist(),
            'edgeToAdjacentDifferenceRatio': {'x': edge_x / max(dx, 1e-8), 'y': edge_y / max(dy, 1e-8)}}
        if channel == 'normal':
            normals = rgb * 2 - 1
            entry['meanNormalLength'] = float(np.sqrt(np.sum(normals * normals, axis=-1)).mean())
        if channel == 'mask':
            expected_metal = 1 if surface['id'] == 'galvanized-metal' else 0
            if float(np.abs(pixels[:, :, 0] - expected_metal).max()) > .01:
                report['problems'].append(record['path'] + ': metallic channel violates material contract')
        report['maps'].append(entry)
report['note'] = 'Image verification, hashes, resolution and channel diagnostics only. Ratios compare periodic seams to ordinary adjacent texels. Height statistics use an 8-bit diagnostic conversion; original height PNG remains 16-bit. Not artistic, measured-PBR or AAA approval.'
output = ROOT / 'Reports/VisualQuality/pbr-source-diagnostics.json'
output.write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
print(f"PBR sources: {len(report['maps'])} maps, {len(report['problems'])} structural failures; final visual approval pending.")
if report['problems']: raise SystemExit(1)
