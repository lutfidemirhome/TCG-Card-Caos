"""32-second 'Wasn't me!' cut. Each beat is exactly 24 frames at 150 BPM."""
from pathlib import Path
from dataclasses import dataclass
import numpy as np

lab=Path('Library/CoopTrailer')
work=lab/'social5'
work.mkdir(exist_ok=True)
folders={'Intro':'welcome','Fps':'solo toss','Pack':'pack','Case':'line1 slab line2 wall',
         'Skills':'power','Stairs':'steps','Upper':'level summit dog','Final':'sync cheer close'}
src={label:lab/('phone'+d) for d,cl in folders.items() for label in cl.split()}

@dataclass(frozen=True)
class Shot:
 tag: str
 start: int
 stop: int
 first: int
 last: int
 def media(self,n):
  assert self.start<=n<self.stop
  return self.first+round((n-self.start)*(self.last-self.first)/(self.stop-self.start-1))
 def when(self,f):
  return self.start+(f-self.first)*(self.stop-self.start-1)/(self.last-self.first)

def cut(tag,start,stop,first,last=None):
 a,b=round(60*start),round(60*stop)
 return Shot(tag,a,b,first,first+b-a-1 if last is None else last)

# Repeat the overhead view with a clear floor after the last card.
timeline=[
 cut('dog',0,1.2,132),cut('welcome',1.2,3.2,227,413),
 cut('welcome',3.2,5.6,24),cut('solo',5.6,7.6,2,144),
 cut('toss',7.6,9.2,2,118),cut('pack',9.2,9.6,12,61),
 cut('pack',9.6,12.8,130),cut('pack',12.8,13.6,382),
 cut('line1',13.6,15.6,16,203),cut('line2',15.6,16.4,135,197),
 cut('slab',16.4,18.4,16,203),cut('power',18.4,20.8,184,359),
 cut('steps',20.8,24,24,259),cut('sync',24,26.4,110),
 cut('cheer',26.4,27.2,0,163),cut('cheer',27.2,29.6,164),
 cut('close',29.6,31.8,19),cut('dog',31.8,32,120)]
# Two more panels slide into the staircase scene on the beat.
panels=[cut('level',22,24,63),cut('summit',22.4,24,24)]
index=[item for item in timeline for _ in range(item.start,item.stop)]
assert len(index)==1920 and all(a.stop==b.start for a,b in zip(timeline,timeline[1:]))

def path(tag,f):
 return src[tag]/f'{tag}_{f:04d}.jpg'
def find_time(tag,frame):
 for s in timeline+panels:
  if s.tag==tag and s.first<=frame<=s.last:return s.when(frame)
 return None
if __name__=='__main__':
 for s in timeline+panels:
  files=[path(s.tag,s.media(i)) for i in range(s.start,s.stop)]
  assert all(f.exists() for f in files) and len(set(files))==len(files),s
 print(len(index),'frames and',len(panels),'additional angles checked.')
