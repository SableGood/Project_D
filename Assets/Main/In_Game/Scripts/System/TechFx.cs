using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Random = UnityEngine.Random;

// v203 포탑 기믹 이펙트 (도트 그림 + 간단한 물리)
//  - 그림: Resources/Image/FX/Fx_tech_atlas (낱장 모음 — 한 텍스처라 같은 재질로 묶여 그려짐)
//          + Fx_puff·Fx_flame·Fx_zap·Fx_ring·Fx_splat·Fx_starburst·Fx_dirt·Fx_pop·Fx_stun·Fx_reticle·Fx_beacon 시트 (PixelFx 형식)
//          그림은 Tools/fx_gen/build.py로 만듦. 회색 그림은 색을 곱해서 씀
//  - 조각(Part) 하나 = SpriteRenderer 하나 (풀). 중력·공기 저항·바닥 튕김·달라붙기·살랑임(색종이)·크기/색 변화·시트 재생
//    바닥에 눕힌 그림(장판·충격파 원·바나나 껍질), 대상에 붙는 반복 그림(기절 별·표적), 대상 둘레를 도는 그림(디스코 조명)
//  - 선(번개·레일건 빔): LineRenderer 풀
//  - 포물선 포탄(Lob)·하늘에서 떨어지는 포탄(Drop): 이펙트가 꺼져 있어도 도착 콜백은 반드시 부름 (피해 판정)
//  - 성능: 조각은 MaxParts개까지. 배경 이펙트(장판·오라)는 화면 안 + 여유 있을 때만 (Ambient)
//  - 새 판(씬 다시 불러오기)마다 모두 치움
public class TechFx : MonoBehaviour
{
    public static bool Enabled = true;
    public static int MaxParts = 320;
    public static int MaxLines = 28;

    private static TechFx instance;
    private static Camera cam;
    private static Material mat, lineMat, beamMat;
    private static Dictionary<string, Sprite> atlas;
    private struct Sheet { public Sprite[] frames; public float fps; public bool loop; public float unitW; }
    private static readonly Dictionary<string, Sheet> sheets = new Dictionary<string, Sheet>();

    // ================= 조각 =================
    private class Part
    {
        public int id;
        public SpriteRenderer sr;
        public Sprite[] frames; public float fps, speed; public bool loop;
        public float unitW;
        public Vector3 pos, vel;
        public float gravity, drag, age, life;
        public float size0, size1;
        public Color c0, c1; public bool hasC1;
        public float fadeIn, fadeOut;
        public float roll, spin, yaw;
        public bool ground, faceVel, stick, stuck, driven;
        public float floorY, bounce; public int bounces;
        public float flutter, phase;
        public Transform follow; public Health followHp; public Vector3 offset; public long key; public float until;
        public float orbitR, orbitW, orbitA;
        public float popIn;   // 처음 이만큼(초) 동안 크기 0 → 1.25 → 1 (아이콘)
        public SpriteRenderer body; public bool head;   // 붙은 그림: 몸 그림 기준 (머리 위 / 몸 가운데)
    }

    // 만들기 설정 (값 복사형 → 쓰레기 없음). TechFx.Sprite(...)/Anim(...)으로 시작해서 .Go()
    public struct Fx
    {
        internal string sprite, sheet;
        internal Vector3 pos, vel;
        internal float grav, drag, size0, size1, life, fadeIn, fadeOut, roll, spin, floorY, bounce, flutter, speed, yaw, popIn;
        internal Color c0, c1; internal bool ground, faceVel, stick, hasC1, hasFloor;
        public Fx Vel(Vector3 v) { vel = v; return this; }
        public Fx Grav(float g) { grav = g; return this; }
        public Fx Drag(float d) { drag = d; return this; }
        public Fx Grow(float endSize) { size1 = endSize; return this; }
        public Fx Life(float s) { life = s; return this; }
        public Fx Fade(float inFrac, float outFrac) { fadeIn = inFrac; fadeOut = outFrac; return this; }
        public Fx Tint(Color c) { c0 = c; return this; }
        public Fx To(Color c) { c1 = c; hasC1 = true; return this; }
        public Fx Roll(float deg) { roll = deg; return this; }
        public Fx Spin(float degPerSec) { spin = degPerSec; return this; }
        public Fx Ground(float yawDeg = 0f) { ground = true; yaw = yawDeg; return this; }
        public Fx FaceVel() { faceVel = true; return this; }
        public Fx Floor(float y, float bounciness) { floorY = y; bounce = bounciness; hasFloor = true; return this; }
        public Fx Stick(float y) { floorY = y; stick = true; hasFloor = true; return this; }
        public Fx Flutter(float amp) { flutter = amp; return this; }
        public Fx Speed(float s) { speed = s; return this; }
        public Fx PopIn(float s) { popIn = s; return this; }
        public int Go() => instance != null || Ensure() ? instance.Spawn(ref this) : 0;
    }

    // 아틀라스 낱장 (size = 그림 너비 m)
    public static Fx Sprite(string name, Vector3 pos, float size) =>
        new Fx { sprite = name, pos = pos, size0 = size, size1 = size, c0 = Color.white, life = 1f, speed = 1f, fadeOut = 0.3f };
    // 시트 애니메이션 (size = 칸 너비 m, 수명 = 시트 길이)
    public static Fx Anim(string name, Vector3 pos, float size) =>
        new Fx { sheet = name, pos = pos, size0 = size, size1 = size, c0 = Color.white, life = 0f, speed = 1f };

    private readonly List<Part> parts = new List<Part>();
    private readonly Stack<Part> sparePart = new Stack<Part>();
    private readonly Stack<SpriteRenderer> spareSr = new Stack<SpriteRenderer>();
    private readonly Dictionary<long, Part> attached = new Dictionary<long, Part>();
    private int nextId = 1;

    public static int Count => instance != null ? instance.parts.Count : 0;
    // 여유: 조각 수가 상한의 frac 아래일 때만 (배경 이펙트용)
    public static bool Room(float frac = 1f) => Enabled && (instance == null || instance.parts.Count < MaxParts * frac);
    // 배경·반복 이펙트를 낼지: 켜져 있고, 화면 안이고, 여유가 있을 때
    public static bool Ambient(Vector3 p, float frac = 0.6f) => Room(frac) && OnScreen(p);

    public static Camera Cam()
    {
        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;
        return cam;
    }

    // 바닥 높이 (포탑·몹·플레이어는 무시 — 포탑 위에서 재면 포탑 꼭대기가 잡히던 문제)
    private static int floorMask;
    public static float FloorAt(Vector3 p)
    {
        if (floorMask == 0) floorMask = ~LayerMask.GetMask("Mob", "Player", "Ignore Raycast", "UI", "Tower");
        if (Physics.Raycast(p + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 40f, floorMask, QueryTriggerInteraction.Ignore)) return hit.point.y;
        return p.y - 0.5f;
    }

    public static bool OnScreen(Vector3 p, float margin = 0.12f)
    {
        Camera c = Cam();
        if (c == null) return true;
        Vector3 v = c.WorldToViewportPoint(p);
        return v.z > 0f && v.x > -margin && v.x < 1f + margin && v.y > -margin && v.y < 1f + margin;
    }

    private static bool Ensure()
    {
        if (instance != null) return true;
        var go = new GameObject("TechFx");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<TechFx>();
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { instance = null; cam = null; atlas = null; sheets.Clear(); mat = lineMat = beamMat = null; floorMask = 0; }

    void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }
    private void OnSceneLoaded(Scene s, LoadSceneMode m) { ClearAll(); }

    private void ClearAll()
    {
        for (int i = parts.Count - 1; i >= 0; i--) KillAt(i);
        attached.Clear();
        foreach (Flight l in lobs) { l.vis = l.shadow = null; }
        lobs.Clear();
        foreach (Line l in lines) if (l.lr != null) { l.lr.enabled = false; if (l.glow != null) l.glow.enabled = false; l.life = 0f; }
    }

    // ---- 그림 읽기 ----
    private static Material Mat()
    {
        if (mat == null) mat = new Material(Shader.Find("Sprites/Default")) { name = "TechFx" };
        return mat;
    }

    public static Sprite S(string name)
    {
        if (atlas == null)
        {
            atlas = new Dictionary<string, Sprite>();
            Texture2D tex = Resources.Load<Texture2D>("Image/FX/Fx_tech_atlas");
            TextAsset info = Resources.Load<TextAsset>("Image/FX/Fx_tech_atlas");
            if (tex != null && info != null)
            {
                tex.filterMode = FilterMode.Point; tex.wrapMode = TextureWrapMode.Clamp;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                foreach (string line in info.text.Split('\n'))
                {
                    string[] v = line.Trim().Split(' ');
                    if (v.Length < 7) continue;
                    int x = int.Parse(v[1]), y = int.Parse(v[2]), w = int.Parse(v[3]), h = int.Parse(v[4]);
                    var piv = new Vector2(float.Parse(v[5], inv), float.Parse(v[6], inv));
                    Sprite sp = UnityEngine.Sprite.Create(tex, new Rect(x, tex.height - y - h, w, h), piv, w, 0, SpriteMeshType.FullRect);
                    sp.name = "TechFx_" + v[0];
                    atlas[v[0]] = sp;
                }
            }
            else Debug.LogWarning("[TechFx] Fx_tech_atlas 그림(.png)이나 정보(.txt)가 없어요 (Resources/Image/FX)");
        }
        return atlas.TryGetValue(name, out Sprite s) ? s : null;
    }

    private static bool GetSheet(string name, out Sheet sh)
    {
        if (sheets.TryGetValue(name, out sh)) return sh.frames != null;
        sh = default;
        if (PixelFx.TryGetFrames(name, out Sprite[] fr, out float fps, out bool loop, out int cellW))
            sh = new Sheet { frames = fr, fps = fps, loop = loop, unitW = Mathf.Max(1, cellW) };
        sheets[name] = sh;
        return sh.frames != null;
    }

    // ---- 만들기 ----
    private int Spawn(ref Fx f)
    {
        if (!Enabled || parts.Count >= MaxParts) return 0;
        Sprite first = null; Sheet sh = default;
        if (f.sheet != null)
        {
            if (!GetSheet(f.sheet, out sh)) return 0;
            first = sh.frames[0];
        }
        else
        {
            first = S(f.sprite);
            if (first == null) return 0;
        }
        Part p = sparePart.Count > 0 ? sparePart.Pop() : new Part();
        p.id = nextId++;
        p.sr = spareSr.Count > 0 ? spareSr.Pop() : CreateRenderer();
        p.sr.sprite = first;
        p.frames = f.sheet != null ? sh.frames : null;
        p.fps = sh.fps; p.loop = sh.loop; p.speed = f.speed > 0f ? f.speed : 1f;
        p.unitW = f.sheet != null ? sh.unitW : 1f;
        p.life = f.life > 0f ? f.life : (f.sheet != null ? sh.frames.Length / Mathf.Max(1f, sh.fps * p.speed) : 1f);
        p.pos = f.pos; p.vel = f.vel; p.gravity = f.grav; p.drag = f.drag; p.age = 0f;
        p.size0 = f.size0; p.size1 = f.size1;
        p.c0 = f.c0; p.c1 = f.c1; p.hasC1 = f.hasC1;
        p.fadeIn = f.fadeIn; p.fadeOut = f.fadeOut;
        p.roll = f.roll; p.spin = f.spin; p.yaw = f.yaw;
        p.ground = f.ground; p.faceVel = f.faceVel; p.stick = f.stick; p.stuck = false; p.driven = false;
        p.floorY = f.hasFloor ? f.floorY : float.NegativeInfinity; p.bounce = f.bounce; p.bounces = 0;
        p.flutter = f.flutter; p.phase = Random.Range(0f, 6.28f);
        p.follow = null; p.followHp = null; p.offset = Vector3.zero; p.key = 0; p.until = 0f;
        p.orbitR = 0f; p.orbitW = 0f; p.orbitA = 0f;
        p.popIn = f.popIn;
        p.body = null; p.head = false;
        p.sr.sortingOrder = 20;
        p.sr.color = p.c0;
        p.sr.gameObject.SetActive(true);
        Place(p, Cam());
        parts.Add(p);
        return p.id;
    }

    private SpriteRenderer CreateRenderer()
    {
        var go = new GameObject("TechFx");
        go.layer = 2; // Ignore Raycast
        go.transform.SetParent(transform, false);
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sharedMaterial = Mat();
        sr.sortingOrder = 20;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sr.receiveShadows = false;
        return sr;
    }

    private void KillAt(int i)
    {
        Part p = parts[i];
        if (p.sr != null) { p.sr.gameObject.SetActive(false); spareSr.Push(p.sr); }
        if (p.key != 0 && attached.TryGetValue(p.key, out Part q) && q == p) attached.Remove(p.key);
        p.sr = null; p.follow = null; p.followHp = null; p.frames = null; p.body = null;
        int last = parts.Count - 1;
        parts[i] = parts[last]; parts.RemoveAt(last);   // 순서는 상관없음 (뒤에서부터 돌므로 안전)
        sparePart.Push(p);
    }

    public static void Kill(int id)
    {
        if (instance == null || id == 0) return;
        for (int i = instance.parts.Count - 1; i >= 0; i--)
            if (instance.parts[i].id == id) { instance.KillAt(i); return; }
    }

    public static bool TryPos(int id, out Vector3 pos)
    {
        pos = Vector3.zero;
        if (instance == null || id == 0) return false;
        foreach (Part p in instance.parts) if (p.id == id) { pos = p.pos; return true; }
        return false;
    }

    // ---- 대상에 붙는 반복 그림 (기절 별·표적 등): 같은 대상·같은 칸이면 시간만 늘림 ----
    //  빌보드(몹·플레이어 그림)는 카메라 쪽으로 기울어 서 있어서 월드 위로 올리면 화면에서 낮아 보임 → 카메라 위쪽 기준 + 카메라 쪽으로 당겨 몸 그림 앞에 그림
    //  body가 있으면 그 그림의 머리 위(head) 또는 몸 가운데, offset.y = 거기서 더 올릴 높이. 없으면 발밑에서 카메라 위쪽으로 offset.y
    public static void Attach(Transform follow, int slot, string sheet, Vector3 offset, float size, Color tint, float duration, Health hp = null,
        SpriteRenderer body = null, bool head = true)
    {
        if (!Enabled || follow == null || duration <= 0f) return;
        Ensure();
        long key = ((long)follow.GetInstanceID() << 8) | (uint)(slot & 0xff);
        if (instance.attached.TryGetValue(key, out Part p) && p.sr != null)
        {
            p.until = Mathf.Max(p.until, Time.time + duration);
            p.c0 = tint; p.offset = offset;
            return;
        }
        Fx f = Anim(sheet, follow.position + offset, size).Tint(tint).Life(9999f);
        int id = instance.Spawn(ref f);
        if (id == 0) return;
        p = instance.parts[instance.parts.Count - 1];
        p.follow = follow; p.followHp = hp; p.offset = offset; p.key = key; p.until = Time.time + duration;
        p.body = body; p.head = head; p.sr.sortingOrder = 60;   // 몸 그림보다 위
        instance.attached[key] = p;
    }

    public static void Detach(Transform follow, int slot)
    {
        if (instance == null || follow == null) return;
        long key = ((long)follow.GetInstanceID() << 8) | (uint)(slot & 0xff);
        if (instance.attached.TryGetValue(key, out Part p)) p.until = 0f;
    }

    // 대상 둘레를 도는 바닥 그림 (디스코 조명 등). duration 동안
    public static int Orbit(Transform center, string sprite, float radius, float angle, float degPerSec, float size, Color tint, float duration, float height = 0.06f)
    {
        if (!Enabled || center == null) return 0;
        Ensure();
        Fx f = Sprite(sprite, center.position, size).Tint(tint).Life(duration).Fade(0.15f, 0.25f).Ground();
        int id = instance.Spawn(ref f);
        if (id == 0) return 0;
        Part p = instance.parts[instance.parts.Count - 1];
        p.follow = center; p.offset = Vector3.up * height; p.until = Time.time + duration;
        p.orbitR = radius; p.orbitW = degPerSec * Mathf.Deg2Rad; p.orbitA = angle * Mathf.Deg2Rad;
        return id;
    }

    // ================= 매 프레임 =================
    void Update() { UpdateLobs(Time.deltaTime); }

    void LateUpdate()
    {
        float dt = Time.deltaTime, now = Time.time;
        Camera c = Cam();
        Vector3 right = c != null ? c.transform.right : Vector3.right;
        Vector3 camUp = c != null ? c.transform.up : Vector3.up, camFwd = c != null ? c.transform.forward : Vector3.forward;
        for (int i = parts.Count - 1; i >= 0; i--)
        {
            Part p = parts[i];
            if (p.sr == null) { KillAt(i); continue; }
            p.age += dt;
            bool dead = p.age >= p.life;
            if (p.follow != null || p.key != 0)
            {
                if (p.follow == null || !p.follow.gameObject.activeInHierarchy || (p.followHp != null && p.followHp.IsDead) || now > p.until) dead = true;
            }
            if (dead) { KillAt(i); continue; }

            if (p.follow != null && p.key != 0)
            {
                SpriteRenderer b = p.body;
                Vector3 a0;
                if (b != null && b.sprite != null && b.enabled)
                {
                    Bounds lb = b.sprite.bounds;
                    a0 = b.transform.TransformPoint(new Vector3(lb.center.x, p.head ? lb.max.y : lb.center.y, 0f)) + camUp * p.offset.y;
                }
                else a0 = p.follow.position + camUp * p.offset.y;
                p.pos = a0 - camFwd * 0.35f;
            }
            else if (p.follow != null)
            {
                Vector3 o = p.offset;
                if (p.orbitR > 0f) { float ang = p.orbitA + p.age * p.orbitW; o += new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * p.orbitR; }
                p.pos = p.follow.position + o;
            }
            else if (!p.driven && !p.stuck)
            {
                p.vel.y -= p.gravity * dt;
                if (p.drag > 0f) p.vel *= 1f / (1f + p.drag * dt);
                p.pos += p.vel * dt;
                if (p.flutter > 0f) p.pos += right * (Mathf.Sin(p.age * 6.5f + p.phase) * p.flutter * dt);
                if (p.pos.y < p.floorY)
                {
                    if (p.stick)
                    {
                        p.pos.y = p.floorY + 0.03f; p.stuck = true; p.ground = true; p.vel = Vector3.zero; p.spin = 0f;
                        p.yaw = Random.Range(0f, 360f);
                    }
                    else if (p.bounce > 0f && p.bounces < 2 && -p.vel.y > 1.2f)
                    {
                        p.pos.y = p.floorY;
                        p.vel = new Vector3(p.vel.x * 0.55f, -p.vel.y * p.bounce, p.vel.z * 0.55f);
                        p.bounces++; p.spin *= 0.5f;
                    }
                    else { p.pos.y = p.floorY; p.vel = Vector3.zero; p.stuck = true; p.spin = 0f; }
                }
                p.roll += p.spin * dt;
            }
            else if (p.driven) p.roll += p.spin * dt;

            if (p.frames != null)
            {
                int n = p.frames.Length;
                int f = (int)(p.age * p.fps * p.speed);
                f = p.loop ? f % n : Mathf.Min(f, n - 1);
                p.sr.sprite = p.frames[f];
            }
            float k = Mathf.Clamp01(p.age / p.life);
            Color col = p.hasC1 ? Color.Lerp(p.c0, p.c1, k) : p.c0;
            float a = 1f;
            if (p.key == 0 && p.follow == null)
            {
                if (p.fadeIn > 0f && k < p.fadeIn) a = k / p.fadeIn;
                if (p.fadeOut > 0f && k > 1f - p.fadeOut) a = Mathf.Min(a, (1f - k) / p.fadeOut);
            }
            else if (p.follow != null && p.until - now < 0.25f) a = Mathf.Clamp01((p.until - now) / 0.25f);
            col.a *= a;
            p.sr.color = col;
            Place(p, c);
        }
        UpdateLines(dt);
    }

    private static void Place(Part p, Camera c)
    {
        Transform t = p.sr.transform;
        float k = p.life > 0f ? Mathf.Clamp01(p.age / p.life) : 0f;
        float size = Mathf.Lerp(p.size0, p.size1, k);
        if (p.popIn > 0f && p.age < p.popIn)
        {
            float u = p.age / p.popIn;
            size *= u < 0.6f ? Mathf.Lerp(0.2f, 1.25f, u / 0.6f) : Mathf.Lerp(1.25f, 1f, (u - 0.6f) / 0.4f);
        }
        t.position = p.pos;
        t.localScale = Vector3.one * (size / Mathf.Max(0.0001f, p.unitW));
        if (p.ground) { t.rotation = Quaternion.Euler(90f, p.yaw + p.roll, 0f); return; }
        Quaternion face = c != null ? c.transform.rotation : Quaternion.identity;
        float roll = p.roll;
        if (p.faceVel && c != null && p.vel.sqrMagnitude > 0.0001f)
        {
            float x = Vector3.Dot(p.vel, c.transform.right), y = Vector3.Dot(p.vel, c.transform.up);
            roll = Mathf.Atan2(y, x) * Mathf.Rad2Deg - 90f;
        }
        t.rotation = face * Quaternion.Euler(0f, 0f, roll);
    }

    // ================= 포물선 포탄 =================
    private class Flight
    {
        public Part vis, shadow;
        public Vector3 from, to, last; public Transform target; public Health targetHp;
        public float t, dur, arc, floorY, spin;
        public bool sky;   // 하늘에서 떨어짐 (가속)
        public bool arcFace;   // v207 포물선 포탄: 오를 땐 머리가 위로, 꼭대기에서 눕고, 떨어질 땐 머리가 아래로 (화면 투영만 쓰면 위에서 보는 카메라라 늘 같은 쪽을 봤음)
        public int trail; public float nextTrail; public Color trailColor;
        public Action<Vector3> onLand;
    }
    private readonly List<Flight> lobs = new List<Flight>();
    public const int TrailNone = 0, TrailSmoke = 1, TrailSpark = 2, TrailFire = 3;

    // from → 대상(움직이면 따라감, 없어지면 마지막 자리). dur 초, 최고 높이 arc(m). 도착하면 onLand(바닥 위치)
    public static void Lob(string sprite, Vector3 from, Transform target, Vector3 fallback, float dur, float arc, float size, float spin,
        int trail, Color trailColor, Action<Vector3> onLand, Health targetHp = null, Color? tint = null)
    {
        Ensure();
        var l = new Flight
        {
            from = from, target = target, targetHp = targetHp, to = fallback, last = from, dur = Mathf.Max(0.05f, dur), arc = arc,
            spin = spin, trail = trail, trailColor = trailColor, onLand = onLand,
        };
        l.floorY = FloorAt(fallback + Vector3.up * 0.5f);
        l.to.y = l.floorY;
        instance.AddLobVisual(l, sprite, size, tint ?? Color.white);
        instance.lobs.Add(l);
    }

    // 하늘에서 비스듬히 떨어지는 포탄 (포격 지원·공중 지원). dur 초 뒤 point에 닿음
    public static void Drop(string sprite, Vector3 point, Vector3 skyOffset, float dur, float size, int trail, Color trailColor, Action<Vector3> onLand)
    {
        Ensure();
        float fy = FloorAt(point + Vector3.up * 0.5f);
        Vector3 to = new Vector3(point.x, fy, point.z);
        var l = new Flight { from = to + skyOffset, to = to, last = to + skyOffset, dur = Mathf.Max(0.05f, dur), sky = true, floorY = fy, trail = trail, trailColor = trailColor, onLand = onLand };
        instance.AddLobVisual(l, sprite, size, Color.white);
        instance.lobs.Add(l);
    }

    private void AddLobVisual(Flight l, string sprite, float size, Color tint)
    {
        if (!Enabled || parts.Count >= MaxParts - 2) return;
        Fx f = Sprite(sprite, l.from, size).Tint(tint).Life(9999f).Fade(0f, 0f);
        l.arcFace = !l.sky && sprite == "shell";
        if (l.sky) f = f.FaceVel();
        else if (!l.arcFace) f = f.Spin(l.spin);
        if (Spawn(ref f) != 0) { l.vis = parts[parts.Count - 1]; l.vis.driven = true; }
        Fx s = Sprite("shadow", new Vector3(l.from.x, l.floorY + 0.04f, l.from.z), size * 1.6f).Life(9999f).Fade(0f, 0f).Ground();
        if (Spawn(ref s) != 0) { l.shadow = parts[parts.Count - 1]; l.shadow.driven = true; }
    }

    private void UpdateLobs(float dt)
    {
        if (lobs.Count == 0 || dt <= 0f) return;
        for (int i = lobs.Count - 1; i >= 0; i--)
        {
            Flight l = lobs[i];
            l.t += dt;
            if (l.target != null && l.target.gameObject.activeInHierarchy && (l.targetHp == null || !l.targetHp.IsDead))
            {
                Vector3 tp = l.target.position;
                l.to = new Vector3(tp.x, l.floorY, tp.z);
            }
            float k = Mathf.Clamp01(l.t / l.dur);
            Vector3 p = l.sky ? Vector3.Lerp(l.from, l.to, k * k) : Vector3.Lerp(l.from, l.to, k) + Vector3.up * (l.arc * 4f * k * (1f - k));
            Vector3 vel = (p - l.last) / dt;
            l.last = p;
            if (l.vis != null && l.vis.sr != null)
            {
                l.vis.pos = p; l.vis.vel = vel;
                if (l.arcFace && vel.sqrMagnitude > 1e-6f) l.vis.roll = ArcRoll(vel);
            }
            if (l.shadow != null && l.shadow.sr != null)
            {
                float h = Mathf.Max(0f, p.y - l.floorY);
                l.shadow.pos = new Vector3(p.x, l.floorY + 0.04f, p.z);
                float s = Mathf.Clamp(1f - h / 9f, 0.35f, 1f);
                l.shadow.size0 = l.shadow.size1 = (l.vis != null ? l.vis.size0 : 0.3f) * 1.6f * s;
                l.shadow.c0 = new Color(1f, 1f, 1f, Mathf.Lerp(0.35f, 1f, s));
            }
            if (l.trail != TrailNone && Time.time >= l.nextTrail && Enabled)
            {
                l.nextTrail = Time.time + (l.trail == TrailSpark ? 0.025f : 0.035f);
                Trail(l.trail, p, l.trailColor);
            }
            if (k >= 1f)
            {
                lobs.RemoveAt(i);
                if (l.vis != null) KillPart(l.vis);
                if (l.shadow != null) KillPart(l.shadow);
                try { l.onLand?.Invoke(l.to); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }

    // 날아가는 방향(가로)은 화면 방향 그대로, 높이 변화는 화면 위·아래로 과장해서 보여 줌 → 오르다 꼭대기에서 돌아 내리꽂힘
    private static float ArcRoll(Vector3 vel)
    {
        Camera c = Cam();
        Vector3 vh = new Vector3(vel.x, 0f, vel.z);
        float hs = vh.magnitude;
        Vector2 d2 = Vector2.right;
        if (c != null && hs > 1e-4f)
        {
            Vector3 fwdFlat = c.transform.forward; fwdFlat.y = 0f;
            d2 = new Vector2(Vector3.Dot(vh, c.transform.right), Vector3.Dot(vh, fwdFlat.normalized));
            if (d2.sqrMagnitude > 1e-6f) d2.Normalize(); else d2 = Vector2.right;
        }
        float s = d2.x >= 0f ? 1f : -1f;
        float th = Mathf.Atan2(vel.y, Mathf.Max(1e-4f, hs));
        float cth = Mathf.Cos(th), sth = Mathf.Sin(th);
        // 화면 앞뒤로만 날아가도 옆으로 기울며 돌게 (안 그러면 꼭대기에서 휙 뒤집힘)
        float hx = (d2.x + s * 0.5f) * cth, hy = d2.y * cth * 0.5f + sth;
        return Mathf.Atan2(hy, hx) * Mathf.Rad2Deg - 90f;
    }

    private void KillPart(Part p)
    {
        int i = parts.IndexOf(p);
        if (i >= 0) KillAt(i);
    }

    private static void Trail(int kind, Vector3 p, Color c)
    {
        if (!Room(0.85f)) return;
        switch (kind)
        {
            case TrailSmoke:
                Anim("Fx_puff", p, Random.Range(0.35f, 0.5f)).Tint(new Color(0.92f, 0.92f, 0.9f, 0.8f)).Speed(1.8f).Vel(Vector3.up * 0.3f).Go();
                break;
            case TrailSpark:
                Sprite("px", p, Random.Range(0.07f, 0.11f)).Tint(c).Life(Random.Range(0.25f, 0.4f)).Vel(Random.insideUnitSphere * 0.8f).Grav(2f).Fade(0f, 0.6f).Go();
                break;
            case TrailFire:
                Anim("Fx_flame", p, 0.35f).Speed(2f).Vel(Vector3.up * 0.5f).Go();
                break;
        }
    }

    // ================= 선 (번개·빔) =================
    private class Line
    {
        public LineRenderer lr, glow;
        public float age, life, width, nextJitter;
        public Vector3 a, b; public Color col; public bool bolt; public int segs;
    }
    private readonly List<Line> lines = new List<Line>();
    private const int MaxSegs = 12;

    private Line GetLine()
    {
        foreach (Line l in lines) if (l.life <= 0f || l.age >= l.life) return l;
        if (lines.Count >= MaxLines) return null;
        var l2 = new Line();
        l2.lr = MakeLR("TechLine");
        l2.glow = MakeLR("TechLineGlow");
        lines.Add(l2);
        return l2;
    }

    private LineRenderer MakeLR(string name)
    {
        var go = new GameObject(name);
        go.layer = 2;
        go.transform.SetParent(transform, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.numCapVertices = 0;
        lr.alignment = LineAlignment.View;
        lr.enabled = false;
        return lr;
    }

    private static Material LineMat(bool beam)
    {
        if (!beam)
        {
            if (lineMat == null) lineMat = new Material(Shader.Find("Sprites/Default")) { name = "TechFxLine" };
            return lineMat;
        }
        if (beamMat == null)
        {
            // 빔 단면: 가운데 흰 심 → 바깥으로 옅게 (도트 4단)
            var tex = new Texture2D(1, 8, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            float[] v = { 0.25f, 0.55f, 0.85f, 1f, 1f, 0.85f, 0.55f, 0.25f };
            for (int y = 0; y < 8; y++) tex.SetPixel(0, y, new Color(Mathf.Min(1f, v[y] + 0.15f), Mathf.Min(1f, v[y] + 0.15f), Mathf.Min(1f, v[y] + 0.15f), v[y]));
            tex.Apply();
            beamMat = new Material(Shader.Find("Sprites/Default")) { name = "TechFxBeam", mainTexture = tex };
        }
        return beamMat;
    }

    // 번개: 꺾인 선, 짧게 두세 번 깜빡이며 모양이 바뀜
    public static void Bolt(Vector3 a, Vector3 b, Color col, float width = 0.07f, float life = 0.16f)
    {
        if (!Enabled) return;
        Ensure();
        Line l = instance.GetLine();
        if (l == null) return;
        l.a = a; l.b = b; l.col = col; l.width = width; l.life = life; l.age = 0f; l.bolt = true; l.nextJitter = 0f;
        l.segs = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(a, b) / 0.55f) + 1, 3, MaxSegs);
        l.lr.sharedMaterial = LineMat(false); l.glow.sharedMaterial = LineMat(false);
        l.lr.positionCount = l.glow.positionCount = l.segs;
        instance.Jitter(l);
        l.lr.enabled = l.glow.enabled = true;
    }

    // 빔: 곧은 굵은 선 (레일건). 빠르게 가늘어지며 사라짐
    public static void Beam(Vector3 a, Vector3 b, Color col, float width = 0.14f, float life = 0.2f)
    {
        if (!Enabled) return;
        Ensure();
        Line l = instance.GetLine();
        if (l == null) return;
        l.a = a; l.b = b; l.col = col; l.width = width; l.life = life; l.age = 0f; l.bolt = false; l.segs = 2;
        l.lr.sharedMaterial = LineMat(true); l.glow.sharedMaterial = LineMat(false);
        l.lr.positionCount = l.glow.positionCount = 2;
        l.lr.SetPosition(0, a); l.lr.SetPosition(1, b);
        l.glow.SetPosition(0, a); l.glow.SetPosition(1, b);
        l.lr.textureMode = LineTextureMode.Stretch;
        l.lr.enabled = l.glow.enabled = true;
    }

    private void Jitter(Line l)
    {
        Vector3 d = l.b - l.a;
        Vector3 side = Vector3.Cross(d, Vector3.up).normalized;
        for (int i = 0; i < l.segs; i++)
        {
            float t = i / (float)(l.segs - 1);
            Vector3 p = l.a + d * t;
            if (i > 0 && i < l.segs - 1) p += side * Random.Range(-0.28f, 0.28f) + Vector3.up * Random.Range(-0.2f, 0.2f);
            l.lr.SetPosition(i, p);
            l.glow.SetPosition(i, p);
        }
    }

    private void UpdateLines(float dt)
    {
        foreach (Line l in lines)
        {
            if (l.life <= 0f || l.lr == null) continue;
            l.age += dt;
            if (l.age >= l.life) { l.lr.enabled = l.glow.enabled = false; l.life = 0f; continue; }
            float k = l.age / l.life;
            if (l.bolt && l.age >= l.nextJitter) { l.nextJitter = l.age + 0.05f; Jitter(l); }
            float w = l.bolt ? l.width : l.width * Mathf.Lerp(1f, 0.25f, k * k);
            Color c = l.col; c.a = l.bolt ? (k < 0.6f ? 1f : (1f - k) / 0.4f) : 1f - k * k;
            Color core = Color.Lerp(Color.white, l.col, 0.35f); core.a = c.a;
            l.lr.widthMultiplier = w;
            l.lr.startColor = l.lr.endColor = core;
            l.glow.widthMultiplier = w * (l.bolt ? 3.2f : 2.6f);
            Color g = l.col; g.a = c.a * 0.3f;
            l.glow.startColor = l.glow.endColor = g;
        }
    }

    // ================= 자주 쓰는 조합 =================
    public static readonly Color Cyan = new Color(0.55f, 0.92f, 1f), Gold = new Color(1f, 0.84f, 0.35f), Goo = new Color(0.55f, 0.95f, 0.4f),
        Gum = new Color(1f, 0.55f, 0.82f), Acid = new Color(0.62f, 1f, 0.35f), Purple = new Color(0.78f, 0.6f, 1f), Heal = new Color(0.5f, 1f, 0.55f),
        DirtCol = new Color(0.66f, 0.54f, 0.42f), Ember = new Color(1f, 0.62f, 0.22f);

    // 전기 불꽃 (맞은 자리)
    public static void Zap(Vector3 p, float size = 0.9f) { Anim("Fx_zap", p, size).Go(); }

    // 바닥에 퍼지는 원 (radius = 다 퍼졌을 때 반지름 m)
    public static void Ring(Vector3 center, float radius, Color c, float speed = 1f)
    {
        Anim("Fx_ring", center + Vector3.up * 0.08f, radius * 2.1f).Tint(c).Ground().Speed(speed).Go();
    }

    // 끈끈이·껌 터짐 + 사방으로 튀어 바닥에 붙는 방울
    public static void Splat(Vector3 p, float radius, Color c, int drops = 6)
    {
        Anim("Fx_splat", p + Vector3.up * 0.35f, radius * 1.4f).Tint(c).Go();
        float fy = FloorAt(p + Vector3.up * 0.5f);
        for (int i = 0; i < drops && Room(0.8f); i++)
        {
            Vector2 o = Random.insideUnitCircle.normalized * Random.Range(1.6f, 3.4f);
            Sprite("drop", p + Vector3.up * 0.5f, Random.Range(0.16f, 0.24f)).Tint(c)
                .Vel(new Vector3(o.x, Random.Range(2.5f, 4.5f), o.y)).Grav(14f).Stick(fy).Life(Random.Range(2.5f, 3.5f)).Fade(0f, 0.25f).Go();
        }
    }

    // 불꽃놀이 별 터짐 (radius = 퍼지는 반지름 m)
    public static void Starburst(Vector3 p, float radius, Color c)
    {
        Anim("Fx_starburst", p, radius * 2.5f).Tint(c).Go();
    }

    public static void Puff(Vector3 p, float size, Color c, Vector3 vel, float speed = 1f)
    {
        Anim("Fx_puff", p, size).Tint(c).Vel(vel).Drag(2f).Speed(speed).Go();
    }

    // grow > 1: 날아가며 커짐 (화염 방사기 줄기)
    public static void Flame(Vector3 p, float size, Vector3 vel, float speed = 1f, float grow = 1f)
    {
        Anim("Fx_flame", p, size).Vel(vel).Drag(grow > 1f ? 1.3f : 2.2f).Speed(speed).Grow(size * grow).Go();
    }

    // 흙 튀김 (p = 바닥)
    public static void Dirt(Vector3 ground, float size = 0.8f)
    {
        Anim("Fx_dirt", ground + Vector3.up * 0.12f, size).Tint(DirtCol).Go();
    }

    public static void Pop(Vector3 p, float size, Color c) { Pop(p, size, c, Vector3.zero); }
    public static void Pop(Vector3 p, float size, Color c, Vector3 vel)
    {
        Anim("Fx_pop", p, size).Tint(c).Vel(vel).Drag(1.5f).Go();
    }

    // 머리 위로 톡 튀어나와 떠오르는 아이콘 (+, 해골, 화살표, 음표…)
    public static void Icon(string sprite, Vector3 p, float size, Color tint, float rise = 1.1f, float life = 0.9f)
    {
        Sprite(sprite, p, size).Tint(tint).Vel(Vector3.up * rise).Drag(1.2f).Life(life).PopIn(0.16f).Fade(0f, 0.35f).Go();
    }
    public static void Icon(string sprite, Vector3 p, float size) { Icon(sprite, p, size, Color.white); }

    // 던져지는 조각 (튕기고 멈춤): 동전·파편·바나나 껍질…
    public static void Toss(string sprite, Vector3 p, Vector3 vel, float size, Color tint, float life, float spin, float floorY, float bounce = 0.4f)
    {
        Sprite(sprite, p, size).Tint(tint).Vel(vel).Grav(16f).Floor(floorY, bounce).Spin(spin).Life(life).Fade(0f, 0.25f).Go();
    }

    // 색종이 (살랑살랑 떨어짐)
    public static void Confetti(Vector3 p, int n)
    {
        float fy = FloorAt(p + Vector3.up * 0.5f);
        for (int i = 0; i < n && Room(0.8f); i++)
        {
            Color c = Color.HSVToRGB(Random.value, 0.65f, 1f);
            Vector3 v = new Vector3(Random.Range(-3f, 3f), Random.Range(4f, 7.5f), Random.Range(-3f, 3f));
            Sprite(i % 2 == 0 ? "conf_a" : "conf_b", p, Random.Range(0.09f, 0.13f)).Tint(c).Vel(v).Grav(9f).Drag(2.6f).Flutter(1.6f)
                .Spin(Random.Range(-540f, 540f)).Stick(fy).Life(Random.Range(1.6f, 2.4f)).Fade(0f, 0.3f).Go();
        }
    }

    public static void Coins(Vector3 p, int n)
    {
        float fy = FloorAt(p + Vector3.up * 0.5f);
        for (int i = 0; i < n && Room(0.85f); i++)
        {
            Vector3 v = new Vector3(Random.Range(-2.2f, 2.2f), Random.Range(4.5f, 7f), Random.Range(-2.2f, 2.2f));
            Toss(i % 3 == 2 ? "coin_edge" : "coin", p + Vector3.up * 0.6f, v, i % 3 == 2 ? 0.1f : 0.2f, Color.white, Random.Range(1f, 1.4f), Random.Range(-200f, 200f), fy, 0.45f);
        }
    }

    // 불티 (위로 떠오르며 깜빡이다 사라짐)
    public static void Embers(Vector3 p, int n, Color c, float spread = 0.3f)
    {
        for (int i = 0; i < n && Room(0.8f); i++)
        {
            Vector3 o = Random.insideUnitSphere * spread;
            Sprite("px", p + o, Random.Range(0.05f, 0.08f)).Tint(c).To(new Color(c.r, c.g * 0.6f, c.b * 0.5f, 0f))
                .Vel(new Vector3(Random.Range(-0.4f, 0.4f), Random.Range(0.9f, 1.8f), Random.Range(-0.4f, 0.4f))).Drag(0.6f).Flutter(0.6f)
                .Life(Random.Range(0.5f, 0.9f)).Fade(0f, 0f).Go();
        }
    }

    // 금속 파편 (대물 저격)
    public static void Shards(Vector3 p, Vector3 dir, int n)
    {
        float fy = FloorAt(p + Vector3.up * 0.5f);
        dir.y = 0f; if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward; dir.Normalize();
        string[] names = { "shard_a", "shard_b", "shard_c" };
        for (int i = 0; i < n && Room(0.8f); i++)
        {
            Vector3 v = (dir * Random.Range(2f, 4f) + Random.insideUnitSphere * 1.6f) + Vector3.up * Random.Range(2f, 4.5f);
            Toss(names[i % 3], p, v, Random.Range(0.1f, 0.15f), Color.white, Random.Range(0.8f, 1.2f), Random.Range(-720f, 720f), fy, 0.35f);
        }
    }

    // 충전: 둘레에서 가운데로 빨려 드는 빛 알갱이
    public static void ChargeSpark(Vector3 center, float radius, Color c)
    {
        Vector3 o = Random.onUnitSphere * radius;
        Sprite("px", center + o, 0.07f).Tint(c).Vel(-o / 0.22f).Life(0.22f).Fade(0.3f, 0.2f).Go();
    }

    // 회복 +
    public static void HealPlus(Vector3 p, int n = 1)
    {
        for (int i = 0; i < n; i++)
            Icon("plus", p + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(0f, 0.3f), Random.Range(-0.2f, 0.2f)), 0.28f, Color.white, 1f + i * 0.3f, 0.85f);
    }

    // 기절 별 (머리 위를 빙글빙글)
    public static void Stars(Transform t, float duration, float height, Health hp = null, SpriteRenderer body = null)
    {
        Attach(t, 1, "Fx_stun", Vector3.up * (body != null ? 0.15f : height), 1.5f, Color.white, duration, hp, body, true);
    }

    // 표적 (빨강) / 현상금 (금색)
    public static void Reticle(Transform t, float duration, Color c, float height, Health hp = null, SpriteRenderer body = null)
    {
        Attach(t, 2, "Fx_reticle", body != null ? Vector3.zero : Vector3.up * height, 1.8f, c, duration, hp, body, false);
    }

    // 부활 비콘: 빛기둥 + 금색 원 + 깃털
    public static void Beacon(Vector3 p)
    {
        Anim("Fx_beacon", p, 1.6f).Tint(Gold).Go();
        Ring(p, 3f, Gold, 0.8f);
        float fy = FloorAt(p + Vector3.up * 0.5f);
        for (int i = 0; i < 7; i++)
            Sprite("feather", p + Vector3.up * Random.Range(2f, 3.2f) + Random.insideUnitSphere * 0.6f, 0.16f)
                .Vel(new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(-0.3f, 0.4f), Random.Range(-0.8f, 0.8f))).Grav(1.2f).Drag(1.5f)
                .Flutter(1.4f).Spin(Random.Range(-120f, 120f)).Stick(fy).Life(2.6f).Fade(0f, 0.35f).Go();
    }

    // 방어막이 막을 때 번쩍이는 육각형
    public static void Hex(Vector3 p, float size, Color c)
    {
        Sprite("hex", p, size).Tint(c).Grow(size * 1.25f).Life(0.3f).Fade(0f, 0.6f).Go();
    }

    // 바닥에 오래 남는 그림 (장판 웅덩이·바나나 껍질). 끝나기 전에 Kill(id)로 지울 수 있음
    public static int Decal(string sprite, Vector3 p, float size, Color c, float duration, float yaw)
    {
        return Sprite(sprite, p, size).Tint(c).Ground(yaw).Life(duration).Fade(0.05f, 0.15f).Go();
    }

    // 테스트 모드 F8: 새 이펙트를 플레이어 앞에 줄지어 한 번에 (모양·크기 확인용)
    public static void Gallery(Transform player)
    {
        if (player == null || !Enabled) return;
        Ensure();
        Camera c = Cam();
        Vector3 fw = c != null ? Vector3.ProjectOnPlane(c.transform.forward, Vector3.up) : Vector3.forward;
        fw = fw.sqrMagnitude > 0.01f ? fw.normalized : Vector3.forward;
        Vector3 rt = Vector3.Cross(Vector3.up, fw);
        Vector3 o = player.position + fw * 3f;
        float fy = FloorAt(o);
        Vector3 up = Vector3.up;
        Vector3 At(float x, float z) { Vector3 q = o + rt * x + fw * z; q.y = fy; return q; }
        // 1줄: 시트
        Zap(At(-6f, 6f) + up * 0.8f, 1.2f);
        Ring(At(-3.5f, 6f), 1.4f, Cyan);
        Splat(At(-1f, 6f), 1.2f, Goo);
        Starburst(At(1.5f, 6f) + up * 1.2f, 1.2f, Color.HSVToRGB(Random.value, 0.6f, 1f));
        Puff(At(4f, 6f) + up * 0.5f, 1.4f, new Color(0.9f, 0.9f, 0.88f, 0.9f), up * 0.6f, 0.8f);
        for (int i = 0; i < 3; i++) Flame(At(6f + i * 0.35f, 6f), 0.6f, up * 0.6f);
        // 2줄: 조각
        Dirt(At(-6f, 3f), 1f);
        Pop(At(-4.5f, 3f) + up * 0.5f, 0.8f, Gum);
        string[] icons = { "plus", "skull", "arrow", "note", "ammo" };
        for (int i = 0; i < icons.Length; i++) Icon(icons[i], At(-3f + i * 0.8f, 3f) + up * 1f, 0.32f);
        Coins(At(2.5f, 3f), 5);
        Confetti(At(4.5f, 3f), 12);
        Shards(At(6.5f, 3f) + up * 0.6f, fw, 5);
        Embers(At(8f, 3f) + up * 0.5f, 6, Ember);
        // 3줄: 선·포탄·바닥
        Beam(At(-6f, 0f) + up * 1.2f, At(-2f, 0.5f) + up * 0.8f, Cyan, 0.14f, 0.6f);
        Bolt(At(-1.5f, 0f) + up * 1.6f, At(1f, 0.5f) + up * 0.6f, Cyan, 0.08f, 0.5f);
        Lob("grenade", At(1.5f, 0f) + up, null, At(5f, 0f), 0.6f, 2f, 0.22f, 720f, TrailNone, Color.white, p => Ring(p, 1f, Gold));
        Drop("shell", At(6.5f, 0f), new Vector3(-3f, 10f, -2f), 0.6f, 0.24f, TrailSmoke, Color.white, p => Dirt(p, 1.2f));
        Decal("puddle", At(-4f, -2.5f) + up * 0.05f, 2.2f, Gum, 3f, 0f);
        Toss("peel", At(-0.5f, -2.5f) + up * 0.3f, new Vector3(0f, 6f, 0f), 0.42f, Color.white, 1.4f, 720f, fy, 0.3f);
        Hex(At(2f, -2.5f) + up, 1f, Cyan);
        Beacon(At(5.5f, -2.5f));
        Stars(player, 2f, 1.9f);
        Reticle(player, 2f, new Color(1f, 0.32f, 0.26f), 0.8f);
    }

    // 날아가 도착하는 그림 (자판기 캔·바비큐 고기 → 플레이어)
    public static void Fly(string sprite, Vector3 from, Transform to, float dur, float arc, float size, Action<Vector3> onArrive)
    {
        if (to == null) return;
        Lob(sprite, from, to, to.position, dur, arc, size, 540f, TrailNone, Color.white, onArrive);
    }
}
