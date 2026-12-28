using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Tutulabilir ortak nesne. Fizik sadece sunucuda (host) çalışır,
/// konum diğer oyunculara NetworkTransform ile gönderilir.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Grabbable : NetworkBehaviour
{
    Rigidbody body;
    Vector3 startPos;
    Quaternion startRot;

    /// <summary>Sadece sunucuda anlamlıdır.</summary>
    public bool IsHeld { get; private set; }

    void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    public override void OnNetworkSpawn()
    {
        startPos = transform.position;
        startRot = transform.rotation;
    }

    void FixedUpdate()
    {
        // Odanın dışına düşen nesneyi başlangıç yerine geri koy
        if (IsSpawned && IsServer && !IsHeld && transform.position.y < -3f)
            ResetToStart();
    }

    // ---------- Sadece sunucudan çağrılır ----------

    public void ServerGrab()
    {
        IsHeld = true;
        body.isKinematic = true;
    }

    public void ServerMove(Vector3 pos, Quaternion rot)
    {
        body.MovePosition(Vector3.Lerp(body.position, pos, 0.6f));
        body.MoveRotation(Quaternion.Slerp(body.rotation, rot, 0.6f));
    }

    public void ServerRelease(Vector3 velocity)
    {
        IsHeld = false;
        body.isKinematic = false;
        body.linearVelocity = velocity;
        body.angularVelocity = Random.insideUnitSphere * 2f;
    }

    void ResetToStart()
    {
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = startPos;
        body.rotation = startRot;
        transform.SetPositionAndRotation(startPos, startRot);
    }
}