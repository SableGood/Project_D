using System.Collections.Generic;
using UnityEngine;

// v191 실험 재능 10종 (Augment_Data X01~X10). PlayerAugments가 플레이어에 자동으로 붙임
//  효과 이름(Augment_Data '효과' 열)과 수치:
//   도박사격(수치1 최소 피해%, 수치2 최대 피해%)        : 한 발마다 피해 배율이 무작위
//   벼랑끝(수치1 잃은 체력 1%당 피해%, 수치2 최대 %)     : 체력이 낮을수록 강해짐
//   장전가속(수치1 연사%, 수치2 시간)                    : 재장전을 시작하면 잠깐 연사력 증가
//   연속처치(수치1 처치당 피해%, 수치2 최대 중첩, 수치3 유지 시간) : 끊기지 않고 잡을수록 강해짐
//   포탑흡혈(수치1 포탑 피해의 회복%, 수치2 초당 최대)   : 포탑이 준 피해로 플레이어 회복
//   정전기(수치1 충전 거리m, 수치2 번개 피해, 수치3 대상 수) : 걸어서 충전한 번개를 다음 한 발에 실어 보냄
//   이자(수치1 보유 골드%, 수치2 최대 골드)              : 웨이브 시작마다 보유 골드에 이자
//   거물사냥(수치1 엘리트·보스 추가 피해%)               : 엘리트·보스에게 준 피해의 일부를 한 번 더
//   첫발강화(수치1 피해%)                                : 재장전 뒤 첫 발이 강해짐
//   위기둔화(수치1 둔화%, 수치2 반경, 수치3 시간, 쿨타임) : 체력이 30% 아래로 떨어지면 주변 적이 크게 느려짐
//  '위력 증가'(A034)는 수치에 곱해짐. 중복 가능한 것은 수치가 더해짐 (최대 중복은 시트)
public class TalentLab : MonoBehaviour
{
    public static TalentLab Instance { get; private set; }
    private static TalentLab I => Instance;

    public const string Gamble = "도박사격", Brink = "벼랑끝", ReloadRush = "장전가속", Streak = "연속처치",
        TurretLeech = "포탑흡혈", Static = "정전기", Interest = "이자", BigGame = "거물사냥",
        FreshMag = "첫발강화", PanicSlow = "위기둔화";

    private static readonly HashSet<string> known = new HashSet<string>
    { Gamble, Brink, ReloadRush, Streak, TurretLeech, Static, Interest, BigGame, FreshMag, PanicSlow };
    public static bool IsKnown(string effect) => known.Contains(effect);

    // ---- 합산 값 ----
    private float gambleMin, gambleMax, brinkPer, brinkMax, rushRate, rushTime;
    private float streakPer, streakTime; private int streakMax;
    private float leechPct, leechCap, staticDist, staticDmg; private int staticCount;
    private float interestPct, interestCap, bigPct, freshPct, panicPct, panicR, panicTime, panicCd;

    // ---- 상태 ----
    private int seenCount = -1;
    private float rushUntil, streakUntil, leechWindow, leechInWindow, walked, panicReady;
    private int streak;
    private bool staticCharged, freshPending, lastWave, wasLow;
    private Vector3 lastPos;
    private PlayerAugments pa;
    private Health health;
    private static readonly Collider[] buf = new Collider[48];

    // ===== 다른 스크립트가 읽는 값 =====
    public static float DamageMul
    {
        get
        {
            if (I == null) return 1f;
            float m = 1f;
            if (I.brinkPer > 0f && I.health != null && I.health.maxHealth > 0f)
            {
                float lost = 100f * (1f - Mathf.Clamp01(I.health.CurrentHealth / I.health.maxHealth));
                m *= 1f + Mathf.Min(I.brinkMax, lost * I.brinkPer) / 100f;
            }
            if (I.streakPer > 0f && Time.time < I.streakUntil) m *= 1f + I.streakPer * I.streak / 100f;
            return m;
        }
    }
    public static float FireRateMul => I != null && I.rushRate > 0f && Time.time < I.rushUntil ? 1f + I.rushRate / 100f : 1f;
    public static int StreakStacks => I != null && Time.time < I.streakUntil ? I.streak : 0;
    public static bool StaticCharged => I != null && I.staticCharged;

    // 한 발 쏠 때마다 (TalentExtra.ConsumeShot에서 부름). 반환값: 이번 발 피해 배율
    public static float ConsumeShot()
    {
        if (I == null) return 1f;
        float m = 1f;
        if (I.gambleMax > 0f) m *= Random.Range(I.gambleMin, I.gambleMax) / 100f;
        if (I.freshPending) { I.freshPending = false; m *= 1f + I.freshPct / 100f; }
        if (I.staticCharged) { I.staticCharged = false; I.pendingStatic = true; }
        return m;
    }
    private bool pendingStatic;

    // ===== 수명 =====
    void Awake()
    {
        Instance = this;
        pa = GetComponent<PlayerAugments>();
        health = GetComponent<Health>();
        lastPos = transform.position;
    }
    void OnEnable()
    {
        Health.AnyDamagedBy += OnAnyDamaged;
        Weapon.PlayerReloadStarted += OnReload;
    }
    void OnDisable()
    {
        Health.AnyDamagedBy -= OnAnyDamaged;
        Weapon.PlayerReloadStarted -= OnReload;
        if (Instance == this) Instance = null;
    }

    private void Recalculate()
    {
        gambleMin = gambleMax = brinkPer = brinkMax = rushRate = rushTime = 0f;
        streakPer = streakTime = 0f; streakMax = 0;
        leechPct = leechCap = staticDist = staticDmg = 0f; staticCount = 0;
        interestPct = interestCap = bigPct = freshPct = panicPct = panicR = panicTime = panicCd = 0f;
        if (pa == null) return;
        float p = PlayerAugments.Power;
        foreach (AugmentData a in pa.Acquired)
        {
            float v1 = a.value1, v2 = a.value2, v3 = a.value3;
            switch (a.effect)
            {
                case Gamble: gambleMin = v1 > 0 ? v1 : 50f; gambleMax = Mathf.Max(gambleMax, (v2 > 0 ? v2 : 200f) * p); break;
                case Brink: brinkPer += (v1 > 0 ? v1 : 1f) * p; brinkMax += (v2 > 0 ? v2 : 60f) * p; break;
                case ReloadRush: rushRate += v1 * p; rushTime = Mathf.Max(rushTime, v2 > 0 ? v2 : 3f); break;
                case Streak: streakPer += v1 * p; streakMax = Mathf.Max(streakMax, Mathf.RoundToInt(v2 > 0 ? v2 : 10f)); streakTime = Mathf.Max(streakTime, v3 > 0 ? v3 : 3f); break;
                case TurretLeech: leechPct += v1 * p; leechCap = Mathf.Max(leechCap, (v2 > 0 ? v2 : 5f) * p); break;
                case Static: staticDist = v1 > 0 ? (staticDist > 0 ? Mathf.Min(staticDist, v1) : v1) : 10f; staticDmg += v2 * p; staticCount = Mathf.Max(staticCount, Mathf.RoundToInt(v3 > 0 ? v3 : 4f)); break;
                case Interest: interestPct += v1 * p; interestCap += (v2 > 0 ? v2 : 150f) * p; break;
                case BigGame: bigPct += v1 * p; break;
                case FreshMag: freshPct += v1 * p; break;
                case PanicSlow: panicPct = Mathf.Max(panicPct, v1 * p); panicR = Mathf.Max(panicR, v2 > 0 ? v2 : 8f); panicTime = Mathf.Max(panicTime, v3 > 0 ? v3 : 3f); panicCd = a.cooldown > 0 ? a.cooldown : 30f; break;
            }
        }
    }

    void Update()
    {
        if (pa != null && pa.Acquired.Count != seenCount) { seenCount = pa.Acquired.Count; Recalculate(); }

        // 이자: 웨이브가 시작될 때
        bool wave = WaveManager.IsWaveActive;
        if (wave && !lastWave && interestPct > 0f && GoldManager.Instance != null)
        {
            int gain = Mathf.Min(Mathf.RoundToInt(interestCap), Mathf.FloorToInt(GoldManager.Instance.Gold * interestPct / 100f));
            if (gain > 0) { GoldManager.Instance.Add(gain); AugmentManager.Toast($"이자 +{gain} 골드"); }
        }
        lastWave = wave;

        // 정전기: 걸은 거리만큼 충전
        Vector3 d = transform.position - lastPos; d.y = 0f;
        lastPos = transform.position;
        if (staticDmg > 0f && !staticCharged && d.sqrMagnitude < 4f)
        {
            walked += d.magnitude;
            if (walked >= Mathf.Max(1f, staticDist)) { walked = 0f; staticCharged = true; }
        }

        // 연속 처치: 시간이 지나면 초기화
        if (streak > 0 && Time.time >= streakUntil) streak = 0;

        // 위기 둔화: 체력이 30% 아래로 처음 떨어질 때
        if (panicPct > 0f && health != null && health.maxHealth > 0f)
        {
            bool low = health.CurrentHealth > 0f && health.CurrentHealth / health.maxHealth < 0.3f;
            if (low && !wasLow && Time.time >= panicReady)
            {
                panicReady = Time.time + panicCd;
                int n = Physics.OverlapSphereNonAlloc(transform.position, panicR, buf, LayerMask.GetMask("Mob"), QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) MobAI.TryApplySlow(buf[i], panicPct / 100f, panicTime);
                HitEffects.Slash(transform.position + Vector3.up * 0.2f, panicR, 360f, false, new Color(0.55f, 0.8f, 1f, 0.8f), 0.5f);
                AugmentManager.Toast("위기 둔화!");
            }
            wasLow = low;
        }
    }

    private void OnReload(Weapon w)
    {
        if (rushRate > 0f) rushUntil = Time.time + rushTime;
        if (freshPct > 0f) freshPending = true;
    }

    private void OnAnyDamaged(Health victim, float damage, Transform attacker)
    {
        if (victim == null || damage <= 0f || Health.DotTick) return;
        MobAI mob = victim.GetComponent<MobAI>();
        if (mob == null) return;
        bool byPlayer = attacker != null && attacker == transform;
        bool talent = TalentEffects.InTalentDamage;

        // 포탑 흡혈
        if (leechPct > 0f && attacker != null && health != null && (attacker.GetComponentInParent<TurretAI>() != null || attacker.GetComponentInChildren<TurretAI>() != null))
        {
            if (Time.time - leechWindow >= 1f) { leechWindow = Time.time; leechInWindow = 0f; }
            float h = Mathf.Min(damage * leechPct / 100f, leechCap - leechInWindow);
            if (h > 0f) { health.Heal(h); leechInWindow += h; }
        }
        if (!byPlayer || talent) return;

        // 정전기: 충전된 발이 맞으면 번개
        if (pendingStatic) { pendingStatic = false; TalentEffects.LightningFrom(victim, staticDmg, staticCount); }

        // 거물 사냥: 엘리트·보스
        if (bigPct > 0f)
        {
            string code = mob.Code ?? "";
            if (code.StartsWith("ME") || code.StartsWith("MB")) TalentEffects.DealTalentDamage(victim, damage * bigPct / 100f);
        }

        // 연속 처치
        if (streakPer > 0f && victim.CurrentHealth <= 0f && !victim.IsDead)
        {
            streak = Mathf.Min(streakMax, (Time.time < streakUntil ? streak : 0) + 1);
            streakUntil = Time.time + streakTime;
        }
    }
}
