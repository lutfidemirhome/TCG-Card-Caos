from PIL import Image,ImageDraw,ImageFont
import numpy as np, math
from pathlib import Path
lab=Path('Library/CoopTrailer')
art=lab/'art'
art.mkdir(exist_ok=True)
face='Assets/TextMesh Pro/Fonts/Baloo2-ExtraBold.ttf'
# Small moving captions fit between the nameplates, hand and HUD.
titles=[
 ('crew','4-PLAYER','CO-OP',.32,3.01,933,994),
 ('count','10,000+','CARDS',4.32,6.94,198,1028),
 ('graded','GRADED','TCG CARDS',25.26,28.40,158,1024),
 ('sets','COMPLETE','THE SET',28.73,30.94,894,1040),
 ('levels','FOUR','FLOORS',42.98,45.10,884,928),
 ('network','ONLINE','CO-OP',58.07,60,840,864)]
def title(word,word2,out):
 s=3
 font=ImageFont.truetype(face,160*s)
 width=round(font.getlength(word+' '+word2))
 w=width+240*s
 h=245*s
 txt=Image.new('RGBA',(w,h))
 x=120*s;y=166*s
 def string(draw,dx,dy,color,stroke):
  draw.text((x+dx*s,y+dy*s),word+' '+word2,font=font,fill=color,anchor='ls',stroke_width=stroke*s,stroke_fill=color)
 d=ImageDraw.Draw(txt)
 for dy,col,stroke in [(11,'#070e27',22),(4,'#123877',20),(-1,'#398bff',17),(-2,'#08152e',14),(0,'#08152e',14),(6,'#08152e',12),(6,'#a95512',3),(-1,'#fff6ae',2)]:
  string(d,0,dy,col,stroke)
 mask=Image.new('L',(w,h));string(ImageDraw.Draw(mask),0,0,255,0)
 # Text color and rim echo the official logo and the in-game player labels.
 def grad(stops):
  return np.stack([np.interp(np.arange(h)/s,[34,73,107,110,165,181],v)for v in zip(*stops)],-1).astype('uint8')
 warm=grad([(255,255,232),(255,243,119),(255,226,66),(255,209,39),(255,154,16),(251,129,24)])
 ice=grad([(255,255,255),(255,255,255),(254,255,255),(246,252,255),(195,225,255),(126,188,252)])
 split=round(x+font.getlength(word+' ')-5*s)
 fill=Image.new('RGB',(w,h))
 fill.paste(Image.fromarray(warm[:,None,:]).resize((split,h)),(0,0))
 fill.paste(Image.fromarray(ice[:,None,:]).resize((w-split,h)),(split,0))
 txt.paste(fill,(0,0),mask)
 def star(x,y,r):
  for rr,col,offset in [(r+9,'#08152e',3),(r,'#ffba1c',0),(r*.62,'#fff7a5',-2)]:
   pts=[]
   for j in range(8):
    a=j*math.pi/4
    radius=rr if j%2==0 else rr*.36
    pts.append(((x+.8*radius*math.cos(a))*s,(y+offset+radius*math.sin(a))*s))
   d.polygon(pts,fill=col)
 star(57,108,40);star(w/s-57,125,39)
 txt=txt.rotate(2.5,Image.Resampling.BICUBIC,expand=True)
 txt=txt.crop(txt.getbbox())
 txt.thumbnail((2050,500),Image.Resampling.LANCZOS)
 txt.save(art/(out+'.png'))
def rays():
 y,x=np.mgrid[0:1080,0:1920].astype('float32')
 x-=933;y-=432
 theta=np.arctan2(y,x)
 r=np.sqrt((x/1040)**2+(y/750)**2)
 spokes=(np.sin(theta*19+0.15)>.25)*np.maximum(1-r*.91,0)
 c=np.zeros((1080,1920,4),dtype=np.uint8)
 c[:,:,0]=9+spokes*17
 c[:,:,1]=19+spokes*66
 c[:,:,2]=57+spokes*121
 c[:,:,3]=np.clip(135+r*45,130,200)
 Image.fromarray(c).save(art/'rays.png')
if __name__=='__main__':
 for name,w1,w2,*_ in titles:title(w1,w2,name)
 rays()
