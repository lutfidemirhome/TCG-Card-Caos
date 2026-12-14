"""Vertical V4. Compose the graphics and convert to Rec. 709 in one encoding pass."""
from pathlib import Path
from PIL import Image,ImageDraw,JpegImagePlugin
import subprocess as sp
import numpy as np
import sys
from Cut import cuts,sound_log
from Deliver import compose,exe,logo
from Titles import art,lab,titles
from Verify import verify

groups={
 'Intro':'welcome', 'Fps':'solo toss', 'Menu420':'fit','Pack':'pack',
 'Case':'line1 slab line2 wall','Skills':'power','Stairs':'steps',
 'Upper':'level summit dog','Final':'sync cheer close'
}
root={k:lab/('phone'+d) for d,items in groups.items() for k in items.split()}
master=lab/'master4.mp4'
phone=lab/'phone4.mp4'
def portrait_layers():
 # Aim the rays at the logo in the taller logo lock-up.
 y,x=np.mgrid[0:1920,0:1080].astype('float32')
 x-=540;y-=832
 r=np.hypot(x/750,y/1210)
 light=(np.sin(np.arctan2(y,x)*19+.15)>.25)*np.maximum(1.-r*.91,0)
 mask=np.stack([9+light*17,19+light*66,57+light*121,np.clip(136+r*42,135,200)],axis=-1)
 path=art/'portrait'
 path.mkdir(exist_ok=True)
 Image.fromarray(mask.astype('uint8')).save(path/'rays.png')
 # Keep below the camera cut-out and above common social-app captions.
 layout={'crew':(1406,825),'count':(351,823),'graded':(303,839),
         'sets':(1360,842),'levels':(1365,807),'network':(1242,798)}
 layers=[(art/(name+'.png'),start,end,*layout[name]) for name,_,__,start,end,_,___ in titles]
 layers[-1:-1]=[(path/'rays.png',57.75,60,960,1080),(logo,57.75,60,828,796)]
 return layers
def source_frames():
 files=[]
 for label,first,end in cuts:
  take=root[label]
  if label!='fit':assert (take/'pass-1').exists(),take
  for j in range(round(60*end)-len(files)):
   files.append(take/f'{label}_{first+j:04d}.jpg')
 assert len(files)==3600
 for src in files:
  with Image.open(src) as im:
   assert im.size==(1080,1920) and JpegImagePlugin.get_sampling(im)==2,src
 return files
def render():
 files=source_frames()
 # Every original audio cue stays on the identical frame, including the two barks.
 for a,b in [('phonePack','packV3'),('phoneFps','fpsV3'),('phoneSkills','powerB2'),('phoneCase','displayAudioV2')]:
  def events(d):return sorted(sound_log(d).read_text().splitlines())
  assert events(a)==events(b),a
 src=['-threads','6','-f','image2pipe','-framerate','60','-vcodec','mjpeg','-i','pipe:0']
 vf='scale=1080:1920:in_range=full:out_range=tv:in_color_matrix=bt601:out_color_matrix=bt709:flags=lanczos+accurate_rnd,format=yuv420p,setsar=1,eq=saturation=1.065:contrast=1.025:brightness=0.004'
 cmd=compose(src,master,portrait_layers(),vf)
 for flag,value in [('-map','1:a:0'),('-b:v','17M'),('-maxrate','26M'),('-bufsize','50M'),('-cq','18')]:
  if flag=='-map':cmd[cmd.index('1:a')]=value
  else:cmd[cmd.index(flag)+1]=value
 cmd+=['-bsf:v','h264_metadata=colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1',
  '-c:a','copy','-movflags','+faststart','-progress',str(lab/'phone4.progress'),str(phone)]
 with sp.Popen(cmd,stdin=sp.PIPE) as proc:
  for f in files:proc.stdin.write(f.read_bytes())
  proc.stdin.close()
  if proc.wait():raise RuntimeError('Vertical render failed')
def qc():
 assert verify(phone.name,portrait=True)
 def audio_hash(f):
  return sp.check_output([exe,'-v','error','-i',str(f),'-map','0:a:0','-c:a','copy','-f','hash','-hash','sha256','-']).strip()
 assert audio_hash(master)==audio_hash(phone)
 print('Audio bitstream identical to V4 Music.',audio_hash(phone),flush=True)
def proof():
 # Generate frames from the deliverable, including the first and last logo holds.
 times=[.99,2.69,5.9,8.87,10.93,12.51,15.8,17.53,19.86,21.3,
        22.9,24.1,26.53,27.93,30.1,34.63,37.24,39.8,41.65,42.72,
        44.26,45.8,48.90,50.26,51.94,53.85,55.84,57.25,58.6,59.55]
 w,h=187,332
 grid=Image.new('RGB',(w*6,(h+16)*5))
 draw=ImageDraw.Draw(grid)
 pick='+'.join(f'eq(n\\,{round(t*60)})' for t in times)
 cmd=[exe,'-v','error','-i',str(phone),'-vf',f'select={pick},scale={w}:{h}:flags=area','-fps_mode','passthrough','-pix_fmt','rgb24','-f','rawvideo','-']
 with sp.Popen(cmd,stdout=sp.PIPE) as p:
  for i,sec in enumerate(times):
   frame=Image.frombytes('RGB',(w,h),p.stdout.read(3*h*w))
   xx=i%6*w;yy=i//6*(h+16);grid.paste(frame,(xx,yy));draw.text((xx+3,yy+h),str(sec),fill='white')
  assert p.wait()==0
 grid.save(lab/'phone4-review.jpg',quality=95)
if __name__=='__main__':
 if '--qc' not in sys.argv:render()
 qc()
 proof()
