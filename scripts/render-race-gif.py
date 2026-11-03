"""Compose genuine captured checkpoints; no synthetic UI or interpolated race footage."""
import argparse
import json
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

parser = argparse.ArgumentParser()
parser.add_argument('proof', type=Path)
parser.add_argument('output', type=Path)
args = parser.parse_args()
proof = json.loads(args.proof.read_text(encoding='utf-8'))
assert sorted(proof['statuses']) == [201, 409]
assert proof['workerReady'] and proof['crossOwnerDenied'] and proof['loserHasNoTicket']
root = Path(__file__).resolve().parent.parent
font_path = root / 'web/public/fonts/IBMPlexSansArabic-Regular.ttf'
font = ImageFont.truetype(str(font_path), 23)
small = ImageFont.truetype(str(font_path), 17)
bold = ImageFont.truetype(str(root / 'web/public/fonts/BarlowCondensed-Bold.ttf'), 38)
panels = []
for index, checkpoint in enumerate(proof['frames']):
    canvas = Image.new('RGB', (1480, 930), '#fffdf7')
    draw = ImageDraw.Draw(canvas)
    draw.text((20, 10), 'ONE SEAT. TWO BUYERS.', font=bold, fill='#1c2823')
    draw.text((20, 56), checkpoint['title'], font=font, fill='#22674f')
    for side, x in [('left', 20), ('right', 760)]:
        source = (args.proof.parent / checkpoint[side]).resolve()
        assert source.parent == args.proof.parent.resolve(), 'Checkpoint must be beside its manifest'
        with Image.open(source) as image:
            assert image.size == (900, 950)
            canvas.paste(image.convert('RGB').resize((700, 739), Image.Resampling.LANCZOS), (x, 135))
        buyer = 1 if side == 'left' else 2
        label = f'BUYER {buyer}'
        if index > 0:
            label += ' / WINNER' if buyer == proof['winner'] else ' / NO BOOKING'
        draw.text((x, 98), label, font=font, fill='#1c2823')
    draw.text((20, 888), 'Actual browser checkpoints, not continuous video. Admission QR masked. Demo payment only.', font=small, fill='#52605a')
    panels.append(canvas)
assert len(panels) == 4
args.output.parent.mkdir(parents=True, exist_ok=True)
panels[0].save(args.output, save_all=True, append_images=panels[1:], duration=[2200, 2800, 2400, 3400], loop=0, optimize=True)
# A static review sheet allows every GIF checkpoint to be inspected together.
sheet = Image.new('RGB', (1480, 930), 'white')
for i, panel in enumerate(panels):
    sheet.paste(panel.resize((740, 465)), ((i % 2) * 740, (i // 2) * 465))
sheet.save(args.output.with_suffix('.review.png'))
with Image.open(args.output) as gif:
    assert gif.n_frames == 4
print(f'{args.output.name}: four real checkpoints, 10.8-second loop, winner Buyer {proof["winner"]}')
