using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace CoreZero.EditorTools
{
    /// <summary>Phase 0: OpenXR for Quest (Android) and PCVR (Windows), Quest graphics profile. Safe to re-run.</summary>
    public static class ProjectSetup
    {
        [MenuItem("CoreZero/Apply XR Project Settings")]
        public static void Apply()
        {
            foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android }) ConfigureXR(group);

            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "CoreZero";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.corezero.game");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });

            var quest = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            quest.msaaSampleCount = 4;
            quest.renderScale = 1f;
            quest.supportsHDR = false;
            Set(quest, "m_MainLightShadowsSupported", 0);
            Set(quest, "m_AdditionalLightsRenderingMode", 0); // Hull.shader has its own cheap reactor light there
            var pc = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            // Post passes force an intermediate target on Quest and can undo foveation.
            var mobile = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/Mobile_Renderer.asset");
            mobile.postProcessData = null;
            EditorUtility.SetDirty(mobile);
            pc.supportsHDR = true;
            pc.msaaSampleCount = 4;
            Set(pc, "m_MainLightShadowsSupported", 1);
            Set(pc, "m_ShadowCascadeCount", 2);
            Set(pc, "m_AdditionalLightsRenderingMode", 1);
            Set(pc, "m_AdditionalLightShadowsSupported", 1);
            Set(pc, "m_AdditionalLightsShadowmapResolution", 2048); // six reactor faces and the bench spot
            var ao = AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset").First(a => a.name == "ScreenSpaceAmbientOcclusion");
            Set(ao, "m_Settings.Downsample", 1); // half resolution keeps it affordable at 90 Hz
            Set(ao, "m_Settings.Intensity", 1.6f);
            Set(ao, "m_Settings.Radius", 0.35f);
            Set(ao, "m_Settings.DirectLightingStrength", 0.35f);
            EditorUtility.SetDirty(pc);
            EditorUtility.SetDirty(quest);
            AssetDatabase.SaveAssets();
            Debug.Log("CoreZero project settings applied.");
        }

        internal static void Set(Object asset, string property, float value)
        {
            var serialized = new SerializedObject(asset);
            var field = serialized.FindProperty(property);
            if (field.propertyType == SerializedPropertyType.Boolean) field.boolValue = value != 0f;
            else if (field.propertyType == SerializedPropertyType.Float) field.floatValue = value;
            else field.intValue = (int)value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        static void ConfigureXR(BuildTargetGroup group)
        {
            string key = XRGeneralSettings.k_SettingsKey;
            if (!EditorBuildSettings.TryGetConfigObject(key, out XRGeneralSettingsPerBuildTarget perTarget))
            {
                perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                if (!AssetDatabase.IsValidFolder("Assets/XR")) AssetDatabase.CreateFolder("Assets", "XR");
                AssetDatabase.CreateAsset(perTarget, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(key, perTarget, true);
            }
            if (!perTarget.HasSettingsForBuildTarget(group)) perTarget.CreateDefaultSettingsForBuildTarget(group);
            if (!perTarget.HasManagerSettingsForBuildTarget(group)) perTarget.CreateDefaultManagerSettingsForBuildTarget(group);
            XRPackageMetadataStore.AssignLoader(perTarget.ManagerSettingsForBuildTarget(group), typeof(OpenXRLoader).FullName, group);
            EditorUtility.SetDirty(perTarget);

            FeatureHelpers.RefreshFeatures(group);
            var openXR = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            openXR.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            if (group == BuildTargetGroup.Android) openXR.foveatedRenderingApi = OpenXRSettings.BackendFovationApi.SRPFoveation;
            var wanted = group == BuildTargetGroup.Android
                ? new[] { "MetaQuestFeature", "DisplayUtilitiesFeature", "FoveatedRenderingFeature", "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile" }
                : new[] { "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile", "ValveIndexControllerProfile" };
            foreach (var feature in openXR.GetFeatures().Where(f => wanted.Contains(f.GetType().Name)))
            {
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
            }
            var missing = wanted.Except(openXR.GetFeatures().Where(f => f.enabled).Select(f => f.GetType().Name)).ToArray();
            if (missing.Length > 0) Debug.LogError($"OpenXR features missing for {group}: {string.Join(", ", missing)}");
            EditorUtility.SetDirty(openXR);
        }
    }
}
