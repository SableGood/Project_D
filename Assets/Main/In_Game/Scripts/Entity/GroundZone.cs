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
    // v203 도트 그림 (TechFx): 끈끈이·껌 웅덩이 + 기포, 바나나 껍질(밟히면 튀어 오름), 불꽃, 연기 덩어리
    private float nextFx, nextDecal, puddleYaw;
    private int puddle;
    private readonly List<int> peels = new List<int>();
    private static MaterialPropertyBlock mpb;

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
            if (mpb == null) mpb = new MaterialPropertyBlock();   // v203 매 프레임 새로 만들지 않음
            mpb.SetColor("_Color", c); disc.SetPropertyBlock(mpb);
            float s = radius * 2f * (kind == Kind.Smoke ? 0.9f + 0.15f * k : 1f);
            disc.transform.localScale = new Vector3(s, s, 1f);
        }
        ZoneFx(now);
        if (now < nextTick) return;
        nextTick = now + 0.25f;
        Tick();
    }

    private void ZoneFx(float now)
    {
        if (!TechFx.Enabled) return;
        // 웅덩이: 장판 시간이 늘어나면(같은 자리에 또 맞음) 다시 깖
        if ((kind == Kind.Sticky || kind == Kind.Gum) && now >= nextDecal)
        {
            nextDecal = now + 0.5f;
            if (puddle == 0 || !TechFx.TryPos(puddle, out _))
                puddle = TechFx.Decal("puddle", transform.position + Vector3.up * 0.05f, radius * 2.1f, kind == Kind.Sticky ? TechFx.Goo : TechFx.Gum,
                    Mathf.Max(0.3f, until - now), puddleYaw);
        }
        if (now < nextFx || !TechFx.Ambient(transform.position, 0.6f)) return;
        Vector2 o = Random.insideUnitCircle * radius * 0.8f;
        Vector3 p = transform.position + new Vector3(o.x, 0.05f, o.y);
        switch (kind)
        {
            case Kind.Fire: nextFx = now + 0.12f; TechFx.Flame(p, Random.Range(0.45f, 0.7f), Vector3.up * Random.Range(0.3f, 0.7f)); break;
            case Kind.Smoke:
                nextFx = now + 0.28f;
                TechFx.Puff(p + Vector3.up * 0.4f, radius * Random.Range(0.7f, 1f), new Color(0.86f, 0.87f, 0.88f, 0.85f),
                    Vector3.up * Random.Range(0.2f, 0.5f) + new Vector3(o.x, 0f, o.y) * 0.15f, 0.55f);
                break;
            case Kind.Sticky: nextFx = now + 0.45f; TechFx.Pop(p + Vector3.up * 0.1f, Random.Range(0.35f, 0.5f), TechFx.Goo, Vector3.up * 0.3f); break;
            case Kind.Gum: nextFx = now + 0.6f; TechFx.Pop(p + Vector3.up * 0.15f, Random.Range(0.5f, 0.8f), TechFx.Gum, Vector3.up * 0.25f); break;
            default: nextFx = now + 999f; break;
        }
    }

    // 바나나: 밟힌 껍질(가장 가까운 것)이 빙글빙글 튀어 오름. 껍질이 다 떨어졌으면 발밑에서
    private void SlipFx(Vector3 at)
    {
        if (!TechFx.Enabled) return;
        int best = -1; float bd = float.MaxValue; Vector3 bp = at;
        for (int i = 0; i < peels.Count; i++)
            if (TechFx.TryPos(peels[i], out Vector3 pp)) { float d = (pp - at).sqrMagnitude; if (d < bd) { bd = d; best = i; bp = pp; } }
        if (best >= 0) { TechFx.Kill(peels[best]); peels.RemoveAt(best); }
        else bp = new Vector3(at.x, transform.position.y, at.z);
        TechFx.Toss("peel", bp + Vector3.up * 0.2f, new Vector3(Random.Range(-1.5f, 1.5f), 6f, Random.Range(-1.5f, 1.5f)), 0.42f, Color.white, 1.1f,
            Random.Range(-900f, 900f), transform.position.y, 0.3f);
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
                SlipFx(h.transform.position);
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

        // v203 원판은 범위 표시만 (옅게), 모양은 TechFx 도트 그림이 맡음
        if (TechFx.Enabled)
        {
            float mul = kind == Kind.Sticky || kind == Kind.Gum ? 0.35f : kind == Kind.Smoke ? 0.45f : kind == Kind.Fire ? 0.6f : 0.4f;
            color.a *= mul;
        }
        puddleYaw = Random.Range(0f, 360f);
        // 바나나 껍질: 가운데에서 사방으로 튀어 나가 바닥에 눕고, 밟히면 튀어 오름
        if (kind == Kind.Banana && TechFx.Enabled)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 o = Random.insideUnitCircle * radius * 0.75f;
                Vector3 v = new Vector3(o.x, 0f, o.y) * 2.2f + Vector3.up * Random.Range(3f, 4.5f);
                int id = TechFx.Sprite("peel", transform.position + Vector3.up * 0.5f, 0.42f).Vel(v).Grav(14f).Spin(Random.Range(-400f, 400f))
                    .Stick(transform.position.y).Life(Mathf.Max(0.5f, until - Time.time)).Fade(0f, 0.12f).Go();
                if (id != 0) peels.Add(id);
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
