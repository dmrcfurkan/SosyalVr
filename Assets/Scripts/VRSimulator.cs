using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Gözlük yokken PC'de VR'ı taklit eder: sanal bir gözlük ve iki kontrolcü üretir.
/// Oyun, gerçek gözlükle birebir aynı VR kod yolunu kullanır; sadece veriler
/// klavye ve fareden gelir.
///
/// V: VR simülasyonunu aç/kapat
/// Fare: başı çevir
/// Sol Shift + fare: sol kontrolcüyü oynat   |   Boşluk + fare: sağ kontrolcüyü oynat
/// Fare tekerleği (Shift/Boşluk basılıyken): kontrolcüyü ileri/geri
/// Sol tık / sağ tık: sol / sağ kontrolcüde kavrama
/// WASD: sol joystick (yürüme)   |   Q / E: sağ joystick (kademeli dönüş)
/// F: yumruk savurma   |   C: tahtayı sil (sağ B tuşu)
/// </summary>
public static class VRSimulator
{
    const float EyeHeight = 1.6f;
    const float JabDuration = 0.3f;

    static float yaw;
    static float pitch;

    // Kontrolcülerin kafaya göre konumu (sadece sağa/sola dönüşe bağlı, bakış yukarı-aşağı etkilemez)
    static Vector3 leftOffset = new Vector3(-0.25f, -0.35f, 0.35f);
    static Vector3 rightOffset = new Vector3(0.25f, -0.35f, 0.35f);

    static bool leftGrip;
    static bool rightGrip;
    static bool clearKey;
    static Vector2 leftStick;
    static Vector2 rightStick;

    static float jabTime;
    static float jabCooldown;
    static bool jabRight;

    /// <summary>Her karede bir kez çağrılır, klavye ve fareyi okur.</summary>
    public static void Tick(float dt, bool cursorLocked)
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (kb == null || mouse == null) return;

        Vector2 delta = cursorLocked ? mouse.delta.ReadValue() : Vector2.zero;
        float scroll = cursorLocked ? mouse.scroll.ReadValue().y : 0f;

        bool leftMode = cursorLocked && kb.leftShiftKey.isPressed;
        bool rightMode = cursorLocked && kb.spaceKey.isPressed;

        if (leftMode) leftOffset = MoveHand(leftOffset, delta, scroll);
        if (rightMode) rightOffset = MoveHand(rightOffset, delta, scroll);

        // Hiçbir kontrolcü seçili değilken fare başı çevirir
        if (!leftMode && !rightMode)
        {
            yaw += delta.x * 0.12f;
            pitch = Mathf.Clamp(pitch - delta.y * 0.12f, -80f, 80f);
        }

        // Yumruk savurma: elin hızla ileri gidip dönmesi, gerçek VR'daki sallama gibi algılanır
        jabCooldown -= dt;
        if (jabTime > 0f) jabTime -= dt;
        if (cursorLocked && kb.fKey.wasPressedThisFrame && jabTime <= 0f && jabCooldown <= 0f)
        {
            jabTime = JabDuration;
            jabCooldown = 0.5f;
            jabRight = !jabRight;
        }

        leftGrip = cursorLocked && mouse.leftButton.isPressed;
        rightGrip = cursorLocked && mouse.rightButton.isPressed;
        clearKey = cursorLocked && kb.cKey.isPressed;

        Vector2 move = Vector2.zero;
        if (kb.wKey.isPressed) move.y += 1f;
        if (kb.sKey.isPressed) move.y -= 1f;
        if (kb.dKey.isPressed) move.x += 1f;
        if (kb.aKey.isPressed) move.x -= 1f;
        leftStick = Vector2.ClampMagnitude(move, 1f);

        rightStick = new Vector2((kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f), 0f);
    }

    static Vector3 MoveHand(Vector3 offset, Vector2 delta, float scroll)
    {
        offset.x = Mathf.Clamp(offset.x + delta.x * 0.0025f, -0.8f, 0.8f);
        offset.y = Mathf.Clamp(offset.y + delta.y * 0.0025f, -0.8f, 0.5f);
        offset.z = Mathf.Clamp(offset.z + scroll * 0.0008f, 0.1f, 1.1f);
        return offset;
    }

    static Vector3 HandOffset(bool right)
    {
        Vector3 o = right ? rightOffset : leftOffset;
        if (jabTime > 0f && jabRight == right)
        {
            float progress = 1f - jabTime / JabDuration;
            o.z += Mathf.Sin(progress * Mathf.PI) * 0.8f;
        }
        return o;
    }

    // ---------- VRInput'un çağırdığı "sahte cihaz" verileri ----------

    public static bool TryGetPose(XRNode node, out Vector3 position, out Quaternion rotation)
    {
        Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
        Vector3 head = new Vector3(0f, EyeHeight, 0f);

        switch (node)
        {
            case XRNode.Head:
                position = head;
                rotation = Quaternion.Euler(pitch, yaw, 0f);
                return true;
            case XRNode.LeftHand:
                position = head + yawRot * HandOffset(false);
                rotation = yawRot;
                return true;
            case XRNode.RightHand:
                position = head + yawRot * HandOffset(true);
                rotation = yawRot;
                return true;
        }

        position = Vector3.zero;
        rotation = Quaternion.identity;
        return false;
    }

    public static Vector2 Stick(XRNode node)
    {
        if (node == XRNode.LeftHand) return leftStick;
        if (node == XRNode.RightHand) return rightStick;
        return Vector2.zero;
    }

    public static bool Grab(XRNode node)
    {
        if (node == XRNode.LeftHand) return leftGrip;
        if (node == XRNode.RightHand) return rightGrip;
        return false;
    }

    public static bool Button(XRNode node, InputFeatureUsage<bool> usage)
    {
        // Sağ B tuşu = tahtayı sil. Mikrofon (M) zaten VoiceChat tarafından yönetiliyor.
        return node == XRNode.RightHand
               && usage.name == CommonUsages.secondaryButton.name
               && clearKey;
    }
}