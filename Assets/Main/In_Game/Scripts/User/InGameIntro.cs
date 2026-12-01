using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// v149 In_Game 시작 연출 + 출동 준비 (예전 전체 화면 SetupScreen 대신)
//  1) 카메라가 하늘에서 바닥(시작 지점)을 향해 빙글 돌며 내려옴 (클릭/Space/Enter로 건너뛰기)
//  2) 바닥을 가까이 보여 주는 동안, 화면 위쪽을 덮는 출동 준비 판이 덜컹거리며 내려옴 (v150: 재능·상점 창과 같은 양식)
//       난이도 · 테스트 모드 · 직업 8개(아이콘+이름 한 줄) · 고른 직업 설명. 아래 가운데에 [출동] 버튼
//       위쪽 HUD(웨이브 타이머 등)는 이 판에 가려짐
//     v156: 판 아래(출동 버튼 위)에 조작키 안내 (KeyGuide: 키보드 모양 + 마우스 + 분류별 설명)
//  3) 출동 → 판이 위로 들어가고, 카메라가 게임 화면 높이로 줌 아웃 → 캐릭터가 공중에서 떨어져 착지 (먼지 + 쿵)
//  캐릭터는 고르지 않음 (항상 0번 = 침팬지)
//  키보드: ← → 또는 A D = 직업, 1 2 3 = 난이도, T = 테스트 모드, Enter = 출동
//  v204 거점 고르기 없앰 → 항상 맵 가운데에서 시작 (거점 A~E 효과는 그 자리에서 늘 켜짐, FortBases)
public class InGameIntro : MonoBehaviour
{
    private static readonly string[] DifficultyNames = { "쉬움", "보통", "어려움" };

    // ===== 카메라 =====
    // v157 멀미 줄이기: 매번 같은 길 (시작 각도 고정) + 회전 적게 + 천천히 출발·천천히 멈춤 + 고르는 동안 흔들림 없음
    public static float SwirlTime = 3.0f;          // 내려오는 시간
    public static float SwirlTurns = 0.12f;        // 몇 바퀴 (0.12 = 약 43도만 돎)
    public static float StartAngle = 137f;         // 시작 방향 (180 = 남쪽, 게임 화면과 같은 방향에서 끝나게)
    public static float StartHeight = 30f, StartRadius = 16f;
    public static float FovExtra = 6f;             // 시작 화각 추가 (작을수록 덜 어지러움)
    public static float StartTalentDelay = 0.35f;  // 착지 후 시작 재능 창까지
    public static float GoalShowTime = 3.2f;       // 목표 안내가 떠 있는 시간
    public static Vector3 CloseOffset = new Vector3(0f, 4.2f, -3.0f);   // 고르는 동안 바닥을 가까이 보는 자리 (시작 지점 기준)
    public static float ZoomOutTime = 1.1f;
    public static float DropHeight = 14f, DropTime = 0.45f;

    // ===== 출동 준비 판 (재능 선택·상점 창과 같은 색) =====
    public static float BandHeight = 500f;         // 화면 위를 덮는 판 높이 (1920x1080 기준)
    public static float GoBottom = 64f;            // 출동 버튼 아랫변 높이
    private static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out Color c); return c; }
    private static readonly Color PanelBg = Hex("#3A3A3A"), RowBg = Hex("#333331"), Line = Hex("#4C4C4A"), LineStrong = Hex("#6A6A66");
    private static readonly Color Accent = Hex("#C6E7A7"), Dark = Hex("#232323"), TextMain = Hex("#EDEDE6"), TextSub = Hex("#A8A8A0");
    private static readonly Color Cons = Hex("#F08A7A");

    private GameManager gm;
    private int difficulty = 1, job = 0;
    private Vector3 center;
    private bool skip, confirmed, panelsReady;

    private RectTransform root, band, goBtn;
    private CanvasGroup bandGroup, goGroup, guideGroup;
    private KeyGuide guide;
    public static float GuideGap = 20f;   // 출동 버튼과 조작키 안내 사이
    private class Choice { public Image frame, inner; public Text label; public bool hover; }
    private Choice[] diffs, jobs;
    private Choice test;
    private Text detailName, detailPros, detailCons;
    private Image detailIcon;

    public static InGameIntro Begin(GameManager manager)
    {
        GameObject go = new GameObject("InGameIntro", typeof(RectTransform));
        InGameIntro s = go.AddComponent<InGameIntro>();
        s.gm = manager;
        return s;
    }

    void Start()
    {
        difficulty = Mathf.Clamp(gm != null ? gm.SelectedDifficulty : 1, 0, 2);
        job = Mathf.Clamp(gm != null ? gm.SelectedJob : 0, 0, JobData.All.Length - 1);
        center = gm != null && gm.spawnPoint != null ? gm.spawnPoint.position : Vector3.zero;
        BuildCanvas();
        StartCoroutine(Run());
    }

    void OnDestroy() { CameraController.OverrideActive = false; }

    void Update()
    {
        if (!panelsReady)
        {
            if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) skip = true;
            return;
        }
        if (confirmed) return;
        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) ChangeJob(-1);
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) ChangeJob(1);
        if (Input.GetKeyDown(KeyCode.Alpha1)) SetDifficulty(0);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SetDifficulty(1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SetDifficulty(2);
        if (Input.GetKeyDown(KeyCode.T)) ToggleTest();
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) confirmed = true;
    }

    // ================= 흐름 =================
    private IEnumerator Run()
    {
        CameraController.OverrideActive = true;
        Vector3 look = center + Vector3.up * 0.3f;
        Vector3 closePos = center + CloseOffset;
        Quaternion closeRot = Quaternion.LookRotation(look - closePos);
        float fov = 60f;
        if (CameraController.Main != null) { CameraController.Main.GetTopDownPose(center, out _, out _, out fov); }

        // v207 1) 맵 전체를 위에서 훑어 봄 (거점·몹이 오는 곳 이름표) → 시작 지점 가까이로 내려옴 → 출동 준비
        //  (예전: 하늘에서 빙글 돌며 내려옴 → 출동 준비 → 출동 뒤에 훑어 보기. 에디터에서 게임 화면을 클릭하면 바로 건너뛰어 안 보였음)
        for (int i = 0; i < 2 && !IslandMap.Active; i++) yield return null;   // 맵이 먼저 만들어지게
        float t0 = Time.unscaledTime;
        if (IslandMap.Active)
        {
            yield return StartCoroutine(Overview(fov, closePos, closeRot, true));
            skip = true;
        }
        float startAng = StartAngle;
        while (!skip)
        {
            float u = Mathf.Clamp01((Time.unscaledTime - t0) / SwirlTime);
            float e = u < 0.5f ? 4f * u * u * u : 1f - Mathf.Pow(-2f * u + 2f, 3f) / 2f;   // 천천히 출발 · 천천히 멈춤
            float ang = (startAng + SwirlTurns * 360f * e) * Mathf.Deg2Rad;
            float r = Mathf.Lerp(StartRadius, 0f, e);
            Vector3 orbit = center + new Vector3(Mathf.Sin(ang) * r, Mathf.Lerp(StartHeight, CloseOffset.y, e), Mathf.Cos(ang) * r);
            Vector3 pos = Vector3.Lerp(orbit, closePos, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, u)));
            Quaternion rot = Quaternion.LookRotation(look - pos);
            SetCam(pos, rot, Mathf.Lerp(fov + FovExtra, fov, e));
            if (u >= 1f) break;
            yield return null;
        }
        SetCam(closePos, closeRot, fov);

        // 2) 출동 준비 판이 위에서 내려옴
        yield return StartCoroutine(PanelsIn());
        panelsReady = true;
        // v157 고르는 동안 카메라는 가만히 → v201 거점을 바꾸면 그 거점으로 부드럽게 옮겨 감
        Vector3 camP = closePos, lookP = look;
        while (!confirmed)
        {
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime * 4f);
            camP = Vector3.Lerp(camP, center + CloseOffset, k);
            lookP = Vector3.Lerp(lookP, center + Vector3.up * 0.3f, k);
            SetCam(camP, Quaternion.LookRotation(lookP - camP), fov);
            yield return null;
        }

        // 3) 출동: 판 들어감 → 게임 시작(플레이어 생성) → 줌 아웃 → 착지
        Sfx.Play("UI/UI_Click", 0.6f, 0f);
        yield return StartCoroutine(PanelsOut());
        Vector3 fromPos = CameraController.OverridePos; Quaternion fromRot = CameraController.OverrideRot;
        if (gm != null) gm.BeginRun(difficulty, 0, job);
        Transform pl = gm != null ? gm.playerTransform : null;
        CharacterController cc = pl != null ? pl.GetComponent<CharacterController>() : null;
        PlayerController pc = pl != null ? pl.GetComponent<PlayerController>() : null;
        Vector3 rest = pl != null ? pl.position : center;
        Vector3 ground = new Vector3(rest.x, center.y, rest.z);
        if (pl != null)
        {
            if (cc != null) cc.enabled = false;
            if (pc != null) pc.enabled = false;
            pl.position = rest + Vector3.up * DropHeight;
        }
        Vector3 endPos = ground + new Vector3(0f, 10f, -7f); Quaternion endRot = Quaternion.Euler(55f, 0f, 0f);
        if (CameraController.Main != null) CameraController.Main.GetTopDownPose(ground, out endPos, out endRot, out fov);

        t0 = Time.unscaledTime;
        bool dropped = false;
        float dropStart = ZoomOutTime * 0.55f;
        while (true)
        {
            float t = Time.unscaledTime - t0;
            float u = Mathf.Clamp01(t / ZoomOutTime);
            float e = Mathf.SmoothStep(0f, 1f, u);
            SetCam(Vector3.Lerp(fromPos, endPos, e), Quaternion.Slerp(fromRot, endRot, e), fov);
            if (pl != null && !dropped)
            {
                float d = Mathf.Clamp01((t - dropStart) / DropTime);
                pl.position = rest + Vector3.up * DropHeight * (1f - d * d);   // 점점 빨라지며 떨어짐
                if (d >= 1f) { dropped = true; Land(pl, rest, cc, pc); }
            }
            if (u >= 1f && (dropped || pl == null)) break;
            yield return null;
        }
        CameraController.OverrideActive = false;

        // v157 착지하면 바로 시작 재능 하나 고르기 → 목표 안내
        yield return new WaitForSecondsRealtime(StartTalentDelay);
        AugmentManager am = AugmentManager.EnsureExists();
        am.Open("시작 재능", "출동! 시작 재능을 하나 고르세요", 0);
        while (AugmentManager.IsOpen) yield return null;
        yield return StartCoroutine(ShowGoal());
        Destroy(gameObject);
    }

    // v157 목표 안내 · v158 화면 가운데 + "왼쪽 카운트가 끝나면 몹이 몰려옴" (잠깐 떴다가 사라짐)
    public static float GoalY = 60f;
    private IEnumerator ShowGoal()
    {
        RectTransform box = NewRect("Goal", root);
        box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
        box.sizeDelta = new Vector2(1100f, FortLayout.Active ? 190f : 160f);
        box.anchoredPosition = new Vector2(0f, GoalY);
        CanvasGroup g = box.gameObject.AddComponent<CanvasGroup>();
        g.blocksRaycasts = false;
        Image bg = box.gameObject.AddComponent<Image>(); bg.color = new Color(0.14f, 0.14f, 0.13f, 0.82f);
        RectTransform edge = NewRect("Edge", box);
        edge.anchorMin = new Vector2(0f, 0f); edge.anchorMax = new Vector2(1f, 0f); edge.pivot = new Vector2(0.5f, 0f);
        edge.sizeDelta = new Vector2(0f, 3f); edge.anchoredPosition = Vector2.zero;
        edge.gameObject.AddComponent<Image>().color = Accent;
        string head = PlayerWeaponManager.TestModeAllWeapons ? "테스트 모드: F1을 누르면 몹들이 몰려옵니다!" : "왼쪽의 카운트가 끝나면 몹들이 몰려옵니다!";
        Text t = NewText(box, "Text", $"{head}\n<size=24><color=#C6E7A7>목표</color>  마음에 드는 거점의 입구를 벽(X)으로 막고 최대한 오래 버티세요</size>\n<size=18><color=#A8A8A0>1~5 포탑 설치 · 우클릭 포탑·벽 선택 · Esc 일시정지에서 조작키 보기</color></size>" + (FortLayout.Active ? "\n<size=20><color=#F2B06B>거점 A~E</color>  벽으로 입구를 막기 좋은 자리예요</size>" : ""), 36, TextMain, TextAnchor.MiddleCenter);
        Stretch(t.rectTransform);
        t.lineSpacing = 1.05f;
        float t0 = Time.unscaledTime;
        while (true)
        {
            float u = Time.unscaledTime - t0;
            if (u >= GoalShowTime + 0.5f) break;
            float a = u < 0.25f ? u / 0.25f : u > GoalShowTime ? 1f - (u - GoalShowTime) / 0.5f : 1f;
            g.alpha = Mathf.Clamp01(a);
            box.anchoredPosition = new Vector2(0f, GoalY + (1f - Mathf.Clamp01(u / 0.25f)) * 14f);
            yield return null;
        }
        Destroy(box.gameObject);
    }

    private void Land(Transform pl, Vector3 rest, CharacterController cc, PlayerController pc)
    {
        pl.position = rest;
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = true;
        if (pc != null) pc.enabled = true;
        Sfx.Play(TowerDrop.DeploySound, 0.8f, 0.04f);
        CameraController.Shake(0.18f, 0.25f);
        Vector3 c = new Vector3(rest.x, center.y + 0.1f, rest.z);
        for (int i = 0; i < 14; i++)
        {
            float a = (i + Random.value * 0.5f) / 14f * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            HitEffects.Smoke(c + dir * 0.4f, dir * Random.Range(1.6f, 2.6f) + Vector3.up * 0.4f, Random.Range(0.22f, 0.34f), Random.Range(0.6f, 0.9f), 0.6f, 1f);
        }
    }

    // ================= v206 전체 맵 훑어보기 =================
    //  출동 → 카메라가 위로 솟아 맵 전체를 내려다보며 천천히 기울어짐 → 시작 자리로 내려옴
    //  거점 A~E 이름·효과, 몹이 오는 곳을 화면에 띄움. 클릭·Space·Enter로 건너뛰기
    public static float OverviewUp = 1.5f, OverviewHold = 3.4f, OverviewDown = 1.3f;
    private IEnumerator Overview(float fov, Vector3 endPos, Quaternion endRot, bool fromTop)
    {
        if (!IslandMap.Active) yield break;
        Bounds mb = IslandMap.MapBounds;
        Vector3 mc = mb.center;
        float span = Mathf.Max(mb.size.x / Mathf.Max(0.5f, Camera.main != null ? Camera.main.aspect : 1.78f), mb.size.z);
        float h = span * 0.5f / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.05f;
        Vector3 topPos = mc + new Vector3(0f, h, -h * 0.08f);
        Vector3 tiltPos = mc + Quaternion.Euler(0f, 14f, 0f) * new Vector3(0f, h * 0.8f, -h * 0.55f);
        Quaternion topRot = Quaternion.LookRotation(mc - topPos, Vector3.forward);
        // v207 게임 시작 때: 더 높은 곳에서 맵 전체로 살짝 내려오며 시작 (그 전 한 프레임도 기본 카메라가 안 보이게 바로 둠)
        Vector3 startPos = fromTop ? mc + new Vector3(0f, h * 1.25f, -h * 0.1f) : endPos;
        Quaternion startRot = fromTop ? topRot : endRot;
        if (fromTop) SetCam(startPos, startRot, fov);

        // 이름표
        var labels = new System.Collections.Generic.List<(Text t, Vector3 at)>();
        if (FortLayout.Active)
        {
            foreach (var z in FortLayout.Zones)
            {
                string body = "";
                foreach (FortBases.Info b in FortBases.All) if (b.id == z.name) { body = $"{b.id}  {b.name}"; break; }
                if (body.Length == 0) body = z.name;
                labels.Add((NewText(root, "Base_" + z.name, body, 24, Accent, TextAnchor.MiddleCenter), z.center));
            }
            if (FortLayout.Spawns.Count > 0)
            {
                Vector3 s = Vector3.zero;
                foreach (Vector3 p in FortLayout.Spawns) s += p;
                labels.Add((NewText(root, "Spawn", "몹이 오는 곳", 24, Cons, TextAnchor.MiddleCenter), s / FortLayout.Spawns.Count));
            }
            foreach (var l in labels)
            {
                l.t.rectTransform.anchorMin = l.t.rectTransform.anchorMax = Vector2.zero;
                l.t.rectTransform.sizeDelta = new Vector2(360f, 80f);
                Shadow sh = l.t.gameObject.AddComponent<Outline>(); sh.effectColor = new Color(0f, 0f, 0f, 0.85f); sh.effectDistance = new Vector2(2f, -2f);
                l.t.color = new Color(l.t.color.r, l.t.color.g, l.t.color.b, 0f);
            }
        }

        float total = OverviewUp + OverviewHold + OverviewDown;
        float t0 = Time.unscaledTime;
        Canvas cv = GetComponent<Canvas>();
        while (true)
        {
            float t = Time.unscaledTime - t0;
            if (t > 0.6f && (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))) break;
            if (t >= total) break;
            Vector3 pos; Quaternion rot; float a;
            if (t < OverviewUp)
            {
                float e = Mathf.SmoothStep(0f, 1f, t / OverviewUp);
                pos = Vector3.Lerp(startPos, topPos, e);
                rot = Quaternion.Slerp(startRot, topRot, e);
                a = Mathf.InverseLerp(OverviewUp * 0.6f, OverviewUp, t);
            }
            else if (t < OverviewUp + OverviewHold)
            {
                float e = Mathf.SmoothStep(0f, 1f, (t - OverviewUp) / OverviewHold);
                pos = Vector3.Lerp(topPos, tiltPos, e);
                rot = Quaternion.Slerp(Quaternion.LookRotation(mc - topPos, Vector3.forward), Quaternion.LookRotation(mc - tiltPos), e);
                a = 1f;
            }
            else
            {
                float e = Mathf.SmoothStep(0f, 1f, (t - OverviewUp - OverviewHold) / OverviewDown);
                pos = Vector3.Lerp(tiltPos, endPos, e);
                rot = Quaternion.Slerp(Quaternion.LookRotation(mc - tiltPos), endRot, e);
                a = 1f - Mathf.Clamp01(e * 2.5f);
            }
            SetCam(pos, rot, fov);
            Camera cam = Camera.main;
            float k = cv != null && cv.scaleFactor > 0f ? cv.scaleFactor : 1f;
            foreach (var l in labels)
            {
                if (cam == null) break;
                Vector3 sp = cam.WorldToScreenPoint(l.at);
                bool vis = sp.z > 0f;
                l.t.enabled = vis;
                l.t.rectTransform.anchoredPosition = new Vector2(sp.x, sp.y) / k;
                Color c = l.t.color; c.a = a; l.t.color = c;
            }
            yield return null;
        }
        foreach (var l in labels) if (l.t != null) Destroy(l.t.gameObject);
        SetCam(endPos, endRot, fov);
    }

    private static void SetCam(Vector3 pos, Quaternion rot, float fov)
    {
        CameraController.OverridePos = pos;
        CameraController.OverrideRot = rot;
        CameraController.OverrideFov = fov;
    }

    // ================= 출동 준비 판 =================
    private void BuildCanvas()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 480;   // HUD(-1) 위 → 위쪽 웨이브 타이머 등을 덮음
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        EnsureEventSystem();
        root = (RectTransform)transform;

        // ── 위쪽을 덮는 판 (재능 창의 왼쪽 판을 가로로 눕힌 모양: 아랫변에 강조선 + 그림자 띠) ──
        band = NewRect("Band", root);
        band.anchorMin = new Vector2(0f, 1f); band.anchorMax = new Vector2(1f, 1f);
        band.pivot = new Vector2(0.5f, 1f);
        band.sizeDelta = new Vector2(0f, BandHeight);
        band.gameObject.AddComponent<Image>().color = PanelBg;
        RectTransform edge = NewRect("Edge", band);
        edge.anchorMin = new Vector2(0f, 0f); edge.anchorMax = new Vector2(1f, 0f);
        edge.pivot = new Vector2(0.5f, 1f); edge.sizeDelta = new Vector2(0f, 4f); edge.anchoredPosition = Vector2.zero;
        edge.gameObject.AddComponent<Image>().color = Accent;
        RectTransform shade = NewRect("Shade", band);
        shade.anchorMin = new Vector2(0f, 0f); shade.anchorMax = new Vector2(1f, 0f);
        shade.pivot = new Vector2(0.5f, 1f); shade.sizeDelta = new Vector2(0f, 8f); shade.anchoredPosition = new Vector2(0f, -4f);
        shade.gameObject.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.35f);
        bandGroup = band.gameObject.AddComponent<CanvasGroup>();

        // 가운데 1776 폭 안에 배치 (화면이 넓어도 가운데 정렬)
        RectTransform c = NewRect("Content", band);
        c.anchorMin = c.anchorMax = new Vector2(0.5f, 1f); c.pivot = new Vector2(0.5f, 1f);
        c.sizeDelta = new Vector2(1776f, BandHeight); c.anchoredPosition = Vector2.zero;

        TL(NewText(c, "Eyebrow", "출동 준비", 24, Accent, TextAnchor.MiddleLeft).rectTransform, 0f, 36f, 600f, 36f);

        // ── 왼쪽: 난이도 · 테스트 모드 ──
        const float leftW = 456f;
        TL(NewText(c, "DiffLabel", "난이도  <size=18>1 · 2 · 3</size>", 24, TextSub, TextAnchor.MiddleLeft).rectTransform, 0f, 92f, leftW, 32f);
        diffs = new Choice[3];
        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            diffs[i] = MakeChoice(c, "Diff" + i, i * 156f, 132f, 144f, 64f, DifficultyNames[i], 24, () => SetDifficulty(idx));
        }
        TL(NewText(c, "TestLabel", "테스트 모드  <size=18>T</size>", 24, TextSub, TextAnchor.MiddleLeft).rectTransform, 0f, 224f, leftW, 32f);
        test = MakeChoice(c, "Test", 0f, 264f, leftW, 64f, "", 24, ToggleTest);
        Text testNote = NewText(c, "TestNote", "무기 목록: F5 · 재능 목록: F3 · 무기 넘기기: X", 18, TextSub, TextAnchor.MiddleLeft);
        TL(testNote.rectTransform, 0f, 336f, leftW, 28f);

        // ── 오른쪽: 직업 8개 한 줄 + 설명 ──
        const float jx = 520f, jw = 1776f - 520f, gap = 12f;
        float cw = (jw - gap * (JobData.All.Length - 1)) / JobData.All.Length, ch = 164f;
        TL(NewText(c, "JobLabel", "직업  <size=18>← →</size>", 24, TextSub, TextAnchor.MiddleLeft).rectTransform, jx, 92f, 400f, 32f);
        jobs = new Choice[JobData.All.Length];
        for (int i = 0; i < JobData.All.Length; i++)
        {
            int idx = i;
            JobData.Job j = JobData.All[i];
            Choice ch1 = MakeChoice(c, "Job_" + j.code, jx + i * (cw + gap), 132f, cw, ch, j.name, 20, () => SetJob(idx));
            RectTransform lr = ch1.label.rectTransform;
            lr.anchorMin = new Vector2(0f, 0f); lr.anchorMax = new Vector2(1f, 0f); lr.pivot = new Vector2(0.5f, 0f);
            lr.sizeDelta = new Vector2(-12f, 52f); lr.anchoredPosition = new Vector2(0f, 8f);
            ch1.label.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (j.Icon != null)
            {
                Image ic = NewRect("Icon", ch1.frame.transform).gameObject.AddComponent<Image>();
                RectTransform ir = ic.rectTransform;
                ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 1f); ir.pivot = new Vector2(0.5f, 1f);
                ir.sizeDelta = new Vector2(88f, 88f); ir.anchoredPosition = new Vector2(0f, -16f);
                ic.sprite = j.Icon; ic.preserveAspect = true; ic.raycastTarget = false;
            }
            jobs[i] = ch1;
        }

        // 설명 (고른 직업)
        RectTransform d = NewRect("Detail", c);
        TL(d, jx, 312f, jw, 156f);
        d.gameObject.AddComponent<Image>().color = LineStrong;
        Inset(NewRect("Inner", d), 4f).gameObject.AddComponent<Image>().color = new Color(0.165f, 0.165f, 0.157f, 0.95f);
        RectTransform iconBox = NewRect("IconBox", d);
        TL(iconBox, 20f, 18f, 120f, 120f);
        iconBox.gameObject.AddComponent<Image>().color = Line;
        Inset(NewRect("Inner", iconBox), 4f).gameObject.AddComponent<Image>().color = Hex("#2C2C2C");
        detailIcon = Inset(NewRect("Picture", iconBox), 12f).gameObject.AddComponent<Image>();
        detailIcon.preserveAspect = true; detailIcon.raycastTarget = false;
        detailName = NewText(d, "Name", "", 36, TextMain, TextAnchor.MiddleLeft);
        TL(detailName.rectTransform, 168f, 16f, jw - 200f, 48f);
        detailPros = NewText(d, "Pros", "", 24, Accent, TextAnchor.UpperLeft);
        TL(detailPros.rectTransform, 168f, 70f, jw - 200f, 36f);
        detailCons = NewText(d, "Cons", "", 24, Cons, TextAnchor.UpperLeft);
        TL(detailCons.rectTransform, 168f, 108f, jw - 200f, 36f);

        // ── 아래 가운데: 출동 버튼 (상점·재능 창의 고른 줄과 같은 강조색 상자) ──
        goBtn = NewRect("Go", root);
        goBtn.anchorMin = goBtn.anchorMax = new Vector2(0.5f, 0f); goBtn.pivot = new Vector2(0.5f, 0f);
        goBtn.sizeDelta = new Vector2(360f, 88f); goBtn.anchoredPosition = new Vector2(0f, GoBottom);
        Image gf = goBtn.gameObject.AddComponent<Image>(); gf.color = Dark;
        Image gi = Inset(NewRect("Inner", goBtn), 4f).gameObject.AddComponent<Image>(); gi.color = Accent; gi.raycastTarget = false;
        Text gt = NewText(goBtn, "Text", "출동  <size=20>Enter</size>", 40, Dark, TextAnchor.MiddleCenter);
        Stretch(gt.rectTransform);
        Button gb = goBtn.gameObject.AddComponent<Button>();
        gb.transition = Selectable.Transition.None; gb.targetGraphic = gf;
        gb.onClick.AddListener(() => confirmed = true);
        goBtn.gameObject.AddComponent<UIHoverScale>().hoverScale = 1.06f;
        goGroup = goBtn.gameObject.AddComponent<CanvasGroup>();

        // ── 출동 버튼 위: 조작키 안내 ──
        guide = KeyGuide.Build(root, new Vector2(1700f, 336f));
        RectTransform grt = (RectTransform)guide.transform;
        grt.anchorMin = grt.anchorMax = new Vector2(0.5f, 0f); grt.pivot = new Vector2(0.5f, 0f);
        guideGroup = guide.gameObject.AddComponent<CanvasGroup>();
        guideGroup.blocksRaycasts = false;

        UIFont.FixBold(this);
        Refresh();
        SetShown(0f);
        bandGroup.alpha = goGroup.alpha = guideGroup.alpha = 0f;
        bandGroup.blocksRaycasts = goGroup.blocksRaycasts = false;
    }

    // 테두리 + 안쪽 판 상자 (고르면 강조색으로 뒤집힘)
    private Choice MakeChoice(RectTransform parent, string name, float x, float y, float w, float h, string text, int size, System.Action onClick)
    {
        Choice ch = new Choice();
        RectTransform rt = NewRect(name, parent);
        TL(rt, x, y, w, h);
        ch.frame = rt.gameObject.AddComponent<Image>();
        ch.inner = Inset(NewRect("Inner", rt), 4f).gameObject.AddComponent<Image>();
        ch.inner.raycastTarget = false;
        ch.label = NewText(rt, "Text", text, size, TextMain, TextAnchor.MiddleCenter);
        Stretch(ch.label.rectTransform);
        Button b = rt.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None; b.targetGraphic = ch.frame;
        b.onClick.AddListener(() => onClick());
        GameHUDHoverRelay hv = rt.gameObject.AddComponent<GameHUDHoverRelay>();
        hv.onEnter = () => { ch.hover = true; Refresh(); };
        hv.onExit = () => { ch.hover = false; Refresh(); };
        return ch;
    }

    private static void Style(Choice ch, bool on)
    {
        ch.frame.color = on ? Accent : (ch.hover ? LineStrong : Line);
        ch.inner.color = on ? Accent : RowBg;
        ch.label.color = on ? Dark : TextMain;
    }

    // 0 = 숨김 (판은 화면 위, 버튼은 화면 아래), 1 = 제자리
    private void SetShown(float k)
    {
        band.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(BandHeight + 20f, 0f, k));
        goBtn.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(-120f, GoBottom, k));
        if (guide != null) ((RectTransform)guide.transform).anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(-480f, GoBottom + 88f + GuideGap, k));
    }

    // 위에서 덜컹거리며 내려옴 (한 번 걸렸다가 쿵)
    private IEnumerator PanelsIn()
    {
        Sfx.UIOpen();
        bandGroup.alpha = goGroup.alpha = guideGroup.alpha = 1f;
        float t0 = Time.unscaledTime; const float dur = 0.6f;
        bool clunk = false;
        while (true)
        {
            float u = Mathf.Clamp01((Time.unscaledTime - t0) / dur);
            float k;
            if (u < 0.45f) { float a = u / 0.45f; k = 0.6f * (1f - (1f - a) * (1f - a)); }
            else if (u < 0.58f) k = 0.6f;
            else { float a = (u - 0.58f) / 0.42f; k = Mathf.LerpUnclamped(0.6f, 1f, 1f + 2.2f * Mathf.Pow(a - 1f, 3) + 1.2f * Mathf.Pow(a - 1f, 2)); }
            if (!clunk && u >= 0.45f) { clunk = true; Sfx.Play(TowerDrop.DeploySound, 0.3f, 0.08f); }
            SetShown(k);
            float shake = (1f - u) * 3f;
            band.anchoredPosition += new Vector2(Random.Range(-shake, shake), 0f);
            if (u >= 1f) break;
            yield return null;
        }
        SetShown(1f);
        Sfx.Play(TowerDrop.DeploySound, 0.4f, 0.06f);
        bandGroup.blocksRaycasts = goGroup.blocksRaycasts = true;
    }

    private IEnumerator PanelsOut()
    {
        bandGroup.blocksRaycasts = goGroup.blocksRaycasts = false;
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 0.3f)
        {
            float u = (Time.unscaledTime - t0) / 0.3f;
            SetShown(1f - u * u);
            bandGroup.alpha = goGroup.alpha = guideGroup.alpha = 1f - u;
            yield return null;
        }
        bandGroup.alpha = goGroup.alpha = guideGroup.alpha = 0f;
    }

    // ================= 선택 =================
    private void SetDifficulty(int i) { if (confirmed) return; difficulty = i; Refresh(); }
    private void SetJob(int i) { if (confirmed) return; job = i; Refresh(); }
    private void ChangeJob(int d) { SetJob((job + d + JobData.All.Length) % JobData.All.Length); }
    private void ToggleTest() { if (confirmed) return; PlayerWeaponManager.TestModeAllWeapons = !PlayerWeaponManager.TestModeAllWeapons; Refresh(); }

    private void Refresh()
    {
        if (diffs == null) return;
        for (int i = 0; i < diffs.Length; i++) Style(diffs[i], i == difficulty);
        for (int i = 0; i < jobs.Length; i++) Style(jobs[i], i == job);
        bool on = PlayerWeaponManager.TestModeAllWeapons;
        Style(test, on);
        test.label.text = on ? "켜짐" : "꺼짐";
        if (guide != null) guide.SetTest(on);

        JobData.Job j = JobData.Get(job);
        if (j == null) return;
        detailName.text = j.name;
        detailIcon.sprite = j.Icon; detailIcon.enabled = j.Icon != null;
        detailPros.text = "+ " + j.pros;
        detailCons.text = string.IsNullOrEmpty(j.cons) ? "" : "− " + j.cons;
    }

    // ================= 도우미 =================
    private static RectTransform NewRect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void TL(RectTransform r, float x, float y, float w, float h)
    {
        r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
        r.pivot = new Vector2(0f, 1f);
        r.sizeDelta = new Vector2(w, h);
        r.anchoredPosition = new Vector2(x, -y);
    }

    private static RectTransform Inset(RectTransform r, float d)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new Vector2(d, d); r.offsetMax = new Vector2(-d, -d);
        return r;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    private static Text NewText(Transform parent, string name, string text, int size, Color color, TextAnchor anchor)
    {
        Text t = NewRect(name, parent).gameObject.AddComponent<Text>();
        UIFont.Apply(t, FontStyle.Normal);
        t.fontSize = size; t.color = color; t.alignment = anchor; t.text = text;
        t.supportRichText = true;
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        return t;
    }

    private static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current != null) return;
        GameObject es = new GameObject("EventSystem");
        es.AddComponent<UnityEngine.EventSystems.EventSystem>();
        es.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
    }
}
