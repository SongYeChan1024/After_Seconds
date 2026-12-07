"""Recover a continuous tread in the middle of the original dock-plate UV island.
Use with the original VARCO-derived 1024-pixel albedo, in PNG orientation.
The outer tread, yellow edge, handles, underside and normal map are preserved.
"""
from pathlib import Path
import sys
import numpy as np
from PIL import Image, ImageFilter

def lighter_tread(source, output):
    im=Image.open(source)
    if im.size != (1024,1024):
        raise ValueError('Unexpected plate atlas dimensions')
    rgb=np.asarray(im.convert('RGB'),dtype=np.float32)
    luma=np.asarray(im.convert('L'),dtype=np.float32)
    blur=np.asarray(im.convert('L').filter(ImageFilter.GaussianBlur(4)),dtype=np.float32)
    detail=luma-blur
    # The top-face UV is a single island. Match a healthy repeat around its grease spot.
    cx,cy=746,252
    y,x=np.mgrid[-104:105,-112:113]
    rad=np.sqrt((x/106.)**2+(y/97.)**2)
    ring=(rad>.52)&(rad<.98);rr,cc=y[ring]+cy,x[ring]+cx
    d=detail[rr,cc];d-=d.mean();d/=max(np.linalg.norm(d),1)
    center=rad<.41; rr2,cc2=y[center]+cy,x[center]+cx
    best=None
    for dy in range(-101,105,2):
        for dx in range(-110,111,2):
            if not 82**2<=dx*dx+dy*dy<=115**2:continue
            sampled=detail[rr+dy,cc+dx];sampled-=sampled.mean();co=float(np.dot(d,sampled)/max(np.linalg.norm(sampled),1))
            strong=np.std(detail[rr2+dy,cc2+dx]); light=np.mean(blur[rr2+dy,cc2+dx])
            if abs(dx)+abs(dy)>171:continue
            score=co+.00045*light+.0008*strong
            if best is None or score>best[0]:best=(score,dx,dy)
    _,dx,dy=best
    src=rgb[cy+y+dy,cx+x+dx]
    dst=rgb[cy+y,cx+x]
    # Preserve part of the original grease and chipped coating at the centre.
    blend=(1-np.clip((rad-.34)/.66,0,1))
    blend=blend*blend*(3-2*blend)*.84
    new=np.round(np.clip(dst*(1-blend[...,None])+src*blend[...,None],0,255)).astype(np.uint8)
    out=np.asarray(im.convert('RGB')).copy();out[cy+y,cx+x]=new
    image=Image.fromarray(out)
    if 'A' in im.getbands():image.putalpha(im.getchannel('A'))
    image.save(output,compress_level=6)
    changed=np.any(np.asarray(im.convert('RGB'))!=out,axis=2)
    print('Matched repeat',dx,dy,'changed texels',int(changed.sum()),'out of',changed.size,'centre mean',round(float(luma[rr2,cc2].mean()),1),'to',round(float(np.asarray(image.convert('L'))[rr2,cc2].mean()),1))
if __name__=='__main__':
    lighter_tread(Path(sys.argv[1]),Path(sys.argv[2]))

