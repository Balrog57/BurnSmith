"""Run after a Release build. Creates only synthetic media in a fresh test directory."""

import hashlib
import json
import os
from pathlib import Path
import re
import subprocess as sp
import tempfile

root = Path(__file__).resolve().parents[1]
cli = root / "src/BurnSmith.Cli/bin/Release/net10.0-windows/BurnSmith.Cli.exe"
dv = root / "tools/dovi_tool/dovi_tool.exe"
ts = root / "tools/tsmuxer/bin/tsMuxeR.exe"
os.environ["BURNSMITH_TOOLS"] = str(root / "tools")
(root / "obj").mkdir(exist_ok=True)
work = Path(tempfile.mkdtemp(prefix="dv-trim-", dir=root / "obj"))
print(work, flush=True)
os.chdir(work)


def run(*a):
    return sp.check_output(a)


def sha(f):
    return f.name + ":" + hashlib.sha256(f.read_bytes()).hexdigest()


def check(ok, why):
    if not ok:
        raise ValueError(why)


def tree():
    return {str(p): sha(p) for p in Path("disc").rglob("*") if p.is_file()}


# In display order the nine luminance bars encode the zero-based frame number.
run(
    "ffmpeg",
    "-v",
    "error",
    "-f",
    "lavfi",
    "-i",
    "nullsrc=s=144x80:r=24,geq=lum='32+180*mod(floor(N/pow(2,floor(X/16))),2)':cb=128:cr=128,scale=3840:2160:flags=neighbor,format=yuv420p10le",
    "-frames:v",
    "333",
    "-c:v",
    "libx265",
    "-preset",
    "ultrafast",
    "-x265-params",
    "log-level=error:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:hdr10=1:repeat-headers=1:keyint=24:open-gop=0:bframes=3:b-adapt=0:scenecut=0",
    "-f",
    "hevc",
    "base.hevc",
)
# Encode the same number independently in each RPU's MaxCLL field.
rp = []
for i in range(333):
    Path("gen.json").write_text(
        json.dumps(
            dict(
                cm_version="V40",
                profile="8.1",
                length=1,
                level6=dict(
                    max_display_mastering_luminance=1000,
                    min_display_mastering_luminance=1,
                    max_content_light_level=1000 + i,
                    max_frame_average_light_level=400,
                ),
            )
        )
    )
    run(dv, "generate", "-j", "gen.json", "-o", "one.bin")
    rp.append(Path("one.bin").read_bytes())
check(len(set(rp)) == 333, "RPU labels")
Path("all.bin").write_bytes(b"".join(rp))
run(dv, "inject-rpu", "-i", "base.hevc", "--rpu-in", "all.bin", "-o", "complete.hevc")
parts = re.split(b"(?=\x00\x00\x01)", Path("complete.hevc").read_bytes())
ids = [i for i, p in enumerate(parts) if len(p) > 3 and p[3] >> 1 == 62]
check(len(ids) == 333, "RPU NAL count")
Path("short.hevc").write_bytes(
    b"".join(p for i, p in enumerate(parts) if i not in ids[-5:])
)
for n in ["complete", "short"]:
    Path(n + ".meta").write_text(
        'MUXOPT --vbr\nV_MPEGH/ISO/HEVC, "'
        + str(Path(n + ".hevc").resolve())
        + '", fps=24\n'
    )
    run(ts, n + ".meta", n + ".ts")


def read(f, name, layer):
    b = run(
        "ffmpeg",
        "-v",
        "error",
        "-xerror",
        "-i",
        f,
        "-map",
        "0:v:0",
        "-vf",
        "scale=9:1:flags=neighbor,format=gray",
        "-fps_mode",
        "passthrough",
        "-f",
        "rawvideo",
        "-",
    )
    pixels = [
        sum((v > 128) << j for j, v in enumerate(b[i : i + 9]))
        for i in range(0, len(b), 9)
    ]
    run(
        "ffmpeg",
        "-v",
        "error",
        "-i",
        f,
        "-map",
        f"0:v:{layer}",
        "-c",
        "copy",
        "-f",
        "hevc",
        name + ".hevc",
    )
    run(dv, "extract-rpu", name + ".hevc", "-o", name + ".bin")
    run(dv, "export", "-i", name + ".bin", "-d", "all=" + name + ".json")
    data = json.loads(Path(name + ".json").read_bytes())
    tags = [
        int(re.search(r'"max_content_light_level": (\d+)', json.dumps(x))[1]) - 1000
        for x in data
    ]
    if layer:
        check(
            all(x["dovi_profile"] == 7 and x["el_type"] == "MEL" for x in data),
            "profile 7 MEL",
        )
    return dict(pixels=pixels, rpu=tags)


def build(label, source, *args):
    with open(label + ".log", "wb") as log:
        return sp.run(
            [
                cli,
                "bd",
                "--uhd",
                "--video",
                work / source,
                *args,
                "--quality",
                "source",
                "--reencode",
                "--no-menu",
                "--out",
                work / "disc",
            ],
            stdout=log,
            stderr=sp.STDOUT,
        ).returncode


# AC-3 encodes in 1536-sample blocks and starts 256 samples before the TS video.
# Neither offset is an integral number of milliseconds at this cut.
run(
    "ffmpeg",
    "-v",
    "error",
    "-i",
    "complete.ts",
    "-f",
    "lavfi",
    "-i",
    "anoisesrc=sample_rate=48000:duration=13.875:seed=1284:amplitude=0.1",
    "-map",
    "0:v",
    "-map",
    "1:a",
    "-c:v",
    "copy",
    "-ac",
    "2",
    "-c:a",
    "ac3",
    "-b:a",
    "448k",
    "-muxdelay",
    "0",
    "-f",
    "mpegts",
    "sound.ts",
)


def packets(path, track):
    return json.loads(
        run(
            "ffprobe",
            "-v",
            "error",
            "-select_streams",
            track,
            "-show_packets",
            "-show_data_hash",
            "sha256",
            "-show_entries",
            "packet=pts,data_hash",
            "-of",
            "json",
            path,
        )
    )["packets"]


inputs = [Path("sound.ts"), Path("short.ts")]
before = list(map(sha, inputs))
full = read(inputs[0], "input", 0)
short = read(inputs[1], "missing", 0)
check(
    full["pixels"] == full["rpu"] == short["pixels"] == list(range(333)), "source order"
)
check(len(short["rpu"]) == 328, "incomplete source")
Path("disc/BDMV").mkdir(parents=True)
marker = Path("disc/BDMV/previous.txt")
marker.write_text("disposable")
check(
    build("positive", "sound.ts", "--trim", "0.5-3.5") == 0 and not marker.exists(),
    "replacement",
)
out = read("disc/BDMV/STREAM/00001.m2ts", "final", 1)
check(out["pixels"] == out["rpu"] == full["rpu"][12:84], "cut alignment")
# The profile, header and CRC change from 8.1 to 7 MEL. Compare the full display
# management payload independently of the visible frame numbers.
src_data = json.loads(Path("input.json").read_bytes())[12:84]
dst_data = json.loads(Path("final.json").read_bytes())
check(
    [x["vdr_dm_data"] for x in src_data] == [x["vdr_dm_data"] for x in dst_data],
    "Dolby display management payload",
)
clip = "disc/BDMV/STREAM/00001.m2ts"
base_pts = sorted(p["pts"] for p in packets(clip, "v:0"))
el_pts = sorted(p["pts"] for p in packets(clip, "v:1"))
check(
    base_pts == el_pts == [base_pts[0] + 3750 * i for i in range(72)],
    "explicit PTS on both layers, including image 81",
)
source_audio = packets(inputs[0], "a:0")
cut_audio = packets(clip, "a:0")
video_origin = min(p["pts"] for p in packets(inputs[0], "v:0") if "pts" in p)
check(len(cut_audio) == 94, "AC-3 packet count")
for a, b in zip(source_audio[16:110], cut_audio, strict=True):
    check(a["data_hash"] == b["data_hash"], "AC-3 data")
    check(a["pts"] - video_origin - 45000 == b["pts"] - base_pts[0], "AC-3 phase")
prior = tree()
for label, options in [("negative", []), ("negative-cut", ["--trim", "0.5-3.5"])]:
    check(build(label, "short.ts", *options) != 0, "unexpected acceptance")
    check(b"328 RPU pour 333 images" in Path(label + ".log").read_bytes(), "reason")
    check(tree() == prior, "previous disc changed")
check(before == list(map(sha, inputs)), "source changed")
report = dict(
    version=run(dv, "--version").decode().strip(),
    hashes=[sha(dv), sha(cli), sha(cli.parent / "BurnSmith.Core.dll")],
    inputs=before,
    source=full,
    incomplete=short,
    output=out,
    previous_preserved=True,
    disc=prior,
)
Path("results.json").write_text(json.dumps(report, indent=2))
print(report["version"], "OK", len(prior), "files")
