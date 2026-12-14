"""Regression for the short DV7 (24 pictures) and HDR10+ (36 pictures) fixtures.

python tests/check_uhd.py <source.mkv> <copy.m2ts> <reencode.m2ts> <source SHA256 before authoring>
Run on the title (00001.m2ts) from each folder-only build with both HD audio tracks.
"""
import hashlib
import os
import json
from fractions import Fraction
from pathlib import Path
import subprocess
import sys
import tempfile


def run(*args):
    return subprocess.check_output(args)


def check(condition, message):
    if not condition:
        raise ValueError(message)


def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def metadata_digest(path, layer, dv):
    # Compare the extracted RPU bytes or complete HDR10+ JSON in display order.
    name = 'dovi_tool' if dv else 'hdr10plus_tool'
    exe = Path(os.environ.get('BURNSMITH_TOOLS', Path(__file__).resolve().parents[1] / 'tools')) / name / (name + '.exe')
    with tempfile.TemporaryDirectory() as tmp:
        raw = Path(tmp) / 'layer.hevc'
        data = Path(tmp) / ('rpu.bin' if dv else 'hdr10plus.json')
        run('ffmpeg', '-v', 'error', '-i', path, '-map', '0:'+str(layer['index']),
            '-c', 'copy', '-f', 'hevc', raw)
        run(exe if exe.exists() else name, 'extract-rpu' if dv else 'extract', raw, '-o', data)
        return digest(data)


def inspect(path, source):
    def probe(*args):
        return json.loads(run('ffprobe', '-v', 'error', *args, '-of', 'json', path))

    streams = probe('-show_streams')['streams']
    video = [s for s in streams if s['codec_type'] == 'video']
    main = video[0]
    rate = Fraction(main['r_frame_rate'])
    dv = rate == 24
    count = 24 if dv else 36
    check(rate in (24, Fraction(24000, 1001)), 'cadence')
    check((main['width'], main['height'], main['pix_fmt'], main['color_transfer']) ==
          (3840, 2160, 'yuv420p10le', 'smpte2084'), 'base UHD HDR')
    check(len(video) == (2 if dv and not source else 1), 'couches vidéo')
    frames = probe('-select_streams', 'v', '-show_frames', '-show_entries',
                   'frame=stream_index,pts:frame_side_data')['frames']
    metadata = []
    for layer in video:
        own = [f for f in frames if f['stream_index'] == layer['index']]
        check(len(own) == count, f'{path} images {len(own)}')
        if not source:
            check(all('pts' in f for f in own), 'PTS manquant')
            for i, frame in enumerate(own):
                if 'pts' in frame:
                    check(abs(frame['pts'] - int(main['start_pts']) - i * 90000 / rate) <= 1,
                          f'PTS image {i}')
        if layer == video[-1]:
            marker = 'Dolby Vision RPU Data' if dv else 'SMPTE2094-40'
            for frame in own:
                items = [s for s in frame.get('side_data_list', []) if marker in s['side_data_type']]
                check(len(items) == 1, f'{path} {marker}')
                metadata.append(items[0])

    audio = {}
    for codec in ('truehd', 'dts'):
        track, = [s for s in streams if s['codec_name'] == codec]
        check(track['channels'] == 8, codec)
        packets = probe('-select_streams', str(track['index']), '-show_entries',
                        'packet=pts_time')['packets']
        times = [float(p['pts_time']) - float(main['start_time']) for p in packets]
        payload = run('ffmpeg', '-v', 'error', '-i', path, '-map', '0:'+str(track['index']),
                      '-c', 'copy', '-f', 'hash', '-').decode().strip()
        audio[codec] = dict(profile=track['profile'], payload=payload, times=times)
    pixels = run('ffmpeg', '-v', 'error', '-xerror', '-i', path, '-map', '0:v:0', '-vf',
                 'setpts=N/FRAME_RATE/TB', '-fps_mode', 'passthrough', '-f', 'hash', '-').decode().strip()
    coded = run('ffmpeg', '-v', 'error', '-i', path, '-map', '0:v:0', '-c', 'copy',
                '-f', 'hash', '-').decode().strip()
    return dict(file=digest(path), coded=coded, extracted=metadata_digest(path, video[-1], dv), rate=str(rate), frames=count, audio=audio, pixels=pixels,
                metadata=hashlib.sha256(json.dumps(metadata, sort_keys=True).encode()).hexdigest())


def verify(src, copy, encode, before):
    check(digest(src) == before.lower(), 'source modifiée')
    ref = inspect(src, True)
    results = {'source': ref}
    for mode, path in [('copy', copy), ('encode', encode)]:
        out = inspect(path, False)
        for key in ('rate', 'frames', 'metadata', 'extracted'):
            check(out[key] == ref[key], f'{mode} {key}')
        if mode == 'copy':
            check(out['pixels'] == ref['pixels'], 'image copiée différente')
        for codec, track in out['audio'].items():
            original = ref['audio'][codec]
            for key in ('profile', 'payload'):
                check(track[key] == original[key], f'{codec} {key}')
            delta = max(abs(a-b) for a, b in zip(original['times'], track['times'], strict=True))
            check(delta <= 0.00101, f'{codec} écart A/V {delta}')
            track['max_delta_ms'] = round(delta*1000, 4)
        results[mode] = out
    check(digest(src) == before.lower(), 'source modifiée')
    check(results['copy']['coded'] != results['encode']['coded'], 'réencodage non démontré')
    return results


if __name__ == '__main__':
    print(json.dumps(verify(*map(Path, sys.argv[1:4]), sys.argv[4]), indent=2))
