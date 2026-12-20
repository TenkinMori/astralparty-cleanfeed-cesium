using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace AstralCleanFeed
{
    // Read only the intermediate base camera color before the overlay camera draws.
    internal sealed class SceneCopy : ScriptableRenderPass
    {
        internal Camera Source;
        internal bool Background;
        internal RenderTexture Destination;
        internal int Requested = -1, Completed = -1;
        internal string Error;
        internal SceneCopy() { renderPassEvent=RenderPassEvent.AfterRenderingTransparents; }
        public override void Execute(ScriptableRenderContext context, ref RenderingData data)
        {
            if (Requested!=Time.frameCount || Source==null || data.cameraData.camera!=Source ||
                data.cameraData.renderType!=CameraRenderType.Base || data.cameraData.resolveFinalTarget ||
                Destination==null || !Destination.IsCreated()) return;
            try
            {
                var handle=data.cameraData.renderer.cameraColorTargetHandle;
                if(handle==null || handle.rt==null || handle.rt==Destination) {Error="No intermediate color texture";return;}
                var depth=data.cameraData.renderer.cameraDepthTargetHandle;
                if(depth==null) {Error="No depth target";return;}
                using(var cmd=new CommandBuffer())
                {
                    if(Background)cmd.Blit(Destination,handle.rt);
                    else cmd.Blit(handle.rt,Destination);
                    cmd.SetRenderTarget(handle.nameID,depth.nameID);
                    context.ExecuteCommandBuffer(cmd);
                }
                Completed=Requested;
            }
            catch(System.Exception e) {Error=e.Message;}
        }
    }
}
