using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RocketboxUrp.Editor
{
    /// <summary>
    /// Import settings for Rocketbox people and animations under <see cref="RocketboxPaths.Root"/>. Everything is set here, nothing by hand.
    /// - Avatar and animation FBX: Humanoid (auto bone mapping; the skeleton is a 3ds Max Biped). Materials are not
    ///   imported as-is; RocketboxSetup creates URP Lit ones.
    /// - Animations: walk / idle / talk / listen loop. Rotation and height are baked into the pose (movement is driven by
    ///   your own code, root motion is not used). Turns keep their rotation unbaked (the body steps in place, the caller rotates).
    /// - Textures: up to 1024. *_normal -> normal map, *_mask -> single channel (alpha from gray), *_opacity_* -> alpha.
    /// Source textures are shrunk beforehand by tools/prepare_rocketbox.py.
    /// </summary>
    public sealed class RocketboxImport : AssetPostprocessor
    {
        static bool Ours(string path) => RocketboxPaths.Contains(path);

        static bool IsAnimation(string path) => path.Contains("/Animations/");

        static bool Loops(string name) => !name.Contains("_turn_") && !name.Contains("_wave_") && !name.Contains("listen_accept");

        void OnPreprocessModel()
        {
            if (!Ours(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.useFileScale = true;
            mi.globalScale = 1f;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = false;
            mi.importBlendShapes = false;
            mi.isReadable = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.materialImportMode = IsAnimation(assetPath) ? ModelImporterMaterialImportMode.None : ModelImporterMaterialImportMode.ImportStandard;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.optimizeGameObjects = false;
            mi.importAnimation = IsAnimation(assetPath);
            mi.resampleCurves = true;
            mi.animationCompression = ModelImporterAnimationCompression.Optimal;
        }

        // Clip settings need the clip names from the file, so they are set in OnPreprocessAnimation.
        void OnPreprocessAnimation()
        {
            if (!Ours(assetPath) || !IsAnimation(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            var src = mi.defaultClipAnimations;
            if (src == null || src.Length == 0) return;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool loop = Loops(name);
            bool turn = name.Contains("_turn_");
            var clips = src.Take(1).Select(c =>
            {
                c.name = name;
                c.loopTime = loop;
                c.loopPose = loop && !name.Contains("_walk_");
                c.lockRootRotation = !turn;          // rotation: bake into pose (except turns)
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = true;            // height: bake into pose, based on feet (soles at the origin)
                c.keepOriginalPositionY = false;
                c.heightFromFeet = true;
                c.lockRootPositionXZ = false;        // forward motion goes to the root (and is discarded = walk in place)
                c.keepOriginalPositionXZ = false;
                c.mirror = false;
                return c;
            }).ToArray();
            mi.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            if (!Ours(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            string n = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            ti.maxTextureSize = 1024;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.anisoLevel = 2;
            ti.textureCompression = TextureImporterCompression.Compressed;
            if (n.EndsWith("_normal"))
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.convertToNormalmap = false;
            }
            else if (n.EndsWith("_mask"))
            {
                ti.textureType = TextureImporterType.SingleChannel;
                var s = new TextureImporterSettings();
                ti.ReadTextureSettings(s);
                s.singleChannelComponent = TextureImporterSingleChannelComponent.Alpha;
                s.alphaSource = TextureImporterAlphaSource.FromGrayScale;
                ti.SetTextureSettings(s);
                ti.sRGBTexture = false;
                ti.maxTextureSize = 512;
            }
            else if (n == "TintPalette")
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false; // URP Lit detail multiplies by 2; 0.5 = unchanged
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Point;
                ti.npotScale = TextureImporterNPOTScale.None;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
            }
            else
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                bool alpha = n.Contains("_opacity_");
                ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
                ti.alphaIsTransparency = alpha;
                ti.mipMapsPreserveCoverage = alpha;
                ti.alphaTestReferenceValue = 0.4f;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
            }
        }
    }
}
