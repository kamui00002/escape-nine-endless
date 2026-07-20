#!/usr/bin/env python3
# Escape Nine プロモ動画 エンドカード生成 (720x1280)
from PIL import Image, ImageDraw, ImageFont, ImageFilter
import os

W, H = 720, 1280
ICON = "/Users/yoshidometoru/Documents/GitHub/escape-nine-endless/marketing/screenshot-gen/public/app-icon.png"
OUT = "/private/tmp/claude-501/-Users-yoshidometoru-Documents-GitHub-escape-nine-endless/f3f1007c-4c46-4ece-805a-5d6f07f0489d/scratchpad/end_card.png"

JP_B = "/System/Library/Fonts/ヒラギノ角ゴシック W6.ttc"
JP_R = "/System/Library/Fonts/ヒラギノ角ゴシック W3.ttc"
SF   = "/System/Library/Fonts/SFNS.ttf"

def font(path, size):
    return ImageFont.truetype(path, size)

# ---- 背景: 縦グラデ(暖色ダーク) ----
top = (18, 13, 8); mid = (44, 24, 16); bot = (12, 9, 6)
bg = Image.new("RGB", (W, H))
px = bg.load()
for y in range(H):
    t = y / (H - 1)
    if t < 0.5:
        f = t / 0.5; c = tuple(int(top[i] + (mid[i]-top[i])*f) for i in range(3))
    else:
        f = (t-0.5)/0.5; c = tuple(int(mid[i] + (bot[i]-mid[i])*f) for i in range(3))
    for x in range(W):
        px[x, y] = c
bg = bg.convert("RGBA")

# ---- アイコン背後の金グロー ----
glow = Image.new("RGBA", (W, H), (0,0,0,0))
gd = ImageDraw.Draw(glow)
cx, iy = W//2, 360
gd.ellipse([cx-260, iy-260, cx+260, iy+260], fill=(218,165,32,90))
glow = glow.filter(ImageFilter.GaussianBlur(90))
bg = Image.alpha_composite(bg, glow)

# ---- 金の微粒子 ----
import hashlib
dots = Image.new("RGBA", (W, H), (0,0,0,0)); dd = ImageDraw.Draw(dots)
seed_pts = [(97,140),(600,220),(160,520),(560,600),(300,80),(650,470),(80,300),(500,110),(360,660),(210,240)]
for i,(x,y) in enumerate(seed_pts):
    r = 2 + (i % 3)
    dd.ellipse([x-r,y-r,x+r,y+r], fill=(255,215,0,120))
dots = dots.filter(ImageFilter.GaussianBlur(1))
bg = Image.alpha_composite(bg, dots)

# ---- アイコン(角丸マスクで白角除去) + 影 ----
icon = Image.open(ICON).convert("RGBA")
SZ = 380
icon = icon.resize((SZ, SZ), Image.LANCZOS)
mask = Image.new("L", (SZ, SZ), 0)
ImageDraw.Draw(mask).rounded_rectangle([0,0,SZ-1,SZ-1], radius=int(SZ*0.225), fill=255)
icon.putalpha(mask)
# 影
sh = Image.new("RGBA", (W, H), (0,0,0,0))
ImageDraw.Draw(sh).rounded_rectangle([cx-SZ//2, iy-SZ//2+14, cx+SZ//2, iy+SZ//2+14], radius=int(SZ*0.225), fill=(0,0,0,150))
sh = sh.filter(ImageFilter.GaussianBlur(24))
bg = Image.alpha_composite(bg, sh)
bg.alpha_composite(icon, (cx-SZ//2, iy-SZ//2))

d = ImageDraw.Draw(bg)

def center_text(y, text, fnt, fill, shadow=None):
    bb = d.textbbox((0,0), text, font=fnt); tw = bb[2]-bb[0]; th = bb[3]-bb[1]
    x = (W - tw)//2 - bb[0]
    if shadow:
        d.text((x+2, y+2-bb[1]), text, font=fnt, fill=shadow)
    d.text((x, y-bb[1]), text, font=fnt, fill=fill)
    return th

# ---- コピー ----
center_text(620, "何階まで逃げ切れる?", font(JP_B, 50), (255,215,0,255), shadow=(0,0,0,180))
center_text(700, "9マス脱出ローグライク", font(JP_R, 34), (245,222,179,255), shadow=(0,0,0,150))

# ---- CTA ピル ----
pw, ph = 600, 108
pxx = (W - pw)//2; pyy = 840
d.rounded_rectangle([pxx, pyy, pxx+pw, pyy+ph], radius=ph//2, fill=(20,15,10,255), outline=(218,165,32,255), width=4)
# Apple ロゴ + テキスト
cta = "App Storeで無料ダウンロード"
try:
    apple = chr(0xF8FF); af = font(SF, 40)
    ab = d.textbbox((0,0), apple, font=af); aw = ab[2]-ab[0]
except Exception:
    apple = ""; aw = 0; af = None
cf = font(JP_B, 34)
cb = d.textbbox((0,0), cta, font=cf); cw = cb[2]-cb[0]
gap = 14 if apple else 0
total = aw + gap + cw
sx = pxx + (pw - total)//2
sy = pyy + ph//2
if apple:
    d.text((sx, sy-24), apple, font=af, fill=(255,255,255,255))
d.text((sx+aw+gap, sy-22), cta, font=cf, fill=(255,255,255,255))

bg.convert("RGB").save(OUT, "PNG")
print("saved:", OUT, bg.size)
