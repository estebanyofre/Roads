#!/usr/bin/env python3
"""Create deterministic prototype PBR maps and a spatial puddle mask for Trama Roads.

Requires Pillow and NumPy. This deliberately makes art-directed test data, not measured
or physically calibrated PBR maps. Normal and canonical material-mask pixels are
derived from the base color. The puddle mask uses independent periodic lattice noise.
"""

from __future__ import annotations

import argparse
import hashlib
import math
import re
from pathlib import Path

import numpy as np
from PIL import Image


REPOSITORY_ROOT = Path(__file__).resolve().parents[1]
DEFAULT_ASSET_DIR = (
    REPOSITORY_ROOT
    / "Unity"
    / "TramaRoadsURP"
    / "Assets"
    / "TramaRoads"
    / "Textures"
    / "Generated"
)


MATERIALS = {
    "asphalt": {
        "source": "asphalt-basecolor-v1.png",
        "normal": "asphalt-normal-v1.png",
        "mask": "asphalt-mask-v1.png",
        "height_sigma": 3.0,
        "normal_gain": 2.8,
        "smoothness": 0.20,
        "smoothness_variation": 0.08,
        "ao_attenuation": 0.06,
    },
    "sidewalk": {
        "source": "sidewalk-basecolor-v1.png",
        "normal": "sidewalk-normal-v1.png",
        "mask": "sidewalk-mask-v1.png",
        "height_sigma": 2.4,
        "normal_gain": 2.2,
        "smoothness": 0.28,
        "smoothness_variation": 0.08,
        "ao_attenuation": 0.08,
    },
}

MAX_NORMAL_XY_SLOPE = 0.45
PUDDLE_MASK_NAME = "asphalt-puddle-mask-v1.png"
PUDDLE_SEED = 20260928
PUDDLE_OCTAVES = ((4, 0.52), (8, 0.25), (16, 0.14), (32, 0.07), (64, 0.02))
PUDDLE_TARGET_COVERAGE = 0.22
PUDDLE_EDGE_SOFTNESS = 0.20


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def srgb_to_linear(encoded: np.ndarray) -> np.ndarray:
    return np.where(
        encoded <= 0.04045,
        encoded / 12.92,
        ((encoded + 0.055) / 1.055) ** 2.4,
    )


def gaussian_wrap(image: np.ndarray, sigma: float) -> np.ndarray:
    """Separable Gaussian blur with periodic boundaries so derived maps tile at edges."""
    radius = max(1, int(math.ceil(3.0 * sigma)))
    offsets = np.arange(-radius, radius + 1, dtype=np.float64)
    kernel = np.exp(-(offsets * offsets) / (2.0 * sigma * sigma))
    kernel /= kernel.sum()

    height, width = image.shape
    horizontal_source = np.pad(image, ((0, 0), (radius, radius)), mode="wrap")
    horizontal = np.zeros((height, width), dtype=np.float64)
    for index, weight in enumerate(kernel):
        horizontal += weight * horizontal_source[:, index : index + width]

    vertical_source = np.pad(horizontal, ((radius, radius), (0, 0)), mode="wrap")
    vertical = np.zeros((height, width), dtype=np.float64)
    for index, weight in enumerate(kernel):
        vertical += weight * vertical_source[index : index + height, :]
    return vertical


def encode_u8(values: np.ndarray) -> np.ndarray:
    return np.rint(np.clip(values, 0.0, 1.0) * 255.0).astype(np.uint8)


def make_maps(rgb_u8: np.ndarray, config: dict[str, float]) -> tuple[np.ndarray, np.ndarray]:
    encoded = rgb_u8.astype(np.float64) / 255.0
    linear = srgb_to_linear(encoded)
    luminance = (
        0.2126 * linear[:, :, 0]
        + 0.7152 * linear[:, :, 1]
        + 0.0722 * linear[:, :, 2]
    )

    broad = gaussian_wrap(luminance, config["height_sigma"])
    detail_height = luminance - broad

    # PNG rows run top-to-bottom. Unity tangent-space V runs bottom-to-top, so
    # the Y slope changes sign when converting from image-row gradients to UV.
    slope_x = (
        np.roll(detail_height, -1, axis=1) - np.roll(detail_height, 1, axis=1)
    ) * 0.5
    slope_image_down = (
        np.roll(detail_height, -1, axis=0) - np.roll(detail_height, 1, axis=0)
    ) * 0.5
    nx = -slope_x * config["normal_gain"]
    ny = slope_image_down * config["normal_gain"]
    # Keep isolated albedo edges from becoming near-horizontal, nonphysical normals.
    xy_length = np.sqrt(nx * nx + ny * ny)
    xy_scale = np.minimum(1.0, MAX_NORMAL_XY_SLOPE / np.maximum(xy_length, 1e-8))
    nx *= xy_scale
    ny *= xy_scale
    nz = np.sqrt(np.maximum(1.0 - nx * nx - ny * ny, 0.0))
    length = np.sqrt(nx * nx + ny * ny + nz * nz)
    nx, ny, nz = nx / length, ny / length, nz / length
    normal = np.stack(
        (encode_u8(nx * 0.5 + 0.5), encode_u8(ny * 0.5 + 0.5), encode_u8(nz * 0.5 + 0.5)),
        axis=2,
    )

    # AO is only a small dark-detail estimate; it cannot represent real occlusion.
    dark_detail = np.maximum(broad - luminance, 0.0)
    dark_scale = max(float(np.quantile(dark_detail, 0.99)), 1e-8)
    dark_mask = np.clip(dark_detail / dark_scale, 0.0, 1.0)
    ao = 1.0 - config["ao_attenuation"] * dark_mask

    # Higher local albedo contrast is treated as slightly rougher. Alpha stores
    # smoothness for both URP Lit's packed map and HDRP Lit's Mask Map.
    local_contrast = gaussian_wrap(np.abs(detail_height), max(1.0, config["height_sigma"]))
    contrast_scale = max(float(np.quantile(local_contrast, 0.99)), 1e-8)
    contrast_mask = np.clip(local_contrast / contrast_scale, 0.0, 1.0)
    smoothness = np.clip(
        config["smoothness"] - config["smoothness_variation"] * contrast_mask,
        0.05,
        0.7,
    )

    mask = np.zeros((*luminance.shape, 4), dtype=np.uint8)
    mask[:, :, 0] = 0  # R: dielectric surface, metallic = 0.
    mask[:, :, 1] = encode_u8(ao)  # G: conservative AO, never below 1 - attenuation.
    mask[:, :, 2] = 0  # B: neutral/disabled detail mask; reserved by the shared contract.
    mask[:, :, 3] = encode_u8(smoothness)  # A: smoothness, not roughness.
    return normal, mask


def stable_lattice(cells_x: int, cells_y: int, seed: int) -> np.ndarray:
    """Hash lattice values without touching albedo pixels or relying on RNG state."""
    lattice = np.empty((cells_y, cells_x), dtype=np.float64)
    seed_bytes = int(seed).to_bytes(8, byteorder="little", signed=False)
    for y in range(cells_y):
        for x in range(cells_x):
            payload = seed_bytes + x.to_bytes(4, "little") + y.to_bytes(4, "little")
            value = int.from_bytes(
                hashlib.blake2b(payload, digest_size=8, person=b"TRPuddleV1").digest(),
                byteorder="little",
                signed=False,
            )
            lattice[y, x] = value / float((1 << 64) - 1)
    return lattice


def periodic_value_noise(width: int, height: int, cells_x: int, seed: int) -> np.ndarray:
    """Sample a smooth periodic value-noise field; opposite edges share lattice topology."""
    cells_y = max(1, int(round(cells_x * height / width)))
    lattice = stable_lattice(cells_x, cells_y, seed)

    x = np.arange(width, dtype=np.float64) * (cells_x / width)
    y = np.arange(height, dtype=np.float64) * (cells_y / height)
    x_floor = np.floor(x)
    y_floor = np.floor(y)
    x0 = x_floor.astype(np.int64) % cells_x
    y0 = y_floor.astype(np.int64) % cells_y
    x1 = (x0 + 1) % cells_x
    y1 = (y0 + 1) % cells_y

    tx = x - x_floor
    ty = y - y_floor
    tx = tx * tx * tx * (tx * (tx * 6.0 - 15.0) + 10.0)
    ty = ty * ty * ty * (ty * (ty * 6.0 - 15.0) + 10.0)

    top_left = lattice[y0[:, None], x0[None, :]]
    top_right = lattice[y0[:, None], x1[None, :]]
    bottom_left = lattice[y1[:, None], x0[None, :]]
    bottom_right = lattice[y1[:, None], x1[None, :]]
    top = top_left + (top_right - top_left) * tx[None, :]
    bottom = bottom_left + (bottom_right - bottom_left) * tx[None, :]
    return top + (bottom - top) * ty[:, None]


def smooth_coverage(field: np.ndarray, target_coverage: float, edge_softness: float) -> np.ndarray:
    """Threshold a field to a target mean coverage while retaining soft organic edges."""
    spread = max(float(field.std()), 1e-8)
    edge_width = max(spread * edge_softness, 1e-8)

    def coverage_at(threshold: float) -> np.ndarray:
        amount = np.clip((field - (threshold - edge_width * 0.5)) / edge_width, 0.0, 1.0)
        return amount * amount * (3.0 - 2.0 * amount)

    low = float(field.min()) - edge_width
    high = float(field.max()) + edge_width
    for _ in range(36):
        threshold = (low + high) * 0.5
        if float(coverage_at(threshold).mean()) > target_coverage:
            low = threshold
        else:
            high = threshold
    return coverage_at((low + high) * 0.5)


def make_puddle_mask(width: int, height: int) -> np.ndarray:
    """Build a grayscale, linear puddle coverage mask independent of the source albedo."""
    field = np.zeros((height, width), dtype=np.float64)
    for octave, (cells_x, weight) in enumerate(PUDDLE_OCTAVES):
        field += periodic_value_noise(width, height, cells_x, PUDDLE_SEED + octave * 7919) * weight
    coverage = smooth_coverage(field, PUDDLE_TARGET_COVERAGE, PUDDLE_EDGE_SOFTNESS)
    return encode_u8(coverage)


def write_meta_if_missing(source: Path, output: Path, texture_type: int) -> None:
    """Clone the project's importer defaults while assigning stable IDs and data flags."""
    output_meta = Path(f"{output}.meta")
    if output_meta.exists():
        return

    source_meta = Path(f"{source}.meta")
    if not source_meta.exists():
        raise FileNotFoundError(f"Missing importer template: {source_meta}")

    relative_path = output.relative_to(REPOSITORY_ROOT).as_posix()
    stable_guid = hashlib.sha256(f"TramaRoads generated asset:{relative_path}".encode("utf-8")).hexdigest()[:32]
    meta = source_meta.read_text(encoding="utf-8")
    meta = re.sub(r"(?m)^guid: [0-9a-fA-F]+$", f"guid: {stable_guid}", meta, count=1)
    meta = re.sub(r"(?m)^    sRGBTexture: [01]$", "    sRGBTexture: 0", meta, count=1)
    meta = re.sub(r"(?m)^    linearTexture: [01]$", "    linearTexture: 1", meta, count=1)
    meta = re.sub(r"(?m)^  textureType: \d+$", f"  textureType: {texture_type}", meta, count=1)
    output_meta.write_text(meta, encoding="utf-8", newline="\n")


def summarize_map(path: Path, mode: str, image: np.ndarray) -> None:
    print(f"  output: {path.name} {image.shape[1]}x{image.shape[0]} {mode} sha256={sha256(path)}")
    for index, channel in enumerate(("R", "G", "B", "A")[: image.shape[2]]):
        values = image[:, :, index]
        print(
            f"    {channel}: min={int(values.min())} max={int(values.max())} "
            f"mean={float(values.mean()):.2f}"
        )


def summarize_puddle_mask(path: Path, image: np.ndarray) -> None:
    edge_x = np.abs(image[:, 0].astype(np.int16) - image[:, -1].astype(np.int16))
    edge_y = np.abs(image[0, :].astype(np.int16) - image[-1, :].astype(np.int16))
    coverage = float((image >= 128).mean())
    print(
        f"  output: {path.name} {image.shape[1]}x{image.shape[0]} L linear "
        f"sha256={sha256(path)}"
    )
    print(
        f"    L: min={int(image.min())} max={int(image.max())} mean={float(image.mean()):.2f} "
        f"coverage(L>=128)={coverage:.4f}"
    )
    print(
        f"    wrapped-edge adjacent delta: X mean={float(edge_x.mean()):.2f}, "
        f"Y mean={float(edge_y.mean()):.2f} (8-bit levels)"
    )


def generate(asset_dir: Path, names: list[str]) -> None:
    if not asset_dir.is_dir():
        raise FileNotFoundError(f"Asset directory not found: {asset_dir}")

    for name in names:
        config = MATERIALS[name]
        source = asset_dir / config["source"]
        if not source.is_file():
            raise FileNotFoundError(f"Base color not found: {source}")
        with Image.open(source) as source_image:
            rgb = np.asarray(source_image.convert("RGB"), dtype=np.uint8)
        height, width = rgb.shape[:2]
        if width < 16 or height < 16:
            raise ValueError(f"Source is too small to derive maps: {source}")

        normal, mask = make_maps(rgb, config)
        normal_path = asset_dir / config["normal"]
        mask_path = asset_dir / config["mask"]
        puddle_path = asset_dir / PUDDLE_MASK_NAME if name == "asphalt" else None
        Image.fromarray(normal, mode="RGB").save(normal_path, format="PNG", optimize=False)
        Image.fromarray(mask, mode="RGBA").save(mask_path, format="PNG", optimize=False)
        if puddle_path is not None:
            puddle = make_puddle_mask(width, height)
            Image.fromarray(puddle, mode="L").save(puddle_path, format="PNG", optimize=False)

        write_meta_if_missing(source, normal_path, texture_type=1)
        write_meta_if_missing(source, mask_path, texture_type=0)
        if puddle_path is not None:
            write_meta_if_missing(source, puddle_path, texture_type=0)

        with Image.open(normal_path) as saved_normal:
            normal_check = np.asarray(saved_normal.convert("RGB"), dtype=np.uint8)
        with Image.open(mask_path) as saved_mask:
            mask_check = np.asarray(saved_mask.convert("RGBA"), dtype=np.uint8)
        if normal_check.shape != (height, width, 3) or mask_check.shape != (height, width, 4):
            raise RuntimeError(f"Output dimensions/channels are invalid for {name}.")
        if np.any(mask_check[:, :, 0] != 0) or np.any(mask_check[:, :, 2] != 0):
            raise RuntimeError(f"Canonical mask R/B neutral channels are invalid for {name}.")

        if puddle_path is not None:
            with Image.open(puddle_path) as saved_puddle:
                puddle_check = np.asarray(saved_puddle.convert("L"), dtype=np.uint8)
            if puddle_check.shape != (height, width):
                raise RuntimeError("Puddle mask dimensions are invalid.")
            if int(puddle_check.min()) != 0 or int(puddle_check.max()) != 255:
                raise RuntimeError("Puddle mask must span the complete 0..255 coverage range.")

        print(f"{name}: source={source.name} {width}x{height} RGB sha256={sha256(source)}")
        summarize_map(normal_path, "RGB tangent-space normal", normal_check)
        summarize_map(mask_path, "RGBA canonical mask", mask_check)
        if puddle_path is not None:
            summarize_puddle_mask(puddle_path, puddle_check)
        print(f"  importer: {normal_path.name}.meta sRGB=off textureType=NormalMap")
        print(f"  importer: {mask_path.name}.meta sRGB=off textureType=Default")
        if puddle_path is not None:
            print(f"  importer: {puddle_path.name}.meta sRGB=off textureType=Default, Repeat")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--asset-dir",
        type=Path,
        default=DEFAULT_ASSET_DIR,
        help="directory containing the two source base-color PNGs (default: project Generated folder)",
    )
    parser.add_argument(
        "--material",
        choices=sorted(MATERIALS),
        action="append",
        help="generate only this material; repeat the option for multiple materials (default: both)",
    )
    arguments = parser.parse_args()
    asset_dir = arguments.asset_dir.resolve()
    generate(asset_dir, arguments.material or list(MATERIALS))


if __name__ == "__main__":
    main()
