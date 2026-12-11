"""Rebuild the two Windfury idle atlases from a local Hearthstone installation.

Requires UnityPy, numpy and Pillow. The atlases contain separate fixed meshes;
only the original FX_Wind1 texture U coordinate changes between frames.
"""

import argparse
import math
import os
import warnings

import numpy as np
import UnityPy
from PIL import Image
from UnityPy.helpers.MeshHelper import MeshHandler

warnings.filterwarnings("ignore", category=Warning, module="UnityPy")
UnityPy.config.FALLBACK_UNITY_VERSION = "2021.3.45f1"

FRAME_W, FRAME_H = 200, 185
FRAME_X, FRAME_Y = 70, 105
FPS = 20


def load_assets(game_root):
    folder = os.path.join(game_root, "Data", "Win")
    mesh_env = UnityPy.load(os.path.join(folder, "initial_base_global-1483ae2c-mesh-0.unity3d"))
    mesh = next(obj for obj in mesh_env.objects if obj.path_id == 3793679174743347573).read()
    handler = MeshHandler(mesh)
    handler.process()
    texture_env = UnityPy.load(os.path.join(folder, "essential_base_global-texture-1.unity3d"))
    texture = next(obj for obj in texture_env.objects if obj.path_id == -907863458709744939).read().image
    return (np.asarray(handler.m_Vertices, dtype=np.float32),
            np.asarray(handler.m_UV0, dtype=np.float32),
            handler.get_triangles()[0],
            np.asarray(texture.convert("RGB"), dtype=np.float32).mean(axis=2))


def build_atlas(vertices, uv, triangles, texture, curl):
    # Keep the game's scroll range but make the small HUD effect calmer.
    duration, start, end = ((7.0, -1.70, 1.33), (8.0, 1.26, -3.44))[curl]
    frame_count = round(duration * FPS)
    atlas = Image.new("RGBA", (FRAME_W * 10, FRAME_H * math.ceil(frame_count / 10)))
    xyz = vertices.copy()
    if curl == 0:
        xyz *= 1.14
        xyz[:, 0] *= -1
        xyz[:, 2] *= -1
    else:
        xyz *= 1.0944
        xyz[:, 0] += 0.05453
        xyz[:, 2] += 0.0125
    xy = np.stack((166 + xyz[:, 0] * 99 - FRAME_X,
                   198 + xyz[:, 2] * 90 - FRAME_Y), axis=1)

    # Geometry stays fixed. Cache every covered pixel and its interpolated UV;
    # the source material's U-scroll is the only value animated by Unity.
    fragments = []
    for ia, ib, ic in triangles:
        pts, coords = xy[[ia, ib, ic]], uv[[ia, ib, ic]]
        x0 = max(0, math.floor(pts[:, 0].min()))
        x1 = min(FRAME_W, math.ceil(pts[:, 0].max()) + 1)
        y0 = max(0, math.floor(pts[:, 1].min()))
        y1 = min(FRAME_H, math.ceil(pts[:, 1].max()) + 1)
        if x1 <= x0 or y1 <= y0:
            continue
        xx, yy = np.meshgrid(np.arange(x0, x1) + .5, np.arange(y0, y1) + .5)
        denominator = ((pts[1, 1] - pts[2, 1]) * (pts[0, 0] - pts[2, 0]) +
                       (pts[2, 0] - pts[1, 0]) * (pts[0, 1] - pts[2, 1]))
        if abs(denominator) < 1e-7:
            continue
        a = ((pts[1, 1] - pts[2, 1]) * (xx - pts[2, 0]) +
             (pts[2, 0] - pts[1, 0]) * (yy - pts[2, 1])) / denominator
        b = ((pts[2, 1] - pts[0, 1]) * (xx - pts[2, 0]) +
             (pts[0, 0] - pts[2, 0]) * (yy - pts[2, 1])) / denominator
        mask = (a >= 0) & (b >= 0) & (1 - a - b >= 0)
        if not np.any(mask):
            continue
        yy_idx, xx_idx = np.nonzero(mask)
        u = (a * coords[0, 0] + b * coords[1, 0] + (1 - a - b) * coords[2, 0])[mask]
        v = (a * coords[0, 1] + b * coords[1, 1] + (1 - a - b) * coords[2, 1])[mask]
        fragments.append((y0 + yy_idx, x0 + xx_idx, u, v))

    tex_h, tex_w = texture.shape
    for index in range(frame_count):
        offset = start + (end - start) * index / frame_count
        alpha = np.zeros((FRAME_H, FRAME_W), dtype=np.float32)
        for ys, xs, u, v in fragments:
            tx = np.mod(u + offset, 1) * tex_w
            ty = np.clip((1 - v) * (tex_h - 1), 0, tex_h - 1)
            x0 = tx.astype(np.int32) % tex_w
            x1 = (x0 + 1) % tex_w
            y0 = ty.astype(np.int32)
            y1 = np.minimum(y0 + 1, tex_h - 1)
            fx, fy = tx - np.floor(tx), ty - y0
            sample = ((texture[y0, x0] * (1 - fx) + texture[y0, x1] * fx) * (1 - fy) +
                      (texture[y1, x0] * (1 - fx) + texture[y1, x1] * fx) * fy)
            # Select three paths from the source mesh: one broad, brighter curl
            # and two narrow, faint curls. This keeps the original scrolling
            # texture without layering every strand of both meshes over the card.
            if curl == 0:
                center = 138 - .65 * xs
                ribbon = np.exp(-.5 * np.square((ys - center) / 7.0))
                strength, power = 225, 1.7
            else:
                upper = np.exp(-.5 * np.square((ys - (43 + .38 * xs)) / 3.5))
                lower = np.exp(-.5 * np.square((ys - (150 - .35 * xs)) / 3.5))
                ribbon = np.maximum(upper, lower)
                strength, power = 105, 2.0
            opacity = strength * np.power(np.clip(sample / 115, 0, 1), power) * ribbon
            np.maximum.at(alpha, (ys, xs), opacity)
        # The mesh texture has dark gaps. A soft, continuous undertrace keeps
        # each of the three selected wind paths readable while its bright
        # highlights continue to scroll across the stationary shape.
        xx, yy = np.meshgrid(np.arange(FRAME_W), np.arange(FRAME_H))
        taper = np.power(np.sin(np.pi * np.clip(xx / FRAME_W, 0, 1)), .7)
        if curl == 0:
            trace = 85 * np.exp(-.5 * np.square((yy - (138 - .65 * xx)) / 4.5))
        else:
            upper = np.exp(-.5 * np.square((yy - (43 + .38 * xx)) / 2.0))
            lower = np.exp(-.5 * np.square((yy - (150 - .35 * xx)) / 2.0))
            trace = 38 * np.maximum(upper, lower)
        np.maximum(alpha, trace * taper, out=alpha)
        rgba = np.empty((FRAME_H, FRAME_W, 4), dtype=np.uint8)
        rgba[:, :, :3] = (228, 244, 255)
        rgba[:, :, 3] = alpha.astype(np.uint8)
        atlas.paste(Image.fromarray(rgba), ((index % 10) * FRAME_W,
                                           (index // 10) * FRAME_H))
    return atlas


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--game-root", default=r"D:\xxxy\Hearthstone")
    parser.add_argument("--output", default=os.path.join(os.path.dirname(__file__), "..", "data", "board"))
    args = parser.parse_args()
    data = load_assets(args.game_root)
    for curl in range(2):
        path = os.path.join(args.output, f"windfury-curl-{curl + 1}.png")
        build_atlas(*data, curl).save(path, optimize=True)
        print(path)
