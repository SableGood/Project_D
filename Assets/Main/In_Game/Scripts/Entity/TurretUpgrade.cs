using System.Collections.Generic;
using UnityEngine;

// v176 포탑 강화 → v194 포탑마다 강화 시안 2종 (A/B 중 한 판에 하나만 해금)
//  - 엘리트 상점에서 A나 B 중 하나를 '해금'하면 (한 번 사면 다른 쪽은 그 판에서 사라짐), 지은 포탑을 고르고 E로 강화 (골드 듦)
//  - 모양: 기존 모델은 그대로 두고 부품을 덧붙임 (포신 늘림·장갑판·탄약 드럼·조준경·안테나·냉각핀) + 색 강조
//    * 덧붙이는 부품은 포탑 몸체와 같은 재질을 씀 (시안 단계. 확정되면 블록벤치/프로빌더로 정식 모델링)
//  - 능력치: 공격력·연사·사거리·체력 배율 (체력 비율 유지) + 시안마다 다른 기믹
//  - 풀로 돌아갈 때(비활성) 모양을 되돌리고 덧붙인 부품을 지우고 이 컴포넌트를 지움 → 다시 지으면 기본 포탑
//  - 멀티 대비: 강화는 Apply 한 곳에서만 상태를 바꿈
public class TurretUpgrade : MonoBehaviour
{
    public enum Gimmick { None, Overdrive, Execute, Slow, Burn, Cluster, Stun, Chain, Mark, Amplify, Pulse, Medic, Barrier }
    [System.Flags] public enum Part { None = 0, Drum = 1, Scope = 2, Plates = 4, Antenna = 8, Fins = 16, Tank = 32, Twin = 64, Shield = 128, Radar = 256 }

    public class Spec
    {
        public string code, baseCode, title, desc;
        public float barrelScale = 1f, damageMul = 1f, fireRateMul = 1f, rangeMul = 1f, hpMul = 1.3f;
        public float costRatio = 0.6f; // 강화 비용 = 지을 때 낸 골드 × 이 비율
        public Color tint = Color.white;
        public Part parts;
        public Gimmick gimmick;
        public float g1, g2, g3;
    }

    private static readonly Color Warm = new Color(1f, 0.72f, 0.45f), Cool = new Color(0.55f, 0.85f, 1f),
        Red = new Color(1f, 0.5f, 0.42f), Green = new Color(0.65f, 1f, 0.6f), Gold = new Color(1f, 0.9f, 0.5f);

    // 강화 시안 (변형 코드 → 내용). 해금 키는 RunProgress "UP_" + 변형 코드
    public static readonly Dictionary<string, Spec> Specs = new Dictionary<string, Spec>();
    private static void Add(Spec s) => Specs[s.code] = s;
    static TurretUpgrade()
    {
        // TR010 소총 포탑
        Add(new Spec { code = "TR010A", baseCode = "TR010", title = "소총 포탑 · 돌격 개조", tint = Warm, parts = Part.Twin | Part.Drum, barrelScale = 1.4f,
            damageMul = 1.3f, fireRateMul = 1.5f, gimmick = Gimmick.Overdrive, g1 = 8f, g2 = 3f, g3 = 2f,
            desc = "탄약 드럼 · 포신 1.4배 / 공격력 ×1.3 · 연사 ×1.5\n기믹: 8초마다 3초간 과부하 (연사 2배)" });
        Add(new Spec { code = "TR010B", baseCode = "TR010", title = "소총 포탑 · 정밀 개조", tint = Cool, parts = Part.Scope | Part.Fins, barrelScale = 1.7f,
            damageMul = 1.8f, rangeMul = 1.35f, gimmick = Gimmick.Execute, g1 = 30f, g2 = 100f,
            desc = "조준경 · 포신 1.7배 / 공격력 ×1.8 · 사거리 ×1.35\n기믹: 체력 30% 이하의 적에게 피해 +100%" });
        // TR020 중화기 포탑
        Add(new Spec { code = "TR020A", baseCode = "TR020", title = "중화기 포탑 · 제압 개조", tint = Cool, parts = Part.Shield | Part.Plates, barrelScale = 1.2f,
            fireRateMul = 1.3f, hpMul = 1.8f, gimmick = Gimmick.Slow, g1 = 30f, g2 = 1.2f,
            desc = "장갑판 / 연사 ×1.3 · 체력 ×1.8\n기믹: 맞은 적 1.2초간 30% 둔화" });
        Add(new Spec { code = "TR020B", baseCode = "TR020", title = "중화기 포탑 · 소이 개조", tint = Red, parts = Part.Tank, barrelScale = 1.3f,
            damageMul = 1.25f, gimmick = Gimmick.Burn, g1 = 6f, g2 = 2f,
            desc = "연료통 · 포신 1.3배 / 공격력 ×1.25\n기믹: 맞은 적이 2초간 불탐 (초당 6)" });
        // TR022 유탄 포탑
        Add(new Spec { code = "TR022A", baseCode = "TR022", title = "유탄 포탑 · 집속탄", tint = Warm, parts = Part.Twin | Part.Drum, barrelScale = 1.3f,
            damageMul = 1.3f, gimmick = Gimmick.Cluster, g1 = 30f, g2 = 1.6f,
            desc = "탄약 드럼·냉각핀 / 공격력 ×1.3\n기믹: 처치한 적이 작은 폭발 (반경 1.6m, 30 피해)" });
        Add(new Spec { code = "TR022B", baseCode = "TR022", title = "유탄 포탑 · 충격탄", tint = Cool, parts = Part.Radar | Part.Antenna, barrelScale = 1.2f,
            rangeMul = 1.2f, gimmick = Gimmick.Stun, g1 = 0.45f,
            desc = "안테나 / 사거리 ×1.2\n기믹: 맞은 적 0.45초 기절" });
        // TR030 저격 포탑
        Add(new Spec { code = "TR030A", baseCode = "TR030", title = "저격 포탑 · 관통탄", tint = Gold, parts = Part.Fins, barrelScale = 1.6f,
            damageMul = 1.5f, gimmick = Gimmick.Chain, g1 = 60f, g2 = 3.5f,
            desc = "포신 1.6배·냉각핀 / 공격력 ×1.5 · 방어력 무시\n기믹: 맞은 적 가까이(3.5m)의 다른 적 1명에게 60% 피해" });
        Add(new Spec { code = "TR030B", baseCode = "TR030", title = "저격 포탑 · 표식탄", tint = Red, parts = Part.Scope | Part.Radar, barrelScale = 1.2f,
            rangeMul = 1.25f, gimmick = Gimmick.Mark, g1 = 25f, g2 = 4f,
            desc = "조준경·안테나 / 사거리 ×1.25\n기믹: 맞은 적에게 4초간 표식 (다른 공격에게 받는 피해 +25%)" });
        // TR040 충격파 포탑 (둔화 장판)
        Add(new Spec { code = "TR040A", baseCode = "TR040", title = "충격파 포탑 · 냉각 증폭", tint = Cool, parts = Part.Radar | Part.Fins,
            gimmick = Gimmick.Amplify, g1 = 1.35f, g2 = 1.4f,
            desc = "안테나·냉각핀 / 범위 ×1.35 · 둔화 ×1.4" });
        Add(new Spec { code = "TR040B", baseCode = "TR040", title = "충격파 포탑 · 방전기", tint = Gold, parts = Part.Plates | Part.Antenna,
            gimmick = Gimmick.Pulse, g1 = 3f, g2 = 20f, g3 = 0.25f,
            desc = "장갑판·안테나\n기믹: 3초마다 범위 안 적 모두에게 20 피해 + 0.25초 기절" });
        // TR050 수리 포탑
        Add(new Spec { code = "TR050A", baseCode = "TR050", title = "수리 포탑 · 응급 의료", tint = Green, parts = Part.Antenna,
            gimmick = Gimmick.Medic, g1 = 1.5f, g2 = 0.5f,
            desc = "안테나 / 회복량 ×1.5\n기믹: 범위 안의 플레이어도 회복 (포탑 회복량의 50%)" });
        Add(new Spec { code = "TR050B", baseCode = "TR050", title = "수리 포탑 · 보호막 발생기", tint = Cool, parts = Part.Shield | Part.Plates, hpMul = 1.6f,
            gimmick = Gimmick.Barrier, g1 = 25f,
            desc = "장갑판·냉각핀 / 체력 ×1.6\n기믹: 범위 안 포탑이 받는 피해 25% 감소 (곧바로 되돌려 채움)" });
    }

    public static IEnumerable<Spec> VariantsOf(string baseCode)
    {
        foreach (Spec s in Specs.Values) if (s.baseCode == baseCode) yield return s;
    }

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

    // 이 포탑에 쓸 시안: 해금한 것 (없으면 첫 시안 → 화면 안내용)
    public static Spec SpecFor(GameObject tower)
    {
        string c = CodeOf(tower);
        if (c == null) return null;
        Spec first = null;
        foreach (Spec s in VariantsOf(c))
        {
            if (first == null) first = s;
            if (IsUnlocked(s.code)) return s;
        }
        return first;
    }

    public static string UnlockKey(string code) => "UP_" + code;
    public static bool IsUnlocked(string code) => RunProgress.IsTurretUnlocked(UnlockKey(code));
    public static bool AnyUnlocked(string baseCode)
    {
        foreach (Spec s in VariantsOf(baseCode)) if (IsUnlocked(s.code)) return true;
        return false;
    }
    public static bool IsUpgraded(GameObject tower) => tower != null && tower.GetComponent<TurretUpgrade>() != null;

    private struct Saved { public Transform t; public Vector3 pos, scale; }
    private readonly List<Saved> saved = new List<Saved>();
    private readonly List<GameObject> added = new List<GameObject>();
    private readonly List<Renderer> tinted = new List<Renderer>();
    private Spec spec;
    private Weapon[] weapons;
    private SupportTower support;
    private float baseCooldownMul = 1f, nextPulse, overUntil, nextOver;
    private static readonly Collider[] buf = new Collider[48];
    private static readonly Dictionary<Health, float> marks = new Dictionary<Health, float>();
    private static bool inGimmick;

    // 강화 적용. 이미 강화됐으면 false
    public static bool Apply(GameObject tower)
    {
        Spec s = SpecFor(tower);
        if (s == null || !IsUnlocked(s.code) || IsUpgraded(tower)) return false;
        TurretUpgrade u = tower.AddComponent<TurretUpgrade>();
        u.spec = s;
        u.weapons = tower.GetComponentsInChildren<Weapon>(true);
        u.support = tower.GetComponentInChildren<SupportTower>(true);
        if (s.barrelScale > 1.001f) u.Grow();
        u.Decorate();
        u.Buff();
        Health.AnyDamagedBy += u.OnAnyDamaged;
        return true;
    }

    // ===== 모양 =====
    private void Grow()
    {
        float front = 0f; Transform barrelParent = null;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == transform || t.name.IndexOf("Barrel", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            MeshFilter mf = t.GetComponent<MeshFilter>();
            saved.Add(new Saved { t = t, pos = t.localPosition, scale = t.localScale });
            if (mf == null || mf.sharedMesh == null) { t.localScale *= spec.barrelScale; continue; }
            // 부모 공간에서 앞뒤(z) 끝을 재서, 뒤끝이 제자리에 있게 옮김
            ZRange(t, mf.sharedMesh.bounds, out float back0, out float front0);
            t.localScale *= spec.barrelScale;
            ZRange(t, mf.sharedMesh.bounds, out float back1, out float front1);
            t.localPosition += new Vector3(0f, 0f, back0 - back1);
            float grow = (front1 + (back0 - back1)) - front0;
            if (grow > front) { front = grow; barrelParent = t.parent; }
        }
        // 총구를 늘어난 만큼 앞으로
        if (barrelParent != null && front > 0f)
            foreach (Weapon w in weapons)
            {
                if (w.muzzle == null) continue;
                saved.Add(new Saved { t = w.muzzle, pos = w.muzzle.localPosition, scale = w.muzzle.localScale });
                w.muzzle.position += barrelParent.TransformVector(new Vector3(0f, 0f, front));
            }
    }

    private static void ZRange(Transform t, Bounds b, out float min, out float max)
    {
        Matrix4x4 m = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
        min = float.MaxValue; max = float.MinValue;
        for (int i = 0; i < 8; i++)
        {
            Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            float z = m.MultiplyPoint3x4(c).z;
            min = Mathf.Min(min, z); max = Mathf.Max(max, z);
        }
    }

    // v198 덧붙이는 부품: 멀리서도 다르게 보이도록 크게 (실루엣) + 빛나는 색 띠 + 바닥 등급 링
    //  색 띠·링은 조명을 안 받는 재질이라 어두운 곳에서도 시안 색(A 주황 계열 / B 하늘 계열 등)이 또렷함
    public static float HeadScale = 1.12f;
    // v199 덧붙이는 부품·색 띠·바닥 링은 끔 (기본 도형이라 텍스처가 깨지고 위치가 어긋났음). 강화는 '크기 + 색'으로만 표시
    public static bool DrawParts = false;
    public static float TintStrength = 0.45f;
    private static readonly Dictionary<Color, Material> glowMats = new Dictionary<Color, Material>();
    private static Material Glow(Color c)
    {
        if (glowMats.TryGetValue(c, out Material m) && m != null) return m;
        m = new Material(Shader.Find("Sprites/Default")) { color = c };
        glowMats[c] = m;
        return m;
    }
    private Transform radar;
    private Renderer ring;

    private void Decorate()
    {
        TurretAI ai = GetComponentInChildren<TurretAI>(true);
        Transform head = ai != null && ai.turretHead != null ? ai.turretHead : (support != null && support.spinner != null ? support.spinner : transform);
        Renderer hr = head.GetComponentInChildren<Renderer>();
        Material mat = hr != null ? hr.sharedMaterial : null;

        // 머리를 조금 키움 (실루엣)
        if (head != transform)
        {
            saved.Add(new Saved { t = head, pos = head.localPosition, scale = head.localScale });
            head.localScale *= HeadScale;
        }
        Bounds hb = hr != null ? hr.bounds : new Bounds(head.position + Vector3.up, Vector3.one * 0.8f);
        foreach (Renderer r in head.GetComponentsInChildren<Renderer>()) hb.Encapsulate(r.bounds);
        float s = Mathf.Clamp(Mathf.Max(hb.extents.x, hb.extents.z), 0.3f, 1.3f);
        Vector3 top = new Vector3(hb.center.x, hb.max.y, hb.center.z);
        Vector3 f = head.forward, rt = head.right, up = Vector3.up;
        Color accent = spec.tint;

        if (!DrawParts) { Tint(head, accent); return; }
        if ((spec.parts & Part.Twin) != 0) Twin(head, s);
        if ((spec.parts & Part.Drum) != 0)
        {
            Piece(head, mat, PrimitiveType.Cylinder, hb.center + rt * s * 1.15f - up * s * 0.15f, new Vector3(s * 0.9f, s * 0.32f, s * 0.9f), Quaternion.LookRotation(f, rt), 0.8f);
            Piece(head, null, PrimitiveType.Cylinder, hb.center + rt * s * 1.15f - up * s * 0.15f, new Vector3(s * 0.94f, s * 0.08f, s * 0.94f), Quaternion.LookRotation(f, rt), 1f, accent, true);
        }
        if ((spec.parts & Part.Tank) != 0)
            for (int k = -1; k <= 1; k += 2)
            {
                Piece(head, mat, PrimitiveType.Capsule, hb.center - f * s * 0.85f + rt * k * s * 0.55f, new Vector3(s * 0.5f, s * 0.55f, s * 0.5f), Quaternion.identity, 0.9f, Red);
                Piece(head, null, PrimitiveType.Cylinder, hb.center - f * s * 0.85f + rt * k * s * 0.55f + up * s * 0.1f, new Vector3(s * 0.52f, s * 0.05f, s * 0.52f), Quaternion.identity, 1f, Gold, true);
            }
        if ((spec.parts & Part.Scope) != 0)
        {
            Piece(head, mat, PrimitiveType.Cylinder, top + up * s * 0.28f + f * s * 0.15f, new Vector3(s * 0.32f, s * 0.75f, s * 0.32f), Quaternion.LookRotation(up, f) * Quaternion.Euler(90f, 0f, 0f), 0.55f);
            Piece(head, null, PrimitiveType.Sphere, top + up * s * 0.28f + f * s * 0.9f, Vector3.one * s * 0.3f, Quaternion.identity, 1f, accent, true);   // 렌즈
        }
        if ((spec.parts & Part.Shield) != 0)
        {
            Piece(head, mat, PrimitiveType.Cube, hb.center + f * s * 1.05f + up * s * 0.1f, new Vector3(s * 2.3f, s * 1.5f, s * 0.14f), head.rotation, 0.85f);
            Piece(head, null, PrimitiveType.Cube, hb.center + f * s * 1.13f + up * s * 0.78f, new Vector3(s * 2.32f, s * 0.12f, s * 0.04f), head.rotation, 1f, accent, true);
        }
        if ((spec.parts & Part.Plates) != 0)
            for (int k = -1; k <= 1; k += 2)
                Piece(head, mat, PrimitiveType.Cube, hb.center + rt * k * (s * 1.12f), new Vector3(s * 0.18f, s * 1.15f, s * 1.7f), head.rotation * Quaternion.Euler(0f, 0f, k * 10f), 0.9f);
        if ((spec.parts & Part.Antenna) != 0)
        {
            Piece(head, mat, PrimitiveType.Cylinder, top - f * s * 0.55f + up * s * 0.8f, new Vector3(s * 0.09f, s * 0.8f, s * 0.09f), Quaternion.identity, 0.7f);
            Piece(head, null, PrimitiveType.Sphere, top - f * s * 0.55f + up * s * 1.65f, Vector3.one * s * 0.28f, Quaternion.identity, 1f, accent, true);
        }
        if ((spec.parts & Part.Radar) != 0)
        {
            GameObject pole = Piece(head, mat, PrimitiveType.Cylinder, top + up * s * 0.35f, new Vector3(s * 0.12f, s * 0.35f, s * 0.12f), Quaternion.identity, 0.7f);
            GameObject dish = Piece(head, mat, PrimitiveType.Cylinder, top + up * s * 0.75f, new Vector3(s * 1.3f, s * 0.05f, s * 0.55f), Quaternion.Euler(0f, 0f, 70f), 0.95f);
            Piece(dish.transform, null, PrimitiveType.Sphere, top + up * s * 0.75f, Vector3.one * s * 0.2f, Quaternion.identity, 1f, accent, true);
            radar = dish.transform;
        }
        if ((spec.parts & Part.Fins) != 0)
            for (int k = 0; k < 3; k++)
                Piece(head, mat, PrimitiveType.Cube, hb.center - f * s * (0.75f + k * 0.22f) + up * s * 0.4f, new Vector3(s * 1.5f, s * 0.07f, s * 0.1f), head.rotation, 0.75f);

        // 공통: 머리를 두르는 빛나는 띠 + 받침대 바닥 등급 링
        Piece(head, null, PrimitiveType.Cylinder, new Vector3(hb.center.x, hb.min.y + hb.size.y * 0.35f, hb.center.z), new Vector3(s * 2.06f, s * 0.07f, s * 2.06f), Quaternion.identity, 1f, accent, true);
        Bounds all = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>()) if (!added.Contains(r.gameObject)) all.Encapsulate(r.bounds);
        float br = Mathf.Clamp(Mathf.Max(all.extents.x, all.extents.z), 0.5f, 2f);
        GameObject rg = Piece(transform, null, PrimitiveType.Cylinder, new Vector3(transform.position.x, all.min.y + 0.03f, transform.position.z), new Vector3(br * 2.25f, 0.01f, br * 2.25f), Quaternion.identity, 1f, new Color(accent.r, accent.g, accent.b, 0.55f), true);
        ring = rg.GetComponent<Renderer>();

        Tint(head, accent);
    }

    // 머리(포탑 상부) 색을 시안 색 쪽으로 물들임
    private void Tint(Transform head, Color accent)
    {
        foreach (Renderer r in head.GetComponentsInChildren<Renderer>())
        {
            if (added.Contains(r.gameObject) || r.sharedMaterial == null || !r.sharedMaterial.HasProperty("_Color")) continue;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_Color", Color.Lerp(r.sharedMaterial.color, r.sharedMaterial.color * accent, TintStrength));
            r.SetPropertyBlock(mpb);
            tinted.Add(r);
        }
    }

    // 쌍포신: 포신을 옆에 하나 더 (총구는 그대로)
    private void Twin(Transform head, float s)
    {
        foreach (Transform t in head.GetComponentsInChildren<Transform>(true))
        {
            if (t.name.IndexOf("Barrel", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (t.parent != null && t.parent.name.IndexOf("Barrel", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
            GameObject c = Instantiate(t.gameObject, t.parent);
            c.name = "Upgrade_TwinBarrel";
            foreach (Collider col in c.GetComponentsInChildren<Collider>()) Destroy(col);
            foreach (MonoBehaviour mb in c.GetComponentsInChildren<MonoBehaviour>()) Destroy(mb);
            c.transform.localPosition = t.localPosition;
            c.transform.localRotation = t.localRotation;
            c.transform.localScale = t.localScale;
            c.transform.position += head.right * s * 0.55f;
            added.Add(c);
            return;   // 맨 위 포신 하나만
        }
    }

    private GameObject Piece(Transform parent, Material mat, PrimitiveType type, Vector3 worldPos, Vector3 scale, Quaternion rot, float shade, Color? color = null, bool glow = false)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = "Upgrade_" + type;
        Collider c = g.GetComponent<Collider>(); if (c != null) Destroy(c);
        g.layer = parent.gameObject.layer;
        g.transform.SetParent(parent, true);
        g.transform.position = worldPos;
        g.transform.rotation = rot;
        Vector3 ls = parent.lossyScale;
        g.transform.localScale = new Vector3(scale.x / Mathf.Max(0.01f, ls.x), scale.y / Mathf.Max(0.01f, ls.y), scale.z / Mathf.Max(0.01f, ls.z));
        Renderer r = g.GetComponent<Renderer>();
        if (glow)
        {
            r.sharedMaterial = Glow(color ?? Color.white);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        else
        {
            if (mat != null) r.sharedMaterial = mat;
            var mpb = new MaterialPropertyBlock();
            Color baseC = mat != null && mat.HasProperty("_Color") ? mat.color : new Color(0.45f, 0.47f, 0.5f);
            mpb.SetColor("_Color", (color ?? baseC) * shade);
            r.SetPropertyBlock(mpb);
        }
        added.Add(g);
        return g;
    }

    // ===== 강화 전후 비교 (포탑 선택 시 안내 문구) =====
    public static string PreviewLine(GameObject tower, Spec s)
    {
        if (tower == null || s == null) return "";
        var parts = new List<string>();
        Weapon w = tower.GetComponentInChildren<Weapon>(true);
        if (w != null)
        {
            if (!Mathf.Approximately(s.damageMul, 1f)) parts.Add($"공격력 {w.attackDamage}→{Mathf.RoundToInt(w.attackDamage * s.damageMul)}");
            if (!Mathf.Approximately(s.fireRateMul, 1f) && w.attackCooldown > 0f) parts.Add($"초당 {1f / w.attackCooldown:0.#}→{s.fireRateMul / w.attackCooldown:0.#}발");
            if (!Mathf.Approximately(s.rangeMul, 1f)) parts.Add($"사거리 {w.attackRange:0.#}→{w.attackRange * s.rangeMul:0.#}m");
        }
        if (tower.TryGetComponent(out Health h) && !Mathf.Approximately(s.hpMul, 1f)) parts.Add($"체력 {h.maxHealth:0}→{h.maxHealth * s.hpMul:0}");
        string first = s.desc != null && s.desc.Contains("기믹:") ? s.desc.Substring(s.desc.IndexOf("기믹:")) : "";
        return string.Join(" · ", parts) + (first.Length > 0 ? $"\n{first}" : "");
    }

    // ===== 비교 진열 (F6): 지금 위치 앞에 기본·A·B를 포탑마다 한 줄씩 세움. 다시 누르면 치움 =====
    private static readonly List<GameObject> showcase = new List<GameObject>();
    public static void ToggleShowcase(Vector3 origin, Vector3 forward)
    {
        if (showcase.Count > 0)
        {
            foreach (GameObject g in showcase) if (g != null) Destroy(g);
            showcase.Clear();
            AugmentManager.Toast("포탑 강화 진열 치움");
            return;
        }
        TowerBuilder tb = TowerBuilder.Instance;
        if (tb == null) return;
        forward.y = 0f; if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward; forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        int row = 0;
        for (int i = 0; i < tb.SlotCount; i++)
        {
            GameObject prefab = tb.GetTowerPrefab(i);
            if (prefab == null) continue;
            var vs = new List<Spec>(VariantsOf(prefab.name));
            if (vs.Count == 0) continue;
            for (int col = 0; col <= vs.Count; col++)
            {
                Vector3 pos = origin + forward * (6f + row * 4.2f) + right * ((col - vs.Count / 2f) * 4.2f);
                GameObject t = Instantiate(prefab, pos, Quaternion.LookRotation(-forward));
                t.name = prefab.name + (col == 0 ? " (기본)" : $" ({vs[col - 1].code})");
                showcase.Add(t);
                if (col > 0) Force(t, vs[col - 1]);
            }
            row++;
        }
        AugmentManager.Toast("포탑 강화 진열 (왼쪽부터 기본 · A · B) · F6으로 치움");
    }

    // 해금과 상관없이 시안 적용 (진열용)
    private static void Force(GameObject tower, Spec s)
    {
        if (IsUpgraded(tower)) return;
        TurretUpgrade u = tower.AddComponent<TurretUpgrade>();
        u.spec = s;
        u.weapons = tower.GetComponentsInChildren<Weapon>(true);
        u.support = tower.GetComponentInChildren<SupportTower>(true);
        if (s.barrelScale > 1.001f) u.Grow();
        u.Decorate();
        u.Buff();
        Health.AnyDamagedBy += u.OnAnyDamaged;
    }

    // ===== 능력치 =====
    private void Buff()
    {
        foreach (Weapon w in weapons)
        {
            w.attackDamage = Mathf.RoundToInt(w.attackDamage * spec.damageMul);
            w.attackCooldown /= spec.fireRateMul;
            w.attackRange *= spec.rangeMul;
            if (spec.gimmick == Gimmick.Chain) w.SetArmorPenetration(999f);
        }
        if (TryGetComponent(out Health h) && !h.IsDead) h.ScaleMaxHealth(spec.hpMul);
        TurretAI ai = GetComponentInChildren<TurretAI>(true);
        if (ai != null && spec.gimmick == Gimmick.Slow) { ai.hitSlowPercent = Mathf.Max(ai.hitSlowPercent, spec.g1 / 100f); ai.hitSlowDuration = Mathf.Max(ai.hitSlowDuration, spec.g2); }
        if (support != null)
        {
            if (spec.gimmick == Gimmick.Amplify) support.BoostUpgrade(spec.g1, spec.g2);
            else if (spec.gimmick == Gimmick.Medic) support.BoostUpgrade(1f, spec.g1);
        }
        nextPulse = Time.time + spec.g1; nextOver = Time.time + spec.g1;
    }

    void Update()
    {
        if (spec == null) return;
        if (radar != null) radar.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);
        if (ring != null)
        {
            Color c = spec.tint; c.a = 0.35f + 0.25f * Mathf.Sin(Time.time * 3f);
            var mpb = new MaterialPropertyBlock(); mpb.SetColor("_Color", c); ring.SetPropertyBlock(mpb);
        }
        switch (spec.gimmick)
        {
            case Gimmick.Overdrive:
                if (Time.time >= nextOver)
                {
                    nextOver = Time.time + spec.g1 + spec.g2;
                    overUntil = Time.time + spec.g2;
                    SetCooldownMul(1f / Mathf.Max(1f, spec.g3));
                }
                else if (overUntil > 0f && Time.time >= overUntil) { overUntil = 0f; SetCooldownMul(1f); }
                break;
            case Gimmick.Pulse:
                if (Time.time >= nextPulse && WaveManager.IsWaveActive)
                {
                    nextPulse = Time.time + spec.g1;
                    float r = support != null ? support.range : 6f;
                    int n = Physics.OverlapSphereNonAlloc(transform.position, r, buf, LayerMask.GetMask("Mob"), QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++)
                    {
                        Health mh = buf[i].GetComponentInParent<Health>();
                        if (mh == null || mh.IsDead) continue;
                        GimmickDamage(mh, spec.g2);
                        StatusEffects.Apply(mh, StatusType.Stun, 0f, spec.g3);
                    }
                    HitEffects.Slash(transform.position + Vector3.up * 0.3f, r, 360f, false, new Color(1f, 0.9f, 0.45f, 0.8f), 0.3f);
                }
                break;
            case Gimmick.Medic:
                if (Time.time >= nextPulse && support != null)
                {
                    nextPulse = Time.time + Mathf.Max(0.5f, support.EffectiveInterval);
                    Transform p = GameManager.Instance != null ? GameManager.Instance.playerTransform : null;
                    if (p != null && (p.position - transform.position).sqrMagnitude <= support.range * support.range)
                    {
                        Health ph = p.GetComponent<Health>();
                        if (ph != null && !ph.IsDead) ph.Heal(support.EffectiveHeal * spec.g2);
                    }
                }
                break;
        }
    }

    private void SetCooldownMul(float m)
    {
        if (Mathf.Approximately(m, baseCooldownMul)) return;
        foreach (Weapon w in weapons) w.attackCooldown = w.attackCooldown / baseCooldownMul * m;
        baseCooldownMul = m;
    }

    private void GimmickDamage(Health h, float dmg)
    {
        if (h == null || h.IsDead || dmg <= 0f) return;
        bool prev = inGimmick; inGimmick = true;
        h.TakeDamage(dmg, 0f, transform);
        inGimmick = prev;
    }

    // ===== 맞혔을 때·맞았을 때 =====
    private void OnAnyDamaged(Health victim, float damage, Transform attacker)
    {
        if (spec == null || victim == null || damage <= 0f || Health.DotTick || inGimmick) return;
        bool mine = attacker == transform;
        bool mob = victim.GetComponent<MobAI>() != null;

        // 표식: 표식이 붙은 적이 '다른' 공격에 맞으면 추가 피해 (이 포탑 중 하나만 처리하도록 표식을 건 포탑이 처리)
        if (spec.gimmick == Gimmick.Mark && mob)
        {
            if (mine) { if (marks.Count > 256) marks.Clear(); marks[victim] = Time.time + spec.g2; return; }
            if (marks.TryGetValue(victim, out float until) && Time.time < until) GimmickDamage(victim, damage * spec.g1 / 100f);
            return;
        }
        // 보호막: 범위 안 포탑이 맞으면 일부를 바로 채움
        if (spec.gimmick == Gimmick.Barrier && !mob && support != null && victim.transform != transform
            && (victim.GetComponentInChildren<TurretAI>() != null || victim.GetComponentInChildren<SupportTower>() != null)
            && (victim.transform.position - transform.position).sqrMagnitude <= support.range * support.range && !victim.IsDead)
        {
            victim.Heal(damage * spec.g1 / 100f);
            return;
        }
        if (!mine || !mob) return;
        bool killing = victim.CurrentHealth <= 0f;
        switch (spec.gimmick)
        {
            case Gimmick.Execute:
                if (!killing && victim.maxHealth > 0f && victim.CurrentHealth / victim.maxHealth <= spec.g1 / 100f) GimmickDamage(victim, damage * spec.g2 / 100f);
                break;
            case Gimmick.Burn:
                StatusEffects.Apply(victim, StatusType.Burn, spec.g1, spec.g2);
                break;
            case Gimmick.Stun:
                if (!killing) StatusEffects.Apply(victim, StatusType.Stun, 0f, spec.g1);
                break;
            case Gimmick.Cluster:
                if (killing)
                {
                    Vector3 c = victim.transform.position;
                    int n = Physics.OverlapSphereNonAlloc(c, spec.g2, buf, LayerMask.GetMask("Mob"), QueryTriggerInteraction.Ignore);
                    for (int i = 0; i < n; i++) { Health mh = buf[i].GetComponentInParent<Health>(); if (mh != victim) GimmickDamage(mh, spec.g1); }
                    HitEffects.Slash(c + Vector3.up * 0.3f, spec.g2, 360f, false, new Color(1f, 0.6f, 0.3f, 0.8f), 0.25f);
                }
                break;
            case Gimmick.Chain:
                {
                    Vector3 c = victim.transform.position;
                    int n = Physics.OverlapSphereNonAlloc(c, spec.g2, buf, LayerMask.GetMask("Mob"), QueryTriggerInteraction.Ignore);
                    Health best = null; float bd = float.MaxValue;
                    for (int i = 0; i < n; i++)
                    {
                        Health mh = buf[i].GetComponentInParent<Health>();
                        if (mh == null || mh == victim || mh.IsDead) continue;
                        float d = (mh.transform.position - c).sqrMagnitude;
                        if (d < bd) { bd = d; best = mh; }
                    }
                    if (best != null) GimmickDamage(best, damage * spec.g1 / 100f);
                }
                break;
        }
    }

    void OnDisable()
    {
        Health.AnyDamagedBy -= OnAnyDamaged;
        // 풀로 돌아감 → 모양 되돌림 (능력치는 TurretAI.OnEnable이 데이터로 다시 채움)
        foreach (Saved s in saved) if (s.t != null) { s.t.localPosition = s.pos; s.t.localScale = s.scale; }
        saved.Clear();
        foreach (GameObject g in added) if (g != null) Destroy(g);
        added.Clear();
        foreach (Renderer r in tinted) if (r != null) r.SetPropertyBlock(null);
        tinted.Clear();
        Destroy(this);
    }
}
