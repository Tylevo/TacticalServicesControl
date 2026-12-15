"""TSC harness foley. Render mono PCM at 48 kHz, fixed 44 byte WAV headers.
Requires Python 3, NumPy and SciPy. No external source recordings.
Run with an output folder argument. Filming and game use the same masters.
"""
import sys, pathlib
import numpy as np
from scipy import signal
from scipy.io import wavfile
R=48000
out=pathlib.Path(sys.argv[1]);out.mkdir(parents=True,exist_ok=True)
def stamp(a,t,w):
 n=int(t*R)
 if n<len(a):a[n:min(len(a),n+len(w))]+=w[:len(a)-n]
def band(x,lf,hf):
 z=signal.sosfilt(signal.butter(2,[lf,hf],fs=R,btype='bandpass',output='sos'),x)
 return z/(np.std(z)+1e-8)
def time(d):return np.arange(round(d*R))/R
def start(n,d):
 global y,rng,name
 name=n;rng=np.random.default_rng(sum(ord(c)*17**i for i,c in enumerate(n)))
 y=time(d)*0
def cloth(t,d,level,hz,stiffness=.5,draw=0):
 # The moving contact first compresses a fold, then rubs the ribs and lifts off.
 x=time(d);a=x/d
 def rand(lo,hi):return band(rng.normal(size=len(x)),lo,hi)
 speed=np.sin(np.pi*a**rng.uniform(.62,1.4))**.85
 fray=np.interp(x,np.linspace(0,d,int(75*d)),rng.uniform(.2,1.2,int(75*d)))
 rumple=np.interp(x,np.linspace(0,d,int(19*d)),rng.uniform(.08,1.3,int(19*d)))
 gr=(.64+.36*fray)*np.maximum(.012,speed*(.37+.63*rumple))**.84
 high=rand(hz*1.6,min(12000,hz*6))
 low=rand(hz*.29,hz*1.12)
 rasp=rand(hz*.92,hz*2.28)
 ripple=2*np.pi*np.cumsum((54+speed*115)*(1+.12*rumple))/R
 v=low*.18+rasp*(.16+stiffness*.15)+high*(.10+stiffness*.19)*fray+rand(116,340)*.071
 if draw:v=v*(.84+.16*np.sin(ripple))+draw*(.17*np.sin(2*ripple)+.087*np.sin(ripple*3))*speed**2*rasp
 for f in rng.uniform(.05,.94,int(d*31)):
  i=int(f*len(x));u=time(.019)
  stamp(v,i/R,rand(1340,5500)[:len(u)]*np.exp(-300*u)*rng.uniform(.2,.9)*stiffness)
 stamp(y,t,v*gr*level*np.clip(90*np.minimum(a,1-a),0,1))
def knock(t,l,f,k=.2,tail=.03):
 x=time(.37);p=2*np.pi
 w=band(rng.normal(size=len(x)),1150,9700)*np.exp(-x*344)*k*1.49
 for b,m,q in [(1,.8,1),(1.61,.42,.83),(2.12,.39,.78),(3.65,.3,.5),(4.45,.14,.49)]:
  w+=m*np.sin(p*f*b*(x+.00027*(1-np.exp(-x*370))))*np.exp(-x/(tail*q))
 stamp(y,t,w*l*np.minimum(1,x*7000))
def metal(t,l,f):
 x=time(.5);w=x*0
 for b,a,d in [(1,.6,.09),(1.49,.47,.06),(2.37,.48,.076),(3.18,.25,.041),(3.94,.24,.065)]:
  w+=a*np.sin(2*np.pi*x*f*b)*np.exp(-x/d)
 stamp(y,t,l*.34*w*np.exp(-x*19)*(1-np.exp(-x*4550)))
def finish(peak):
 z=signal.sosfilt(signal.butter(2,73,fs=R,btype='highpass',output='sos'),y)
 dry=z.copy()
 for delay,vol in [(.0048,.058),(.0084,.051),(.0117,-.056),(.021,.036),(.027,.025),(.038,.027),(.045,-.017)]:stamp(z,delay,dry*vol)
 z=np.tanh(z*.87/(np.max(abs(z))+1e-9));z[-1680:]*=np.linspace(1,0,1680)**2;z[:24]*=np.linspace(0,1,24)
 if name in ('Shoulder','LegLeft','Grip'):
  z=signal.sosfilt(signal.butter(1,1820,fs=R,output='sos'),z)
  peak*=.76
 if name in ('CaseLift','Unfold','Grip','Shoulder','Settle','LegLeft','LegRight','Pat','Tuck','Draw','PullLeft','PullRight'):peak*=.71
 z*=peak/np.max(abs(z));wavfile.write(out/(name+'.wav'),R,np.round(32767*z).astype('<i2'))
start('CaseLift',.76);knock(.01,.47,123,.71,.038);cloth(.038,.49,.48,601,.52);knock(.16,.33,208,.38);metal(.236,.06,1850);cloth(.44,.23,.28,395,.19);finish(.46)
start('Grip',.46);cloth(.003,.125,.28,621,.3);knock(.034,.23,144,.17);cloth(.09,.31,.5,582,.44);finish(.36)
start('Unfold',.84);cloth(.004,.49,.44,670,.35);cloth(.154,.44,.32,398,.27);metal(.29,.077,1232);knock(.313,.17,398,.72,.014);cloth(.488,.267,.38,750,.42);finish(.43)
start('Shoulder',.84);cloth(.024,.565,.59,472,.24);cloth(.297,.341,.52,685,.16);knock(.48,.29,117,.24,.043);cloth(.61,.173,.24,541,.31);finish(.43)
start('Settle',.54);cloth(.01,.283,.34,384,.2);knock(.074,.288,126,.12,.043);knock(.136,.38,165,.27,.029);cloth(.21,.259,.19,540,.39);finish(.48)
for n,f,pre,dt,ring,pk in [('ChestSnap',620,.024,.043,1960,.71),('Waist',407,.016,.069,1230,.61),('LeftSnap',798,.01,.033,2140,.62),('RightSnap',553,.039,.023,1590,.65),('Release',439,.01,.093,1190,.59)]:
 start(n,.45);cloth(.004,.19,.173,759,.54);knock(.001,.23,f*.79,.82,.008)
 knock(pre,.45,f*1.23,.84,.009);knock(pre+dt,.94,f,.84,.012);knock(pre+dt+.006,.84,f*.42,.39,.017);knock(pre+dt+.026,.4,142,.27,.032)
 metal(pre+dt,.113,ring);cloth(pre+dt+.044,.177,.21,386,.24);finish(pk)
for n,d,hz,grip,pk in [('Draw',.234,807,.65,.4),('Tuck',.137,548,.28,.3),('PullLeft',.331,693,.77,.43),('PullRight',.219,908,.91,.39)]:
 start(n,d+.24);cloth(.004,d,.55,hz,grip,1);knock(d*.83,.245,183,.39,.024);cloth(d*.79,.161,.19,421,.35);finish(pk)
start('LegLeft',.593);cloth(.002,.32,.51,550,.24);cloth(.243,.272,.34,488,.48);knock(.352,.18,218,.33,.014);finish(.29)
start('LegRight',.48);knock(.012,.165,162,.21);cloth(.044,.228,.46,486,.35);cloth(.13,.299,.44,646,.39);finish(.31)
start('Pat',.47);cloth(.008,.32,.24,388,.12);knock(.048,.39,117,.39,.036);metal(.062,.087,1569);knock(.187,.21,160,.26,.029);finish(.41)
start('Gate',.56);cloth(.005,.207,.27,581,.42);knock(.074,.27,347,.69,.016);metal(.081,.15,1650);metal(.172,.092,1542);cloth(.181,.229,.18,508,.31);finish(.46)
start('Lock',.69);knock(.003,.36,758,1,.01);metal(.006,.12,1726);knock(.038,.77,419,.75,.013);metal(.046,.52,1417);knock(.054,.59,175,.42,.029);metal(.099,.127,1421);cloth(.064,.295,.23,375,.14);finish(.76)
start('Catch',.79);cloth(.001,.266,.4,566,.27);metal(.118,.173,931);knock(.129,.34,354,.76,.029);metal(.233,.129,1211);cloth(.283,.334,.24,424,.29);finish(.51)
