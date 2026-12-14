"""Re-cue the original game samples and V4 performances, at their original pitches."""
import subprocess as sp
from pathlib import Path
import numpy as np
from scipy import ndimage
from scipy.io import wavfile
from TrailerMix import performances,exe
from Score import db,lev,meter,sr
from SocialCut import find_time,lab,work
from Cut import cue

samples=32*sr
clock=np.arange(samples)/sr
def old_to_new(at):
 # Map each actor, bark and footfall back to the frame in the original take.
 tag=('welcome' if at<7 else 'steps' if at<43 else 'level' if at<45 else
      'summit' if at<46.5 else 'dog' if at<49.5 else 'cheer')
 start,first=cue[tag]
 new=find_time(tag,first+(at-start)*60)
 return None if new is None else new/60
def curve(knots):
 return db(np.interp(clock,*zip(*knots)))[:,None].astype('f')

def effects():
 sounds={p.stem:p for d in ['sfx','Card pack sounds']
         for p in (Path('Assets/Resources/Audio')/d).iterdir() if p.suffix in ('.wav','.mp3')}
 original=np.zeros((60*sr,2),dtype='d')
 fx=np.zeros((samples,2),dtype='d')
 cache={};events=[];record=[]
 for line in (lab/'fx3-list.tsv').read_text().splitlines():
  f,tag,key=line.split('\t')
  events.append((int(f),tag,key))
 # Reconstruct V3 to validate the sounds before moving them to new frames.
 for f,tag,key in events:
  if key not in cache:
   buf=sp.check_output([exe,'-v','error','-i',str(sounds[key]),'-ar',str(sr),'-ac','2','-f','f32le','-'])
   cache[key]=np.frombuffer(buf,dtype='<f4').reshape((-1,2))
  strength=1/max(1,sum(1 for j,_,k in events if k==key and abs(f-j)<15))**.58
  audio=cache[key]*strength
  start,first=cue[tag]
  old=first+f-round(60*start)
  target=find_time(tag,old)
  assert target is not None,(tag,old)
  frame=round(target)
  original[f*800:f*800+len(audio)]+=audio
  gain={'pack':-3.1 if key in ('in_card_layout','pack_open') else -1.35,
        'solo':-1.35,'toss':1.18,'power':-.88,'sync':.62}.get(tag,.67)
  fx[frame*800:frame*800+len(audio)]+=audio*db(gain)
  record.append((frame/60,key,tag,old))
 scale=.78/np.max(abs(original))
 ref=wavfile.read(lab/'fx3.wav')[1]
 assert np.max(abs(np.rint(original*scale*32767)-ref))<=1
 assert len(record)==46
 return (fx*scale).astype('f'),record
def mix():
 fx,record=effects()
 cast,pet,floor,notes=performances(old_to_new)
 for time,e,file,*_ in notes:record.append((time,e,file,''))
 assert sum('Quasi' in e for _,e,*_ in notes)==2
 assert sum('voices4' in file for _,_,file,*_ in notes)==10
 print('All 46 card cues, 10 voice and 2 bark cues verified.',len(notes)-12,'footfalls.')
 (work/'events.tsv').write_text('sec\tsound\tsource\tframe\n'+''.join(
  f'{at:.5f}\t{event}\t{tag}\t{f}\n' for at,event,tag,f in sorted(record)),encoding='utf8')
 spot=fx+cast[:samples]+pet[:samples]+floor[:samples]
 wavfile.write(work/'effects.wav',sr,spot.astype('f'))
 rate,music=wavfile.read(work/'dance.wav')
 assert rate==sr and music.shape==spot.shape
 # Let the dog set up the reveal. Keep the last resolving chord clear for the logo.
 bed=music*curve([(0,.2),(.36,-2.9),(.82,-2.8),(1.19,1.15),(3.05,1.1),
   (3.29,-2.05),(5.41,-2.1),(6.08,-1.1),(8.94,-1),(9.4,.1),(9.7,-1.75),
   (10.4,-.1),(13.46,-.25),(14,.65),(15,-1),(17.9,-.88),(18.51,.58),
   (19.66,-1.8),(20.3,.64),(23.74,1.05),(24.23,-1),(26.15,-1),(26.4,1),
   (27.22,.5),(27.46,-2.92),(29.43,-2.2),(29.91,1.45),(32,1.45)])
 mix=lev(spot+bed,-15.35).astype('f')
 peak=np.max(abs(mix),axis=1)
 gain=np.minimum(1.,db(-1.95)/np.maximum(1e-5,ndimage.maximum_filter1d(peak,1870)))
 gain=ndimage.uniform_filter1d(gain,899)
 mix*=gain[:,None]
 assert abs(mix).max()<.82 and np.isfinite(mix).all()
 print('LUFS music, sfx, mix + peak dBFS:',*(round(meter.integrated_loudness(a),2) for a in [bed,spot,mix]),
       round(20*np.log10(abs(mix).max()),2))
 wavfile.write(work/'mix.wav',sr,mix)
if __name__=='__main__':mix()
