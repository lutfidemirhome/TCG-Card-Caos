from pathlib import Path
import sys,subprocess as sp,re
from PIL import Image, ImageDraw
import imageio_ffmpeg as ff
lab=Path('Library/CoopTrailer')
exe=ff.get_ffmpeg_exe()
src=lab/sys.argv[1]
out=lab/(src.stem+'-sheet.jpg')
times=list(map(float,sys.argv[2:])) if len(sys.argv)>2 else [i+.51 for i in range(60)]
cols=3 if len(times)<=12 else 5
w=426 if cols==3 else 268
h=round(w*9/16)
proof=Image.new('RGB',(cols*w,((len(times)+cols-1)//cols)*(h+16)))
def stamp(im,j,sec):
 x,y=j%cols*w,j//cols*(h+16)
 proof.paste(im.resize((w,h)),(x,y));ImageDraw.Draw(proof).text((x+3,y+h),str(round(sec,2)),'white')
if len(times)<16:
 for j,t in enumerate(times):
  data=sp.check_output([exe,'-v','error','-ss',str(t),'-i',str(src),'-an','-frames:v','1','-vf',f'scale={w}:{h}:flags=area','-pix_fmt','rgb24','-f','rawvideo','-'])
  stamp(Image.frombytes('RGB',(w,h),data),j,t)
else:
 with sp.Popen([exe,'-v','error','-i',str(src),'-an','-vf',f'fps=1,scale={w}:{h}:flags=area','-pix_fmt','rgb24','-f','rawvideo','-'],stdout=sp.PIPE) as p:
  for j,t in enumerate(times):
   data=p.stdout.read(w*h*3)
   stamp(Image.frombytes('RGB',(w,h),data),j,t)
proof.save(out,quality=92)
