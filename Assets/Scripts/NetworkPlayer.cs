using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>
/// Ağ üzerinden gönderilen avatar durumu: gövde konumu + kafa + iki el.
/// Daha sonra VR eklenince aynı yapı kontrolcü verisiyle beslenecek.
/// </summary>
public struct RigState : INetworkSerializable
{
    public Vector3 rootPos;
    public float rootYaw;
    public Vector3 headPos;
    public Quaternion headRot;
    public Vector3 leftPos;
    public Quaternion leftRot;
    public Vector3 rightPos;
    public Quaternion rightRot;
    public byte grabMask; // bit0 = sol el tutuyor, bit1 = sağ el tutuyor

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref grabMask);
        s.SerializeValue(ref rootPos);
        s.SerializeValue(ref rootYaw);
        s.SerializeValue(ref headPos);
        s.SerializeValue(ref headRot);
        s.SerializeValue(ref leftPos);
        s.SerializeValue(ref leftRot);
        s.SerializeValue(ref rightPos);
        s.SerializeValue(ref rightRot);
    }
}

public class NetworkPlayer : NetworkBehaviour
{
    [Header("Referanslar (prefab oluşturulurken otomatik atanır)")]
    public Transform head;
    public Transform leftHand;
    public Transform rightHand;
    public Camera playerCamera;
    public AudioListener audioListener;
    public Renderer[] hiddenForOwner;   // kişi kendi kafasını görmesin
    public Renderer[] tintRenderers;    // oyuncu rengi verilecek parçalar
    public Transform body;              // gövde (hafif nefes alma hareketi)
    public Transform nameTag;           // isim etiketi (diğer oyunculara döner)
    public TextMesh nameText;
    public Transform healthPivot;       // can barı dolgusunun sol kenar ekseni
    public Renderer healthFill;         // can barı dolgusu (renk değişir)
    public TextMesh wristText;          // VR'da sol elin üstündeki can göstergesi

    [Header("VR")]
    public float vrSnapTurnDegrees = 30f;
    public float vrPunchSpeed = 2.4f;   // bu hızdan hızlı ileri sallanan el yumruk sayılır (m/s)

    [Header("Dövüş")]
    public int maxHealth = 100;
    public int punchDamage = 10;
    public float hitRadius = 0.4f;      // yumruğun isabet yarıçapı (metre)
    public float koSeconds = 3f;        // can bitince bekleme süresi
    const float PunchDuration = 0.28f;
    const float PunchCooldown = 0.5f;

    [Header("Ayarlar")]
    public float moveSpeed = 3f;
    public float sprintSpeed = 5f;
    public float lookSensitivity = 0.12f;
    public float eyeHeight = 1.6f;
    public float roomLimit = 9.3f;

    [Header("Tutma")]
    public float grabRadius = 0.3f;
    public float throwSpeed = 4.5f;

    Vector3 bodyBase;
    Whiteboard board;                                // sadece sunucuda
    bool clearHeld;                                  // sadece sunucuda
    byte localGrabMask;                              // sahibin tuş durumu (bit2 = tahtayı sil)
    readonly Grabbable[] held = new Grabbable[2];    // sadece sunucuda kullanılır

    readonly NetworkVariable<RigState> rig = new NetworkVariable<RigState>(
        default,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);

    // Can ve K.O. durumu: sadece sunucu yazar, herkes okur
    readonly NetworkVariable<int> health = new NetworkVariable<int>(100);
    readonly NetworkVariable<bool> ko = new NetworkVariable<bool>(false);

    static readonly System.Collections.Generic.List<NetworkPlayer> All = new System.Collections.Generic.List<NetworkPlayer>();
    static GameObject disabledSceneCamera;           // yerel oyuncu doğunca kapatılan sahne kamerası

    // Yumruk (sahip tarafı)
    float punchTime;
    float punchCooldown;
    bool punchRight;

    // VR (sahip tarafı)
    bool vrMode;
    bool snapLatched;
    bool prevMuteButton;
    float vrPunchWindow;
    float vrPunchCooldown;
    bool vrPunchRight;
    Vector3 prevLeftLocal;
    Vector3 prevRightLocal;
    bool vrHandsInit;
    VoiceChat voiceRef;

    // Sunucu tarafı
    bool punchHitDone;
    float koEndTime;
    readonly Vector3[] lastHandPos = new Vector3[2];
    readonly float[] lastHandTime = new float[2];
    readonly Vector3[] handVel = new Vector3[2];

    // Görsel geri bildirim
    float flashTimer;
    Color baseColor = Color.white;
    GUIStyle hudStyle;

    float yaw;
    float pitch;
    float leftReach;
    float rightReach;
    bool cursorLocked;
    bool remoteSynced;

    Vector3 SpawnPosition()
    {
        float x = ((int)(OwnerClientId % 4) - 1.5f) * 1.5f;
        return new Vector3(x, 0f, -3f);
    }

    public override void OnNetworkSpawn()
    {
        if (!All.Contains(this)) All.Add(this);
        if (IsServer)
        {
            board = FindFirstObjectByType<Whiteboard>();
            health.Value = maxHealth;
        }

        health.OnValueChanged += OnHealthChanged;
        ko.OnValueChanged += OnKoChanged;

        // Her oyuncuya farklı renk
        Color color = Color.HSVToRGB((OwnerClientId * 0.27f) % 1f, 0.65f, 1f);
        baseColor = color;
        foreach (var r in tintRenderers)
            if (r != null) r.material.color = color;

        if (body != null) bodyBase = body.localPosition;
        if (nameText != null) nameText.text = NameLabel();
        UpdateHealthBar();

        if (IsOwner)
        {
            transform.position = SpawnPosition();
            transform.rotation = Quaternion.identity;
            yaw = 0f;
            pitch = 0f;

            var oldCam = Camera.main;
            if (oldCam != null && oldCam != playerCamera)
            {
                oldCam.gameObject.SetActive(false);
                disabledSceneCamera = oldCam.gameObject;
            }

            playerCamera.enabled = true;
            audioListener.enabled = true;
            foreach (var r in hiddenForOwner)
                if (r != null) r.enabled = false;

            SetCursor(true);
        }
        else
        {
            playerCamera.enabled = false;
            audioListener.enabled = false;
        }
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        health.OnValueChanged -= OnHealthChanged;
        ko.OnValueChanged -= OnKoChanged;

        if (IsOwner)
        {
            SetCursor(false);

            // Odadan çıkınca sahne kamerasını geri aç (menü arkası boş kalmasın)
            if (disabledSceneCamera != null)
            {
                disabledSceneCamera.SetActive(true);
                disabledSceneCamera = null;
            }
        }

        if (IsServer)
        {
            for (int i = 0; i < held.Length; i++)
            {
                if (held[i] != null) held[i].ServerRelease(Vector3.zero);
                held[i] = null;
            }
        }
    }

    void Update()
    {
        if (!IsSpawned) return;

        // K.O. süresi bitince canı yenile (sunucu karar verir)
        if (IsServer && ko.Value && Time.time >= koEndTime)
        {
            health.Value = maxHealth;
            ko.Value = false;
        }

        if (IsOwner)
        {
            LocalControl();
            rig.Value = Capture();
        }
        else
        {
            ApplyRemote(rig.Value);
        }
    }

    void LateUpdate()
    {
        if (!IsSpawned) return;

        // Gövde kafanın altında durur ve kafanın yönüne döner (VR'da fiziksel yürüyüş/dönüş için şart).
        // Hafif nefes alma hareketi de burada (sadece görsel, ağa gönderilmez).
        if (body != null && head != null)
        {
            float bob = Mathf.Sin(Time.time * 3.8f + OwnerClientId) * 0.008f;
            Vector3 hp = head.position;
            body.position = new Vector3(hp.x, transform.position.y + bodyBase.y + bob, hp.z);
            body.rotation = Quaternion.Euler(4f, head.eulerAngles.y, 0f);
        }

        // İsim etiketi ve can barı kafanın üstünde, bakan kişinin kamerasına dönük
        if (nameTag != null && head != null)
            nameTag.position = head.position + Vector3.up * 0.4f;

        // VR'da sol elin üstündeki can göstergesi (OnGUI gözlükte görünmez)
        if (wristText != null)
        {
            bool show = IsOwner && vrMode;
            if (wristText.gameObject.activeSelf != show) wristText.gameObject.SetActive(show);
            if (show)
            {
                float f = Mathf.Clamp01(health.Value / (float)maxHealth);
                wristText.text = "Can " + health.Value + "/" + maxHealth;
                wristText.color = Color.Lerp(new Color(0.95f, 0.3f, 0.3f), new Color(0.4f, 0.95f, 0.5f), f);
            }
        }

        if (nameTag != null && !IsOwner)
        {
            var cam = Camera.main;
            if (cam != null)
                nameTag.rotation = Quaternion.LookRotation(nameTag.position - cam.transform.position);
        }

        // Vurulunca kısa süre kırmızıya dön
        if (flashTimer > 0f)
        {
            flashTimer -= Time.deltaTime;
            Color c = Color.Lerp(baseColor, Color.red, Mathf.Clamp01(flashTimer / 0.25f));
            foreach (var r in tintRenderers)
                if (r != null) r.material.color = c;
        }
    }

    // ---------- Can ve K.O. ----------

    string NameLabel()
    {
        return ko.Value ? "K.O.!" : "Oyuncu " + (OwnerClientId + 1);
    }

    void UpdateHealthBar()
    {
        if (healthPivot == null) return;

        float frac = Mathf.Clamp01(health.Value / (float)maxHealth);
        healthPivot.localScale = new Vector3(Mathf.Max(frac, 0.001f), 1f, 1f);

        if (healthFill != null)
            healthFill.material.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.85f, 0.4f), frac);
    }

    void OnHealthChanged(int previous, int current)
    {
        UpdateHealthBar();
        if (current < previous) flashTimer = 0.25f;
    }

    void OnKoChanged(bool previous, bool current)
    {
        if (nameText != null) nameText.text = NameLabel();

        // K.O. bitince sahibi başlangıç noktasında yeniden doğar
        if (IsOwner && !current)
        {
            transform.position = SpawnPosition();
            yaw = 0f;
        }
    }

    // ---------- Oyuncu arayüzü (sadece sahibi görür) ----------

    void OnGUI()
    {
        if (!IsSpawned || !IsOwner) return;

        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16
            };
        }

        Texture2D white = Texture2D.whiteTexture;

        // Vurulma efekti: ekran kenarı kırmızıya yanar
        if (flashTimer > 0f)
        {
            GUI.color = new Color(1f, 0f, 0f, Mathf.Clamp01(flashTimer / 0.25f) * 0.35f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), white);
        }

        // Can barı (ekranın altında ortada)
        float w = 320f, h = 22f;
        float x = (Screen.width - w) * 0.5f;
        float y = Screen.height - 70f;
        float frac = Mathf.Clamp01(health.Value / (float)maxHealth);

        GUI.color = new Color(0f, 0f, 0f, 0.6f);
        GUI.DrawTexture(new Rect(x - 3f, y - 3f, w + 6f, h + 6f), white);
        GUI.color = Color.Lerp(new Color(0.9f, 0.2f, 0.2f), new Color(0.3f, 0.85f, 0.4f), frac);
        GUI.DrawTexture(new Rect(x, y, w * frac, h), white);
        GUI.color = Color.white;
        GUI.Label(new Rect(x, y - 26f, w, 22f), "Can: " + health.Value + " / " + maxHealth, hudStyle);

        // Nişan noktası
        if (cursorLocked)
        {
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            GUI.DrawTexture(new Rect(Screen.width * 0.5f - 2f, Screen.height * 0.5f - 2f, 4f, 4f), white);
            GUI.color = Color.white;
        }

        // K.O. mesajı
        if (ko.Value)
            GUI.Label(new Rect(0, Screen.height * 0.35f, Screen.width, 40f), "K.O.! Birazdan yeniden doğacaksın...", hudStyle);

        // Kontrol ipuçları (sağ üst)
        string hintText;
        if (vrMode && VRInput.Simulated)
        {
            hintText = "VR SİMÜLASYONU   (V: kapat)\n" +
                       "Fare: bak   |   Shift + Fare: sol el   |   Boşluk + Fare: sağ el   |   Tekerlek: el ileri/geri\n" +
                       "Sol/Sağ Tık: kavra   |   F: yumruk   |   WASD: yürü   |   Q/E: dön   |   C: tahtayı sil   |   M: mikrofon";
        }
        else if (vrMode)
        {
            hintText = "VR modu";
        }
        else
        {
            hintText = "F: Yumruk   |   Sol/Sağ Tık: Tut / Çiz   |   C: Tahtayı Sil\n" +
                       "M: Mikrofon   |   Shift: Koş   |   Esc: İmleç   |   V: VR simülasyonu";
        }

        var hint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontSize = 13 };
        GUI.Label(new Rect(Screen.width - 760f, 10f, 750f, 80f), hintText, hint);

        GUI.color = Color.white;
    }

    // ---------- Yerel oyuncu (PC kontrolü) ----------

    void LocalControl()
    {
        // V: gözlük yokken PC'de VR simülasyonunu aç/kapat
        var kbToggle = Keyboard.current;
        if (kbToggle != null && kbToggle.vKey.wasPressedThisFrame && !XRSettings.isDeviceActive)
            VRInput.Simulated = !VRInput.Simulated;

        // Gözlük takılıysa (ya da simülasyon açıksa) VR kontrolü, değilse klavye/fare
        bool vr = VRInput.IsActive;
        if (vr != vrMode)
        {
            vrMode = vr;
            vrHandsInit = false;
            if (vr)
            {
                VRInput.EnsureFloorOrigin();
                // Gerçek gözlükte imleç serbest, simülasyonda fareyle bakmak için kilitli
                SetCursor(VRInput.Simulated);
            }
            else
            {
                SetCursor(true);
            }
        }

        if (vrMode)
        {
            LocalControlVR();
            return;
        }

        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (kb == null || mouse == null) return;

        if (kb.escapeKey.wasPressedThisFrame) SetCursor(!cursorLocked);

        // K.O. iken hareket, tutma ve yumruk kapalı
        if (ko.Value)
        {
            localGrabMask = 0;
            punchTime = 0f;
            return;
        }

        if (cursorLocked)
        {
            Vector2 d = mouse.delta.ReadValue() * lookSensitivity;
            yaw += d.x;
            pitch = Mathf.Clamp(pitch - d.y, -80f, 80f);
        }

        Vector2 move = Vector2.zero;
        if (kb.wKey.isPressed) move.y += 1f;
        if (kb.sKey.isPressed) move.y -= 1f;
        if (kb.dKey.isPressed) move.x += 1f;
        if (kb.aKey.isPressed) move.x -= 1f;
        move = move.normalized;

        float speed = kb.leftShiftKey.isPressed ? sprintSpeed : moveSpeed;
        Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
        transform.rotation = yawRot;

        Vector3 pos = transform.position + yawRot * new Vector3(move.x, 0f, move.y) * speed * Time.deltaTime;
        pos.x = Mathf.Clamp(pos.x, -roomLimit, roomLimit);
        pos.z = Mathf.Clamp(pos.z, -roomLimit, roomLimit);
        transform.position = pos;

        Quaternion headRot = Quaternion.Euler(pitch, 0f, 0f);
        head.localPosition = new Vector3(0f, eyeHeight, 0f);
        head.localRotation = headRot;

        // Sol tık = sol el uzanır, sağ tık = sağ el uzanır
        float t = 1f - Mathf.Exp(-12f * Time.deltaTime);
        bool leftDown = cursorLocked && mouse.leftButton.isPressed;
        bool rightDown = cursorLocked && mouse.rightButton.isPressed;
        localGrabMask = (byte)((leftDown ? 1 : 0) | (rightDown ? 2 : 0));
        if (cursorLocked && kb.cKey.isPressed) localGrabMask |= 4;   // C = tahtayı sil

        leftReach = Mathf.Lerp(leftReach, leftDown ? 1f : 0f, t);
        rightReach = Mathf.Lerp(rightReach, rightDown ? 1f : 0f, t);

        // F = yumruk (eller sırayla vurur). Vuruş penceresinde bit 8 açık,
        // bit 16 sağ el demek. Sunucu isabeti buna bakarak hesaplar.
        punchCooldown -= Time.deltaTime;
        if (cursorLocked && kb.fKey.wasPressedThisFrame && punchTime <= 0f && punchCooldown <= 0f)
        {
            punchTime = PunchDuration;
            punchCooldown = PunchCooldown;
            punchRight = !punchRight;
        }

        float punchReach = 0f;
        if (punchTime > 0f)
        {
            punchTime -= Time.deltaTime;
            float progress = 1f - Mathf.Clamp01(punchTime / PunchDuration);
            punchReach = Mathf.Sin(progress * Mathf.PI);              // ileri git, geri dön
            if (progress > 0.25f && progress < 0.6f) localGrabMask |= 8;  // vuruş anı
            if (punchRight) localGrabMask |= 16;
        }

        float lr = leftReach;
        float rr = rightReach;
        if (punchRight) rr = Mathf.Max(rr, punchReach);
        else lr = Mathf.Max(lr, punchReach);

        leftHand.localPosition = HandLocal(headRot, -1f, lr);
        leftHand.localRotation = headRot;
        rightHand.localPosition = HandLocal(headRot, 1f, rr);
        rightHand.localRotation = headRot;
    }

    // ---------- Yerel oyuncu (VR kontrolü) ----------

    void LocalControlVR()
    {
        // Simülasyonda sahte gözlük/kontrolcü verisini klavye ve fareden üret
        if (VRInput.Simulated)
        {
            var kbSim = Keyboard.current;
            if (kbSim != null && kbSim.escapeKey.wasPressedThisFrame) SetCursor(!cursorLocked);
            VRSimulator.Tick(Time.deltaTime, cursorLocked);
        }

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Kafa ve eller doğrudan gözlük/kontrolcülerden gelir (takip alanına göre)
        if (VRInput.TryGetPose(XRNode.Head, out Vector3 hp, out Quaternion hr))
        {
            head.localPosition = hp;
            head.localRotation = hr;
        }
        if (VRInput.TryGetPose(XRNode.LeftHand, out Vector3 lp, out Quaternion lr))
        {
            leftHand.localPosition = lp;
            leftHand.localRotation = lr;
        }
        if (VRInput.TryGetPose(XRNode.RightHand, out Vector3 rp, out Quaternion rr))
        {
            rightHand.localPosition = rp;
            rightHand.localRotation = rr;
        }

        // El hızları (yumruk algılamak için)
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 leftVel = Vector3.zero;
        Vector3 rightVel = Vector3.zero;
        if (vrHandsInit)
        {
            leftVel = transform.rotation * ((leftHand.localPosition - prevLeftLocal) / dt);
            rightVel = transform.rotation * ((rightHand.localPosition - prevRightLocal) / dt);
        }
        prevLeftLocal = leftHand.localPosition;
        prevRightLocal = rightHand.localPosition;
        vrHandsInit = true;

        // K.O. iken sadece başı çevirebilir
        if (ko.Value)
        {
            localGrabMask = 32;
            vrPunchWindow = 0f;
            return;
        }

        // Dönüş: sağ çubuk, kademeli (mide bulantısını azaltır). Kafanın etrafında döner.
        float turn = VRInput.Stick(XRNode.RightHand).x;
        if (!snapLatched && Mathf.Abs(turn) > 0.7f)
        {
            snapLatched = true;
            Vector3 before = head.position;
            yaw += Mathf.Sign(turn) * vrSnapTurnDegrees;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            transform.position += before - head.position;
        }
        else if (Mathf.Abs(turn) < 0.3f)
        {
            snapLatched = false;
        }

        // Hareket: sol çubuk, bakış yönüne göre
        Vector2 stick = VRInput.Stick(XRNode.LeftHand);
        if (stick.magnitude > 0.15f)
        {
            Quaternion headYaw = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            Vector3 pos = transform.position + headYaw * new Vector3(stick.x, 0f, stick.y) * moveSpeed * Time.deltaTime;
            pos.x = Mathf.Clamp(pos.x, -roomLimit, roomLimit);
            pos.z = Mathf.Clamp(pos.z, -roomLimit, roomLimit);
            transform.position = pos;
        }

        // Tutma / çizme: kavrama ya da tetik. Bit 32 = "VR modundayım" (sunucu fırlatmada kullanır)
        bool leftGrab = VRInput.Grab(XRNode.LeftHand);
        bool rightGrab = VRInput.Grab(XRNode.RightHand);
        localGrabMask = (byte)((leftGrab ? 1 : 0) | (rightGrab ? 2 : 0) | 32);

        // Sağ B tuşu: tahtayı sil
        if (VRInput.Button(XRNode.RightHand, UnityEngine.XR.CommonUsages.secondaryButton)) localGrabMask |= 4;

        // Sol X tuşu: mikrofonu aç/kapat
        bool mute = VRInput.Button(XRNode.LeftHand, UnityEngine.XR.CommonUsages.primaryButton);
        if (mute && !prevMuteButton)
        {
            if (voiceRef == null) voiceRef = FindFirstObjectByType<VoiceChat>();
            if (voiceRef != null) voiceRef.ToggleMute();
        }
        prevMuteButton = mute;

        // Yumruk: elini hızla ileri savur (elinde nesne yokken)
        vrPunchCooldown -= dt;
        if (vrPunchWindow > 0f)
        {
            vrPunchWindow -= dt;
        }
        else if (vrPunchCooldown <= 0f)
        {
            if (!leftGrab && IsPunchMotion(leftVel, leftHand)) StartVrPunch(false);
            else if (!rightGrab && IsPunchMotion(rightVel, rightHand)) StartVrPunch(true);
        }

        if (vrPunchWindow > 0f)
        {
            localGrabMask |= 8;
            if (vrPunchRight) localGrabMask |= 16;
        }
    }

    bool IsPunchMotion(Vector3 velocity, Transform hand)
    {
        if (velocity.magnitude < vrPunchSpeed) return false;
        Vector3 outward = (hand.position - head.position).normalized;
        return Vector3.Dot(velocity.normalized, outward) > 0.5f;   // gövdeden uzaklaşan hareket
    }

    void StartVrPunch(bool right)
    {
        vrPunchWindow = 0.15f;
        vrPunchCooldown = PunchCooldown;
        vrPunchRight = right;
    }

    Vector3 HandLocal(Quaternion headRot, float side, float reach)
    {
        Vector3 idle = new Vector3(0.25f * side, -0.3f, 0.35f);
        Vector3 extended = new Vector3(0.2f * side, -0.1f, 1.1f);
        return new Vector3(0f, eyeHeight, 0f) + headRot * Vector3.Lerp(idle, extended, reach);
    }

    void SetCursor(bool locked)
    {
        cursorLocked = locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    RigState Capture()
    {
        return new RigState
        {
            rootPos = transform.position,
            rootYaw = yaw,
            headPos = head.localPosition,
            headRot = head.localRotation,
            leftPos = leftHand.localPosition,
            leftRot = leftHand.localRotation,
            rightPos = rightHand.localPosition,
            rightRot = rightHand.localRotation,
            grabMask = localGrabMask
        };
    }

    // ---------- Sunucu tarafı: nesne tutma / fırlatma ----------

    void FixedUpdate()
    {
        if (IsSpawned && IsServer) ServerHandleGrabs();
    }

    void ServerHandleGrabs()
    {
        RigState s = rig.Value;
        if (Quaternion.Dot(s.headRot, s.headRot) < 0.5f) return; // henüz veri yok

        Quaternion rootRot = Quaternion.Euler(0f, s.rootYaw, 0f);

        bool punching = (s.grabMask & 8) != 0 && !ko.Value;
        int punchHandIndex = (s.grabMask & 16) != 0 ? 1 : 0;

        for (int i = 0; i < 2; i++)
        {
            bool pressed = (s.grabMask & (1 << i)) != 0;
            Vector3 handPos = s.rootPos + rootRot * (i == 0 ? s.leftPos : s.rightPos);
            Quaternion handRot = rootRot * (i == 0 ? s.leftRot : s.rightRot);

            if (pressed)
            {
                if (held[i] == null) TryGrab(i, handPos);
                if (held[i] != null) held[i].ServerMove(handPos, handRot);
            }
            else if (held[i] != null)
            {
                Vector3 throwVel;
                if ((s.grabMask & 32) != 0)
                {
                    // VR: elin gerçek hızıyla fırlat
                    throwVel = Vector3.ClampMagnitude(handVel[i] * 1.2f, 12f);
                }
                else
                {
                    // PC: bakış yönüne hafif fırlat
                    Vector3 dir = handRot * Vector3.forward + Vector3.up * 0.25f;
                    throwVel = dir.normalized * throwSpeed;
                }
                held[i].ServerRelease(throwVel);
                held[i] = null;
            }

            // El hızı: konum sadece ağ güncellemesi geldiğinde değişir, o yüzden değiştiği anlar arasında ölçülür
            if (handPos != lastHandPos[i])
            {
                float elapsed = Time.time - lastHandTime[i];
                if (elapsed > 0.001f && elapsed < 0.2f)
                    handVel[i] = Vector3.Lerp(handVel[i], (handPos - lastHandPos[i]) / elapsed, 0.5f);
                lastHandPos[i] = handPos;
                lastHandTime[i] = Time.time;
            }
            else if (Time.time - lastHandTime[i] > 0.1f)
            {
                handVel[i] = Vector3.Lerp(handVel[i], Vector3.zero, 0.3f);
            }

            // Elde nesne yoksa ve tık basılıysa tahtaya çizer (yüzeye yakınsa)
            if (board != null)
                board.ServerHand((int)(OwnerClientId % 8) * 2 + i, pressed && held[i] == null, handPos);

            // Yumruk: vuruş penceresinde, yumruk atan elin konumuna bakılır
            if (punching && i == punchHandIndex && !punchHitDone)
            {
                if (ServerTryHit(handPos)) punchHitDone = true;   // her yumruk en fazla bir kez vurur
            }
        }

        if (!punching) punchHitDone = false;

        // C tuşu: tahtayı sil (tahtaya yakınken)
        bool clearNow = (s.grabMask & 4) != 0;
        if (clearNow && !clearHeld && board != null
            && Vector3.Distance(s.rootPos, board.transform.position) < 5f)
        {
            board.ServerClear();
        }
        clearHeld = clearNow;
    }

    // Yumruk isabeti: yumruk, diğer oyuncunun gövde ekseni (yerden 0.8 - 1.75 m) üzerindeki
    // en yakın noktaya hitRadius içinde ise vurur. Sadece sunucuda çalışır.
    bool ServerTryHit(Vector3 fist)
    {
        foreach (var other in All)
        {
            if (other == null || other == this || other.ko.Value) continue;

            // Gövde konumu: kafanın tam altı (VR'da oyuncu fiziksel olarak yürüyebilir)
            RigState rs = other.rig.Value;
            Vector3 basePos = rs.rootPos;
            if (Quaternion.Dot(rs.headRot, rs.headRot) > 0.5f)
            {
                Vector3 headWorld = rs.rootPos + Quaternion.Euler(0f, rs.rootYaw, 0f) * rs.headPos;
                basePos = new Vector3(headWorld.x, rs.rootPos.y, headWorld.z);
            }

            float y = Mathf.Clamp(fist.y, basePos.y + 0.8f, basePos.y + 1.75f);
            Vector3 closest = new Vector3(basePos.x, y, basePos.z);

            if ((fist - closest).sqrMagnitude <= hitRadius * hitRadius)
            {
                other.ServerTakeDamage(punchDamage);
                return true;
            }
        }
        return false;
    }

    void ServerTakeDamage(int amount)
    {
        if (!IsServer || ko.Value) return;

        health.Value = Mathf.Max(0, health.Value - amount);
        if (health.Value <= 0)
        {
            ko.Value = true;
            koEndTime = Time.time + koSeconds;
        }
    }

    void TryGrab(int hand, Vector3 pos)
    {
        Collider[] hits = Physics.OverlapSphere(pos, grabRadius);
        Grabbable best = null;
        float bestDist = float.MaxValue;

        foreach (var h in hits)
        {
            var g = h.GetComponentInParent<Grabbable>();
            if (g == null || g.IsHeld) continue;

            float d = (g.transform.position - pos).sqrMagnitude;
            if (d < bestDist)
            {
                best = g;
                bestDist = d;
            }
        }

        if (best != null)
        {
            best.ServerGrab();
            held[hand] = best;
        }
    }

    // ---------- Uzaktaki oyuncu (başkasının avatarı) ----------

    void ApplyRemote(RigState s)
    {
        // Henüz ilk veri gelmediyse (quaternion sıfır) bekle
        if (Quaternion.Dot(s.headRot, s.headRot) < 0.5f) return;

        Quaternion rootRot = Quaternion.Euler(0f, s.rootYaw, 0f);

        if (!remoteSynced)
        {
            transform.SetPositionAndRotation(s.rootPos, rootRot);
            head.localPosition = s.headPos;
            head.localRotation = s.headRot;
            leftHand.localPosition = s.leftPos;
            leftHand.localRotation = s.leftRot;
            rightHand.localPosition = s.rightPos;
            rightHand.localRotation = s.rightRot;
            remoteSynced = true;
            return;
        }

        float t = 1f - Mathf.Exp(-15f * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, s.rootPos, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, rootRot, t);

        head.localPosition = Vector3.Lerp(head.localPosition, s.headPos, t);
        head.localRotation = Quaternion.Slerp(head.localRotation, s.headRot, t);
        leftHand.localPosition = Vector3.Lerp(leftHand.localPosition, s.leftPos, t);
        leftHand.localRotation = Quaternion.Slerp(leftHand.localRotation, s.leftRot, t);
        rightHand.localPosition = Vector3.Lerp(rightHand.localPosition, s.rightPos, t);
        rightHand.localRotation = Quaternion.Slerp(rightHand.localRotation, s.rightRot, t);
    }
}