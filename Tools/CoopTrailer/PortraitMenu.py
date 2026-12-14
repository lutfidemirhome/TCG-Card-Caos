"""Reflow the recorded two-page character album into the game's single-page artwork.

Run from the project root. Optional frame numbers select a subset in either mode.
    python Tools/CoopTrailer/PortraitMenu.py         # phoneMenu, 4:4:4, quality 98
    python Tools/CoopTrailer/PortraitMenu.py --420   # phoneMenu420, 4:2:0, quality 99
The second export matches Unity's JPEG encoding for a continuous FFmpeg input.
"""
from functools import lru_cache
from concurrent.futures import ThreadPoolExecutor
from argparse import ArgumentParser
from pathlib import Path

from PIL import Image, ImageDraw, ImageEnhance, ImageFilter, ImageOps


LAB = Path("Library/CoopTrailer")
RAW = LAB / "wardrobeQHD"
LANCZOS = Image.Resampling.LANCZOS


def blank_page():
    bg = Image.open("Assets/UI/MainMenu/Art/ana_menu_bg.png").convert("RGB")
    bg = ImageOps.fit(bg, (1080, 1920), LANCZOS).filter(ImageFilter.GaussianBlur(5))
    bg = ImageEnhance.Brightness(bg).enhance(.42)
    # Stretch only the blank centre of the leather. Preserve border width,
    # title shape, stars, and the curved bottom lip of the original art.
    art = Image.open("Assets/Resources/UI/CoopAlbum/RoomBrowser.png").convert("RGBA")
    art = art.resize((1056, 766), LANCZOS)
    page = Image.new("RGBA", (1056, 1818))
    page.paste(art.crop((0, 0, 1056, 194)))
    strip = art.crop((0, 194, 1056, 520))
    for y in range(194, 1572, strip.height):
        page.paste(strip, (0, y))
        strip = ImageOps.flip(strip)
    page.paste(art.crop((0, 520, 1056, 766)), (0, 1572))
    bg.paste(page, (12, 54), page)
    return bg


def put(dst, src, crop, x, y, width, radius=10, blur=2, text=False):
    layer = src.crop(crop)
    w, h = layer.size
    if text:
        # Opaque white letter centres and the original black outline.
        soft = layer.getchannel("R").point(lambda r: 255 if r>168 else 0)
        soft = soft.filter(ImageFilter.MaxFilter(15 if w>300 else 9)).filter(ImageFilter.GaussianBlur(1.2))
    else:
        soft = Image.new("L", layer.size)
        ImageDraw.Draw(soft).rounded_rectangle((1, 1, w-2, h-2), radius, fill=255)
        soft = soft.filter(ImageFilter.GaussianBlur(blur))
    size = width, round(h * width / w)
    layer = layer.resize(size, LANCZOS)
    dst.paste(layer, (x-width//2, y-size[1]//2), soft.resize(size, LANCZOS))


@lru_cache(None)
def page(editing):
    out = plain.copy()
    with Image.open(RAW/("fit_0168.jpg" if editing else "fit_0096.jpg")) as still:
        put(out, still, (1080, 135, 1480, 224), 540, 126, 350, text=True)
        put(out, still, (1020, 232, 1540, 307), 540, 193, 420, 35, 1.1)
        put(out, still, (532, 1178, 1133, 1287), 315, 1762, 421, 43)
        put(out, still, (1423, 1178, 2024, 1287), 765, 1762, 421, 43)
        if editing:
            put(out, still, (548, 1004, 1116, 1096), 540, 913, 489, 38, 1)
        else:
            arrow = Image.open("Assets/Resources/UI/Wardrobe/RotateHorizontal.png").convert("RGBA")
            arrow = arrow.crop(arrow.getbbox())
            out.paste(arrow, (540-arrow.width//2, 1271-arrow.height//2), arrow)
            put(out, still, (1377, 741, 2068, 878), 540, 1561, 744, 56)
    return out


def portrait(n):
    editing = n >= 140
    out = page(editing).copy()
    with Image.open(RAW/f"fit_{n:04d}.jpg") as src:
        if editing:
            put(out, src, (559, 306, 1105, 1006), 540, 549, 480, 58, 1)
            for x, cx in ((1329, 323), (1724, 757)):
                for y, cy in ((337, 1023), (436, 1131)):
                    put(out, src, (x, y, x+385, y+92), cx, cy, 422, 40, 1)
            # The fifth pair of arrows appears only in the face/hair category.
            rows = 5 if src.getpixel((1400, 923))[1]>100 else 4
            for i in range(rows):
                cy = 589 + i*86
                dy = round(1423+(i-(rows-1)*.5)*(92 if rows==5 else 109))
                put(out, src, (1367, cy-39, 1477, cy+39), 201, dy, 123, 27, 1)
                put(out, src, (1969, cy-39, 2079, cy+39), 879, dy, 123, 27, 1)
                put(out, src, (1575, cy-40, 1871, cy+40), 540, dy,
                    335 if rows==5 else 362, text=True)
        else:
            put(out, src, (559, 306, 1105, 1006), 540, 733, 758, 58, 1)
            put(out, src, (1340, 524, 2106, 677), 540, 1401, 844, 45, 6)
    out.save(OUT/f"fit_{n:04d}.jpg", quality=quality, subsampling=subsampling)


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("--420", dest="use_420", action="store_true",
                        help="Encode for a single JPEG stream with the Unity shots")
    parser.add_argument("frames", nargs="*", type=int)
    args = parser.parse_args()
    OUT = LAB / ("phoneMenu420" if args.use_420 else "phoneMenu")
    quality, subsampling = (99, 2) if args.use_420 else (98, 0)
    OUT.mkdir(exist_ok=True)
    plain = blank_page()
    page(False)
    page(True)
    frames = args.frames or range(21,321)
    with ThreadPoolExecutor(max_workers=4) as pool:
        list(pool.map(portrait, frames))
    print(len(frames), "vertical character menu frames")
