using System.IO;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Bu dosya Assets/Editor klasöründe olmalı. URP (Universal 3D) gerektirir.
/// Menü: SosyalVR > 4 - Sınıfı ve Avatarı Güzelleştir
///
/// SANAT YÖNÜ (3 satır)
/// Stil:  Sıcak, yumuşak low-poly sınıf; sade formlar, ahşap ve krem tonlar.
/// Palet: aşağıdaki P sınıfı (tüm renkler buradan gelir).
/// Atmosfer: pencerelerden giren gün ışığı, tavan lambalarından sıcak dolgu.
/// </summary>
public static class SocialVRBeautify
{
    const string PrefabFolder = "Assets/Prefabs";
    const string MaterialFolder = "Assets/Materials";
    const string SettingsFolder = "Assets/Settings";
    const string PlayerPrefabPath = PrefabFolder + "/Player.prefab";

    // ---------------- Palet (tek kaynak) ----------------
    static class P
    {
        public static readonly Color Floor = Hex("B58B5E");     // meşe parke
        public static readonly Color Rug = Hex("2F5D73");       // halı
        public static readonly Color Wall = Hex("EADFC8");      // krem duvar
        public static readonly Color Panel = Hex("6C8A7B");     // adaçayı yeşili lambri
        public static readonly Color Trim = Hex("F6F0E2");      // süpürgelik / çerçeve
        public static readonly Color Ceiling = Hex("F3EEE3");
        public static readonly Color DeskTop = Hex("D9B98A");   // açık ahşap
        public static readonly Color Metal = Hex("4A5A6A");     // arduvaz
        public static readonly Color Seat = Hex("3F7F93");      // sandalye
        public static readonly Color Leaf = Hex("5E8B58");
        public static readonly Color Pot = Hex("B5654A");
        public static readonly Color Glass = Hex("BFE3F2");
        public static readonly Color Lamp = Hex("FFF1D6");
        public static readonly Color Accent = Hex("F2B134");    // kehribar
        public static readonly Color Oat = Hex("F4E7CE");
        public static readonly Color Visor = Hex("2A2F3A");
        public static readonly Color Key = Hex("FFF2DC");       // güneş ışığı
        public static readonly Color Shelf = Hex("8A6A47");
        public static readonly Color AmbSky = Hex("C9D8E6");
        public static readonly Color AmbEquator = Hex("9A9488");
        public static readonly Color AmbGround = Hex("4A3F36");

        static Color Hex(string h)
        {
            ColorUtility.TryParseHtmlString("#" + h, out Color c);
            return c;
        }
    }

    [MenuItem("SosyalVR/4 - Sınıfı ve Avatarı Güzelleştir")]
    public static void BuildAll()
    {
        EnsureFolder(PrefabFolder);
        EnsureFolder(MaterialFolder);
        EnsureFolder(SettingsFolder);

        BuildRoom();
        ApplyLighting();
        ApplyVolume();
        GameObject prefab = BuildAvatar();
        AssignToNetworkManager(prefab);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        Debug.Log("[SosyalVR] Sınıf, ışık ve avatar güncellendi. Sahneyi kaydedin (Ctrl+S).");
    }

    // ======================================================
    //  SINIF
    // ======================================================

    static void BuildRoom()
    {
        var old = GameObject.Find("Room");
        if (old != null) Object.DestroyImmediate(old);
        var room = new GameObject("Room").transform;

        Material floor = Mat("Cls_Floor", P.Floor, 0.25f);
        Material rug = Mat("Cls_Rug", P.Rug, 0.05f);
        Material wall = Mat("Cls_Wall", P.Wall, 0.05f);
        Material panel = Mat("Cls_Panel", P.Panel, 0.1f);
        Material trim = Mat("Cls_Trim", P.Trim, 0.1f);
        Material ceil = Mat("Cls_Ceiling", P.Ceiling, 0.05f);
        Material wood = Mat("Cls_DeskTop", P.DeskTop, 0.2f);
        Material metal = Mat("Cls_Metal", P.Metal, 0.4f);
        Material seat = Mat("Cls_Seat", P.Seat, 0.2f);
        Material glass = Mat("Cls_Glass", P.Glass, 0.8f, 0.7f);
        Material lamp = Mat("Cls_Lamp", P.Lamp, 0.3f, 1.6f);
        Material shelf = Mat("Cls_Shelf", P.Shelf, 0.2f);
        Material leaf = Mat("Cls_Leaf", P.Leaf, 0.1f);
        Material pot = Mat("Cls_Pot", P.Pot, 0.2f);
        Material accent = Mat("Cls_Accent", P.Accent, 0.3f);

        // --- Zemin, halı ---
        Box(PrimitiveType.Cube, "Floor", room, new Vector3(0f, -0.05f, 0f), new Vector3(20f, 0.1f, 20f), floor, true);
        Box(PrimitiveType.Cube, "Rug", room, new Vector3(0f, 0.011f, 1f), new Vector3(4.2f, 0.02f, 3.2f), rug);

        // --- Duvarlar (iç yüzler x/z = ±9.9) ---
        Box(PrimitiveType.Cube, "Wall_North", room, new Vector3(0f, 2f, 10f), new Vector3(20f, 4f, 0.2f), wall, true);
        Box(PrimitiveType.Cube, "Wall_South", room, new Vector3(0f, 2f, -10f), new Vector3(20f, 4f, 0.2f), wall, true);
        Box(PrimitiveType.Cube, "Wall_East", room, new Vector3(10f, 2f, 0f), new Vector3(0.2f, 4f, 20f), wall, true);
        Box(PrimitiveType.Cube, "Wall_West", room, new Vector3(-10f, 2f, 0f), new Vector3(0.2f, 4f, 20f), wall, true);

        // Tavan: gölge düşürmez, böylece güneş ışığı içeri girer
        var ceiling = Box(PrimitiveType.Cube, "Ceiling", room, new Vector3(0f, 4.1f, 0f), new Vector3(20f, 0.2f, 20f), ceil, true);
        ceiling.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        // --- Lambri ve süpürgelik ---
        Box(PrimitiveType.Cube, "Panel_N", room, new Vector3(0f, 0.5f, 9.88f), new Vector3(19.8f, 1.0f, 0.04f), panel);
        Box(PrimitiveType.Cube, "Panel_S", room, new Vector3(0f, 0.5f, -9.88f), new Vector3(19.8f, 1.0f, 0.04f), panel);
        Box(PrimitiveType.Cube, "Panel_E", room, new Vector3(9.88f, 0.5f, 0f), new Vector3(0.04f, 1.0f, 19.8f), panel);
        Box(PrimitiveType.Cube, "Panel_W", room, new Vector3(-9.88f, 0.5f, 0f), new Vector3(0.04f, 1.0f, 19.8f), panel);

        Box(PrimitiveType.Cube, "Rail_N", room, new Vector3(0f, 1.03f, 9.86f), new Vector3(19.8f, 0.06f, 0.08f), trim);
        Box(PrimitiveType.Cube, "Rail_S", room, new Vector3(0f, 1.03f, -9.86f), new Vector3(19.8f, 0.06f, 0.08f), trim);
        Box(PrimitiveType.Cube, "Rail_E", room, new Vector3(9.86f, 1.03f, 0f), new Vector3(0.08f, 0.06f, 19.8f), trim);
        Box(PrimitiveType.Cube, "Rail_W", room, new Vector3(-9.86f, 1.03f, 0f), new Vector3(0.08f, 0.06f, 19.8f), trim);

        Box(PrimitiveType.Cube, "Base_N", room, new Vector3(0f, 0.06f, 9.85f), new Vector3(19.8f, 0.12f, 0.07f), trim);
        Box(PrimitiveType.Cube, "Base_S", room, new Vector3(0f, 0.06f, -9.85f), new Vector3(19.8f, 0.12f, 0.07f), trim);
        Box(PrimitiveType.Cube, "Base_E", room, new Vector3(9.85f, 0.06f, 0f), new Vector3(0.07f, 0.12f, 19.8f), trim);
        Box(PrimitiveType.Cube, "Base_W", room, new Vector3(-9.85f, 0.06f, 0f), new Vector3(0.07f, 0.12f, 19.8f), trim);

        // --- Pencereler (doğu ve batı duvar) ---
        float[] windowZ = { -6f, -1f, 4f };
        foreach (float side in new[] { -1f, 1f })
        {
            foreach (float wz in windowZ)
            {
                Box(PrimitiveType.Cube, "Window_Frame", room, new Vector3(side * 9.87f, 2.3f, wz), new Vector3(0.06f, 1.7f, 2.3f), trim);
                Box(PrimitiveType.Cube, "Window_Glass", room, new Vector3(side * 9.845f, 2.3f, wz), new Vector3(0.07f, 1.5f, 2.1f), glass);
                Box(PrimitiveType.Cube, "Window_BarV", room, new Vector3(side * 9.81f, 2.3f, wz), new Vector3(0.04f, 1.5f, 0.06f), trim);
                Box(PrimitiveType.Cube, "Window_BarH", room, new Vector3(side * 9.81f, 2.3f, wz), new Vector3(0.04f, 0.06f, 2.1f), trim);
                Box(PrimitiveType.Cube, "Window_Sill", room, new Vector3(side * 9.78f, 1.43f, wz), new Vector3(0.18f, 0.04f, 2.4f), trim);
            }
        }

        // --- Tavan lambaları + sıcak dolgu ışıkları ---
        float[] lampX = { -5f, 0f, 5f };
        float[] lampZ = { -4f, 4f };
        foreach (float lx in lampX)
        {
            foreach (float lz in lampZ)
            {
                Box(PrimitiveType.Cube, "Ceiling_Lamp", room, new Vector3(lx, 3.97f, lz), new Vector3(1.6f, 0.04f, 0.5f), lamp);

                var lg = new GameObject("Fill_Light");
                lg.transform.SetParent(room, false);
                lg.transform.localPosition = new Vector3(lx, 3.5f, lz);
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = P.Lamp;
                l.intensity = 6f;
                l.range = 9f;
                l.shadows = LightShadows.None;
            }
        }

        // --- Öğretmen masası (ortak nesneler bunun üstünde, yeri değişmedi) ---
        Box(PrimitiveType.Cube, "Table_Top", room, new Vector3(0f, 0.75f, 1f), new Vector3(2.4f, 0.08f, 1.0f), wood, true);
        float lx2 = 1.1f, lz2 = 0.4f;
        Box(PrimitiveType.Cube, "Table_Leg1", room, new Vector3(lx2, 0.37f, 1f + lz2), new Vector3(0.08f, 0.74f, 0.08f), metal);
        Box(PrimitiveType.Cube, "Table_Leg2", room, new Vector3(-lx2, 0.37f, 1f + lz2), new Vector3(0.08f, 0.74f, 0.08f), metal);
        Box(PrimitiveType.Cube, "Table_Leg3", room, new Vector3(lx2, 0.37f, 1f - lz2), new Vector3(0.08f, 0.74f, 0.08f), metal);
        Box(PrimitiveType.Cube, "Table_Leg4", room, new Vector3(-lx2, 0.37f, 1f - lz2), new Vector3(0.08f, 0.74f, 0.08f), metal);

        // --- Öğrenci sıraları (iki yan blok, ortası serbest) ---
        var desks = new GameObject("Desks").transform;
        desks.SetParent(room, false);
        float[] deskX = { -7.2f, -5.0f, 5.0f, 7.2f };
        float[] deskZ = { -4f, -1.5f, 1f, 3.5f, 6f };
        foreach (float dx in deskX)
            foreach (float dz in deskZ)
                DeskAndChair(desks, new Vector3(dx, 0f, dz), wood, metal, seat);

        // --- Kitaplık (batı duvarı, kuzey ucu) ---
        Random.InitState(11);
        var books = new[] { accent, seat, pot, leaf, rug };
        Bookshelf(room, shelf, books);

        // --- Bitkiler (köşeler) ---
        Plant(room, new Vector3(-9.2f, 0f, 9.2f), pot, leaf);
        Plant(room, new Vector3(9.2f, 0f, 9.2f), pot, leaf);
        Plant(room, new Vector3(-9.2f, 0f, -9.2f), pot, leaf);
        Plant(room, new Vector3(9.2f, 0f, -9.2f), pot, leaf);

        // --- Duvar saati (güney duvarı) ---
        Box(PrimitiveType.Cylinder, "Clock_Rim", room, new Vector3(0f, 3.0f, -9.87f), new Vector3(0.78f, 0.03f, 0.78f), metal, false, new Vector3(90f, 0f, 0f));
        Box(PrimitiveType.Cylinder, "Clock_Face", room, new Vector3(0f, 3.0f, -9.84f), new Vector3(0.68f, 0.03f, 0.68f), trim, false, new Vector3(90f, 0f, 0f));
        Box(PrimitiveType.Cube, "Clock_Minute", room, new Vector3(0f, 3.12f, -9.80f), new Vector3(0.025f, 0.26f, 0.01f), metal);
        Box(PrimitiveType.Cube, "Clock_Hour", room, new Vector3(0.08f, 3.0f, -9.80f), new Vector3(0.18f, 0.03f, 0.01f), accent);

        // --- Beyaz tahta çerçevesi ve kalem rafı (yüzey WhiteboardSystem'de) ---
        Box(PrimitiveType.Cube, "Board_Frame", room, new Vector3(0f, 2f, 9.86f), new Vector3(5.2f, 2.4f, 0.06f), metal);
        Box(PrimitiveType.Cube, "Board_Tray", room, new Vector3(0f, 0.87f, 9.76f), new Vector3(1.8f, 0.04f, 0.12f), metal);
        Box(PrimitiveType.Cube, "Board_Accent", room, new Vector3(0f, 3.28f, 9.84f), new Vector3(5.2f, 0.05f, 0.04f), accent);
    }

    static void DeskAndChair(Transform parent, Vector3 p, Material wood, Material metal, Material seat)
    {
        // Sıra
        Box(PrimitiveType.Cube, "Desk_Top", parent, p + new Vector3(0f, 0.74f, 0f), new Vector3(1.1f, 0.05f, 0.6f), wood, true);
        Box(PrimitiveType.Cube, "Desk_LegL", parent, p + new Vector3(-0.5f, 0.36f, 0f), new Vector3(0.04f, 0.72f, 0.5f), metal);
        Box(PrimitiveType.Cube, "Desk_LegR", parent, p + new Vector3(0.5f, 0.36f, 0f), new Vector3(0.04f, 0.72f, 0.5f), metal);

        // Sandalye (sıranın arkasında, tahtaya bakar)
        Vector3 c = p + new Vector3(0f, 0f, -0.7f);
        Box(PrimitiveType.Cube, "Chair_Seat", parent, c + new Vector3(0f, 0.45f, 0f), new Vector3(0.42f, 0.05f, 0.42f), seat, true);
        Box(PrimitiveType.Cube, "Chair_Back", parent, c + new Vector3(0f, 0.7f, -0.19f), new Vector3(0.42f, 0.42f, 0.04f), seat);
        float o = 0.17f;
        Box(PrimitiveType.Cube, "Chair_Leg", parent, c + new Vector3(o, 0.215f, o), new Vector3(0.04f, 0.43f, 0.04f), metal);
        Box(PrimitiveType.Cube, "Chair_Leg", parent, c + new Vector3(-o, 0.215f, o), new Vector3(0.04f, 0.43f, 0.04f), metal);
        Box(PrimitiveType.Cube, "Chair_Leg", parent, c + new Vector3(o, 0.215f, -o), new Vector3(0.04f, 0.43f, 0.04f), metal);
        Box(PrimitiveType.Cube, "Chair_Leg", parent, c + new Vector3(-o, 0.215f, -o), new Vector3(0.04f, 0.43f, 0.04f), metal);
    }

    static void Bookshelf(Transform parent, Material wood, Material[] bookMats)
    {
        float x = -9.68f;
        float z0 = 6.5f;
        Box(PrimitiveType.Cube, "Shelf_Back", parent, new Vector3(-9.865f, 1.0f, z0), new Vector3(0.03f, 2.0f, 2.4f), wood, true);
        Box(PrimitiveType.Cube, "Shelf_SideA", parent, new Vector3(x, 1.0f, z0 - 1.2f), new Vector3(0.4f, 2.0f, 0.04f), wood);
        Box(PrimitiveType.Cube, "Shelf_SideB", parent, new Vector3(x, 1.0f, z0 + 1.2f), new Vector3(0.4f, 2.0f, 0.04f), wood);

        float[] ys = { 0.03f, 0.6f, 1.15f, 1.7f, 1.99f };
        foreach (float y in ys)
            Box(PrimitiveType.Cube, "Shelf_Board", parent, new Vector3(x, y, z0), new Vector3(0.4f, 0.04f, 2.4f), wood, true);

        for (int row = 0; row < 3; row++)
        {
            float baseY = ys[row] + 0.02f;
            float zz = z0 - 1.1f;
            while (zz < z0 + 1.05f)
            {
                float w = Random.Range(0.04f, 0.08f);
                float h = Random.Range(0.2f, 0.3f);
                Material m = bookMats[Random.Range(0, bookMats.Length)];
                Box(PrimitiveType.Cube, "Book", parent, new Vector3(x, baseY + h * 0.5f, zz + w * 0.5f), new Vector3(0.22f, h, w), m);
                zz += w + 0.005f;
            }
        }
    }

    static void Plant(Transform parent, Vector3 p, Material pot, Material leaf)
    {
        Box(PrimitiveType.Cylinder, "Plant_Pot", parent, p + new Vector3(0f, 0.22f, 0f), new Vector3(0.4f, 0.22f, 0.4f), pot, true);
        Box(PrimitiveType.Sphere, "Plant_Leaves", parent, p + new Vector3(0f, 0.75f, 0f), Vector3.one * 0.6f, leaf);
        Box(PrimitiveType.Sphere, "Plant_Leaves", parent, p + new Vector3(0.15f, 1.0f, 0.05f), Vector3.one * 0.4f, leaf);
        Box(PrimitiveType.Sphere, "Plant_Leaves", parent, p + new Vector3(-0.14f, 0.95f, -0.06f), Vector3.one * 0.38f, leaf);
    }

    // ======================================================
    //  IŞIK VE POST-PROCESSING
    // ======================================================

    static void ApplyLighting()
    {
        Light sun = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l.type == LightType.Directional) { sun = l; break; }
        }
        if (sun == null)
        {
            var go = new GameObject("Directional Light");
            sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
        }

        sun.color = P.Key;
        sun.intensity = 1.15f;
        sun.transform.rotation = Quaternion.Euler(42f, 20f, 0f);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;

        // Gölge tarafları ölü gri kalmasın: gradyan ortam ışığı
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = P.AmbSky;
        RenderSettings.ambientEquatorColor = P.AmbEquator;
        RenderSettings.ambientGroundColor = P.AmbGround;
    }

    static void ApplyVolume()
    {
        string path = SettingsFolder + "/ClassroomVolume.asset";
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(path) != null)
            AssetDatabase.DeleteAsset(path);

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);

        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.3f);
        bloom.threshold.Override(1.1f);

        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.22f);

        var col = profile.Add<ColorAdjustments>(true);
        col.saturation.Override(8f);
        col.contrast.Override(5f);

        AssetDatabase.CreateAsset(profile, path);
        foreach (var c in profile.components)
            AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var vol = Object.FindFirstObjectByType<Volume>();
        if (vol == null)
        {
            var go = new GameObject("Global Volume");
            vol = go.AddComponent<Volume>();
        }
        vol.isGlobal = true;
        vol.sharedProfile = profile;
    }

    // ======================================================
    //  AVATAR
    // ======================================================

    static GameObject BuildAvatar()
    {
        // primary: oyuncu rengi çalışma anında verilir (beyaz başlıyor)
        Material primary = Mat("Av_Primary", Color.white, 0.25f);
        Material oat = Mat("Av_Secondary", P.Oat, 0.2f);
        Material visor = Mat("Av_Visor", P.Visor, 0.8f);
        Material accent = Mat("Av_Accent", P.Accent, 0.3f);

        var root = new GameObject("Player");
        root.AddComponent<NetworkObject>();
        var np = root.AddComponent<NetworkPlayer>();
        Transform rt = root.transform;

        // Gövde (hafif öne eğik) + göğüs paneli
        var body = Box(PrimitiveType.Capsule, "Body", rt, new Vector3(0f, 1.08f, 0f), new Vector3(0.34f, 0.30f, 0.20f), primary, false, new Vector3(4f, 0f, 0f));
        Box(PrimitiveType.Sphere, "Chest", body.transform, new Vector3(0f, 0.15f, 0.42f), new Vector3(0.70f, 0.55f, 0.35f), oat);

        // Kafa
        var head = new GameObject("Head").transform;
        head.SetParent(rt, false);
        head.localPosition = new Vector3(0f, 1.6f, 0f);

        var headMesh = Box(PrimitiveType.Sphere, "HeadMesh", head, Vector3.zero, new Vector3(0.26f, 0.28f, 0.27f), primary);
        var visorGo = Box(PrimitiveType.Cube, "Visor", head, new Vector3(0f, 0.02f, 0.115f), new Vector3(0.25f, 0.08f, 0.06f), visor);
        var earL = Box(PrimitiveType.Cylinder, "EarCupL", head, new Vector3(-0.14f, 0f, 0f), new Vector3(0.10f, 0.015f, 0.10f), accent, false, new Vector3(0f, 0f, 90f));
        var earR = Box(PrimitiveType.Cylinder, "EarCupR", head, new Vector3(0.14f, 0f, 0f), new Vector3(0.10f, 0.015f, 0.10f), accent, false, new Vector3(0f, 0f, 90f));

        // Kamera (yerel oyuncu için çalışma anında açılır)
        var camGo = new GameObject("PlayerCamera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(head, false);
        var cam = camGo.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.enabled = false;
        cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        var listener = camGo.AddComponent<AudioListener>();
        listener.enabled = false;

        // Eller: avuç + başparmak
        Transform left = Hand(rt, "LeftHand", new Vector3(-0.25f, 1.3f, 0.35f), primary);
        Transform right = Hand(rt, "RightHand", new Vector3(0.25f, 1.3f, 0.35f), primary);

        // Bilek göstergesi: VR'da sol elin üstünde can yazar (varsayılan kapalı, sadece VR sahibi görür)
        var wristGo = new GameObject("WristHUD");
        wristGo.transform.SetParent(left, false);
        wristGo.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        wristGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        var wrist = wristGo.AddComponent<TextMesh>();
        wrist.text = "Can";
        wrist.characterSize = 0.02f;
        wrist.fontSize = 64;
        wrist.anchor = TextAnchor.MiddleCenter;
        wrist.alignment = TextAlignment.Center;
        Font wristFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (wristFont == null) wristFont = Font.CreateDynamicFontFromOSFont("Arial", 64);
        wrist.font = wristFont;
        wristGo.GetComponent<MeshRenderer>().sharedMaterial = wristFont.material;
        wristGo.SetActive(false);

        // İsim etiketi
        var tagGo = new GameObject("NameTag");
        tagGo.transform.SetParent(rt, false);
        tagGo.transform.localPosition = new Vector3(0f, 2.0f, 0f);
        var tm = tagGo.AddComponent<TextMesh>();
        tm.text = "Oyuncu";
        tm.characterSize = 0.08f;
        tm.fontSize = 64;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = Color.white;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 64);
        tm.font = font;
        var tagRenderer = tagGo.GetComponent<MeshRenderer>();
        tagRenderer.sharedMaterial = font.material;

        // Can barı: isim etiketinin altında, etiketle birlikte kameraya döner
        Material barBg = MatUnlit("Av_BarBG", P.Visor);
        Material barFill = MatUnlit("Av_BarFill", new Color(0.3f, 0.85f, 0.4f));
        var barBgGo = Box(PrimitiveType.Cube, "HealthBarBG", tagGo.transform, new Vector3(0f, -0.14f, 0.004f), new Vector3(0.52f, 0.07f, 0.01f), barBg);
        var pivot = new GameObject("HealthPivot").transform;
        pivot.SetParent(tagGo.transform, false);
        pivot.localPosition = new Vector3(-0.25f, -0.14f, -0.004f);   // sol kenar
        var fillGo = Box(PrimitiveType.Cube, "HealthBarFill", pivot, new Vector3(0.25f, 0f, 0f), new Vector3(0.5f, 0.05f, 0.01f), barFill);

        // Referansları bağla
        np.head = head;
        np.leftHand = left;
        np.rightHand = right;
        np.playerCamera = cam;
        np.audioListener = listener;
        np.body = body.transform;
        np.nameTag = tagGo.transform;
        np.nameText = tm;
        np.wristText = wrist;
        np.healthPivot = pivot;
        np.healthFill = fillGo.GetComponent<Renderer>();
        np.hiddenForOwner = new Renderer[]
        {
            headMesh.GetComponent<Renderer>(),
            visorGo.GetComponent<Renderer>(),
            earL.GetComponent<Renderer>(),
            earR.GetComponent<Renderer>(),
            tagRenderer,
            barBgGo.GetComponent<Renderer>(),
            fillGo.GetComponent<Renderer>()
        };
        np.tintRenderers = new Renderer[]
        {
            body.GetComponent<Renderer>(),
            headMesh.GetComponent<Renderer>(),
            left.GetChild(0).GetComponent<Renderer>(),
            left.GetChild(1).GetComponent<Renderer>(),
            right.GetChild(0).GetComponent<Renderer>(),
            right.GetChild(1).GetComponent<Renderer>()
        };

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    static Transform Hand(Transform parent, string name, Vector3 pos, Material mat)
    {
        var h = new GameObject(name).transform;
        h.SetParent(parent, false);
        h.localPosition = pos;
        Box(PrimitiveType.Sphere, "Palm", h, Vector3.zero, new Vector3(0.12f, 0.07f, 0.13f), mat);
        Box(PrimitiveType.Sphere, "Thumb", h, new Vector3(0f, 0.05f, 0.03f), Vector3.one * 0.05f, mat);
        return h;
    }

    static void AssignToNetworkManager(GameObject prefab)
    {
        var nm = Object.FindFirstObjectByType<NetworkManager>();
        if (nm == null)
        {
            Debug.LogError("[SosyalVR] Sahnede NetworkManager bulunamadı.");
            return;
        }
        nm.NetworkConfig.PlayerPrefab = prefab;
        EditorUtility.SetDirty(nm);
    }

    // ======================================================
    //  YARDIMCILAR
    // ======================================================

    static GameObject Box(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale,
                          Material mat, bool collider = false, Vector3? euler = null)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);

        if (!collider)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
        }

        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static Material Mat(string name, Color color, float smoothness = 0.15f, float emission = 0f)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.color = color;
        mat.SetFloat("_Smoothness", smoothness);
        if (emission > 0f)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // Işıktan etkilenmeyen materyal (can barı gibi arayüz parçaları için)
    static Material MatUnlit(string name, Color color)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace("\\", "/");
        string leaf = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}