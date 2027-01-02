using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace CoreZero.EditorTools
{
    /// <summary>Text resources: TextMeshPro essentials, static SDF fonts and the menu materials.</summary>
    public static class UiSetup
    {
        const string Fonts = "Assets/CoreZero/Resources/Fonts", UiFolder = "Assets/CoreZero/Resources/UI";

        /// <summary>Batch mode: run without -quit; package import finishes after the method returns.</summary>
        public static void ImportTextEssentials()
        {
            AssetDatabase.importPackageCompleted += _ => EditorApplication.Exit(0);
            AssetDatabase.importPackageFailed += (_, error) => { Debug.LogError(error); EditorApplication.Exit(1); };
            AssetDatabase.ImportPackage(Path.GetFullPath("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage"), false);
        }

        public static void Build()
        {
            Directory.CreateDirectory(UiFolder);
            AssetDatabase.Refresh();
            Font("Rajdhani", "Rajdhani-SemiBold.ttf");
            Holo("HoloPanel", 0.0016f, 1f);
            Holo("HoloButton", 0.0012f, 0f);
            Holo("HoloBar", 0f, 0f);
            string path = UiFolder + "/Panel.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) == null)
                AssetDatabase.CreateAsset(new Material(Shader.Find("CoreZero/Panel")), path);
            if (AssetDatabase.LoadAssetAtPath<Material>(UiFolder + "/Card.mat") == null)
                AssetDatabase.CreateAsset(new Material(Shader.Find("CoreZero/Card")), UiFolder + "/Card.mat");
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { UiFolder + "/Cards" }))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid));
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.anisoLevel = 4;
                importer.SaveAndReimport();
            }
            AssetDatabase.SaveAssets();
            Debug.Log("CoreZero UI resources ready.");
        }

        static void Holo(string name, float line, float grid)
        {
            string path = $"{UiFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null) AssetDatabase.CreateAsset(material = new Material(Shader.Find("CoreZero/Holo")), path);
            material.SetFloat("_Line", line);
            material.SetFloat("_Grid", grid);
            EditorUtility.SetDirty(material);
        }

        static void Font(string name, string file)
        {
            string path = $"{Fonts}/{name} SDF.asset";
            if (AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path) != null) return;
            var asset = TMP_FontAsset.CreateFontAsset(AssetDatabase.LoadAssetAtPath<Font>($"{Fonts}/{file}"));
            string ascii = new string(Enumerable.Range(32, 95).Select(c => (char)c).ToArray()) + "°×•";
            asset.TryAddCharacters(ascii, out _);
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            AssetDatabase.CreateAsset(asset, path);
            asset.material.name = name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);
            foreach (var atlas in asset.atlasTextures) AssetDatabase.AddObjectToAsset(atlas, asset);
            var overlay = new Material(asset.material) { shader = Shader.Find("TextMeshPro/Mobile/Distance Field Overlay") };
            AssetDatabase.CreateAsset(overlay, $"{Fonts}/{name} Overlay.mat");
        }
    }
}
