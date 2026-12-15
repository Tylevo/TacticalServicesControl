"""Procedural PBR trims. UV rectangles are in pixels, measured from the bottom left.
Long strips reuse a woven selvedge, leaving space for full-size marks and hardware.
"""
from math import tau

import numpy as np

SIZE = 1024
COMMON = {
    "carbon": (0, 640, 256, 832), "alloy": (256, 640, 512, 832),
    "silver": (512, 640, 768, 832), "brass": (768, 640, 1024, 832),
    "rubber": (0, 832, 256, 1024), "binding": (256, 832, 512, 1024),
    "olive": (512, 832, 768, 1024), "vermilion": (768, 832, 1024, 1024),
}
CLOTH = {
    "web": (0, 0, 192, 640), "pad": (192, 0, 416, 640), "red": (416, 0, 560, 640),
    "cross": (560, 0, 752, 192), "redcross": (560, 192, 752, 384),
    "tag": (560, 384, 1024, 640), "duck": (752, 0, 1024, 384),
}
HOOK = {
    "barrel": (0, 0, 1024, 288), "forging": (0, 288, 784, 640),
    "amber": (784, 288, 1024, 640),
}
GUTTER = 8
# A small woven TSC rescue ID and the block's paint stamp use identical squared lettering.
FONT = {
    'T': (31, 31, 4, 4, 4, 4, 4), 'S': (15, 16, 16, 14, 1, 1, 30),
    'C': (15, 16, 16, 16, 16, 16, 15), 'R': (30, 17, 17, 30, 20, 18, 17),
    'E': (31, 16, 16, 30, 16, 16, 31), 'U': (17, 17, 17, 17, 17, 17, 14),
}
FINISHES = {
    # Base sRGB, metallic, smoothness
    'carbon': ((52, 55, 52), .63, .47), 'alloy': ((121, 123, 118), .84, .45),
    'silver': ((190, 192, 187), .91, .59), 'brass': ((188, 139, 60), .71, .51),
    'rubber': ((32, 34, 33), 0, .27), 'binding': ((46, 46, 39), 0, .20),
    'olive': ((79, 82, 62), 0, .17), 'vermilion': ((160, 45, 23), .18, .34),
    'web': ((110, 93, 65), 0, .20), 'pad': ((63, 67, 52), 0, .16),
    'red': ((167, 46, 24), 0, .20), 'redcross': ((150, 42, 21), 0, .20),
    'cross': ((101, 85, 59), 0, .20), 'tag': ((40, 41, 35), 0, .21),
    'duck': ((79, 76, 58), 0, .17), 'barrel': ((210, 139, 17), .14, .37),
    'forging': ((205, 123, 9), .32, .36), 'amber': ((194, 115, 12), .24, .40),
}


def uv(region, u, v):
    x, y, x1, y1 = COMMON.get(region) or CLOTH.get(region) or HOOK[region]
    return ((x + GUTTER + (x1-x-2*GUTTER)*u) / SIZE, (y + GUTTER + (y1-y-2*GUTTER)*v) / SIZE)


def glyphs(x, y, text, cx, cy, width, height):
    out = np.zeros_like(x, dtype=bool)
    px = (x - cx) / width + .5
    py = (cy - y) / height + .5
    xx = np.floor(px * (len(text)*6-1)).astype(int)
    yy = np.floor(py * 7).astype(int)
    for k, ch in enumerate(text):
        rows = np.array(FONT[ch])[yy.clip(0, 6)]
        out |= (yy >= 0) & (yy < 7) & (xx >= k*6) & (xx < k*6+5) & (((rows >> (4-xx%6).clip(0, 4)) & 1) > 0)
    return out


def insignia(x, y, cx, cy, w, h):
    # Chamfered stencil, continuous at the diagonal joins even on a small mip.
    v = (y-cy)/h+.5
    u = (x-cx)/w*3.35+1.675-.09*(v-.5)
    tee = (u>=0)&(u<1.04)&((v>.785)|(abs(u-.52)<.18))
    def plate(q):
        X, Y = abs(q-.515), abs(v-.5)
        return (X<=.515)&(Y<=.5)&(X+1.44*Y<1.08)
    t = u-1.13
    s = plate(t) & ((v>.79)|(abs(v-.5)<.107)|(v<.21)|((t<.34)&(v>.45))|
                    ((t>.69)&(v<.56))|((t>.69)&(v>.698))|((t<.34)&(v<.302)))
    t = u-2.3
    c = plate(t) & ((v>.79)|(v<.21)|(t<.35)|((t>.69)&(abs(v-.5)>.15)))
    return (tee|s|c)&(v>=0)&(v<=1)


def noise(rng, h, w, step):
    # Interpolate a sparse field for stains and patches of chipped paint.
    src = rng.standard_normal((h//step+2, w//step+2))
    x, y = np.arange(w)/step, np.arange(h)/step
    rows = np.array([np.interp(x, np.arange(len(row)), row) for row in src])
    return np.array([np.interp(y, np.arange(len(col)), col) for col in rows.T]).T


def swatch(name, w, h, rng):
    base, metal, gloss = FINISHES[name]
    y, x = np.mgrid[0:h, 0:w]
    u = (x-GUTTER)/(w-2*GUTTER)
    v = (y-GUTTER)/(h-2*GUTTER)
    edge = np.minimum(u, 1-u)
    border = np.minimum(edge, np.minimum(v, 1-v))
    grain = rng.standard_normal(x.shape)
    patina = noise(rng,h,w,12)*.55 + noise(rng,h,w,4)*.35 + noise(rng,h,w,43)*.45
    metallic = np.full(x.shape, metal, dtype=float)
    smooth = gloss + .027*patina + grain*.012
    tint = np.ones((*x.shape,3)) * base
    depth = grain*.045 + patina*.13
    luma = 1 + .035*grain + .049*patina
    if name in CLOTH or name in ('olive','binding'):
        rib = np.sin(y*tau/4 + .32*np.sin(x*.16))
        weave = np.cos(x*tau/3.4)*np.cos(y*tau/6.8)
        luma += rib*.086 + weave*.089 + grain*.046
        depth += rib*.19 + weave*.17
        if name in CLOTH:
            hem = edge if name in ('web','pad','red') else border
            luma *= np.where(hem < .049, .56 if name=='pad' else .75, 1.)
            seam = (abs(hem-.068)<.008) | (abs(hem-.098)<.007)
            if name in ('cross','redcross'):
                seam |= (np.minimum(abs(u-v),abs(u+v-1)) < .016) & (hem>.095)
            stitch = seam & (((x+y)%10)<7)
            depth += .96*stitch - .35*seam
            luma *= 1.48**stitch * .76**(seam & ~stitch)
            if name=='pad':
                luma *= 1-.20*np.exp(-(abs(edge-.135)/.019)**2)
            if name=='tag':
                mark = insignia(u,v,.5,.643,.39,.316)
                text = glyphs(u,v,'RESCUE',.5,.296,.58,.158)
                tint[mark] = (232,177,75)
                tint[text] = (205,201,166)
                depth += .45*(mark|text)
    elif name in HOOK:
        if name=='barrel':
            black = (abs(v-.5)>.298) & (abs(v-.5)<.399)
            # A band of angled hazard stripes, with two breaks for the marks.
            a = (u-.31) % .5 - .25
            black |= (abs(a)>.164) & (abs(v-.50)<.247) & (((u-.063*v)*24)%1 < .46)
            for centre in (.06,.56):
                black |= insignia(u,v,centre,.573,.119,.206)
                black |= glyphs(u,v,'RESCUE',centre,.363,.148,.091)
            tint[black] = (27,29,28)
            depth += .24*black
            rim = np.minimum(v,1-v)
        elif name=='forging':
            rim = np.minimum(abs(u-.06),abs(u-.48))-.018
        else:
            rim = border
        wear = (patina+.44*grain > 1.98) | ((rim < .046) & (patina+.55*grain > .42))
        tint[wear] = (116,112,99)
        metallic[wear] = .80
        smooth[wear] = .53
        depth -= wear*.46
        luma *= 1-.21*np.maximum(0,1-np.abs(rim)*14)
    elif metal > .25:
        luma += .043*np.sin(y*2.5) + .047*grain
        luma += np.where(border<.095, np.maximum(patina+.6,0)*.28, 0.)
        depth += .09*np.cos(y*2.5)
    # Standard uses the red channel for metalness, alpha for smoothness.
    rgb = np.clip(tint*luma[:,:,None]/255, 0, 1)
    dy, dx = np.gradient(depth)
    normal = np.dstack((-dx, -dy, np.ones_like(dx)))
    normal = normal / np.linalg.norm(normal,axis=2,keepdims=True)
    return rgb, .5+.5*normal, np.dstack((metallic,0*x,0*x,smooth))


def atlas(B, asset, path):
    hook = asset == 'Hook'
    key = 'hook' if hook else asset.lower()+'_v2'
    rng = np.random.default_rng(176 if hook else 183 if asset=='Harness' else 211)
    colour, normal, mask = [np.ones((SIZE,SIZE,4),dtype=np.float32) for _ in range(3)]
    for name, (x,y,x1,y1) in {**COMMON, **(HOOK if hook else CLOTH)}.items():
        c, n, m = swatch(name, x1-x, y1-y, rng)
        colour[y:y1,x:x1,:3] = np.where(c<.04045, c/12.92, ((c+.055)/1.055)**2.4)
        normal[y:y1,x:x1,:3] = n
        mask[y:y1,x:x1] = m
    mask = mask.reshape(SIZE//2,2,SIZE//2,2,4).mean(axis=(1,3))
    files = dict(texture=f'hoist_{key}_albedo.jpg', normal=f'hoist_{key}_normal.png',
                 metallicGloss=f'hoist_{key}_mask.png')
    B.write_image(key+' colour',colour,path/files['texture'],'JPEG',True,False,97)
    B.write_image(key+' normal',normal,path/files['normal'],'PNG',False,False)
    B.write_image(key+' mask',mask,path/files['metallicGloss'],'PNG',False,True)
    return files
