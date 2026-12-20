import sys,time,io,re,subprocess,urllib.request,urllib.error
from pathlib import Path
from playwright.sync_api import sync_playwright
from PIL import Image
Image.new("RGB",(1280,720),(25,168,92)).save("test.jpg")
runner=subprocess.Popen(["dotnet","bin/Release/net9.0/test.dll"],stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True)
def send(command):
 runner.stdin.write(command+"\n");runner.stdin.flush();return runner.stdout.readline().strip()
try:
 assert runner.stdout.readline().strip()=="ready"
 assert send("state")=="idle"
 path=Path("viewer.html").resolve()
 url=re.search(r"http://127.0.0.1:\d+/[a-f0-9]+\.jpg\?",path.read_text(encoding="utf8")).group()
 for addr,status in [(url.replace('.jpg','x.jpg'),404),(url,503)]:
  try:urllib.request.build_opener(urllib.request.ProxyHandler({})).open(addr+"1",timeout=2);raise AssertionError()
  except urllib.error.HTTPError as e:assert e.code==status
 print("PASS loopback client, wrong token, no frame")
 with sync_playwright() as pw:
  b=pw.chromium.launch(executable_path=r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",headless=True)
  p=b.new_page(viewport={"width":1280,"height":720})
  p.goto(path.as_uri()+"#legacy")
  for i in range(15):
   send("frame")
   p.wait_for_timeout(65)
  def pixel():
   return Image.open(io.BytesIO(p.screenshot())).convert("RGB").getpixel((640,360))
  a=pixel();print('live',a)
  assert a[1]>150 and a[0]<40
  send("clear");p.wait_for_timeout(1500)
  dark=pixel();print('cleared',dark);assert dark==(13,17,32)
  send("frame");p.wait_for_timeout(290)
  assert pixel()[1]>150
  for cmd in ("raw","reverse"):
   send(cmd);p.wait_for_timeout(200)
   shot=Image.open(io.BytesIO(p.screenshot())).convert("RGB")
   top,bot=shot.getpixel((640,100)),shot.getpixel((640,620))
   print(cmd,top,bot)
   assert (top,bot)==(((0,0,255),(255,0,0)) if cmd=="raw" else ((255,0,0),(0,0,255)))
  p.close()
  p=b.new_page(viewport={"width":1280,"height":720})
  p.on("pageerror",lambda e:print('error',e))
  send("clear")
  p.goto(path.as_uri(),wait_until="domcontentloaded")
  p.wait_for_timeout(120)
  for cmd in ("raw","reverse"):
   send(cmd);p.wait_for_timeout(200)
   shot=Image.open(io.BytesIO(p.screenshot())).convert("RGB")
   top,bot=shot.getpixel((640,100)),shot.getpixel((640,620))
   print(cmd,top,bot,p.evaluate("feedStats"))
   assert p.evaluate("feedStats.mode")=="webgl"
   assert (top,bot)==(((0,0,255),(255,0,0)) if cmd=="raw" else ((255,0,0),(0,0,255)))
  send("packed");p.wait_for_timeout(350)
  packed=Image.open(io.BytesIO(p.screenshot())).convert("RGB")
  assert packed.getpixel((640,100))==(0,0,255) and packed.getpixel((640,620))==(255,0,0)
  print("PASS RGB565",p.evaluate("feedStats.mode"))
  send("clear");p.wait_for_timeout(1200)
  assert pixel()==(13,17,32)
  send("full");p.wait_for_timeout(180)
  assert p.evaluate("feedStats.width")==1920
  p.evaluate("window.n=0;window.prev=feedStats.draws;function raf(){if(feedStats.draws!=prev){prev=feedStats.draws;window.n++}requestAnimationFrame(raf)}requestAnimationFrame(raf)")
  before=p.evaluate("feedStats.draws")
  start=time.monotonic()
  for i in range(240):
   send("full");time.sleep(max(0,start+(i+1)/60-time.monotonic()))
  print('1080p 4s',p.evaluate("feedStats.draws")-before,'refresh',p.evaluate("window.n"),p.evaluate("feedStats"))
  p.set_viewport_size({"width":2560,"height":1440})
  send("qhd");p.wait_for_timeout(400)
  assert p.evaluate("[feedStats.width,feedStats.height]")==[2560,1440]
  before=p.evaluate("[feedStats.received,feedStats.draws]")
  start=time.monotonic()
  for i in range(432):
   send("qhd");time.sleep(max(0,start+(i+1)/144-time.monotonic()))
  after=p.evaluate("[feedStats.received,feedStats.draws]")
  print("1440p target 144, received and displayed FPS",[(y-x)/3 for x,y in zip(before,after)])
  assert after[1]>before[1]
  send("qhd16");p.wait_for_timeout(400)
  assert p.evaluate("[feedStats.width,feedStats.height]")==[2560,1440]
  before=p.evaluate("[feedStats.received,feedStats.draws]")
  start=time.monotonic()
  for i in range(432):
   send("qhd16");time.sleep(max(0,start+(i+1)/144-time.monotonic()))
  after=p.evaluate("[feedStats.received,feedStats.draws]")
  print("1440p RGB565 target 144, received and displayed FPS",[(y-x)/3 for x,y in zip(before,after)])
  assert after[1]>before[1]
  p.set_viewport_size({"width":1280,"height":720})
  send("frame");p.wait_for_timeout(750)
  assert p.evaluate("feedStats.mode")=="legacy" and pixel()[1]>150
  print("PASS fallback")
  p.close()
  p=b.new_page(viewport={"width":1280,"height":720})
  p.add_init_script("""const real=HTMLCanvasElement.prototype.getContext;
  HTMLCanvasElement.prototype.getContext=function(type,...args){
    if(type==='webgl') return null;
    return real.call(this,type,...args);
  };""")
  send("clear");p.goto(path.as_uri(),wait_until='domcontentloaded')
  send("raw");p.wait_for_timeout(350)
  assert p.evaluate("feedStats.mode")=="stream2d"
  assert Image.open(io.BytesIO(p.screenshot())).convert("RGB").getpixel((640,100))==(0,0,255)
  p.evaluate("controller.abort()")
  p.wait_for_timeout(220);send("reverse");p.wait_for_timeout(280)
  assert p.evaluate("feedStats.mode")=="stream2d"
  assert Image.open(io.BytesIO(p.screenshot())).convert("RGB").getpixel((640,100))==(255,0,0)
  send("packed");p.wait_for_timeout(350)
  packed=Image.open(io.BytesIO(p.screenshot())).convert("RGB")
  assert packed.getpixel((640,100))==(0,0,255) and packed.getpixel((640,620))==(255,0,0)
  print("PASS RGB565",p.evaluate("feedStats.mode"))
  p.keyboard.press("F8");p.wait_for_timeout(180)
  assert p.evaluate("badge.style.display")=="block"
  print("PASS Canvas2D stream, abort/reconnect, F8")
  b.close()
  print("PASS render, stale clearing and recovery")
 time.sleep(1.6)
 assert send('state')=='idle'
 print('PASS idle')
finally:
 runner.stdin.write('stop\n');runner.stdin.flush();runner.wait(5)





