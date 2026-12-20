using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AstralCleanFeed
{
    // No game APIs on this thread. Serve only the latest frame on IPv4 loopback.
    internal sealed class LocalFeed : IDisposable
    {
        private Socket listener;
        private readonly string token = Guid.NewGuid().ToString("N");
        private readonly object sync = new object();
        private readonly string viewer;
        private Thread worker;
        private volatile bool stop;
        private byte[] frame, sending;
        private readonly byte[][] pool = new byte[3][];
        private int bitmapWidth,bitmapHeight;
        // One producer (Unity callbacks), one reader (socket thread).
        internal byte[] Acquire(int length)
        {
            lock(sync)
            {
                for(int i=0;i<pool.Length;i++)
                {
                    var b=pool[i];
                    if(b!=null && (b==frame || b==sending))continue;
                    if(b==null || b.Length!=length)pool[i]=b=new byte[length];
                    return b;
                }
            }
            return null;
        }
        private static void Put(byte[] h,int offset,int v)
        {
            for(int i=0;i<4;i++)h[offset+i]=(byte)(v>>(8*i));
        }
        private static byte[] Bmp(int w,int h)
        {
            // BI_BITFIELDS explicitly ignores the fourth byte, including Unity transparency.
            var b=new byte[66];
            bool packed=w<0; w=Math.Abs(w); int length=w*Math.Abs(h)*(packed?2:4);
            b[0]=66;b[1]=77;Put(b,2,66+length);Put(b,10,66);Put(b,14,40);
            Put(b,18,w);Put(b,22,h);b[26]=1;b[28]=(byte)(packed?16:32);Put(b,30,3);Put(b,34,length);
            Put(b,54,packed?0xf800:0xff0000);Put(b,58,packed?0x7e0:0xff00);Put(b,62,packed?31:0xff);
            return b;
        }
        private long lastSeen, lastFrame, sequence, sent;
        private string request,streamRequest;
        private static long Now => DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        public bool Wanted { get { lock(sync) return lastSeen>0 && Now-lastSeen<1400; } }
        public LocalFeed(string dir) { viewer=Path.Combine(dir,"viewer.html"); }
        // Keep one complete frame queued while the socket is sending another.
        private bool streaming;
        internal bool Backlogged
        {
            get { lock(sync) return streaming && sending!=null && frame!=null && sending!=frame; }
        }
        public void Start(bool stream=true,int fps=60)
        {
            listener=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            listener.Bind(new IPEndPoint(IPAddress.Loopback,0));
            listener.Listen(4);
            int port=((IPEndPoint)listener.LocalEndPoint).Port;
            request="GET /"+token+".jpg?";
            streamRequest="GET /"+token+".stream?";
            string page=@"<!doctype html><meta charset=utf-8><title>Astral Clean Feed</title>
<style>html,body,canvas{background:#0d1120!important;margin:0;overflow:hidden}canvas{width:100vw;height:100vh;object-fit:contain;display:block;visibility:hidden}</style>
<body><canvas></canvas><script>
'use strict';
const base='http://127.0.0.1:PORT/TOKEN.jpg?';
const stats=window.feedStats={mode:'waiting',draws:0,skips:0,width:0,height:0};
let canvas=document.querySelector('canvas'),last=performance.now(),controller,connected=false;
const badge=document.createElement('div');
badge.style='display:none;position:fixed;top:12px;left:12px;background:#111927ee;color:#d9fff4;font:15px monospace;padding:9px';
document.body.append(badge);
let shown=location.hash==='#stats',tick=last,draw0=0,maxGap=0,epoch=0;
document.addEventListener('keydown',ev=>{if(ev.key==='F8')shown=!shown;});
function drawn(w,h){
 const now=performance.now();
 if(!connected)canvas.style.visibility='visible';else maxGap=Math.max(maxGap,now-last);
 connected=true;last=now;stats.draws++;stats.width=w;stats.height=h;
}
setInterval(()=>{
 const now=performance.now(),age=now-last;
 if(age>900 && connected){canvas.style.visibility='hidden';connected=false;}
 if(age>4500 && controller)controller.abort();
 if(age>7000)location.reload();
 if(now-tick>=1000){
  stats.fps=Math.round((stats.draws-draw0)*1000/(now-tick));stats.gap=Math.round(maxGap);
  draw0=stats.draws;tick=now;maxGap=0;
  document.title='Astral · '+stats.mode+' · '+stats.fps+' FPS';
  badge.textContent=stats.mode+' '+(stats.format||'')+' | '+stats.width+'×'+stats.height+' | '+stats.fps+' FPS | 最大间隔 '+stats.gap+' ms | 跳过 '+stats.skips+' | '+(stats.reason||'');
 }
 badge.style.display=shown?'block':'none';
},150);
function reset(){
 if(controller)controller.abort();
 controller=null;
 const old=canvas;
 canvas=document.createElement('canvas');old.replaceWith(canvas);connected=false;
 return ++epoch;
}
function legacy(retry){
 const id=reset();
 const ctx=canvas.getContext('2d',{alpha:false});stats.mode='legacy';
 function pull(){
  if(id!==epoch)return;
  const img=new Image();
  img.onload=()=>{
   if(id!==epoch)return;
   if(canvas.width!==img.width||canvas.height!==img.height){canvas.width=img.width;canvas.height=img.height;}
   ctx.drawImage(img,0,0);drawn(img.width,img.height);setTimeout(pull,1);
  };
  img.onerror=()=>setTimeout(pull,160);
  img.src=base+Date.now();
 }
 pull();
 if(retry)setTimeout(()=>{if(id===epoch)start()},10000);
}

function setupCPU(){
 const ctx=canvas.getContext('2d',{alpha:false});
 let image,pixels;
 return (buf,w,sy)=>{
  const h=Math.abs(sy),rgb16=w<0;w=Math.abs(w);stats.format=rgb16?'RGB565':'BGRA32';
  if(!image||image.width!==w||image.height!==h){
   canvas.width=w;canvas.height=h;
   image=ctx.createImageData(w,h);pixels=new Uint32Array(image.data.buffer);
  }
  const src=rgb16?new Uint16Array(buf.buffer):new Uint32Array(buf.buffer);
  for(let y=0;y<h;y++){
   let i=(sy<0?y:h-1-y)*w;
   for(let j=y*w,end=j+w;j<end;j++){
    const v=src[i++];
    pixels[j]=rgb16?(0xff000000|(((v&31)*255/31)<<16)|((((v>>5)&63)*255/63)<<8)|((v>>11)*255/31)):0xff000000|((v&255)<<16)|(v&65280)|((v>>>16)&255);
   }
  }
  ctx.putImageData(image,0,0);drawn(w,h);
 };
}
function setupGL(){
 const gl=canvas.getContext('webgl',{alpha:false,antialias:false,depth:false,stencil:false});
 if(!gl)throw Error('WebGL unavailable');
 const program=gl.createProgram();
 function shader(type,source){
  const sh=gl.createShader(type);gl.shaderSource(sh,source);gl.compileShader(sh);
  if(!gl.getShaderParameter(sh,gl.COMPILE_STATUS))throw Error('Shader compilation failed');
  gl.attachShader(program,sh);
 }
 shader(gl.VERTEX_SHADER,'attribute vec2 p;varying vec2 uv;uniform float flip;void main(){uv=vec2(p.x,p.y*flip)*0.5+0.5;gl_Position=vec4(p,0.,1.);}');
 shader(gl.FRAGMENT_SHADER,'precision highp float;varying vec2 uv;uniform sampler2D pixels;uniform bool rgb16;void main(){vec3 c=texture2D(pixels,uv).rgb;gl_FragColor=vec4(rgb16?c:c.bgr,1.);}');
 gl.bindAttribLocation(program,0,'p');gl.linkProgram(program);
 if(!gl.getProgramParameter(program,gl.LINK_STATUS))throw Error('Shader link failed');
 gl.useProgram(program);
 const flip=gl.getUniformLocation(program,'flip');
 gl.bindBuffer(gl.ARRAY_BUFFER,gl.createBuffer());
 gl.bufferData(gl.ARRAY_BUFFER,new Float32Array([-1,-1,3,-1,-1,3]),gl.STATIC_DRAW);
 gl.vertexAttribPointer(0,2,gl.FLOAT,false,0,0);gl.enableVertexAttribArray(0);
 gl.bindTexture(gl.TEXTURE_2D,gl.createTexture());
 for(const k of [gl.TEXTURE_WRAP_S,gl.TEXTURE_WRAP_T])gl.texParameteri(gl.TEXTURE_2D,k,gl.CLAMP_TO_EDGE);
 gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR);
 let width=0,height=0,packed=false;
 const formatLoc=gl.getUniformLocation(program,'rgb16');
 canvas.addEventListener('webglcontextlost',()=>{canvas.style.visibility='hidden';controller?.abort();});
 return (buf,w,sy)=>{
  const h=Math.abs(sy),rgb16=w<0;w=Math.abs(w);stats.format=rgb16?'RGB565':'BGRA32';
  if(gl.isContextLost())throw Error('WebGL lost');
  const format=rgb16?gl.RGB:gl.RGBA,type=rgb16?gl.UNSIGNED_SHORT_5_6_5:gl.UNSIGNED_BYTE;
  if(width!==w||height!==h||packed!==rgb16){
   packed=rgb16;gl.uniform1i(formatLoc,rgb16?1:0);
   width=canvas.width=w;height=canvas.height=h;gl.viewport(0,0,w,h);
   gl.texImage2D(gl.TEXTURE_2D,0,format,w,h,0,format,type,null);
   if(gl.getError()!==gl.NO_ERROR)throw Error('Texture allocation failed');
  }
  gl.uniform1f(flip,sy<0?-1:1);
  gl.texSubImage2D(gl.TEXTURE_2D,0,0,0,w,h,format,type,rgb16?new Uint16Array(buf.buffer):buf);
  gl.drawArrays(gl.TRIANGLES,0,3);drawn(w,h);
 };
}

async function start(){
 const id=reset();
 let render,mode='webgl';
 try {render=setupGL();}
 catch(e){
  canvas.replaceWith(canvas=document.createElement('canvas'));
  mode='stream2d';render=setupCPU();
 }
 let free=[],q=[],failed=false,ready=false,baseTime=0,next=0,dim='',lastPaint=0;
 const period=1000/TARGET_FPS;
 function paint(t){
  if(id!==epoch||failed)return;
  if(q.length && (ready||q.length>=2||t-baseTime>=30)){
   if(!ready){ready=true;next=t;}
   if(t+1>=next){
    const f=q.shift();
    try{render(f.buf,f.w,f.h);}catch(e){failed=true;controller?.abort();return;}
    free.push(f.buf);lastPaint=t;
    next=t-next>period? t:next+period;
    // Retain cadence through brief underruns.
   }
  }else if(!q.length && t-lastPaint>48)ready=false;
  requestAnimationFrame(paint);
 }
 requestAnimationFrame(paint);
 function queue(bytes,w,h){
  if(dim!==w+':'+h){
   dim=w+':'+h;q=[];free=[];ready=false;
  }
  if(q.length>=(period<12?3:5)){free.push(q.shift().buf);stats.skips++;}
  if(!q.length)baseTime=performance.now();stats.received=(stats.received||0)+1;
  q.push({buf:bytes,w,h});
  return free.pop();
 }
 let failures=0;
 while(id===epoch){
  try{
   controller=new AbortController();
   const response=await fetch(base.replace('.jpg?','.stream?')+Date.now(),{cache:'no-store',signal:controller.signal,credentials:'omit'});
   if(!response.ok||!response.body)throw Error('HTTP '+response.status);
   stats.mode=mode;
   await receive(response,queue,()=>{failures=0;stats.reason='';});
   throw Error('closed');
  }catch(e){
   if(id!==epoch)return;
   controller?.abort();
   stats.reason=String(e.message||'connection').slice(0,55);
   if(failed||e.message==='JPEG'||++failures>=3){legacy(e.message!=='JPEG');return;}
   await new Promise(r=>setTimeout(r,120*failures));
  }
 }
}
async function receive(response,queue,success){
 const reader=response.body.getReader(),head=new Uint8Array(16),view=new DataView(head.buffer);
 let buf,offset=0,body=false,w,h,seq=0;
 for(;;){
  const {done,value}=await reader.read();
  if(done)throw Error('Closed');
  let pos=0;
  while(pos<value.length){
   const dest=body?buf:head,n=Math.min(dest.length-offset,value.length-pos);
   dest.set(value.subarray(pos,pos+n),offset);offset+=n;pos+=n;
   if(offset!==dest.length)continue;
   offset=0;
   if(!body){
    if(view.getUint32(0,true)!==0x31464341)throw Error('Bad header');
    w=view.getInt32(4,true);h=view.getInt32(8,true);
    if(!w)throw Error('JPEG');
    if(Math.abs(w)>2560||(w<0 && (w&1))||h===0||Math.abs(h)>1440)throw Error('Legacy image or invalid size');
    const next=view.getUint32(12,true);
    if(seq && next>seq)stats.skips+=next-seq-1;
    seq=next;
    const len=Math.abs(w*h)*(w<0?2:4);
    if(!buf||buf.length!==len)buf=new Uint8Array(len);
   }else {buf=queue(buf,w,h);success();}
   body=!body;
  }
 }
}
if(location.hash==='#legacy'||!USE_STREAM)legacy();
else start().catch(()=>legacy(true));
</script>
".Replace("PORT",port.ToString()).Replace("TOKEN",token).Replace("TARGET_FPS",Math.Max(5,Math.Min(144,fps)).ToString()).Replace("USE_STREAM",stream?"true":"false");
            File.WriteAllText(viewer,page, new UTF8Encoding(false));
            worker=new Thread(Serve){IsBackground=true};
            worker.Start();
        }
        internal void Set(byte[] value,int width=0,int height=0)
        {
            lock(sync) {bitmapWidth=width;bitmapHeight=height;frame=value;lastFrame=Now;sequence++;Monitor.PulseAll(sync);}
        }
        private void SendAll(Socket client, byte[] bytes)
        {
            int sent=0;
            while(sent<bytes.Length && !stop)
            {
                int n=client.Send(bytes,sent,bytes.Length-sent,SocketFlags.None);
                if(n<=0)throw new IOException("Connection closed");
                sent+=n;
            }
        }

        // ACF1 + signed width (negative for RGB565), signed height and frame sequence.
        private void StreamFrames(Socket client)
        {
            SendAll(client,Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nX-Content-Type-Options: nosniff\r\nAccess-Control-Allow-Origin: *\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n"));
            var head=new byte[16];
            Put(head,0,0x31464341);
            long previous=-1;
            while(!stop)
            {
                if(client.Poll(0,SelectMode.SelectRead))break;
                byte[] pixels;
                int width,height;
                lock(sync)
                {
                    lastSeen=Now;
                    if(frame==null || previous==sequence)Monitor.Wait(sync,100);
                    if(stop)break;
                    if(frame==null || previous==sequence || Now-lastFrame>=600)continue;
                    streaming=true;
                    sending=pixels=frame;
                    previous=sequence;
                    width=bitmapWidth;height=bitmapHeight;
                }
                if(width==0 || height==0 || pixels.Length!=Math.Abs(width)*Math.Abs(height)*(width<0?2:4))break;
                Put(head,4,width);Put(head,8,height);Put(head,12,unchecked((int)previous));
                SendAll(client,head);
                SendAll(client,pixels);
                lock(sync) sending=null;
            }
        }

        private void Serve()
        {
            while(!stop)
            {
                try
                {
                    if(!listener.Poll(50000,SelectMode.SelectRead))continue;
                    using(var client=listener.Accept())
                    {
                        client.ReceiveTimeout=400;
                        client.SendTimeout=400;
                        client.NoDelay=true;
                        byte[] data=new byte[4096];
                        int n=0;
                        while(n<data.Length)
                        {
                            int k=client.Receive(data,n,data.Length-n,SocketFlags.None);
                            if(k<=0)break;
                            n+=k;
                            if(Encoding.ASCII.GetString(data,0,n).Contains("\r\n\r\n"))break;
                        }
                        var header=Encoding.ASCII.GetString(data,0,n);
                        if(header.StartsWith(streamRequest,StringComparison.Ordinal))
                        {
                            StreamFrames(client);
                            continue;
                        }
                        bool valid=header.StartsWith(request,StringComparison.Ordinal);
                        byte[] pixels=null; int w=0,h=0;
                        if(valid) lock(sync)
                        {
                            lastSeen=Now;
                            if(frame!=null && sequence==sent)Monitor.Wait(sync,80);
                            if(Now-lastFrame<600) {sending=pixels=frame;w=bitmapWidth;h=bitmapHeight;sent=sequence;}
                        }
                        string status=pixels!=null?"200 OK":valid?"503 Unavailable":"404 Not Found";
                        byte[] bmp=pixels!=null && w!=0?Bmp(w,h):null;
                        string mime=bmp==null?"image/jpeg":"image/bmp";
                        int length=(pixels?.Length??0)+(bmp?.Length??0);
                        byte[] head=Encoding.ASCII.GetBytes("HTTP/1.1 "+status+"\r\nConnection: close\r\nCache-Control: no-store\r\nContent-Type: "+mime+"\r\nContent-Length: "+length+"\r\n\r\n");
                        SendAll(client,head);
                        if(bmp!=null)SendAll(client,bmp);
                        if(pixels!=null)SendAll(client,pixels);
                    }
                }
                catch { if(!stop)Thread.Sleep(10); }
                finally {lock(sync){sending=null;streaming=false;}}
            }
        }
        public void Dispose()
        {
            stop=true;
            try {listener?.Close();} catch {}
            if(worker!=null && worker.IsAlive)worker.Join(500);
            Set(null);
        }
    }
}
