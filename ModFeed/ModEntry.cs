using System;
using System.Collections.Generic;

using CesiumLoader.SDK;
using CesiumLoader.SDK.Mods;
using CesiumLoader.SDK.Manifests;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using FairyGUI;
using UI;
using Object=UnityEngine.Object;

[assembly: ModManifest("吉星派对 · 独立直播画面","0.9.2","TenkinMori","通过独立 URP 相机输出本机 OBS 浏览器源。实验版，请先试录。",
 Permissions=ModPermission.ReadGameState|ModPermission.FileWrite|ModPermission.Camera|ModPermission.Network,
 SdkVersion="4.1.11",Platforms=ModPlatform.Windows)]
namespace AstralCleanFeed
{
    public static class ModEntry
    {
        public static void Main()=>ModBase.Run(new FeedMod(),10000,"AstralCleanFeed");
    }
    public sealed class FeedMod : ModBase
    {
        public override string Name=>"吉星派对 · 独立直播画面";
        public override string Version=>"0.9.2";
        public override string Author=>"TenkinMori";
        public override string Description=>"通过独立 URP 相机输出本机 OBS 浏览器源。实验版，请先试录。";
        private LocalFeed feed;
        private bool launchDirect;
        private bool rgb565,asyncMode,flipY,confirmed;
        private int generation,pending,submitted,delivered;
        private float oldest;
        private string asyncError;
        private Camera scene,hud;
        private SceneCopy copy,background;
        private RenderTexture world;
        private Camera cachedCamera;
        private int cachedFrame=-1;
        private bool composing,composedReported;
        private int compositeErrors;
        private bool reuse,waiting,copyReported;
        private int missed;
        private Camera expectedUI;
        private RenderTexture output;
        private Texture2D cpu;
        private bool selective,armed,valid,sceneDone,hudStarted,hudDone,started,reported;
        private int uiMask,frameId,errors;
        private UiFilter filter;
        private float next, interval,lastCapture;
        private string lastMode;
        private int frames;
        private float sampleStart;
        private bool sampled;
        private int outWidth,quality;
        private readonly List<GameObject> hidden=new List<GameObject>();
        private readonly List<int> layers=new List<int>();
        public override void OnLoad()
        {
            try
            {
                Config.SetDefault("autoStartDirect",false);
                Config.SetDefault("webGLStream",true);
                Config.SetDefault("asyncReadback",true);
                Config.SetDefault("flipY",false);
                Config.SetDefault("reuseScene",true);
                Config.SetDefault("uiMode",Config.GetBool("keepPublicUI",false)?"privacy":"clean");
                Config.SetDefault("hiddenUiNames","");
                Config.SetDefault("autoDetectModUI",true);
                Config.SetDefault("skipAutoModIds","");
                Config.SetDefault("width",1280);
                Config.SetDefault("fps",30);
                Config.SetDefault("rgb565",false);
                Config.SetDefault("jpegQuality",85);
                Config.SaveIfDirty();
                flipY=Config.GetBool("flipY",false);
                try {asyncMode=Config.GetBool("asyncReadback",true) && SystemInfo.supportsAsyncGPUReadback;}
                catch {asyncMode=false;}
                filter=new UiFilter(Config.GetString("uiMode","clean"),Config.GetString("hiddenUiNames",""),Hide);
                selective=filter.Mode!="clean";
                if(selective && Config.GetBool("autoDetectModUI",true))
                    filter.Auto=new ModWidgets(Config.GetString("skipAutoModIds",""),s=>Log.Info(s));
                reuse=Config.GetBool("reuseScene",true);
                outWidth=Mathf.Clamp(Config.GetInt("width",1280),480,2560)&~1;
                int fps=Mathf.Clamp(Config.GetInt("fps",30),5,144);
                rgb565=asyncMode && Config.GetBool("rgb565",false);
                interval=1f/(asyncMode?fps:Math.Min(30,fps));
                quality=Mathf.Clamp(Config.GetInt("jpegQuality",85),50,95);
                int ui=LayerMask.NameToLayer("UI");
                if(ui<0)throw new InvalidOperationException("找不到 UI 图层");
                uiMask=1<<ui;
                feed=new LocalFeed(SdkPath.GetModDirectory("AstralCleanFeed"));
                feed.Start(asyncMode && Config.GetBool("webGLStream",true),fps);
                RenderPipelineManager.beginCameraRendering+=Before;
                RenderPipelineManager.endCameraRendering+=After;
                launchDirect=asyncMode && Config.GetBool("autoStartDirect",false);
                started=true;
                Log.Info("独立画面已就绪，请在 OBS 浏览器源选择 viewer.html。目标 "+outWidth+"px @ "+fps+" FPS，UI 模式 = "+filter.Mode);
            }
            catch(Exception e) { Warn(e); OnUnload(); }
        }

        private void Warn(Exception e)
        {
            if(errors++<4) Log.Warn("独立画面暂停 "+e.GetType().Name+" "+e.Message);
        }

        private Camera Make(bool overlay)
        {
            var go=new GameObject(overlay?"AstralFeed.PublicUI":"AstralFeed.World");
            try
            {
                Object.DontDestroyOnLoad(go);
                var cam=go.AddComponent<Camera>();
                cam.enabled=false;
                var data=CameraExtensions.GetUniversalAdditionalCameraData(cam);
                data.renderType=overlay?CameraRenderType.Overlay:CameraRenderType.Base;
                data.SetRenderer(overlay?3:1);
                data.renderPostProcessing=false;
                data.renderShadows=!overlay;
                return cam;
            }
            catch { Object.Destroy(go); throw; }
        }

        private void Ensure(int height, bool clone)
        {
            if(output==null || !output.IsCreated() || height!=output.height)
            {
                Release();
                output=new RenderTexture(outWidth,height,24,RenderTextureFormat.ARGB32);
                output.Create();
                if(!output.IsCreated())throw new InvalidOperationException("无法创建直播纹理");
                // Allocate the CPU texture only for JPEG fallback.
            }
            if(clone && scene==null)
            {
                scene=Make(false);
                if(selective)
                {
                    hud=Make(true);
                    var stack=CameraExtensions.GetUniversalAdditionalCameraData(scene).cameraStack;
                    if(stack==null)throw new InvalidOperationException("渲染器不支持相机堆叠");
                    stack.Add(hud);
                }
            }
        }

        private void Copy(Camera dest,Camera source,bool overlay)
        {
            dest.CopyFrom(source);
            dest.transform.position=source.transform.position;
            dest.transform.rotation=source.transform.rotation;
            dest.targetTexture=output;
            dest.rect=new Rect(0,0,1,1);
            dest.aspect=source.aspect;
            dest.depth=overlay?101:100;
            dest.cullingMask=overlay?(source.cullingMask & uiMask):(source.cullingMask & ~uiMask);
            dest.clearFlags=overlay?CameraClearFlags.Depth:
                (source.clearFlags==CameraClearFlags.Skybox?CameraClearFlags.Skybox:CameraClearFlags.SolidColor);
            dest.enabled=true;
        }

        private void StartDirect()
        {
            var path=System.IO.Path.Combine(SdkPath.GetModDirectory("AstralCleanFeed"),"AstralParty_Capture.exe");
            if(!System.IO.File.Exists(path)){Log.Warn("未找到同目录 AstralParty_Capture.exe，保留浏览器模式");return;}
            // The Windows player retains Unity's file URI handler.
            // Only the bundled companion is eligible, never a URL from config.
            var file=new Uri(System.IO.Path.GetFullPath(path));
            if(!file.IsFile || file.IsUnc)return;
            UnityEngine.Application.OpenURL(file.AbsoluteUri);
            Log.Info("已请求系统打开配套 AstralParty_Capture.exe");
        }

        public override void OnLateUpdate()
        {
            if(!started)return;
            // Start once after the loader finishes initialization, never on a render callback.
            if(launchDirect)
            {
                launchDirect=false;
                try { StartDirect(); }
                catch(Exception e){Log.Warn("无法自动启动 Direct，可手动启动。"+e.GetType().Name+" "+e.Message);}
            }
            try
            {
                Restore();
                if(asyncMode && (asyncError!=null || (pending>0 && Time.realtimeSinceStartup-oldest>1.5f)))
                    FallBack(asyncError??"timeout");
                if(waiting)
                {
                    waiting=false;
                    if(copy.Completed==frameId && feed.Wanted)
                    {
                        if(selective)
                        {
                            cachedCamera=copy.Source;
                            cachedFrame=frameId;
                        }
                        else ReadBack();
                        missed=0;
                        if(!selective && !copyReported) { Log.Info("Cesium 单次渲染已出帧"); copyReported=true; }
                    }
                    else if(feed.Wanted && ++missed>=3)
                    {
                        reuse=false;
                        Log.Warn("单次渲染不可用，回退独立相机。"+copy.Error);
                    }
                    copy.Source=null;
                    copy.Destination=null;
                }
                if(armed)
                {
                    Disable();
                    if(composing)
                    {
                        composing=false;
                        if(background.Completed!=frameId || !sceneDone || !hudDone || !valid)
                        {
                            valid=false;
                            if(++compositeErrors>=3)
                            {
                                reuse=false;
                                Log.Warn("场景合成失败，回退独立相机。"+background.Error);
                            }
                        }
                        else
                        {
                            compositeErrors=0;
                            if(!composedReported){Log.Info("场景复用与过滤 HUD 合成成功");composedReported=true;}
                        }
                    }
                    if(valid && sceneDone && (!selective || hudDone) && feed.Wanted) ReadBack();
                    else if(feed.Wanted) {feed.Set(null);if(errors++<3)Log.Warn("相机回调不完整，已丢弃本帧。");}
                }
                float now=Time.realtimeSinceStartup;
                if(!feed.Wanted || now+0.00035f<next || (asyncMode && (pending>=3 || feed.Backlogged)))return;
                // Keep the deadline on its original cadence despite game-frame jitter.
                next=now-next>=interval ? now : next+interval;
                filter.Auto?.Refresh(now);
                var ui=StageCamera.main;
                var src=FeedCamera.Select(ui,out var mode);
                if(mode!=lastMode)
                {
                    Invalidate();
                    lastMode=mode;
                    frames=0;
                    sampled=false;
                    sampleStart=now;
                    Log.Info("直播相机切换 "+mode);
                }
                if(src==null || (selective && (ui==null || !ui.isActiveAndEnabled)))
                {feed.Set(null);return;}
                int h=Mathf.Clamp(Mathf.RoundToInt(outWidth/Mathf.Max(.1f,src.aspect)),240,1440)&~1;
                bool compose=false;
                if(reuse && ui!=null && ui.isActiveAndEnabled && (src.cullingMask & uiMask)==0)
                {
                    try
                    {
                        var cameraData=src.GetComponent<UniversalAdditionalCameraData>();
                        if(cameraData!=null && cameraData.renderType==CameraRenderType.Base &&
                           cameraData.cameraStack!=null && cameraData.cameraStack.Contains(ui))
                        {
                            Ensure(h,selective);
                            if(selective)
                            {
                                if(world==null || !world.IsCreated())
                                {
                                    cachedFrame=-1;
                                    if(world!=null)Object.Destroy(world);
                                    world=new RenderTexture(outWidth,h,0,RenderTextureFormat.ARGB32);
                                    world.Create();
                                    if(!world.IsCreated())throw new InvalidOperationException("场景缓存创建失败");
                                }
                                if(background==null)background=new SceneCopy{Background=true};
                                // Offscreen cameras may precede the game camera in URP.
                                compose=cachedCamera==src && cachedFrame>=0 &&
                                    Time.frameCount-cachedFrame<=3 && now-lastCapture<0.08f;
                                lastCapture=now;
                            }
                            if(copy==null)copy=new SceneCopy();
                            copy.Error=null;
                            copy.Source=src;
                            copy.Destination=selective?world:output;
                            expectedUI=ui;
                            frameId=copy.Requested=Time.frameCount;
                            waiting=true;
                            if(!selective)return;
                        }
                    }
                    catch(Exception e) { reuse=false; Warn(e); }
                }
                Ensure(h,true);
                Copy(scene,src,false);
                composing=compose;
                if(compose)
                {
                    scene.cullingMask=0;
                    scene.clearFlags=CameraClearFlags.SolidColor;
                    background.Source=scene;
                    background.Destination=world;
                    background.Error=null;
                    background.Requested=Time.frameCount;
                }
                if(selective) Copy(hud,ui,true);
                valid=true;
                sceneDone=hudStarted=hudDone=false;
                frameId=Time.frameCount;
                armed=true;
            }
            catch(Exception e)
            {
                Disable(); Restore(); feed.Set(null); Warn(e);
                next=Time.realtimeSinceStartup+2;
            }
        }

        private void Before(ScriptableRenderContext ctx, Camera cam)
        {
            if(waiting && cam==copy.Source && Time.frameCount==frameId)
            {
                try
                {
                    var data=cam.GetComponent<UniversalAdditionalCameraData>();
                    if(data!=null && data.renderType==CameraRenderType.Base && data.cameraStack!=null &&
                       data.cameraStack.Contains(expectedUI) && cam.targetTexture==null &&
                       (cam.cullingMask & uiMask)==0)
                        data.scriptableRenderer.EnqueuePass(copy);
                }
                catch(Exception e) { copy.Error=e.Message; }
            }
            if(hidden.Count>0) {valid=false;Restore();}
            if(!armed)return;
            if(cam==scene && ((cam.cullingMask & uiMask)!=0 || cam.targetTexture!=output))valid=false;
            if(composing && cam==scene && valid)
            {
                try {cam.GetComponent<UniversalAdditionalCameraData>().scriptableRenderer.EnqueuePass(background);}
                catch(Exception e){valid=false;background.Error=e.Message;}
            }
            if(!selective || cam!=hud)return;
            try
            {
                var root=GRoot.inst;
                if(root==null || !root.onStage || cam.cullingMask!=uiMask) {valid=false;return;}
                filter.Scan(root);
                hudStarted=true;
            }
            catch(Exception e) {valid=false; Restore(); Warn(e);}
        }
        private void After(ScriptableRenderContext ctx, Camera cam)
        {
            if(!armed)return;
            if(cam==scene) sceneDone=Time.frameCount==frameId;
            if(selective && cam==hud)
            {
                Restore();
                hudDone=hudStarted && Time.frameCount==frameId;
                if(!hudDone) valid=false;
            }
        }
        private void Hide(GObject item)
        {
            if(item==null || item.isDisposed || !item.visible)return;
            var t=item.displayObject.cachedTransform;
            if(t==null)throw new InvalidOperationException("控件没有渲染节点");
            Exclude(t,0);
        }
        private void Exclude(Transform t,int depth)
        {
            if(depth>90 || hidden.Count>5000)throw new InvalidOperationException("Transform hierarchy limit");
            var go=t.gameObject;
            if((uiMask & (1<<go.layer))!=0)
            {
                hidden.Add(go); layers.Add(go.layer);
                go.layer=0;
            }
            for(int i=0;i<t.childCount;i++)Exclude(t.GetChild(i),depth+1);
        }
        private void Restore()
        {
            for(int i=hidden.Count-1;i>=0;i--)
                try {if(hidden[i]!=null)hidden[i].layer=layers[i];} catch {valid=false;}
            hidden.Clear(); layers.Clear();
        }
        private void Invalidate()
        {
            generation++;
            pending=0;
            asyncError=null;
        }
        private void FallBack(string reason)
        {
            if(rgb565)
            {
                rgb565=false;
                confirmed=false;
                Invalidate();
                Log.Warn("RGB565 不可用，恢复 BGRA32。"+reason);
                return;
            }
            asyncMode=false;
            interval=Math.Max(interval,1f/30);
            Invalidate();
            Log.Warn("异步回读不可用，回退 JPEG。"+reason);
        }
        private void QueueRead()
        {
            int version=generation, id=++submitted,w=output.width,h=output.height;
            if(pending++==0)oldest=Time.realtimeSinceStartup;
            using(var cmd=new CommandBuffer())
            {
                cmd.RequestAsyncReadback(output,0,rgb565?TextureFormat.RGB565:TextureFormat.BGRA32,request=>
                {
                    if(!started || generation!=version)return;
                    pending--;
                    try
                    {
                        if(request.hasError || !request.done) {asyncError="GPU readback failed";return;}
                        if(id<=delivered || !feed.Wanted || feed.Backlogged)return;
                        var src=request.GetData<byte>();
                        if(src.Length!=w*h*(rgb565?2:4)) {asyncError="unexpected pixel stride";return;}
                        var bytes=feed.Acquire(src.Length);
                        if(bytes==null)return;
                        src.CopyTo(bytes);
                        feed.Set(bytes,rgb565?-w:w,flipY?-h:h);
                        delivered=id;
                        oldest=Time.realtimeSinceStartup;
                        if(!confirmed) {confirmed=true;Log.Info(rgb565?"异步 RGB565 回读成功":"异步 BGRA 回读成功，已跳过 JPEG 编码");}
                        Record();
                    }
                    catch(Exception ex){asyncError=ex.GetType().Name+" "+ex.Message;}
                });
                Graphics.ExecuteCommandBuffer(cmd);
            }
        }
        private void ReadBack()
        {
            if(asyncMode)
            {
                if(feed.Backlogged)return;
                try {QueueRead();return;}
                catch(Exception ex){FallBack(ex.GetType().Name+" "+ex.Message);if(asyncMode)return;}
            }
            if(cpu==null)cpu=new Texture2D(output.width,output.height,TextureFormat.RGB24,false);
            var old=RenderTexture.active;
            try
            {
                RenderTexture.active=output;
                cpu.ReadPixels(new Rect(0,0,output.width,output.height),0,0,false);
            }
            finally { RenderTexture.active=old; }
            byte[] jpg=ImageConversion.EncodeToJPG(cpu,quality);
            if(jpg==null || jpg.Length<4)throw new InvalidOperationException("JPEG encoding failed");
            feed.Set(jpg);
            Record();
        }
        private void Record()
        {
            float elapsed=Time.realtimeSinceStartup-sampleStart;
            frames++;
            if(!sampled && elapsed>=5f)
            {
                sampled=true;
                Log.Info("独立画面 "+lastMode+" "+output.width+"x"+output.height+" 实际输出约 "+Mathf.RoundToInt(frames/elapsed)+" FPS");
            }
            if(!reported){Log.Info("独立画面首帧完成 "+output.width+"x"+output.height);reported=true;}
        }
        private void Disable()
        {
            armed=false;
            if(scene!=null)scene.enabled=false;
            if(hud!=null)hud.enabled=false;
        }
        private void Release()
        {
            Invalidate();
            Disable();
            if(scene!=null) {scene.targetTexture=null;Object.Destroy(scene.gameObject);}
            if(hud!=null) {hud.targetTexture=null;Object.Destroy(hud.gameObject);}
            cachedFrame=-1;
            cachedCamera=null;
            composing=false;
            if(background!=null){background.Source=null;background.Destination=null;background.Requested=-1;}
            if(world!=null){world.Release();Object.Destroy(world);world=null;}
            if(cpu!=null)Object.Destroy(cpu);
            if(output!=null) {output.Release();Object.Destroy(output);}
            scene=hud=null; output=null;cpu=null;
        }
        public override void OnUnload()
        {
            started=false;
            waiting=false;
            if(copy!=null) {copy.Requested=-1; copy.Source=null; copy.Destination=null;}
            RenderPipelineManager.beginCameraRendering-=Before;
            RenderPipelineManager.endCameraRendering-=After;
            Restore();
            Release();
            feed?.Dispose();feed=null;
        }
    }
}
