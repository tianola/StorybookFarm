using System;
using System.Reflection;
using GLTFast;
using UnityEditor;
using UnityEngine;

namespace StorybookFarm.EditorBuild
{
    // The glTFast importer defaults every .glb to the Mecanim animation system, which has no
    // bearing CharacterRig can read: it plays clips by name off a legacy UnityEngine.Animation
    // component, the same way the Kenney FBX kit does. glTFast fully supports Legacy as an
    // AnimationMethod - the importer itself just does not default to it - so this flips the one
    // setting the two KayKit characters need to drop straight into the existing rig instead of
    // standing up a second, Mecanim-only animation pipeline next to it.
    //
    // GltfImporter's import-settings field is internal, so this reaches it by reflection rather
    // than by adding a compile-time reference to glTFast's editor assembly.
    public static class KayKitImportSettings
    {
        private const string Root = "Assets/Resources/KayKit/";

        public static void Apply()
        {
            foreach (var path in new[] { Root + "Knight.glb", Root + "Mage.glb" })
            {
                var importer = AssetImporter.GetAtPath(path);
                if (importer == null) { Debug.LogWarning("[KayKit] " + path + " not found"); continue; }
                var type = importer.GetType();
                if (type.FullName != "GLTFast.Editor.GltfImporter")
                {
                    Debug.LogWarning("[KayKit] " + path + " imported as " + type.FullName + ", not GltfImporter");
                    continue;
                }
                var field = type.GetField("importSettings", BindingFlags.NonPublic | BindingFlags.Instance);
                var settings = field?.GetValue(importer) as ImportSettings;
                if (settings == null)
                {
                    Debug.LogWarning("[KayKit] " + path + " has no ImportSettings yet; import it once first");
                    continue;
                }
                settings.AnimationMethod = AnimationMethod.Legacy;
                EditorUtility.SetDirty(importer);
                importer.SaveAndReimport();
                Debug.Log("[KayKit] " + path + " reimported with AnimationMethod.Legacy");
            }
        }
    }
}
