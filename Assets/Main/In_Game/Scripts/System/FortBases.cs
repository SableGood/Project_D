using System.Collections.Generic;
using UnityEngine;

// v201 거점 고르기 + 지형 효과 (거점 후보 배치 시안 4안 → 실제 적용)
//  - 출동 준비 화면에서 W·S(↑↓)로 거점 A~E를 고름 → 카메라가 그 거점을 비추고, 시작 위치·처음 입구 벽이 그곳으로
//  - 처음 입구 벽: 거점의 입구마다 하나 (A·B는 입구 2개 → 벽 2개, 나머지는 1개). 벽은 모두 합쳐 FortWall.MaxWalls개까지
//  - 지형 효과 (고른 거점에만)
//      A 서쪽 협곡   길목: 입구 앞에서 몹 이동 속도 -20%
//      B 남서 폐허   폐허 자재: 벽 짓기·강화·수리 비용 -30% (FortWall·WallBuilder)
//      C 남쪽 요새   해자: 뒤와 옆이 물이라 몹이 입구로만 옴 (지형 그대로, 따로 효과 없음)
//      D 남동 바위굴 은신처: 거점 안에서 받는 피해 -20% (맞은 만큼 일부를 바로 채움)
//      E 동쪽 바위 요새 바위 기둥: 벽 체력 +50% (FortWall)
//  - 고른 거점은 다음 판에도 기억 (PlayerPrefs)
public class FortBases : MonoBehaviour
{
    public class Info
    {
        public string id, name, clock, effect, pros, cons, jobs;
        public int entrances;
    }

    public static readonly Info[] All =
    {
        new Info { id = "A", name = "서쪽 협곡", clock = "9시", entrances = 2, effect = "길목: 입구 앞에서 몹 이동 속도 -20%",
                   pros = "몹이 줄지어 느려져 범위 공격·관통이 잘 먹힘", cons = "10시 스폰과 가까워 몹이 가장 빨리 옴", jobs = "대통령 · 졷 윅" },
        new Info { id = "B", name = "남서 폐허", clock = "7~8시", entrances = 2, effect = "폐허 자재: 벽 짓기·강화·수리 비용 -30%",
                   pros = "포탑 자리가 가장 넓음", cons = "입구가 북·동 두 방향이라 몹이 갈라져 옴", jobs = "공돌이 · 학생" },
        new Info { id = "C", name = "남쪽 요새", clock = "6시", entrances = 1, effect = "해자: 뒤와 옆이 물이라 몹이 입구로만 옴",
                   pros = "처음 하는 사람이 고르기 쉬운 기본형", cons = "따로 효과 없음. 모든 몹이 정면 입구 하나로 몰림", jobs = "돈 많은 백수 · 사업가" },
        new Info { id = "D", name = "남동 바위굴", clock = "4~5시", entrances = 1, effect = "은신처: 거점 안에서 받는 피해 -20%",
                   pros = "스폰에서 가장 멀고 버티기 좋음", cons = "포탑 자리 좁음", jobs = "졷 윅 · 사업가" },
        new Info { id = "E", name = "동쪽 바위 요새", clock = "3시", entrances = 1, effect = "바위 기둥: 벽 체력 +50%",
                   pros = "벽이 잘 안 무너져 혼자서도 오래 버팀", cons = "포탑 자리가 가장 좁음. 2시 스폰과 가까움", jobs = "헬스 중독자" },
    };

    public const string PrefKey = "ProjectD_FortBase";
    public const int DefaultIndex = 2;   // C 남쪽 요새
    public static float ChokeSlow = 0.2f, ChokeRadius = 2.6f, DenDamageCut = 0.2f;

    public static int Home { get; private set; } = DefaultIndex;
    public static Info HomeInfo => All[Mathf.Clamp(Home, 0, All.Length - 1)];
    public static float WallCostMul => FortLayout.Active && HomeInfo.id == "B" ? 0.7f : 1f;
    public static float WallHpMul => FortLayout.Active && HomeInfo.id == "E" ? 1.5f : 1f;
    public static int SavedChoice => Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, DefaultIndex), 0, All.Length - 1);

    private static FortBases runner;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Home = DefaultIndex; runner = null; }

    // 거점 고르기: 시작 위치 + 처음 입구 벽 (게임 시작 전·출동 준비 화면에서)
    public static void Select(int index)
    {
        Home = Mathf.Clamp(index, 0, All.Length - 1);
        PlayerPrefs.SetInt(PrefKey, Home);
        if (!FortLayout.Active) return;
        string id = HomeInfo.id;
        int z = FortLayout.ZoneIndex(id);
        Vector3 start = id == "C" || z < 0 ? FortLayout.DefaultStart : FortLayout.Zones[z].center;
        FortLayout.SetHome(z, start);

        // 처음 입구 벽: C는 배치 파일의 wall 줄, 나머지는 그 거점의 slot 줄
        bool first = true;
        if (id == "C" || z < 0)
        {
            FortWall.Create(FortLayout.WallPos, FortLayout.WallYaw, FortLayout.WallLength);
        }
        else
        {
            foreach (var s in FortLayout.Slots)
            {
                if (s.zone != id) continue;
                if (first) FortWall.Create(s.pos, s.yaw, s.len);
                else if (FortWall.All.Count < FortWall.MaxWalls) FortWall.Add(s.pos, s.yaw, s.len, false, 0);
                first = false;
            }
            if (first) FortWall.Create(FortLayout.WallPos, FortLayout.WallYaw, FortLayout.WallLength);   // slot이 없으면 예전 자리
        }

        if (runner == null)
        {
            runner = new GameObject("FortBases").AddComponent<FortBases>();
        }
        runner.Rebuild();
    }

    // ================= 효과 =================
    private readonly List<Vector3> chokes = new List<Vector3>();
    private readonly List<LineRenderer> marks = new List<LineRenderer>();
    private float nextTick;
    private static readonly Collider[] buf = new Collider[64];
    private static Material markMat;

    void OnEnable() { Health.AnyDamagedBy += OnAnyDamaged; }
    void OnDisable() { Health.AnyDamagedBy -= OnAnyDamaged; }

    private void Rebuild()
    {
        chokes.Clear();
        foreach (LineRenderer lr in marks) if (lr != null) Destroy(lr.gameObject);
        marks.Clear();
        if (HomeInfo.id != "A") return;
        int z = FortLayout.ZoneIndex("A");
        if (z < 0) return;
        Vector3 c = FortLayout.Zones[z].center;
        foreach (var s in FortLayout.Slots)
        {
            if (s.zone != "A") continue;
            Vector3 outward = s.pos - c; outward.y = 0f;
            if (outward.sqrMagnitude < 0.01f) outward = Vector3.forward;
            Vector3 p = s.pos + outward.normalized * 2.2f;
            chokes.Add(p);
            marks.Add(Ring(p, ChokeRadius));
        }
    }

    void Update()
    {
        if (chokes.Count == 0 || Time.time < nextTick) return;
        nextTick = Time.time + 0.3f;
        int mask = LayerMask.GetMask("Mob");
        foreach (Vector3 p in chokes)
        {
            int n = Physics.OverlapSphereNonAlloc(p, ChokeRadius, buf, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (buf[i] != null) MobAI.TryApplySlow(buf[i], ChokeSlow, 0.5f);
        }
    }

    // D 은신처: 거점 안의 플레이어가 맞으면 일부를 바로 채움
    private void OnAnyDamaged(Health victim, float damage, Transform attacker)
    {
        if (victim == null || damage <= 0f || victim.IsDead || HomeInfo.id != "D" || Health.DotTick) return;
        if (victim.GetComponent<PlayerController>() == null) return;
        int z = FortLayout.ZoneIndex("D");
        if (z < 0 || !FortLayout.InZone(z, victim.transform.position, 0.5f)) return;
        victim.Heal(damage * DenDamageCut);
    }

    // 바닥에 옅은 주황 원 (길목 표시)
    private LineRenderer Ring(Vector3 c, float r)
    {
        if (markMat == null) markMat = new Material(Shader.Find("Sprites/Default"));
        var go = new GameObject("ChokeMark");
        go.layer = 2;
        go.transform.SetParent(transform, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = markMat;
        lr.useWorldSpace = true;
        lr.loop = true;
        const int seg = 40;
        lr.positionCount = seg;
        for (int i = 0; i < seg; i++)
        {
            float a = i * Mathf.PI * 2f / seg;
            lr.SetPosition(i, c + new Vector3(Mathf.Cos(a) * r, 0.08f, Mathf.Sin(a) * r));
        }
        lr.widthMultiplier = 0.08f;
        lr.startColor = lr.endColor = new Color(1f, 0.62f, 0.3f, 0.45f);
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }
}
