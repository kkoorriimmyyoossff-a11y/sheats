"""لوجو MYControl — علامة دائرية مسطّحة (Flat): لون واحد أساسي + لمسة ذهبية.
مبادئ التصميم المتبعة: فكرة واحدة قوية، بلا تدرّجات ولا زخارف، تُقرأ في الأبيض والأسود
وعلى أي مقاس صغير. المصدر الوحيد للصورة داخل البرنامج.
"""
from PIL import Image, ImageDraw, ImageFont
import sys, os

TEAL = (14, 74, 90)        # #0E4A5A
GOLD = (216, 169, 74)      # #D8A94A
WHITE = (255, 255, 255)


def logo(size=1024, out="logo.png"):
    S = 4
    N = size * S
    cx = cy = N / 2
    R = N * 0.478
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    d = ImageDraw.Draw(img, "RGBA")

    # القرص: لون مسطّح واحد (بلا تدرّج)
    d.ellipse([cx - R, cy - R, cx + R, cy + R], fill=TEAL + (255,))
    # حلقة ذهبية رقيقة على الحد
    d.ellipse([cx - R, cy - R, cx + R, cy + R], outline=GOLD + (255,), width=int(N * 0.010))

    # الحروف
    font_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "Kontrol.Core", "Fonts", "Tajawal-Bold.ttf")
    fs = int(N * 0.228)
    font = ImageFont.truetype(font_path, fs)
    track = int(fs * 0.105)
    widths = [d.textlength(ch, font=font) for ch in "MYC"]
    total = sum(widths) + track * 2
    x = cx - total / 2
    for ch, w in zip("MYC", widths):
        d.text((x + w / 2, cy - N * 0.048), ch, font=font, fill=WHITE + (255,), anchor="ms")
        x += w + track

    # فكرة واحدة: ورقة إجابة + علامة صح ذهبية
    sw, sh = N * 0.156, N * 0.200
    sx, sy = cx - sw / 2, cy + N * 0.052
    d.rounded_rectangle([sx, sy, sx + sw, sy + sh], radius=int(N * 0.014), fill=WHITE + (255,))
    for frac, end in ((0.30, 0.84), (0.52, 0.66), (0.74, 0.84)):
        ly = sy + sh * frac
        d.rounded_rectangle([sx + sw * 0.16, ly, sx + sw * end, ly + N * 0.0115],
                            radius=N * 0.0055, fill=TEAL + (200,))
    br = N * 0.058
    bx, by = sx + sw * 0.96, sy + sh * 0.88
    d.ellipse([bx - br, by - br, bx + br, by + br], fill=GOLD + (255,))
    cw = int(N * 0.014)
    d.line([(bx - br * 0.46, by + br * 0.02), (bx - br * 0.10, by + br * 0.42)], fill=TEAL + (255,), width=cw)
    d.line([(bx - br * 0.10, by + br * 0.42), (bx + br * 0.50, by - br * 0.44)], fill=TEAL + (255,), width=cw)

    img = img.resize((size, size), Image.LANCZOS)
    img.save(out)
    return out


if __name__ == "__main__":
    print("✔", logo(int(sys.argv[1]) if len(sys.argv) > 1 else 1024,
                    sys.argv[2] if len(sys.argv) > 2 else "logo.png"))
