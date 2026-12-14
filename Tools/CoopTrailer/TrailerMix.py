"""Add the optional music and voices to an unmodified V3 picture. Offline, no device I/O."""
from Score import audio,lab,kit,sr,N,clock,new,lev,db,filt,tap,ease,speed,room,meter
from pathlib import Path
import imageio_ffmpeg as ff, pyloudnorm as pyln
import argparse,numpy as np,subprocess as sp
from scipy import signal,ndimage
from scipy.io import wavfile
from functools import lru_cache
exe=ff.get_ffmpeg_exe()
short=pyln.Meter(sr,block_size=.095)
@lru_cache(None)
def read(file):
 a=sp.check_output([exe,'-v','error','-i',str(file),'-vn','-ac','1','-ar',str(sr),'-f','f32le','-'])
 return np.frombuffer(a,dtype='f')
def performances(time_map=None):
 """Keep the same takes, tuning and ambience when editing a different timeline."""
 cast=new();pet=new();floor=new()
 entries=[]
 def cue(dst,event,at,file,start,end,lufs,pan,rate=1.,low=114,high=10800,tail=.050):
  if time_map is not None:
   at=time_map(at)
   if at is None:return
  y=read(audio/file)[round(start*sr):round(end*sr)]
  y=filt(speed(y,rate),[low,high],'bandpass',2)
  y=ease(y,.006,tail)
  y=lev_short(y,lufs-3)
  tap(dst,at,y,1.,pan)
  entries.append((at,event,file,start,end,pan,lufs,rate))
 # The intro crosses the cast left-to-right. The finale reverses the screen order.
 woo='voices4/female-woo.mp3';happy='voices4/female-cheer.mp3'
 yay='voices4/male-yay.mp3';yeah='voices4/male-yahoo.mp3'
 cue(cast,'Ava / first jump',.541,woo,.008,.479,-20,.44,1.01,195)
 cue(cast,'Liam / jump',.795,yay,0,.706,-21.7,.15,1.067,100)
 cue(cast,'Mia / jump',1.067,happy,4.166,4.89,-25,-.18,.865,210,8000)
 cue(cast,'Noah / second wave',1.966,yeah,10.64,11.84,-21.6,-.39,1.025,130,9800,.127)
 cue(cast,'Ava / second wave',2.418,woo,.004,.47,-24.1,.4,.91,205)
 # Bark transients coincide with the jaw opening on dog frames 163 and 197 of cheer.
 cue(pet,'Quasi / close-up',48.845,'bark4/quasi.mp3',5.44,5.86,-18.9,.012,.983,185,9200,.145)
 cue(pet,'Quasi / group',55.755,'bark4/quasi.mp3',8.455,8.681,-21,0,1.013,185,9400,.041)
 cue(cast,'Ava / finish',55.515,woo,.001,.508,-22.9,-.46,.935,190)
 cue(cast,'Liam / finish',55.944,yeah,15.79,17.218,-20.7,-.15,1.037,115,10000,.151)
 cue(cast,'Mia / finish',56.091,happy,4.16,4.893,-24.4,.19,.928,210,7800)
 cue(cast,'Noah / last jump',56.957,yay,0,.717,-21,.43,.953)
 cue(cast,'Mia / last jump',57.135,woo,.011,.477,-22,.13,1.056,200)
 # Keep navigation touches quiet. Wardrobe changes come from the capture frame log.
 click=read(Path('Assets/Resources/Audio/sfx/card_hand_scroll.wav'))
 click=click[max(0,int(np.argmax(abs(click)>np.max(abs(click))*.1)) - 80):][:6000]
 click=ease(filt(click,500),.001,.027)
 if time_map is None:
  for j in (43,75,107,140,158,172,186,200,216,232,248,264,276,292,308):
   tap(floor,9.5+(j-21)/60,click,.057/np.max(abs(click)),.14)
 footfalls(cue,floor)
 cast=room(cast,.725,.158,991)
 pet=room(pet,.635,.142,444)
 floor=room(floor,.5,.096,338)
 return cast,pet,floor,entries
def mix():
 music=wavfile.read(kit/'shop-theme.wav')[1]
 assert music.shape==(N,2)
 fx=wavfile.read(lab/'fx3.wav')[1].astype('f')/32768.
 original=read(lab/'fx3.wav')
 assert len(original)==N
 cast,pet,floor,entries=performances()
 # A small dip under each cluster, never stopping the music. Keep the V3 FX cues.
 automation=[(0,1),(.38,.5),(.58,-2.3),(1.4,-2.1),(1.9,-2),(2.86,-2),(3.35,0),
  (6.83,0),(7.12,-1.9),(9.32,-1.9),(9.65,0),(14.3,0),(14.66,-1.25),(15.63,0),
  (21.12,0),(21.45,-1.24),(24.25,-1.5),(25,-.54),(27,-1.25),(29.08,-1),(29.55,.14),
  (33.05,.14),(33.29,-1.75),(33.87,0),(36.3,0),(36.56,-1.75),(38.22,-1.6),(38.68,.25),
  (46.37,.25),(46.82,-.29),(48.59,-.21),(48.83,-3.5),(49.06,-3.3),(49.45,-.68),
  (52.05,-.95),(52.66,.68),(55.21,.68),(55.56,-2.42),(57.44,-2.53),(57.88,1),(60,1)]
 bed=music*db(np.interp(clock,*zip(*automation)))[:,None]
 volume=[(0,-1.35),(16.37,-1.35),(16.54,-3.1),(16.88,-3.1),(17.34,-1.35),
         (23.28,-1.35),(23.6,.67),(30,.67),(32,-.88),(36,-.88),(36.36,1.18),(39,1.18),(49,.62),(60,.62)]
 effects=fx*db(np.interp(clock,*zip(*volume)))[:,None]
 output=bed+effects+cast+pet+floor
 output=lev(output.astype('f'),-15.9)
 # Link stereo gain and limit isolated attacks, maintaining headroom for AAC intersample peaks.
 peak=np.max(abs(output),axis=1)
 threshold=db(-1.85)
 curve=np.minimum(1.,threshold/np.maximum(.0001,ndimage.maximum_filter1d(peak,round(sr*.038))))
 curve=ndimage.uniform_filter1d(curve,round(sr*.018))
 output*=curve[:,None]
 print('Output',meter.integrated_loudness(output),'LUFS, peak',20*np.log10(abs(output).max()),'dBFS, maximum attenuation',-20*np.log10(curve.min()))
 assert np.isfinite(output).all() and abs(output).max()<.86
 wavfile.write(kit/'trailer-mix.wav',sr,output.astype('f'))
 (kit/'cues.tsv').write_text('seconds\tevent\tfile\tfrom\tto\tpan\tLUFS\trate\n'+''.join('\t'.join(map(str,x))+'\n' for x in sorted(entries)),encoding='utf8')
def lev_short(y,target):
 return y*db(target-short.integrated_loudness(y))
def footfalls(cue,floor):
 rng=np.random.default_rng(443)
 def step(sec,pan,loud,kind=None):
  pick=int(rng.integers(2)) if kind is None else kind
  a,b,peak=[(3.555,3.865,.04),(4.375,4.680,.03),(7.635,7.945,.04)][pick]
  rate=rng.uniform(.926,1.092)
  cue(floor,'wood / landing' if pick==2 else 'wood / step',round(sec-peak/rate,4),
      'feet4/wood.mp3',a,b,round(loud+rng.uniform(-1.15,1),2),pan,round(rate,4),90,5500,.060)
 for i in range(4):
  px=.4-i*.262
  step((74+i*13)/60,px,-30,2)
  step((161+(3-i)*9)/60,px,-31.5,2)
  step(52.5+(232+6*i)/60,-px,-31.5,2)
  if i:step(52.5+(306+4*(3-i))/60,-px,-32,2)
 # Foot placements from the continuous sole checks. Keep only the closest pair in each shot.
 for side,frames in [(-.16,[5,30,51,77,100,126,150,172,197,223]),(.13,[16,40,68,91,118,139,164,189,216,241,262])]:
  for n in frames: step(38.5+n/60,side,-31 if 45<n<230 else -29)
 for frame in (72,92,119,142,163):
  step(43+(frame-63)/60,-.33+frame/400,-33)
 for frame in (45,60,83,102):
  step(45+(frame-27)/60,.135,-30.8)
def deliver(picture):
 out=lab/'master4.mp4'
 assert picture.is_file() and picture.resolve()!=out.resolve()
 sp.run([exe,'-v','error','-y','-i',str(picture),'-i',str(kit/'trailer-mix.wav'),
  '-map','0:v:0','-map','1:a:0','-c:v','copy','-c:a','aac','-b:a','320k','-ar','48000','-ac','2',
  '-t','60','-movflags','+faststart',str(out)],check=True)
 def fingerprint(file):
  return sp.check_output([exe,'-v','error','-i',str(file),'-map','0:v:0','-an','-c:v','copy','-f','hash','-hash','sha256','-']).strip()
 digest=fingerprint(picture)
 assert digest==fingerprint(out)
 print('Matching picture streams',digest)
 print('File',out,out.stat().st_size)
if __name__=='__main__':
 parser=argparse.ArgumentParser()
 parser.add_argument('--picture',type=Path,default=lab/'master3.mp4')
 opts=parser.parse_args()
 mix()
 deliver(opts.picture)
