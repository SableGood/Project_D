import geo, numpy as np
from PIL import Image, ImageDraw
def load(n):
    pf=geo.Prefab(geo.ROOT+'/Main/In_Game/Main_Prefabs/Turrets/'+n+'.prefab')
    pf.tr[pf.root]['M'][:3,3]=0
    return pf
if __name__=='__main__':
    tiles=[]
    for n in ['TR010','TR020','TR022','TR030','TR040','TR050']:
        pf=load(n)
        T=geo.tris_of_prefab(pf)
        a=geo.render(T,eye=(4.2,4.6,-4.6),target=(0,0.9,0.4),size=(360,360),scale=78)
        b=geo.render(T,eye=(-3.5,3.0,5.5),target=(0,0.9,0.2),size=(360,360),scale=78)
        im=Image.new('RGB',(720,380),(24,24,23)); im.paste(a,(0,20)); im.paste(b,(360,20))
        ImageDraw.Draw(im).text((6,4),n,fill=(230,230,220)); tiles.append(im)
    sheet=Image.new('RGB',(1440,380*3),(24,24,23))
    for i,t in enumerate(tiles): sheet.paste(t,((i%2)*720,(i//2)*380))
    sheet.save('base.png')
