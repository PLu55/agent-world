using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;

namespace AgentWorld
{
    // Turns the presentation layer off when nothing is drawn (-nographics).
    static class PresentationStartup
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void DisableWithoutGraphics()
        {
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                return;

            // Without this system no agent gets the presentation components.
            var smoothing = world.GetExistingSystem<MotionSmoothingSystem>();
            if (smoothing != SystemHandle.Null)
                world.Unmanaged.ResolveSystemStateRef(smoothing).Enabled = false;
        }
    }
}
