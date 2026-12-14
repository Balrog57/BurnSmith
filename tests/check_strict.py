"""Exercise the strict Blu-ray path on generated media. Requires ffmpeg and tsMuxeR."""
import hashlib
import json
from pathlib import Path
import subprocess as sp
import sys
import tempfile


def decoded(path):
    return sp.check_output(["ffmpeg", "-nostdin", "-v", "error", "-xerror", "-i", path,
                            "-map", "0:v:0", "-map", "0:a:0", "-fps_mode", "passthrough",
                            "-c:v", "rawvideo", "-c:a", "copy", "-f", "streamhash",
                            "-hash", "sha256", "-"])


def check(cli, work, size, rate, compatible):
    src = work / (size + ".mkv")
    sp.run(["ffmpeg", "-nostdin", "-v", "error", "-f", "lavfi", "-i",
            f"testsrc2=size={size}:rate={rate}", "-f", "lavfi", "-i",
            "sine=frequency=997:sample_rate=48000", "-t", "1", "-c:v", "libx264",
            "-profile:v", "high", "-level:v", "4.1", "-preset", "veryfast",
            "-c:a", "ac3", "-b:a", "192k", src], check=True)
    before = hashlib.sha256(src.read_bytes()).digest()
    out = work / size
    iso = out.with_suffix(".iso")
    iso.write_bytes(b"existing image")
    args = [cli, "bd", "--no-menu", "--quality", "source", "--video", src, "--out", out]
    result = sp.run([*args, "--preflight"], capture_output=True)
    plan = json.loads(result.stdout)
    assert (result.returncode == 0) == compatible and plan["canBuild"] == compatible, plan
    assert plan["decision"] == ("copie" if compatible else "refus"), plan
    assert [t["action"] for t in plan["tracks"]] == ["copie" if compatible else "conversion", "copie"]
    assert all(t["reason"] for t in plan["tracks"])
    assert not out.exists() and not (work / (size + "_work")).exists()
    build = sp.run(args, capture_output=True)
    assert (build.returncode == 0) == compatible, (build.stdout, build.stderr)
    assert iso.read_bytes() == b"existing image"
    assert hashlib.sha256(src.read_bytes()).digest() == before
    if compatible:
        stream = out / "BDMV/STREAM/00001.m2ts"
        # Hash all decoded pictures and the original compressed audio packets.
        for dimensions in ("416x240", "640x360"):
            jpg = out / "BDMV/META/DL" / ("thumbnail_" + dimensions + ".jpg")
            assert jpg.read_bytes().startswith(b"\xff\xd8")
        assert decoded(src) == decoded(stream)
        def pcm(file):
            return sp.check_output(["ffmpeg", "-v", "error", "-i", file, "-map", "0:a:0", "-f", "s32le", "-"])
        def first_pts(selector):
            return int(sp.check_output(["ffprobe", "-v", "error", "-select_streams", selector,
                                        "-show_entries", "stream=start_pts", "-of", "csv=p=0", stream])
                       .splitlines()[0].strip(b","))
        # AC-3 has 256 priming samples here. The disc carries them before picture 1.
        assert first_pts("v:0") - first_pts("a:0") == 480
        assert pcm(stream)[256 * 4:] == pcm(src)
        fps = sp.check_output(["ffprobe", "-v", "error", "-select_streams", "v:0",
                               "-show_entries", "stream=r_frame_rate", "-of", "csv=p=0", stream])
        assert fps.splitlines()[0].strip(b",") == rate.encode(), fps
    else:
        assert not out.exists() and not (work / (size + "_work")).exists()
    print(size, plan["decision"], "OK")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run without -O")
    with tempfile.TemporaryDirectory(prefix="burnsmith-strict-") as directory:
        check(sys.argv[1], Path(directory), "960x540", "50", False)
        check(sys.argv[1], Path(directory), "1920x1080", "24000/1001", True)
