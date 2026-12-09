"""Verify the shipped ORVEX brand directory and optionally compare a second build."""
import argparse
import hashlib
import math
import re
import struct
import xml.etree.ElementTree as ET
from collections import Counter
from html.parser import HTMLParser
from pathlib import Path

from PIL import Image


BRAND = Path(__file__).resolve().parents[1]
ICO_APP = {16, 20, 24, 32, 40, 48, 64, 128, 256}
DENSITIES = {"mdpi": 1, "hdpi": 1.5, "xhdpi": 2, "xxhdpi": 3, "xxxhdpi": 4}


class Gallery(HTMLParser):
    def __init__(self):
        super().__init__()
        self.links = set()
        self.samples = set()

    def handle_starttag(self, tag, attrs):
        values = dict(attrs)
        ref = values.get("href") or values.get("src")
        if ref and not ref.startswith("#"):
            self.links.add(ref)
        if tag == "img" and values.get("width"):
            self.samples.add((int(values["width"]), int(values["height"])))


def check(test, note):
    if not test:
        raise ValueError(note)


def read_png(path, size=None, transparent=None):
    with Image.open(path) as image:
        check(image.format == "PNG", f"Not a PNG: {path}")
        check(size is None or tuple(size) == image.size, f"Unexpected dimensions: {path}")
        image = image.convert("RGBA")
    if transparent is not None:
        extrema = image.getchannel("A").getextrema()
        expected = (0, 255) if transparent else (255, 255)
        check(extrema == expected, f"Incorrect alpha range {extrema}: {path}")
    return image


def alpha_inside(path, nominal, diameter, circular):
    alpha = read_png(path).getchannel("A")
    scale = alpha.width / nominal
    center = alpha.width / 2
    limit = diameter * scale / 2 + 0.5
    for y in range(alpha.height):
        for x in range(alpha.width):
            if alpha.getpixel((x, y)):
                dx, dy = abs(x + 0.5 - center), abs(y + 0.5 - center)
                distance = math.hypot(dx, dy) if circular else max(dx, dy)
                check(distance <= limit, f"Artwork outside mask-safe area: {path}")


def check_ico(path, expected):
    data = path.read_bytes()
    zero, kind, count = struct.unpack_from("<HHH", data)
    check((zero, kind, count) == (0, 1, len(expected)), f"Invalid ICO directory: {path}")
    next_offset = 6 + 16 * count
    with Image.open(path) as image:
        check({(n, n) for n in expected} == image.ico.sizes(), f"Wrong ICO frame set: {path}")
        for i in range(count):
            w, h, _, _, planes, bpp, size, offset = struct.unpack_from("<BBBBHHII", data, 6 + 16*i)
            w, h = w or 256, h or 256
            check(w == h and w in expected and offset == next_offset and planes == 1 and bpp == 32, str(path))
            next_offset += size
            if w == 256:
                check(data[offset:offset+8] == b"\x89PNG\r\n\x1a\n", str(path))
            else:
                header, width, height = struct.unpack_from("<Iii", data, offset)
                mask_stride = ((w + 31) // 32) * 4
                check((header, width, height, size) == (40, w, h*2, 40+w*h*4+mask_stride*h), str(path))
            frame = image.ico.getimage((w, h)).convert("RGBA")
            check(frame.getchannel("A").getextrema() == (0, 255), f"Invalid frame alpha: {path} at {w}")
    check(next_offset == len(data), f"Invalid ICO length: {path}")


def contrast(a, b):
    def luminance(rgb):
        srgb = [int(rgb[i:i+2], 16)/255 for i in (1, 3, 5)]
        linear = [n/12.92 if n <= .04045 else ((n+.055)/1.055)**2.4 for n in srgb]
        return sum(n*w for n, w in zip(linear, (.2126, .7152, .0722)))
    dark, light = sorted((luminance(a), luminance(b)))
    return (light+.05)/(dark+.05)


def verify(root):
    import json
    manifest = json.loads((root / "ASSET-MANIFEST.json").read_text(encoding="utf-8"))
    files = manifest["files"]
    actual = {p.relative_to(root).as_posix() for p in root.rglob("*")
              if p.is_file() and not {".venv", "__pycache__"}.intersection(p.parts)}
    check(actual == set(files) | {"ASSET-MANIFEST.json"}, "Manifest and package contents differ")

    count = Counter()
    for rel, item in files.items():
        p = root / rel
        data = p.read_bytes()
        count[p.suffix] += 1
        check(len(data) == item["bytes"] and hashlib.sha256(data).hexdigest() == item["sha256"],
              f"Checksum mismatch: {rel}")
        if p.suffix in (".png", ".ico", ".svg", ".xml"):
            check(re.fullmatch(r"[a-z0-9][a-z0-9_-]*\.[a-z]+", p.name), f"Invalid filename: {rel}")
        if p.suffix == ".png":
            read_png(p, item["size"], item["transparent"])
        elif p.suffix in (".svg", ".xml"):
            doc = ET.fromstring(data)
            if p.suffix == ".svg":
                box = doc.attrib["viewBox"]
                check(doc.tag == "{http://www.w3.org/2000/svg}svg" and len(box.split()) == 4
                      and all(float(n) > 0 for n in box.split()[2:]), f"Invalid SVG root or viewBox: {rel}")
                for node in doc.iter():
                    tag = node.tag.split("}")[-1]
                    check(tag in ("svg", "path", "g", "rect", "circle") or
                          (tag == "text" and rel.startswith("source/")), f"Unsupported SVG element: {rel}")
                    check(not any("href" in key or key.startswith("on") for key in node.attrib), str(p))
                    check(not any("url(" in value for value in node.attrib.values()), str(p))
            else:
                check(doc.tag in ("vector", "shape", "adaptive-icon"), str(p))
        elif p.suffix == ".ico":
            expected = ({16, 20, 24, 32, 40, 48} if rel.startswith("windows/tray/") else
                        {16, 32, 48} if rel.startswith("web/") else ICO_APP)
            check(set(item["frames"]) == expected, f"ICO manifest frames: {rel}")
            check_ico(p, expected)

    motifs = ("symbol", "symbol-compact", "wordmark", "logo-horizontal", "logo-stacked", "logo-tagline")
    for name in motifs:
        check((root / f"source/orvex-{name}.svg").is_file(), f"Missing master {name}")
        for theme in ("dark", "light", "monochrome/white", "monochrome/black"):
            check((root / f"svg/{theme}/orvex-{name}.svg").is_file(), f"Missing {theme} {name}")
    for n in (16, 24, 32, 48, 64, 96, 128, 192, 256, 512, 1024):
        read_png(root / f"png/symbol/orvex-symbol-{n}.png", (n, n), True)
    for name in ("logo-horizontal", "logo-stacked", "logo-tagline"):
        for theme in ("dark", "light"):
            p = root / f"png/logo/orvex-{name}-{theme}.png"
            check(read_png(p, transparent=True).width == 1600, str(p))

    for density, multiplier in DENSITIES.items():
        def density_png(path, dp, transparent=True):
            read_png(root / path, (int(dp*multiplier),)*2, transparent)

        for name in ("ic_orvex", "ic_orvex_round"):
            density_png(f"android/launcher/res/mipmap-{density}/{name}.png", 48)
        density_png(f"android/notification/res/drawable-{density}/ic_orvex_notification.png", 24)
        density_png(f"android/splash/preview-density/{density}/ic_orvex_splash.png", 288)
        for layer in ("foreground", "monochrome", "background"):
            rel = f"android/adaptive/preview-density/{density}/ic_orvex_{layer}.png"
            density_png(rel, 108, layer != "background")
            if layer != "background":
                alpha_inside(root / rel, 108, 66, True)
        alpha_inside(root / f"android/splash/preview-density/{density}/ic_orvex_splash.png", 288, 192, True)

    for level in (26, 33):
        for name in ("ic_orvex", "ic_orvex_round"):
            doc = ET.parse(root / f"android/adaptive/res/mipmap-anydpi-v{level}/{name}.xml").getroot()
            check([child.tag for child in doc] ==
                  (["background", "foreground", "monochrome"] if level == 33 else ["background", "foreground"]),
                  f"Incorrect adaptive icon layers: {name} API {level}")
    status_files = [f"windows/tray/orvex-tray-{theme}-{status}-16.png"
                    for theme in ("light", "dark") for status in ("connected", "disconnected", "attention")]
    for rel in status_files:
        read_png(root / rel, (16, 16), True)
    notice = root / "android/notification/res/drawable-xxxhdpi/ic_orvex_notification.png"
    check({pixel[:3] for pixel in read_png(notice).get_flattened_data() if pixel[3]} == {(255, 255, 255)},
          "Notification icon is not a monochrome silhouette")

    store = root / "android/launcher/orvex-play-512.png"
    read_png(store, (512, 512), False)
    check(store.stat().st_size <= 1024*1024, "Android store icon exceeds 1 MiB")
    read_png(root / "web/app-icons/apple-touch-icon.png", (180, 180), False)
    for n in (192, 512):
        read_png(root / f"web/app-icons/orvex-app-{n}.png", (n, n), False)
        p = root / f"web/app-icons/orvex-maskable-{n}.png"
        im = read_png(p, (n, n), False)
        for y in range(n):
            for x in range(n):
                if im.getpixel((x, y))[:3] != (9, 9, 11):
                    check(math.hypot(x+.5-n/2, y+.5-n/2) <= n*.4,
                          f"Web maskable art outside 40% radius: {p}")
    for theme in ("light", "dark"):
        for role in ("header", "nav", "about", "disconnected"):
            check((root / f"web/dashboard/orvex-{role}-{theme}.svg").is_file(), f"Missing dashboard {theme} {role}")
    for slug, size in {"github-social": (1280, 640), "open-graph": (1200, 630), "readme-header": (1280, 384),
                       "presentation-cover": (1920, 1080), "portfolio-thumbnail": (1200, 900)}.items():
        read_png(root / f"social/orvex-{slug}.png", size, False)
    read_png(root / "previews/orvex-brand-preview.png", (1920, 2100), False)
    gallery = Gallery()
    gallery.feed((root / "previews/index.html").read_text(encoding="utf-8"))
    check(gallery.samples == {(n, n) for n in (16, 24, 32, 48, 64, 128)}, "Invalid gallery size comparison")
    check(all((root / "previews" / p).is_file() for p in gallery.links), "Broken offline gallery link")
    for rel in files:
        if rel != "previews/index.html":
            check("../" + rel in gallery.links, f"Missing gallery entry: {rel}")

    for bg in ("#09090B", "#141417", "#18181B", "#FAFAFA"):
        result = contrast("#3B82F6", bg)
        check(result >= 3, f"Insufficient symbol contrast on {bg}")
        foreground = "#71717A" if bg == "#FAFAFA" else "#A1A1AA"
        check(contrast(foreground, bg) >= 4.5, f"Insufficient supporting text contrast on {bg}")
        print(f"Contrast on {bg}: X {result:.2f}:1, supporting text {contrast(foreground, bg):.2f}:1")
    print(f"Verified {len(actual)} files: {count['.svg']} SVG, {count['.png']} PNG, "
          f"{count['.ico']} ICO, {count['.xml']} Android XML")
    return files


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=BRAND)
    parser.add_argument("--compare", type=Path, help="Compare with a second build")
    args = parser.parse_args()
    try:
        files = verify(args.root)
        if args.compare:
            check(files == verify(args.compare), "Second build has different files or digests")
            check((args.root / "ASSET-MANIFEST.json").read_bytes() ==
                  (args.compare / "ASSET-MANIFEST.json").read_bytes(), "Second manifest differs")
            print("Two independent builds match byte for byte")
    except (OSError, ValueError, KeyError) as error:
        parser.exit(1, f"ORVEX validation failed: {error}\n")


if __name__ == "__main__":
    main()

