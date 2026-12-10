"""Render a 24-second synthetic workflow GIF from actual CLI demo receipts."""

import argparse
from functools import lru_cache
import hashlib
import json
import os
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont


NAVY = '#102936'
MINT = '#55e4cc'
WHITE = '#f5fafc'
MUTED = '#a1bbc9'
FONT_DIRECTORY = Path(os.environ.get('WINDIR', 'C:/Windows')) / 'Fonts'


@lru_cache(maxsize=32)
def font(size, bold=False, mono=False):
    name = ('consolab.ttf' if bold else 'consola.ttf') if mono else ('segoeuib.ttf' if bold else 'segoeui.ttf')
    return ImageFont.truetype(str(FONT_DIRECTORY / name), size)


def label(draw, xy, value, size=22, color=WHITE, bold=False, mono=False):
    draw.text(xy, value, font=font(size, bold, mono), fill=color)


def receipt(directory, name):
    result = json.loads((directory / (name + '.json')).read_text(encoding='utf-8-sig'))
    if result.get('status') != 'ok':
        raise ValueError('Only successful actual demo receipts can be rendered: ' + name)
    return result


def render(receipts, output):
    before, preview, written, after = [receipt(receipts, name) for name in ('inspect', 'preview', 'write', 'verify')]
    if not written['output']['readbackVerified'] or after['input']['sha256'] != preview['candidate']['sha256']:
        raise ValueError('The recorded pipeline did not verify the candidate bytes.')
    edit = written['editRequest']['edits'][0]
    rows = after['result']['rows']
    selected = next(row for row in rows if row['entry'] == edit['entry'] and row['culture'] == edit['culture'])
    if selected['text'] != edit['newText']:
        raise ValueError('Readback does not contain the requested translation.')
    unselected = [row for row in rows if (row['entry'], row['culture']) != (edit['entry'], edit['culture'])]
    for row in unselected:
        original = next(r for r in before['result']['rows'] if (r['entry'], r['culture']) == (row['entry'], row['culture']))
        if row['text'] != original['text']:
            raise ValueError('An unselected translation changed.')

    output = output.resolve()
    branding, screenshots = output / 'branding', output / 'screenshots'
    branding.mkdir(parents=True, exist_ok=True)
    screenshots.mkdir(parents=True, exist_ok=True)
    mark = Image.open(branding / 'mark.png').convert('RGBA')
    logo = Image.new('RGBA', (1080, 192), '#f5fafc')
    logo.alpha_composite(mark, (0, 0))
    d = ImageDraw.Draw(logo)
    label(d, (226, 35), 'SiemensMCPServer', 62, NAVY, True)
    label(d, (230, 113), 'HMI and PLC engineering · Windows · CLI · MCP', 25, '#466170')
    logo.convert('RGB').save(branding / 'logo.png', optimize=True)

    social = Image.new('RGB', (1280, 640), NAVY)
    d = ImageDraw.Draw(social)
    d.rounded_rectangle((1000, -145, 1480, 335), radius=100, fill='#193d4d')
    d.rounded_rectangle((1110, 440, 1450, 780), radius=95, fill='#193d4d')
    social.paste(mark.resize((272, 272), Image.Resampling.LANCZOS), (927, 186), mark.resize((272, 272), Image.Resampling.LANCZOS))
    label(d, (68, 58), 'SiemensMCPServer', 62, WHITE, True)
    label(d, (72, 151), 'OPEN-SOURCE ENGINEERING TOOLS', 19, MINT, True)
    label(d, (68, 231), 'Inspect and edit', 54, WHITE, True)
    label(d, (68, 299), 'HMI / PLC projects', 54, WHITE, True)
    x = 72
    for text in ('Comfort / Advanced', 'WinCC Unified', 'Offline PLC'):
        width = int(d.textlength(text, font=font(20, True))) + 34
        d.rounded_rectangle((x, 410, x + width, 457), radius=12, fill='#234654')
        label(d, (x + 17, 418), text, 20, '#d6eeee', True)
        x += width + 12
    d.line((72, 509, 1208, 509), fill='#36535f', width=1)
    label(d, (72, 541), 'WINDOWS GUI  +  CLI  +  MCP', 22, MINT, True)
    label(d, (72, 590), 'Independent project · github.com/votecoffee/SiemensMCPServer', 17, MUTED)
    social.save(branding / 'social-preview.png', optimize=True)

    source_hash = before['input']['sha256'][:16]
    candidate_hash = preview['candidate']['sha256'][:16]
    old_text = edit['expectedText']
    new_lines = edit['newText'].split('\n')
    other = unselected[0]
    scenes = [
        ('Saved XML, reviewed copy', -1, [
            ('Run a real example without TIA Portal.', WHITE),
            ('Inspect the input. Preview one translation.', MUTED),
            ('Write a new copy. Reopen and verify.', MUTED),
            ('', WHITE),
            ('Synthetic data · actual CLI receipts', MINT),
        ]),
        ('Inspect the saved export', 0, [
            ('> inspect-export --input MachineStatus.xml', '#8ce9db'),
            ('', WHITE),
            ('Machine Status · ' + str(before['result']['translations']) + ' translations', WHITE),
            ('en-US    ' + old_text, WHITE),
            (other['culture'] + '    ' + other['text'], WHITE),
            ('', WHITE),
            ('Input SHA256  ' + source_hash + '…', MUTED),
        ]),
        ('Preview the exact translation', 1, [
            ('> preview-translation --edits edits.json', '#8ce9db'),
            ('  --expected-sha256 <reviewed input hash>', MUTED),
            ('', WHITE),
            ('Entry ' + edit['entry'] + ' · ' + edit['culture'], MUTED),
            ('- ' + old_text, '#ffb0ac'),
            *[('+ ' + line, '#8ce9b1') for line in new_lines],
            ('Candidate SHA256  ' + candidate_hash + '…', MUTED),
        ]),
        ('Write a separately hashed copy', 2, [
            ('> write-translation-copy', '#8ce9db'),
            ('  --expected-candidate-sha256 <reviewed hash>', MUTED),
            ('  --output MachineStatus-review.xml', MUTED),
            ('', WHITE),
            ('Created a new review copy', WHITE),
            ('readbackVerified: true', MINT),
            ('translationRowsVerified: ' + str(written['translationRowsVerified']), WHITE),
        ]),
        ('Reopen and verify the result', 3, [
            ('> inspect-export --input MachineStatus-review.xml', '#8ce9db'),
            ('', WHITE),
            ('en-US    ' + ' / '.join(new_lines), WHITE),
            (other['culture'] + '    ' + other['text'], WHITE),
            ('', WHITE),
            ('Output hash matches the reviewed candidate', MINT),
            ('Original input preserved', MINT),
        ]),
        ('Try the included example', 3, [
            ('PASS  One selected translation updated', MINT),
            ('PASS  Other language preserved', MINT),
            ('PASS  Original file preserved', MINT),
            ('PASS  Candidate bytes verified on readback', MINT),
            ('', WHITE),
            ('Windows download → examples/RunDemo.ps1', WHITE),
            ('No native TIA operation was performed.', MUTED),
        ]),
    ]
    frames = []
    for scene_index, (title, active, lines) in enumerate(scenes):
        for tick in range(20):
            im = Image.new('RGB', (1120, 640), '#eff5f7')
            im.paste(mark.resize((54, 54), Image.Resampling.LANCZOS), (28, 24), mark.resize((54, 54), Image.Resampling.LANCZOS))
            d = ImageDraw.Draw(im)
            label(d, (98, 21), 'SiemensMCPServer', 29, NAVY, True)
            label(d, (99, 61), 'Saved-export translation review', 17, '#526e7b')
            label(d, (32, 114), title, 31, NAVY, True)
            for i, step in enumerate(('Inspect', 'Preview', 'Write copy', 'Verify')):
                y = 202 + i * 76
                fill = NAVY if i == active else '#dce8ed'
                d.rounded_rectangle((32, y, 253, y + 58), radius=12, fill=fill)
                label(d, (49, y + 14), str(i + 1).zfill(2), 20, MINT if i == active else '#63808e', True)
                label(d, (91, y + 13), step, 21, WHITE if i == active else NAVY, i == active)
            d.rounded_rectangle((280, 184, 1088, 555), radius=17, fill=NAVY)
            d.line((280, 229, 1088, 229), fill='#315060', width=1)
            for i, color in enumerate(('#f59088', '#e6cd81', '#7dd7b4')):
                d.ellipse((300 + i * 20, 201, 310 + i * 20, 211), fill=color)
            label(d, (383, 195), 'Windows CLI · recorded results', 16, MUTED)
            for i, (line, color) in enumerate(lines):
                label(d, (302, 247 + 32 * i), line, 18, color, mono=True)
            label(d, (32, 586), 'Synthetic XML • no project attached • runnable example included', 17, '#526e7b')
            progress = (scene_index * 20 + tick + 1) / 120
            d.rectangle((0, 632, int(1120 * progress), 639), fill='#15aa95')
            frames.append(im)
    frames[0].save(screenshots / 'translation-pipeline.gif', save_all=True, append_images=frames[1:],
                   duration=200, loop=0, optimize=True, disposal=1)
    with Image.open(screenshots / 'translation-pipeline.gif') as gif:
        duration = 0
        for i in range(gif.n_frames):
            gif.seek(i)
            duration += gif.info.get('duration', 0)
        if not 15000 <= duration <= 30000:
            raise ValueError('Animation duration outside the requested range.')
    return {'durationMs': duration, 'frames': len(frames), 'sourceSha256': before['input']['sha256'],
            'candidateSha256': preview['candidate']['sha256'], 'nativeOperationsPerformed': False}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--receipts', required=True, type=Path)
    parser.add_argument('--output', required=True, type=Path)
    args = parser.parse_args()
    print(json.dumps(render(args.receipts, args.output), indent=2))
