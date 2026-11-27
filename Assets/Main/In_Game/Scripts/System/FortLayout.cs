using System.Collections.Generic;
using UnityEngine;

// v151 요새 맵 배치 (Resources/Map/Fort_Layout.txt). 요새 맵(IslandMap.IsFort)일 때 PlayArea가 Apply를 부름
//  - 줄마다: 이름 숫자... (맵 가운데 기준 m, +x 동쪽, +z 북쪽)
//      player x z            플레이어 시작 위치 (GameManager.spawnPoint를 여기로 옮김)
//      base x z 반가로 반세로   기지 안쪽 (몹이 이 밖에 있고 벽이 서 있으면 벽부터 때림)
//      wall x z 각도 길이      입구 벽 자리 (FortWall)
//      spawn x z             몹 스폰 위치 (WaveManager 기본 스폰 포인트를 이걸로 바꿈)
public static class FortLayout
{
    public const string LayoutPath = "Map/Fort_Layout";

    public static bool Active { get; private set; }
    public static Vector3 PlayerStart { get; private set; }
    public static Vector3 BaseCenter { get; private set; }
    public static Vector2 BaseHalf { get; private set; }
    public static Vector3 WallPos { get; private set; }
    public static float WallYaw { get; private set; }
    public static float WallLength { get; private set; } = 3.6f;
    public static readonly List<Vector3> Spawns = new List<Vector3>();
    // v172 거점 범위 (zone 이름 x z 반가로 반세로). 플레이어가 거점 안에 있으면 몹은 그 거점의 벽부터 때림
    public static readonly List<(string name, Vector3 center, Vector2 half)> Zones = new List<(string, Vector3, Vector2)>();
    // v201 거점 입구 벽 자리 (slot 거점 x z 각도 길이). 고른 거점(FortBases)의 입구마다 처음 벽을 세움
    public static readonly List<(string zone, Vector3 pos, float yaw, float len)> Slots = new List<(string, Vector3, float, float)>();
    public static Vector3 DefaultStart { get; private set; }   // 배치 파일의 player 줄 (C 요새 시작 자리)

    public static int ZoneIndex(string name)
    {
        for (int i = 0; i < Zones.Count; i++) if (Zones[i].name == name) return i;
        return -1;
    }

    // v201 고른 거점으로 시작 위치·기지 범위를 옮김 (FortBases.Select)
    public static void SetHome(int zone, Vector3 start)
    {
        if (zone >= 0 && zone < Zones.Count) { BaseCenter = Zones[zone].center; BaseHalf = Zones[zone].half; }
        PlayerStart = start;
        GameManager gm = GameManager.Instance != null ? GameManager.Instance : Object.FindFirstObjectByType<GameManager>();
        if (gm != null)
        {
            if (gm.spawnPoint == null) gm.spawnPoint = new GameObject("PlayerSpawn").transform;
            gm.spawnPoint.SetPositionAndRotation(PlayerStart, Quaternion.identity);
        }
    }

    public static bool InZone(int i, Vector3 p, float margin = 0f)
    {
        if (i < 0 || i >= Zones.Count) return false;
        var z = Zones[i];
        return Mathf.Abs(p.x - z.center.x) <= z.half.x + margin && Mathf.Abs(p.z - z.center.z) <= z.half.y + margin;
    }

    public static int ZoneIndexOf(Vector3 p, float margin = 0f)
    {
        for (int i = 0; i < Zones.Count; i++) if (InZone(i, p, margin)) return i;
        return -1;
    }

    // 기지 안쪽인지 (margin만큼 넓혀서)
    public static bool InsideBase(Vector3 p, float margin = 0f)
    {
        if (!Active) return true;
        return Mathf.Abs(p.x - BaseCenter.x) <= BaseHalf.x + margin && Mathf.Abs(p.z - BaseCenter.z) <= BaseHalf.y + margin;
    }

    public static void Apply()
    {
        Active = false;
        Spawns.Clear();
        Zones.Clear();
        Slots.Clear();
        TextAsset t = Resources.Load<TextAsset>(LayoutPath);
        if (t == null) { Debug.LogWarning("[요새 맵] 배치 파일이 없음: " + LayoutPath); return; }
        Vector3 c = IslandMap.MapBounds.center;
        Vector3 W(float x, float z) => new Vector3(c.x + x, c.y, c.z + z);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        foreach (string raw in t.text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;
            string[] s = line.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
            float F(int i) => i < s.Length && float.TryParse(s[i], System.Globalization.NumberStyles.Float, inv, out float v) ? v : 0f;
            switch (s[0])
            {
                case "player": PlayerStart = W(F(1), F(2)); break;
                case "base": BaseCenter = W(F(1), F(2)); BaseHalf = new Vector2(F(3), F(4)); break;
                case "wall": WallPos = W(F(1), F(2)); WallYaw = F(3); WallLength = Mathf.Max(1f, F(4)); break;
                case "spawn": Spawns.Add(W(F(1), F(2))); break;
                case "zone": if (s.Length >= 6) Zones.Add((s[1], W(F(2), F(3)), new Vector2(F(4), F(5)))); break;
                case "slot": if (s.Length >= 6) Slots.Add((s[1], W(F(2), F(3)), F(4), Mathf.Max(1f, F(5)))); break;
            }
        }
        Active = true;
        DefaultStart = PlayerStart;
        if (Zones.Count == 0) Zones.Add(("C", BaseCenter, BaseHalf));   // 예전 배치 파일: 기지 하나

        // 플레이어 시작 위치
        GameManager gm = GameManager.Instance != null ? GameManager.Instance : Object.FindFirstObjectByType<GameManager>();
        if (gm != null)
        {
            if (gm.spawnPoint == null) gm.spawnPoint = new GameObject("PlayerSpawn").transform;
            gm.spawnPoint.SetPositionAndRotation(PlayerStart, Quaternion.identity);
        }

        // 몹 스폰 위치 (씬의 스폰 포인트는 섬 맵 기준이라 쓰지 않음)
        WaveManager wm = WaveManager.Instance != null ? WaveManager.Instance : Object.FindFirstObjectByType<WaveManager>();
        if (wm != null && Spawns.Count > 0)
        {
            Transform root = new GameObject("FortSpawns").transform;
            Transform[] pts = new Transform[Spawns.Count];
            for (int i = 0; i < Spawns.Count; i++)
            {
                pts[i] = new GameObject("Fort_Spawn_" + (i + 1)).transform;
                pts[i].SetParent(root, false);
                pts[i].position = Spawns[i];
            }
            wm.defaultSpawnPoints = pts;
        }

        // v201 고른 거점(지난 판에 고른 곳, 처음이면 C 요새)으로 시작 위치·입구 벽
        FortBases.Select(FortBases.SavedChoice);
        Debug.Log($"[요새 맵] 거점 {FortBases.HomeInfo.id} 시작 {PlayerStart}, 스폰 {Spawns.Count}곳, 입구 벽 {FortWall.All.Count}개");
    }
}
