"""يرسم لوجو MYControl (دائري احترافي) بأي مقاس — مصدر الصورة داخل البرنامج."""
from PIL import Image, ImageDraw, ImageFont
import sys, os

def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(3))

def logo(size=1024, out="logo.png"):
    S = 4
    N = size * S
    cx = cy = N / 2
    R = N * 0.478
    deep = (9, 52, 66)
    light = (21, 124, 146)
    gold = (226, 172, 62)
    white = (255, 255, 255)

    # القرص بتدرّج رأسي
    grad = Image.new("RGB", (N, N))
    gd = ImageDraw.Draw(grad)
    for y in range(N):
        gd.line([(0, y), (N, y)], fill=lerp(light, deep, y / (N - 1)))
    mask = Image.new("L", (N, N), 0)
    ImageDraw.Draw(mask).ellipse([cx - R, cy - R, cx + R, cy + R], fill=255)
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    img.paste(grad, (0, 0), mask)
    d = ImageDraw.Draw(img, "RGBA")

    # الحلقات
    d.ellipse([cx - R, cy - R, cx + R, cy + R], outline=gold + (255,), width=int(N * 0.014))
    r2 = R * 0.917
    d.ellipse([cx - r2, cy - r2, cx + r2, cy + r2], outline=white + (58,), width=max(1, int(N * 0.0032)))

    # حروف MYC
    font_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Kontrol.Core", "Fonts", "Tajawal-Bold.ttf")
    fs = int(N * 0.234)
    font = ImageFont.truetype(font_path, fs)
    track = int(fs * 0.085)
    widths = [d.textlength(ch, font=font) for ch in "MYC"]
    total = sum(widths) + track * 2
    x = cx - total / 2
    for ch, w in zip("MYC", widths):
        d.text((x + w / 2, cy - N * 0.052), ch, font=font, fill=white + (255,), anchor="ms")
        x += w + track

    # خط ذهبي فاصل
    lw, lh, ly = N * 0.132, N * 0.0100, cy + N * 0.034
    d.rounded_rectangle([cx - lw / 2, ly, cx + lw / 2, ly + lh], radius=lh / 2, fill=gold + (255,))

    # ورقة الشيت + علامة صح معتمدة
    sw, sh = N * 0.196, N * 0.232
    sx, sy = cx - sw / 2, cy + N * 0.096
    rad = int(N * 0.024)
    d.rounded_rectangle([sx, sy, sx + sw, sy + sh], radius=rad, fill=white + (255,))
    # خطوط الورقة
    line_x0, line_x1 = sx + sw * 0.17, sx + sw * 0.83
    for i, frac in enumerate((0.26, 0.44, 0.62)):
        end = line_x1 if i != 1 else sx + sw * 0.66
        ly2 = sy + sh * frac
        d.rounded_rectangle([line_x0, ly2, end, ly2 + N * 0.011], radius=N * 0.0055,
                            fill=(17, 96, 115, 190))
    # دائرة الصح الذهبية على طرف الورقة
    bx, by, br = sx + sw * 0.985, sy + sh * 0.985, N * 0.062
    d.ellipse([bx - br, by - br, bx + br, by + br], fill=gold + (255,))
    cw = int(N * 0.015)
    d.line([(bx - br * 0.46, by + br * 0.02), (bx - br * 0.10, by + br * 0.40)], fill=(9, 52, 66, 255), width=cw, joint="curve")
    d.line([(bx - br * 0.10, by + br * 0.40), (bx + br * 0.50, by - br * 0.42)], fill=(9, 52, 66, 255), width=cw, joint="curve")

    img = img.resize((size, size), Image.LANCZOS)
    img.save(out)
    print("✔", out)

if __name__ == "__main__":
    logo(int(sys.argv[1]) if len(sys.argv) > 1 else 1024,
         sys.argv[2] if len(sys.argv) > 2 else "logo.png")
