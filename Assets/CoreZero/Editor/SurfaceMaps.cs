using UnityEditor;
using UnityEngine;

namespace CoreZero.EditorTools
{
    /// <summary>
    /// Tiling surface detail from periodic noise, one array slice per material family:
    /// 0 painted plate, 1 brushed metal, 2 tread plate, 3 rubber. RG = normal slope, B = height, A = roughness.
    /// </summary>
    static class SurfaceMaps
    {
        const int Size = 256, Layers = 4;
        const string Path = "Assets/CoreZero/Generated/SurfaceMaps.asset";

        public static Texture2DArray Build()
        {
            var array = new Texture2DArray(Size, Size, Layers, TextureFormat.RGBA32, true, true)
            { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var height = new float[Size * Size];
            var rough = new float[Size * Size];
            var pixels = new Color32[Size * Size];
            for (int layer = 0; layer < Layers; layer++)
            {
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    (height[y * Size + x], rough[y * Size + x]) = Sample(layer, (float)x / Size, (float)y / Size);
                float strength = layer == 2 ? 3f : layer == 1 ? 0.8f : 1.6f;
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float dx = height[y * Size + (x + 1) % Size] - height[y * Size + (x + Size - 1) % Size];
                    float dy = height[(y + 1) % Size * Size + x] - height[(y + Size - 1) % Size * Size + x];
                    pixels[y * Size + x] = new Color(0.5f - dx * strength, 0.5f - dy * strength, height[y * Size + x], rough[y * Size + x]);
                }
                array.SetPixels32(pixels, layer);
            }
            array.Apply(true, true);
            AssetDatabase.DeleteAsset(Path);
            AssetDatabase.CreateAsset(array, Path);
            return array;
        }

        static (float height, float rough) Sample(int layer, float u, float v)
        {
            switch (layer)
            {
                case 0: // orange peel, a few long scratches that catch the light
                {
                    float peel = Fbm(u, v, 24, 24, 3);
                    float scratch = Mathf.Max(0f, Fbm(u + v, v, 3, 90, 2) - 0.72f) * 3.5f;
                    float stain = Fbm(u, v, 4, 4, 4);
                    return (0.5f + (peel - 0.5f) * 0.07f - scratch * 0.2f, 0.5f + (stain - 0.5f) * 0.6f - scratch * 0.4f);
                }
                case 1: // brushed: stretched noise
                {
                    float brush = Fbm(u, v, 2, 128, 2);
                    return (0.5f + (brush - 0.5f) * 0.12f, 0.5f + (brush - 0.5f) * 0.7f + (Fbm(u, v, 5, 5, 3) - 0.5f) * 0.5f);
                }
                case 2: // tread: raised lozenges, alternating direction
                {
                    float cu = u * 8f, cv = v * 8f;
                    bool turn = ((int)cu + (int)cv & 1) == 0;
                    float a = cu % 1f - 0.5f, b = cv % 1f - 0.5f;
                    float along = (turn ? a + b : a - b) * 0.707f, across = (turn ? a - b : a + b) * 0.707f;
                    float bump = Mathf.Clamp01(1f - new Vector2(along / 0.36f, across / 0.1f).magnitude);
                    float wear = Fbm(u, v, 16, 16, 3);
                    return (0.3f + Mathf.Sqrt(bump) * 0.6f + (wear - 0.5f) * 0.1f, 0.55f - bump * 0.3f + (wear - 0.5f) * 0.4f);
                }
                default: // rubber: fine grain
                {
                    float grain = Fbm(u, v, 64, 64, 2);
                    return (0.5f + (grain - 0.5f) * 0.6f, 0.5f + (grain - 0.5f) * 0.3f);
                }
            }
        }

        static float Fbm(float u, float v, int px, int py, int octaves)
        {
            float sum = 0f, weight = 0.5f, total = 0f;
            for (int o = 0; o < octaves; o++, px *= 2, py *= 2, weight *= 0.5f)
            {
                sum += Noise(u * px, v * py, px, py) * weight;
                total += weight;
            }
            return sum / total;
        }

        /// <summary>Value noise that wraps every (px, py) cells, so the texture tiles.</summary>
        static float Noise(float x, float y, int px, int py)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float H(int i, int j)
            {
                uint h = (uint)((i % px + px) % px * 374761393 + (j % py + py) % py * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return (h ^ (h >> 16)) / (float)uint.MaxValue;
            }
            return Mathf.Lerp(Mathf.Lerp(H(ix, iy), H(ix + 1, iy), fx), Mathf.Lerp(H(ix, iy + 1), H(ix + 1, iy + 1), fx), fy);
        }
    }
}
