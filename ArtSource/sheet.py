import sys, glob, os
from PIL import Image, ImageDraw
files = sorted(glob.glob("C:/Users/Khali/CoreZero/Logs/renders/*.png"))
for page in range(0, len(files), 12):
    sheet = Image.new("RGB", (1600, 1200), "black")
    for i, f in enumerate(files[page:page + 12]):
        tile = Image.open(f).convert("RGB").resize((400, 400))
        ImageDraw.Draw(tile).text((8, 8), os.path.basename(f)[:-4], fill="white")
        sheet.paste(tile, ((i % 4) * 400, (i // 4) * 400))
    sheet.save(f"C:/Users/Khali/CoreZero/Logs/sheet{page // 12}.png")
