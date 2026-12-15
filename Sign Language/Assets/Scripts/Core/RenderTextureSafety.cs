using UnityEngine;

namespace SawtakBeidak.Core
{
    public static class RenderTextureSafety
    {
        public static int SupportedSamples(int width, int height, RenderTextureFormat format, int depthBits, int requested)
        {
            requested = Mathf.Clamp(requested, 1, 8);
            if (requested <= 1) return 1;
            int best = Query(width, height, format, depthBits, requested);
            if (best < requested && requested == 2)
            {
                int four = Query(width, height, format, depthBits, 4);
                if (four == 4) return 4;
            }
            return Mathf.Max(1, best);
        }

        private static int Query(int width, int height, RenderTextureFormat format, int depthBits, int samples)
        {
            var desc = new RenderTextureDescriptor(Mathf.Max(1, width), Mathf.Max(1, height), format, depthBits) { msaaSamples = samples };
            int supported = SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc);
            return supported <= 0 ? 1 : supported;
        }

        public static void MakeSafe(RenderTexture texture)
        {
            if (texture == null || texture.antiAliasing <= 1) return;
            int samples = SupportedSamples(texture.width, texture.height, texture.format, texture.depth, texture.antiAliasing);
            if (samples == texture.antiAliasing) return;
            bool created = texture.IsCreated();
            if (created) texture.Release();
            texture.antiAliasing = samples;
            if (created) texture.Create();
            Debug.Log($"[Rendering] {texture.name}: {samples}x anti-aliasing (the requested amount isn't supported on this GPU).");
        }
    }
}
