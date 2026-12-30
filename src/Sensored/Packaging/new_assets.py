"""Generate Windows app and MSIX branding from Sensored.svg."""

from pathlib import Path
from struct import pack
from xml.etree import ElementTree

from resvg_py import svg_to_bytes


ROOT = Path(__file__).resolve().parent
ASSETS = ROOT / "Assets"
DESIGNER_IMAGES = ROOT.parent / "Sensored" / "Images"
SVG = ROOT / "Sensored.svg"
LOGOS = {"StoreLogo": 50, "Square44x44Logo": 44, "Square150x150Logo": 150}
SCALES = (100, 125, 150, 200, 400)
ICON_SIZES = (16, 20, 24, 32, 40, 48, 64, 256)
SVG_NAMESPACE = "http://www.w3.org/2000/svg"


def render_square(size):
    return svg_to_bytes(svg_path=str(SVG), width=size, height=size)


def render_centered(width, height, size):
    ElementTree.register_namespace("", SVG_NAMESPACE)
    canvas = ElementTree.Element(
        f"{{{SVG_NAMESPACE}}}svg", width=str(width), height=str(height)
    )
    mark = ElementTree.parse(SVG).getroot()
    mark.set("width", str(size))
    mark.set("height", str(size))
    mark.set("x", str((width - size) // 2))
    mark.set("y", str((height - size) // 2))
    canvas.append(mark)
    return svg_to_bytes(svg_string=ElementTree.tostring(canvas, encoding="unicode"))


def write_icon(path):
    frames = [(size, render_square(size)) for size in ICON_SIZES]
    offset = 6 + 16 * len(frames)
    with path.open("wb") as icon:
        icon.write(pack("<HHH", 0, 1, len(frames)))
        for size, png in frames:
            diameter = size % 256  # ICO represents 256 with a zero byte.
            icon.write(pack("<BBBBHHII", diameter, diameter, 0, 0, 1, 32, len(png), offset))
            offset += len(png)
        for _, png in frames:
            icon.write(png)


def main():
    ASSETS.mkdir(exist_ok=True)
    DESIGNER_IMAGES.mkdir(exist_ok=True)

    for name, base in LOGOS.items():
        for scale in SCALES:
            size = (base * scale + 50) // 100
            png = render_square(size)
            (ASSETS / f"{name}.scale-{scale}.png").write_bytes(png)
            if scale == 100:
                (DESIGNER_IMAGES / f"{name}.png").write_bytes(png)

    (DESIGNER_IMAGES / "Wide310x150Logo.png").write_bytes(render_centered(310, 150, 150))
    (DESIGNER_IMAGES / "SplashScreen.png").write_bytes(render_centered(620, 300, 240))
    write_icon(ASSETS / "Sensored.ico")


if __name__ == "__main__":
    main()
