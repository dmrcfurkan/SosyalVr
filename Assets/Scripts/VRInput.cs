using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// VR gözlük ve kontrolcülerden veri okuyan küçük yardımcı.
/// XR Interaction Toolkit gerektirmez, sadece XR Plugin Management + OpenXR yeterli.
/// </summary>
public static class VRInput
{
    const float PressThreshold = 0.6f;

    static readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();

    /// <summary>PC'de VR simülasyonu açık mı (V tuşu). Gerçek gözlük varken kullanılmaz.</summary>
    public static bool Simulated;

    /// <summary>Gözlük takılı ve XR çalışıyorsa ya da simülasyon açıksa true. Değilse PC modu.</summary>
    public static bool IsActive
    {
        get { return Simulated || XRSettings.isDeviceActive; }
    }

    /// <summary>Konumları zemine göre ölçsün (kafa yüksekliği gerçek boyunuz olur).</summary>
    public static void EnsureFloorOrigin()
    {
        SubsystemManager.GetSubsystems(subsystems);
        foreach (var s in subsystems)
            s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
    }

    public static bool TryGetPose(XRNode node, out Vector3 position, out Quaternion rotation)
    {
        if (Simulated) return VRSimulator.TryGetPose(node, out position, out rotation);

        position = Vector3.zero;
        rotation = Quaternion.identity;

        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid) return false;

        if (node == XRNode.Head
            && device.TryGetFeatureValue(CommonUsages.centerEyePosition, out position)
            && device.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rotation))
        {
            return true;
        }

        bool hasPos = device.TryGetFeatureValue(CommonUsages.devicePosition, out position);
        bool hasRot = device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        return hasPos && hasRot;
    }

    public static Vector2 Stick(XRNode node)
    {
        if (Simulated) return VRSimulator.Stick(node);

        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (device.isValid && device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 v))
            return v;
        return Vector2.zero;
    }

    public static bool Button(XRNode node, InputFeatureUsage<bool> usage)
    {
        if (Simulated) return VRSimulator.Button(node, usage);

        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        return device.isValid && device.TryGetFeatureValue(usage, out bool pressed) && pressed;
    }

    /// <summary>Tutma: kavrama (grip) ya da tetik yeterince basılıysa.</summary>
    public static bool Grab(XRNode node)
    {
        if (Simulated) return VRSimulator.Grab(node);

        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (!device.isValid) return false;

        if (device.TryGetFeatureValue(CommonUsages.grip, out float grip) && grip > PressThreshold) return true;
        if (device.TryGetFeatureValue(CommonUsages.trigger, out float trigger) && trigger > PressThreshold) return true;
        return false;
    }
}