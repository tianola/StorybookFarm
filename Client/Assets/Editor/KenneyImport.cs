using UnityEditor;
using UnityEngine;

namespace StorybookFarm.EditorBuild
{
    // Import settings for the CC0 Kenney models under Resources/Kenney. They are set here
    // instead of in .meta files so a fresh clone imports the art the same way without anyone
    // clicking through the inspector.
    //
    // Characters are imported as Legacy animation: the clips then play from a plain Animation
    // component, so the walk and idle need no Animator Controller asset and the whole rig stays
    // in code (see CharacterRig).
    public sealed class KenneyImport : AssetPostprocessor
    {
        private const string Root = "Assets/Resources/Kenney/";

        // Runs before our own pass so a kit model never picks up a stray default.
        public override int GetPostprocessOrder() => -100;

        // Unity caches an imported asset against this version, so editing the rules below does
        // nothing to the models already in the project until this number moves. Bump it whenever
        // a setting here changes, or half the kit keeps the settings it was first imported with.
        public override uint GetVersion() => 2;

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root)) return;
            var model = (ModelImporter)assetImporter;

            model.useFileScale = true;
            model.globalScale = 1f;
            model.importCameras = false;
            model.importLights = false;
            model.importVisibility = false;
            model.importBlendShapes = false;
            // Streamed chunks merge every prop into one mesh per material at runtime, and
            // Mesh.CombineMeshes can only read a mesh that kept its CPU copy.
            model.isReadable = !assetPath.StartsWith(Root + "Characters/");
            // The kits are faceted on purpose. Recalculating with a tight smoothing angle keeps
            // each plane its own value instead of blurring the facets into a soft blob.
            model.importNormals = ModelImporterNormals.Calculate;
            model.normalSmoothingAngle = 35f;
            model.importTangents = ModelImporterTangents.None;
            model.weldVertices = true;
            model.meshCompression = ModelImporterMeshCompression.Medium;
            model.optimizeMeshPolygons = true;
            model.optimizeMeshVertices = true;
            // Props are static scenery; a collider per leaf card would cost more than the mesh.
            model.addCollider = false;

            var character = assetPath.StartsWith(Root + "Characters/");
            if (character)
            {
                model.animationType = ModelImporterAnimationType.Legacy;
                model.importAnimation = true;
                model.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
                model.animationRotationError = .5f;
                model.animationPositionError = .5f;
                model.animationScaleError = .5f;
                // A skinned villager needs its bone hierarchy intact; the optimiser is for props.
                model.optimizeMeshPolygons = false;
                model.optimizeMeshVertices = false;
                model.meshCompression = ModelImporterMeshCompression.Off;
            }
            else
            {
                model.animationType = ModelImporterAnimationType.None;
                model.importAnimation = false;
            }
        }

        // One shared colormap per kit, point-filtered: the texture is an atlas of flat colour
        // patches, so bilinear sampling only bleeds neighbouring swatches into each other.
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root)) return;
            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.filterMode = FilterMode.Point;
            texture.mipmapEnabled = true;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.sRGBTexture = true;
            texture.alphaSource = TextureImporterAlphaSource.None;
        }
    }
}
