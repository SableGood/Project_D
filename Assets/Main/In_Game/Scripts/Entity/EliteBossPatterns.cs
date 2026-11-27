using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

// v192 엘리트·보스 패턴 (기본 추적·공격 위에 '예고 → 큰 기술'을 얹음). MobAI가 ME*/MB* 몹에 자동으로 붙임
//  모든 기술은 바닥 예고(붉은 원·선)가 먼저 나오고, 플레이어의 이동 방향을 읽어서 조준함 → 멈춰 있거나 일직선으로 도망치면 맞음
//  ME001 (엘리트 근거리) : 돌진(예고선 0.6초 → 고속 돌진, 맞으면 피해 150% + 밀려남) · 내려찍기(가까우면 원 예고 0.6초 → 범위 130%)
//  ME002 (엘리트 원거리) : 부채꼴 사격(예측 조준 5발) · 거리 벌리기(가까이 붙으면 뒤로 뛰며 한 발)
//  MB001 (보스)          : 1페이즈 내려찍기·부채꼴 7발 / 2페이즈 + 돌진·졸개 소환 / 3페이즈 + 원형 탄막 16발, 기술 간격 짧아짐
//  피해는 몹 무기 공격력(난이도·페이즈 배율 포함) 기준. 기술을 쓰는 동안 MobAI는 잠깐 멈춤(Stun)
public class EliteBossPatterns : MonoBehaviour
{
    public enum Kind { MeleeElite, RangedElite, Boss }

    public static float BoltSpeed = 11f;
    public static float GlobalCooldownMul = 1f;   // 전체 기술 간격 배율 (테스트용)

    private Kind kind;
    private MobAI mob;
    private Health health;
    private NavMeshAgent agent;
    private Weapon weapon;
    private BossPhases boss;
    private Transform player;
    private Vector3 lastPlayerPos, playerVel;
    private bool busy;
    private float nextCharge, nextSlam, nextFan, nextStep, nextSummon, nextRadial;

    public static void AttachIfNeeded(MobAI m)
    {
        if (m == null) return;
        string code = m.Code ?? "";
        if (!(code.StartsWith("ME") || code.StartsWith("MB"))) return;
        EliteBossPatterns p = m.GetComponent<EliteBossPatterns>();
        if (p == null) p = m.gameObject.AddComponent<EliteBossPatterns>();
        p.kind = code.StartsWith("MB") ? Kind.Boss : code == "ME002" ? Kind.RangedElite : Kind.MeleeElite;
    }

    void Awake()
    {
        mob = GetComponent<MobAI>();
        health = GetComponent<Health>();
        agent = GetComponent<NavMeshAgent>();
        boss = GetComponent<BossPhases>();
    }

    void OnEnable()
    {
        busy = false;
        float t = Time.time;
        nextCharge = t + 3f; nextSlam = t + 2f; nextFan = t + 2.5f; nextStep = t; nextSummon = t + 8f; nextRadial = t + 6f;
    }

    private readonly List<LineRenderer> live = new List<LineRenderer>();
    void OnDisable()
    {
        StopAllCoroutines(); busy = false;
        foreach (LineRenderer l in live) Telegraph.Release(l);   // 기술 도중 사라져도 예고가 남지 않게
        live.Clear();
    }
    private LineRenderer Keep(LineRenderer l) { live.Add(l); return l; }
    private void Drop(LineRenderer l) { live.Remove(l); Telegraph.Release(l); }

    private int Phase => boss != null ? boss.CurrentPhase : 0;
    private float Cd(float sec) => sec * GlobalCooldownMul * (kind == Kind.Boss ? (Phase == 0 ? 1f : Phase == 1 ? 0.8f : 0.65f) : 1f);
    private float BaseDamage
    {
        get
        {
            if (weapon == null) weapon = GetComponentInChildren<Weapon>();
            return weapon != null ? Mathf.Max(5f, weapon.attackDamage) : 15f;
        }
    }

    void Update()
    {
        if (health == null || health.IsDead || mob == null) return;
        if (player == null && GameManager.Instance != null) player = GameManager.Instance.playerTransform;
        if (player == null || !player.gameObject.activeInHierarchy) return;

        // 플레이어 속도 추정 (예측 조준용)
        Vector3 pp = player.position;
        if (Time.deltaTime > 0f) playerVel = Vector3.Lerp(playerVel, (pp - lastPlayerPos) / Time.deltaTime, 0.15f);
        lastPlayerPos = pp;

        if (busy || mob.IsStunned || health.invincible || PlayerSkills.IsCloaked(player)) return;
        float d = Flat(pp - transform.position).magnitude;
        float now = Time.time;

        switch (kind)
        {
            case Kind.MeleeElite:
                if (d < 3f && now >= nextSlam) { nextSlam = now + Cd(5f); StartCoroutine(Slam(2.6f, 1.3f, 0.6f)); }
                else if (d > 3.5f && d < 12f && now >= nextCharge) { nextCharge = now + Cd(6f); StartCoroutine(Charge(16f, 0.45f, 1.5f, 0.6f)); }
                break;
            case Kind.RangedElite:
                if (d < 3f && now >= nextStep) { nextStep = now + Cd(4f); StartCoroutine(Backstep()); }
                else if (d < 13f && now >= nextFan) { nextFan = now + Cd(4.5f); StartCoroutine(Fan(5, 40f, 0.45f, 0.8f)); }
                break;
            case Kind.Boss:
                if (Phase >= 1 && now >= nextSummon && WaveManager.Instance != null)
                {
                    nextSummon = now + Cd(15f);
                    WaveManager.Instance.SpawnExtra("MM001", Phase >= 2 ? 4 : 3, transform.position, 3f);
                }
                if (d < 3.6f && now >= nextSlam) { nextSlam = now + Cd(6f); StartCoroutine(Slam(3.5f, 1.4f, 0.7f)); }
                else if (Phase >= 2 && now >= nextRadial) { nextRadial = now + Cd(9f); StartCoroutine(Radial(16, 0.8f, 0.7f)); }
                else if (Phase >= 1 && d > 4f && d < 14f && now >= nextCharge) { nextCharge = now + Cd(8f); StartCoroutine(Charge(18f, 0.5f, 1.6f, 0.7f)); }
                else if (d < 15f && now >= nextFan) { nextFan = now + Cd(6f); StartCoroutine(Fan(7, 60f, 0.55f, 0.9f)); }
                break;
        }
    }

    private static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    private Vector3 Predict(float lead) => player.position + Flat(playerVel) * lead;

    // ===== 돌진 =====
    private IEnumerator Charge(float speed, float time, float dmgMul, float tell)
    {
        busy = true;
        mob.Stun(tell + time + 0.35f);
        Vector3 start = transform.position;
        Vector3 aim = Predict(tell + time * 0.5f);
        Vector3 dir = Flat(aim - start); if (dir.sqrMagnitude < 0.01f) dir = transform.forward; dir.Normalize();
        float len = speed * time;
        LineRenderer lr = Keep(Telegraph.Line(start, start + dir * len, 1.1f));
        yield return Telegraph.Blink(lr, tell);
        Drop(lr);

        bool hit = false;
        float t = 0f;
        while (t < time && !health.IsDead)
        {
            float step = speed * Time.deltaTime;
            if (agent != null && agent.isOnNavMesh) agent.Move(dir * step); else transform.position += dir * step;
            if (!hit && player != null && Flat(player.position - transform.position).magnitude < 1.3f)
            {
                hit = true;
                HurtPlayer(BaseDamage * dmgMul);
                KnockbackReceiver.TryApply(player, dir, 2.2f);
            }
            t += Time.deltaTime;
            yield return null;
        }
        busy = false;
    }

    // ===== 내려찍기 =====
    private IEnumerator Slam(float radius, float dmgMul, float tell)
    {
        busy = true;
        mob.Stun(tell + 0.3f);
        Vector3 c = transform.position;
        LineRenderer lr = Keep(Telegraph.Circle(c, radius));
        yield return Telegraph.Grow(lr, c, radius, tell);
        Drop(lr);
        if (!health.IsDead)
        {
            CameraController.Shake(0.25f, 0.2f);
            HitEffects.Slash(c + Vector3.up * 0.2f, radius, 360f, false, new Color(1f, 0.45f, 0.3f, 0.9f), 0.35f);
            if (player != null && Flat(player.position - c).magnitude <= radius)
            {
                HurtPlayer(BaseDamage * dmgMul);
                KnockbackReceiver.TryApply(player, Flat(player.position - c), 1.6f);
            }
        }
        busy = false;
    }

    // ===== 부채꼴 사격 =====
    private IEnumerator Fan(int count, float arc, float tell, float dmgMul)
    {
        busy = true;
        mob.Stun(tell + 0.2f);
        yield return Telegraph.Flash(transform, tell);
        if (!health.IsDead && player != null)
        {
            Vector3 o = transform.position + Vector3.up * 1f;
            float dist = Flat(player.position - o).magnitude;
            Vector3 aim = Flat(Predict(dist / BoltSpeed) - o).normalized;
            for (int i = 0; i < count; i++)
            {
                float a = count > 1 ? Mathf.Lerp(-arc / 2f, arc / 2f, i / (float)(count - 1)) : 0f;
                EnemyBolt.Fire(o, Quaternion.Euler(0f, a, 0f) * aim, BoltSpeed, BaseDamage * dmgMul, transform);
            }
        }
        busy = false;
    }

    // ===== 원형 탄막 (보스 3페이즈) =====
    private IEnumerator Radial(int count, float tell, float dmgMul)
    {
        busy = true;
        mob.Stun(tell + 0.5f);
        LineRenderer lr = Keep(Telegraph.Circle(transform.position, 2f));
        yield return Telegraph.Grow(lr, transform.position, 2f, tell);
        Drop(lr);
        Vector3 o = transform.position + Vector3.up * 1f;
        float off = Random.value * 360f;
        for (int wave = 0; wave < 2 && !health.IsDead; wave++)
        {
            for (int i = 0; i < count; i++)
                EnemyBolt.Fire(o, Quaternion.Euler(0f, off + wave * (180f / count) + i * 360f / count, 0f) * Vector3.forward, BoltSpeed * 0.8f, BaseDamage * dmgMul, transform);
            yield return new WaitForSeconds(0.35f);
        }
        busy = false;
    }

    // ===== 거리 벌리기 (엘리트 원거리) =====
    private IEnumerator Backstep()
    {
        busy = true;
        mob.Stun(0.5f);
        Vector3 dir = Flat(transform.position - player.position).normalized;
        float t = 0f;
        while (t < 0.25f && !health.IsDead)
        {
            Vector3 step = dir * 14f * Time.deltaTime;
            if (agent != null && agent.isOnNavMesh) agent.Move(step); else transform.position += step;
            t += Time.deltaTime;
            yield return null;
        }
        if (!health.IsDead && player != null)
        {
            Vector3 o = transform.position + Vector3.up * 1f;
            EnemyBolt.Fire(o, Flat(player.position - o).normalized, BoltSpeed * 1.2f, BaseDamage, transform);
        }
        busy = false;
    }

    private void HurtPlayer(float dmg)
    {
        if (player == null) return;
        Health ph = player.GetComponent<Health>();
        if (ph != null && !ph.IsDead) ph.TakeDamage(dmg, 0f, transform);
    }
}

// 엘리트·보스가 쏘는 느린 탄 (눈에 잘 보이게 크고 밝게). 플레이어에게만 맞음
public class EnemyBolt : MonoBehaviour
{
    private static Sprite sprite;
    private static readonly Stack<EnemyBolt> pool = new Stack<EnemyBolt>();
    private Vector3 dir; private float speed, dmg, until; private Transform owner;
    private SpriteRenderer sr;

    public static void Fire(Vector3 pos, Vector3 dir, float speed, float damage, Transform owner)
    {
        EnemyBolt b = null;
        while (b == null && pool.Count > 0) b = pool.Pop();   // 씬이 바뀌어 파괴된 것은 건너뜀
        if (b == null) b = Create();
        b.transform.position = pos;
        b.dir = dir.normalized; b.speed = speed; b.dmg = damage; b.owner = owner; b.until = Time.time + 2.5f;
        b.gameObject.SetActive(true);
        Live.Add(b);
    }

    private static EnemyBolt Create()
    {
        if (sprite == null)
        {
            const int n = 12;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - n / 2f + 0.5f, y - n / 2f + 0.5f).magnitude;
                    Color c = r < 2.5f ? new Color(1f, 0.95f, 0.75f) : r < 4.3f ? new Color(1f, 0.45f, 0.2f) : r < 5.6f ? new Color(0.13f, 0.08f, 0.1f) : Color.clear;
                    tex.SetPixel(x, y, c);
                }
            tex.Apply();
            sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 32f);
        }
        var go = new GameObject("EnemyBolt");
        var b = go.AddComponent<EnemyBolt>();
        b.sr = go.AddComponent<SpriteRenderer>();
        b.sr.sprite = sprite;
        b.sr.sortingOrder = 50;
        return b;
    }

    void Update()
    {
        transform.position += dir * speed * Time.deltaTime;
        Camera cam = Camera.main;
        if (cam != null) transform.rotation = cam.transform.rotation;
        Transform p = GameManager.Instance != null ? GameManager.Instance.playerTransform : null;
        if (p != null)
        {
            Vector3 d = p.position - transform.position; d.y = 0f;
            if (d.sqrMagnitude < 0.55f * 0.55f)
            {
                Health h = p.GetComponent<Health>();
                if (h != null && !h.IsDead && !PlayerSkills.IsCloaked(p)) h.TakeDamage(dmg, 0f, owner);
                Recycle(); return;
            }
        }
        if (Time.time >= until) Recycle();
    }

    private void Recycle() { Live.Remove(this); gameObject.SetActive(false); pool.Push(this); }
    // v200 시간 왜곡장(느리게)·버블 실드(지움)
    public static readonly HashSet<EnemyBolt> Live = new HashSet<EnemyBolt>();
    public void SlowBy(float mul) { speed *= mul; until += 0.5f; }
    public void Cancel() { if (gameObject.activeSelf) Recycle(); }
}

// 바닥 예고 (선·원). LineRenderer를 돌려 씀
public static class Telegraph
{
    private static Material mat;
    private static readonly Stack<LineRenderer> pool = new Stack<LineRenderer>();
    public static readonly Color Warn = new Color(1f, 0.2f, 0.15f, 0.85f);

    private static LineRenderer Get()
    {
        LineRenderer lr = null;
        while (pool.Count > 0 && lr == null) lr = pool.Pop();
        if (lr == null)
        {
            if (mat == null) mat = new Material(Shader.Find("Sprites/Default"));
            var go = new GameObject("Telegraph");
            lr = go.AddComponent<LineRenderer>();
            lr.material = mat;
            lr.useWorldSpace = true;
            lr.numCapVertices = 2;
        }
        lr.gameObject.SetActive(true);
        lr.startColor = lr.endColor = Warn;
        return lr;
    }

    public static LineRenderer Line(Vector3 a, Vector3 b, float width)
    {
        LineRenderer lr = Get();
        lr.loop = false;
        lr.positionCount = 2;
        lr.SetPosition(0, a + Vector3.up * 0.06f);
        lr.SetPosition(1, b + Vector3.up * 0.06f);
        lr.widthMultiplier = width;
        lr.startColor = lr.endColor = new Color(Warn.r, Warn.g, Warn.b, 0.35f);
        return lr;
    }

    public static LineRenderer Circle(Vector3 c, float r)
    {
        LineRenderer lr = Get();
        SetCircle(lr, c, r);
        lr.widthMultiplier = 0.12f;
        return lr;
    }

    private static void SetCircle(LineRenderer lr, Vector3 c, float r)
    {
        const int n = 40;
        lr.loop = true;
        lr.positionCount = n;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            lr.SetPosition(i, c + new Vector3(Mathf.Cos(a) * r, 0.06f, Mathf.Sin(a) * r));
        }
    }

    // 원이 안쪽부터 차오르며 (안쪽 원) 예고
    public static IEnumerator Grow(LineRenderer outer, Vector3 c, float r, float time)
    {
        LineRenderer inner = Get();
        inner.widthMultiplier = 0.08f;
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            SetCircle(inner, c, Mathf.Max(0.05f, r * Mathf.Clamp01(t / time)));
            yield return null;
        }
        Release(inner);
    }

    // 선 예고가 깜빡이다 진해짐
    public static IEnumerator Blink(LineRenderer lr, float time)
    {
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            float k = t / time;
            float a = Mathf.Lerp(0.25f, 0.8f, k) * (0.75f + 0.25f * Mathf.Sin(t * 40f));
            lr.startColor = lr.endColor = new Color(Warn.r, Warn.g, Warn.b, a);
            yield return null;
        }
    }

    // 몹 그림을 붉게 번쩍 (원거리 예고)
    public static IEnumerator Flash(Transform mob, float time)
    {
        SpriteRenderer sr = mob != null ? mob.GetComponentInChildren<SpriteRenderer>() : null;
        Color baseC = sr != null ? sr.color : Color.white;
        float t = 0f;
        while (t < time)
        {
            t += Time.deltaTime;
            if (sr != null) sr.color = Color.Lerp(baseC, new Color(1f, 0.35f, 0.3f, baseC.a), Mathf.PingPong(t * 8f, 1f));
            yield return null;
        }
        if (sr != null) sr.color = baseC;
    }

    public static void Release(LineRenderer lr)
    {
        if (lr == null) return;
        lr.gameObject.SetActive(false);
        pool.Push(lr);
    }
}
