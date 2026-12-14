"""Render the title track over the picture lock, mix the stereo track and verify timebases."""
import subprocess as sp
import imageio_ffmpeg as ff
import sys, os
from pathlib import Path
from Titles import titles,art,lab
from PIL import Image
exe=ff.get_ffmpeg_exe()
source=lab/'clean3.mp4'
logo=Path("Assets/UI/MainMenu/Art/tcg_demo_logo.png")
smoke='--test' in sys.argv
inp=['-f','lavfi','-i','color=0x4b5880:s=1920x1080:r=60:d=60'] if smoke else ['-i',str(source)]
assets=[(art/(label+'.png'),t0,t1,y,w) for label,_,__,t0,t1,y,w in titles]
assets.insert(-1,(logo,57.75,60,446,798))
assets.insert(-2,(art/'rays.png',57.75,60,540,1920))
def compose(inputs=inp,sound=lab/'fx3.wav',layers=assets,pre_filter=None):
 cmd=[exe,'-hide_banner','-loglevel','error','-y','-filter_complex_threads','6',*inputs,'-i',str(sound)]
 nodes=['[0:v]'+pre_filter+'[base]'] if pre_filter else []
 last='base' if pre_filter else '0:v'
 for i,(file,a,b,y,width) in enumerate(layers):
  idx=i+2
  fps=60
  a=round(a*60)/60;b=round(b*60)/60
  duration=b-a
  cmd+=['-loop','1','-framerate','60','-t',str(duration),'-i',str(file)]
  effects='format=rgba'
  if file.stem=='rays':
   effects+=',fade=t=in:st=0:d=0.24:alpha=1'
   motion='0'
  else:
   # A short overshoot to punctuate the hit. Keep the caption stationary for reading.
   motion=f'4*sin(4.7*(t-{a}))+28*exp(-23*(t-{a}))'
   pop='if(lt(n,9),0.53+0.55*sin(n*PI/18),if(lt(n,16),1+0.08*cos((n-9)*PI/14),1))'
   effects+=f",scale=w='2*round({width}*({pop})/2)':h=-2:flags=lanczos:eval=frame,fade=t=in:st=0:d=.08:alpha=1"
   if b<60:effects+=f',fade=t=out:st={duration-.12:.6f}:d=0.10:alpha=1'
  nodes.append(f"[{idx}:v]{effects},setpts=PTS-STARTPTS+{round(a*fps)}/60/TB[g{i}]")
  nodes.append(f"[{last}][g{i}]overlay=x='(main_w-overlay_w)/2':y='{y}-overlay_h/2+{motion}':eof_action=pass:repeatlast=0:format=yuv420[v{i}]")
  last='v'+str(i)
 nodes.append(f'[{last}]fade=t=out:st=59.68:d=0.32,format=yuv420p[picture]')
 cmd+=['-filter_complex',';'.join(nodes).replace('d=.08','d=0.08'),'-map','[picture]','-map','1:a','-t','60','-c:v','h264_nvenc','-preset','p2' if smoke else 'p6','-tune','hq','-rc','vbr','-cq','16','-b:v','36M','-maxrate','60M','-bufsize','100M','-profile:v','high','-level:v','4.2','-pix_fmt','yuv420p','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709','-color_range','tv','-g','120','-bf','3','-spatial_aq','1','-aq-strength','7']
 return cmd
audio=['-bsf:v','h264_metadata=colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1','-af','volume=0dB','-c:a','aac','-b:a','256k','-ac','2','-ar','48000','-movflags','+faststart']
if __name__=='__main__':
 if not smoke:
  sp.run([exe,'-loglevel','error','-y',*inp,'-i',str(lab/'fx3.wav'),'-map','0:v','-map','1:a','-c:v','copy',*audio,str(lab/'clean3-fx.mp4')],check=True)
 out=lab/('trial.mp4' if smoke else 'master3.mp4')
 cmd=compose()+audio+['-progress',str(lab/'titles3.progress'),str(out)]
 sp.run(cmd,check=True)
 print(out,round(out.stat().st_size/1e6,2))
