"""Offline UHD reel encoder. Windows Media Foundation for AAC, NVENC via FFmpeg for H.264.
Usage from the FixLab folder: python tools/CinemaEncode.py <frames> <stereo.wav> <target.mp4>
The input directory contains a single numbered sequence of JPEG or PNG images.
"""
from __future__ import annotations

import argparse
import ctypes as c
import os
from pathlib import Path
import re
import subprocess
import tempfile
import uuid
import wave

ROOT = Path(__file__).resolve().parent.parent
FFMPEG = Path(r"C:\Program Files\SteelSeries\GG\apps\moments\ffmpeg.exe")
P, U, I64 = c.c_void_p, c.c_uint32, c.c_int64


def check(hr, which):
    if hr < 0:
        raise OSError(f"{which} HRESULT 0x{hr & 0xffffffff:08x}")


def guid(text):
    return (c.c_ubyte * 16).from_buffer_copy(uuid.UUID(text).bytes_le)


def call(obj, index, *arguments):
    """Invoke a known COM interface method by its documented vtable entry."""
    address = c.cast(obj, c.POINTER(c.POINTER(P)))[0][index]
    types = (t for t, value in arguments)
    values = (value for t, value in arguments)
    method = c.WINFUNCTYPE(c.c_long, P, *types)(address)
    hr = method(obj, *values)
    if index != 2:
        check(hr, f"Media Foundation method {index}")


def release(obj):
    if obj.value:
        call(obj, 2)
        obj.value = None


def audio_type(mf, compressed):
    media = P()
    check(mf.MFCreateMediaType(c.byref(media)), "MFCreateMediaType")
    try:
        subtype = "00001610" if compressed else "00000001"
        tail = "-0000-0010-8000-00aa00389b71"
        # Major type, subtype. The AAC encoder expects PCM16 stereo at 48 kHz.
        for key, value in [
            ("48eba18e-f8c9-4687-bf11-0a74c9f96a8f", "73647561"+tail),
            ("f7e34c9a-42e8-4714-b74b-cb29d72c35e5", subtype+tail),
        ]:
            call(media, 24, (P, guid(key)), (P, guid(value)))
        attrs = {
            "37e48bf5-645e-4c5b-89de-ada9e29b696a": 2,
            "5faeeae7-0290-4c31-9e8a-c534f68d9dba": 48000,
            "f2deb57f-40fa-4764-aa33-ed4f2d1ff669": 16,
            "1aab75c8-cfef-451c-ab95-ac034b8e1731": 24000 if compressed else 192000,
        }
        if compressed:
            attrs["bfbabe79-7434-4dce-b749-1449b64c4080"] = 0
            attrs["7632f0e6-9538-4d61-acda-ea29c8c14456"] = 0x29
        else:
            attrs["322de230-9eeb-43bd-ab7a-ff412251541d"] = 4
        for key, value in attrs.items():
            call(media, 21, (P, guid(key)), (U, value))
        return media
    except Exception:
        release(media)
        raise


def audio_to_m4a(wav_path, out_path, frames):
    """Write exactly frames stereo 48 kHz samples, padding the tail if necessary."""
    mf = c.WinDLL("mfplat.dll", winmode=0x800)
    rw = c.WinDLL("mfreadwrite.dll", winmode=0x800)
    ole = c.WinDLL("ole32.dll", winmode=0x800)
    writer, compressed, source = P(), P(), P()
    check(ole.CoInitializeEx(None, 0), "CoInitializeEx")
    try:
        check(mf.MFStartup(0x00020070, 0), "MFStartup")
        try:
            with wave.open(str(wav_path), "rb") as src:
                if (src.getsampwidth(), src.getnchannels(), src.getframerate()) != (2, 2, 48000):
                    raise ValueError("Expected stereo PCM16 48000 Hz WAV")
                check(rw.MFCreateSinkWriterFromURL(c.c_wchar_p(str(out_path)), None, None,
                                                  c.byref(writer)), "MFCreateSinkWriterFromURL")
                compressed = audio_type(mf, True)
                source = audio_type(mf, False)
                stream = U()
                call(writer, 3, (P, compressed), (P, c.byref(stream)))
                call(writer, 4, (U, stream), (P, source), (P, None))
                call(writer, 5)
                t = lambda n: round(n * 10000000 / 48000)
                for start in range(0, frames, 4096):
                    count = min(4096, frames-start)
                    data = src.readframes(count).ljust(4*count, b"\0")
                    sample, buf, ptr = P(), P(), P()
                    try:
                        check(mf.MFCreateMemoryBuffer(len(data), c.byref(buf)), "MFCreateMemoryBuffer")
                        call(buf, 3, (P, c.byref(ptr)), (P, None), (P, None))
                        try:
                            c.memmove(ptr, data, len(data))
                        finally:
                            call(buf, 4)
                        call(buf, 6, (U, len(data)))
                        check(mf.MFCreateSample(c.byref(sample)), "MFCreateSample")
                        call(sample, 42, (P, buf))
                        call(sample, 36, (I64, t(start)))
                        call(sample, 38, (I64, t(start + count) - t(start)))
                        call(writer, 6, (U, stream), (P, sample))
                    finally:
                        release(sample)
                        release(buf)
                call(writer, 11)
        finally:
            release(writer)
            release(source)
            release(compressed)
            mf.MFShutdown()
    finally:
        ole.CoUninitialize()


def sequence(folder):
    images = sorted(p for p in folder.iterdir() if p.suffix.lower() in {".png", ".jpeg", ".jpg"})
    if not images:
        raise ValueError("Frame directory is empty")
    parsed = re.fullmatch(r"(.*?)(\d+)(\.\w+)", images[0].name)
    if parsed is None:
        raise ValueError("Frame filenames must end in a fixed-width numeric index")
    prefix, index, ext = parsed.groups()
    start, width = int(index), len(index)
    for i, file in enumerate(images, start):
        name = prefix + str(i).zfill(width) + ext
        if file.name != name or not file.is_file() or not file.resolve().is_relative_to(ROOT):
            raise ValueError("Missing or unrelated frame at " + name)
    return str(folder / (prefix + f"%0{width}d" + ext)), start, len(images)


def inside(value):
    p = Path(value).resolve()
    if not p.is_relative_to(ROOT):
        raise ValueError("Inputs and output must stay within the FixLab copy")
    return p


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("frames", type=inside)
    parser.add_argument("wav", type=inside)
    parser.add_argument("output", type=inside)
    parser.add_argument("--fps", type=int, choices=(24,25,30,50,60), default=30)
    parser.add_argument("--ffmpeg", type=Path, default=FFMPEG)
    args = parser.parse_args()
    if args.output.exists() or args.output.suffix.lower() != ".mp4":
        raise ValueError("Choose a new .mp4 path")
    if not args.ffmpeg.is_file():
        raise FileNotFoundError("FFmpeg executable not found. Use --ffmpeg.")
    args.output.parent.mkdir(parents=True, exist_ok=True)
    temp = ROOT / ".local" / "encoder"
    temp.mkdir(parents=True, exist_ok=True)
    pattern, first, count = sequence(args.frames)
    print(f"{count} frames at {args.fps} fps, duration {count/args.fps:.3f} s", flush=True)
    with tempfile.TemporaryDirectory(dir=temp) as work:
        work = Path(work)
        sound, movie = work / "sound.m4a", work / "movie.mp4"
        audio_to_m4a(args.wav, sound, count*48000//args.fps)
        run = [str(args.ffmpeg), "-nostdin", "-hide_banner"]
        subprocess.run(run + [
            "-f", "image2", "-framerate", str(args.fps), "-start_number", str(first), "-i", pattern,
            "-i", str(sound), "-map", "0:v:0", "-map", "1:a:0", "-map_metadata", "-1",
            "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p",
            "-c:v", "h264_nvenc", "-preset", "p6", "-tune", "hq", "-profile:v", "high",
            "-rc", "vbr", "-cq", "16", "-b:v", "34M", "-maxrate:v", "68M", "-bufsize:v", "90M",
            "-g", str(args.fps*2), "-bf", "3", "-spatial-aq", "1", "-aq-strength", "7",
            "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
            "-c:a", "copy", "-movflags", "+faststart", "-t", f"{count/args.fps:.8f}", str(movie),
        ], check=True)
        # Force an actual decode of both streams before handing off a completed export.
        # This FFmpeg build does not include the default PCM encoder on the null muxer.
        subprocess.run(run + ["-loglevel", "error", "-xerror", "-i", str(movie),
            "-map", "0:v:0", "-map", "0:a:0", "-c:v", "wrapped_avframe", "-c:a", "aac",
            "-f", "null", "-"], check=True)
        movie.rename(args.output)
    print("Verified H.264/AAC:", args.output, args.output.stat().st_size, "bytes")


if __name__ == "__main__":
    main()
