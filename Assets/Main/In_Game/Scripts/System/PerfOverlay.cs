using UnityEngine;

// v195 렉 진단 화면 (F7 켜기/끄기) · v198 포탑 강화 비교 진열 (F6)
//  - FPS / 최근 1초 가장 느린 프레임(ms) / 몹 수
//  - 프레임이 50ms를 넘으면 '진짜 렉'으로 기록 (그때 몹 수와 함께)
//  읽는 법: 렉이 느껴질 때 '가장 느린 프레임'이 크게 튀면 → 실제 최적화가 필요한 렉
public class PerfOverlay : MonoBehaviour
{
    private static PerfOverlay inst;
    private bool show;
    private float acc, worst, shownWorst, fps, lastSpikeMs, lastSpikeAt = -99f;
    private int frames, lastSpikeMobs;
    private float windowStart;
    private GUIStyle style;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        if (inst != null) return;
        var go = new GameObject("PerfOverlay");
        DontDestroyOnLoad(go);
        inst = go.AddComponent<PerfOverlay>();
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F7)) show = !show;
        if (Input.GetKeyDown(KeyCode.F6) && GameManager.Instance != null && GameManager.Instance.playerTransform != null && Camera.main != null)
            TurretUpgrade.ToggleShowcase(GameManager.Instance.playerTransform.position, Camera.main.transform.forward);   // v198 포탑 강화 진열
        if (Input.GetKeyDown(KeyCode.F8) && PlayerWeaponManager.TestModeAllWeapons && GameManager.Instance != null)
            TechFx.Gallery(GameManager.Instance.playerTransform);   // v203 테스트 모드: 포탑 이펙트 미리보기
        float dt = Time.unscaledDeltaTime;
        acc += dt; frames++;
        if (dt > worst) worst = dt;
        if (dt > 0.05f && Time.timeScale > 0.5f)   // 일시정지·선택창이 아닐 때의 긴 프레임
        {
            lastSpikeMs = dt * 1000f; lastSpikeAt = Time.unscaledTime;
            lastSpikeMobs = WaveManager.Instance != null ? WaveManager.Instance.AliveCount : 0;
        }
        if (Time.unscaledTime - windowStart >= 1f)
        {
            fps = frames / Mathf.Max(0.001f, acc);
            shownWorst = worst * 1000f;
            acc = 0f; frames = 0; worst = 0f; windowStart = Time.unscaledTime;
        }
    }

    void OnGUI()
    {
        if (!show) return;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 15, richText = true };
            if (UIFont.Regular != null) style.font = UIFont.Regular;
        }
        int mobs = WaveManager.Instance != null ? WaveManager.Instance.AliveCount : 0;
        string worstC = shownWorst > 50f ? "#FF7A6A" : shownWorst > 25f ? "#FFD36A" : "#C6E7A7";
        string spike = Time.unscaledTime - lastSpikeAt < 10f ? $"\n<color=#FF7A6A>최근 렉 {lastSpikeMs:0}ms (몹 {lastSpikeMobs})</color>" : "";
        string text =
            $"FPS {fps:0}   가장 느린 프레임 <color={worstC}>{shownWorst:0}ms</color>\n" +
            $"몹 {mobs}" +
            spike + "\n<color=#9A9A9A>F7 닫기</color>";
        GUI.Box(new Rect(10, 10, 320, 74), text, style);
    }
}
