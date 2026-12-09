"""Build the ORVEX distribution assets from the local SVG masters and font files."""
from __future__ import annotations

import argparse
import base64
import hashlib
import html
import io
import json
import struct
import sys
import xml.etree.ElementTree as ET
from functools import lru_cache
from pathlib import Path

from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.ttLib import TTFont
from PIL import Image
from resvg_py import svg_to_bytes


ROOT = Path(__file__).resolve().parents[1]
FONT_DIR = ROOT / "source" / "fonts"
NS = "http://www.w3.org/2000/svg"
ANDROID = "http://schemas.android.com/apk/res/android"
MOTIFS = ("symbol", "symbol-compact", "wordmark", "logo-horizontal", "logo-stacked", "logo-tagline")
PALETTE = {
    "Background": "#09090B", "Surface": "#141417", "Elevated surface": "#18181B",
    "Border": "#27272A", "Primary text": "#FAFAFA", "Secondary text": "#A1A1AA",
    "Muted text": "#71717A", "Brand accent": "#3B82F6",
}
BG, SURFACE, ELEVATED, BORDER, WHITE, SECONDARY, MUTED, BLUE = PALETTE.values()
TAGLINE = "Your desktop. Under control."
DARK = (WHITE, BLUE, SECONDARY)
LIGHT = (BG, BLUE, MUTED)
MONO_WHITE = (WHITE,) * 3
MONO_BLACK = (BG,) * 3
NOTIFICATION_WHITE = ("#FFFFFF",) * 3
TONES = dict(zip(DARK, range(3)))
WEIGHTS = {400: "Regular", 500: "Medium", 700: "Bold"}
SYMBOL_SIZES = (16, 24, 32, 48, 64, 96, 128, 192, 256, 512, 1024)
ICO_SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)
TRAY_SIZES = (16, 20, 24, 32, 40, 48)
DENSITIES = {"mdpi": 1, "hdpi": 1.5, "xhdpi": 2, "xxhdpi": 3, "xxxhdpi": 4}
SOCIAL = {
    "github-social": (1280, 640), "open-graph": (1200, 630), "readme-header": (1280, 384),
    "presentation-cover": (1920, 1080), "portfolio-thumbnail": (1200, 900),
}
CAT = {
    "source": "Editable masters", "svg": "Distribution SVGs", "png": "Raster exports",
    "android": "Android", "windows": "Windows", "web": "Web and dashboard",
    "social": "Repository and promotional graphics", "previews": "Brand preview",
    "tools": "Generation and validation", "docs": "Documentation",
}


def number(n):
    return f"{n:.5f}".rstrip("0").rstrip(".") or "0"


def svg(w, h, body):
    return f'<svg xmlns="{NS}" viewBox="0 0 {w} {h}">\n{body}\n</svg>\n'


def rect(x, y, w, h, fill, radius=0, stroke=None):
    rounding = f' rx="{radius}"' if radius else ""
    edge = f' stroke="{stroke}"' if stroke else ""
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" fill="{fill}"{rounding}{edge}/>'


def circle(x, y, r, fill, stroke=None, width=None):
    edge = f' stroke="{stroke}" stroke-width="{width}"' if stroke else ""
    return f'<circle cx="{x}" cy="{y}" r="{r}" fill="{fill}"{edge}/>'


def place(body, x, y, scale):
    return f'<g transform="translate({number(x)} {number(y)}) scale({number(scale)})">{body}</g>'


@lru_cache
def font(weight):
    return TTFont(FONT_DIR / f"JetBrainsMono-{WEIGHTS[weight]}.ttf")


@lru_cache
def glyph(weight, character):
    face = font(weight)
    name = face.getBestCmap()[ord(character)]
    glyphs = face.getGlyphSet()
    pen = SVGPathPen(glyphs)
    glyphs[name].draw(pen)
    return pen.getCommands(), face["hmtx"][name][0]


def lettering(word, x, baseline, size, colour, weight=400, track=0, anchor="start"):
    scale = size / font(weight)["head"].unitsPerEm
    metrics = [glyph(weight, char) for char in word]
    advance = sum(width * scale + track for _, width in metrics)
    x -= {"start": 0, "middle": advance / 2, "end": advance}[anchor]
    paths = []
    for path, width in metrics:
        if path:
            transform = f"translate({number(x)} {number(baseline)}) scale({number(scale)} {number(-scale)})"
            paths.append(f'<path d="{path}" transform="{transform}"/>')
        x += width * scale + track
    return f'<g fill="{colour}">{"".join(paths)}</g>'


@lru_cache
def master(name):
    return ET.parse(ROOT / "source" / f"orvex-{name}.svg").getroot()


def outline(node, colours):
    tag = node.tag.removeprefix(f"{{{NS}}}")
    attrs = node.attrib.copy()
    if "fill" in attrs:
        attrs["fill"] = colours[TONES[attrs["fill"]]]
    if tag == "text":
        return lettering(node.text, float(attrs["x"]), float(attrs["y"]),
                         float(attrs["font-size"]), attrs["fill"], int(attrs["font-weight"]),
                         float(attrs["letter-spacing"]), attrs["text-anchor"])
    props = " ".join(f'{key}="{html.escape(value, quote=True)}"' for key, value in attrs.items())
    if tag == "g":
        return f'<g {props}>{"".join(outline(child, colours) for child in node)}</g>'
    if tag == "path":
        return f"<path {props}/>"
    raise ValueError(f"Unsupported SVG master node: {tag}")


def motif(name, colours=DARK):
    return "".join(outline(node, colours) for node in master(name))


def master_size(name):
    return tuple(map(int, master(name).attrib["viewBox"].split()[2:]))


def visual(name, colours=DARK):
    return svg(*master_size(name), motif(name, colours))


def mark(x, y, width, colours=DARK, compact=False):
    key = "symbol-compact" if compact else "symbol"
    scale = width / 120
    return place(motif(key, colours), x - 60 * scale, y - 50 * scale, scale)


def square(size, body):
    return svg(size, size, body)


def centered_mark(size, width, colours=DARK):
    return mark(size / 2, size / 2, width, colours, size <= 24)


def app_icon(size, shape="tile", maskable=False):
    centre = size / 2
    if shape == "round":
        base = circle(centre, centre, centre - 0.5, BG)
        width = size * .82
    elif shape == "full":
        base = rect(0, 0, size, size, BG)
        width = size * (.75 if maskable else .86)
    else:
        inset = 0 if size <= 32 else round(size / 32)
        side = size - 2 * inset
        base = rect(inset, inset, side, side, BG, max(2, round(size * .20)))
        width = size - 2 if size <= 24 else size * .87
    return square(size, base + centered_mark(size, width))


def tray(size, theme, status=None):
    colours = {"dark": MONO_WHITE, "light": MONO_BLACK, "color": DARK}[theme]
    width = size - (1 if size <= 24 else 2)
    if status is None:
        return square(size, centered_mark(size, width, colours))
    # Shift the full mark up by one reference pixel. The badge occupies empty lower-right space.
    scale = size / 16
    body = mark(8.0 * scale, 7.0 * scale, 15 * scale, colours, size <= 24)
    plate = BG if theme == "dark" else WHITE
    xs, ys, rs = 13.35 * scale, 13.25 * scale, 1.5 * scale
    if status == "connected":
        indicator = circle(xs, ys, rs, "#4ADE80" if theme == "dark" else "#166534", plate, .65 * scale)
    elif status == "disconnected":
        ink = SECONDARY if theme == "dark" else "#52525B"
        indicator = circle(xs, ys, rs, plate, ink, .78 * scale)
    else:
        ink = "#FBBF24" if theme == "dark" else "#92400E"
        points = f"{number(xs)} {number(ys-rs*1.35)} L{number(xs+rs*1.32)} {number(ys+rs)} L{number(xs-rs*1.32)} {number(ys+rs)} Z"
        indicator = f'<path d="M{points}" fill="{ink}" stroke="{plate}" stroke-width="{number(.55*scale)}" stroke-linejoin="round"/>'
    return square(size, body + indicator)


@lru_cache(maxsize=180)
def raster(vector, width=None):
    return svg_to_bytes(svg_string=vector, width=width, skip_system_fonts=True)


def open_png(data):
    return Image.open(io.BytesIO(data)).convert("RGBA")


def dib_icon(data):
    image = open_png(data)
    width, height = image.size
    flipped = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    stride = ((width + 31) // 32) * 4
    mask = bytearray(stride * height)
    pixels = flipped.getchannel("A").tobytes()
    for i, alpha in enumerate(pixels):
        if alpha == 0:
            row, col = divmod(i, width)
            mask[row * stride + col // 8] |= 128 >> (col % 8)
    bgra = flipped.tobytes("raw", "BGRA")
    header = struct.pack("<IiiHHIIiiII", 40, width, height * 2, 1, 32, 0, len(bgra), 0, 0, 0, 0)
    return header + bgra + mask


def ico(frames):
    offset = 6 + 16 * len(frames)
    entries, contents = [], []
    for size, data in frames.items():
        native = data if size == 256 else dib_icon(data)
        dimension = size % 256
        entries.append(struct.pack("<BBBBHHII", dimension, dimension, 0, 0, 1, 32, len(native), offset))
        offset += len(native)
        contents.append(native)
    return struct.pack("<HHH", 0, 1, len(frames)) + b"".join(entries + contents)


def android_vector(size, width, colours=DARK, compact=False):
    scale = width / 120
    x, y = size / 2 - 60 * scale, size / 2 - 50 * scale
    source = master("symbol-compact" if compact else "symbol")
    paths = "\n".join(f'        <path android:fillColor="{colours[TONES[node.attrib["fill"]]]}" '
                      f'android:pathData="{node.attrib["d"]}"/>' for node in source)
    return f'''<vector xmlns:android="{ANDROID}"
    android:width="{size}dp" android:height="{size}dp"
    android:viewportWidth="{size}" android:viewportHeight="{size}">
    <group android:scaleX="{number(scale)}" android:scaleY="{number(scale)}"
        android:translateX="{number(x)}" android:translateY="{number(y)}">
{paths}
    </group>
</vector>
'''


def adaptive_xml(monochrome):
    elements = [
        '    <background android:drawable="@drawable/ic_orvex_background"/>',
        '    <foreground android:drawable="@drawable/ic_orvex_foreground"/>',
    ]
    if monochrome:
        elements.append('    <monochrome android:drawable="@drawable/ic_orvex_monochrome"/>')
    layers = "\n".join(elements)
    return f'<adaptive-icon xmlns:android="{ANDROID}">\n{layers}\n</adaptive-icon>\n'


def social_graphic(name, w, h):
    # The portfolio crop is vertical within the composition. The other formats use an editorial split.
    compact = name == "portfolio-thumbnail"
    margin = round(w * .075)
    text_x = margin
    accent = BLUE
    border_y = h - round(h * .14)
    objects = [rect(0, 0, w, h, BG), rect(margin, border_y, w - 2*margin, 1, BORDER),
               rect(margin, border_y, round(w * .045), 2, accent)]
    if compact:
        logo_width = round(w * .39)
        objects += [
            mark(margin + logo_width/2, h*.29, logo_width),
            lettering("ORVEX", text_x, h*.65, w*.123, WHITE, 700, w*.005),
            lettering(TAGLINE, text_x+3, h*.73, w*.025, SECONDARY, 500),
        ]
    else:
        scale = .078 if name == "readme-header" else .087
        objects += [
            lettering("ORVEX", text_x, h*.52, w*scale, WHITE, 700, w*.0035),
            lettering(TAGLINE, text_x+3, h*.52+min(h*.15, w*.052), w*.022, SECONDARY, 500),
            rect(round(w*.566), round(h*.23), 1, round(h*.47), BORDER),
            mark(w*.765, h*.465, min(w*.27, h*.62)),
        ]
    return svg(w, h, "".join(objects))


def nested(name, x, y, w, colours=DARK):
    return place(motif(name, colours), x, y, w / master_size(name)[0])


def preview_graphic():
    w, h = 1920, 2100
    body = [rect(0, 0, w, h, BG)]
    add = body.append

    def label(value, x, y, color=SECONDARY, size=21):
        add(lettering(value, x, y, size, color, 500))

    def panel(x, y, width, height, fill=SURFACE):
        add(rect(x, y, width, height, fill, 16, BORDER))

    label("ORVEX / VISUAL IDENTITY", 72, 81, BLUE, 24)
    label("BRAND ASSETS", 1630, 81, SECONDARY, 22)
    add(rect(72, 112, 1776, 1, BORDER))
    panel(72, 146, 1172, 368)
    panel(1272, 146, 576, 368)
    label("Primary lockup", 112, 197)
    label("Monogram", 1312, 197)
    add(nested("logo-tagline", 155, 221, 1000))
    add(mark(1560, 349, 340))

    for x, title, name, ink, base, width in [
        (72, "Horizontal / light", "logo-horizontal", LIGHT, WHITE, 474),
        (672, "Stacked / dark", "logo-stacked", DARK, SURFACE, 229),
        (1272, "Monochrome", "symbol", MONO_WHITE, SURFACE, 160),
    ]:
        panel(x, 546, 576, 294, base)
        label(title, x+40, 596, "#52525B" if base == WHITE else SECONDARY)
        if title == "Monochrome":
            add(rect(x+38, 622, 236, 178, BG, 10, BORDER))
            add(rect(x+302, 622, 236, 178, WHITE, 10))
            add(mark(x+156, 711, width, ink))
            add(mark(x+420, 711, width, MONO_BLACK))
        else:
            my = {"logo-horizontal": 640, "logo-stacked": 608}[name]
            add(nested(name, x+(576-width)/2, my, width, ink))

    panel(72, 872, 724, 306)
    panel(824, 872, 1024, 306)
    label("Application icons", 112, 924)
    add(circle(261, 1024, 72, BG, BORDER, 1))
    add(mark(261, 1024, 117))
    add(rect(522, 952, 144, 144, BG, 30, BORDER))
    add(mark(594, 1024, 125))
    label("Android", 215, 1143)
    label("Windows", 548, 1143)
    label("System tray / light & dark", 864, 924)
    for i, (state, display) in enumerate((("connected", "Connected"), ("disconnected", "Disconnected"), ("attention", "Attention"))):
        x = 864 + i*320
        for j, theme in enumerate(("dark", "light")):
            base = BG if theme == "dark" else WHITE
            add(rect(x+106*j, 955, 92, 130, base, 10, BORDER))
            graphic = tray(48, theme, state).split("\n")[1]
            add(place(graphic, x+22+106*j, 997, 1.0))
        label(display, x, 1143)

    panel(72, 1210, 1150, 330)
    panel(1250, 1210, 598, 330)
    label("Palette", 112, 1264)
    for i, (name, value) in enumerate(PALETTE.items()):
        x, y = 112+(i%4)*272, 1293+(i//4)*105
        add(rect(x, y, 246, 40, value, 4, BORDER))
        label(name, x, y+64, WHITE, 17)
        label(value, x+174, y+64, SECONDARY, 15)
    label("Typography", 1290, 1264)
    add(lettering("JetBrains Mono", 1290, 1370, 52, WHITE, 700))
    label("Bold / wordmark", 1290, 1420)
    label("Medium / labels", 1290, 1458)
    add(lettering("Regular / supporting text", 1290, 1496, 21, SECONDARY))

    panel(72, 1572, 650, 446)
    panel(750, 1572, 1098, 446)
    label("Actual pixel size at 100%", 112, 1624)
    for i, size in enumerate((16, 24, 32, 48, 64, 128)):
        x = [142, 210, 282, 362, 454, 603][i]
        add(centered_mark_at(x, 1742, size))
        add(lettering(f"{size}px", x, 1850, 17, SECONDARY, 500, anchor="middle"))
    label("Compact drawing at 16–24 px", 112, 1952)

    label("Social previews", 790, 1624)
    for x, key, title in [(790, "github-social", "GitHub"), (1305, "open-graph", "Open Graph")]:
        sw, sh = SOCIAL[key]
        thumb = 485 / sw
        add(place(social_graphic(key, sw, sh).split("\n")[1], x, 1670, thumb))
        add(rect(x, 1670, 485, sh*thumb, "none", 0, BORDER))
        label(title, x, 1970)
    return svg(w, h, "".join(body))


def centered_mark_at(x, y, size):
    return mark(x, y, size - (1 if size <= 24 else 3), DARK, size <= 24)


class Export:
    def __init__(self, path):
        self.root = path
        self.files = {}

    def put(self, rel, data, **info):
        path = self.root / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        if isinstance(data, str):
            data = data.encode("utf-8")
        path.write_bytes(data)
        category = rel.split("/")[0]
        self.files[rel] = {
            "category": category if category in CAT else "docs",
            "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest(), **info,
        }

    def png(self, path, vector, width=None, alpha=None, **info):
        data = raster(vector, width)
        image = open_png(data)
        actual_alpha = image.getchannel("A").getextrema()[0] < 255
        if alpha is not None and actual_alpha != alpha:
            raise ValueError(f"Unexpected transparency in {path}")
        self.put(path, data, size=list(image.size), transparent=actual_alpha, **info)
        return data

    def vector(self, path, vector, **info):
        root = ET.fromstring(vector)
        self.put(path, vector, viewBox=root.attrib["viewBox"], **info)

    def inputs(self):
        for path in sorted([*(ROOT / "source").rglob("*"), *(ROOT / "tools").glob("*"),
                            ROOT / "BRAND-GUIDELINES.md", ROOT / "LICENSES.md"]):
            if path.is_file() and path.suffix not in (".pyc",):
                rel = path.relative_to(ROOT).as_posix()
                self.put(rel, path.read_bytes())


def export_logos(out):
    for theme, colours in (("dark", DARK), ("light", LIGHT),
                           ("monochrome/white", MONO_WHITE), ("monochrome/black", MONO_BLACK)):
        for name in MOTIFS:
            out.vector(f"svg/{theme}/orvex-{name}.svg", visual(name, colours))
    for size in SYMBOL_SIZES:
        out.png(f"png/symbol/orvex-symbol-{size}.png",
                square(size, centered_mark(size, size-(1 if size <= 24 else 3))), alpha=True)
    for theme, colours in (("dark", DARK), ("light", LIGHT)):
        for name in ("logo-horizontal", "logo-stacked", "logo-tagline"):
            out.png(f"png/logo/orvex-{name}-{theme}.png", visual(name, colours), 1600, alpha=True)


def export_android(out):
    for drawable, colours in (("foreground", DARK), ("monochrome", MONO_WHITE)):
        out.put(f"android/adaptive/res/drawable/ic_orvex_{drawable}.xml",
                android_vector(108, 62, colours), canvasDp=108, safeZoneDp=66)
    out.put("android/adaptive/res/drawable/ic_orvex_background.xml",
            f'<shape xmlns:android="{ANDROID}" android:shape="rectangle">\n'
            f'    <solid android:color="{BG}"/>\n</shape>\n')
    for api in (26, 33):
        for suffix in ("", "_round"):
            out.put(f"android/adaptive/res/mipmap-anydpi-v{api}/ic_orvex{suffix}.xml", adaptive_xml(api == 33))
    out.put("android/notification/res/drawable-anydpi-v21/ic_orvex_notification.xml",
            android_vector(24, 21, NOTIFICATION_WHITE, True), canvasDp=24)
    out.put("android/splash/res/drawable/ic_orvex_splash.xml",
            android_vector(288, 180), canvasDp=288, safeCircleDp=192)
    for density, multiplier in DENSITIES.items():
        canvas = int(108*multiplier)
        for layer, vector in {
            "foreground": square(108, centered_mark(108, 62)),
            "background": square(108, rect(0, 0, 108, 108, BG)),
            "monochrome": square(108, centered_mark(108, 62, MONO_WHITE)),
        }.items():
            out.png(f"android/adaptive/preview-density/{density}/ic_orvex_{layer}.png",
                    vector, canvas, alpha=layer != "background", canvasDp=108, safeZoneDp=66)
        size = int(48*multiplier)
        base = f"android/launcher/res/mipmap-{density}"
        out.png(f"{base}/ic_orvex.png", app_icon(size), alpha=True, canvasDp=48)
        out.png(f"{base}/ic_orvex_round.png", app_icon(size, "round"), alpha=True, canvasDp=48)
        notification = square(24, centered_mark(24, 21, NOTIFICATION_WHITE))
        out.png(f"android/notification/res/drawable-{density}/ic_orvex_notification.png",
                notification, int(24*multiplier), alpha=True, canvasDp=24)
        splash = square(288, centered_mark(288, 180))
        out.png(f"android/splash/preview-density/{density}/ic_orvex_splash.png",
                splash, int(288*multiplier), alpha=True, canvasDp=288, safeCircleDp=192)
    out.png("android/launcher/orvex-play-512.png", app_icon(512, "full"), alpha=False)


def export_windows(out):
    frames = {size: raster(app_icon(size)) for size in ICO_SIZES}
    binary = ico(frames)
    for path in ("orvex.ico", "orvex-executable.ico", "orvex-shortcut.ico", "installer/orvex-installer.ico"):
        out.put(f"windows/{path}", binary, frames=list(frames))
    out.png("windows/orvex-app-256.png", app_icon(256), alpha=True)
    out.png("windows/orvex-app-16.png", app_icon(16), alpha=True)
    for theme, name in (("dark", "dark"), ("light", "light"), ("dark", "monochrome"), ("color", "color")):
        variants = (None,) if name in ("monochrome", "color") else (None, "connected", "disconnected", "attention")
        for status in variants:
            base = f"windows/tray/orvex-tray-{name}" + (f"-{status}" if status else "")
            frames = {size: raster(tray(size, theme, status)) for size in TRAY_SIZES}
            out.put(base + ".ico", ico(frames), frames=list(frames))
            out.vector(base + ".svg", tray(32, theme, status))
            for size in (16, 20, 24, 32):
                out.png(f"{base}-{size}.png", tray(size, theme, status), alpha=True)


def export_web(out):
    path = "web/favicon"
    out.vector(f"{path}/orvex-favicon.svg", app_icon(32))
    frames = {}
    for size in (16, 32, 48):
        data = raster(app_icon(size))
        frames[size] = data
        out.png(f"{path}/orvex-favicon-{size}.png", app_icon(size), alpha=True)
    out.put(f"{path}/favicon.ico", ico(frames), frames=list(frames))
    path = "web/app-icons"
    out.png(f"{path}/apple-touch-icon.png", app_icon(180, "full"), alpha=False)
    for size in (192, 512):
        out.png(f"{path}/orvex-app-{size}.png", app_icon(size, "full"), alpha=False, purpose="any")
        out.png(f"{path}/orvex-maskable-{size}.png", app_icon(size, "full", maskable=True),
                alpha=False, purpose="maskable", safeRadiusFraction=0.4)
    for theme, colours in (("dark", DARK), ("light", LIGHT)):
        for role, name in (("header", "logo-horizontal"), ("nav", "symbol-compact"),
                           ("about", "logo-tagline"), ("disconnected", "logo-stacked")):
            ink = (colours[2],)*3 if role == "disconnected" else colours
            if role == "header":
                header = mark(17, 12, 30, ink, True)
                header += lettering("ORVEX", 37, 17.8, 16, ink[0], 700, .7)
                artwork = svg(92, 24, header)
            else:
                artwork = visual(name, ink)
            out.vector(f"web/dashboard/orvex-{role}-{theme}.svg", artwork)


def gallery(files):
    tiles = {
        "dark": ("Dark", "logo-tagline", BG),
        "light": ("Light", "logo-tagline", WHITE),
        "monochrome/white": ("Monochrome white", "logo-horizontal", BG),
        "monochrome/black": ("Monochrome black", "logo-horizontal", WHITE),
    }
    heroes = "".join(
        f'<figure><div class="sample" style="background:{base}">'
        f'<img alt="{label} ORVEX lockup" src="../svg/{theme}/orvex-{name}.svg"></div>'
        f'<figcaption>{label}</figcaption></figure>'
        for theme, (label, name, base) in tiles.items()
    )
    sizes = "".join(
        f'<figure><div class="tile"><img alt="{n} pixel symbol" src="../png/symbol/orvex-symbol-{n}.png" '
        f'width="{n}" height="{n}"></div><figcaption>{n} px</figcaption></figure>'
        for n in (16, 24, 32, 48, 64, 128)
    )
    nav = "".join(f'<a href="#{key}">{label}</a>' for key, label in CAT.items())
    inventory = []
    for key, label in CAT.items():
        cards = []
        subset = sorted((p, meta) for p, meta in files.items() if meta["category"] == key)
        for path, meta in subset:
            ref = "../" + html.escape(path, quote=True)
            basename = Path(path).name
            name = html.escape(basename)
            dims = ""
            is_image = Path(path).suffix in (".svg", ".png", ".ico")
            light = "/light/" in path or "/black/" in path or "-light" in basename
            if "size" in meta:
                w, h = meta["size"]
                dims = f"{w} × {h} px"
            elif "frames" in meta:
                dims = ", ".join(map(str, meta["frames"])) + " px"
            elif "viewBox" in meta:
                dims = "viewBox " + meta["viewBox"]
            if is_image:
                backdrop = WHITE if light else BG
                preview = (f'<div class="asset-image" style="background:{backdrop}">'
                           f'<img src="{ref}" alt="" loading="lazy"></div>')
            else:
                preview = ""
            cards.append(f'<a class="asset" href="{ref}">{preview}<strong>{name}</strong>'
                         f'<small>{html.escape(path)}</small><span>{dims}</span></a>')
        if key == "docs":
            cards.append('<a class="asset" href="../ASSET-MANIFEST.json"><strong>ASSET-MANIFEST.json</strong></a>')
        if key == "previews":
            cards.append('<a class="asset" href="index.html"><strong>Offline gallery</strong></a>')
        inventory.append(f'<section id="{key}"><h2>{label}</h2><div class="assets">{"".join(cards)}</div></section>')
    template = '''<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>ORVEX / Brand gallery</title>
<style>
@font-face{font-family:JetBrains;src:url("data:font/ttf;base64,{regular}")} 
@font-face{font-family:JetBrains;src:url("data:font/ttf;base64,{bold}");font-weight:700}
:root{color-scheme:dark;font:14px/1.6 JetBrains,monospace;background:#09090B;color:#FAFAFA}
*{box-sizing:border-box}body{max-width:1260px;margin:auto;padding:clamp(16px,5vw,68px)}
a{color:inherit}a:focus-visible{outline:2px solid #3B82F6;outline-offset:3px}
header{display:flex;align-items:end;justify-content:space-between;gap:24px;flex-wrap:wrap;border-bottom:1px solid #27272A;padding-bottom:24px}
h1,h2,p{margin:0}h1{font-size:clamp(28px,6vw,48px);letter-spacing:-.05em}
h2{font-size:20px;margin-bottom:16px}section{margin-top:42px}
p,small,figcaption,.asset span{color:#A1A1AA}header a,nav a{color:#91B8FF;text-underline-offset:4px}
nav{display:flex;gap:12px 24px;flex-wrap:wrap;margin:20px 0}
.grid,.assets,.sizes{display:grid;gap:12px}
.grid{grid-template-columns:repeat(auto-fit,minmax(min(100%,230px),1fr))}
.sizes{grid-template-columns:repeat(auto-fit,minmax(min(100%,145px),1fr))}
figure{margin:0;min-width:0}figcaption{padding:9px 0}
.sample,.tile,.asset{display:grid;place-items:center;border:1px solid #27272A;border-radius:8px;min-width:0}
.sample{min-height:150px;padding:13px}.sample img{width:100%;max-width:440px}
.tile{height:150px;background:#141417}.tile img{display:block;max-width:none}
.assets{grid-template-columns:repeat(auto-fit,minmax(min(100%,260px),1fr))}
.asset{display:block;background:#141417;padding:12px;text-decoration:none;overflow-wrap:anywhere}
.asset:hover{border-color:#3B82F6}.asset strong,.asset small,.asset span{display:block}
.asset-image{height:110px;display:grid;place-items:center;border:1px solid #27272A;border-radius:4px;margin-bottom:10px;padding:9px}
.asset-image img{object-fit:contain;max-width:100%;max-height:90px}
</style></head>
<body><header><div><h1>ORVEX</h1><p>Your desktop. Under control.</p></div>
<a href="orvex-brand-preview.png">Open the full preview sheet</a></header>
<nav aria-label="Asset categories">{nav}</nav>
<section><h2>Logo variants</h2><div class="grid">{heroes}</div></section>
<section><h2>Native pixel comparison</h2><div class="sizes">{sizes}</div></section>
{inventory}</body></html>
'''
    return (
        template.replace("{nav}", nav).replace("{heroes}", heroes).replace("{sizes}", sizes)
        .replace("{inventory}", "".join(inventory))
        .replace("{regular}", base64.b64encode((FONT_DIR / "JetBrainsMono-Regular.ttf").read_bytes()).decode())
        .replace("{bold}", base64.b64encode((FONT_DIR / "JetBrainsMono-Bold.ttf").read_bytes()).decode())
    )



def build(dest):
    out = Export(dest)
    out.inputs()
    export_logos(out)
    export_android(out)
    export_windows(out)
    export_web(out)
    for name, dimensions in SOCIAL.items():
        vector = social_graphic(name, *dimensions)
        out.vector(f"social/orvex-{name}.svg", vector)
        out.png(f"social/orvex-{name}.png", vector, alpha=False)
    preview = preview_graphic()
    out.vector("previews/orvex-brand-preview.svg", preview)
    out.png("previews/orvex-brand-preview.png", preview, alpha=False)
    out.put("previews/index.html", gallery(out.files))
    manifest = {"schema": 1, "brand": "ORVEX", "tagline": TAGLINE, "palette": PALETTE,
                "inventoryExcludes": ["ASSET-MANIFEST.json"], "files": dict(sorted(out.files.items()))}
    out.put("ASSET-MANIFEST.json", json.dumps(manifest, indent=2, ensure_ascii=False) + "\n")
    print(f"Generated and indexed {len(out.files)} files in {dest}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=ROOT, help="Destination brand directory (default: current brand folder)")
    args = parser.parse_args()
    try:
        build(args.output.resolve())
    except (OSError, ValueError, KeyError) as error:
        parser.exit(1, f"ORVEX generation failed: {error}\n")


if __name__ == "__main__":
    main()

