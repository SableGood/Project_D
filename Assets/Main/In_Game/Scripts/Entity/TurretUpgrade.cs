using System.Collections.Generic;
using UnityEngine;

// v176 포탑 강화 → v194 A/B 시안 → v200 포탑 테크 트리 (TurretTree + TurretParts + TurretTech)
//  1단계(지을 때) → 2단계 두 갈래 → 3단계 두 갈래 → 4단계 완성형. 포탑을 고르고 E(첫 갈래)·F(두 번째 갈래)
//  - 능력치: 노드의 공격력·연사·사거리·체력 배율을 단계마다 곱함 (체력 비율 유지)
//  - 모양: 단계마다 머리가 조금씩 커짐(StageScale) + 노드별 부품(TurretParts)
//    v204 갈래 색(StageTint) 없앰 → 머리는 계열 색 그대로, 부품도 계열 색 명암 (익살 포탑만 원래 색)
//  - 기믹: TurretTech (노드의 '기믹' 칸)
//  - 풀로 돌아갈 때(비활성) 모양을 되돌리고 부품을 지우고 이 컴포넌트를 지움 → 다시 지으면 1단계
//    (무기·체력·지원 범위는 TurretAI/SupportTower.OnEnable이 데이터로 다시 채움)
//  - 멀티 대비: 상태는 Apply 한 곳에서만 바뀜
public class TurretUpgrade : MonoBehaviour
{
    public static readonly float[] StageScale = { 1f, 1f, 1.06f, 1.12f, 1.2f };
    public static readonly float[] StageTint = { 0f, 0f, 0f, 0f, 0f };   // v204 0 = 갈래 색 안 입힘 (예전 0.22·0.36·0.5)

    public string NodeCode { get; private set; }
    public TurretNode Node => TurretTree.Get(NodeCode);

    private TurretAI ai;
    private SupportTower sup;
    private Weapon[] weapons;
    private TurretTech tech;
    private Transform head, partsRoot;
    private Vector3 headScale0;
    private bool inited;
    private readonly List<GameObject> added = new List<GameObject>();
    private readonly List<Renderer> hidden = new List<Renderer>();
    private readonly List<Renderer> tinted = new List<Renderer>();
    private readonly List<Renderer> ownRenderers = new List<Renderer>();
    private struct Spinner { public Transform t; public Vector3 axis; public float speed; }
    private readonly List<Spinner> spinners = new List<Spinner>();
    private struct MuzzleSave { public Transform t; public Vector3 local; }
    private readonly List<MuzzleSave> muzzles = new List<MuzzleSave>();

    // ===== 조회 =====
    public static string CodeOf(GameObject tower)
    {
        if (tower == null) return null;
        TurretAI ai = tower.GetComponentInChildren<TurretAI>(true);
        if (ai != null && ai.myData != null && !string.IsNullOrEmpty(ai.myData.entityCode)) return ai.myData.entityCode;
        SupportTower st = tower.GetComponentInChildren<SupportTower>(true);
        if (st != null && st.myData != null && !string.IsNullOrEmpty(st.myData.entityCode)) return st.myData.entityCode;
        string n = tower.name; int k = n.IndexOf('(');
        return (k > 0 ? n.Substring(0, k) : n).Trim();
    }

    // 지금 단계의 노드 코드 (강화 전이면 포탑 코드)
    public static string NodeOf(GameObject tower)
    {
        if (tower == null) return null;
        TurretUpgrade u = tower.GetComponent<TurretUpgrade>();
        return u != null && !string.IsNullOrEmpty(u.NodeCode) ? u.NodeCode : CodeOf(tower);
    }

    public static List<TurretNode> NextOptions(GameObject tower) => TurretTree.ChildrenOf(NodeOf(tower));
    public static int StageOf(GameObject tower) { TurretNode n = TurretTree.Get(NodeOf(tower)); return n != null ? n.stage : 1; }
    public static bool IsUpgraded(GameObject tower) => tower != null && tower.GetComponent<TurretUpgrade>() != null;

    // 강화 비용 = 그 계열 포탑의 지금 건설 값 × 비용 배율
    public static int CostOf(TurretNode n)
    {
        if (n == null) return 0;
        int basePrice = TowerBuilder.Instance != null ? TowerBuilder.Instance.BuildPriceOf(TurretTree.RootOf(n.code)) : 100;
        return Mathf.Max(1, Mathf.RoundToInt(basePrice * n.costMul));
    }

    // ===== 강화 =====
    public static bool Apply(GameObject tower, TurretNode n)
    {
        if (tower == null || n == null || n.parent != NodeOf(tower)) return false;
        TurretUpgrade u = tower.GetComponent<TurretUpgrade>();
        if (u == null) u = tower.AddComponent<TurretUpgrade>();
        u.Init();
        u.Upgrade(n);
        return true;
    }

    private void Init()
    {
        if (inited) return;
        inited = true;
        ai = GetComponentInChildren<TurretAI>(true);
        sup = GetComponentInChildren<SupportTower>(true);
        weapons = GetComponentsInChildren<Weapon>(true);
        head = ai != null && ai.turretHead != null ? ai.turretHead : (sup != null && sup.spinner != null ? sup.spinner : transform);
        headScale0 = head.localScale;
        foreach (Renderer r in head.GetComponentsInChildren<Renderer>(true)) if (r is MeshRenderer) ownRenderers.Add(r);
        tech = GetComponent<TurretTech>();
        if (tech == null) tech = gameObject.AddComponent<TurretTech>();
    }

    private void Upgrade(TurretNode n)
    {
        NodeCode = n.code;
        if (tech != null) tech.RestoreCooldowns();
        // 능력치 (이전 단계 대비 배율)
        if (weapons != null)
            foreach (Weapon w in weapons)
            {
                if (w == null) continue;
                w.attackDamage = Mathf.Max(1, Mathf.RoundToInt(w.attackDamage * n.dmg));
                w.attackCooldown /= Mathf.Max(0.01f, n.rate);
                w.attackRange *= n.range;
            }
        if (sup != null) sup.range *= n.range;
        if (!Mathf.Approximately(n.hp, 1f) && TryGetComponent(out Health h) && !h.IsDead) h.ScaleMaxHealth(n.hp);

        // v207 선택·올림 외곽선은 재질을 연두 외곽선 복사본으로 바꿔 둠 → 그대로 부품 재질을 따면 연두 외곽선이 남고,
        //  외곽선이 꺼질 때 복사본이 지워져 부품이 보라색(재질 없음)이 됨. 잠깐 끄고 원래 재질로 만든 뒤 다시 켬
        var outs = new List<TowerOutline>();
        foreach (TowerOutline o in GetComponents<TowerOutline>()) if (o.enabled) { o.enabled = false; outs.Add(o); }
        ClearVisual();
        BuildVisual(n);
        foreach (TowerOutline o in outs) if (o != null) o.enabled = true;
        if (tech != null) tech.Configure(n);
        if (ai != null) { ai.RefreshAimAxis(); ai.RefreshCasing(); }   // v203 탄피 종류도 새 단계에 맞게
        if (TowerBuilder.Instance != null) TowerBuilder.Instance.RefreshBounds(gameObject);
        if (TryGetComponent(out TowerStatusBar bar)) bar.Relabel(n.name);   // v202 이름표도 새 단계 이름·높이로
    }

    // ===== 모양 =====
    private void BuildVisual(TurretNode n)
    {
        int st = Mathf.Clamp(n.stage, 0, StageScale.Length - 1);
        if (head != transform) head.localScale = headScale0 * StageScale[st];

        Material template = null;
        foreach (Renderer r in ownRenderers) if (r != null && r.sharedMaterial != null) { template = r.sharedMaterial; break; }

        TurretParts.NodeJ j = TurretParts.Get(n.code);
        if (j != null)
        {
            // 숨길 원래 조각 (포신 교체 등)
            if (j.hide != null && j.hide.Length > 0)
                foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
                    if (r.enabled && System.Array.IndexOf(j.hide, r.name) >= 0) { r.enabled = false; hidden.Add(r); }

            // 부품 뿌리: 머리의 (가로·세로가 다른) 원래 크기를 상쇄 → 부품 좌표는 미터 그대로, 단계 배율만 따라감
            var rootGo = new GameObject("UpgradeParts");
            rootGo.layer = head.gameObject.layer;
            partsRoot = rootGo.transform;
            partsRoot.SetParent(head, false);
            partsRoot.localScale = new Vector3(1f / Mathf.Max(0.01f, headScale0.x), 1f / Mathf.Max(0.01f, headScale0.y), 1f / Mathf.Max(0.01f, headScale0.z));
            added.Add(rootGo);

            if (j.parts != null)
                foreach (TurretParts.PartJ p in j.parts)
                {
                    Transform parent = p.to == "root" ? transform : partsRoot;
                    GameObject g = MakePart("UpgradePart", parent, p.mesh, template);
                    if (g == null) continue;
                    if (p.spin && p.pivot != null && p.pivot.Length >= 3)
                    {
                        g.transform.localPosition = new Vector3(p.pivot[0], p.pivot[1], p.pivot[2]);
                        Vector3 ax = p.axis != null && p.axis.Length >= 3 ? new Vector3(p.axis[0], p.axis[1], p.axis[2]) : Vector3.up;
                        spinners.Add(new Spinner { t = g.transform, axis = ax.normalized, speed = p.speed });
                    }
                }
            if (j.copy != null)
                foreach (TurretParts.CopyJ c in j.copy)
                {
                    GameObject g = MakePart("UpgradeCopy", partsRoot, c.mesh, template);
                    if (g != null) tinted.Add(g.GetComponent<Renderer>());
                }

            // 총구를 새 포신 끝으로 (x가 가까운 것끼리)
            if (j.muzzle != null && j.muzzle.Length >= 3 && weapons != null)
            {
                var pts = new List<Vector3>();
                for (int i = 0; i + 2 < j.muzzle.Length; i += 3) pts.Add(new Vector3(j.muzzle[i], j.muzzle[i + 1], j.muzzle[i + 2]));
                foreach (Weapon w in weapons)
                {
                    if (w == null || w.muzzle == null) continue;
                    Vector3 cur = partsRoot.InverseTransformPoint(w.muzzle.position);
                    Vector3 best = pts[0];
                    foreach (Vector3 q in pts) if (Mathf.Abs(q.x - cur.x) < Mathf.Abs(best.x - cur.x)) best = q;
                    muzzles.Add(new MuzzleSave { t = w.muzzle, local = w.muzzle.localPosition });
                    w.muzzle.position = partsRoot.TransformPoint(best);
                }
            }
        }

        // 갈래 색 (원래 머리 조각 + 가져온 조각)
        float k = StageTint[st];
        if (k > 0f)
        {
            foreach (Renderer r in ownRenderers) if (r != null && !hidden.Contains(r)) tinted.Add(r);
            foreach (Renderer r in tinted)
            {
                if (r == null || r.sharedMaterial == null || !r.sharedMaterial.HasProperty("_Color")) continue;
                Color baseC = r.sharedMaterial.color;
                var mpb = new MaterialPropertyBlock();
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_Color", Color.Lerp(baseC, baseC * n.tint, k));
                r.SetPropertyBlock(mpb);
            }
        }
    }

    private GameObject MakePart(string name, Transform parent, TurretParts.MeshJ mj, Material template)
    {
        Mesh mesh = TurretParts.MeshOf(mj);
        if (mesh == null) return null;
        var g = new GameObject(name);
        g.layer = parent.gameObject.layer;
        g.transform.SetParent(parent, false);
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = g.AddComponent<MeshRenderer>();
        mr.sharedMaterials = TurretParts.MaterialsOf(mj, transform, template);
        added.Add(g);
        return g;
    }

    private void ClearVisual()
    {
        foreach (GameObject g in added) if (g != null) Destroy(g);
        added.Clear();
        partsRoot = null;
        spinners.Clear();
        foreach (Renderer r in hidden) if (r != null) r.enabled = true;
        hidden.Clear();
        foreach (Renderer r in tinted) if (r != null) r.SetPropertyBlock(null);
        tinted.Clear();
        foreach (MuzzleSave m in muzzles) if (m.t != null) m.t.localPosition = m.local;
        muzzles.Clear();
        if (head != null && head != transform) head.localScale = headScale0;
    }

    void Update()
    {
        if (spinners.Count == 0) return;
        float k = 1f;
        if (ai != null)
        {
            string g = Node != null ? Node.gimmick : "";
            k = (g == "SpinUp" || g == "SpinUpParty") && tech != null ? 0.12f + tech.SpinVisual : (ai.CurrentTarget != null ? 1f : 0.12f);
        }
        float dt = Time.deltaTime * k;
        foreach (Spinner s in spinners) if (s.t != null) s.t.Rotate(s.axis, s.speed * dt, Space.Self);
    }

    void OnDisable()
    {
        // 풀로 돌아감 → 모양 되돌림 (능력치는 TurretAI·SupportTower.OnEnable이 데이터로 다시 채움)
        ClearVisual();
        NodeCode = null;
        Destroy(this);
    }

    // ===== 강화 전후 비교 (포탑 선택 시 안내 문구) =====
    public static string PreviewLine(GameObject tower, TurretNode n)
    {
        if (tower == null || n == null) return "";
        var parts = new List<string>();
        Weapon w = tower.GetComponentInChildren<Weapon>(true);
        SupportTower st = tower.GetComponentInChildren<SupportTower>(true);
        if (w != null && st == null)
        {
            if (!Mathf.Approximately(n.dmg, 1f)) parts.Add($"공격력 {w.attackDamage}→{Mathf.Max(1, Mathf.RoundToInt(w.attackDamage * n.dmg))}");
            if (!Mathf.Approximately(n.rate, 1f) && w.attackCooldown > 0f) parts.Add($"초당 {1f / w.attackCooldown:0.#}→{n.rate / w.attackCooldown:0.#}발");
            if (!Mathf.Approximately(n.range, 1f)) parts.Add($"사거리 {w.attackRange:0.#}→{w.attackRange * n.range:0.#}m");
        }
        else if (st != null && !Mathf.Approximately(n.range, 1f)) parts.Add($"범위 {st.range:0.#}→{st.range * n.range:0.#}m");
        if (tower.TryGetComponent(out Health h) && !Mathf.Approximately(n.hp, 1f)) parts.Add($"체력 {h.maxHealth:0}→{h.maxHealth * n.hp:0}");
        string stats = string.Join(" · ", parts);
        string desc = string.IsNullOrEmpty(n.desc) ? "" : n.desc;
        return stats.Length > 0 && desc.Length > 0 ? stats + "\n" + desc : stats + desc;
    }

    // ===== 비교 진열 (F6): 계열 하나씩 1~4단계를 모두 세움 (다시 누르면 다음 계열, 다섯 번째 다음엔 치움) =====
    private static readonly List<GameObject> showcase = new List<GameObject>();
    private static int showLine = -1;
    private static readonly string[] Layout = { "1", "2A", "3A-1", "4A-1", "3A-2", "4A-2", "2B", "3B-1", "4B-1", "3B-2", "4B-2" };

    public static void ToggleShowcase(Vector3 origin, Vector3 forward)
    {
        foreach (GameObject g in showcase) if (g != null) Destroy(g);
        showcase.Clear();
        TowerBuilder tb = TowerBuilder.Instance;
        if (tb == null) return;
        showLine++;
        if (showLine >= tb.SlotCount) { showLine = -1; AugmentManager.Toast("포탑 테크 트리 진열 치움"); return; }
        GameObject prefab = tb.GetTowerPrefab(showLine);
        if (prefab == null) return;

        forward.y = 0f; if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward; forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        // 계열의 모든 노드를 단계 표시(2A, 3B-1 …)로 모음
        var byLabel = new Dictionary<string, TurretNode>();
        var stack = new List<string> { prefab.name };
        for (int s = 0; s < stack.Count && s < 64; s++)
            foreach (TurretNode c in TurretTree.ChildrenOf(stack[s])) { byLabel[c.label] = c; stack.Add(c.code); }

        for (int i = 0; i < Layout.Length; i++)
        {
            int col = i < 6 ? i : i - 5, row = i < 6 ? 0 : 1;
            TurretNode target = Layout[i] == "1" ? null : (byLabel.TryGetValue(Layout[i], out TurretNode tn) ? tn : null);
            if (Layout[i] != "1" && target == null) continue;
            Vector3 pos = origin + forward * (6f + row * 3.5f) + right * ((col - 2.5f) * 3.5f);   // v204 하부가 작아져 간격 4.6 → 3.5
            GameObject t = Instantiate(prefab, pos, Quaternion.LookRotation(forward));
            t.name = prefab.name + " (진열 " + Layout[i] + ")";
            TowerBaseShrink.Apply(t);
            TowerBuilder.GroundTower(t);   // v204 진열도 땅에 붙임 (플레이어 높이로 두면 뜨거나 묻힘)
            showcase.Add(t);
            if (target == null) continue;
            // 1단계 → 목표까지 차례로 (해금·비용 무시)
            var path = new List<TurretNode>();
            for (TurretNode x = target; x != null && x.code != prefab.name; x = TurretTree.Get(x.parent)) path.Insert(0, x);
            foreach (TurretNode x in path) Apply(t, x);
        }
        AugmentManager.Toast($"[F6] {(prefab.name)} 테크 트리 진열 (위: 기본·2A 갈래 / 아래: 2B 갈래) · 다시 누르면 다음 계열");
    }
}
