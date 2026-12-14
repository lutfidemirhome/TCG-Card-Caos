"""Full decode check plus a compact human review sheet."""
import os,re,subprocess as sp,sys,hashlib
from pathlib import Path
import imageio_ffmpeg
from concurrent.futures import ThreadPoolExecutor
lab=Path('Library/CoopTrailer')
def verify(name,portrait=False):
 src=lab/name
 cmd=[imageio_ffmpeg.get_ffmpeg_exe(),'-hide_banner','-nostats','-v','info','-xerror','-i',str(src),'-vf','scale=480:270:flags=area,blackdetect=d=0.15:pix_th=0.03,freezedetect=n=-58dB:d=.6'.replace('=.6','=0.6'),'-af','ebur128=peak=true:framelog=verbose','-f','null','-']
 if portrait:cmd[cmd.index('-vf')+1]=cmd[cmd.index('-vf')+1].replace('480:270','270:480')
 v=sp.run(cmd,capture_output=True)
 log=v.stderr.decode('utf-8',errors='replace').replace('\r','')
 (lab/(src.stem+'-qc.txt')).write_text(log,encoding='utf-8')
 lines=log.splitlines()
 print(name,round(src.stat().st_size/1e6,1),'MB',flush=True)
 print('\n'.join([x[:198] for x in lines if 'Duration:' in x or 'Video: h264' in x or 'Audio: aac' in x or 'frame=' in x or 'black_start' in x or 'freeze_' in x or 'LUFS' in x and 'I:' in x or 'dBFS' in x][-16:]))
 assert not v.returncode and 'Duration: 00:01:00.00' in log
 assert re.search(r'frame=\s*3600\b',log) and ('1080x1920' if portrait else '1920x1080') in log and '60 fps' in log
 assert '48000 Hz, stereo' in log and 'Video: h264' in log and 'Audio: aac' in log
 assert 'black_start' not in log and 'freeze_start' not in log
 with open(src,'rb') as f:
  first=f.read(250000)
  assert first.index(b'moov')<first.index(b'mdat')
 return True
if __name__=='__main__':
 with ThreadPoolExecutor(max_workers=2) as pool:
  print('Full decode passed:',all(pool.map(verify,sys.argv[1:] or ('master3.mp4','clean3-fx.mp4'))))
