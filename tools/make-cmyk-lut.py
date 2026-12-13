"""Samples the bundled CMYK press profile into the 4-D lookup table AirGlance ships.

Writes src/AirGlance.Core/Resources/cmyk-press.lut:

  offset 0   "ACL1"                     magic
  offset 4   grid size (11)              points per axis
  offset 5-7 reserved, zero
  offset 8   11^4 * 3 bytes              sRGB triples, index = ((c*N + m)*N + y)*N + k

The axis order is cyan, magenta, yellow, black, all as ink coverage: 0 is paper and 255
is a full ink film, which is the opposite of how a PSD or a CMYK JPEG stores the planes.
The conversion runs in C# as multilinear interpolation over the sixteen surrounding
table entries, so no colour-management library is needed at runtime.

Expected accuracy, measured against LittleCMS on the same profile over 4096 random
inks (see tools/README.md): mean absolute error 0.5 code values, 99th percentile 4,
worst case 12. The profile itself sits within 0.33 of Adobe's U.S. Web Coated
(SWOP) v2, so the viewer lands close to Photoshop's rendering of a press document.

Usage: python tools/make-cmyk-lut.py
"""

from pathlib import Path
import itertools
import struct

import numpy as np
from PIL import Image, ImageCms

ROOT = Path(__file__).resolve().parent.parent
PROFILE = ROOT / "src" / "AirGlance.Core" / "Resources" / "cmyk-default.icc"
TARGET = ROOT / "src" / "AirGlance.Core" / "Resources" / "cmyk-press.lut"
GRID = 11


def sample(profile, srgb, points):
    """Runs the ink set through LittleCMS and returns sRGB bytes."""
    image = Image.new("CMYK", (len(points), 1))
    image.putdata([tuple(int(value) for value in point) for point in points])
    converted = ImageCms.profileToProfile(
        image, profile, srgb, outputMode="RGB", renderingIntent=0
    )
    return np.asarray(converted, dtype=np.uint8).reshape(len(points), 3)


def main():
    profile = ImageCms.ImageCmsProfile(str(PROFILE))
    srgb = ImageCms.createProfile("sRGB")

    axis = np.linspace(0, 255, GRID)
    grid = np.array(list(itertools.product(axis, repeat=4)), dtype=np.uint8)
    values = sample(profile, srgb, grid)

    table = struct.pack("<4sBBBB", b"ACL1", GRID, 0, 0, 0) + values.tobytes()
    TARGET.write_bytes(table)
    print(f"wrote {TARGET.name}: {len(table)} bytes, grid {GRID}^4")

    # The values the PSD tests assert, printed so a failure is easy to re-baseline.
    probes = {
        "paper (no ink)": (0, 0, 0, 0),
        "cyan": (255, 0, 0, 0),
        "magenta": (0, 255, 0, 0),
        "yellow": (0, 0, 255, 0),
        "red (M+Y)": (0, 255, 255, 0),
        "green (C+Y)": (255, 0, 255, 0),
        "blue (C+M)": (255, 255, 0, 0),
        "solid black": (0, 0, 0, 255),
    }
    result = sample(profile, srgb, list(probes.values()))
    for (name, _), rgb in zip(probes.items(), result):
        print(f"  {name:16s} -> ({rgb[0]}, {rgb[1]}, {rgb[2]})")


if __name__ == "__main__":
    main()
