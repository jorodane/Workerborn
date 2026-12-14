using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Workerborn
{
    public sealed class ColorVisionFeature : FullScreenPassRendererFeature
    {
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!Application.isPlaying || VideoPreferences.VisionMode == 0 ||
                renderingData.cameraData.cameraType != CameraType.Game || renderingData.cameraData.camera.targetTexture != null)
                return;
            base.AddRenderPasses(renderer, ref renderingData);
        }
    }
}
