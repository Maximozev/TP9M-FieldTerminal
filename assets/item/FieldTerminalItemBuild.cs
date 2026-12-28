using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Makes the bundle with the PDA's inventory model. Copy this file to Assets/FieldTerminal/Editor of the WTT SDK (Unity 6000.5.7f1)
/// and SM_PDA.fbx, T_PDA_DiffuseSpec, T_PDA_Normal and T_PDA_Gloss to Assets/FieldTerminal, then run:
/// Unity.exe -batchmode -projectPath ... -executeMethod FieldTerminalItemBuild.Run -imposterOutput folder
/// </summary>
public static class FieldTerminalItemBuild
{
    private const string Dir = "Assets/FieldTerminal/", Name = "item_fieldterminal";
    private const string Bundle = "assets/content/items/fieldterminal/item_fieldterminal.bundle";

    public static void Run()
    {
        try { Setup(); }
        catch (Exception ex)
        {
            Debug.LogError("FieldTerminalItemBuild failed: " + ex);
            EditorApplication.Exit(2);
            return;
        }
        AssetBundleBrowser.Imposter.ImposterBatchBuild.Build();
    }

    private static Texture2D Tex(string name, int size, bool srgb, bool normal, bool alpha)
    {
        string path = Dir + name + ".png";
        AssetDatabase.ImportAsset(path);
        var im = (TextureImporter)AssetImporter.GetAtPath(path);
        im.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        im.sRGBTexture = srgb;
        im.alphaIsTransparency = false;
        im.mipmapEnabled = true;
        im.anisoLevel = 4;
        im.SetPlatformTextureSettings(new TextureImporterPlatformSettings
        {
            name = "Standalone", overridden = true, maxTextureSize = size,
            format = alpha || normal ? TextureImporterFormat.DXT5 : TextureImporterFormat.DXT1,
        });
        im.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static void Setup()
    {
        string fbx = Dir + "SM_PDA.fbx";
        AssetDatabase.ImportAsset(fbx);
        var mi = (ModelImporter)AssetImporter.GetAtPath(fbx);
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.importAnimation = false;
        mi.importNormals = ModelImporterNormals.Import;
        mi.importTangents = ModelImporterTangents.CalculateMikk;
        mi.SaveAndReimport();

        Shader shader = Shader.Find("p0/Reflective/Bumped Specular SMap") ?? throw new Exception("shader not found");
        string matPath = Dir + Name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null) AssetDatabase.CreateAsset(mat = new Material(shader), matPath);
        mat.shader = shader;
        mat.SetTexture("_MainTex", Tex("T_PDA_DiffuseSpec", 2048, true, false, true));
        mat.SetTexture("_BumpMap", Tex("T_PDA_Normal", 2048, false, true, false));
        mat.SetTexture("_SpecMap", Tex("T_PDA_Gloss", 1024, false, false, false));
        mat.SetColor("_Color", Color.white);
        mat.SetColor("_SpecColor", Color.white);
        mat.SetColor("_ReflectColor", new Color(0, 0, 0, .5f));
        mat.SetFloat("_Glossness", 1f);
        mat.SetFloat("_Specularness", 1f);
        mat.SetVector("_SpecVals", new Vector4(1, 1, 0, 0));
        mat.SetVector("_DefVals", new Vector4(1, 1, 0, 0));
        EditorUtility.SetDirty(mat);

        var filters = AssetDatabase.LoadAssetAtPath<GameObject>(fbx).GetComponentsInChildren<MeshFilter>();
        Debug.Log("FieldTerminalItemBuild parts: " + string.Join(", ", filters.Select(f => $"{f.name} rot {f.transform.eulerAngles} scale {f.transform.lossyScale} bounds {f.sharedMesh.bounds}")));
        MeshFilter src = filters.OrderByDescending(f => f.sharedMesh.vertexCount).First();
        var root = new GameObject(Name);
        var child = new GameObject("Tablet");
        child.transform.SetParent(root.transform, false);
        child.transform.localRotation = src.transform.rotation;
        child.transform.localScale = src.transform.lossyScale;
        // The model has one part for each of Blender's materials. All of them use the same baked textures, so they become one part.
        Mesh mesh = UnityEngine.Object.Instantiate(src.sharedMesh);
        mesh.name = Name;
        int[] triangles = mesh.triangles;
        Debug.Log($"FieldTerminalItemBuild parts of the model: {mesh.subMeshCount}, drawn before: {src.sharedMesh.GetIndexCount(0) / 3} of {triangles.Length / 3}");
        mesh.subMeshCount = 1;
        mesh.SetTriangles(triangles, 0);
        AssetDatabase.CreateAsset(mesh, Dir + Name + ".asset");
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = child.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        var box = child.AddComponent<BoxCollider>(); // so that it can lie on the ground
        box.center = src.sharedMesh.bounds.center;
        box.size = src.sharedMesh.bounds.size;

        Bounds b = r.bounds;
        Debug.Log($"FieldTerminalItemBuild bounds centre {b.center:F3} size {b.size:F3} tris {src.sharedMesh.triangles.Length / 3}");
        var pp = root.AddComponent<PreviewPivot>();
        pp.pivotPosition = b.center;
        pp.pivotRotation = Quaternion.Euler(0, 180, 0);
        // The front, turned a little to the side and seen from slightly above.
        pp.Icon = new PreviewPivot.IconSettings { hasOffset = true, rotation = Quaternion.Euler(-14, 0, 0) * Quaternion.Euler(0, 204, 0), boundsScale = .95f };
        string prefab = Dir + Name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefab);
        AssetImporter.GetAtPath(prefab).assetBundleName = Bundle;
        AssetDatabase.SaveAssets();

        // Check picture from the inventory's angle.
        root.transform.rotation = pp.Icon.rotation;
        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.transform.position = r.bounds.center - Vector3.forward * 5;
        cam.orthographic = true;
        cam.orthographicSize = .14f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.1f, .11f, .12f);
        foreach (var (e, i) in new[] { (new Vector3(45, 40, 0), 1.3f), (new Vector3(20, -60, 0), .7f) })
        {
            var l = new GameObject("l").AddComponent<Light>();
            l.type = LightType.Directional;
            l.transform.eulerAngles = e;
            l.intensity = i;
        }
        var rt = new RenderTexture(900, 900, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var t = new Texture2D(900, 900, TextureFormat.RGB24, false);
        t.ReadPixels(new Rect(0, 0, 900, 900), 0, 0);
        File.WriteAllBytes("FieldTerminal_check.png", t.EncodeToPNG());
    }
}
