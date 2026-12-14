"""A short instrumental for the V3 picture. 120 BPM, 30 bars, D major.
Acoustic one-shots from VCSL (CC0). The bass, kick, room and arrangement are original.
The exported track stays in the capture workspace, never in the game's Resources.
"""
from pathlib import Path
import numpy as np
from scipy import signal
from scipy.io import wavfile
from functools import lru_cache
import pyloudnorm as pyln
import re
lab=Path('Library/CoopTrailer')
kit=lab/'score4'
audio=Path(__file__).resolve().parent/'Audio'
samples=audio/'score4'
sr=48000
N=sr*60
clock=np.arange(N)/sr
meter=pyln.Meter(sr)
rng=np.random.default_rng(1904)
def new():return np.zeros((N,2),np.float32)
def db(d):return 10**(d/20.)
def lev(a,level):return a*db(level-meter.integrated_loudness(a))
def filt(y,cut,kind='highpass',order=2):
 return signal.sosfilt(signal.butter(order,cut,btype=kind,fs=sr,output='sos'),y,axis=0).astype('f')
def tap(track,s,y,g,p=0):
 i=round(s*sr)
 if i<0:y=y[-i:];i=0
 if i>=N or not len(y):return
 y=y[:N-i]
 if y.ndim==1:y=y[:,None]
 track[i:i+len(y)]+=y*(g*np.sqrt([1-p,1+p]))
def ease(y,head=.001,tail=.025):
 y=y.copy()
 for k,n in enumerate([head,tail]):
  m=min(len(y),round(n*sr))
  if m:
   gain=np.sin(np.linspace(0,np.pi/2,m))**2
   if y.ndim==2:gain=gain[:,None]
   if k:y[-m:]*=gain[::-1]
   else:y[:m]*=gain
 return y
def speed(a,p):
 t=np.arange(0,len(a)-1,p)
 return np.interp(t,np.arange(len(a)),a).astype('f')
def room(a,sec,amount,seed):
 # Early reflections followed by a short damped stereo tail.
 gen=np.random.default_rng(seed)
 n=int(sec*sr)
 t=np.arange(n)/sr
 w=new()
 for ch in (0,1):
  impulse=filt(gen.normal(size=n),[210,6100],'bandpass')*np.exp(-7*t/sec)
  impulse[:int(.022*sr)]=0
  impulse/=np.linalg.norm(impulse)
  for dt,amp in [(0.014,.63),(.028,-.43),(.042,.42),(.066,.32)]:
   impulse[round((dt+.003*ch)*sr)]+=amp
  w[:,ch]=signal.oaconvolve(a[:,ch]*.73+a[:,1-ch]*.27,impulse)[:N]
 return a+w*amount
@lru_cache(None)
def sample(name):
 # Store only the original mix's prepared, mono 48 kHz instrument attacks.
 path=next(samples.glob(name+'*.wav'))
 fs,x=wavfile.read(path)
 assert fs==sr and x.ndim==1,path
 return x
def midi(key):
 return 12*(int(key[-1])+2)+{'C':0,'D':2,'E':4,'F':5,'G':7,'A':9,'B':11}[key[0]]+int('#' in key)
bank={}
for key,pattern in [('m','Marimba_'),('v','Vibes_'),('s','Strumstick_Finger_Str3'),('p','GPiano_'),('g','glock_')]:
 bank[key]=[(midi(re.search(r'_([A-G]#?\d)_',f.name)[1]),f.stem) for f in samples.glob(pattern+'*.wav')]
@lru_cache(None)
def tone(k,n):
 base,name=min(bank[k],key=lambda pair:abs(pair[0]-n))
 tuning=.12 if k=='g' else 0
 y=filt(speed(sample(name),2**((n-base-tuning)/12)),95)
 # Set the perceived attack rather than equalizing the peaks of dissimilar instruments.
 return y/(np.mean(y[:7200]**2)**.5+.0001)
def note(bus,t,k,n,g,dur,pan=0):
 y=tone(k,n)
 rel=min(dur*.53,{'g':.57,'s':.054,'v':.24,'p':.11,'m':.175}[k])
 tap(bus,t,ease(y[:round(dur*sr)],.0008,rel),g,pan)
def bass_note(t,n,dur,strength=1.):
 w=np.arange(round((dur+.047)*sr))/sr
 f=440*2**((n-69)/12)
 ph=2*np.pi*f*(w+.0009*(1-np.exp(-55*w)))
 pluck=np.sin(ph)+.46*np.sin(2*ph+.25)*np.exp(-3.5*w)+.26*np.sin(3*ph)*np.exp(-6*w)
 pluck+=np.exp(-21*w)*(.23*np.sin(5*ph)+.13*np.sin(7*ph))+.08*rng.normal(size=len(w))*np.exp(-150*w)
 y=np.tanh(1.55*pluck)*np.exp(-2.24*w)
 tap(low,t,ease(y,.0038,.048),strength)
def kit_hit(bus,t,k,v,pan=0,dur=.3,shift=1):
 y=speed(sample(k),shift*rng.uniform(.984,1.016))
 y=filt(y[:int(dur*sr)],120)
 tap(bus,t,ease(y,.0004,dur*.35),v/(np.mean(y[:3000]**2)**.5+.001),pan)
def pulse(t,v=1):
 a=np.arange(int(.35*sr))/sr
 th=2*np.pi*(54*a+2.08*(1-np.exp(-53*a))+.18*(1-np.exp(-350*a)))
 y=(np.sin(th)+.22*np.sin(2*th)*np.exp(-24*a))*np.exp(-14*a)
 y+=.29*filt(rng.normal(size=len(a)),[1200,5100],'bandpass')*np.exp(-130*a)
 tap(kick,t,ease(np.tanh(y*1.5),.0008,.08),v)
# Bass root, comp voicing, passing bass note. The final four beats resolve under the logo.
palette={
 'D':(38,[54,57,62,64],45),'B':(35,[54,57,62,66],42),'G':(31,[55,59,62,66],38),
 'A':(33,[55,59,61,64],40),'E':(40,[55,59,62,66],35),'F':(42,[57,61,64,69],37),
 'H':(35,[57,60,63,66],42),'S':(33,[55,57,62,64],40),
 'M':(31,[55,58,62,64],38),'J':(42,[54,57,62,64],45)}
form='D B G A D J G A B F G A D H E A G F E A D B G A E G J S A D'.split()
assert len(form)==30
# Lead phrases in sixteenths. Rests leave space for pack flips, barking and character calls.
tunes=[
 [(0,74),(3,78),(6,81),(10,78),(12,76),(14,74)],
 [(2,73),(4,74),(7,78),(10,71),(14,69)],
 [(0,71),(3,74),(6,78),(9,76),(12,74)],
 [(2,69),(5,71),(8,73),(11,76),(14,73)],
 [(0,74),(6,69),(9,71),(12,74),(14,76)],
 [(0,78),(4,81),(7,78),(10,76),(12,74)],
 [(0,71),(3,74),(7,78),(10,83),(14,81)],
 [(0,76),(4,73),(7,69),(12,73)],
 [(6,71),(9,74),(12,78),(15,81)],[(4,76),(10,73)],
 [(0,74),(4,71),(12,69),(14,71)],[(0,73),(4,76),(10,81),(12,76),(14,73)],
 [(0,74),(3,78),(6,81),(11,78),(14,74)],[(2,75),(5,78),(8,81),(11,84),(14,81)],
 [(0,83),(6,78),(9,76),(12,74)],[(0,73),(3,71),(6,69),(11,73),(14,76)],
 [(0,79),(3,78),(6,74),(10,71),(14,74)],[(0,76),(4,73),(6,69),(12,73)],
 [(0,71),(3,74),(6,76),(9,78),(12,83),(14,81)],[(0,76),(3,73),(6,69),(10,71),(12,73)],
 [(0,74),(3,78),(6,81),(10,83),(12,81),(14,78)],[(2,74),(4,78),(7,81),(10,83),(14,81)],
 [(0,79),(3,78),(6,74),(10,71),(12,69),(14,71)],[(0,73),(3,76),(7,69),(10,73)],
 [(0,71),(2,74),(11,76),(14,78)],[(0,79),(3,83),(6,81),(10,78),(12,76),(14,74)],
 [(0,78),(3,81),(6,86),(10,81),(12,78)],[(0,76),(4,74),(6,69),(10,74)],
 [(0,73),(6,76),(10,81),(12,85)],[(0,86),(2,81),(4,78),(6,81),(8,86)]]
def score():
 global low,kick
 kit.mkdir(exist_ok=True,parents=True)
 low=new();kick=new();back=new();hats=new();chords=new();strings=new();lead=new();sparkle=new()
 sub=np.arange(N)/sr
 for b,k in enumerate(form):
  sec=b*2.
  def at(n,feel=0.):return sec+n*.125+(.017 if n%2 else 0)+feel
  root,notes,fifth=palette[k]
  breakbar=b in (8,9,10,23,24)
  buildup=b in (3,7,11,15,19,25,28)
  peak=b in (0,1,2,4,5,6,12,13,14,16,17,18,20,21,22,26,27,28)
  gain=.72 if breakbar else 1
  kicks=([0,8] if b==29 else [0,10] if breakbar else [0,6,9,14] if b%4==2 else [0,6,8,11] if b%2 else [0,3,8,10])
  for j in kicks:pulse(at(j),gain*(1 if j in (0,8) else .78))
  for j in ([4] if b==29 else [4,12]):
   if b==24 and j==4:continue
   pos=at(j,.008+rng.normal()*.004)
   kit_hit(back,pos,'Snare2_stick' if breakbar else 'Snare2_HitSN_v3',.78 if breakbar else 1,.065,.24,1.09)
   if not breakbar:kit_hit(back,pos+.011,'Clap_rr'+str(1+b%3),.56,-.12,.24,1.04)
   if b in (2,6,14,18,21,26):kit_hit(hats,pos+.02,'Tamb2_Hit',.49,.4)
  if buildup and b not in (7,28):
   for j in [13,14,15]:kit_hit(back,at(j),'BongoH' if j<15 else 'BongoL',.38+(j-13)*.074,.38-(j-13)*.34,.19)
  for j in range(0,9 if b==29 else 16,2):
   if breakbar and (j%4==0 or b==24 and j<10):continue
   pos=at(j,.003+rng.normal()*.004)
   opened=j==14 and b%2 and not breakbar
   kit_hit(hats,pos,'HiHat_HitLoose' if opened else 'HiHat_HitC_v1',(.53 if j%4==0 else .85)*gain,-.34,.22 if opened else .1)
   if peak or buildup:
    for ii in [0,1]:kit_hit(hats,at(j+ii,-.009),'Mid_ShakerHighFaster_'+('Down' if ii==0 else 'Up'),(.48 if ii==0 else .27)*rng.uniform(.81,1.12),.43,.125)
  # Anticipations and octave skips in the bass.
  nxt=palette[form[(b+1)%30]][0]
  while nxt-root>7:nxt-=12
  while nxt-root< -7:nxt+=12
  bass=[(0,root,4),(6,fifth,1.45),(8,root+12,2.22),(11,fifth,1.7),(14,nxt-1,1.52)]
  if b%2:bass=[(0,root,4.45),(5,root+12,1.35),(8,fifth,2.41),(11,root,2.12),(14,nxt+1,1.43)]
  if breakbar:bass=[(0,root,6),(10,fifth,3)]
  if b==29:bass=[(0,root,5),(6,fifth,1.5),(8,root,7)]
  for j,n,dur in bass:bass_note(at(j,.005),n,.125*dur,(1.04 if j in (0,8) else .76)*gain)
  # Comp on the offbeats. Strum strings from high to low against the piano.
  stabs=[(0,.37),(6,.17),(10,.21),(14,.15)] if b%2==0 else [(0,.29),(3,.14),(7,.19),(12,.3)]
  if breakbar:stabs=[(0,.87),(10,.38)]
  if b==29:stabs=[(0,.46),(6,.17),(8,.99)]
  for j,length in stabs:
   for h,p in enumerate(notes):
    note(chords,at(j,h*.006+.002),'p',p,(1. if j==0 else .68)*rng.uniform(.88,1.04),length,.19+(.025*h))
   if not breakbar and j!=14:
    for h,p in enumerate(reversed(notes[1:])):
     note(strings,at(j,.014+h*.008),'s',p+12,.74 if j else .97,min(.36,length*.77),-.34)
  for idx,(j,n) in enumerate(tunes[b]):
   end=tunes[b][idx+1][0] if idx+1<len(tunes[b]) else 18
   dur=min(.6,(end-j)*.129) if b!=29 or j!=8 else .95
   pos=at(j,.004+rng.normal()*.003)
   v=(1 if j%4==0 else .85)*(.82 if breakbar or b in (27,28) else 1.)
   note(lead,pos,'m',n,v,dur,-.055)
   note(lead,pos+.011,'v',n,.43*v,dur+.09,.11)
   if idx==0 or j in (6,12) and peak:note(sparkle,pos+.014,'g',n+12 if n<80 else n,.6*v,dur+.29,.29)
   if b in (2,4,6,12,16,20,25,26,29):note(lead,pos+.009,'p',n-12,.48*v,dur,.0)
 for a,level in [(kick,-21.4),(low,-22.4),(back,-23.7),(hats,-29.4),(chords,-23.35),(strings,-30.5),(lead,-22.7),(sparkle,-34.2)]:
  a[:]=lev(a,level)
 release=np.zeros(N)
 env=np.maximum(abs(kick[:,0])-.015,0)
 from scipy.ndimage import maximum_filter1d
 release=signal.sosfilt(signal.butter(1,6,fs=sr,output='sos'),maximum_filter1d(env,1900))
 pump=(1-.51*np.clip(release,0,.7))[:,None]
 dry=kick+low*pump+room(back+hats,.54,.106,11)
 band=chords+strings
 melody=lead+sparkle
 answer=new()
 tap(answer,.375,melody[:,::-1],.107,.34)
 tap(answer,.75,melody[:,::-1],.047,-.23)
 band=room(band,.87,.135,22)+room(melody+answer,1.08,.163,14)
 out=dry+band*pump
 out=filt(out,32,'highpass')
 out=ease(np.tanh(out*1.20),.004,.40)
 out=lev(out,-21)
 print('Music LUFS / peak',meter.integrated_loudness(out),20*np.log10(np.max(abs(out))))
 wavfile.write(kit/'shop-theme.wav',sr,out.astype('f'))
if __name__=='__main__':score()
