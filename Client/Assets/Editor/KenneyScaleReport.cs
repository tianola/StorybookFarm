using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace StorybookFarm.EditorBuild
{
    // Prints the real size of every kit model: the box ModelLibrary measures when it scales one
    // into the valley. It is how a prop that turns up in a capture three times the size it should
    // be gets named in seconds instead of being hunted through screenshots — a flat stone that
    // measured 0.2 m tall and 1.1 m wide was spreading to eight metres across the village square
    // before this report made the cause obvious.
    //
    // Run it after adding models to a kit, and size them with ModelLibrary.Fit rather than by
    // height whenever the numbers here show a model is wider than it is tall:
    //
    //   Unity.exe -batchmode -quit -projectPath Client \
    //     -executeMethod StorybookFarm.EditorBuild.KenneyScaleReport.Report
    public static class KenneyScaleReport
    {
        public static void Report()
        {
            var rows = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/Resources/Kenney" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var template = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (template == null) continue;
                var bounds = Measure(template, out var meshes);
                rows.Add(string.Format(
                    "[KitScale] {0} height={1:0.###} width={2:0.###} depth={3:0.###} low={4:0.###} meshes={5}",
                    path.Substring("Assets/Resources/Kenney/".Length).Replace(".fbx", string.Empty),
                    bounds.size.y, bounds.size.x, bounds.size.z, bounds.min.y, meshes));
            }
            rows.Sort();
            var text = new StringBuilder("[KitScale] " + rows.Count + " models\n");
            foreach (var row in rows) text.Append(row).Append('\n');
            Debug.Log(text.ToString());
        }

        private static Bounds Measure(GameObject template, out int meshes)
        {
            var any = false;
            var bounds = new Bounds();
            meshes = 0;
            Walk(template.transform, Matrix4x4.identity, ref bounds, ref any, ref meshes);
            return bounds;
        }

        private static void Walk(Transform at, Matrix4x4 parentToRoot, ref Bounds bounds, ref bool any, ref int meshes)
        {
            var local = parentToRoot * Matrix4x4.TRS(at.localPosition, at.localRotation, at.localScale);
            var filter = at.GetComponent<MeshFilter>();
            var mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null)
            {
                var skinned = at.GetComponent<SkinnedMeshRenderer>();
                mesh = skinned != null ? skinned.sharedMesh : null;
            }
            if (mesh != null)
            {
                meshes++;
                var box = mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = box.center + Vector3.Scale(box.extents, new Vector3(
                        (corner & 1) == 0 ? -1f : 1f,
                        (corner & 2) == 0 ? -1f : 1f,
                        (corner & 4) == 0 ? -1f : 1f));
                    var world = local.MultiplyPoint3x4(point);
                    if (!any) { bounds = new Bounds(world, Vector3.zero); any = true; }
                    else bounds.Encapsulate(world);
                }
            }
            for (int child = 0; child < at.childCount; child++)
                Walk(at.GetChild(child), local, ref bounds, ref any, ref meshes);
        }
    }
}
