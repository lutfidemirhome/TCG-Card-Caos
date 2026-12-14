from PIL import Image,ImageDraw
from pathlib import Path
import sys,math
lab=Path('Library/CoopTrailer')
place=lab/sys.argv[1]
w=int(sys.argv[2]); cols=int(sys.argv[3]);files=sorted(place.glob(sys.argv[4] if len(sys.argv)>4 else '*.jpg'))[::int(sys.argv[5]) if len(sys.argv)>5 else 1]
h=round(w*9/16)
out=Image.new('RGB',(cols*w,(h+15)*math.ceil(len(files)/cols)))
for i,p in enumerate(files):
 im=Image.open(p);im.draft('RGB',(w,h));im=im.resize((w,h));x=i%cols*w;y=i//cols*(h+15);out.paste(im,(x,y));ImageDraw.Draw(out).text((x+3,y+h),p.stem,'white')
out.save(lab/'sheet.jpg',quality=91)
