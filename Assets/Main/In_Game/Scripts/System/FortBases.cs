using UnityEngine;

// v201 거점 A~E. v204 거점 고르기 없앰 → 맵 가운데에서 시작, 처음 벽 없음 (X로 직접 지음)
// v209 거점별 지형 효과(A 감속·B 벽 할인·D 피해 감소·E 벽 체력)는 모두 지움 → 이름과 범위만 남음
//  - 플레이어가 거점에 들어가면 이름을 한 번 알려 줌
//  - 거점별 특징·기믹을 다시 넣을 땐 여기에 (At(id, 위치)로 그 거점 안인지 확인)
public class FortBases : MonoBehaviour
{
    public class Info { public string id, name; }

    public static readonly Info[] All =
    {
        new Info { id = "A", name = "서쪽 협곡" },
        new Info { id = "B", name = "남서 폐허" },
        new Info { id = "C", name = "남쪽 요새" },
        new Info { id = "D", name = "남동 바위굴" },
        new Info { id = "E", name = "동쪽 바위 요새" },
    };

    public static bool At(string id, Vector3 p, float margin = 0.3f)
    {
        if (!FortLayout.Active) return false;
        int z = FortLayout.ZoneIndex(id);
        return z >= 0 && FortLayout.InZone(z, p, margin);
    }

    private static FortBases runner;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { runner = null; }

    // v204 시작: 맵 가운데(배치 파일 player 줄), 벽 없음
    public static void Init()
    {
        if (!FortLayout.Active) return;
        FortLayout.SetHome(-1, FortLayout.DefaultStart);
        for (int i = FortWall.All.Count - 1; i >= 0; i--) if (FortWall.All[i] != null) Destroy(FortWall.All[i].gameObject);
        FortWall.All.Clear();
        if (runner == null) runner = new GameObject("FortBases").AddComponent<FortBases>();
    }

    private int lastZone = -2;
    private float nextTick;

    void Update()
    {
        if (Time.time < nextTick) return;
        nextTick = Time.time + 0.3f;
        ZoneNotice();
    }

    // 거점에 들어가면 이름 안내
    private void ZoneNotice()
    {
        Transform pl = GameManager.Instance != null ? GameManager.Instance.playerTransform : null;
        if (pl == null) return;
        int found = -1;
        for (int i = 0; i < All.Length; i++) if (At(All[i].id, pl.position, -0.5f)) { found = i; break; }
        if (found == lastZone) return;
        if (found >= 0 && lastZone != -2) AugmentManager.Toast($"거점 {All[found].id} {All[found].name}");
        lastZone = found;
    }
}
