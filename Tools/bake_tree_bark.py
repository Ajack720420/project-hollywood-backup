"""Bake a generated bark albedo into repeatable URP textures.

The normal/height/AO/roughness are conservative estimates from image features,
not measured photogrammetry. No runtime texture generation is used.
"""
from pathlib import Path
import argparse
import json
import shutil

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

PROJECT = Path(__file__).resolve().parents[1]
OUT = PROJECT / "Assets/_Project/DetroitTreeQuality/Textures"
EVIDENCE = PROJECT / "Recordings/Detroit_Trees_2026-10-29"


def periodic_image(pixels):
    # Periodic-plus-smooth decomposition removes the low frequency edge jump.
    h, w, _ = pixels.shape
    border = np.zeros_like(pixels)
    border[0] = pixels[-1] - pixels[0]
    border[-1] = -border[0]
    border[:, 0] += pixels[:, -1] - pixels[:, 0]
    border[:, -1] -= pixels[:, -1] - pixels[:, 0]
    denominator = (2 * np.cos(2 * np.pi * np.arange(h)[:, None] / h)
                   + 2 * np.cos(2 * np.pi * np.arange(w)[None, :] / w) - 4)
    denominator[0, 0] = 1
    smooth = np.fft.fft2(border, axes=(0, 1)) / denominator[:, :, None]
    smooth[0, 0] = 0
    result = np.clip(pixels - np.fft.ifft2(smooth, axes=(0, 1)).real, 0, 1)
    # Weld the last one percent of the tile without mirroring its grain.
    for axis in (0, 1):
        moved = np.moveaxis(result, axis, 0)
        width = max(4, moved.shape[0] // 100)
        for i in range(width):
            weight = .5 * (1 - i / width) ** 2
            a, b = moved[i].copy(), moved[-1-i].copy()
            moved[i] = a * (1-weight) + b * weight
            moved[-1-i] = b * (1-weight) + a * weight
    return result.astype(np.float32)


def save(name, pixels, mode=None):
    image = Image.fromarray(np.uint8(np.clip(pixels, 0, 1) * 255 + .5))
    if mode:
        image = image.convert(mode)
    image.save(OUT / (name + ".png"), optimize=True)


def main():
    global OUT, EVIDENCE
    parser = argparse.ArgumentParser()
    parser.add_argument("source", type=Path)
    parser.add_argument("--output", type=Path, default=OUT)
    parser.add_argument("--evidence", type=Path, default=EVIDENCE)
    parser.add_argument("--source-kind", choices=["generated", "authored"], default="generated")
    parser.add_argument("--normal-dx", type=Path)
    args = parser.parse_args()
    OUT, EVIDENCE = args.output, args.evidence
    OUT.mkdir(parents=True, exist_ok=True)
    EVIDENCE.mkdir(parents=True, exist_ok=True)
    source_copy = EVIDENCE / ("GeneratedBark.source.png" if args.source_kind == "generated" else "SourceAlbedo.png")
    if args.source.resolve() != source_copy.resolve():
        shutil.copy2(args.source, source_copy)
    rgb = periodic_image(np.asarray(Image.open(args.source).convert("RGB"), dtype=np.float32) / 255)
    save("Bark_BaseColor", rgb)
    luminance = rgb @ np.array([.2126, .7152, .0722], dtype=np.float32)
    broad = gaussian_filter(luminance, 30, mode="wrap")
    relief = .8 * gaussian_filter(luminance, 1.5, mode="wrap") + .2 * gaussian_filter(luminance, .6, mode="wrap") - broad
    lo, hi = np.quantile(relief, [.015, .985])
    height = np.clip((relief - lo) / (hi - lo), 0, 1)
    save("Bark_Height", height)
    # 6 mm estimated relief across a 0.8 x 1.6 metre material tile. OpenGL Y+.
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * (.006 * height.shape[1] / (2 * .8))
    dy = (np.roll(height, 1, 0) - np.roll(height, -1, 0)) * (.006 * height.shape[0] / (2 * 1.6))
    normal = np.stack([-dx, -dy, np.ones_like(dx)], axis=-1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
    if args.normal_dx:
        # Convert a copy of an authored Unreal/DirectX tangent normal. Never modify the shared source.
        normal = np.asarray(Image.open(args.normal_dx).convert("RGB"), dtype=np.float32) / 255 * 2 - 1
        normal[..., 1] *= -1
        normal /= np.maximum(np.linalg.norm(normal, axis=-1, keepdims=True), 1e-6)
        shutil.copy2(args.normal_dx, EVIDENCE / "SourceNormalDX.png")
    save("Bark_NormalGL", normal * .5 + .5)
    cavity = np.clip((gaussian_filter(height, 10, mode="wrap") - height) * 1.8, 0, 1)
    ao = np.clip(1 - .32 * cavity, .68, 1)
    roughness = np.clip(.81 + .10 * cavity + .04 * (1 - height), .78, .94)
    save("Bark_Occlusion", np.repeat(ao[..., None], 3, axis=-1))
    save("Bark_Roughness", roughness)
    # URP metallic workflow: R = metallic (zero), A = smoothness (1-roughness).
    metallic_smoothness = np.zeros((*height.shape, 4), dtype=np.float32)
    metallic_smoothness[..., 3] = 1 - roughness
    save("Bark_MetallicSmoothness", metallic_smoothness)
    report = {
        "source": str(args.source), "mode": "built-in image_gen" if args.source_kind == "generated" else "existing authored project texture",
        "resolution": list(height.shape[::-1]), "coverage_metres": [.8, 1.6],
        "maps": [p.name for p in OUT.glob("*.png")],
        "normal_convention": "OpenGL Y+, Unity NormalMap importer; no green flip",
        "metallic": 0, "roughness_range": [float(roughness.min()), float(roughness.max())],
        "normal_length_max_error": float(np.max(np.abs(np.linalg.norm(normal, axis=-1)-1))),
        "base_color_edge_error": {"x": float(np.max(np.abs(rgb[:, 0]-rgb[:, -1]))), "y": float(np.max(np.abs(rgb[0]-rgb[-1])))},
        "limitation": ("Authored normal converted from DirectX; height, roughness and occlusion are image-derived estimates." if args.normal_dx else "Height, normal, roughness and occlusion are image-derived estimates, not physically scanned maps.")
    }
    (EVIDENCE / "texture-bake.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
