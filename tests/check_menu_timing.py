"""Run with the Birthday1 pack, FFmpeg on PATH and BurnSmith.Cli.exe as argument."""
import hashlib
import json
from pathlib import Path
import subprocess as sp
import sys
import tempfile


def probe(path, stream, entries):
    return json.loads(sp.check_output(["ffprobe", "-v", "error", "-select_streams", stream,
                                      "-show_entries", entries, "-of", "json", path]))


def verify(path, count, step):
    frames = probe(path, "v:0", "frame=pts")["frames"]
    if len(frames) != count:
        raise ValueError(f"{path}: {len(frames)} frames instead of {count}")
    for i, frame in enumerate(frames):
        if "pts" not in frame or abs(frame["pts"] - frames[0]["pts"] - i * step) > 1:
            raise ValueError(f"{path}: missing or off-clock PTS at frame {i+1}")
    print(path.name, count, "PTS OK")


def run(cli, work):
    tone = work / "tone.wav"
    sp.check_call(["ffmpeg", "-v", "error", "-f", "lavfi", "-i",
                   "sine=frequency=997:sample_rate=48000:duration=2", tone])
    for system in ("uhd", "ntsc", "pal"):
        uhd = system == "uhd"
        source = work / (system + ".mkv")
        dest = work / system
        video = (["color=c=blue:s=3840x2160:r=24:d=4", "-c:v", "libx265", "-pix_fmt", "yuv420p10le",
                  "-x265-params", "log-level=error:pools=6:keyint=24"] if uhd else
                 ["testsrc2=s=1280x720:r=24:d=5", "-c:v", "libx264", "-pix_fmt", "yuv420p"])
        sp.check_call(["ffmpeg", "-v", "error", "-f", "lavfi", "-i", "sine=frequency=440:sample_rate=48000",
                       "-f", "lavfi", "-i", *video, "-preset", "ultrafast", "-c:a", "ac3", "-b:a", "192k",
                       "-shortest", source])
        def hashes():
            return [hashlib.sha256(p.read_bytes()).digest() for p in (tone, source)]
        before = hashes()
        result = sp.run([cli, "bd" if uhd else "dvd", "--" + system, "--design", "Birthday1", "--music", tone,
                         "--music-start", "0.137", "--music-end", "1.461", "--music-once", "--music-fade", "0",
                         "--scenes-per-page", "2", "--loop-seconds", "5", "--cpu", "--allow-conversion",
                         "--video", source, "--chapter-at", "0,1,2,3", "--out", dest], stdout=sp.PIPE, stderr=sp.STDOUT)
        if result.returncode or b"Timestamps are unset" in result.stdout or b"is not set in estimate_timings" in result.stdout:
            raise RuntimeError(result.stdout.decode(errors="replace"))
        if hashes() != before:
            raise ValueError("Source modified")
        if uhd:
            stream = dest / "BDMV/STREAM"
            verify(stream / "00001.m2ts", 96, 3750)
            verify(stream / "00099.m2ts", 120, 3753.75)
            continue
        vob = dest / "VIDEO_TS/VTS_01_0.VOB"
        nav = probe(vob, "d:0", "packet=pos,pts")["packets"]
        raw = vob.read_bytes()
        # Each menu page starts a new clock at the same NAV timestamp.
        offsets = [int(p["pos"]) // 2048 * 2048 for p in nav if p["pts"] == nav[0]["pts"]] + [len(raw)]
        if len(offsets) != 4 or offsets[0] != 0:
            raise ValueError(f"{system}: expected three pages, got {offsets}")
        for i, (start, end) in enumerate(zip(offsets, offsets[1:])):
            page = work / f"{system}-{i}.vob"
            page.write_bytes(raw[start:end])
            count, step = (125, 3600) if system == "pal" else (150, 3003)
            verify(page, count, step)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        run(Path(sys.argv[1]).resolve(), Path(tmp))
