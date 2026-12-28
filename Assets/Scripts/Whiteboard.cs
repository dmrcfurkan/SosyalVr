using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Çizgi noktası. Ağ üzerinden herkese gönderilir.
/// pen: (oyuncu no * 2 + el no), böylece aynı anda çizen iki kişinin çizgileri karışmaz.
/// </summary>
public struct StrokePoint : INetworkSerializable, IEquatable<StrokePoint>
{
    public float u;
    public float v;
    public byte pen;
    public bool start;   // yeni bir çizginin ilk noktası mı

    public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
    {
        s.SerializeValue(ref u);
        s.SerializeValue(ref v);
        s.SerializeValue(ref pen);
        s.SerializeValue(ref start);
    }

    public bool Equals(StrokePoint o)
    {
        return u == o.u && v == o.v && pen == o.pen && start == o.start;
    }
}

/// <summary>
/// Ortak beyaz tahta. Sunucu oyuncuların el konumundan çizgi noktalarını toplar,
/// her bilgisayar bu noktalarla kendi dokusuna çizer.
/// Geç katılan oyuncu mevcut çizimi de görür (liste katılınca senkronize edilir).
/// </summary>
public class Whiteboard : NetworkBehaviour
{
    [Header("Referans (menü komutu atar)")]
    public Renderer surface;

    [Header("Ayarlar")]
    public Vector2 boardSize = new Vector2(4.8f, 2.0f);   // metre
    public int texWidth = 1152;
    public int texHeight = 480;
    public int brushRadius = 3;
    public int maxPoints = 6000;
    public float touchDistance = 0.12f;      // yüzeye bu kadar yaklaşınca çizer
    public float minPointSpacing = 0.012f;   // metre

    NetworkList<StrokePoint> points;

    Texture2D tex;
    Color32[] buf;
    bool dirty;

    readonly Vector2Int[] prevPix = new Vector2Int[256];
    readonly bool[] hasPrev = new bool[256];

    // Sadece sunucuda
    readonly Dictionary<int, Vector2> lastUv = new Dictionary<int, Vector2>();

    void Awake()
    {
        points = new NetworkList<StrokePoint>();
    }

    public override void OnNetworkSpawn()
    {
        tex = new Texture2D(texWidth, texHeight, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        buf = new Color32[texWidth * texHeight];
        FillWhite();

        if (surface != null) surface.material.mainTexture = tex;

        // Katılmadan önce çizilmiş olanları çiz
        for (int i = 0; i < points.Count; i++) DrawPoint(points[i]);
        Flush();

        points.OnListChanged += OnPointsChanged;
    }

    public override void OnNetworkDespawn()
    {
        if (points != null) points.OnListChanged -= OnPointsChanged;
    }

    public override void OnDestroy()
    {
        if (points != null) points.Dispose();
        base.OnDestroy();
    }

    void Update()
    {
        if (dirty) Flush();
    }

    // ---------- Sunucu tarafı ----------

    /// <summary>NetworkPlayer her fizik adımında çağırır.</summary>
    public void ServerHand(int key, bool drawing, Vector3 worldPos)
    {
        if (!IsServer) return;

        if (!drawing || !WorldToUv(worldPos, out Vector2 uv))
        {
            lastUv.Remove(key);   // kalemi kaldırdı
            return;
        }

        if (points.Count >= maxPoints) return;

        bool start = true;
        if (lastUv.TryGetValue(key, out Vector2 prev))
        {
            float dx = (uv.x - prev.x) * boardSize.x;
            float dy = (uv.y - prev.y) * boardSize.y;
            if (Mathf.Sqrt(dx * dx + dy * dy) < minPointSpacing) return;
            start = false;
        }

        lastUv[key] = uv;
        points.Add(new StrokePoint { u = uv.x, v = uv.y, pen = (byte)key, start = start });
    }

    public void ServerClear()
    {
        if (!IsServer) return;
        points.Clear();
        lastUv.Clear();
    }

    bool WorldToUv(Vector3 worldPos, out Vector2 uv)
    {
        uv = default;
        Vector3 local = worldPos - transform.position;

        // Yüzeye yeterince yakın (ya da içinden geçmiş) mi?
        if (local.z < -touchDistance) return false;
        if (Mathf.Abs(local.x) > boardSize.x * 0.5f) return false;
        if (Mathf.Abs(local.y) > boardSize.y * 0.5f) return false;

        uv = new Vector2(local.x / boardSize.x + 0.5f, local.y / boardSize.y + 0.5f);
        return true;
    }

    // ---------- Tüm bilgisayarlarda: çizim ----------

    void OnPointsChanged(NetworkListEvent<StrokePoint> e)
    {
        switch (e.Type)
        {
            case NetworkListEvent<StrokePoint>.EventType.Add:
                DrawPoint(e.Value);
                break;
            case NetworkListEvent<StrokePoint>.EventType.Clear:
                FillWhite();
                Array.Clear(hasPrev, 0, hasPrev.Length);
                dirty = true;
                break;
        }
    }

    void DrawPoint(StrokePoint p)
    {
        int px = Mathf.RoundToInt(p.u * (texWidth - 1));
        int py = Mathf.RoundToInt(p.v * (texHeight - 1));
        Color32 c = Color.HSVToRGB(((p.pen >> 1) * 0.27f) % 1f, 0.9f, 0.85f);

        var cur = new Vector2Int(px, py);
        if (!p.start && hasPrev[p.pen]) DrawLine(prevPix[p.pen], cur, c);
        else Stamp(px, py, c);

        prevPix[p.pen] = cur;
        hasPrev[p.pen] = true;
        dirty = true;
    }

    void DrawLine(Vector2Int a, Vector2Int b, Color32 c)
    {
        int steps = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
        if (steps == 0)
        {
            Stamp(b.x, b.y, c);
            return;
        }
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            Stamp(Mathf.RoundToInt(Mathf.Lerp(a.x, b.x, t)),
                  Mathf.RoundToInt(Mathf.Lerp(a.y, b.y, t)), c);
        }
    }

    void Stamp(int cx, int cy, Color32 c)
    {
        int r = brushRadius;
        for (int dy = -r; dy <= r; dy++)
        {
            for (int dx = -r; dx <= r; dx++)
            {
                if (dx * dx + dy * dy > r * r) continue;
                int x = cx + dx;
                int y = cy + dy;
                if (x < 0 || y < 0 || x >= texWidth || y >= texHeight) continue;
                buf[y * texWidth + x] = c;
            }
        }
    }

    void FillWhite()
    {
        var white = new Color32(255, 255, 255, 255);
        for (int i = 0; i < buf.Length; i++) buf[i] = white;
    }

    void Flush()
    {
        tex.SetPixels32(buf);
        tex.Apply(false);
        dirty = false;
    }
}