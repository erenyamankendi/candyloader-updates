"""Build both local Pulse films. Run after PulseSound.py and TrailerScore.py."""
from pathlib import Path
import os,sys,subprocess,concurrent.futures

ROOT = Path(__file__).resolve().parents[1]
FRAMES = ROOT/'.local'/'pulse-frames'
OUT = ROOT/'Studio'
ENC = Path(r'C:\Program Files\SteelSeries\GG\apps\moments\ffmpeg.exe')
MIX = ROOT/'.local'/'cinema'/'Trailer.wav'
HI = OUT/'CandyLoader-Pulse-4K60.mp4'
HD = OUT/'CandyLoader-Pulse-1080p60.mp4'

def run(*args):
    subprocess.run(list(map(str,args)), cwd=ROOT, check=True)

def partition(i):
    run('node','tools/StudioBake.cjs','movie',i,workers)

if __name__ == '__main__':
    if HI.exists() or HD.exists():
        raise FileExistsError('Pulse exports already exist')
    if not ENC.is_file() or not MIX.is_file():
        raise FileNotFoundError('Prepare the local score and verify the NVENC executable first')
    workers = min(6,max(1,(os.cpu_count() or 4)//4))
    print('Rendering 900 frames with',workers,'workers',flush=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        list(pool.map(partition,range(workers)))
    for i in range(900):
        if (FRAMES/f'f{i:06}.jpg').stat().st_size<10000:
            raise ValueError('invalid frame '+str(i))
    run(sys.executable,'tools/CinemaEncode.py',FRAMES,MIX,HI,'--fps','60')
    run(ENC,'-v','error','-nostdin','-n','-i',HI,'-vf','scale=1920:1080:flags=lanczos,format=yuv420p',
        '-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709','-c:v','h264_nvenc',
        '-preset','p6','-tune','hq','-rc','vbr','-cq','22','-b:v','5500k','-maxrate:v','8000k',
        '-bufsize:v','12000k','-g','120','-c:a','copy','-movflags','+faststart','-t','15',HD)
    run(ENC,'-v','error','-nostdin','-xerror','-i',HD,'-map','0:v:0','-map','0:a:0','-c:v','wrapped_avframe',
        '-c:a','aac','-f','null','-')
    print('Verified both films',HI.stat().st_size,HD.stat().st_size)
