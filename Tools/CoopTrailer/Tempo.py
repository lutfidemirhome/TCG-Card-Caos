import subprocess as sp, numpy as np, imageio_ffmpeg as ff
from pathlib import Path
for src in Path('Assets/Resources/Audio').rglob('*'):
 if src.suffix not in ('.wav','.mp3','.ogg'):continue
 a=np.frombuffer(sp.check_output([ff.get_ffmpeg_exe(),'-v','error','-i',str(src),'-ac','1','-ar','12000','-f','f32le','-']),dtype='f')
 print(src.name,len(a)/12000,'rms',round(np.mean(a*a)**.5,3),'peak',round(abs(a).max(),2))
 if len(a)<120000:continue
 x=np.lib.stride_tricks.sliding_window_view(a[:12000*65],600)[::60]
 spec=abs(np.fft.rfft(x*np.hanning(600),axis=1))
 print('level',np.round(np.mean(spec[:len(spec)//200*200].reshape(-1,200,301)**2,axis=(1,2))**.5,1))
 for freqs in [slice(1,7),slice(10,280)]:
  flux=np.maximum(0,np.diff(np.log1p(spec[:,freqs]),axis=0)).mean(axis=1);flux-=np.mean(flux)
  ac=np.correlate(flux,flux,'full')[len(flux)-1:]
  peaks=[i for i in range(60,321) if ac[i]>max(ac[i-1],ac[i+1])]
  print([(i,round(12000/i,2),round(ac[i]/ac[0],2)) for i in sorted(peaks,key=lambda i:-ac[i])[:6]])
  print('onsets',[(round(i*.005+.025,3))for i in range(15,1000) if flux[i]>=max(flux[i-10:i+11]) and flux[i]>np.std(flux)*2][:20])
