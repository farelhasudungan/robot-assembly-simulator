"""Turns the tile pages of Assets/Tiles/linefollowtiles.pdf into one texture per tile.

Page N of the PDF is tile type N. Each texture is the 200 x 200 mm square inside the dashed cut lines,
with the printing aids (corner triangles, tile label, cut lines) painted out.
Only the tiles the game offers are written: 2 (straight), 3 (curve), 11 (blank)
and 14 (sharp corner).

Usage: python Tools/extract_track_tiles.py   (needs: pip install pypdfium2 pillow)
"""
from pathlib import Path

import pypdfium2 as pdfium
from PIL import ImageDraw

ROOT = Path(__file__).resolve().parent.parent
PDF = ROOT / "Assets/Tiles/linefollowtiles.pdf"
OUT = ROOT / "Assets/Tiles/Textures"

TILE_MM = 200.0
SIZE = 512
SUPERSAMPLE = 2
TILES = (2, 3, 11, 14)  # keep in step with LineTrackBuilder.TileTypes
MM_PER_POINT = 25.4 / 72.0


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    pdf = pdfium.PdfDocument(str(PDF))
    work = SIZE * SUPERSAMPLE
    scale = work / (TILE_MM / MM_PER_POINT)  # pixels per PDF point
    # Left and top edge of the cut square on the page, in PDF points: a 200 mm square centred across
    # the A4 width, starting at the top cut line.
    page_width = pdf[1].get_width()
    left = (page_width - TILE_MM / MM_PER_POINT) / 2
    top = 22 * page_width / 924  # the cut line sits 22 px down in a 924 px wide render

    count = 0
    for number in TILES:
        page = pdf[number - 1].render(scale=scale).to_pil().convert("RGB")
        x, y = round(left * scale), round(top * scale)
        tile = page.crop((x, y, x + work, y + work))

        draw = ImageDraw.Draw(tile)
        mm = work / TILE_MM
        corner = 21.0 * mm
        for cx in (0, work - corner):
            for cy in (0, work - corner):
                draw.rectangle((cx, cy, cx + corner, cy + corner), fill="white")
        draw.rectangle((24 * mm, 3 * mm, 66 * mm, 17 * mm), fill="white")  # "Tile Type # N"
        clear_cut_lines(tile, round(1.0 * mm))

        tile.resize((SIZE, SIZE)).save(OUT / f"Tile_{number:02d}.png")
        count += 1
    print(f"Wrote {count} tiles to {OUT}")


def clear_cut_lines(tile, width):
    """Replaces the cut lines on the edges with the pixels just inside them, so that track which
    reaches an edge stays unbroken even where the dashes are printed over it."""
    size = tile.width
    inner = size - 2 * width
    for edge, source, target in (
        ((0, width, size, width + 1), (size, width), (0, 0)),
        ((0, size - width - 1, size, size - width), (size, width), (0, size - width)),
        ((width, 0, width + 1, size), (width, size), (0, 0)),
        ((size - width - 1, 0, size - width, size), (width, size), (size - width, 0)),
    ):
        tile.paste(tile.crop(edge).resize(source), target)


if __name__ == "__main__":
    main()
