"""SFX only. The test player stays muted. Match the game's own audio events to film frames."""
from pathlib import Path
import subprocess as sp
import numpy as np
import imageio_ffmpeg as ff
import wave
from Cut import lab,cuts,cue,sound_log
lab.mkdir(parents=True,exist_ok=True)
sr=48000
samples=sr*60
stereo=np.zeros((samples,2),dtype=np.float64)
paths={p.stem:p for root in ['sfx','Card pack sounds'] for p in (Path('Assets/Resources/Audio')/root).glob('*') if p.suffix in ('.wav','.mp3')}
clips={}
def read(key):
 if key not in clips:
  data=sp.check_output([ff.get_ffmpeg_exe(),'-v','error','-i',str(paths[key]),'-ar',str(sr),'-ac','2','-f','f32le','-'])
  clips[key]=np.frombuffer(data,dtype='<f4').reshape((-1,2))
 return clips[key]
end={label:int(t*60) for label,first,t in cuts}
events=[]
def add(tag,source,key):
 if tag not in cue:return
 t,first=cue[tag]
 frame=int(t*60)+source-first
 if source<first or frame>=end[tag]:return
 events.append((frame,key,tag))
# Recorded actual game cue times. Use the same actor-local feedback for the staged avatars.
for take in ('packV3','displayAudioV2','powerB2','fpsV3'):
 for row in sound_log(take).read_text().splitlines():
  tag,f,key=row.split('\t')
  add(tag,int(f),key)
assert sum(tag=='solo' and key=='card_pickup' for _,key,tag in events)==7
assert sum(tag=='toss' and key=='card_throw' for _,key,tag in events)==7
assert sum(tag=='slab' and key=='card_shelf_place' for _,key,tag in events)==1
for i in (1,2,3):
 add('sync',89+34*i,'card_throw')
 add('sync',112+34*i,'card_shelf_place')
events.sort()
# Attenuate overlapping copies of the same sound as the whole pack flies into the hand.
for i,(frame,key,tag) in enumerate(events):
 start=frame*(sr//60)
 clip=read(key)
 scale=1.0/max(1,sum(1 for j,k,l in events if k==key and abs(frame-j)<15))**.58
 if key=='card_hand_scroll':scale*=.6
 stereo[start:start+len(clip)]+=clip*scale
peak=max(abs(stereo).max(),.001)
stereo*=.78/peak
with wave.open(str(lab/'fx3.wav'),'wb') as output:
 output.setnchannels(2);output.setsampwidth(2);output.setframerate(sr)
 output.writeframes(np.rint(stereo*32767).astype('<i2').tobytes())
(lab/'fx3-list.tsv').write_text(''.join(f'{frame}\t{tag}\t{key}\n' for frame,key,tag in events))
print('Effects only',len(events),'events',sorted(clips), 'peak',round(20*np.log10(abs(stereo).max()),2))
