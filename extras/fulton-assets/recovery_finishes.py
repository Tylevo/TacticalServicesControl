"""Original TSC case markings and procedural paint, wear, rubber and metal finishes."""
from math import cos, sin, radians
from pathlib import Path
import numpy as np
import cv2
from PIL import Image, ImageDraw, ImageFont

# Tiles in 512-pixel units. The lower right quadrant is reserved for the clip UVs.
tiles = {}
def row(y, size, names):
    w, h = size
    for x, key in enumerate(names.split()):
        tiles[key] = (w*x, y, w, h)

row(0, (2, 2), "skin olive lidprint front")
row(2, (2, 2), "rib side pad don")
row(4, (1, 1), "plate warning dial warning2")
row(5, (1, 1), "rubber steel alloy rub")
row(6, (1, .5), "dark nylon pit deck")
row(6.5, (1, .5), "panel hazardUp weave handle")
row(7, (.5, .5), "tread tape hazard socket torx latch red oxblood")
row(7.5, (.5, .5), "pull brass rope tab")

# pigment, metallic, smoothness
colors={
 'skin':((83,89,71),18,85),'olive':((94,99,78),25,92),'rib':((89,95,74),20,89),
 'rub':((114,118,99),88,114),'steel':((85,89,86),170,116),'dark':((49,54,53),95,96),
 'alloy':((151,149,135),205,137),'brass':((170,131,77),186,142),'pit':((29,33,32),45,62),
 'rubber':((43,47,46),3,58),'red':((182,57,37),27,94),'oxblood':((106,36,25),24,98),
 'nylon':((53,56,43),3,54),'rope':((138,129,103),12,74),'pad':((45,49,44),5,56),
 'weave':((81,80,59),4,65),'plate':((50,54,50),98,95),'lidprint':((84,90,70),24,90),
 'front':((87,93,73),27,88),'side':((86,92,72),25,92),'don':((93,92,73),2,61),
 'warning':((78,84,66),19,87),'warning2':((82,87,70),27,90),'tab':((160,47,32),0,55),
 'dial':((32,35,32),45,158),'latch':((180,53,34),35,109),'panel':((51,55,52),107,98)
}
alias={'torx':'alloy','socket':'steel','tread':'rubber','tape':'olive','hazard':'dark','hazardUp':'dark','deck':'dark','handle':'rubber','pull':'red'}
iv=(218,213,185);gold=(206,162,63);ink=(39,42,36);muted=(169,166,142)
def glyph(k,kit,rng):
    # Draw at 1k in normalised coordinates, then sample into each tile.
    a=Image.new('RGBA',(1024,1024))
    d=ImageDraw.Draw(a)
    def label(x,y,w,h,s,fill=iv,f='arialbd',stencil=False):
        font=ImageFont.truetype(str(Path('C:/Windows/Fonts')/(f+'.ttf')),193)
        bounds=font.getbbox(s)
        im=Image.new('L',(bounds[2]-bounds[0]+4,bounds[3]-bounds[1]+4))
        ImageDraw.Draw(im).text((2-bounds[0],2-bounds[1]),s,font=font,fill=255)
        im=im.crop(im.getbbox()).resize((w,h),Image.Resampling.LANCZOS)
        if stencil:
            ImageDraw.Draw(im).rectangle((0,h*.49,w,h*.52),fill=0)
        a.paste((*fill,255),(x,y,x+w,y+h),im)
    def icon(x,y,w,h,col,weight):
        def path(pts,b=1):
            d.line([(x+u*w,y+v*h) for u,v in pts],fill=col,width=int(weight*b),joint='curve')
        if kit:
            d.ellipse((x+w*.13,y,x+w*.87,y+h*.58),outline=col,width=weight)
            for s in [-1,1]:
                path([(.5,.005),(.5+s*.115,.14),(.5+s*.128,.32),(.5+s*.069,.57),(.5,.81)],.58)
            path([(.204,.433),(.5,.832),(.799,.433)])
            path([(.5,.825),(.5,.98),(.36,.98)])
        else:
            for i in [-1,1]:
                path([(.5,.49),(.5-.38*i,.16),(.5-.29*i,.025),(.5-.19*i,.045),(.5-.2*i,.235)])
                path([(.5,.79),(.5+i*.25,.975),(.5+i*.406,.865),(.5+i*.381,.672),(.5+i*.29,.595),(.5+i*.295,.26)])
            path([(.08,.595),(.92,.595)],1.4)
            path([(.425,.55),(.575,.55),(.575,.659),(.425,.659),(.425,.55)],.7)
    def warn(x,y,w,h):
        d.polygon(((x,y+h),(x+w*.5,y),(x+w,y+h)),fill=gold)
        d.line([(x+w*.09,y+h*.935),(x+w*.5,y+h*.1),(x+w*.91,y+h*.935),(x+w*.09,y+h*.935)],fill=ink,width=int(w*.04))
        label(int(x+w*.45),int(y+h*.35),int(.1*w),int(.45*h),'!',ink,'impact')
    eng='BALLOON' if kit else 'HARNESS'
    rus='АЭРОСТАТ' if kit else 'ПОДВЕСКА'
    num='01' if kit else '02'
    if k=='lidprint':
        icon(35,106,343,543,iv,22)
        label(437,110,520,517,num,iv,'impact',True)
        d.rectangle((43,712,953,732),iv)
        label(51,794,903,123,'FS-7   /   '+eng,iv,'bahnschrift')
    if k=='front':
        label(91,97,392,85,'ТСК  •  ФС-7',muted,'bahnschrift')
        d.rectangle((97,223,923,235),muted)
        label(82,286,491,311,num,iv,'impact',True)
        icon(622,278,300,329,gold,22)
        label(89,684,838,104,rus,iv,'bahnschrift')
        label(93,858,682,49,'FULTON     /     '+eng,muted)
    if k=='side':
        for i in range(2):
            x=169+i*192
            d.line([(x,412),(x,159)],fill=muted,width=43)
            d.polygon([(x-78,215),(x,104),(x+78,215)],fill=muted)
        label(547,172,338,83,'ВЕРХ',muted,'bahnschrift')
        label(549,304,151,62,'UP',muted)
        d.rectangle((104,517,903,528),muted)
        label(112,610,801,89,'ФС-7    /    '+num,iv,'bahnschrift')
        label(112,803,647,53,'ТСК   •   47'+num+'-11',muted)
    if k=='plate':
        d.rectangle((35,47,989,977),outline=muted,width=7)
        label(117,107,426,130,'ТСК    /    ФС-7',iv,'bahnschrift')
        label(689,107,206,130,'СБ.  '+num,gold)
        d.rectangle((83,273,943,282),muted)
        label(108,349,771,95,'СЕРИЯ   114  •  ПАРТИЯ   09  /  24')
        label(110,525,764,102,'S/N   47'+num+'-11-0386     /    '+('29 KG' if kit else '14 KG'))
        for i in range(120,911,10):
            d.rectangle((i,708,i+rng.integers(2,10),896),muted)
    if k=='warning':
        warn(35,101,245,783)
        label(329,222,641,203,'НЕ ВСТАВАТЬ' if kit else 'СНЯТЬ ЗАМКИ',iv,'bahnschrift')
        label(330,560,592,149,'KEEP CLEAR' if kit else 'RELEASE BOTH',gold)
    if k=='warning2':
        warn(204,50,616,553)
        label(157,691,710,103,'ДАВЛЕНИЕ',iv,'bahnschrift')
        label(170,841,674,65,'HELIUM   /   He',muted)
    if k=='dial':
        for i in range(46):
            t=radians(140+5.8*i)
            u,v=cos(t),sin(t)
            r=328 if i%5==0 else 412
            col=(211,75,49) if i>35 else (140,179,125) if i>20 else iv
            d.line([(512+u*r,512+v*r),(512+u*462,512+v*462)],fill=col,width=12 if i%5 else 22)
            if i%10==0:label(int(472+u*262),int(465+v*262),70,92,str(i//10),iv)
        label(390,774,244,86,'МПа',iv,'bahnschrift')
        d.polygon([(437,628),(774,197),(502,601)],fill=(238,126,61))
    if k=='panel':
        label(64,862,298,68,'ДАВЛЕНИЕ',iv)
        label(637,852,263,75,'ПУСК',gold)
    if k=='don':
        icon(58,150,354,695,iv,24)
        label(495,224,430,126,'РЕМНИ',iv,'bahnschrift')
        label(493,461,432,84,'LIFT BOTH',iv)
        label(493,609,336,82,'STRAPS',gold)
        for i in range(35,985,29):
            for z in (32,981):d.line([(i,z),(i+14,z)],fill=muted,width=5)
    if k in ('hazard','hazardUp','tape'):
        count={'hazard':6,'hazardUp':5,'tape':7}[k]
        step=1024//count
        for i in range(-1,count+1):
            if k=='tape' and i in [1,2,3,4]:continue
            x=i*step
            pts=[(x,0),(x+step*.49,0),(x+step*1.17,1024),(x+step*.68,1024)]
            d.polygon(pts if k=='hazard' else [(v,u) for u,v in pts],gold)
    if k=='pull':
        label(93,207,813,571,'ПУСК    /    PULL',iv,'bahnschrift')
    if k in ('tab','latch'):
        for y in [240,424]:d.line([(165,y),(512,y+130),(851,y)],fill=iv,width=65)
        if k=='tab':label(109,705,809,131,'PULL',iv,'impact')
        else:label(160,617,704,133,'OPEN',iv,'bahnschrift')
    if k in ['socket','torx']:
        d.ellipse((117,117,907,907),fill=(106,106,98) if k=='socket' else (185,184,164))
        d.regular_polygon((512,512,301),6,rotation=13,fill=(29,28,23))
        d.regular_polygon((518,541,237),6,rotation=13,fill=(49,48,43))
    return np.array(a)

def finish(k,kit,rng,w,h):
    def noise(fx,fy=None):
        return cv2.resize(rng.standard_normal((max(2,int(h/(fy or fx))),max(2,int(w/fx))),dtype=np.float32),(w,h),interpolation=cv2.INTER_CUBIC)
    def sat(x):return np.clip(x,0,1)
    def byte(x):return np.clip(x,0,255).astype(np.uint8)
    rgb,metal,smooth=colors[alias.get(k,k)]
    y,x=np.mgrid[0:h,0:w].astype('f')
    u=x/w;v=y/h
    edge=np.minimum(np.minimum(x,w-x),np.minimum(y,h-y))-10
    large=noise(86); fin=noise(1); mid=noise(15);speck=noise(3)
    soil=sat(.28*large+.16*mid+.08*speck+.17*noise(53))
    bevel=k in ['rub','steel','alloy','brass']
    cloth=k in ['handle','weave','rubber','nylon','tread','rope','pad','don','tab']
    edgeweight=sat(1-np.abs(edge)/(9 if w>=512 else 5))
    shadow=np.exp(-np.maximum(edge,0)/39)*.125
    scuffs=np.zeros_like(u)
    for i in range(int(w*h/4400)):
        px,py=rng.integers(0,w),rng.integers(0,h)
        dx,dy=(rng.standard_normal(2)*rng.uniform(5,80)).astype(int)
        cv2.line(scuffs,(px,py),(px+dx,py+dy),float(rng.uniform(.15,1)),int(rng.choice([1,1,2,3])))
    marks=glyph(k,kit,rng)
    decal=cv2.resize(marks,(w,h),interpolation=cv2.INTER_AREA).astype('f')
    wear=sat(1.1*fin*.23+speck*.35+mid*.31+large*.23+edgeweight*1.15+scuffs*.77-(.66 if bevel else 1.33))
    wear*=.23 if cloth else 1
    if k in ('dial','latch','warning','plate','socket','torx'):wear*=.14
    scuff=sat(scuffs*(speck*.35+.6))
    paint=decal[:,:,3]/255
    alpha=paint*(1-sat((speck*.39+fin*.29+mid*.29+scuff*2-1.02)*3))
    if k in ['dial','socket','torx']:alpha=paint
    if k in ['front','lidprint','side','warning','warning2','tape','hazard','hazardUp']:
        alpha*=.93-soil*.25
    value=large*4.9+mid*3.3+speck*4.1+fin*4.6+noise(5,38)*1.5+scuff*38
    if k in ['rib','skin','olive']: value+=1.3*noise(14,89)+4*np.sin(np.pi*u)
    if k in ['dial','socket','torx']:value*=.45
    height=fin*1.5+speck*1.7+mid*1.7+alpha*3.6-wear*5-scuff*4
    if k=='tread' or k=='handle':
        tread=sat((np.sin((u+.024*np.abs(v-.5))*np.pi*(27 if k=='handle' else 43))-.19)*5)
        value+=tread*14; height+=tread*17
    if cloth and k not in ['handle','tread']:
        clothgrain=np.cos(1.52*x)*np.cos(1.44*y)+.78*np.sin((x+y)*.94)
        value+=clothgrain*8; height+=clothgrain*7
        if k=='weave':
            seam=(np.abs(np.abs(u-.5)-.38)<.016)*(np.cos(y*.38)>-.2)
            height+=seam*15;value+=seam*53
        if k=='pad':
            studs=np.sin(56*u)*np.sin(46*v)
            height+=studs*12;value+=studs*7
    if k in ['socket','torx']:height+=np.where((u-.5)**2+(v-.5)**2<.067,-26.,4.)
    if k in ['olive','rib','side','front','skin','warning','warning2','lidprint','tape']:
        rgb=np.array(rgb)*.83+[0,1,3]
        alpha*=.91
    col=np.array(rgb,np.float32)+value[...,None]
    col=col*(1-alpha[...,None])+decal[:,:,:3]*alpha[...,None]
    col=col*(1-wear[...,None])+np.array([162,158,141],np.float32)*wear[...,None]
    col*=1-shadow[...,None]-soil[...,None]*.16
    col+=soil[...,None]*np.array([19,10,-5],np.float32)
    gloss=smooth+8*large+4*speck+wear*37-alpha*11-soil*46
    mask=np.stack((metal+wear*(193-metal),np.zeros_like(u),np.zeros_like(u),gloss),axis=-1)
    sm=lambda a:cv2.resize(a,(w//2,h//2),interpolation=cv2.INTER_AREA)
    dy,dx=np.gradient(sm(height))
    normal=np.stack((-dx*3.3,dy*3.3,np.full_like(dx,127)),axis=-1)
    normal=normal*(127/np.linalg.norm(normal,axis=-1))[...,None]
    return byte(col),byte(sm(mask)),byte(normal+128)

def bake(src,out,kit):
    rng=np.random.default_rng(7135+int(kit))
    T=4096;S=T//2
    al=np.full((T,T,3),52,np.uint8)
    ma=np.zeros((S,S,4),np.uint8);ma[:,:,3]=74
    nm=np.empty((S,S,3),np.uint8);nm[:]=[128,128,255]
    mats=[al,ma,nm]
    used=np.zeros((16,16))
    for k,(x,y,w,h) in tiles.items():
        sub=used[int(y*2):int((y+h)*2),int(x*2):int((x+w)*2)]
        assert sub.max()==0,k
        sub[:]=1
        for img,tile in zip(mats,finish(k,kit,rng,int(w*512),int(h*512))):
            unit=len(img)//8
            img[int(y*unit):int((y+h)*unit),int(x*unit):int((x+w)*unit)]=tile
    stem='fulton_'+('kit' if kit else 'case')+'_'
    packed = kit and cv2.imread(str(src/(stem+"albedo.jpg")),0).shape[0] == T
    for img,end in zip(mats,['albedo.jpg','mask.png','normal.png']):
        file=stem+end
        n=len(img)//2
        if kit:
            old=cv2.imread(str(src/file),-1)
            if packed:
                old=old[n:,n:]
            clip_tile=cv2.resize(old,(n,n),interpolation=cv2.INTER_AREA)
            img[n:,n:]=clip_tile[:,:,[2,1,0,3] if img.shape[-1]==4 else [2,1,0]]
        img=img[:,:,[2,1,0,3] if img.shape[-1]==4 else [2,1,0]]
        if end=='mask.png':
            img[:,:,3]=(img[:,:,3]//3)*3
        settings=[cv2.IMWRITE_JPEG_QUALITY,94] if end.endswith('jpg') else [cv2.IMWRITE_PNG_COMPRESSION,4]
        assert cv2.imwrite(str(out/file),img,settings)
        size=(out/file).stat().st_size
        print(file,size,flush=True)
        assert size<8388608
