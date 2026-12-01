using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// v200 포탑 테크 트리 기믹 (TurretUpgrade가 강화할 때 붙이고, 노드가 바뀔 때마다 Configure)
//  값은 Turret_Tree.csv의 '기믹 · 값1 · 값2 · 값3' 칸. 기믹 이름별 뜻은 아래 각 case 주석
//  - 포탑이 준 피해 = 피격 알림의 공격자가 이 포탑 루트 (Health.AnyDamagedBy)
//  - 기믹으로 주는 추가 피해는 inGimmick으로 표시해 다시 기믹이 터지지 않게 함
//  - 풀로 돌아갈 때(OnDisable) 바꾼 값(산탄·둔화·관통력·최소 사거리)을 되돌리고 스스로 지움
public class TurretTech : MonoBehaviour
{
    public TurretNode node;
    private string G => node != null ? node.gimmick : "";
    private TurretAI ai;
    private SupportTower sup;
    private Weapon[] weapons;
    private float[] baseCooldown;
    private float savedSlowPct, savedSlowDur;
    private bool savedAi;
    private float[] basePen;   // 처음 강화할 때의 관통력 (저격 포탑 10) → 노드마다 여기에 더함
    private float spin;              // 미니건 회전 (0~1)
    private int shotCount;
    private float nextTick, nextStrike, nextPatch;
    private bool waveWasActive;
    private bool inExtra;
    private static bool inGimmick;
    private static readonly Collider[] buf = new Collider[96];
    private static readonly List<Health> found = new List<Health>();
    private static readonly HashSet<Health> seen = new HashSet<Health>();
    private static readonly Dictionary<Health, float> stunLock = new Dictionary<Health, float>();
    // v203 이펙트 (판정과 무관)
    private bool[] baseTracer;
    private Color basePulse; private bool savedPulse;
    private float floorY;
    private float nextFx, nextFx2, nextAmbient, nextBuffFx, nextTowerFx, nextCharge, nextCrackle, nextShieldFx, nextNote, discoUntil;
    private static readonly Color MarkRed = new Color(1f, 0.32f, 0.26f), SmokeGray = new Color(0.9f, 0.9f, 0.88f, 0.9f);

    // 표식: 대상 → (건 포탑, 끝나는 시간, 추가 피해 %)
    private struct Mark { public TurretTech owner; public float until, pct; }
    private static readonly Dictionary<Health, Mark> marks = new Dictionary<Health, Mark>();

    public static readonly List<TurretTech> Live = new List<TurretTech>();
    public float SpinVisual => spin;   // 회전 부품 속도 (TurretUpgrade)

    private static bool beaconUsed;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        beaconUsed = false; marks.Clear(); stunLock.Clear(); Live.Clear(); inGimmick = false;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;   // 새 판(씬 다시 불러오기)마다 부활 비콘 횟수 초기화
    }
    private static void OnSceneLoaded(Scene s, LoadSceneMode m) { beaconUsed = false; marks.Clear(); stunLock.Clear(); }

    private static int MobMask => LayerMask.GetMask("Mob");
    private static int TowerMask => LayerMask.GetMask("Tower");

    void Awake()
    {
        ai = GetComponentInChildren<TurretAI>(true);
        sup = GetComponentInChildren<SupportTower>(true);
        weapons = GetComponentsInChildren<Weapon>(true);
    }

    void OnEnable()
    {
        Live.Add(this);
        Health.AnyDamagedBy += OnAnyDamaged;
        Health.AnyDied += OnAnyDied;
        Weapon.PlayerReloadStarted += OnPlayerReload;
        if (weapons != null) foreach (Weapon w in weapons) if (w != null) w.ShotFired += OnShot;
    }

    void OnDisable()
    {
        Live.Remove(this);
        Health.AnyDamagedBy -= OnAnyDamaged;
        Health.AnyDied -= OnAnyDied;
        Weapon.PlayerReloadStarted -= OnPlayerReload;
        if (weapons != null)
            foreach (Weapon w in weapons)
            {
                if (w == null) continue;
                w.ShotFired -= OnShot;
                w.SetShotPattern(1, 0f, 0f);
                w.SetArmorPenetration(0f);       // TurretAI.OnEnable이 저격 포탑 값을 다시 넣음
                w.hitSlowPercent = 0f;
            }
        RestoreWeaponFx();
        if (sup != null && savedPulse) sup.pulseColor = basePulse;
        if (ai != null)
        {
            ai.minRange = 0f;
            if (savedAi) { ai.hitSlowPercent = savedSlowPct; ai.hitSlowDuration = savedSlowDur; }
        }
        Destroy(this);
    }

    // 노드가 바뀔 때 (TurretUpgrade가 능력치를 곱한 다음 부름)
    public void Configure(TurretNode n)
    {
        node = n;
        if (ai != null && !savedAi) { savedAi = true; savedSlowPct = ai.hitSlowPercent; savedSlowDur = ai.hitSlowDuration; }
        if (basePen == null && weapons != null)
        {
            basePen = new float[weapons.Length];
            for (int i = 0; i < weapons.Length; i++) basePen[i] = weapons[i] != null ? weapons[i].ArmorPenetration : 0f;
        }
        if (basePen != null) for (int i = 0; i < weapons.Length && i < basePen.Length; i++) if (weapons[i] != null) weapons[i].SetArmorPenetration(basePen[i]);
        // 이전 노드에서 바꾼 무기 설정 초기화
        if (weapons != null)
            foreach (Weapon w in weapons)
            {
                if (w == null) continue;
                w.SetShotPattern(1, 0f, 0f);
                w.hitSlowPercent = ai != null && savedAi ? savedSlowPct : 0f;
                w.hitSlowDuration = ai != null && savedAi ? savedSlowDur : 1f;
            }
        if (ai != null) { ai.minRange = 0f; ai.hitSlowPercent = savedSlowPct; ai.hitSlowDuration = savedSlowDur; }
        // v203 이펙트용 무기 설정 (궤적 표시·발사 방식) 초기화
        if (weapons != null && baseTracer == null)
        {
            baseTracer = new bool[weapons.Length];
            for (int i = 0; i < weapons.Length; i++) baseTracer[i] = weapons[i] != null && weapons[i].showTracer;
        }
        RestoreWeaponFx();
        floorY = TechFx.FloorAt(transform.position);
        spin = 0f; shotCount = 0;
        nextTick = Time.time + 0.5f; nextStrike = Time.time + 3f;
        waveWasActive = WaveManager.IsWaveActive;   // 웨이브 중에 강화해도 '웨이브 시작'으로 치지 않음

        float g1 = n.g1, g2 = n.g2, g3 = n.g3;
        switch (G)
        {
            case "Pellets":      SetPattern((int)g1, g2, g3); break;                 // 값1 발 수, 값2 퍼짐(도), 값3 넉백(m)
            case "PelletsStun":  SetPattern((int)g1, 30f, g2); break;                // 값1 발 수, 값2 넉백, 값3 기절 확률 %
            case "Suppress":
            case "MultiTarget":
                {
                    float pct = G == "Suppress" ? g1 : g2, dur = G == "Suppress" ? g2 : g3;   // 둔화 %·초
                    SetSlow(pct / 100f, dur);
                    break;
                }
            case "Mortar":       if (ai != null) ai.minRange = g3; break;            // 값3 최소 사거리
            case "ArmorPierce":  AddPen(g1); break;                                  // 값1 방어 무시
            case "Execute":
            case "HeadHunter":
            case "PierceN":      AddPen(g2); break;
            case "Trinity":      AddPen(g3); break;
            // 지원 포탑: 효과 배율은 '이전 단계 대비'로 곱함
            case "Aura":
            case "TimeWarp":
            case "SlowMo":
            case "Medic":
            case "Beacon":
                if (sup != null && g1 > 0f) sup.BoostUpgrade(1f, g1);
                break;
        }
        // v203 발사 모양: 유탄·박격포 = 포물선 포탄 (떨어진 곳에서 터지고 피해도 그때), 레일건·화염 방사기 = 총탄 궤적 대신 빔·불꽃
        if (weapons != null)
            foreach (Weapon w in weapons)
            {
                if (w == null) continue;
                if (IsLob(G)) w.FireOverride = LobShot;
                if (G == "Pierce" || G == "PierceCharge" || G == "Flamer") w.showTracer = false;
            }
        if (sup != null)
        {
            if (!savedPulse) { savedPulse = true; basePulse = sup.pulseColor; }
            sup.pulseColor = PulseColor(G, basePulse);
        }
        CaptureCooldowns();
    }

    private void RestoreWeaponFx()
    {
        if (weapons == null) return;
        for (int i = 0; i < weapons.Length; i++)
        {
            if (weapons[i] == null) continue;
            weapons[i].FireOverride = null;
            if (baseTracer != null && i < baseTracer.Length) weapons[i].showTracer = baseTracer[i];
        }
    }

    private static bool IsLob(string g) => g == "Splash" || g == "Cluster" || g == "Fireworks" || g == "Sticky" || g == "Gum"
        || g == "Mortar" || g == "Barrage" || g == "AirStrike" || g == "Smoke" || g == "Banana";
    private bool MortarLine => G == "Mortar" || G == "Barrage" || G == "AirStrike" || G == "Smoke" || G == "Banana";

    // 지원 포탑 바닥 원 색 (갈래마다)
    private static Color PulseColor(string g, Color def)
    {
        switch (g)
        {
            case "TimeWarp": case "SlowMo": return new Color(0.78f, 0.6f, 1f, 0.9f);
            case "Pulse": case "Tesla": return new Color(0.5f, 0.92f, 1f, 0.9f);
            case "Vulnerable": case "Furnace": case "BBQ": return new Color(1f, 0.5f, 0.22f, 0.9f);
            case "Acid": case "Melt": return new Color(0.62f, 1f, 0.35f, 0.9f);
            case "Medic": case "Beacon": return new Color(0.5f, 1f, 0.55f, 0.9f);
            case "Barrier": case "Bubble": return new Color(0.55f, 0.85f, 1f, 0.9f);
            case "Stamina": case "Adrenaline": case "Supply": case "Vending": return new Color(1f, 0.85f, 0.35f, 0.9f);
        }
        return def;
    }

    private void SetPattern(int pellets, float spread, float knock)
    {
        if (weapons == null) return;
        foreach (Weapon w in weapons) if (w != null) w.SetShotPattern(pellets, spread, knock);
    }
    private void SetSlow(float pct, float dur)
    {
        if (ai != null) { ai.hitSlowPercent = Mathf.Max(ai.hitSlowPercent, pct); ai.hitSlowDuration = Mathf.Max(ai.hitSlowDuration, dur); }
        if (weapons != null) foreach (Weapon w in weapons) if (w != null) { w.hitSlowPercent = Mathf.Max(w.hitSlowPercent, pct); w.hitSlowDuration = Mathf.Max(w.hitSlowDuration, dur); }
    }
    private void AddPen(float add)
    {
        if (weapons == null) return;
        foreach (Weapon w in weapons) if (w != null) w.SetArmorPenetration(w.ArmorPenetration + add);
    }
    // 미니건 회전으로 줄여 둔 발사 간격을 원래대로 (다음 단계 능력치를 곱하기 전에)
    public void RestoreCooldowns()
    {
        if (weapons == null || baseCooldown == null) return;
        for (int i = 0; i < weapons.Length && i < baseCooldown.Length; i++) if (weapons[i] != null) weapons[i].attackCooldown = baseCooldown[i];
    }
    public void CaptureCooldowns()
    {
        if (weapons == null) return;
        baseCooldown = new float[weapons.Length];
        for (int i = 0; i < weapons.Length; i++) baseCooldown[i] = weapons[i] != null ? weapons[i].attackCooldown : 1f;
    }

    private Weapon MainWeapon => weapons != null && weapons.Length > 0 ? weapons[0] : null;
    private float RawDamage => MainWeapon != null ? MainWeapon.attackDamage : (node != null ? 10f : 0f);
    private float Range => MainWeapon != null ? MainWeapon.attackRange : (sup != null ? sup.range : 6f);

    // ================= 매 프레임 =================
    void Update()
    {
        if (node == null) return;
        float now = Time.time;
        bool waveOn = WaveManager.IsWaveActive;
        if (waveOn && !waveWasActive) OnWaveStart();
        waveWasActive = waveOn;

        switch (G)
        {
            case "SpinUp":
            case "SpinUpParty":
                {
                    bool firing = ai != null && ai.CurrentTarget != null;
                    float full = Mathf.Max(0.2f, node.g2);
                    spin = Mathf.Clamp01(spin + (firing ? Time.deltaTime / full : -Time.deltaTime / 1.5f));
                    float mul = 1f + node.g1 * spin;
                    if (weapons != null && baseCooldown != null)
                        for (int i = 0; i < weapons.Length && i < baseCooldown.Length; i++)
                            if (weapons[i] != null) weapons[i].attackCooldown = baseCooldown[i] / mul;
                    break;
                }
            case "AirStrike":
                if (waveOn && now >= nextStrike) { nextStrike = now + Mathf.Max(2f, node.g3); StartCoroutine(AirStrike()); }
                break;
        }
        UpdateFx(now);

        if (now < nextTick) return;
        float interval = 0.25f;
        AuraTick();   // v206 효과를 받는 대상에 아이콘 표시 (AuraMarks)
        switch (G)
        {
            case "Pulse":
            case "Tesla":
                interval = Mathf.Max(0.5f, node.g1);
                if (waveOn) Pulse(node.g2, node.g3, G == "Tesla");
                break;
            case "TimeWarp":
            case "Bubble":
                interval = 0.15f;
                Projectiles(G == "Bubble");
                break;
            case "SlowMo": BuffTowers(node.g2); break;
            case "Furnace":
            case "BBQ":
                interval = 1f;
                BurnZone(node.g2);
                break;
            case "Medic":
            case "Beacon":
                interval = sup != null ? Mathf.Max(0.5f, sup.EffectiveInterval) : 2f;
                HealPlayers(node.g2 / 100f);
                break;
            case "Stamina":
            case "Adrenaline":
            case "Disco":
                BuffPlayers(node.g1, node.g2);
                BuffTowers(node.g1);
                if (G == "Disco" && sup != null) sup.pulseColor = Color.HSVToRGB(Mathf.Repeat(now * 0.35f, 1f), 0.6f, 1f);
                break;
            case "Supply":
            case "Vending":
                BuffPlayers(node.g1, 0f);
                break;
        }
        nextTick = now + interval;
    }

    // ================= 발사 =================
    private void OnShot(Weapon w)
    {
        if (node == null || inExtra || w == null) return;
        Transform tgt = ai != null ? ai.CurrentTarget : null;
        Vector3 from = w.muzzle != null ? w.muzzle.position : w.transform.position;
        switch (G)
        {
            case "Pierce":       LineHit(w, from, tgt, (int)Mathf.Max(1f, node.g1), node.g2 / 100f, 0f, 0f, 1f); break;
            case "PierceN":      LineHit(w, from, tgt, (int)Mathf.Max(1f, node.g1), 0f, 0f, 0f, 1f); break;
            case "Trinity":      LineHit(w, from, tgt, (int)Mathf.Max(1f, node.g1), 0f, node.g2 / 100f, 0f, 1f); break;
            case "PierceCharge":
                {
                    shotCount++;
                    bool big = node.g2 > 0f && shotCount % Mathf.Max(2, Mathf.RoundToInt(node.g2)) == 0;
                    LineHit(w, from, tgt, 99, node.g1 / 100f, 0f, big ? 0.6f : 0f, big ? node.g3 : 1f);
                    if (big) CameraController.Shake(0.12f, 0.12f);
                    break;
                }
            case "MultiTarget": ExtraTargets(w, tgt, Mathf.Max(1, Mathf.RoundToInt(node.g1))); break;
            case "Flamer":      Flame(w, from, tgt); break;
        }
        ShotFx(from, tgt);
    }

    // 일직선 관통: 주 대상 뒤로 maxExtra명까지 (falloff: 한 명 지날 때마다 감소, grow: 늘어남, radius>0: 굵은 빔)
    private void LineHit(Weapon w, Vector3 from, Transform tgt, int maxExtra, float falloff, float grow, float radius, float mul)
    {
        if (tgt == null) return;
        Health primary = tgt.GetComponentInParent<Health>();
        Vector3 dir = tgt.position - from; dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return;
        dir.Normalize();
        Vector3 start = new Vector3(from.x, tgt.position.y + 0.5f, from.z);
        float len = Mathf.Max(w.attackRange, 4f) + 2f;
        RaycastHit[] hits = radius > 0f
            ? Physics.SphereCastAll(start, radius, dir, len, MobMask, QueryTriggerInteraction.Ignore)
            : Physics.RaycastAll(start, dir, len, MobMask, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        var done = new HashSet<Health>();
        if (primary != null) done.Add(primary);
        int k = 0;
        float dmg = w.attackDamage * mul;
        if (mul > 1f && primary != null) Hit(primary, w.attackDamage * (mul - 1f), w.ArmorPenetration);   // 큰 빔: 주 대상도 더
        bool rail = G == "Pierce" || G == "PierceCharge";
        bool fx = TechFx.Enabled && TechFx.OnScreen(from, 0.3f);
        if (rail && fx && primary != null) TechFx.Zap(primary.transform.position + Vector3.up * 0.6f, 0.85f);
        foreach (RaycastHit h in hits)
        {
            if (k >= maxExtra) break;
            Health hp = h.collider.GetComponentInParent<Health>();
            if (hp == null || hp.IsDead || !done.Add(hp)) continue;
            k++;
            float f = Mathf.Pow(Mathf.Clamp01(1f - falloff), k) * (1f + grow * k);
            Vector3 at = h.point.sqrMagnitude > 0f ? h.point : hp.transform.position + Vector3.up * 0.6f;
            Hit(hp, dmg * f, w.ArmorPenetration);
            if (fx && k <= 8)   // v203 관통한 자리마다 불꽃 (일석삼조는 갈수록 많고 붉게)
            {
                if (rail) TechFx.Zap(at, 0.7f);
                else TechFx.Embers(at, 2 + (G == "Trinity" ? k : 0), Color.Lerp(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.3f, 0.2f), G == "Trinity" ? k / 5f : 0f), 0.2f);
            }
        }
        Vector3 end = start + dir * len;
        if (rail)
        {
            // v203 레일건: 총탄 대신 청록 빔 (충전 빔은 굵고 오래 + 포탑 발밑 충격파)
            bool big = radius > 0f;
            TechFx.Beam(from, end, big ? new Color(0.75f, 0.95f, 1f) : TechFx.Cyan, big ? 0.4f : 0.14f, big ? 0.34f : 0.2f);
            if (fx)
            {
                TechFx.Zap(from, big ? 1.5f : 0.8f);
                if (big) TechFx.Ring(new Vector3(transform.position.x, floorY, transform.position.z), 2.2f, TechFx.Cyan, 1.6f);
            }
        }
        else if (radius > 0f || k > 0)
            BulletFx.Spawn(from, end, radius > 0f ? 3.5f : 1.4f, false, radius > 0f ? "저격총" : null);
    }

    // 다른 몹 n명에게 다른 총열로 동시에 (개틀링)
    private void ExtraTargets(Weapon w, Transform tgt, int n)
    {
        if (weapons == null || weapons.Length == 0) return;
        Health[] list = Mobs(transform.position, w.attackRange);
        Vector3 me = transform.position;
        System.Array.Sort(list, (a, b) => (a.transform.position - me).sqrMagnitude.CompareTo((b.transform.position - me).sqrMagnitude));
        Health primary = tgt != null ? tgt.GetComponentInParent<Health>() : null;
        int idx = System.Array.IndexOf(weapons, w), fired = 0;
        inExtra = true;
        foreach (Health h in list)
        {
            if (fired >= n) break;
            if (h == primary) continue;
            Weapon o = weapons[(idx + 1 + fired) % weapons.Length];
            Collider c = h.GetComponentInChildren<Collider>();
            o.FireAt(c != null ? c.bounds.center : h.transform.position + Vector3.up * 0.5f);
            fired++;
        }
        inExtra = false;
    }

    // 원뿔 화염 + 화상 장판 (화염 방사기)
    private void Flame(Weapon w, Vector3 from, Transform tgt)
    {
        if (tgt == null) return;
        Vector3 dir = tgt.position - from; dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) return;
        dir.Normalize();
        float half = Mathf.Max(5f, node.g1 * 0.5f);
        Health primary = tgt.GetComponentInParent<Health>();
        foreach (Health h in Mobs(from, w.attackRange))
        {
            Vector3 d = h.transform.position - from; d.y = 0f;
            if (Vector3.Angle(dir, d) > half) continue;
            if (h != primary) Hit(h, w.attackDamage * 0.7f, 0f);
            StatusEffects.Apply(h, StatusType.Burn, node.g2, 3f);
        }
        // v203 불꽃 줄기: 도트 불꽃이 원뿔 안으로 뿜어져 커지며 사그라짐 (+ 불티)
        if (TechFx.Ambient(from, 0.85f))
        {
            for (int i = 0; i < 3; i++)
            {
                Vector3 v = Quaternion.Euler(0f, Random.Range(-half, half) * 0.8f, 0f) * dir * Random.Range(9f, 13f) + Vector3.up * Random.Range(0.1f, 0.8f);
                TechFx.Flame(from + dir * 0.15f, Random.Range(0.4f, 0.55f), v, Random.Range(0.8f, 1f), 2.6f);
            }
            if (Random.value < 0.5f) TechFx.Embers(from + dir * 1.5f, 1, TechFx.Ember, 0.4f);
        }
        if (Time.time >= nextPatch && node.g3 > 0f)
        {
            nextPatch = Time.time + 1f;
            GroundZone z = GroundZone.Spawn(GroundZone.Kind.Fire, Ground(tgt.position), 1.6f, node.g3, transform);
            if (z != null) z.dps = node.g2 * 0.6f;
        }
    }

    // ================= 맞혔을 때 =================
    private void OnAnyDamaged(Health victim, float damage, Transform attacker)
    {
        if (node == null || victim == null || damage <= 0f || Health.DotTick || inGimmick) return;
        bool mob = victim.GetComponent<MobAI>() != null;

        // 표식 (주인 포탑 하나만 처리 → 여러 개가 겹쳐도 한 번)
        if (mob && attacker != transform && marks.TryGetValue(victim, out Mark mk) && mk.owner == this && Time.time < mk.until)
            Hit(victim, damage * mk.pct, 0f);

        // 보호막·버블: 범위 안 포탑·벽·플레이어가 맞으면 일부를 바로 채움
        if (!mob && (G == "Barrier" || G == "Bubble") && sup != null && victim.transform != transform && !victim.IsDead
            && (victim.transform.position - transform.position).sqrMagnitude <= sup.range * sup.range
            && BestBarrierFor(victim) == this)
        {
            victim.Heal(damage * node.g1 / 100f);
            if (Time.time >= nextShieldFx && TechFx.Ambient(victim.transform.position, 0.8f))   // v203 막을 때 육각 방어막 번쩍
            {
                nextShieldFx = Time.time + 0.25f;
                TechFx.Hex(victim.transform.position + Vector3.up * 1f, 1.1f, G == "Bubble" ? TechFx.Cyan : new Color(0.6f, 0.85f, 1f));
            }
        }

        // 연막: 연막 안의 몹이 준 피해를 되돌림
        if (!mob && attacker != null && G == "Smoke" && IsFirstSmoke() && !victim.IsDead)
        {
            float cut = GroundZone.DamageCutAt(attacker.position);
            if (cut > 0f) victim.Heal(damage * cut);
        }

        // 화염·산성 장판: 범위 안 몹은 더 아픔 (가장 센 포탑 하나만)
        if (mob && attacker != null && (G == "Vulnerable" || G == "Furnace" || G == "BBQ" || G == "Acid" || G == "Melt") && sup != null
            && (victim.transform.position - transform.position).sqrMagnitude <= sup.range * sup.range && BestAmpFor(victim) == this)
        {
            float extra = damage * node.g1 / 100f;
            if (G == "Acid" || G == "Melt") extra += Mathf.Min(victim.Defense, damage * 2f) * node.g2 / 100f;   // 방어력 감소분
            if (extra > 0.5f) Hit(victim, extra, 999f);
        }

        if (attacker != transform || !mob) return;
        Detonate(victim.transform.position, victim, victim.CurrentHealth <= 0f);
    }

    // 이 포탑의 공격이 맞은 자리에서 일어나는 기믹. victim == null이면 포탄이 빈 땅에 떨어진 것 (대상이 먼저 죽음)
    private void Detonate(Vector3 p, Health victim, bool killing)
    {
        if (node == null) return;
        float g1 = node.g1, g2 = node.g2, g3 = node.g3;
        switch (G)
        {
            case "PelletsStun":
                if (victim != null && !killing && Random.value < g3 / 100f && StunReady(victim)) StatusEffects.Apply(victim, StatusType.Stun, 0f, 0.8f);
                break;
            case "Mark":
            case "Bounty":
                if (victim == null) break;
                if (marks.Count > 256) marks.Clear();
                marks[victim] = new Mark { owner = this, until = Time.time + g2, pct = g1 / 100f };
                if (!killing) TechFx.Reticle(victim.transform, g2, G == "Bounty" ? TechFx.Gold : MarkRed, 0.65f, victim, BodyOf(victim));   // v203 표적
                break;
            case "Burn":
            case "MultiTargetBurn":
                if (victim != null) StatusEffects.Apply(victim, StatusType.Burn, g1, g2);
                break;
            case "Splash":   Splash(p, g1, g2 / 100f, null); break;
            case "Mortar":   Splash(p, g1, g2 / 100f, null); break;
            case "Cluster":  Splash(p, g1, g2 / 100f, null); Bomblets(p, g1, Mathf.RoundToInt(g3), 0.25f, false); break;
            case "Fireworks":Splash(p, g1, g2 / 100f, null); Bomblets(p, g1, Mathf.RoundToInt(g3), 0.35f, true); break;
            case "Sticky":
                {
                    Splash(p, g1, 0.5f, null, 0f, false);
                    TechFx.Splat(p, g1 * 0.55f, TechFx.Goo);   // v203 끈끈이 철퍽 (폭발 그림 대신)
                    GroundZone z = GroundZone.Spawn(GroundZone.Kind.Sticky, Ground(p), g1 * 0.8f, g3, transform);
                    if (z != null) z.mobSlow = g2 / 100f;
                    break;
                }
            case "Gum":
                {
                    Splash(p, g1, 0.5f, h => MobAI.TryApplySlow(h, 0.9f, g2), 0f, false);
                    TechFx.Splat(p, g1 * 0.6f, TechFx.Gum, 8);
                    GroundZone z = GroundZone.Spawn(GroundZone.Kind.Gum, Ground(p), g1 * 0.8f, g3, transform);
                    if (z != null) { z.mobSlow = 0.6f; z.playerSlow = 0.3f; }
                    break;
                }
            case "Barrage":
                Splash(p, g1, 0.7f, null);
                Shells(p, Mathf.RoundToInt(g2), g1, g3 / 100f);
                break;
            case "AirStrike": Splash(p, g1, 0.7f, null); break;
            case "Smoke":
                {
                    Splash(p, g1 * 0.8f, 0.5f, null, 0f, false);
                    for (int i = 0; i < 4; i++)   // v203 연막탄: 퍽 하고 연기가 사방으로
                    {
                        Vector2 o = Random.insideUnitCircle.normalized;
                        TechFx.Puff(p + Vector3.up * 0.5f, Random.Range(1.2f, 1.7f), SmokeGray, new Vector3(o.x, 0.5f, o.y) * 3.5f, 0.8f);
                    }
                    GroundZone z = GroundZone.Spawn(GroundZone.Kind.Smoke, Ground(p), g1, g3, transform);
                    if (z != null) z.damageCut = g2 / 100f;
                    break;
                }
            case "Banana":
                {
                    Splash(p, g1 * 0.8f, 0.5f, null, 0f, false);
                    TechFx.Splat(p, g1 * 0.35f, new Color(1f, 0.9f, 0.35f), 0);   // v203 바나나 '철퍽' (껍질은 장판이 뿌림)
                    GroundZone z = GroundZone.Spawn(GroundZone.Kind.Banana, Ground(p), g1, g3, transform);
                    if (z != null) z.tripStun = g2;
                    break;
                }
            case "ArmorPierce":
            case "PierceN":
            case "Trinity":
                if (victim != null && TechFx.Ambient(p, 0.8f)) TechFx.Shards(p + Vector3.up * 0.6f, p - transform.position, G == "ArmorPierce" ? 3 : 2);   // v203 금속 파편
                break;
            case "Execute":
            case "HeadHunter":
                if (victim == null) break;
                if (TechFx.Ambient(p, 0.8f)) TechFx.Shards(p + Vector3.up * 0.6f, p - transform.position, 2);
                if (!killing && victim.maxHealth > 0f && victim.CurrentHealth / victim.maxHealth <= g1 / 100f && !IsBoss(victim))
                {
                    Hit(victim, victim.CurrentHealth + 9999f, 9999f);
                    HitEffects.Slash(p + Vector3.up * 0.6f, 0.9f, 360f, false, new Color(1f, 0.2f, 0.2f, 0.9f), 0.2f);
                    TechFx.Icon("skull", p + Vector3.up * 1.3f, 0.45f, Color.white, 1.4f, 0.9f);   // v203 처형 해골
                    if (G == "HeadHunter" && ai != null)
                    {
                        ai.ResetCooldown();
                        Weapon mw = MainWeapon;   // 바로 장전: 총구에 금빛 번쩍 + '핑'
                        if (mw != null) TechFx.Anim("Fx_zap", mw.muzzle != null ? mw.muzzle.position : mw.transform.position, 0.8f).Tint(TechFx.Gold).Go();
                        Sfx.Play("Gun/Garand_Ping", 0.35f);
                    }
                }
                break;
        }
    }

    // ================= 포물선 포탄 (v203) =================
    // 유탄·박격포: 즉발 대신 포탄이 날아가 떨어진 곳에서 터짐. 대상이 움직이면 따라가고, 먼저 죽으면 그 자리 땅에 떨어짐
    private bool LobShot(Weapon w, Vector3 aim)
    {
        if (w == null || node == null) return false;
        Transform tgt = ai != null ? ai.CurrentTarget : null;
        Health th = tgt != null ? tgt.GetComponentInParent<Health>() : null;
        Vector3 from = w.muzzle != null ? w.muzzle.position : w.transform.position + Vector3.up;
        Vector3 to = tgt != null ? tgt.position : aim;
        Vector3 flat = to - from; flat.y = 0f;
        float dist = flat.magnitude;
        bool mortar = MortarLine;
        float dur = mortar ? Mathf.Clamp(0.55f + dist * 0.028f, 0.6f, 1.15f) : Mathf.Clamp(0.22f + dist * 0.03f, 0.28f, 0.6f);
        float arc = mortar ? Mathf.Clamp(dist * 0.4f, 3f, 7f) : Mathf.Clamp(dist * 0.16f, 0.7f, 2f);
        string sprite = mortar ? "shell" : (G == "Sticky" || G == "Gum" ? "drop" : "grenade");
        float size = mortar ? 0.24f : (sprite == "drop" ? 0.28f : 0.22f);
        Color tint = G == "Sticky" ? TechFx.Goo : G == "Gum" ? TechFx.Gum : G == "Banana" ? new Color(1f, 0.92f, 0.45f) : Color.white;
        int trail = mortar ? TechFx.TrailSmoke : (G == "Fireworks" ? TechFx.TrailSpark : TechFx.TrailNone);
        Weapon shooter = w;
        TechFx.Lob(sprite, from, tgt, to, dur, arc, size, sprite == "drop" ? 0f : 720f, trail, TechFx.Gold, land => OnLobLand(shooter, th, land), th, tint);
        if (TechFx.Ambient(from, 0.8f))
        {
            Vector3 up = Vector3.up * (mortar ? 1.4f : 0.6f);
            TechFx.Puff(from, mortar ? 0.9f : 0.5f, SmokeGray, up + (flat.sqrMagnitude > 0.01f ? flat.normalized * 0.8f : Vector3.zero), mortar ? 1.1f : 1.6f);
        }
        return true;
    }

    private void OnLobLand(Weapon w, Health th, Vector3 land)
    {
        if (this == null || node == null) return;
        if (w != null && th != null && !th.IsDead && th.isActiveAndEnabled)
        {
            Vector3 d = th.transform.position - transform.position; d.y = 0f;
            w.ApplyDamage(th.transform, d.sqrMagnitude > 0.01f ? d.normalized : Vector3.zero);   // → 피격 알림 → 기믹 (폭발·장판)
        }
        else Detonate(land, null, false);
    }

    private void OnAnyDied(Health h)
    {
        if (node == null || h == null || h.GetComponent<MobAI>() == null) return;
        bool mine = h.LastAttacker == transform;
        Vector3 p = h.transform.position;
        switch (G)
        {
            case "SpinUpParty":
                if (mine)
                {
                    // v203 처치 파티: 색종이 + 폭죽 (폭발 그림 대신)
                    if (TechFx.Ambient(p, 0.85f))
                    {
                        TechFx.Confetti(p + Vector3.up * 0.7f, 10);
                        TechFx.Starburst(p + Vector3.up * 1.1f, 0.9f, Color.HSVToRGB(Random.value, 0.6f, 1f));
                    }
                    if (node.g3 > 0f) Splash(p, 1.5f, 0f, null, node.g3, false);
                }
                break;
            case "Bounty":
                if (marks.TryGetValue(h, out Mark mk) && mk.owner == this && Time.time < mk.until)
                {
                    MobAI m = h.GetComponent<MobAI>();
                    int reward = m != null && m.myData != null ? m.myData.cost : 2;
                    int bonus = Mathf.Max(1, Mathf.RoundToInt(reward * node.g3 / 100f));
                    if (GoldManager.Instance != null) GoldManager.Instance.Add(bonus);
                    if (TechFx.Ambient(p, 0.9f)) TechFx.Coins(p, 4);   // v203 동전이 튀어 바닥에서 튕김
                    // 표식이 옆 적에게 옮겨감
                    Health best = null; float bd = float.MaxValue;
                    foreach (Health o in Mobs(p, 6f)) { float d = (o.transform.position - p).sqrMagnitude; if (o != h && d < bd) { bd = d; best = o; } }
                    if (best != null)
                    {
                        marks[best] = new Mark { owner = this, until = Time.time + node.g2, pct = node.g1 / 100f };
                        TechFx.Reticle(best.transform, node.g2, TechFx.Gold, 0.65f, best, BodyOf(best));
                    }
                }
                marks.Remove(h);
                break;
            case "BBQ":
                if (sup != null && (p - transform.position).sqrMagnitude <= sup.range * sup.range)
                {
                    Transform pl = Player();
                    if (pl != null && (pl.position - transform.position).sqrMagnitude <= sup.range * sup.range && pl.TryGetComponent(out Health ph))
                    {
                        ph.Heal(node.g3);
                        if (Time.time >= nextFx2 && TechFx.Ambient(p, 0.8f))   // v203 고기가 플레이어에게 날아감
                        {
                            nextFx2 = Time.time + 0.3f;
                            TechFx.Fly("drum", p + Vector3.up * 0.8f, pl, 0.55f, 1.6f, 0.32f, _ => { if (pl != null) TechFx.HealPlus(pl.position + Vector3.up * 1.5f); });
                        }
                    }
                }
                break;
        }
    }

    // ================= 효과 =================
    private void Splash(Vector3 c, float r, float pct, System.Action<Health> extra, float flat = 0f, bool boom = true)
    {
        float dmg = flat > 0f ? flat : RawDamage * pct;
        if (boom) Boom(c, r, null);
        if (dmg <= 0f && extra == null) return;
        foreach (Health h in Mobs(c, r))
        {
            if (dmg > 0f) Hit(h, dmg, 0f);
            extra?.Invoke(h);
        }
    }

    // v203 자탄: 폭발에서 튀어나가 포물선으로 떨어진 뒤 터짐 (집속탄 = 작은 폭발, 불꽃놀이 = 알록달록 별 + 불티 꼬리)
    private void Bomblets(Vector3 c, float r, int n, float pct, bool colorful)
    {
        float rr = Mathf.Max(0.8f, r * 0.45f);
        for (int i = 0; i < n; i++)
        {
            Vector2 o = Random.insideUnitCircle.normalized * Random.Range(r * 0.5f, r * 1.2f);
            Vector3 p = c + new Vector3(o.x, 0f, o.y);
            Color col = colorful ? Color.HSVToRGB(Random.value, 0.7f, 1f) : Color.white;
            float dur = colorful ? Random.Range(0.5f, 0.75f) : Random.Range(0.3f, 0.5f);
            float arc = colorful ? Random.Range(2.4f, 3.4f) : Random.Range(0.9f, 1.6f);
            TechFx.Lob("bomblet", c + Vector3.up * 0.4f, null, p, dur, arc, colorful ? 0.12f : 0.15f, 900f,
                colorful ? TechFx.TrailSpark : TechFx.TrailNone, col, land =>
                {
                    if (this == null || node == null) return;
                    if (colorful)
                    {
                        TechFx.Starburst(land + Vector3.up * 1.1f, rr * 0.9f, col);
                        TechFx.Ring(land, rr, col, 1.4f);
                        Sfx.Play("Gun/Frag_Explode", 0.18f, 0.25f);
                    }
                    else Boom(land, rr, null);
                    foreach (Health h in Mobs(land, rr)) Hit(h, RawDamage * pct, 0f);
                }, null, colorful ? col : (Color?)null);
        }
    }

    // v203 포격 지원: 하늘에서 포탄이 비스듬히 떨어져 터짐 (포탑 쪽에서 날아옴)
    private void Shells(Vector3 c, int n, float r, float pct)
    {
        Vector3 back = transform.position - c; back.y = 0f;
        back = back.sqrMagnitude > 0.01f ? back.normalized : Vector3.back;
        for (int i = 0; i < n; i++)
        {
            Vector2 o = Random.insideUnitCircle * 1.8f;
            Vector3 p = c + new Vector3(o.x, 0f, o.y);
            TechFx.Drop("shell", p, back * 4f + Vector3.up * 12f, 0.45f + i * 0.18f, 0.24f, TechFx.TrailSmoke, Color.white, land =>
            {
                if (this == null || node == null) return;
                Boom(land, r, null);
                foreach (Health h in Mobs(land, r)) Hit(h, RawDamage * pct, 0f);
            });
        }
    }

    // 공중 지원: 플레이어가 조준한 곳(사거리 3배 안)에 포격. 아니면 이 포탑 근처 몹이 가장 많은 곳
    private IEnumerator AirStrike()
    {
        Vector3 aim = Vector3.zero; bool ok = false;
        PlayerWeaponManager pw = GameManager.Instance != null && GameManager.Instance.playerTransform != null
            ? GameManager.Instance.playerTransform.GetComponentInChildren<PlayerWeaponManager>() : null;
        if (pw == null) pw = FindFirstObjectByType<PlayerWeaponManager>();
        if (pw != null && (pw.LastAimPoint - transform.position).sqrMagnitude <= Range * Range * 9f && Mobs(pw.LastAimPoint, 4f).Length > 0)
        {
            aim = pw.LastAimPoint; ok = true;
        }
        if (!ok)
        {
            Health[] near = Mobs(transform.position, Range);
            if (near.Length == 0) yield break;
            aim = near[Random.Range(0, near.Length)].transform.position;
        }
        aim = Ground(aim);
        GameObject marker = GroundMarks.ShowMarker(aim, 3f, 2.2f);
        // v203 붉은 신호 연기가 피어오르고, 포탄이 하늘에서 줄지어 떨어짐
        for (int i = 0; i < 4; i++)
            TechFx.Puff(aim + Vector3.up * 0.3f + Random.insideUnitSphere * 0.25f, 0.7f + i * 0.18f, new Color(1f, 0.45f, 0.4f, 0.9f), Vector3.up * (1.1f + i * 0.35f), 0.7f);
        yield return new WaitForSeconds(0.6f);
        int n = Mathf.Max(1, Mathf.RoundToInt(node != null ? node.g2 : 5f));
        float r = node != null ? node.g1 : 2.5f;
        for (int i = 0; i < n; i++)
        {
            Vector2 o = Random.insideUnitCircle * 2.6f;
            Vector3 p = aim + new Vector3(o.x, 0f, o.y);
            TechFx.Drop("shell", p, new Vector3(-5f, 15f, -2.5f), 0.55f, 0.26f, TechFx.TrailSmoke, Color.white, land =>
            {
                if (this == null) return;
                Boom(land, r, null);
                foreach (Health h in Mobs(land, r)) Hit(h, RawDamage, 0f);
            });
            yield return new WaitForSeconds(0.15f);
        }
        yield return new WaitForSeconds(0.6f);
        GroundMarks.HideMarker(marker);
    }

    private void Pulse(float dmg, float stun, bool tesla)
    {
        float r = sup != null ? sup.range : 6f;
        Health[] list = Mobs(transform.position, r);
        if (list.Length == 0) return;
        bool fx = TechFx.Enabled && TechFx.OnScreen(transform.position, 0.3f);
        Vector3 prev = transform.position + Vector3.up * 2.1f;
        int chain = 0, zaps = 0;
        foreach (Health h in list)
        {
            Hit(h, dmg, 999f);
            if (stun > 0f) StatusEffects.Apply(h, StatusType.Stun, 0f, stun);
            if (!fx) continue;
            Vector3 to = h.transform.position + Vector3.up * 0.6f;
            if (zaps++ < 10) TechFx.Zap(to, 0.75f);   // v203 맞은 몹마다 전기 불꽃
            if (tesla && chain < 8) { TechFx.Bolt(prev, to, TechFx.Cyan, 0.08f, 0.18f); prev = to; chain++; }   // 번개 연쇄 (풀)
        }
        // v206 범위 원은 마우스를 올렸거나 골랐을 때만 (평소엔 맞은 몹의 불꽃·번개만)
        if (fx && SupportTower.ShowRange(gameObject)) TechFx.Ring(new Vector3(transform.position.x, floorY, transform.position.z), r, tesla ? TechFx.Cyan : new Color(1f, 0.92f, 0.5f), 1.2f);
    }

    private void Projectiles(bool destroy)
    {
        float r = sup != null ? sup.range * (destroy ? Mathf.Clamp(node.g2, 10f, 100f) / 100f : 1f) : 5f;
        float rr = r * r; Vector3 c = transform.position;
        var bolts = new List<EnemyBolt>(EnemyBolt.Live);
        foreach (EnemyBolt b in bolts)
        {
            if (b == null) continue;
            Vector3 d = b.transform.position - c; d.y = 0f;
            if (d.sqrMagnitude > rr) continue;
            if (destroy) { TechFx.Pop(b.transform.position, 0.7f, TechFx.Cyan); b.Cancel(); }   // v203 거품에 닿아 톡
            else if (slowedBolts.Add(b)) { b.SlowBy(1f - Mathf.Clamp01(node.g2 / 100f)); TechFx.Pop(b.transform.position, 0.45f, TechFx.Purple); }
        }
        var shots = new List<Projectile>(Projectile.Live);
        foreach (Projectile p in shots)
        {
            if (p == null || !p.FromMob) continue;
            Vector3 d = p.transform.position - c; d.y = 0f;
            if (d.sqrMagnitude > rr) continue;
            if (destroy) { TechFx.Pop(p.transform.position, 0.7f, TechFx.Cyan); p.Cancel(); }
            else if (slowedShots.Add(p)) { p.speed *= 1f - Mathf.Clamp01(node.g2 / 100f); TechFx.Pop(p.transform.position, 0.45f, TechFx.Purple); }
        }
        if (slowedBolts.Count > 200) slowedBolts.Clear();
        if (slowedShots.Count > 200) slowedShots.Clear();
    }
    private static readonly HashSet<EnemyBolt> slowedBolts = new HashSet<EnemyBolt>();
    private static readonly HashSet<Projectile> slowedShots = new HashSet<Projectile>();

    private void BurnZone(float dps)
    {
        if (dps <= 0f || sup == null) return;
        foreach (Health h in Mobs(transform.position, sup.range)) StatusEffects.Apply(h, StatusType.Burn, dps, 1.5f);
    }

    // v206 취약·산성 장판 안의 몹, 방어막 안의 포탑·플레이어에 아이콘
    private void AuraTick()
    {
        if (sup == null || node == null) return;
        string g = G;
        if (g == "Vulnerable" || g == "Furnace" || g == "BBQ" || g == "Acid" || g == "Melt")
        {
            Aura a = g == "Acid" || g == "Melt" ? Aura.Acid : Aura.Vuln;
            float dur = g == "Furnace" || g == "BBQ" ? 1.3f : 0.6f;
            foreach (Health h in Mobs(transform.position, sup.range)) AuraMarks.Mark(h, a, dur);
        }
        else if (g == "Barrier" || g == "Bubble") MarkAllies(Aura.Shield, 0.6f);
    }

    private void MarkAllies(Aura a, float dur)
    {
        int n = Physics.OverlapSphereNonAlloc(transform.position, sup.range, buf, TowerMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Health h = buf[i] != null ? buf[i].GetComponentInParent<Health>() : null;
            if (h != null && h.transform != transform) AuraMarks.Mark(h, a, dur);
        }
        Transform p = Player();
        if (p != null && (p.position - transform.position).sqrMagnitude <= sup.range * sup.range && p.TryGetComponent(out Health ph)) AuraMarks.Mark(ph, a, dur);
    }

    private void HealPlayers(float ratio)
    {
        if (ratio <= 0f || sup == null) return;
        Transform p = Player();
        if (p == null || (p.position - transform.position).sqrMagnitude > sup.range * sup.range) return;
        if (p.TryGetComponent(out Health hh)) AuraMarks.Mark(hh, Aura.Heal, Mathf.Max(0.5f, sup.EffectiveInterval) + 0.3f);
        if (p.TryGetComponent(out Health h) && !h.IsDead && h.Heal(sup.EffectiveHeal * ratio) > 0f) TechFx.HealPlus(p.position + Vector3.up * 1.4f, 2);   // v203
    }

    private void BuffPlayers(float ratePct, float movePct)
    {
        Transform p = Player();
        float r = sup != null ? sup.range : 6f;
        if (p == null || (p.position - transform.position).sqrMagnitude > r * r) return;
        float until = Time.time + 0.4f;
        if ((ratePct > 0f || movePct > 0f) && p.TryGetComponent(out Health ph)) AuraMarks.Mark(ph, Aura.Buff, 0.5f);
        if (movePct > 0f && p.TryGetComponent(out PlayerController pc))
        {
            pc.AuraSpeedMul = Mathf.Max(pc.AuraSpeedUntil > Time.time ? pc.AuraSpeedMul : 1f, 1f + movePct / 100f);
            pc.AuraSpeedUntil = until;
        }
        if (ratePct > 0f)
            foreach (Weapon w in p.GetComponentsInChildren<Weapon>())
            {
                w.auraRateMul = Mathf.Max(w.auraRateUntil > Time.time ? w.auraRateMul : 1f, 1f + ratePct / 100f);
                w.auraRateUntil = until;
            }
        // v203 힘이 나는 화살표 (스태미너·아드레날린·디스코)
        if ((G == "Stamina" || G == "Adrenaline" || G == "Disco") && Time.time >= nextBuffFx && TechFx.Ambient(p.position, 0.7f))
        {
            nextBuffFx = Time.time + 0.9f;
            TechFx.Icon("arrow", p.position + new Vector3(Random.Range(-0.4f, 0.4f), 0.4f, Random.Range(-0.2f, 0.2f)), 0.26f, Color.white, 1.8f, 0.7f);
        }
    }

    private void BuffTowers(float ratePct)
    {
        if (ratePct <= 0f || sup == null) return;
        int n = Physics.OverlapSphereNonAlloc(transform.position, sup.range, buf, TowerMask, QueryTriggerInteraction.Ignore);
        seen.Clear();
        float until = Time.time + 0.4f;
        bool fx = Time.time >= nextTowerFx && TechFx.Ambient(transform.position, 0.6f);
        int shown = 0;
        for (int i = 0; i < n; i++)
        {
            Health h = buf[i] != null ? buf[i].GetComponentInParent<Health>() : null;
            if (h == null || !seen.Add(h)) continue;
            bool armed = false;
            foreach (Weapon w in h.GetComponentsInChildren<Weapon>())
            {
                w.auraRateMul = Mathf.Max(w.auraRateUntil > Time.time ? w.auraRateMul : 1f, 1f + ratePct / 100f);
                w.auraRateUntil = until;
                armed = true;
            }
            if (armed) AuraMarks.Mark(h, Aura.Buff, 0.5f);   // v206 연사 버프 아이콘
            if (fx && armed && shown < 4) { shown++; TechFx.Icon("arrow", h.transform.position + Vector3.up * 2.3f, 0.24f, Color.white, 1.4f, 0.7f); }   // v203 연사 오름
        }
        if (shown > 0) nextTowerFx = Time.time + 1.4f;
    }

    private void OnWaveStart()
    {
        if (G != "Vending" || node == null) return;
        Transform p = Player();
        float r = sup != null ? sup.range : 6f;
        if (p == null || (p.position - transform.position).sqrMagnitude > r * r) return;
        if (p.TryGetComponent(out Health h) && !h.IsDead) h.Heal(h.maxHealth * node.g2 / 100f);
        PlayerSkills sk = p.GetComponentInChildren<PlayerSkills>();
        if (sk == null) sk = FindFirstObjectByType<PlayerSkills>();
        if (sk != null) for (int i = 0; i < PlayerSkills.SlotCount; i++) { PlayerSkills.Skill s = sk.GetSlot(i); if (s != null) s.readyTime = 0f; }
        // v203 자판기에서 캔이 덜컹 튀어나와 플레이어에게 날아감
        TechFx.Fly("can", transform.position + Vector3.up * 1.6f, p, 0.7f, 2.2f, 0.26f, land =>
        {
            TechFx.Pop(land + Vector3.up * 1.2f, 0.9f, new Color(1f, 0.45f, 0.4f));
            if (p != null) TechFx.HealPlus(p.position + Vector3.up * 1.5f, 3);
        });
        AugmentManager.Toast("자판기 포탑: 덜컹! 스킬 쿨타임 초기화 + 회복");
        Sfx.Play("UI/UI_Click", 0.7f);
    }

    private void OnPlayerReload(Weapon w)
    {
        if (w == null || node == null || (G != "Supply" && G != "Vending") || sup == null) return;
        Transform p = Player();
        if (p == null || !w.transform.IsChildOf(p)) return;
        if ((p.position - transform.position).sqrMagnitude > sup.range * sup.range) return;
        w.FinishReloadNow();
        TechFx.Icon("ammo", p.position + Vector3.up * 1.9f, 0.36f);   // v203 탄약 상자 톡
        TechFx.Embers(p.position + Vector3.up * 1.8f, 3, TechFx.Gold, 0.3f);
    }

    // 부활 비콘: 플레이어가 쓰러지는 순간 범위 안에 비콘이 있으면 한 판 한 번 되살림
    public static bool TryBeaconRevive(Health h)
    {
        if (beaconUsed || h == null) return false;
        foreach (TurretTech t in Live)
        {
            if (t == null || t.node == null || t.node.gimmick != "Beacon" || t.sup == null) continue;
            if ((h.transform.position - t.transform.position).sqrMagnitude > t.sup.range * t.sup.range) continue;
            beaconUsed = true;
            h.SetCurrentHealth(h.maxHealth * Mathf.Clamp(t.node.g3, 10f, 100f) / 100f);
            TechFx.Beacon(h.transform.position);   // v203 빛기둥 + 깃털
            AugmentManager.Toast("부활 비콘 작동! (이번 판 1번)");
            return true;
        }
        return false;
    }

    // ================= 도우미 =================
    private TurretTech BestBarrierFor(Health v)
    {
        TurretTech best = null; float bp = -1f;
        foreach (TurretTech t in Live)
        {
            if (t == null || t.node == null || (t.G != "Barrier" && t.G != "Bubble") || t.sup == null) continue;
            if ((v.transform.position - t.transform.position).sqrMagnitude > t.sup.range * t.sup.range) continue;
            if (t.node.g1 > bp) { bp = t.node.g1; best = t; }
        }
        return best;
    }
    private TurretTech BestAmpFor(Health v)
    {
        TurretTech best = null; float bp = -1f;
        foreach (TurretTech t in Live)
        {
            if (t == null || t.node == null || t.sup == null) continue;
            string g = t.G;
            if (g != "Vulnerable" && g != "Furnace" && g != "BBQ" && g != "Acid" && g != "Melt") continue;
            if ((v.transform.position - t.transform.position).sqrMagnitude > t.sup.range * t.sup.range) continue;
            float score = t.node.g1 + ((g == "Acid" || g == "Melt") ? t.node.g2 * 0.2f : 0f);
            if (score > bp) { bp = score; best = t; }
        }
        return best;
    }
    private bool IsFirstSmoke()
    {
        foreach (TurretTech t in Live) if (t != null && t.node != null && t.G == "Smoke") return t == this;
        return false;
    }
    private static bool StunReady(Health h)
    {
        if (stunLock.Count > 256) stunLock.Clear();
        if (stunLock.TryGetValue(h, out float until) && Time.time < until) return false;
        stunLock[h] = Time.time + 1.5f;
        return true;
    }
    private static bool IsBoss(Health h)
    {
        MobAI m = h.GetComponent<MobAI>();
        string c = m != null ? m.Code : "";
        return !string.IsNullOrEmpty(c) && c.StartsWith("MB");
    }
    private static Transform Player() => GameManager.Instance != null ? GameManager.Instance.playerTransform : null;
    private static SpriteRenderer BodyOf(Health h) { MobAI m = h != null ? h.GetComponent<MobAI>() : null; return m != null ? m.BodySprite : null; }
    private static Vector3 Ground(Vector3 p) => new Vector3(p.x, TechFx.FloorAt(p), p.z);   // v203 실제 바닥 높이 (포탑 무시)

    private void Hit(Health h, float dmg, float pen)
    {
        if (h == null || h.IsDead || dmg <= 0f) return;
        bool prev = inGimmick; inGimmick = true;
        h.TakeDamage(dmg, pen, transform);
        inGimmick = prev;
    }

    // 범위 안 몹 (복사본 배열: 피해를 주는 동안 다른 기믹이 목록을 다시 채워도 안전)
    private static Health[] Mobs(Vector3 c, float r)
    {
        found.Clear(); seen.Clear();
        int n = Physics.OverlapSphereNonAlloc(c, r, buf, MobMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Health h = buf[i] != null ? buf[i].GetComponentInParent<Health>() : null;
            if (h != null && !h.IsDead && seen.Add(h)) found.Add(h);
        }
        return found.ToArray();
    }

    public static void Boom(Vector3 c, float r, Color? tint)
    {
        const string fx = "Fx_shell_explosion";
        if (PixelFx.Has(fx))
        {
            Camera cam = Camera.main;
            Vector3 p = c + Vector3.up * 0.3f + (cam != null ? -cam.transform.forward * 0.3f : Vector3.zero);
            PixelFx.Play(fx, p, Vector3.zero, r * 2f / (PixelFx.CellWidth(fx) * 0.875f), null, 1f, 1f, tint);
        }
        else HitEffects.Slash(c + Vector3.up * 0.3f, r, 360f, false, tint ?? new Color(1f, 0.6f, 0.3f, 0.8f), 0.25f);
        if (r >= 1.5f) GroundMarks.Scorch(c, r);
        if (TechFx.Ambient(c, 0.75f)) ExplosionDebris.Burst(c, r, 0.3f);   // v203 흙·돌 파편과 불티 조금 (물리)
        Sfx.Play("Gun/Frag_Explode", tint.HasValue ? 0.3f : 0.4f, 0.12f);
    }

    // ================= 계속 나오는 이펙트 (v203, 판정 없음) =================
    // 충전 빛 알갱이·코일 전기 튐·장판 오라·디스코. 화면 밖이거나 조각이 많으면 건너뜀
    private void UpdateFx(float now)
    {
        if (!TechFx.Enabled || node == null) return;
        switch (G)
        {
            case "PierceCharge":
                if (node.g2 > 0f && ai != null && ai.CurrentTarget != null && now >= nextCharge)
                {
                    int n = Mathf.Max(2, Mathf.RoundToInt(node.g2));
                    Weapon mw = MainWeapon;
                    if ((shotCount + 1) % n == 0 && mw != null)
                    {
                        nextCharge = now + 0.05f;
                        Vector3 m = mw.muzzle != null ? mw.muzzle.position : mw.transform.position;
                        if (TechFx.Ambient(m, 0.8f)) TechFx.ChargeSpark(m, 0.7f, TechFx.Cyan);
                    }
                }
                break;
            case "Tesla":
            case "Pulse":
                if (now >= nextCrackle)
                {
                    nextCrackle = now + Random.Range(0.5f, 1.1f) * (G == "Tesla" ? 1f : 1.6f);
                    Vector3 top = transform.position + Vector3.up * 2.1f;
                    if (TechFx.Ambient(top, 0.6f))
                    {
                        Vector3 o = Random.onUnitSphere * 0.7f; o.y = Mathf.Abs(o.y) * 0.6f;
                        TechFx.Bolt(top, top + o, TechFx.Cyan, 0.04f, 0.12f);
                    }
                }
                break;
        }
        if (sup != null && now >= nextAmbient) AmbientFx(now);
    }

    private void AmbientFx(float now)
    {
        nextAmbient = now + 0.15f;
        string g = G;
        bool field = g == "Vulnerable" || g == "Furnace" || g == "BBQ" || g == "Acid" || g == "Melt" || g == "TimeWarp" || g == "SlowMo" || g == "Disco";
        if (!field || !TechFx.Ambient(transform.position, 0.55f)) return;
        float r = sup.range;
        if (g == "Disco") { DiscoFx(now, r); return; }   // 디스코 조명은 포탑 자체 연출이라 늘 켬
        // v206 범위 장판 이펙트는 마우스를 올렸거나 골랐을 때만 (받는 몹은 체력 바 옆 아이콘으로 보임)
        if (!SupportTower.ShowRange(gameObject)) return;
        // 범위가 10m 넘으면 한 개로는 안 보임 → 타워 근처 1개 + 범위 전체 1개
        FieldFx(g, r * 0.4f);
        FieldFx(g, r * 0.9f);
    }

    private void FieldFx(string g, float rad)
    {
        Vector2 o = Random.insideUnitCircle * rad;
        Vector3 p = new Vector3(transform.position.x + o.x, floorY + 0.05f, transform.position.z + o.y);
        switch (g)
        {
            case "Vulnerable": TechFx.Embers(p + Vector3.up * 0.2f, 1, TechFx.Ember, 0.1f); break;
            case "Furnace":
            case "BBQ":
                if (Random.value < 0.5f) TechFx.Flame(p, Random.Range(0.4f, 0.6f), Vector3.up * 0.4f);
                else TechFx.Embers(p + Vector3.up * 0.2f, 1, TechFx.Ember, 0.1f);
                break;
            case "Acid":
            case "Melt":
                TechFx.Pop(p + Vector3.up * 0.1f, Random.Range(0.35f, 0.55f), TechFx.Acid, Vector3.up * 0.6f);
                if (g == "Melt" && Random.value < 0.3f) TechFx.Puff(p, 0.6f, new Color(0.7f, 0.95f, 0.6f, 0.7f), Vector3.up * 0.7f, 1.4f);
                break;
            case "TimeWarp":
            case "SlowMo":
                TechFx.Sprite("px", p + Vector3.up * 0.3f, 0.09f).Tint(TechFx.Purple).Vel(Vector3.up * 0.45f).Life(1.2f).Fade(0.3f, 0.5f).Go();
                break;
        }
    }

    private void DiscoFx(float now, float r)
    {
        if (now >= discoUntil)
        {
            discoUntil = now + 4f;
            for (int i = 0; i < 3; i++)
                TechFx.Orbit(transform, "spot", r * 0.45f, i * 120f, i % 2 == 0 ? 55f : -40f, 1.8f,
                    Color.HSVToRGB(Mathf.Repeat(now * 0.2f + i / 3f, 1f), 0.6f, 1f), 4f);
        }
        if (now >= nextNote)
        {
            nextNote = now + 0.5f;
            TechFx.Icon("note", transform.position + Vector3.up * 2.2f + new Vector3(Random.Range(-0.5f, 0.5f), 0f, Random.Range(-0.3f, 0.3f)), 0.3f,
                Color.HSVToRGB(Random.value, 0.55f, 1f), 1.3f, 1.2f);
        }
    }

    // 쏠 때 나오는 이펙트 (판정 없음): 제압 사격 흙 튀김·소이탄 불티·미니건 과열 연기·대물 저격 총구 제퇴기 연기
    private void ShotFx(Vector3 from, Transform tgt)
    {
        if (!TechFx.Enabled) return;
        float now = Time.time;
        switch (G)
        {
            case "Suppress":
            case "MultiTarget":
            case "Pellets":
            case "PelletsStun":
                if (tgt != null && now >= nextFx && TechFx.Ambient(tgt.position, 0.7f))
                {
                    nextFx = now + 0.07f;
                    bool shotgun = G == "Pellets" || G == "PelletsStun";
                    Vector2 o = Random.insideUnitCircle * (shotgun ? 0.4f : 0.9f);
                    TechFx.Dirt(new Vector3(tgt.position.x + o.x, floorY, tgt.position.z + o.y), shotgun ? 1f : 0.75f);
                }
                break;
            case "Burn":
                if (tgt != null && now >= nextFx && TechFx.Ambient(tgt.position, 0.7f))
                {
                    nextFx = now + 0.1f;
                    TechFx.Embers(tgt.position + Vector3.up * 0.5f, 2, TechFx.Ember, 0.35f);
                }
                break;
            case "SpinUp":
            case "SpinUpParty":
                if (spin > 0.8f && now >= nextFx && TechFx.Ambient(from, 0.7f))
                {
                    nextFx = now + 0.22f;
                    TechFx.Puff(from + Vector3.up * 0.1f, 0.4f, SmokeGray, Vector3.up * 0.9f, 1.6f);
                    TechFx.Embers(from, 1, TechFx.Ember, 0.12f);
                }
                break;
            case "ArmorPierce":
            case "Execute":
            case "HeadHunter":
            case "PierceN":
            case "Trinity":
                if (tgt != null && TechFx.Ambient(from, 0.8f))
                {
                    Vector3 d = tgt.position - from; d.y = 0f;
                    if (d.sqrMagnitude > 0.01f)
                    {
                        d.Normalize();
                        Vector3 side = Vector3.Cross(Vector3.up, d);
                        TechFx.Puff(from + side * 0.15f, 0.55f, SmokeGray, side * 3f + Vector3.up * 0.4f, 1.7f);
                        TechFx.Puff(from - side * 0.15f, 0.55f, SmokeGray, -side * 3f + Vector3.up * 0.4f, 1.7f);
                    }
                }
                break;
        }
    }
}
