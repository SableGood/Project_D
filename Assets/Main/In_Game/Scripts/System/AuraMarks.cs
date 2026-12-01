using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// v206 지원·디버프 포탑 효과를 받는 대상 표시
//  - 범위 원·장판 이펙트 대신, 효과를 받는 몹·포탑·플레이어의 체력 바 옆에 상태 아이콘이 뜸
//  - 포탑이 효과를 줄 때마다 Mark(대상, 종류, 시간) → 체력 바가 Has()로 확인
//  - 아이콘: Resources/Image/UI/Status/{Vuln, Acid, Heal, Buff, Shield}.png
//  - 둔화·화상·기절은 예전처럼 StatusEffects 아이콘 (MobHealthBar)
public enum Aura { Vuln, Acid, Heal, Buff, Shield }

public static class AuraMarks
{
    public static readonly string[] IconNames = { "Vuln", "Acid", "Heal", "Buff", "Shield" };
    private static readonly Dictionary<int, float[]> until = new Dictionary<int, float[]>();
    private static Sprite[] icons;
    private static readonly List<int> dead = new List<int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { until.Clear(); icons = null; }

    public static void Mark(Component c, Aura a, float duration)
    {
        if (c == null) return;
        int id = c.gameObject.GetInstanceID();
        if (!until.TryGetValue(id, out float[] arr))
        {
            if (until.Count > 600) Prune();
            arr = new float[IconNames.Length];
            until[id] = arr;
        }
        float t = Time.time + duration;
        if (t > arr[(int)a]) arr[(int)a] = t;
    }

    public static bool Has(Component c, Aura a) =>
        c != null && until.TryGetValue(c.gameObject.GetInstanceID(), out float[] arr) && Time.time < arr[(int)a];

    public static bool Any(Component c)
    {
        if (c == null || !until.TryGetValue(c.gameObject.GetInstanceID(), out float[] arr)) return false;
        for (int i = 0; i < arr.Length; i++) if (Time.time < arr[i]) return true;
        return false;
    }

    private static void Prune()
    {
        dead.Clear();
        foreach (var kv in until)
        {
            bool any = false;
            foreach (float t in kv.Value) if (t > Time.time) { any = true; break; }
            if (!any) dead.Add(kv.Key);
        }
        foreach (int k in dead) until.Remove(k);
    }

    public static Sprite Icon(Aura a)
    {
        if (icons == null)
        {
            icons = new Sprite[IconNames.Length];
            for (int i = 0; i < IconNames.Length; i++)
            {
                icons[i] = Resources.Load<Sprite>("Image/UI/Status/" + IconNames[i]);
                if (icons[i] != null) icons[i].texture.filterMode = FilterMode.Point;
            }
        }
        return icons[(int)a];
    }

    // 체력 바 옆 아이콘 줄 (포탑·플레이어용). parent 안에서 x0부터 오른쪽으로 켜진 것만 채움
    public class Row
    {
        private readonly Image[] imgs;
        private readonly Aura[] kinds;
        private readonly float size, gap;
        private readonly Vector2 start;

        public Row(RectTransform parent, Vector2 start, float size, params Aura[] kinds)
        {
            this.kinds = kinds; this.size = size; this.gap = 2f; this.start = start;
            imgs = new Image[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                GameObject go = new GameObject("Aura_" + kinds[i], typeof(RectTransform), typeof(Image));
                go.layer = parent.gameObject.layer;
                RectTransform rt = (RectTransform)go.transform;
                rt.SetParent(parent, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.sizeDelta = new Vector2(size, size);
                imgs[i] = go.GetComponent<Image>();
                imgs[i].sprite = Icon(kinds[i]);
                imgs[i].preserveAspect = true;
                imgs[i].raycastTarget = false;
                imgs[i].enabled = false;
            }
        }

        public void Update(Component target)
        {
            int slot = 0;
            for (int i = 0; i < imgs.Length; i++)
            {
                bool v = imgs[i].sprite != null && Has(target, kinds[i]);
                if (imgs[i].enabled != v) imgs[i].enabled = v;
                if (!v) continue;
                imgs[i].rectTransform.anchoredPosition = start + new Vector2(slot * (size + gap), 0f);
                slot++;
            }
        }
    }
}
