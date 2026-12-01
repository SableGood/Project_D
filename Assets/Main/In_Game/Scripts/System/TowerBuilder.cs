using UnityEngine;
using UnityEngine.EventSystems;
using System.Collections.Generic;

public class TowerBuilder : MonoBehaviour
{
    [Header("건설 설정 (1~5번 슬롯)")]
    [Tooltip("순서대로 TR010 ~ TR050 타워 프리팹을 넣으세요.")]
    public GameObject[] towerPrefabs;
    [Tooltip("순서대로 TR010 ~ TR050 타워의 미리보기용 프리팹을 넣으세요.")]
    public GameObject[] previewPrefabs;
    public float gridSize = 2.0f;   // v172부터 쓰지 않음: 1m 타일(BuildGrid) 위에 포탑 2×2칸
    public const int TurretTiles = 1;   // v204 칸 2.5m → 포탑 1칸 (v199 1m 칸 3×3)
    public static TowerBuilder Instance { get; private set; }
    private readonly List<Vector2Int> footTiles = new List<Vector2Int>();
    private readonly List<Vector2Int> placeTiles = new List<Vector2Int>();

    [Header("최대 건설 가능 거리")]
    public float maxBuildDistance = 10.0f;

    [Header("미리보기 색상")]
    public Material matGreen;
    public Material matRed;

    [Header("충돌 판정 레이어")]
    public LayerMask obstacleLayer;

    [Header("설치된 타워 레이어")]
    [Tooltip("건설한 타워(자식 포함)를 이 레이어로 바꿉니다. 이 레이어는 충돌 판정에도 자동 포함됩니다.")]
    public string builtTowerLayerName = "Tower";

    [Header("건설 비용")]
    [Tooltip("포탑 데이터(Mob_Data의 '비용' 칸)를 찾지 못했을 때 쓰는 비용")]
    public int defaultTowerCost = 100;

    [Header("지면 배치")]
    [Tooltip("지면 높이를 찾을 때 위에서 아래로 레이를 쏘는 시작 높이")]
    public float groundProbeHeight = 50f;

    // 런타임 캐싱 변수들
    private GameObject[] instantiatedPreviews; // 생성된 미리보기 오브젝트들을 담아둘 배열
    private GameObject currentPreviewObj;      // 현재 화면에 띄워진 미리보기 오브젝트
    private Renderer[] currentPreviewRenderers; // 미리보기 오브젝트의 렌더러들 (자식 메쉬 포함)

    private int currentTowerIndex = 0;         // 현재 선택된 타워 번호 (0 ~ 4)
    private bool isBuildMode = false;
    private bool canBuild = false;
    private Material appliedPreviewMat;        // 미리보기에 현재 칠해진 색 (바뀔 때만 다시 칠함)
    private bool waitForMouseRelease = false; // 건설 클릭 후 버튼을 뗄 때까지 사격 차단

    // ★ 칸(그리드) 단위 점유 기록: 콜라이더/레이어 설정과 상관없이 같은 칸에 두 번 짓지 못하게 막는 2중 안전장치
    private readonly Dictionary<Vector2Int, GameObject> occupiedCells = new Dictionary<Vector2Int, GameObject>();
    private int builtTowerLayer = -1;

    // ★ 지면 배치: 프리팹의 기준점(피벗)이 어디에 있든 "모델 바닥"이 지면에 닿도록 맞춤
    private float previewBottomOffset = 0f; // 미리보기 피벗 ~ 모델 바닥 사이 높이
    private float currentGroundY = 0f;      // 현재 칸의 지면 높이

    // ★ 건설 모드이거나, 방금 건설한 클릭을 아직 누르고 있으면 true → PlayerWeaponManager가 사격하지 않음
    public bool BlocksFiring => isBuildMode || waitForMouseRelease;

    // ★ 비용/HUD용
    private EntityData[] towerDataCache;
    private bool placementOk = false;   // 자리만 놓고 보면 설치 가능 (골드와 무관)
    public int SlotCount => towerPrefabs != null ? towerPrefabs.Length : 0;
    public int SelectedSlot => isBuildMode ? currentTowerIndex : -1;
    // 엘리트 상점에서 해금한 포탑만 지을 수 있음 (처음에는 RunProgress.StartTurrets)
    public bool IsUnlocked(int index) { GameObject p = GetTowerPrefab(index); return p != null && RunProgress.IsTurretUnlocked(p.name); }
    public GameObject GetTowerPrefab(int index) => (towerPrefabs != null && index >= 0 && index < towerPrefabs.Length) ? towerPrefabs[index] : null;

    void Awake() { Instance = this; }
    void OnDestroy() { if (Instance == this) Instance = null; if (BuildGrid.TowerTaken == (System.Func<Vector2Int, bool>)IsCellOccupied) BuildGrid.TowerTaken = null; }

    void Start()
    {
        BuildGrid.TowerTaken = IsCellOccupied;
        if (GetComponent<WallBuilder>() == null) gameObject.AddComponent<WallBuilder>();   // v172 X = 벽 건설
        // 미리보기 오브젝트를 담을 빈 배열 공간을 슬롯 개수(보통 5개)만큼 초기화합니다.
        instantiatedPreviews = new GameObject[previewPrefabs.Length];

        // 설치된 타워 레이어를 충돌 판정 대상에 자동 포함
        builtTowerLayer = LayerMask.NameToLayer(builtTowerLayerName);
        if (builtTowerLayer >= 0) obstacleLayer |= (1 << builtTowerLayer);
        else Debug.LogWarning($"TowerBuilder: '{builtTowerLayerName}' 레이어가 없습니다. 칸 점유 기록으로만 겹침을 막습니다.");

        // 하단 통합 HUD (체력·스킬·포탑 슬롯·골드·무기)
        GameHUD.Ensure();
        if (GetComponent<TowerSelection>() == null) gameObject.AddComponent<TowerSelection>();   // v154 포탑 선택 (우클릭)
    }

    // 포탑 데이터: 프리팹의 TurretAI에 연결된 데이터 → 없으면 Resources/Data/Entities/Turrets/Ent_{프리팹 이름}
    public EntityData GetTowerData(int index)
    {
        GameObject prefab = GetTowerPrefab(index);
        if (prefab == null) return null;
        if (towerDataCache == null || towerDataCache.Length != towerPrefabs.Length) towerDataCache = new EntityData[towerPrefabs.Length];
        if (towerDataCache[index] != null) return towerDataCache[index];

        EntityData data = null;
        TurretAI turret = prefab.GetComponentInChildren<TurretAI>(true);
        if (turret != null) data = turret.myData;
        if (data == null)
        {
            SupportTower support = prefab.GetComponentInChildren<SupportTower>(true);
            if (support != null) data = support.myData;
        }
        if (data == null) data = Resources.Load<EntityData>($"Data/Entities/Turrets/Ent_{prefab.name}");
        towerDataCache[index] = data;
        return data;
    }

    public static float TowerPriceMul = 1.3f;   // v173 포탑이 값에 비해 너무 셈 (친구 피드백)
    public int GetTowerCost(int index)
    {
        EntityData data = GetTowerData(index);
        int baseCost = (data != null && data.cost > 0) ? data.cost : defaultTowerCost;
        return Jobs.TurretPrice(Mathf.RoundToInt(baseCost * TowerPriceMul)); // v173 전체 +30% → 직업 할인 (공돌이 -30%, 학생 -10%)
    }

    // v200 포탑 코드(TR010 등)의 지금 건설 값 (테크 트리 강화 비용의 기준). 슬롯에 없으면 기본값
    public int BuildPriceOf(string code)
    {
        for (int i = 0; i < SlotCount; i++)
        {
            GameObject p = GetTowerPrefab(i);
            if (p != null && p.name == code) return GetTowerCost(i);
        }
        return Jobs.TurretPrice(Mathf.RoundToInt(defaultTowerCost * TowerPriceMul));
    }

    // ===== 포탑 판매 (X: 마우스가 가리키는 포탑, 낸 값의 70% 돌려받음) =====
    public const float SellRefund = 0.7f;
    private readonly Dictionary<GameObject, int> paidCost = new Dictionary<GameObject, int>();

    public int BuiltCount
    {
        get
        {
            var set = new HashSet<GameObject>();
            foreach (var pair in occupiedCells) if (pair.Value != null && pair.Value.activeInHierarchy) set.Add(pair.Value);
            return set.Count;
        }
    }

    // 이 포탑을 지을 때 낸 골드 (자폭 포탑 재능의 환급 등)
    public int PaidCostOf(GameObject tower)
    {
        if (tower == null) return 0;
        return paidCost.TryGetValue(tower, out int c) ? c : defaultTowerCost;
    }

    // v154 화면의 한 점(커서, 1인칭은 화면 가운데) 아래 설치된 포탑 (없으면 null)
    public GameObject TowerUnder(Ray ray) => TowerUnder(ray, out _);
    public GameObject TowerUnder(Ray ray, out float dist)
    {
        dist = float.MaxValue;
        int mask = builtTowerLayer >= 0 ? (1 << builtTowerLayer) : obstacleLayer.value;
        if (Physics.Raycast(ray, out RaycastHit hit, 300f, mask, QueryTriggerInteraction.Ignore))
            foreach (var pair in occupiedCells)
                if (pair.Value != null && pair.Value.activeInHierarchy && hit.transform.IsChildOf(pair.Value.transform)) { dist = hit.distance; return pair.Value; }
        // v156 포탑 콜라이더(ProBuilder 메쉬)가 비어 있어 광선에 안 잡힘 → 그림 상자(렌더러 범위)로 찾기
        GameObject best = null;
        foreach (var pair in occupiedCells)
        {
            GameObject t = pair.Value;
            if (t == null || !t.activeInHierarchy) continue;
            if (!TowerBounds(t, out Bounds b)) continue;
            if (b.IntersectRay(ray, out float d) && d < dist) { dist = d; best = t; }
        }
        return best;
    }

    private readonly Dictionary<GameObject, Renderer[]> towerRenderers = new Dictionary<GameObject, Renderer[]>();
    public void RefreshBounds(GameObject t) { if (t != null) towerRenderers.Remove(t); }   // v200 강화로 모양이 바뀌면 다시 모음
    private bool TowerBounds(GameObject t, out Bounds b)
    {
        b = default;
        if (!towerRenderers.TryGetValue(t, out Renderer[] rs) || rs == null)
        {
            var list = new List<Renderer>();
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
                if ((r is MeshRenderer || r is SkinnedMeshRenderer || r is SpriteRenderer) && !r.name.StartsWith("SelOutline")) list.Add(r);
            rs = list.ToArray();
            towerRenderers[t] = rs;
        }
        bool any = false;
        foreach (Renderer r in rs)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return any;
    }

    // v176 포탑 강화 비용을 낸 골드에 더함 (판매 환급에 포함)
    public void AddPaid(GameObject tower, int amount)
    {
        if (tower == null || amount <= 0) return;
        paidCost[tower] = PaidCostOf(tower) + amount;
    }

    public int RefundOf(GameObject tower) => Mathf.FloorToInt((paidCost.TryGetValue(tower, out int c) ? c : defaultTowerCost) * SellRefund);

    // v154 포탑 판매 (선택 후 Q)
    public void SellTower(GameObject tower)
    {
        if (tower == null) return;
        int paid = paidCost.TryGetValue(tower, out int c) ? c : defaultTowerCost;
        int refund = Mathf.FloorToInt(paid * SellRefund);
        var cells = new List<Vector2Int>();
        foreach (var pair in occupiedCells) if (pair.Value == tower) cells.Add(pair.Key);
        foreach (Vector2Int cell in cells) occupiedCells.Remove(cell);
        paidCost.Remove(tower);
        if (tower.TryGetComponent(out PooledObject po)) po.ReleaseToPool(); else Destroy(tower);
        if (GoldManager.Instance != null) GoldManager.Instance.Add(refund);
        AugmentManager.Toast($"포탑 판매 +{refund} G");
    }

    // HUD 슬롯 클릭 등 외부에서 선택 (키보드 1~5와 동일)
    public void SelectSlot(int index) => SelectTower(index);

    void Update()
    {
        if (waitForMouseRelease && !Input.GetMouseButton(0)) waitForMouseRelease = false;

        HandleInput();

        // 건설 모드 중일 때 미리보기 위치 갱신 및 좌클릭 건설 처리
        if (isBuildMode && currentPreviewObj != null)
        {
            UpdatePreviewPosition();

            bool pointerOnUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (Input.GetMouseButtonDown(0) && !pointerOnUI)
            {
                if (canBuild)
                {
                    if (BuildTower()) CancelBuildMode();
                    waitForMouseRelease = true;
                }
                else if (placementOk)
                {
                    // 자리는 괜찮은데 골드가 부족 → HUD에 알림 + v173 건설 모드 끔 (다음 클릭은 사격)
                    if (GoldManager.Instance != null) GoldManager.Instance.NotifyShort(GetTowerCost(currentTowerIndex));
                    CancelBuildMode();
                    waitForMouseRelease = true;
                }
            }
        }
    }

    private void HandleInput()
    {
        // 재능 선택창이 열려 있거나 방금 닫혔으면 숫자 키는 선택창 몫
        if (AugmentManager.IsOpen || Time.frameCount <= AugmentManager.ClosedFrame + 1) return;

        // v154 X 판매 → 포탑 우클릭 선택 후 Q 판매 / E 업그레이드 (TowerSelection)

        // 1번(0) ~ 5번(4) 키 입력 감지
        if (Input.GetKeyDown(KeyCode.Alpha1)) SelectTower(0);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SelectTower(1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SelectTower(2);
        if (Input.GetKeyDown(KeyCode.Alpha4)) SelectTower(3);
        if (Input.GetKeyDown(KeyCode.Alpha5)) SelectTower(4);
    }

    private void SelectTower(int index)
    {
        // 배열 범위를 벗어나거나 해당 슬롯에 프리팹이 비어있으면 무시
        if (index >= towerPrefabs.Length || towerPrefabs[index] == null) return;
        if (!IsUnlocked(index))
        {
            AugmentManager.Toast($"{index + 1}번 포탑은 아직 잠겨 있어요 · 엘리트 상점에서 해금");
            return;
        }

        // 이미 같은 타워를 들고 있는 상태에서 해당 키를 한 번 더 누르면 건설 모드 취소 (토글 기능)
        if (isBuildMode && currentTowerIndex == index)
        {
            CancelBuildMode();
            return;
        }

        // v173 골드가 모자라면 건설 모드에 들어가지 않음 (좌클릭이 사격으로 그대로 나가게)
        if (GoldManager.Instance != null && !GoldManager.Instance.CanAfford(GetTowerCost(index)))
        {
            GoldManager.Instance.NotifyShort(GetTowerCost(index));
            if (isBuildMode) CancelBuildMode();
            return;
        }

        // 새로운 타워 선택 및 건설 모드 진입
        if (WallBuilder.Instance != null) WallBuilder.Instance.Cancel();
        currentTowerIndex = index;
        isBuildMode = true;
        StartBuildMode();
    }

    private void StartBuildMode()
    {
        // 기존에 켜져 있던 다른 미리보기 오브젝트가 있다면 끕니다.
        if (currentPreviewObj != null)
        {
            currentPreviewObj.SetActive(false);
        }

        // 해당 인덱스의 미리보기가 아직 씬에 생성되지 않았다면 최초 1회 생성 (Instantiate)
        if (instantiatedPreviews[currentTowerIndex] == null)
        {
            instantiatedPreviews[currentTowerIndex] = Instantiate(previewPrefabs[currentTowerIndex]);
            TowerBaseShrink.Apply(instantiatedPreviews[currentTowerIndex]);   // v204 하부 1칸 크기
            MakePreviewOnly(instantiatedPreviews[currentTowerIndex]);
        }

        // 현재 미리보기 객체 갱신 및 활성화
        currentPreviewObj = instantiatedPreviews[currentTowerIndex];
        currentPreviewObj.SetActive(true);

        // ProBuilder로 만든 타워는 자식 오브젝트 여러 개로 이루어져 있을 수 있으므로 GetComponentsInChildren 사용
        currentPreviewRenderers = currentPreviewObj.GetComponentsInChildren<Renderer>();
        appliedPreviewMat = null; // 새 미리보기는 다시 칠하도록
        previewBottomOffset = GetBottomOffset(currentPreviewObj);
    }

    // v207 짓기 전 사거리·영향 범위: 노란 반투명 원 (설치하면 사라짐)
    public static Color RangeViewColor = new Color(1f, 0.86f, 0.25f, 1f);
    private SpriteRenderer rangeView;
    private static Sprite rangeSprite;
    private float[] rangeCache;

    public float PreviewRange(int index)
    {
        if (rangeCache == null || rangeCache.Length != SlotCount) rangeCache = new float[SlotCount];
        if (index < 0 || index >= SlotCount) return 0f;
        if (rangeCache[index] > 0f) return rangeCache[index] * Jobs.TurretRangeMul;
        float r = 0f;
        EntityData d = GetTowerData(index);
        if (d != null && d.defaultWeapon != null) r = d.defaultWeapon.attackRange;
        GameObject p = GetTowerPrefab(index);
        if (r <= 0f && p != null)
        {
            foreach (Weapon w in p.GetComponentsInChildren<Weapon>(true)) r = Mathf.Max(r, w.attackRange);
            foreach (SupportTower s in p.GetComponentsInChildren<SupportTower>(true)) r = Mathf.Max(r, s.range);
        }
        rangeCache[index] = r;
        return r * Jobs.TurretRangeMul;
    }

    private void ShowRangeView(Vector3 ground, float radius)
    {
        if (radius <= 0f) { HideRangeView(); return; }
        if (rangeSprite == null) rangeSprite = MakeRangeSprite(128);
        if (rangeView == null)
        {
            var go = new GameObject("BuildRangeView");
            go.layer = 2; // Ignore Raycast
            rangeView = go.AddComponent<SpriteRenderer>();
            rangeView.sprite = rangeSprite;
            rangeView.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "BuildRange (runtime)" };
            rangeView.sortingOrder = 5;
            rangeView.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rangeView.receiveShadows = false;
        }
        rangeView.color = RangeViewColor;
        rangeView.transform.SetPositionAndRotation(ground + Vector3.up * 0.06f, Quaternion.Euler(90f, 0f, 0f));
        rangeView.transform.localScale = Vector3.one * radius * 2f;
        if (!rangeView.gameObject.activeSelf) rangeView.gameObject.SetActive(true);
    }

    private void HideRangeView()
    {
        if (rangeView != null && rangeView.gameObject.activeSelf) rangeView.gameObject.SetActive(false);
    }

    // 지름 1유닛: 옅은 속 + 2px 테두리 (도트)
    private static Sprite MakeRangeSprite(int n)
    {
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        float c = (n - 1) * 0.5f, R = n * 0.5f - 0.5f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                byte a = d > R ? (byte)0 : d > R - 2f ? (byte)170 : (byte)46;
                px[y * n + x] = new Color32(255, 255, 255, a);
            }
        tex.SetPixels32(px); tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n, 0, SpriteMeshType.FullRect);
    }

    // ★ 미리보기는 '보이기만' 하도록 전투 기능을 제거
    //   (미리보기 프리팹 안에 무기 프리팹(P_Weapon_Rapid 등)이 들어 있으면, 무기가 자동 사격 모드라 몹을 공격하던 버그)
    private static void MakePreviewOnly(GameObject preview)
    {
        foreach (TurretAI t in preview.GetComponentsInChildren<TurretAI>(true)) { t.enabled = false; Destroy(t); }
        foreach (SupportTower s in preview.GetComponentsInChildren<SupportTower>(true)) { s.enabled = false; Destroy(s); }
        foreach (Weapon w in preview.GetComponentsInChildren<Weapon>(true)) { w.enabled = false; Destroy(w); }
        foreach (Health h in preview.GetComponentsInChildren<Health>(true)) { h.enabled = false; Destroy(h); }
        // 충돌체도 끔 (조준 레이·몹 탐색·설치 검사에 걸리지 않도록)
        foreach (Collider c in preview.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        foreach (UnityEngine.AI.NavMeshObstacle o in preview.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true)) o.enabled = false;
    }

    public void CancelBuild() { if (isBuildMode) CancelBuildMode(); }

    private void CancelBuildMode()
    {
        isBuildMode = false;
        BuildGridView.Hide();
        HideRangeView();
        if (currentPreviewObj != null)
        {
            currentPreviewObj.SetActive(false);
        }
    }

    private void UpdatePreviewPosition()
    {
        Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
        Plane groundPlane = new Plane(Vector3.up, Vector3.zero);

        if (groundPlane.Raycast(ray, out float rayDistance))
        {
            Vector3 hitPoint = ray.GetPoint(rayDistance);

            // v172 타일 스냅: 1m 칸 위 2×2 (가운데는 칸 경계)
            Vector3 snapped = BuildGrid.Footprint(hitPoint, TurretTiles, TurretTiles, footTiles);
            float x = snapped.x, z = snapped.z;

            // ★ 높이 수정: 고정값(1.0) 대신 실제 지면 높이 + 모델 바닥 보정
            currentGroundY = GetGroundHeight(x, z);
            Vector3 snapPos = new Vector3(x, currentGroundY + previewBottomOffset, z);
            currentPreviewObj.transform.position = snapPos;

            // 위치 변경 후 설치 가능 여부 검사
            CheckPlacementValidity(snapPos);
        }
    }

    private void CheckPlacementValidity(Vector3 checkPos)
    {
        Vector2 playerPos2D = new Vector2(transform.position.x, transform.position.z);
        Vector2 checkPos2D = new Vector2(checkPos.x, checkPos.z);
        float distance = Vector2.Distance(playerPos2D, checkPos2D);

        bool isTooFar = distance > maxBuildDistance;

        if (isTooFar)
        {
            if (currentPreviewObj.activeSelf) currentPreviewObj.SetActive(false);
            HideRangeView();
            canBuild = false;
            placementOk = false;
            BuildGridView.Show(checkPos, footTiles, false);
        }
        else
        {
            if (!currentPreviewObj.activeSelf) currentPreviewObj.SetActive(true);
            ShowRangeView(new Vector3(checkPos.x, currentGroundY, checkPos.z), PreviewRange(currentTowerIndex));

            Vector3 halfExtents = new Vector3(TurretTiles * BuildGrid.Tile * 0.45f, 0.9f, TurretTiles * BuildGrid.Tile * 0.45f);
            Vector3 center = new Vector3(checkPos.x, currentGroundY + halfExtents.y + 0.05f, checkPos.z); // 지면 바로 위 공간 검사
            // v175 플레이어·Ignore Raycast(절벽·그리드·그림자 등)는 빼고 검사 — 빈 칸인데 내가 서 있다는 이유로 막히던 문제
            // v190 포탑·벽도 뺌: 칸 점유 기록(BuildGrid.AllFree)으로 정확히 막음. 물리 검사에 넣으면
            //      옆 포탑의 포신·머리(회전하며 칸 밖으로 튀어나옴)에 걸려 빈 칸인데도 못 짓던 문제
            int mask = obstacleLayer.value & ~((1 << 2) | LayerMask.GetMask("Player"));
            if (builtTowerLayer >= 0) mask &= ~(1 << builtTowerLayer);
            mask &= ~LayerMask.GetMask("Wall");
            bool isOverlapping = Physics.CheckBox(center, halfExtents, Quaternion.identity, mask, QueryTriggerInteraction.Ignore);

            // v172 네 칸 모두 비어 있어야 (땅·플레이 구역 안·포탑/벽 없음)
            placementOk = !isOverlapping && BuildGrid.AllFree(footTiles);
            bool affordable = GoldManager.Instance == null || GoldManager.Instance.CanAfford(GetTowerCost(currentTowerIndex));
            canBuild = placementOk && affordable; // 골드가 부족해도 미리보기는 빨간색
            BuildGridView.Show(checkPos, footTiles, canBuild);

            // ★ 하나의 오브젝트가 여러 머티리얼을 가져도 모두 초록/빨강으로 교체
            //   (최적화) 색이 바뀔 때만 칠하고, materials 대신 sharedMaterials를 써서 매 프레임 머티리얼 복제(메모리 누수)를 막음
            Material targetMat = canBuild ? matGreen : matRed;
            if (currentPreviewRenderers != null && targetMat != appliedPreviewMat)
            {
                for (int i = 0; i < currentPreviewRenderers.Length; i++)
                {
                    Renderer r = currentPreviewRenderers[i];
                    Material[] mats = new Material[r.sharedMaterials.Length];
                    for (int j = 0; j < mats.Length; j++) mats[j] = targetMat;
                    r.sharedMaterials = mats;
                }
                appliedPreviewMat = targetMat;
            }
        }
    }

    // 건설 성공 시 true (골드 차감 포함)
    private bool BuildTower()
    {
        Vector3 pos = currentPreviewObj.transform.position;

        placeTiles.Clear(); placeTiles.AddRange(footTiles);

        // 직업(헬스 중독자): 포탑 수 제한
        if (BuiltCount >= Jobs.TurretLimit)
        {
            AugmentManager.Toast($"포탑은 {Jobs.TurretLimit}개까지만 지을 수 있어요 · 포탑 우클릭 → Q로 판매");
            return false;
        }

        // ★ 건설 비용 차감 (부족하면 건설하지 않음)
        int cost = GetTowerCost(currentTowerIndex);
        if (GoldManager.Instance != null && !GoldManager.Instance.TrySpend(cost)) return false;

        // PoolManager를 이용해 선택된 타워(currentTowerIndex)를 바닥에 소환
        GameObject tower = PoolManager.Instance.Spawn(towerPrefabs[currentTowerIndex], pos, Quaternion.identity);
        if (tower == null)
        {
            if (GoldManager.Instance != null) GoldManager.Instance.Add(cost); // 실패하면 환불
            return false;
        }

        // ★ 높이 수정: 실제 타워 모델의 바닥이 지면에 닿도록 보정 (미리보기와 타워 프리팹의 피벗이 달라도 정확히 맞춤)
        Vector3 placed = tower.transform.position;
        placed.y = currentGroundY + GetBottomOffset(tower);
        tower.transform.position = placed;

        // ★ 겹침 버그 수정: 타워 프리팹이 Default 레이어라 충돌 판정에 안 잡히던 문제 → 설치 시 Tower 레이어로 변경
        if (builtTowerLayer >= 0) SetLayerRecursively(tower, builtTowerLayer);

        // ★ 타워 체력: 프리팹에 Health가 없으면 붙이고, 포탑 데이터(Mob_Data의 TR 항목)로 체력/방어력 설정
        //    → 몹(특히 공성 몹)이 타워를 공격해 파괴할 수 있게 됨
        Health towerHealth = tower.GetComponent<Health>();
        if (towerHealth == null) towerHealth = tower.AddComponent<Health>();
        EntityData towerData = GetTowerData(currentTowerIndex);
        if (towerData != null && towerData.maxHp > 0f) towerHealth.InitStats(towerData);
        else towerHealth.InitStats(200f, 0f); // 데이터가 없으면 임시 체력

        // ★ 포탑 머리 위 상태 표시 (이름 + 체력)
        TowerStatusBar.Attach(tower, towerData);
        // ★ 3D 외곽선이 모서리에서 끊기지 않도록 부드러운 노멀 준비 (같은 메쉬는 1회만 계산)
        TowerBaseShrink.Apply(tower);   // v204 하부 몸체를 1칸(2.5m)에 맞게
        GroundTower(tower);             // v204 하부 바닥이 땅에 딱 닿게 (하부 메쉬 기준)
        OutlineNormals.Bake(tower);
        // ★ v126 TR 시리즈 긴급 전개: 하부 → 링 → 상부 순서로 하늘에서 떨어져 결합 (그동안 무적·작동 정지)
        TowerDrop.Play(tower);

        // (풀에서 재사용된 타워라면 예전 칸 기록은 지움)
        List<Vector2Int> stale = new List<Vector2Int>();
        foreach (var pair in occupiedCells) if (pair.Value == tower) stale.Add(pair.Key);
        foreach (Vector2Int c in stale) occupiedCells.Remove(c);

        foreach (Vector2Int t in placeTiles) occupiedCells[t] = tower;   // v172 2×2칸
        paidCost[tower] = cost;
        return true;
    }

    // 해당 위치의 지면 높이 (타워/플레이어/몹은 무시). 지면을 못 찾으면 0
    private float GetGroundHeight(float x, float z)
    {
        int groundMask = ~(obstacleLayer.value | (1 << 2)); // 2 = Ignore Raycast
        Vector3 origin = new Vector3(x, groundProbeHeight, z);
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, groundProbeHeight * 2f, groundMask, QueryTriggerInteraction.Ignore))
            return hit.point.y;
        return 0f;
    }

    // v204 포탑 하부(뿌리 메쉬) 바닥을 그 자리 땅 높이에 맞춤. 다른 렌더러(상태 바·부품 등)는 안 봄
    public static void GroundTower(GameObject t)
    {
        if (t == null) return;
        Renderer r = t.GetComponent<Renderer>();
        if (r == null) return;
        Vector3 p = t.transform.position;
        int mask = ~LayerMask.GetMask("Mob", "Player", "Ignore Raycast", "UI", "Tower");
        float ground = 0f, best = float.MinValue;
        foreach (RaycastHit h in Physics.RaycastAll(new Vector3(p.x, p.y + 20f, p.z), Vector3.down, 60f, mask, QueryTriggerInteraction.Ignore))
            if (!h.collider.transform.IsChildOf(t.transform) && h.point.y > best) { best = h.point.y; ground = h.point.y; }
        p.y += ground - r.bounds.min.y;
        t.transform.position = p;
    }

    // 오브젝트의 피벗에서 모델 바닥(렌더러 기준 가장 낮은 지점)까지의 높이
    private static float GetBottomOffset(GameObject obj)
    {
        Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0f;

        float minY = float.MaxValue;
        foreach (Renderer r in renderers)
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
            minY = Mathf.Min(minY, r.bounds.min.y);
        }
        return minY == float.MaxValue ? 0f : obj.transform.position.y - minY;
    }

    // 칸에 타워가 있고, 그 타워가 아직 살아있으면(활성) 점유 중
    private bool IsCellOccupied(Vector2Int cell)
    {
        if (!occupiedCells.TryGetValue(cell, out GameObject tower)) return false;
        if (tower != null && tower.activeInHierarchy) return true;
        occupiedCells.Remove(cell); // 파괴/풀 반환된 타워 칸은 비움
        return false;
    }

    private static void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform) SetLayerRecursively(child.gameObject, layer);
    }
}