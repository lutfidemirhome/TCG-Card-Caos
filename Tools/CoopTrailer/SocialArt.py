"""Lettering and animated cut-ins for the vertical dog short. No additional sound cues."""
from PIL import Image,ImageDraw,ImageFont,ImageFilter
from functools import lru_cache
from pathlib import Path
import math
import numpy as np
from SocialCut import work,lab
from Titles import face

navy='#091635'; white='#fffdf3';sun='#ffca1b'
L=Image.Resampling.LANCZOS
B=Image.Resampling.BICUBIC
def sat(v):return max(0,min(1,v))
def smooth(v):
 x=sat(v)
 return x*x*(3-2*x)
def back(v):
 t=sat(v)-1
 return 1+2.7*t**3+1.7*t**2
def stamp(bg,im,x,y,w=None,angle=0,alpha=1):
 if alpha<=.002 or w is not None and w<4:return
 if w and round(w)!=im.width:im=im.resize((round(w),max(1,round(w*im.height/im.width))),L)
 if angle:im=im.rotate(angle,B,expand=True)
 mask=im.getchannel('A')
 if alpha<1:mask=mask.point(lambda a:a*alpha)
 bg.paste(im,(round(x-im.width/2),round(y-im.height/2)),mask)

@lru_cache(None)
def bubble(msg):
 s=2;w=786 if msg.startswith('Was') else 582
 art=Image.new('RGBA',((w+60)*s,333*s));d=ImageDraw.Draw(art)
 for offset,c,pad in [(14,navy,11),(0,navy,12),(0,'#ffc539',4),(0,white,0)]:
  x=30;y=37+offset
  d.rounded_rectangle(((x-pad)*s,(y-pad)*s,(x+w+pad)*s,(y+175+pad)*s),radius=82*s,fill=c)
  if msg=='Again?':
   d.polygon([((w*.46-pad)*s,(y+23)*s),((w*.54-pad*.36)*s,(y-40-pad)*s),
              ((w*.63+pad)*s,(y+23)*s)],fill=c)
  else:
   d.polygon([((w*.43-pad)*s,(y+153)*s),((w*.51-pad*.62)*s,(y+246+pad)*s),
              ((w*.61+pad)*s,(y+153)*s)],fill=c)
 # Blue paw on a gold medallion with four distinct toe pads.
 d.ellipse((53*s,60*s,181*s,188*s),sun,navy,5*s)
 d.ellipse((86*s,114*s,148*s,158*s),navy)
 for cx,cy,rx,ry in [(79,114,9,13),(101,95,11,15),(132,95,11,15),(154,114,9,13)]:
  d.ellipse(((cx-rx)*s,(cy-ry)*s,(cx+rx)*s,(cy+ry)*s),navy)
 ft=ImageFont.truetype(face,114*s)
 d.text(((w*.5+103)*s,122*s),msg,font=ft,fill=navy,anchor='mm',stroke_width=s,stroke_fill=navy)
 return art.rotate(4,B,expand=True).resize((w+80,390),L)

def sparkle(frame,x,y,r,fill=sun):
 d=ImageDraw.Draw(frame)
 for color,k,dz in [(navy,1.17,3),(fill,1,0),('#ffffe3',.62,0)]:
  points=[]
  for i in range(8):
   a=i*math.pi*.25
   h=r*k*(.27 if i%2 else 1)
   points.append((x+.76*h*math.cos(a),y+dz+h*math.sin(a)))
  d.polygon(points,fill=color)

def bark(frame,n):
 if n>=68:return
 t=smooth((n-62)/6)
 stamp(frame,bubble('Wasn’t me!'),512,304+46*(1-back((n+3)/10))-200*t,730+55*back((n+2)/12),alpha=1-t)
 if 25<=n<=54:
  frac=back((n-25)/8)*(1-smooth((n-44)/10))
  d=ImageDraw.Draw(frame)
  for i in range(3):
   a=(i-1)*.47-.24
   x=790+math.cos(a)*65;y=713+math.sin(a)*65
   for k,c in [(1.15,navy),(1,sun)]:
    span=(114 if i==1 else 87)*frac**.7*k
    pts=[(x+dx*math.cos(a)-dy*math.sin(a),y+dx*math.sin(a)+dy*math.cos(a))
     for dx,dy in [(-9 if k>1 else 5,0),(span,-span*.19*k),(span*.91,span*.18*k)]]
    if frac>.1:d.polygon(pts,c)

@lru_cache(None)
def card(key):
 path=next(Path('Assets/Art/Cards').glob('*/*/*_'+key+'_1.png'))
 im=Image.open(path).convert('RGBA')
 mat=Image.new('RGBA',(1064,1474))
 d=ImageDraw.Draw(mat)
 d.rounded_rectangle((0,0,1063,1473),radius=54,fill=navy)
 d.rounded_rectangle((11,11,1052,1462),radius=47,fill=white)
 mat.alpha_composite(im,(20,20))
 return mat

@lru_cache(None)
def badge(text,gold):
 # Layered hard shadows echo the title art, with a compact outline for phones.
 ft=ImageFont.truetype(face,310)
 x0,y0,x1,y1=ft.getbbox(text)
 w=x1-x0+160;h=y1-y0+172
 pos=(80-x0,74-y0)
 im=Image.new('RGBA',(w,h));d=ImageDraw.Draw(im)
 for dy,sz,c in [(17,49,'#08122d'),(8,45,'#2975dd'),(0,39,'#081633'),
                 (6,18,navy),(8,4,'#a9530c' if gold else '#2167b2'),(-2,4,'#ffffe1')]:
  d.text((pos[0],pos[1]+dy),text,font=ft,fill=c,stroke_width=sz,stroke_fill=c)
 mask=Image.new('L',(w,h));ImageDraw.Draw(mask).text(pos,text,font=ft,fill=255)
 tones=('#fffca6','#ffed43','#ffd725','#ffbc15','#ff911a') if gold else ('#ffffff','#ffffff','#fffef3','#dcf8ff','#a6d5ff')
 strip=Image.new('RGB',(1,5));strip.putdata([tuple(bytes.fromhex(c[1:])) for c in tones])
 gradient=strip.resize((w,y1-y0),B)
 im.paste(gradient,(0,74),mask.crop((0,74,w,74+y1-y0)))
 return im.crop(im.getbbox())

@lru_cache(None)
def asset(name):
 return Image.open(lab/'art'/f'{name}.png').convert('RGBA')

def hit(bg,img,n,first,last,y,w,angle=0,x=516):
 if not first<=n<last:return
 enter=back((n-first+1)/12);out=smooth((n-last+7)/7)
 stamp(bg,img,x,y+46*(1-enter)-32*out+5*math.cos(.085*(n-first)),
       w*(.52+.48*enter-.13*out),angle+(1-enter)*6,min(1-out,sat((n-first+1)/4)))

@lru_cache(None)
def endart():
 # Bespoke blue halftone burst. Keep the centre brighter than the surroundings.
 y,x=np.mgrid[0:1920,0:1080].astype('f')
 x-=540;y-=866
 r=np.hypot(x/760,y/1140)
 angle=np.arctan2(y,x)
 rays=((np.sin(18*angle+.5)>.24)*.124+(np.sin(36*angle+.52)>.95)*.057)
 val=np.clip(1.07-r+rays-.07*np.sin(5*angle+.3)*r,0,1.1)
 points=(((x+y)%24-12)**2+((y-x)%24-12)**2<(np.minimum(7*r+1,9))**2)
 val-=points*.064
 rgb=np.stack([7+val*19,19+val*112,53+val*180],axis=-1)
 return Image.fromarray(np.clip(rgb,0,255).astype('uint8'))

@lru_cache(None)
def logo():
 im=Image.open('Assets/UI/MainMenu/Art/tcg_demo_logo.png').convert('RGBA')
 return im.crop(im.getbbox())

def endcard(bg,n):
 t=n-1776
 blend=smooth((t+1)/10)*(1-smooth((t-132)/8))
 bg.paste(endart(),(0,0),Image.new('L',bg.size,int(255*blend)))
 for i,(x,y,r) in enumerate([(140,397,46),(858,293,27),(905,1099,44),(224,1279,39),
               (796,1464,42),(101,883,51),(947,639,26),(352,1540,23),(556,228,24)]):
  if 8<t<127:sparkle(bg,x,y,max(2,r*(.68+.31*math.cos(t*.129+i))*back((t-8)/16)),sun if i%3 else '#80eaff')
 # Three actual cards in a fan behind the logo.
 for k,a in [('aqualyss',1),('ashmane',-1),('kravolt',0)]:
  v=back((t-3)/22)
  x=528-a*v*226
  y=866-345*v+abs(a)*70+6*math.cos(.064*t+a)
  spin=a*v*(19+5*math.sin(.036*t))
  if v>0:stamp(bg,card(k),x,y,303*(.8+.2*v),spin,blend)
 v=back((t+1)/18)
 stamp(bg,logo(),526,865+85*(1-v)+7*math.sin(t*.066),812*(.52+.48*v),alpha=blend)
 hit(bg,asset('network'),n,1798,1907,1242,773)
 hit(bg,badge('ON STEAM',False),n,1824,1907,1393,376,-1.25)
