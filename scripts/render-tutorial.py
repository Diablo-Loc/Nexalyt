"""Optional documentation tool, not a Nexalyt runtime dependency.

Requires Pillow and a locally installed FFmpeg. Never downloads or installs tools.
Input: reviewed, sanitized website/media/*.webp and tour-chapters.json.
Output: silent H.264 walkthrough with VI/EN captions supplied separately as WebVTT.
"""
import argparse
import json
from pathlib import Path
import subprocess
from PIL import Image, ImageDraw, ImageFont

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--ffmpeg', required=True, type=Path)
parser.add_argument('--font', required=True, type=Path, help='A local TrueType font with Latin/Vietnamese coverage')
parser.add_argument('--output', type=Path)
args = parser.parse_args()
root = Path(__file__).resolve().parents[1]
media = root / 'website/media'
output = args.output or media / 'nexalyt-tour.mp4'
if output.exists():
    raise SystemExit('Output exists; use a new path and review before replacing published media.')
data = json.loads((media/'tour-chapters.json').read_text(encoding='utf-8'))
font = ImageFont.truetype(str(args.font), 27)
small = ImageFont.truetype(str(args.font), 17)
fps, width, height = 12, 1600, 1080
command = [str(args.ffmpeg), '-hide_banner', '-loglevel', 'error', '-f', 'rawvideo', '-pix_fmt', 'rgb24',
           '-s', f'{width}x{height}', '-r', str(fps), '-i', 'pipe:0', '-an', '-c:v', 'libx264', '-preset', 'fast',
           '-crf', '22', '-pix_fmt', 'yuv420p', '-movflags', '+faststart', '-metadata', 'title=Nexalyt 1.0.0 — guided walkthrough',
           '-metadata', 'comment=Real app stills with instructional highlights. No system modifications demonstrated.', '-n', str(output)]
process = subprocess.Popen(command, stdin=subprocess.PIPE)
try:
    for chapter in data['chapters']:
        shot = Image.open(media / f"{chapter['screen']}.webp").convert('RGB')
        if shot.size != (1536, 960):
            raise ValueError('Unreviewed screenshot geometry')
        frame = Image.new('RGB', (width,height), '#080e1b')
        frame.paste(shot, (32,80))
        draw = ImageDraw.Draw(frame)
        draw.text((34,18), 'NEXALYT / '+chapter['en'], font=font, fill='#e7efff')
        draw.text((34,1047), '1.0.0  /  Real app stills  /  Enable VI or EN captions  /  No changes applied', font=small, fill='#a1b6ce')
        x1,y1,x2,y2=chapter['rect']
        draw.rounded_rectangle((x1+32,y1+80,x2+32,y2+80),radius=12,outline='#5ce5ed',width=3)
        # A short reveal, then hold the actual UI still long enough to read.
        for n in range(chapter['duration']*fps):
            current=frame.copy()
            d=ImageDraw.Draw(current)
            progress=(chapter['start']+n/fps)/data['seconds']
            d.rectangle((0,1076,int(width*progress),1079),fill='#a996ff')
            process.stdin.write(current.tobytes())
    process.stdin.close()
    if process.wait()!=0:
        raise RuntimeError('FFmpeg did not finish successfully')
except BaseException:
    if process.stdin and not process.stdin.closed:
        process.stdin.close()
    process.wait()
    raise
print(f'{output.name}: {data["seconds"]} seconds, {width}x{height}, {fps} fps, {output.stat().st_size} bytes')
