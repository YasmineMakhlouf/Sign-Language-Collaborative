using UnityEngine;
using UnityEngine.UI;

namespace SawtakBeidak.SignUniverse
{
    public class UniverseView : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private RawImage target;
        [SerializeField, Range(0.5f, 1f), Tooltip("1 = full resolution. Lower it on slow phones.")] private float resolutionScale = 1f;
        [SerializeField, Tooltip("Anti-aliasing samples (1, 2 or 4).")] private int antiAliasing = 2;

        private RenderTexture texture;

        public Camera ViewCamera => viewCamera;
        public RawImage Target => target;
        public int PixelWidth => texture != null ? texture.width : Mathf.Max(1, Screen.width);
        public int PixelHeight => texture != null ? texture.height : Mathf.Max(1, Screen.height);

        private void OnEnable() => EnsureTexture();

        private void Update()
        {
            int w = Mathf.Max(64, Mathf.RoundToInt(Screen.width * resolutionScale));
            int h = Mathf.Max(64, Mathf.RoundToInt(Screen.height * resolutionScale));
            if (texture == null || texture.width != w || texture.height != h) EnsureTexture();
        }

        private void EnsureTexture()
        {
            if (viewCamera == null || target == null) return;
            int w = Mathf.Max(64, Mathf.RoundToInt(Screen.width * resolutionScale));
            int h = Mathf.Max(64, Mathf.RoundToInt(Screen.height * resolutionScale));
            if (texture != null && texture.width == w && texture.height == h) return;
            Release();
            int samples = Core.RenderTextureSafety.SupportedSamples(w, h, RenderTextureFormat.ARGB32, 24, antiAliasing);
            texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
            {
                name = "SignUniverseView",
                antiAliasing = samples,
            };
            texture.Create();
            viewCamera.allowMSAA = samples > 1;
            viewCamera.clearFlags = CameraClearFlags.SolidColor;
            viewCamera.targetTexture = texture;
            target.texture = texture;
            target.enabled = true;
        }

        public bool ScreenToView(Vector2 screenPosition, Camera eventCamera, out Vector2 viewPixels)
        {
            viewPixels = default;
            if (target == null) return false;
            var rect = target.rectTransform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, screenPosition, eventCamera, out var local)) return false;
            var r = rect.rect;
            float u = (local.x - r.xMin) / Mathf.Max(1f, r.width), v = (local.y - r.yMin) / Mathf.Max(1f, r.height);
            viewPixels = new Vector2(u * PixelWidth, v * PixelHeight);
            return true;
        }

        public float ViewPixelsPerScreenPixel => target == null ? 1f : PixelHeight / Mathf.Max(1f, Screen.height);

        private void OnDisable() => Release();

        private void Release()
        {
            if (viewCamera != null && viewCamera.targetTexture == texture) viewCamera.targetTexture = null;
            if (target != null && target.texture == texture) target.texture = null;
            if (texture != null)
            {
                texture.Release();
                Destroy(texture);
                texture = null;
            }
        }
    }
}
