using System;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

public class ConnectionMenu : MonoBehaviour
{
    const int MaxPlayers = 4;

    ISession session;
    VoiceChat voice;
    string joinCode = "";
    string status = "Servislere bağlanılıyor...";
    bool ready;
    bool busy;

    // UI durumu: odadan ayrılınca menü doğru sıfırlansın
    enum MenuState { Connecting, MainMenu, InRoom, Left }
    MenuState menuState = MenuState.Connecting;
    float leftTimer; // ayrıldıktan sonra kısa mesaj gösterme süresi

    // Stil nesneleri (bir kez oluşturulur)
    GUIStyle boxStyle;
    GUIStyle titleStyle;
    GUIStyle labelStyle;
    GUIStyle buttonStyle;
    GUIStyle textFieldStyle;
    bool stylesInit;

    void Awake()
    {
        voice = GetComponent<VoiceChat>();
        if (voice == null) voice = gameObject.AddComponent<VoiceChat>();
    }

    async void Start()
    {
        try
        {
            await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();

            ready = true;
            status = "Hazır";
            menuState = MenuState.MainMenu;
        }
        catch (Exception e)
        {
            status = "Bağlantı hatası: " + e.Message;
            Debug.LogException(e);
        }
    }

    async Task CreateRoom()
    {
        var options = new SessionOptions { MaxPlayers = MaxPlayers }
            .WithRelayNetwork();
        session = await MultiplayerService.Instance.CreateSessionAsync(options);
        status = "Oda oluşturuldu. Oda kodu: " + session.Code;
        menuState = MenuState.InRoom;
        voice.JoinRoomVoice(session.Code);
    }

    async Task JoinRoom()
    {
        session = await MultiplayerService.Instance
            .JoinSessionByCodeAsync(joinCode.Trim().ToUpper());
        status = "Odaya katıldın. Kod: " + session.Code;
        menuState = MenuState.InRoom;
        voice.JoinRoomVoice(session.Code);
    }

    async Task LeaveRoom()
    {
        voice.LeaveVoice();
        await session.LeaveAsync();
        session = null;
        status = "Ayrıldın";
        menuState = MenuState.Left;
        leftTimer = 1.5f;
        joinCode = "";
    }

    async void Run(Func<Task> action)
    {
        if (busy) return;
        busy = true;
        try { await action(); }
        catch (Exception e)
        {
            status = "Hata: " + e.Message;
            Debug.LogException(e);
        }
        busy = false;
    }

    void Update()
    {
        // "Ayrıldın" mesajından sonra ana menüye dön
        if (menuState == MenuState.Left)
        {
            leftTimer -= Time.deltaTime;
            if (leftTimer <= 0f)
            {
                menuState = MenuState.MainMenu;
                status = "Hazır";
            }
        }
    }

    void InitStyles()
    {
        if (stylesInit) return;
        stylesInit = true;

        boxStyle = new GUIStyle(GUI.skin.box);
        boxStyle.normal.background = MakeTex(2, 2, new Color(0.08f, 0.08f, 0.12f, 0.92f));
        boxStyle.padding = new RectOffset(16, 16, 12, 12);

        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.fontSize = 18;
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = new Color(0.9f, 0.95f, 1f);
        titleStyle.alignment = TextAnchor.MiddleCenter;

        labelStyle = new GUIStyle(GUI.skin.label);
        labelStyle.fontSize = 14;
        labelStyle.normal.textColor = new Color(0.8f, 0.85f, 0.9f);

        buttonStyle = new GUIStyle(GUI.skin.button);
        buttonStyle.fontSize = 15;
        buttonStyle.fontStyle = FontStyle.Bold;
        buttonStyle.normal.textColor = Color.white;
        buttonStyle.fixedHeight = 42;

        textFieldStyle = new GUIStyle(GUI.skin.textField);
        textFieldStyle.fontSize = 16;
        textFieldStyle.alignment = TextAnchor.MiddleCenter;
        textFieldStyle.fixedHeight = 32;
    }

    Texture2D MakeTex(int w, int h, Color col)
    {
        var pix = new Color[w * h];
        for (int i = 0; i < pix.Length; i++) pix[i] = col;
        var tex = new Texture2D(w, h);
        tex.SetPixels(pix);
        tex.Apply();
        return tex;
    }

    void OnGUI()
    {
        InitStyles();

        // Sadece cursor açıkken (menüdeyken) göster, ya da odada değilken
        // Odadayken sadece minimal bilgi göster
        switch (menuState)
        {
            case MenuState.Connecting:
                DrawConnecting();
                break;
            case MenuState.MainMenu:
                DrawMainMenu();
                break;
            case MenuState.InRoom:
                DrawInRoom();
                break;
            case MenuState.Left:
                DrawLeftMessage();
                break;
        }
    }

    void DrawConnecting()
    {
        float w = 320, h = 80;
        Rect area = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(area, GUIContent.none, boxStyle);
        GUILayout.BeginArea(area);
        GUILayout.FlexibleSpace();
        GUILayout.Label(status, titleStyle);
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }

    void DrawMainMenu()
    {
        float w = 340, h = 260;
        Rect area = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(area, GUIContent.none, boxStyle);
        GUILayout.BeginArea(new Rect(area.x + 16, area.y + 12, area.width - 32, area.height - 24));

        GUILayout.Label("🏠 Sosyal VR", titleStyle);
        GUILayout.Space(10);

        GUI.enabled = !busy;

        if (GUILayout.Button("Oda Oluştur", buttonStyle))
            Run(CreateRoom);

        GUILayout.Space(16);

        GUILayout.Label("Oda kodu gir:", labelStyle);
        GUILayout.Space(4);
        joinCode = GUILayout.TextField(joinCode, 8, textFieldStyle);
        GUILayout.Space(6);

        if (GUILayout.Button("Koda Katıl", buttonStyle))
            Run(JoinRoom);

        GUI.enabled = true;

        if (!string.IsNullOrEmpty(status) && status != "Hazır")
        {
            GUILayout.Space(6);
            GUILayout.Label(status, labelStyle);
        }

        GUILayout.EndArea();
    }

    void DrawInRoom()
    {
        if (session == null)
        {
            menuState = MenuState.MainMenu;
            return;
        }

        // Üst sol köşede oda bilgisi
        float w = 280, h = 130;
        Rect area = new Rect(20, 20, w, h);
        GUI.Box(area, GUIContent.none, boxStyle);
        GUILayout.BeginArea(new Rect(area.x + 16, area.y + 10, area.width - 32, area.height - 20));

        GUILayout.Label("Oda: " + session.Code, titleStyle);
        GUILayout.Space(4);
        GUILayout.Label("Oyuncu: " + session.Players.Count + "/" + MaxPlayers, labelStyle);
        GUILayout.Space(8);

        GUI.enabled = !busy;
        if (GUILayout.Button("Odadan Ayrıl", buttonStyle))
            Run(LeaveRoom);
        GUI.enabled = true;

        GUILayout.EndArea();
    }

    void DrawLeftMessage()
    {
        float w = 240, h = 60;
        Rect area = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
        GUI.Box(area, GUIContent.none, boxStyle);
        GUILayout.BeginArea(area);
        GUILayout.FlexibleSpace();
        GUILayout.Label("Odadan ayrıldın", titleStyle);
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }
}
