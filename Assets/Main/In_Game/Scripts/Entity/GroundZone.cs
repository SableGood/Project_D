using System.Collections.Generic;
using UnityEngine;

// v200 바닥 장판 (포탑 테크 트리): 화염·끈끈이·껌·연막·바나나 껍질
//  - 범위 안 몹에게 0.25초마다 효과. 시간이 지나면 흐려지며 사라짐
//  - 연막: 안에 있는 몹이 주는 피해를 줄임 (TurretTech가 피격 알림에서 되돌려 채움)
//  - 바나나: 처음 밟은 몹이 미끄러져 넘어짐 (기절, 장판마다 한 번)
//  - 껌: 몹은 거의 못 움직이고, 플레이어(코옵 동료 포함)도 밟으면 느려짐 (익살)
public class GroundZone : MonoBehaviour
{
    public enum Kind { Fire, Sticky, Gum, Smoke, Banana }

    public static readonly List<GroundZone> Live = new List<GroundZone>();
    public Kind kind;
    public float radius = 2f, dps, mobSlow, playerSlow, tripStun, damageCut;
    public Transform owner;
    private float until, born, nextTick;
    private Color color;
    private MeshRenderer disc;
    private readonly HashSet<Health> tripped = new HashSet<Health>();
    private readonly List<GameObject> decor = new List<GameObject>();
    private static readonly Collider[] buf = new Collider[64];
    private static Mesh discMesh;
    private static Material discMat;

    public static GroundZone Spawn(Kind kind, Vector3 pos, float radius, float duration, Transform owner)
    {
        // 같은 자리 같은 종류가 겹치면 새로 만들지 않고 늘림 (빠른 연사로 장판이 쌓이지 않게)
        foreach (GroundZone z in Live)
            if (z != null && z.kind == kind && (z.transform.position - pos).sqrMagnitude < radius * radius * 0.36f)
            { z.until = Mathf.Max(z.until, Time.time + duration); return z; }
        if (Live.Count >= 40) return null;
        var go = new GameObject("GroundZone_" + kind);
        go.layer = 2; // Ignore Raycast
        go.transform.position = pos;
        GroundZone g = go.AddComponent<GroundZone>();
        g.kind = kind; g.radius = radius; g.owner = owner;
        g.born = Time.time; g.until = Time.time + duration;
        g.color = ColorOf(kind);
        g.BuildVisual();
        return g;
    }

    public static Color ColorOf(Kind k)
    {
        switch (k)
        {
            case Kind.Fire: return new Color(1f, 0.45f, 0.12f, 0.42f);
            case Kind.Sticky: return new Color(0.45f, 0.95f, 0.35f, 0.38f);
            case Kind.Gum: return new Color(1f, 0.5f, 0.78f, 0.5f);
            case Kind.Smoke: return new Color(0.78f, 0.8f, 0.82f, 0.5f);
            default: return new Color(1f, 0.9f, 0.25f, 0.28f);
        }
    }

    // 피해를 주는 몹이 연막 안에 있으면 줄일 비율 (0~0.9)
    public static float DamageCutAt(Vector3 p)
    {
        float best = 0f;
        foreach (GroundZone z in Live)
        {
            if (z == null || z.damageCut <= 0f) continue;
            Vector3 d = p - z.transform.position; d.y = 0f;
            if (d.sqrMagnitude <= z.radius * z.radius) best = Mathf.Max(best, z.damageCut);
        }
        return Mathf.Clamp(best, 0f, 0.9f);
    }

    void OnEnable() { Live.Add(this); }
    void OnDisable() { Live.Remove(this); }
    void OnDestroy() { foreach (GameObject g in decor) if (g != null) Destroy(g); }

    void Update()
    {
        float now = Time.time;
        if (now >= until) { Destroy(gameObject); return; }
        // 흐려짐·살짝 커짐
        float life = until - born, k = Mathf.Clamp01((now - born) / Mathf.Max(0.01f, life));
        float fade = Mathf.Clamp01((until - now) / 0.6f);
        if (disc != null)
        {
            Color c = color; c.a *= fade * (kind == Kind.Smoke ? 0.8f + 0.2f * Mathf.Sin(now * 3f) : 1f);
            var mpb = new MaterialPropertyBlock(); mpb.SetColor("_Color", c); disc.SetPropertyBlock(mpb);
            float s = radius * 2f * (kind == Kind.Smoke ? 0.9f + 0.15f * k : 1f);
            disc.transform.localScale = new Vector3(s, s, 1f);
        }
        if (now < nextTick) return;
        nextTick = now + 0.25f;
        Tick();
    }

    private void Tick()
    {
        Vector3 c = transform.position;
        int mobMask = LayerMask.GetMask("Mob");
        int n = Physics.OverlapSphereNonAlloc(c, radius, buf, mobMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Health h = buf[i] != null ? buf[i].GetComponentInParent<Health>() : null;
            if (h == null || h.IsDead) continue;
            if (dps > 0f) StatusEffects.Apply(h, StatusType.Burn, dps, 1.0f);
            if (mobSlow > 0f) MobAI.TryApplySlow(h, mobSlow, 0.5f);
            if (tripStun > 0f && tripped.Add(h))
            {
                StatusEffects.Apply(h, StatusType.Stun, 0f, tripStun);
                HitEffects.Spark(h.transform.position + Vector3.up * 0.6f, Vector3.up * 2f, new Color(1f, 0.92f, 0.3f), 0.18f, 0.35f, 6f);
            }
        }
        if (playerSlow > 0f && GameManager.Instance != null && GameManager.Instance.playerTransform != null)
        {
            Transform p = GameManager.Instance.playerTransform;
            Vector3 d = p.position - c; d.y = 0f;
            if (d.sqrMagnitude <= radius * radius && p.TryGetComponent(out PlayerController pc))
            {
                pc.ZoneSlowMul = Mathf.Clamp01(1f - playerSlow); pc.ZoneSlowUntil = Time.time + 0.35f;
            }
        }
    }

    // ---- 그림: 바닥 원판 + 종류별 장식 (바나나 껍질·껌 덩어리) ----
    private void BuildVisual()
    {
        if (discMesh == null) discMesh = MakeDisc(20);
        if (discMat == null) discMat = new Material(Shader.Find("Sprites/Default")) { name = "GroundZone" };
        var go = new GameObject("Disc");
        go.layer = 2;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = Vector3.up * 0.06f;
        go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = discMesh;
        disc = go.AddComponent<MeshRenderer>();
        disc.sharedMaterial = discMat;
        disc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        disc.receiveShadows = false;

        if (kind == Kind.Banana || kind == Kind.Gum)
        {
            int count = kind == Kind.Banana ? 4 : 3;
            for (int i = 0; i < count; i++)
            {
                GameObject b = GameObject.CreatePrimitive(kind == Kind.Banana ? PrimitiveType.Cube : PrimitiveType.Sphere);
                Destroy(b.GetComponent<Collider>());
                b.layer = 2;
                b.transform.SetParent(transform, false);
                Vector2 o = Random.insideUnitCircle * radius * 0.7f;
                b.transform.localPosition = new Vector3(o.x, 0.08f, o.y);
                b.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                b.transform.localScale = kind == Kind.Banana ? new Vector3(0.36f, 0.05f, 0.12f) : new Vector3(0.3f, 0.12f, 0.3f);
                Renderer r = b.GetComponent<Renderer>();
                r.sharedMaterial = discMat;
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_Color", kind == Kind.Banana ? new Color(1f, 0.88f, 0.2f, 1f) : new Color(1f, 0.55f, 0.8f, 1f));
                r.SetPropertyBlock(mpb);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                decor.Add(b);
            }
        }
    }

    private static Mesh MakeDisc(int seg)
    {
        var v = new Vector3[seg + 1]; var t = new int[seg * 3]; var uv = new Vector2[seg + 1]; var col = new Color[seg + 1];
        v[0] = Vector3.zero; uv[0] = new Vector2(0.5f, 0.5f); col[0] = Color.white;
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            v[i + 1] = new Vector3(Mathf.Cos(a) * 0.5f, Mathf.Sin(a) * 0.5f, 0f);
            uv[i + 1] = new Vector2(0.5f + Mathf.Cos(a) * 0.5f, 0.5f + Mathf.Sin(a) * 0.5f);
            col[i + 1] = new Color(1f, 1f, 1f, 0.55f);   // 가장자리는 옅게
            t[i * 3] = 0; t[i * 3 + 1] = 1 + (i + 1) % seg; t[i * 3 + 2] = 1 + i;
        }
        var m = new Mesh { name = "GroundZoneDisc", vertices = v, triangles = t, uv = uv, colors = col };
        m.RecalculateBounds();
        return m;
    }
}
