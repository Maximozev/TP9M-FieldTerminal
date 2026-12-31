"""Draws apps.png: the signs of the apps, in the order of AppSign, eight in a row. And the sign of the fifth tab in tabs.png.
Run: python tools/screen/make_tabs.py, then python tools/screen/make_apps.py"""
import math,pathlib
from PIL import Image,ImageDraw
A=pathlib.Path(__file__).resolve().parents[2]/"assets/screen"; S,q=192,4
U=S/96*q # the signs are drawn on a field of 96
def make(fs):
    at=Image.new("L",(8*S,(len(fs)+7)//8*S),0)
    for i,f in enumerate(fs):
        m=Image.new("L",(S*q,S*q),0); d=ImageDraw.Draw(m); f(d); at.paste(m.resize((S,S),Image.LANCZOS),(i%8*S,i//8*S))
    return at
def P(*p): return [(x*U,y*U) for x,y in p]
def path(d,p,w=6,v=255):
    d.line(P(*p),fill=v,width=int(w*U),joint="curve")
    for x,y in p: d.ellipse(P((x-w/2,y-w/2),(x+w/2,y+w/2)),fill=v)
def ring(d,x,y,r,w=6,a=0,b=360): d.arc(P((x-r,y-r),(x+r,y+r)),a,b,fill=255,width=int(w*U))
def disc(d,x,y,r,v=255): d.ellipse(P((x-r,y-r),(x+r,y+r)),fill=v)
def rr(d,x,y,X,Y,r,w=6): d.rounded_rectangle(P((x,y),(X,Y)),r*U,outline=255,width=int(w*U))
def camera(d): rr(d,10,28,86,80,7); d.polygon(P((32,29),(38,16),(58,16),(64,29)),fill=255); ring(d,48,54,17); disc(d,48,54,6); disc(d,75,40,3.5)
def light(d):
    path(d,((14,38),(40,38),(54,26),(54,70),(40,58),(14,58),(14,38)))
    for a,b in (((66,48),(86,48)),((64,32),(80,20)),((64,64),(80,76))): path(d,(a,b))
def look(d):
    ring(d,48,48,35)
    for x,y in ((33,38),(48,29),(63,38),(33,56)): disc(d,x,y,5.5)
    disc(d,64,66,12); disc(d,72,74,13,0); ring(d,48,48,35,6,95,350)
def screen(d):
    disc(d,48,48,15)
    for i in range(8):
        a=i*math.pi/4; path(d,((48+26*math.cos(a),48+26*math.sin(a)),(48+37*math.cos(a),48+37*math.sin(a))))
def hold(d): rr(d,30,10,66,62,6); path(d,((18,44),(18,68),(32,86),(64,86),(78,68),(78,44))); d.rectangle(P((39,19),(57,45)),fill=255)
def sound(d): d.polygon(P((12,36),(28,36),(48,18),(48,78),(28,60),(12,60)),fill=255); ring(d,48,48,20,6,-45,45); ring(d,48,48,35,6,-45,45)
def weather(d):
    for x,y,r in ((34,42,17),(54,34,21),(70,46,14)): disc(d,x,y,r)
    d.rectangle(P((34,40),(70,59.5)),fill=255)
    for x in (32,50,68): path(d,((x+2,70),(x-5,85)))
def mouse(d): d.polygon(P((26,10),(26,76),(42,61),(53,86),(64,81),(53,57),(75,57)),fill=255)
def map_(d): path(d,((14,24),(36,14),(60,24),(82,14),(82,72),(60,82),(36,72),(14,82),(14,24))); path(d,((36,14),(36,72)),5); path(d,((60,24),(60,82)),5)
def reset(d): ring(d,48,50,31,6,-40,230); d.polygon(P((60,8),(82,34),(50,36)),fill=255)
def gear(d):
    p=[]
    for i in range(8):
        a=i*math.pi/4
        for o,r in ((-.24,26),(-.17,38),(.17,38),(.24,26)): p.append((48+r*math.sin(a+o),48-r*math.cos(a+o)))
    d.polygon(P(*p),fill=255); disc(d,48,48,13,0)
def grid(d):
    for x in (14,54):
        for y in (14,54): d.rounded_rectangle(P((x,y),(x+28,y+28)),5*U,fill=255)
def full(d): disc(d,48,48,47)
def halo(d): ring(d,48,48,47,4)
def pin(d): d.polygon(P((34,12),(62,12),(58,22),(58,42),(70,56),(26,56),(38,42),(38,22)),fill=255); path(d,((48,56),(48,84)),6)
def cross(d): path(d,((22,22),(74,74)),15); path(d,((74,22),(22,74)),15)
def play(d): d.polygon(P((26,16),(26,80),(80,48)),fill=255); path(d,((26,16),(80,48),(26,80),(26,16)),8)
def snake(d):
    path(d,((16,78),(62,78)),13); ring(d,62,62.5,22,13,-90,90); path(d,((62,47),(36,47)),13); ring(d,36,32.5,20.5,13,90,270); path(d,((36,18),(68,18)),13)
    disc(d,68,20,12); disc(d,72,16,3.4,0)
def blocks(d):
    def one(x,y): d.rounded_rectangle(P((10+x*19.5,18+y*19.5),(27+x*19.5,35+y*19.5)),2.5*U,fill=255)
    for x,y in ((1,0),(0,1),(1,1),(2,1),(0,2.6),(1,2.6),(2,2.6),(3,2.6),(3,1.6)): one(x,y-.35)
def games(d): # a joystick
    disc(d,48,24,14); disc(d,43.5,19.5,4,0); path(d,((48,34),(48,62)),9)
    d.rounded_rectangle(P((16,60),(80,82)),8*U,fill=255); path(d,((62,71),(69,71)),6,0)
def save(m,n): Image.merge("RGBA",[Image.new("L",m.size,255)]*3+[m]).save(A/n)
save(make([camera,light,look,screen,hold,sound,weather,mouse,map_,reset,gear,full,halo,pin,cross,play,snake,blocks,games]),"apps.png")
t=Image.open(A/"tabs.png").split()[3]; t.paste(make([grid]).crop((0,0,S,S)).resize((96,96),Image.LANCZOS),(4*96,0)); save(t,"tabs.png")
spot=make([lambda d: disc(d,48,48,48*.78*.34)]); spot=spot.crop((0,0,S,S)).resize((64,64),Image.LANCZOS); save(spot,"snake_spot.png") # SnakePicture.SpotWide of a cell
