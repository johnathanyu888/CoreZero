using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CoreZero.EditorTools
{
    /// <summary>
    /// Packs the CC0 surfaces in Assets/external/pbr (ArtSource/fetch_surfaces.py) into one array for the hull shader.
    /// RG = normal slope, B = height (or how solid the grate is), A = roughness about its own middle.
    /// </summary>
    static class SurfaceMaps
    {
        const int Size = 512;
        const string Source = "Assets/external/pbr", Path = "Assets/CoreZero/Generated/SurfaceMaps.asset";
        // In the order of the layer numbers ArenaBuilder.Bake writes; the number is how strongly the relief shows.
        static readonly (string name, float relief)[] Layers =
        { ("PowderCoat", 0.35f), ("BrushedSteel", 0.45f), ("Gunmetal", 0.4f), ("Rubber", 0.8f), ("WallPlating", 0.7f), ("Grate", 1f), ("CarbonFibre", 0.7f) };

        public static Texture2DArray Build()
        {
            var array = new Texture2DArray(Size, Size, Layers.Length, TextureFormat.RGBA32, true, true)
            { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
            for (int layer = 0; layer < Layers.Length; layer++)
            {
                var (name, relief) = Layers[layer];
                var normal = Read(name, "Normal");
                var rough = Read(name, "Roughness");
                var height = Read(name, name == "Grate" ? "Opacity" : "Height");
                float middle = rough.Average(c => c.r), low = height.Min(c => c.r), high = height.Max(c => c.r);
                var pixels = new Color[Size * Size];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float z = Mathf.Max(0.2f, normal[i].b * 2f - 1f);
                    pixels[i] = new Color(0.5f + (normal[i].r - 0.5f) / z * relief, 0.5f + (normal[i].g - 0.5f) / z * relief,
                                          Mathf.InverseLerp(low, high, height[i].r), 0.5f + rough[i].r - middle);
                }
                array.SetPixels(pixels, layer);
            }
            array.Apply(true, true);
            AssetDatabase.DeleteAsset(Path);
            AssetDatabase.CreateAsset(array, Path);
            return array;
        }

        static Color[] Read(string name, string map)
        {
            string file = $"{Source}/{name}_{map}.jpg";
            if (!File.Exists(file)) throw new FileNotFoundException($"{file} is missing; run ArtSource/fetch_surfaces.py.");
            var full = new Texture2D(2, 2, TextureFormat.RGB24, true, true);
            full.LoadImage(File.ReadAllBytes(file));
            int mip = Mathf.RoundToInt(Mathf.Log(full.width / Size, 2f));
            var pixels = full.GetPixels(mip);
            Object.DestroyImmediate(full);
            return pixels;
        }
    }
}
