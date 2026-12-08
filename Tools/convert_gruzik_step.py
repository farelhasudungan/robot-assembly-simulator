"""Converts the GRUZIK2.0 STEP export into one OBJ per pickable part for Unity.

Needs gmsh and numpy. Usage:
    python convert_gruzik_step.py <Gruzik2.step> <Assets/Robot/Gruzik folder> [preview.png]

STEP space is millimetres, X right, Y forward (towards the sensor board), Z up.
Unity space is X right, Y up, Z forward. Unity's OBJ importer negates X, so the file stores (-x, z, y).
The scale is baked into the vertices because the assembly code resets visual scale to one.
"""
import json
import os
import struct
import sys
import zlib

import gmsh
import numpy as np

SCALE = 0.001 * 2.5  # millimetres to metres, shown at 2.5 times real size

PALETTE = {
    "pcb": (19, 25, 22), "silk": (246, 246, 243), "chip": (45, 47, 52), "metal": (170, 172, 176),
    "gold": (201, 165, 82), "green": (30, 112, 52), "shield": (195, 200, 218), "black": (36, 34, 30),
    "white": (220, 220, 214), "tyre": (28, 28, 28), "rim": (210, 209, 199), "rail": (62, 62, 66),
    "battery": (62, 104, 178), "label": (232, 232, 226),
}
COLOR_NAMES = list(PALETTE)

# id, display name, parent id (the parent must be placed first)
PARTS = [
    ("MainBoard", "Main Board", ""),
    ("BluetoothModule", "Bluetooth Module", "MainBoard"),
    ("Battery", "Battery", "MainBoard"),
    ("RailLeft", "Left Frame Rail", "MainBoard"),
    ("RailRight", "Right Frame Rail", "MainBoard"),
    ("SensorBoard", "Sensor Board", "RailLeft"),
    ("MotorLeft", "Left Gear Motor", "MainBoard"),
    ("MotorRight", "Right Gear Motor", "MainBoard"),
    ("WheelLeft", "Left Wheel", "MotorLeft"),
    ("WheelRight", "Right Wheel", "MotorRight"),
]


def classify(name, size, mid):
    """Returns (part id, colour name or None to use the STEP face colour) for one solid."""
    x, y, z = mid
    side = "Left" if x < 100 else "Right"
    if "PCB1" in name:
        return "MainBoard", None
    if "PCB2" in name:
        return "SensorBoard", None
    if "Component31" in name:
        return "Rail" + side, "rail"
    if "Component32" in name:
        return "Motor" + side, "black"
    if "pneu" in name:
        return "Wheel" + side, "tyre"
    if "jante" in name:
        return "Wheel" + side, "rim"
    if name:  # a named electronic component, soldered to whichever board it sits on
        board = "SensorBoard" if y > -90 else "MainBoard"
        if "PinHeader" in name or "R_Axial" in name:
            return board, "gold"
        if "Crystal" in name or "SW_" in name:
            return board, "metal"
        return board, "chip"
    if x < 70 or x > 130:  # unnamed solids at the sides are the motor internals
        if abs(size[0] - 13.8) < 0.5:
            return "Motor" + side, "white"
        if abs(size[0] - 2.4) < 0.3 and size[1] > 10:
            return "Motor" + side, "black"
        if size[0] < 2 and size[1] > 10:
            return "Motor" + side, "gold"
        return "Motor" + side, "metal" if size[0] > 5 else "gold"
    if size[0] > 25:  # everything else unnamed is the HC-05 module
        return "BluetoothModule", "green"
    if abs(size[0] - 20) < 1:
        return "BluetoothModule", "shield"
    return "BluetoothModule", "gold"


def nearest_color(rgb):
    return min(COLOR_NAMES, key=lambda n: sum((a - b) ** 2 for a, b in zip(PALETTE[n], rgb)))


def box_triangles(center, size, color):
    """A box as (positions[3,3], normals[3,3], colour) triangles, counter clockwise from outside."""
    out = []
    half = np.array(size) / 2.0
    for axis in range(3):
        for sign in (-1.0, 1.0):
            normal = np.zeros(3)
            normal[axis] = sign
            u, v = (axis + 1) % 3, (axis + 2) % 3
            corners = []
            for du, dv in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                p = np.array(center, dtype=float)
                p[axis] += sign * half[axis]
                p[u] += du * half[u]
                p[v] += dv * half[v]
                corners.append(p)
            if sign < 0:
                corners.reverse()
            for a, b, c in ((0, 1, 2), (0, 2, 3)):
                out.append((np.array([corners[a], corners[b], corners[c]]), np.array([normal] * 3), color))
    return out


def orient_outward(tris, points):
    """Makes the winding of one solid consistent and outward, in place. Returns the number of bad edges."""
    edges = {}
    for i, t in enumerate(tris):
        for k in range(3):
            a, b = t[k], t[(k + 1) % 3]
            edges.setdefault((min(a, b), max(a, b)), []).append(i)
    seen = [False] * len(tris)
    for seed in range(len(tris)):
        if seen[seed]:
            continue
        seen[seed] = True
        shell, stack = [seed], [seed]
        while stack:
            i = stack.pop()
            t = tris[i]
            for k in range(3):
                a, b = t[k], t[(k + 1) % 3]
                users = edges[(min(a, b), max(a, b))]
                if len(users) != 2:
                    continue
                j = users[0] if users[1] == i else users[1]
                if seen[j]:
                    continue
                other = tris[j]
                # Neighbours must walk their shared edge in opposite directions.
                if any(other[m] == a and other[(m + 1) % 3] == b for m in range(3)):
                    tris[j] = other[::-1]
                seen[j] = True
                shell.append(j)
                stack.append(j)
        origin = np.array(points[tris[seed][0]])
        volume = 0.0
        for i in shell:
            p0, p1, p2 = (np.array(points[n]) - origin for n in tris[i])
            volume += float(np.dot(p0, np.cross(p1, p2)))
        if volume < 0:
            for i in shell:
                tris[i] = tris[i][::-1]
    return sum(1 for users in edges.values() if len(users) != 2)


def tessellate(step_path):
    gmsh.initialize()
    gmsh.option.setNumber("General.Terminal", 0)
    gmsh.option.setNumber("Geometry.OCCImportLabels", 1)
    gmsh.model.occ.importShapes(step_path, highestDimOnly=False)
    gmsh.model.occ.synchronize()
    gmsh.option.setNumber("Mesh.MeshSizeFromCurvature", 9)
    gmsh.option.setNumber("Mesh.MeshSizeMin", 0.7)
    gmsh.option.setNumber("Mesh.MeshSizeMax", 25)
    gmsh.model.mesh.generate(2)

    tags, coords, _ = gmsh.model.mesh.getNodes()
    points = {int(t): coords[3 * i:3 * i + 3] for i, t in enumerate(tags)}
    parts = {p[0]: [] for p in PARTS}
    open_edges = 0

    for _, volume in gmsh.model.getEntities(3):
        name = gmsh.model.getEntityName(3, volume)
        box = gmsh.model.getBoundingBox(3, volume)
        size = [box[i + 3] - box[i] for i in range(3)]
        mid = [(box[i + 3] + box[i]) / 2 for i in range(3)]
        part, color = classify(name, size, mid)
        tris, colors, surfaces = [], [], []
        for _, tag in gmsh.model.getBoundary([(3, volume)], oriented=False):
            surface = abs(tag)
            types, _, node_lists = gmsh.model.mesh.getElements(2, surface)
            face_color = color or nearest_color(gmsh.model.getColor(2, surface)[:3])
            for kind, nodes in zip(types, node_lists):
                if kind != 2:
                    continue
                for t in np.array(nodes, dtype=np.int64).reshape(-1, 3):
                    tris.append([int(n) for n in t])
                    colors.append(face_color)
                    surfaces.append(surface)
        open_edges += orient_outward(tris, points)

        pos = np.array([[points[n] for n in t] for t in tris])
        face = np.cross(pos[:, 1] - pos[:, 0], pos[:, 2] - pos[:, 0])
        # Smooth inside one CAD face, sharp between faces.
        accumulated = {}
        for t, n, surface in zip(tris, face, surfaces):
            for node in t:
                accumulated[(surface, node)] = accumulated.get((surface, node), 0) + n
        triangles = []
        for t, p, c, surface in zip(tris, pos, colors, surfaces):
            normals = np.array([accumulated[(surface, n)] for n in t])
            normals /= np.maximum(np.linalg.norm(normals, axis=1, keepdims=True), 1e-12)
            triangles.append((p, normals, c))
        parts[part].extend(triangles)
    gmsh.finalize()
    print("Open or non manifold edges:", open_edges)

    # The export has no battery: a placeholder 150 mAh LiPo sits in the free area on the main board.
    parts["Battery"] = box_triangles((73.5, -155.0, 1.6 + 4.0), (19.0, 34.0, 8.0), "battery")
    parts["Battery"] += box_triangles((73.5, -155.0, 1.6 + 8.0 + 0.2), (15.0, 22.0, 0.4), "label")
    return parts


def bounds(triangles):
    pts = np.concatenate([t[0] for t in triangles])
    return pts.min(axis=0), pts.max(axis=0)


def write_png(path, image):
    height, width, _ = image.shape
    raw = b"".join(b"\x00" + image[row].tobytes() for row in range(height))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))


def preview(parts, path, width=1400, height=1000):
    forward = np.array([-0.45, 0.62, -0.64])
    forward /= np.linalg.norm(forward)
    right = np.cross(forward, [0, 0, 1])
    right /= np.linalg.norm(right)
    up = np.cross(right, forward)
    basis = np.array([right, up, -forward])
    everything = [t for tris in parts.values() for t in tris]
    pts = np.concatenate([t[0] for t in everything]) @ basis.T
    low, high = pts.min(axis=0), pts.max(axis=0)
    zoom = 0.94 * min(width / (high[0] - low[0]), height / (high[1] - low[1]))
    center = (low + high) / 2
    image = np.full((height, width, 3), 190, dtype=np.uint8)
    depth = np.full((height, width), -1e18)
    light = np.array([0.3, -0.35, 0.88])
    light /= np.linalg.norm(light)
    for pos, normals, color in everything:
        q = pos @ basis.T
        sx = (q[:, 0] - center[0]) * zoom + width / 2
        sy = height / 2 - (q[:, 1] - center[1]) * zoom
        x0, x1 = max(int(sx.min()), 0), min(int(sx.max()) + 1, width - 1)
        y0, y1 = max(int(sy.min()), 0), min(int(sy.max()) + 1, height - 1)
        area = (sx[1] - sx[0]) * (sy[2] - sy[0]) - (sx[2] - sx[0]) * (sy[1] - sy[0])
        if x1 < x0 or y1 < y0 or abs(area) < 1e-9:
            continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
        w1 = ((gx - sx[0]) * (sy[2] - sy[0]) - (sx[2] - sx[0]) * (gy - sy[0])) / area
        w2 = ((sx[1] - sx[0]) * (gy - sy[0]) - (gx - sx[0]) * (sy[1] - sy[0])) / area
        w0 = 1 - w1 - w2
        z = w0 * q[0, 2] + w1 * q[1, 2] + w2 * q[2, 2]
        inside = (w0 >= -1e-6) & (w1 >= -1e-6) & (w2 >= -1e-6) & (z > depth[y0:y1 + 1, x0:x1 + 1])
        shade = 0.45 + 0.65 * max(float(np.dot(normals.mean(axis=0), light)), 0.0)
        rgb = np.clip(np.array(PALETTE[color]) * shade + 12, 0, 255).astype(np.uint8)
        depth[y0:y1 + 1, x0:x1 + 1][inside] = z[inside]
        image[y0:y1 + 1, x0:x1 + 1][inside] = rgb
    write_png(path, image)


def export(parts, out):
    for folder in ("Models", "Textures", "Data"):
        os.makedirs(os.path.join(out, folder), exist_ok=True)

    # One texel block per colour, so every part uses one material and one submesh.
    cell = 8
    texture = np.zeros((cell, cell * len(COLOR_NAMES), 3), dtype=np.uint8)
    for i, name in enumerate(COLOR_NAMES):
        texture[:, i * cell:(i + 1) * cell] = PALETTE[name]
    write_png(os.path.join(out, "Textures", "GruzikPalette.png"), texture)

    all_low = np.min([bounds(t)[0] for t in parts.values()], axis=0)
    all_high = np.max([bounds(t)[1] for t in parts.values()], axis=0)
    origin = np.array([(all_low[0] + all_high[0]) / 2, (all_low[1] + all_high[1]) / 2, all_low[2]])

    layout = []
    for part_id, display, parent in PARTS:
        triangles = parts[part_id]
        if not triangles:
            raise SystemExit("No geometry for " + part_id)
        low, high = bounds(triangles)
        pivot = (low + high) / 2
        lines = ["o " + part_id]
        for color in range(len(COLOR_NAMES)):
            lines.append("vt %.6f 0.5" % ((color + 0.5) / len(COLOR_NAMES)))
        faces, index = [], 1
        for pos, normals, color in triangles:
            uv = COLOR_NAMES.index(color) + 1
            for p, n in zip(pos, normals):
                v = (p - pivot) * SCALE
                lines.append("v %.6f %.6f %.6f" % (-v[0], v[2], v[1]))
                lines.append("vn %.4f %.4f %.4f" % (-n[0], n[2], n[1]))
            faces.append("f " + " ".join("%d/%d/%d" % (index + k, uv, index + k) for k in range(3)))
            index += 3
        with open(os.path.join(out, "Models", part_id + ".obj"), "w", newline="\n") as f:
            f.write("\n".join(lines + faces) + "\n")
        offset = (pivot - origin) * SCALE
        layout.append({"id": part_id, "displayName": display, "parent": parent,
                       "x": round(float(offset[0]), 6), "y": round(float(offset[2]), 6),
                       "z": round(float(offset[1]), 6)})
        print("%-16s %6d triangles, size mm %s" % (part_id, len(triangles), np.round(high - low, 1)))
    with open(os.path.join(out, "Data", "layout.json"), "w", newline="\n") as f:
        json.dump({"parts": layout}, f, indent=2)


if __name__ == "__main__":
    meshes = tessellate(sys.argv[1])
    export(meshes, sys.argv[2])
    if len(sys.argv) > 3:
        preview(meshes, sys.argv[3])
