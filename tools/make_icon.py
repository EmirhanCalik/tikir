"""Draws src/Tikir/Assets/tikir.ico: a yellow keycap. Needs Pillow."""
from pathlib import Path

from PIL import Image, ImageDraw

S = 1024  # drawn large, scaled down for smooth edges


def draw() -> Image.Image:
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle((72, 150, 952, 960), 170, fill="#B27A00")  # side
    d.rounded_rectangle((72, 64, 952, 830), 170, fill="#FFC533")  # top
    pointer = [(400, 220), (400, 650), (500, 560), (570, 710), (650, 672), (582, 528), (712, 516)]
    d.polygon(pointer, fill="#1B1D22")
    return img


if __name__ == "__main__":
    out = Path(__file__).parent.parent / "src" / "Tikir" / "Assets" / "tikir.ico"
    draw().resize((256, 256), Image.LANCZOS).save(out, sizes=[(n, n) for n in (16, 20, 24, 32, 48, 64, 128, 256)])
    print(out)
