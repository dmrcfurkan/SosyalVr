using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Bu dosya Assets/Editor klasöründe olmalı.
/// Menü: SosyalVR > 1 - Oda ve Oyuncu Prefab'ını Oluştur
/// </summary>
public static class SocialVRSetup
{
    const string PrefabFolder = "Assets/Prefabs";
    const string MaterialFolder = "Assets/Materials";
    const string PlayerPrefabPath = PrefabFolder + "/Player.prefab";

    [MenuItem("SosyalVR/1 - Oda ve Oyuncu Prefab'ını Oluştur")]
    public static void BuildAll()
    {
        EnsureFolder(PrefabFolder);
        EnsureFolder(MaterialFolder);

        BuildRoom();
        GameObject prefab = BuildPlayerPrefab();
        AssignToNetworkManager(prefab);

        AssetDatabase.SaveAssets();
        Debug.Log("[SosyalVR] Oda ve Player prefab hazır. Sahneyi kaydetmeyi unutmayın (Ctrl+S).");
    }

    // ---------------- Oda ----------------

    static void BuildRoom()
    {
        var old = GameObject.Find("Room");
        if (old != null) Object.DestroyImmediate(old);

        var room = new GameObject("Room").transform;

        Material floorMat = GetMaterial("Floor", new Color(0.55f, 0.55f, 0.58f));
        Material wallMat = GetMaterial("Wall", new Color(0.85f, 0.85f, 0.8f));
        Material woodMat = GetMaterial("Wood", new Color(0.55f, 0.35f, 0.2f));
        Material boardMat = GetMaterial("Whiteboard", Color.white);

        // Zemin (üst yüzey y = 0)
        Prim(PrimitiveType.Cube, "Floor", room, new Vector3(0f, -0.05f, 0f), new Vector3(20f, 0.1f, 20f), floorMat);

        // Duvarlar
        Prim(PrimitiveType.Cube, "Wall_North", room, new Vector3(0f, 2f, 10f), new Vector3(20f, 4f, 0.2f), wallMat);
        Prim(PrimitiveType.Cube, "Wall_South", room, new Vector3(0f, 2f, -10f), new Vector3(20f, 4f, 0.2f), wallMat);
        Prim(PrimitiveType.Cube, "Wall_East", room, new Vector3(10f, 2f, 0f), new Vector3(0.2f, 4f, 20f), wallMat);
        Prim(PrimitiveType.Cube, "Wall_West", room, new Vector3(-10f, 2f, 0f), new Vector3(0.2f, 4f, 20f), wallMat);

        // Masa
        Prim(PrimitiveType.Cube, "Table_Top", room, new Vector3(0f, 0.75f, 1f), new Vector3(2.4f, 0.08f, 1.0f), woodMat);
        float lx = 1.1f, lz = 0.4f;
        Prim(PrimitiveType.Cube, "Table_Leg1", room, new Vector3(lx, 0.37f, 1f + lz), new Vector3(0.08f, 0.74f, 0.08f), woodMat);
        Prim(PrimitiveType.Cube, "Table_Leg2", room, new Vector3(-lx, 0.37f, 1f + lz), new Vector3(0.08f, 0.74f, 0.08f), woodMat);
        Prim(PrimitiveType.Cube, "Table_Leg3", room, new Vector3(lx, 0.37f, 1f - lz), new Vector3(0.08f, 0.74f, 0.08f), woodMat);
        Prim(PrimitiveType.Cube, "Table_Leg4", room, new Vector3(-lx, 0.37f, 1f - lz), new Vector3(0.08f, 0.74f, 0.08f), woodMat);

        // Beyaz tahta (kuzey duvarında) - ileride ortak çizim için kullanılacak
        Prim(PrimitiveType.Cube, "Whiteboard", room, new Vector3(0f, 2f, 9.85f), new Vector3(5f, 2.2f, 0.05f), boardMat);
    }

    // ---------------- Oyuncu prefab ----------------

    static GameObject BuildPlayerPrefab()
    {
        var root = new GameObject("Player");
        root.AddComponent<NetworkObject>();
        var np = root.AddComponent<NetworkPlayer>();

        // Gövde
        var body = Prim(PrimitiveType.Capsule, "Body", root.transform, new Vector3(0f, 1.0f, 0f), new Vector3(0.35f, 0.45f, 0.2f), null);

        // Kafa (boş nesne) + görsel parçalar + kamera
        var head = new GameObject("Head").transform;
        head.SetParent(root.transform, false);
        head.localPosition = new Vector3(0f, 1.6f, 0f);

        var headMesh = Prim(PrimitiveType.Sphere, "HeadMesh", head, Vector3.zero, Vector3.one * 0.28f, null);
        var nose = Prim(PrimitiveType.Cube, "Nose", head, new Vector3(0f, 0f, 0.16f), Vector3.one * 0.08f, null);

        var camGo = new GameObject("PlayerCamera");
        camGo.transform.SetParent(head, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.enabled = false;
        var listener = camGo.AddComponent<AudioListener>();
        listener.enabled = false;

        // Eller
        var left = Prim(PrimitiveType.Sphere, "LeftHand", root.transform, new Vector3(-0.25f, 1.3f, 0.35f), Vector3.one * 0.12f, null);
        var right = Prim(PrimitiveType.Sphere, "RightHand", root.transform, new Vector3(0.25f, 1.3f, 0.35f), Vector3.one * 0.12f, null);

        // Referansları bağla
        np.head = head;
        np.leftHand = left.transform;
        np.rightHand = right.transform;
        np.playerCamera = cam;
        np.audioListener = listener;
        np.hiddenForOwner = new Renderer[] { headMesh.GetComponent<Renderer>(), nose.GetComponent<Renderer>() };
        np.tintRenderers = new Renderer[]
        {
            body.GetComponent<Renderer>(),
            headMesh.GetComponent<Renderer>(),
            left.GetComponent<Renderer>(),
            right.GetComponent<Renderer>()
        };

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    static void AssignToNetworkManager(GameObject prefab)
    {
        var nm = Object.FindFirstObjectByType<NetworkManager>();
        if (nm == null)
        {
            Debug.LogError("[SosyalVR] Sahnede NetworkManager bulunamadı. Önce NetworkManager nesnesini ekleyin, sonra menüyü tekrar çalıştırın.");
            return;
        }

        nm.NetworkConfig.PlayerPrefab = prefab;
        EditorUtility.SetDirty(nm);
        EditorSceneManager.MarkSceneDirty(nm.gameObject.scene);
    }

    // ---------------- Ortak nesneler ----------------

    [MenuItem("SosyalVR/2 - Ortak Nesneleri Ekle")]
    public static void AddSharedObjects()
    {
        EnsureFolder(MaterialFolder);

        var old = GameObject.Find("SharedObjects");
        if (old != null) Object.DestroyImmediate(old);

        var parent = new GameObject("SharedObjects").transform;

        Color[] colors =
        {
            new Color(0.9f, 0.2f, 0.2f), new Color(0.2f, 0.6f, 0.95f),
            new Color(0.95f, 0.8f, 0.2f), new Color(0.3f, 0.8f, 0.4f),
            new Color(0.7f, 0.3f, 0.9f), new Color(1.0f, 0.55f, 0.1f)
        };

        for (int i = 0; i < 6; i++)
        {
            bool cube = i % 2 == 0;
            var go = GameObject.CreatePrimitive(cube ? PrimitiveType.Cube : PrimitiveType.Sphere);
            go.name = (cube ? "Cube_" : "Ball_") + i;
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(-1.0f + i * 0.4f, 0.95f, 1f);
            go.transform.localScale = Vector3.one * 0.2f;
            go.GetComponent<Renderer>().sharedMaterial = GetMaterial("Obj" + i, colors[i]);

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.5f;
            go.AddComponent<NetworkObject>();
            go.AddComponent<NetworkTransform>();
            go.AddComponent<NetworkRigidbody>();
            go.AddComponent<Grabbable>();
        }

        // Tavan: fırlatılan nesneler odadan çıkmasın
        var room = GameObject.Find("Room");
        if (room != null && room.transform.Find("Ceiling") == null)
        {
            var wallMat = GetMaterial("Wall", new Color(0.85f, 0.85f, 0.8f));
            Prim(PrimitiveType.Cube, "Ceiling", room.transform, new Vector3(0f, 4.1f, 0f), new Vector3(20f, 0.2f, 20f), wallMat);
        }

        EditorSceneManager.MarkSceneDirty(parent.gameObject.scene);
        Debug.Log("[SosyalVR] Ortak nesneler eklendi. Sahneyi kaydetmeyi unutmayın (Ctrl+S).");
    }

    // ---------------- Beyaz tahta ----------------

    [MenuItem("SosyalVR/3 - Beyaz Tahtayı Hazırla")]
    public static void BuildWhiteboard()
    {
        EnsureFolder(MaterialFolder);

        var old = GameObject.Find("WhiteboardSystem");
        if (old != null) Object.DestroyImmediate(old);

        // Tahtanın yüzeyi, kuzey duvarındaki beyaz panonun hemen önünde
        var root = new GameObject("WhiteboardSystem");
        root.transform.position = new Vector3(0f, 2f, 9.82f);
        root.AddComponent<NetworkObject>();
        var wb = root.AddComponent<Whiteboard>();

        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Surface";
        quad.transform.SetParent(root.transform, false);
        quad.transform.localPosition = Vector3.zero;
        quad.transform.localScale = new Vector3(wb.boardSize.x, wb.boardSize.y, 1f);
        Object.DestroyImmediate(quad.GetComponent<Collider>());

        var r = quad.GetComponent<Renderer>();
        r.sharedMaterial = GetUnlitMaterial("WhiteboardSurface", Color.white);
        wb.surface = r;

        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("[SosyalVR] Beyaz tahta hazır. Sahneyi kaydetmeyi unutmayın (Ctrl+S).");
    }

    static Material GetUnlitMaterial(string name, Color color)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        // Materyal bir asset olarak kaydedildiği için shader build'e dahil olur
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Texture");

        var mat = new Material(shader);
        mat.color = color;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // ---------------- Yardımcılar ----------------

    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;

        // Oyuncu parçalarında collider olmasın (oda parçalarında kalsın)
        if (parent != null && parent.GetComponentInParent<NetworkObject>() != null || name == "HeadMesh" || name == "Nose")
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
        }

        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material GetMaterial(string name, Color color)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        var mat = new Material(shader);
        mat.color = color;
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static void EnsureFolder(string path)
    {
        if (!AssetDatabase.IsValidFolder(path))
        {
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string leaf = Path.GetFileName(path);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}