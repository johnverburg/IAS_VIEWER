# App icon: the Johnny Bravo accent (#ffc629) as a rounded tile with log lines and a key dot.
from PIL import Image, ImageDraw
def tile(s):
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle([0, 0, s - 1, s - 1], radius=max(2, s // 5), fill=(255, 198, 41, 255))
    ink = (28, 28, 30, 255)
    m = s * 0.2; w = s - 2 * m; h = max(1, round(s * 0.10))
    for y, frac in ((0.26, 1.0), (0.44, 0.62), (0.62, 0.80)):
        d.rounded_rectangle([m, s * y, m + w * frac, s * y + h], radius=max(0, h // 3), fill=ink)
    r = s * 0.13; cx = m + w * 0.86; cy = s * 0.50
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=ink)
    return im
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
big = tile(256)
big.save("assets/app.ico", sizes=[(s, s) for s in sizes], append_images=[tile(s) for s in sizes])
big.save("assets/app-256.png")
