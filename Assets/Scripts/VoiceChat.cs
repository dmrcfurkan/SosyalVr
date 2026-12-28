using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Unity Vivox ile mesafeye bağlı (uzamsal) sesli iletişim.
/// ConnectionMenu tarafından otomatik eklenir, sahnede elle kurulum gerekmez.
/// M tuşu: mikrofonu kapat / aç
/// </summary>
public class VoiceChat : MonoBehaviour
{
    static bool vivoxInitialized;   // sahne yeniden yüklenirse tekrar başlatmamak için
    bool micMuted;                  // mikrofon durumunu kendimiz takip ediyoruz
    bool initStarted;
    bool subscribed;
    bool loggedIn;
    bool inChannel;
    string channelName;
    string status = "Ses: servis bekleniyor...";

    public string StatusText => status;

    async void Start()
    {
        await Initialize();
    }

    async Task Initialize()
    {
        if (initStarted) return;
        initStarted = true;

        try
        {
            // ConnectionMenu servisleri başlatıp giriş yapana kadar bekle
            while (UnityServices.State != ServicesInitializationState.Initialized
                   || !AuthenticationService.Instance.IsSignedIn)
            {
                await Task.Yield();
                if (this == null) return;
            }

            if (!vivoxInitialized)
            {
                await VivoxService.Instance.InitializeAsync();
                vivoxInitialized = true;
            }

            // Olaylara, çağrıdan ÖNCE abone ol
            VivoxService.Instance.LoggedIn += OnLoggedIn;
            VivoxService.Instance.LoggedOut += OnLoggedOut;
            VivoxService.Instance.ChannelJoined += OnChannelJoined;
            VivoxService.Instance.ChannelLeft += OnChannelLeft;
            subscribed = true;

            string id = AuthenticationService.Instance.PlayerId;
            string shortId = id.Length >= 4 ? id.Substring(0, 4) : id;

            status = "Ses: giriş yapılıyor...";
            await VivoxService.Instance.LoginAsync(new LoginOptions
            {
                DisplayName = "Oyuncu-" + shortId
            });
        }
        catch (Exception e)
        {
            status = "Ses hatası: " + e.Message;
            Debug.LogException(e);
        }
    }

    /// <summary>Odaya girince çağrılır. Oda koduna özel bir ses kanalına katılır.</summary>
    public async void JoinRoomVoice(string roomCode)
    {
        try
        {
            float timeout = Time.realtimeSinceStartup + 20f;
            while (!loggedIn)
            {
                if (Time.realtimeSinceStartup > timeout)
                {
                    status = "Ses: giriş zaman aşımına uğradı";
                    return;
                }
                await Task.Yield();
                if (this == null) return;
            }

            channelName = "room-" + roomCode;

            // Sıra: duyulma mesafesi, tam ses mesafesi, azalma şiddeti, azalma modeli
            var props = new Channel3DProperties(
                30,
                3,
                1.0f,
                AudioFadeModel.InverseByDistance);

            status = "Ses: kanala bağlanılıyor...";
            await VivoxService.Instance.JoinPositionalChannelAsync(
                channelName, ChatCapability.AudioOnly, props);
        }
        catch (Exception e)
        {
            status = "Ses hatası: " + e.Message;
            Debug.LogException(e);
        }
    }

    public async void LeaveVoice()
    {
        try
        {
            inChannel = false;
            if (loggedIn) await VivoxService.Instance.LeaveAllChannelsAsync();
            status = "Ses: kanaldan ayrıldın";
        }
        catch (Exception e)
        {
            Debug.LogException(e);
        }
    }

    void Update()
    {
        if (!inChannel) return;

        var kb = Keyboard.current;
        if (kb != null && kb.mKey.wasPressedThisFrame) ToggleMute();

        UpdateListenerPosition();
    }

    public void ToggleMute()
    {
        if (!inChannel) return;

        if (micMuted)
            VivoxService.Instance.UnmuteInputDevice();
        else
            VivoxService.Instance.MuteInputDevice();

        micMuted = !micMuted;
    }

    // Kendi kameramızın konumunu Vivox'a bildiriyoruz.
    // Diğer oyuncuların konumunu kendi bilgisayarları gönderir.
    void UpdateListenerPosition()
    {
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || nm.SpawnManager == null) return;

        var obj = nm.SpawnManager.GetLocalPlayerObject();
        if (obj == null) return;

        var player = obj.GetComponent<NetworkPlayer>();
        if (player == null || player.playerCamera == null) return;

        VivoxService.Instance.Set3DPosition(player.playerCamera.gameObject, channelName);
    }

    void OnGUI()
    {
        string text = status;
        if (inChannel)
        {
            text = micMuted ? "Mikrofon: KAPALI  (M ile aç)" : "Mikrofon: AÇIK  (M ile kapat)";
        }
        GUI.Label(new Rect(20, Screen.height - 40, 600, 30), text);
    }

    void OnLoggedIn()
    {
        loggedIn = true;
        status = "Ses: hazır";
    }

    void OnLoggedOut()
    {
        loggedIn = false;
        inChannel = false;
    }

    void OnChannelJoined(string name)
    {
        inChannel = true;
        status = "Ses: bağlı";
    }

    void OnChannelLeft(string name)
    {
        inChannel = false;
    }

    void OnDestroy()
    {
        if (!subscribed || VivoxService.Instance == null) return;
        VivoxService.Instance.LoggedIn -= OnLoggedIn;
        VivoxService.Instance.LoggedOut -= OnLoggedOut;
        VivoxService.Instance.ChannelJoined -= OnChannelJoined;
        VivoxService.Instance.ChannelLeft -= OnChannelLeft;
    }
}