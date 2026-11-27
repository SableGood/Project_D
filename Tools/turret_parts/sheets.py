import compose, tints, sys
compose.tint_of=tints.tint
from PIL import Image, ImageDraw, ImageFont
font=ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf',15)
LINES={'TR010':['TR010','TR011','TR0111','TR0111X','TR0112','TR0112X','TR012','TR0121','TR0121X','TR0122','TR0122X'],
'TR020':['TR020','TR021','TR0211','TR0211X','TR0212','TR0212X','TR022','TR0221','TR0221X','TR0222','TR0222X'],
'TR030':['TR030','TR031','TR0311','TR0311X','TR0312','TR0312X','TR032','TR0321','TR0321X','TR0322','TR0322X'],
'TR040':['TR040','TR041','TR0411','TR0411X','TR0412','TR0412X','TR042','TR0421','TR0421X','TR0422','TR0422X'],
'TR050':['TR050','TR051','TR0511','TR0511X','TR0512','TR0512X','TR052','TR0521','TR0521X','TR0522','TR0522X']}
def sheet(ln,view,W=300,scale=72,out=None,codes=None):
    codes=codes or LINES[ln]
    pos=[(0,0),(1,0),(2,0),(3,0),(4,0),(5,0),(1,1),(2,1),(3,1),(4,1),(5,1)]
    s=Image.new('RGB',(W*6,(W+20)*2),(24,24,23)); d=ImageDraw.Draw(s)
    for c,(x,y) in zip(codes,pos):
        im=compose.shot(c,W,scale,view=view)
        s.paste(im,(x*W,y*(W+20)+20)); d.text((x*W+6,y*(W+20)+2),c,fill=(230,230,220),font=font)
    s.save(out or f'{ln}_v{view}.png')
if __name__=='__main__':
    for ln in sys.argv[2:]: sheet(ln,int(sys.argv[1]))
