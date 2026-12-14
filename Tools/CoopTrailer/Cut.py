from pathlib import Path
from PIL import Image
import subprocess as sp, imageio_ffmpeg as ff
lab=Path('Library/CoopTrailer')
ffmpeg=ff.get_ffmpeg_exe()
# Label, first source frame, exclusive out point in the edit (seconds).
cuts=[
 ('welcome',0,7),('solo',4,9.5),
 ('fit',21,14.5),('pack',11,21.5),('line1',13,25),('slab',13,28.5),('line2',136,29.5),
 ('wall',91,31),('power',131,36.5),('toss',2,38.5),('steps',0,43),('level',63,45),('summit',27,46.5),
 ('dog',21,49.5),('sync',81,52.5),('cheer',0,57.75),('close',20,60)]
folders={'fit':'wardrobe','pack':'reveal','sync':'finish'}
revised={'welcome':'introV3','solo':'fpsV3','toss':'fpsV3','steps':'stairsV3','cheer':'endV3','power':'powerB2',
         'pack':'packV3','sync':'crewV3','level':'upperV3','summit':'upperV3','dog':'upperV3'}
for name in ('line0','line1','line2','slab','japan','wall'): folders[name]='display'
for name in ('victory','vista','close'):folders[name]='finish'
frames=[]
cue={}
for label,n,end in cuts:
 folder=lab/revised.get(label,folders.get(label,'team')+'QHD')
 cue[label]=(len(frames)/60,n)
 for j in range(int(end*60)-len(frames)):
  frames.append(folder/f'{label}_{n+j:04d}.jpg')
assert len(frames)==3600
def sound_log(take):
 local=lab/take/'sound.tsv'
 if take=='displayAudioV2' and (lab/'displayQHD'/'sound.tsv').is_file():
  local=lab/'displayQHD'/'sound.tsv'
 return local if local.is_file() else Path(__file__).resolve().parent/'Audio'/'events'/(take+'.tsv')
color=['-pix_fmt','yuv420p','-color_range','tv','-colorspace','bt709','-color_primaries','bt709','-color_trc','bt709']
def h264(q):
 return ['-c:v','h264_nvenc','-profile:v','high','-level:v','4.2','-preset','p6','-tune','hq','-rc','vbr','-cq',str(q),'-b:v','45M','-maxrate','68M','-bufsize','136M','-bf','3','-g','120','-spatial_aq','1','-aq-strength','7',*color]
if __name__=='__main__':
 assert all(f.is_file() for f in frames)
 for k in range(len(frames)):
  with Image.open(frames[k]) as original: assert original.size==(2560,1440)
 cmd=[ffmpeg,'-v','error','-y','-threads','6','-f','image2pipe','-framerate','60','-vcodec','mjpeg','-i','pipe:0',
     '-vf','scale=1920:1080:flags=lanczos+accurate_rnd:in_range=full:out_range=tv:in_color_matrix=bt601:out_color_matrix=bt709,format=yuv420p,eq=saturation=1.065:contrast=1.025:brightness=0.004',
     *h264(13),'-bsf:v','h264_metadata=colour_primaries=1:transfer_characteristics=1:matrix_coefficients=1','-an','-movflags','faststart',str(lab/'clean3.mp4')]
 with sp.Popen(cmd,stdin=sp.PIPE) as proc:
  for k,path in enumerate(frames):
   proc.stdin.write(path.read_bytes())
   if k%300==0:(lab/'edit3.progress').write_text(str(k))
  proc.stdin.close()
  if proc.wait(): raise RuntimeError('Encoding failed')
 print('3600 frames rendered')
