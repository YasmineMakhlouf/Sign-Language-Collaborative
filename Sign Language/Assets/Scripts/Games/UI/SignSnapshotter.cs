using System;
using System.Collections;
using System.Collections.Generic;
using SawtakBeidak.Learning.Character;
using UnityEngine;

namespace SawtakBeidak.Games
{
    public class SignSnapshotter : MonoBehaviour
    {
        [SerializeField] private SignCharacterController sima;
        [SerializeField] private int size = 256;

        private readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
        private RenderTexture scratch;

        public SignCharacterController Sima => sima;

        public bool TryGet(string label, out Sprite sprite) => cache.TryGetValue(label, out sprite) && sprite != null;

        public IEnumerator Prepare(IList<string> labels, Func<bool> stillWanted)
        {
            if (sima == null || !sima.IsReady || sima.Texture == null) yield break;
            foreach (var label in labels)
            {
                if (stillWanted != null && !stillWanted()) yield break;
                if (cache.ContainsKey(label) || !sima.ShowSign(label)) continue;
                yield return null;
                yield return null;
                yield return new WaitForEndOfFrame();
                if (this == null || sima == null) yield break;
                cache[label] = Capture(sima.Texture);
            }
            if (sima != null) sima.StopSign();
        }

        private Sprite Capture(RenderTexture source)
        {
            if (scratch == null) scratch = new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32) { name = "SignSnapshotScratch" };
            Graphics.Blit(source, scratch);
            var previous = RenderTexture.active;
            RenderTexture.active = scratch;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "SignSnapshot", wrapMode = TextureWrapMode.Clamp };
            texture.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            texture.Apply(false, true);
            RenderTexture.active = previous;
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private void OnDestroy()
        {
            foreach (var sprite in cache.Values)
            {
                if (sprite == null) continue;
                Destroy(sprite.texture);
                Destroy(sprite);
            }
            cache.Clear();
            if (scratch != null) { scratch.Release(); Destroy(scratch); }
        }
    }
}
