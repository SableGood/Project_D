using System.Collections.Generic;
using UnityEngine;

// v200 포탑 테크 트리 한 칸 (Resources/Turret_Tree.csv = 구글 시트 '포탑 테크 트리' 탭)
//  1단계(지을 때) → 2단계 두 갈래(A/B) → 3단계 두 갈래 → 4단계(고른 갈래의 완성형)
//  공격력·연사·사거리·체력은 '이전 단계 대비' 배율 (단계를 올릴 때마다 곱함)
//  비용 = 그 포탑의 지금 건설 값 × 비용 배율. 해금 = 그 웨이브부터 (정비 시간이면 다음 웨이브 기준)
public class TurretNode
{
    public string code, parent, name, desc, label, gimmick = "";
    public int stage = 1, unlockWave = 1;
    public float dmg = 1f, rate = 1f, range = 1f, hp = 1f, costMul = 1f, g1, g2, g3;
    public Color tint = Color.white;
}

public static class TurretTree
{
    public const string CsvName = "Turret_Tree";
    private static Dictionary<string, TurretNode> nodes;
    private static Dictionary<string, List<TurretNode>> kids;
    private static readonly List<TurretNode> Empty = new List<TurretNode>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { nodes = null; kids = null; }

    public static TurretNode Get(string code)
    {
        Ensure();
        return code != null && nodes.TryGetValue(code, out TurretNode n) ? n : null;
    }

    public static List<TurretNode> ChildrenOf(string code)
    {
        Ensure();
        return code != null && kids.TryGetValue(code, out List<TurretNode> l) ? l : Empty;
    }

    public static IEnumerable<TurretNode> All { get { Ensure(); return nodes.Values; } }

    // 계열의 1단계 코드 (TR0111X → TR010)
    public static string RootOf(string code)
    {
        TurretNode n = Get(code);
        int guard = 0;
        while (n != null && !string.IsNullOrEmpty(n.parent) && guard++ < 8)
        {
            TurretNode p = Get(n.parent);
            if (p == null) break;
            n = p;
        }
        return n != null ? n.code : code;
    }

    // 지금 웨이브 번호 (정비 시간에는 다음 웨이브)
    public static int CurrentWave => WaveManager.TotalWave + (WaveManager.IsWaveActive ? 0 : 1);
    public static bool IsUnlocked(TurretNode n) =>
        n != null && (PlayerWeaponManager.TestModeAllWeapons || n.unlockWave <= 1 || CurrentWave >= n.unlockWave);

    private static void Ensure()
    {
        if (nodes != null) return;
        nodes = new Dictionary<string, TurretNode>();
        kids = new Dictionary<string, List<TurretNode>>();
        TextAsset t = Resources.Load<TextAsset>(CsvName);
        if (t == null) { Debug.LogWarning("[포탑 테크 트리] Resources/" + CsvName + ".csv 가 없어요"); return; }

        List<List<string>> rows = AugmentDatabase.ParseCsv(t.text);
        int head = -1;
        for (int i = 0; i < rows.Count && head < 0; i++)
            if (rows[i].Count > 0 && rows[i][0].Trim() == "계열") head = i;
        if (head < 0) { Debug.LogWarning("[포탑 테크 트리] 헤더('계열')를 찾지 못했어요"); return; }

        var col = new Dictionary<string, int>();
        for (int c = 0; c < rows[head].Count; c++) col[rows[head][c].Trim()] = c;
        string S(List<string> r, string key) => col.TryGetValue(key, out int c) && c < r.Count ? r[c].Trim() : "";
        float F(List<string> r, string key, float def)
        {
            string s = S(r, key).Replace("×", "").Replace("x", "").Trim();
            return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : def;
        }

        for (int i = head + 1; i < rows.Count; i++)
        {
            List<string> r = rows[i];
            string code = S(r, "코드");
            if (string.IsNullOrEmpty(code) || !code.StartsWith("TR")) continue;
            var n = new TurretNode
            {
                code = code,
                parent = S(r, "이전"),
                name = S(r, "이름"),
                desc = S(r, "역할 · 기믹"),
                label = S(r, "단계"),
                dmg = F(r, "공격력×", 1f),
                rate = F(r, "연사×", 1f),
                range = F(r, "사거리×", 1f),
                hp = F(r, "체력×", 1f),
                unlockWave = Mathf.RoundToInt(F(r, "해금 웨이브", 1f)),
                costMul = F(r, "비용×", 1f),
                gimmick = S(r, "기믹"),
                g1 = F(r, "값1", 0f),
                g2 = F(r, "값2", 0f),
                g3 = F(r, "값3", 0f),
            };
            string lb = n.label;
            n.stage = lb.Length > 0 && char.IsDigit(lb[0]) ? lb[0] - '0' : 1;
            if (ColorUtility.TryParseHtmlString(S(r, "색").StartsWith("#") ? S(r, "색") : "#" + S(r, "색"), out Color tc)) n.tint = tc;
            nodes[code] = n;
        }
        foreach (TurretNode n in nodes.Values)
        {
            if (string.IsNullOrEmpty(n.parent)) continue;
            if (!kids.TryGetValue(n.parent, out List<TurretNode> l)) kids[n.parent] = l = new List<TurretNode>();
            l.Add(n);
        }
        // 갈래 순서: 단계 표시(2A → 2B, 3A-1 → 3A-2)
        foreach (List<TurretNode> l in kids.Values) l.Sort((a, b) => string.CompareOrdinal(a.label, b.label));
    }
}
