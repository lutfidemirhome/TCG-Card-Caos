"""Create the 1080x1920 60p social spot directly from the portrait JPEG takes."""
from PIL import Image,ImageDraw
from concurrent.futures import ThreadPoolExecutor
from functools import lru_cache
import imageio_ffmpeg as ff
import subprocess as sp
import math,sys
from SocialCut import path,work,panels,index
from SocialArt import hit,sparkle,bark,badge,bubble,stamp,smooth,asset,card,endcard,navy,sun,B,L
exe=ff.get_ffmpeg_exe()

def raw(shot,n):
 with Image.open(path(shot.tag,shot.media(n))) as im:
  assert im.size==(1080,1920)
  return im.convert('RGB')
def zoom(bg,k,x=540,y=960):
 if k<1.0001:return bg
 r=1-1/k
 return bg.resize(bg.size,L,box=(x*r,y*r,x*r+1080/k,y*r+1920/k))

@lru_cache(None)
def sweep_card(k,angle):
 im=card(k).resize((894,1240),L)
 return im.rotate(angle,B,expand=True)
def wipe(bg,n,turn):
 # A physical diagonal wipe with staggered cards. Leave the new action unobscured.
 for j,k in enumerate(('ashmane','aervine','aqualyss','kravolt')):
  x=540+(j-1.5)*489
  pos=n-abs(j-1.5)*1.1+.85
  y=960-turn*pos*196
  a=(1.5-j)*10
  if abs(pos)<9:stamp(bg,sweep_card(k,a),x,y)

def runs(bg,n):
 # A skewed comic strip built from independent moving cameras.
 shift=round(161*smooth((n-1308)/50))
 if shift:bg.paste(bg.crop((0,0,1080,1920-shift)),(0,shift))
 for i,sh in enumerate(panels):
  if n<sh.start:continue
  enter=smooth((n-sh.start+1)/13)
  layer=raw(sh,n)
  if i==0:
   y=-25+int(646*enter)
   line=[(0,y+40),(1080,y-40)]
   offset=(0,y-621-654)
   shape=[(0,0),(1080,0),line[1],line[0]]
  else:
   y=1983-int(642*enter)
   line=[(0,y-36),(1080,y+36)]
   offset=(0,y-633)
   shape=[line[0],line[1],(1080,1920),(0,1920)]
  alpha=Image.new('L',bg.size)
  ImageDraw.Draw(alpha).polygon([(x,y-offset[1]) for x,y in shape],fill=255)
  bg.paste(layer,offset,alpha)
  d=ImageDraw.Draw(bg)
  d.line(line,fill=navy,width=30);d.line(line,fill=sun,width=12)
 hit(bg,asset('levels'),n,1329,1439,623,727)

def frame(n):
 shot=index[n]
 bg=raw(shot,n)
 if n<72:
  bg=zoom(bg,1+.102*smooth(n/32)+.086*math.exp(-((n-32)/5)**2),550,659)
  bark(bg,n)
 elif n<192:
  hit(bg,badge('10,000+',True),n,79,191,375,818,4)
  hit(bg,badge('CARDS',False),n,96,191,558,490,4)
  if 100<n<182:
   sparkle(bg,201,566,45+10*math.sin(n*.13))
   sparkle(bg,828,532,37+9*math.cos(n*.13))
 elif n<336:hit(bg,asset('crew'),n,193,326,1380,862)
 elif n<552:
  hit(bg,badge('GRAB THEM',False),n,340,450,347,713,3)
  hit(bg,badge('TOSS THEM',True),n,458,548,347,713,-3)
 elif n<816:
  hit(bg,badge('OPEN PACKS',True),n,574,778,308,743,3.5)
 elif n<984:hit(bg,asset('sets'),n,821,976,323,840)
 elif n<1104:hit(bg,asset('graded'),n,985,1096,302,857)
 elif n<1248:hit(bg,badge('USE SKILLS',False),n,1110,1245,348,712,3.5)
 elif n<1440:runs(bg,n)
 elif n<1584:hit(bg,badge('TEAMWORK!',True),n,1441,1560,1416,766,3)
 elif 1652<=n<1776:
  hit(bg,bubble('Again?'),n,1660,1771,1426,510)
 elif 1776<=n<1916:
  endcard(bg,n)
 for center,turn in [(332,1),(1104,-1)]:
  if abs(n-center)<=10:wipe(bg,n-center,turn)
 return bg

def grid(ids,name='board',w=172,cols=6,source=None):
 h=round(w*16/9);rows=math.ceil(len(ids)/cols)
 board=Image.new('RGB',(cols*w,rows*(h+16)))
 if source is None:
  imgs=(frame(n).resize((w,h),L) for n in ids)
 else:
  sel='+'.join(f'eq(n\\,{n})' for n in ids)
  buf=sp.check_output([exe,'-v','error','-i',str(source),'-vf',f'select={sel},scale={w}:{h}:flags=area',
       '-fps_mode','passthrough','-pix_fmt','rgb24','-f','rawvideo','-'])
  size=w*h*3
  assert len(buf)==len(ids)*size
  imgs=(Image.frombytes('RGB',(w,h),buf[k*size:(k+1)*size]) for k in range(len(ids)))
 for k,im in enumerate(imgs):
  x=k%cols*w;y=(k//cols)*(h+16);board.paste(im,(x,y))
  ImageDraw.Draw(board).text((x+4,y+h),str(ids[k]),fill='white')
 board.save(work/(name+'.jpg'),quality=95)

review=[0,33,72,115,172,232,331,376,501,594,738,804,
        836,932,965,1046,1085,1178,1278,1338,1377,1423,1480,1556,
        1594,1643,1681,1746,1795,1847,1893,1919]
out=work/'social5.mp4'
def render():
 # Feed RGB directly to the encoder. No proxy footage and no second JPEG generation.
 cmd=[exe,'-hide_banner','-v','error','-y','-f','rawvideo','-pixel_format','rgb24',
      '-video_size','1080x1920','-framerate','60','-i','pipe:0','-i',str(work/'mix.wav'),
      '-map','0:v','-map','1:a','-vf','scale=in_range=full:out_range=tv:out_color_matrix=bt709:flags=lanczos+accurate_rnd,format=yuv420p,setsar=1,eq=saturation=1.055:contrast=1.022:brightness=0.003',
      '-c:v','h264_nvenc','-profile:v','high','-level:v','4.2','-preset','p6','-tune','hq',
      '-rc','vbr','-cq','18','-b:v','15M','-maxrate','23M','-bufsize','40M','-bf','3','-g','96',
      '-spatial_aq','1','-aq-strength','7','-color_range','tv','-colorspace','bt709',
      '-color_primaries','bt709','-color_trc','bt709','-pix_fmt','yuv420p',
      '-bsf:v','h264_metadata=colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1',
      '-c:a','aac','-b:a','320k','-ar','48000','-ac','2','-movflags','+faststart',
      '-progress',str(work/'encode.progress'),str(out)]
 # Limit outstanding frames, even when the encoder is slower than the workers.
 def pix(n):return frame(n).tobytes()
 with sp.Popen(cmd,stdin=sp.PIPE) as proc,ThreadPoolExecutor(max_workers=6) as pool:
  for i in range(0,len(index),24):
   for image in pool.map(pix,range(i,i+24)):proc.stdin.write(image)
   if i%240==0:print(i,'frames',flush=True)
  proc.stdin.close()
  if proc.wait():raise RuntimeError('Video encode failed')
def qc():
 import re
 cmd=[exe,'-hide_banner','-nostats','-xerror','-i',str(out),'-vf','scale=270:480:flags=area,blackdetect=d=0.08:pix_th=0.03,freezedetect=n=-58dB:d=0.35',
       '-af','ebur128=peak=true:framelog=verbose','-f','null','-']
 log=sp.run(cmd,check=True,capture_output=True).stderr.decode('utf8',errors='replace').replace('\r','')
 (work/'qc.log').write_text(log,encoding='utf8')
 print('\n'.join(t for t in log.splitlines() if any(s in t for s in ('Duration:', 'frame=', 'Video: h264', 'Audio: aac', 'LUFS','dBFS','black_start','freeze_start'))))
 assert all(k in log for k in ('Duration: 00:00:32.00','1080x1920','60 fps','Video: h264','Audio: aac','48000 Hz, stereo','DAR 9:16'))
 assert re.search(r'frame=\s*1920\b',log) and 'freeze_start' not in log and 'black_start' not in log
 assert float(re.search(r'Peak:\s*([-\d.]+) dBFS',log)[1])<-1.
 with out.open('rb') as f:
  head=f.read(180000)
  assert head.index(b'moov')<head.index(b'mdat')
 grid(review,name='verify',w=180,cols=8,source=out)
 print(out,out.stat().st_size,'bytes')

if __name__=='__main__':
 if '--board' in sys.argv:grid(review,cols=8)
 else:
  if '--qc' not in sys.argv:render()
  qc()
