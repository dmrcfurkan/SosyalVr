using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Basit dövüş sistemi: sol tıkla yumruk at (tutma mesafesi dışında),
/// can barı herkesin başında görünür. F tuşu ile yumruk moduna geç.
/// </summary>
public class PlayerCombat : NetworkBehaviour
{
    [Header("Dövüş Ayarları")]
    public float maxHealth = 100f;
    public float punchDamage = 10f;
    public float punchRange = 1.8f;
    public float punchCooldown = 0.5f;
    public float respawnDelay = 3f;
    public float knockbackForce = 2f;

    // Ağ değişkenleri
    readonly NetworkVariable<float> health = new NetworkVariable<float>(
        100f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> isPunching = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    readonly NetworkVariable<bool> isDead = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    // Referanslar
    NetworkPlayer networkPlayer;
    float lastPunchTime;
    float deathTime;
    bool localPunchInput;

    // Can barı görsel
    static GUIStyle healthBgStyle;
    static GUIStyle healthFillStyle;
    static GUIStyle healthTextStyle;
    static GUIStyle nameStyle;
    static bool guiStylesInit;

    // Yumruk animasyon
    float punchAnimTimer;
    const float PunchAnimDuration = 0.3f;

    public override void OnNetworkSpawn()
    {
        networkPlayer = GetComponent<NetworkPlayer>();
        if (IsServer)
        {
            health.Value = maxHealth;
            isDead.Value = false;
        }
    }

    void Update()
    {
        if (!IsSpawned) return;

        if (IsOwner)
        {
            HandlePunchInput();
        }

        // Yumruk animasyon timer
        if (punchAnimTimer > 0f)
            punchAnimTimer -= Time.deltaTime;

        // Sunucu: ölü oyuncuyu yeniden canlandır
        if (IsServer && isDead.Value)
        {
            if (Time.time - deathTime >= respawnDelay)
                Respawn();
        }
    }

    void HandlePunchInput()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (kb == null || mouse == null) return;

        // Sol tık + F tuşu basılı = yumruk (normal sol tık tutma için)
        // veya sadece F tuşu: yumruk modu açıp sol tıkla vur
        bool wantPunch = mouse.leftButton.wasPressedThisFrame && kb.fKey.isPressed;

        if (wantPunch && Time.time - lastPunchTime >= punchCooldown && !isDead.Value)
        {
            lastPunchTime = Time.time;
            punchAnimTimer = PunchAnimDuration;
            PunchServerRpc();
        }
    }

    [Rpc(SendTo.Server)]
    void PunchServerRpc(RpcParams rpcParams = default)
    {
        if (isDead.Value) return;
        if (Time.time - lastPunchTime < punchCooldown * 0.8f) return;
        lastPunchTime = Time.time;

        // Yumruk animasyonu tetikle
        isPunching.Value = true;
        // Kısa süre sonra sıfırla
        Invoke(nameof(ResetPunch), PunchAnimDuration);

        PunchAnimClientRpc();

        // Yumruk menzilindeki oyuncuları bul
        var head = networkPlayer.head;
        if (head == null) return;

        Vector3 punchOrigin = head.position;
        Vector3 punchDir = head.forward;

        // Tüm oyuncuları kontrol et
        foreach (var player in FindObjectsByType<PlayerCombat>(FindObjectsSortMode.None))
        {
            if (player == this) continue;
            if (player.isDead.Value) continue;

            Vector3 toTarget = player.transform.position + Vector3.up * 1.2f - punchOrigin;
            float dist = toTarget.magnitude;

            if (dist > punchRange) continue;

            // Bakış yönüne yakın mı kontrol et (90 derece konik alan)
            float dot = Vector3.Dot(punchDir, toTarget.normalized);
            if (dot < 0.3f) continue;

            // Hasar ver
            player.TakeDamage(punchDamage, transform.position);
        }
    }

    void ResetPunch()
    {
        if (IsServer) isPunching.Value = false;
    }

    [Rpc(SendTo.Everyone)]
    void PunchAnimClientRpc()
    {
        punchAnimTimer = PunchAnimDuration;
    }

    void TakeDamage(float damage, Vector3 attackerPos)
    {
        if (!IsServer) return;

        health.Value = Mathf.Max(0f, health.Value - damage);

        // Hasar bildirimi
        DamageFlashClientRpc();

        if (health.Value <= 0f)
        {
            isDead.Value = true;
            deathTime = Time.time;
        }
    }

    [Rpc(SendTo.Everyone)]
    void DamageFlashClientRpc()
    {
        // Hasar aldığında kırmızı flash
        if (networkPlayer != null && networkPlayer.tintRenderers != null)
        {
            foreach (var r in networkPlayer.tintRenderers)
            {
                if (r != null) StartCoroutine(FlashRed(r));
            }
        }
    }

    System.Collections.IEnumerator FlashRed(Renderer rend)
    {
        Color original = rend.material.color;
        rend.material.color = Color.red;
        yield return new WaitForSeconds(0.15f);
        rend.material.color = original;
    }

    void Respawn()
    {
        if (!IsServer) return;

        health.Value = maxHealth;
        isDead.Value = false;

        // Rastgele pozisyonda yeniden doğ
        float x = ((int)(OwnerClientId % 4) - 1.5f) * 1.5f;
        transform.position = new Vector3(x, 0f, -3f);

        RespawnClientRpc();
    }

    [Rpc(SendTo.Owner)]
    void RespawnClientRpc()
    {
        float x = ((int)(OwnerClientId % 4) - 1.5f) * 1.5f;
        transform.position = new Vector3(x, 0f, -3f);
    }

    /// <summary>
    /// Yumruk animasyonu sırasında sağ elin pozisyonunu öne uzat.
    /// NetworkPlayer tarafından çağrılır.
    /// </summary>
    public bool IsPunchAnimating => punchAnimTimer > 0f;
    public float PunchAnimProgress => Mathf.Clamp01(punchAnimTimer / PunchAnimDuration);
    public bool Dead => isDead.Value;

    // ---------- Can barı ve GUI ----------

    static void InitGUIStyles()
    {
        if (guiStylesInit) return;
        guiStylesInit = true;

        healthBgStyle = new GUIStyle();
        healthBgStyle.normal.background = MakeTexStatic(2, 2, new Color(0.15f, 0.15f, 0.15f, 0.85f));

        healthFillStyle = new GUIStyle();
        // fill rengi OnGUI'de dinamik ayarlanır

        healthTextStyle = new GUIStyle();
        healthTextStyle.fontSize = 11;
        healthTextStyle.fontStyle = FontStyle.Bold;
        healthTextStyle.normal.textColor = Color.white;
        healthTextStyle.alignment = TextAnchor.MiddleCenter;

        nameStyle = new GUIStyle();
        nameStyle.fontSize = 12;
        nameStyle.normal.textColor = new Color(1f, 1f, 1f, 0.9f);
        nameStyle.alignment = TextAnchor.MiddleCenter;
    }

    static Texture2D MakeTexStatic(int w, int h, Color col)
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
        if (!IsSpawned) return;

        InitGUIStyles();

        // Kendi can barımızı ekranın üstüne çiz
        if (IsOwner)
        {
            DrawOwnHealthBar();
            DrawCombatHint();
        }

        // Diğer oyuncuların can barını 3D dünyadan 2D ekrana yansıt
        if (!IsOwner)
        {
            DrawWorldHealthBar();
        }
    }

    void DrawOwnHealthBar()
    {
        float barWidth = 250;
        float barHeight = 20;
        float x = (Screen.width - barWidth) / 2f;
        float y = 20;

        // Arkaplan
        GUI.Box(new Rect(x - 2, y - 2, barWidth + 4, barHeight + 4), GUIContent.none, healthBgStyle);

        // Can doluluk
        float ratio = health.Value / maxHealth;
        Color fillColor = Color.Lerp(new Color(0.9f, 0.2f, 0.1f), new Color(0.2f, 0.9f, 0.3f), ratio);
        var fillTex = MakeTexStatic(2, 2, fillColor);
        GUI.DrawTexture(new Rect(x, y, barWidth * ratio, barHeight), fillTex);

        // Can yazısı
        string hpText = isDead.Value ? "💀 ÖLDÜN!" : Mathf.CeilToInt(health.Value) + " / " + (int)maxHealth;
        GUI.Label(new Rect(x, y, barWidth, barHeight), hpText, healthTextStyle);

        // Ölüyse yeniden doğma sayacı
        if (isDead.Value)
        {
            float remaining = Mathf.Max(0f, respawnDelay - (Time.time - deathTime));
            var deadStyle = new GUIStyle(healthTextStyle);
            deadStyle.fontSize = 24;
            deadStyle.normal.textColor = new Color(1f, 0.3f, 0.3f);
            GUI.Label(new Rect(0, Screen.height / 2f - 30, Screen.width, 60),
                "💀 Yeniden doğma: " + remaining.ToString("F1") + "s", deadStyle);
        }
    }

    void DrawWorldHealthBar()
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        // Kafanın üstünde can barı göster
        Vector3 worldPos = transform.position + Vector3.up * 2.3f;
        Vector3 screenPos = cam.WorldToScreenPoint(worldPos);

        // Kameranın arkasındaysa gösterme
        if (screenPos.z < 0) return;

        // Çok uzaktaysa gösterme
        float dist = Vector3.Distance(cam.transform.position, transform.position);
        if (dist > 15f) return;

        float barWidth = 80;
        float barHeight = 10;
        float x = screenPos.x - barWidth / 2f;
        float y = Screen.height - screenPos.y - barHeight / 2f;

        // Arkaplan
        GUI.Box(new Rect(x - 1, y - 1, barWidth + 2, barHeight + 2), GUIContent.none, healthBgStyle);

        // Can doluluk
        float ratio = health.Value / maxHealth;
        Color fillColor = Color.Lerp(new Color(0.9f, 0.2f, 0.1f), new Color(0.2f, 0.9f, 0.3f), ratio);
        GUI.DrawTexture(new Rect(x, y, barWidth * ratio, barHeight), MakeTexStatic(2, 2, fillColor));

        // İsim
        if (!isDead.Value)
        {
            GUI.Label(new Rect(x, y - 18, barWidth, 16),
                "Oyuncu " + (OwnerClientId + 1), nameStyle);
        }
        else
        {
            var deadNameStyle = new GUIStyle(nameStyle);
            deadNameStyle.normal.textColor = new Color(1f, 0.3f, 0.3f);
            GUI.Label(new Rect(x, y - 18, barWidth, 16), "💀", deadNameStyle);
        }
    }

    void DrawCombatHint()
    {
        // Sağ alt köşede kontrol ipucu
        var hintStyle = new GUIStyle(GUI.skin.label);
        hintStyle.fontSize = 13;
        hintStyle.normal.textColor = new Color(1f, 0.85f, 0.4f, 0.8f);
        hintStyle.alignment = TextAnchor.LowerRight;

        string hint = "F + Sol Tık = Yumruk 👊";
        GUI.Label(new Rect(Screen.width - 230, Screen.height - 70, 210, 25), hint, hintStyle);
    }
}
