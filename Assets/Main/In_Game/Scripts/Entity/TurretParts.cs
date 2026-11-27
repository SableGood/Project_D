using System.Collections.Generic;
using UnityEngine;

// v200 포탑 강화 부품 (Resources/TurretParts/TurretParts.json, Tools/turret_parts 로 만듦)
//  v198에서 기본 도형 + 포탑 텍스처로 붙였다가 텍스처가 깨지고 위치가 어긋났던 것을 고침:
//   - 부품마다 전용 도트 텍스처(판넬·통풍구·경고 줄무늬 등)를 씀 → 포탑 아틀라스를 엉뚱하게 쓰지 않음
//   - 위치는 포탑 프리팹의 실제 메시 좌표로 미리 계산해 둔 값 (머리 크기를 상쇄한 '부품 뿌리' 기준) → 어긋나지 않음
//   - 포탑 재질(Toon Lit)을 복사해 써서 빛·외곽선이 포탑과 같음. 빛나는 부품만 Sprites/Default
//   - TR022(유탄) 발사기처럼 원래 포탑 모델의 조각은 원래 UV + 원래 재질로 그대로 가져옴
public static class TurretParts
{
    [System.Serializable] public class SubJ { public string mat; public int[] tri; }
    [System.Serializable] public class MeshJ { public float[] v, n, uv; public SubJ[] subs; }
    [System.Serializable] public class PartJ { public string to; public bool spin; public float[] pivot, axis; public float speed; public MeshJ mesh; }
    [System.Serializable] public class CopyJ { public MeshJ mesh; }
    [System.Serializable] public class NodeJ { public string code, turret; public string[] hide; public float[] muzzle; public PartJ[] parts; public CopyJ[] copy; }
    [System.Serializable] public class TexJ { public string key, png; public bool decal; }
    [System.Serializable] public class RootJ { public int version; public TexJ[] tex; public NodeJ[] nodes; }

    public const string ResourcePath = "TurretParts/TurretParts";
    private static Dictionary<string, NodeJ> nodes;
    private static Dictionary<string, TexJ> texJ;
    private static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
    private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
    private static readonly Dictionary<MeshJ, Mesh> meshes = new Dictionary<MeshJ, Mesh>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { nodes = null; texJ = null; textures.Clear(); materials.Clear(); meshes.Clear(); }

    public static NodeJ Get(string code)
    {
        Ensure();
        return code != null && nodes.TryGetValue(code, out NodeJ n) ? n : null;
    }

    private static void Ensure()
    {
        if (nodes != null) return;
        nodes = new Dictionary<string, NodeJ>();
        texJ = new Dictionary<string, TexJ>();
        TextAsset t = Resources.Load<TextAsset>(ResourcePath);
        if (t == null) { Debug.LogWarning("[포탑 부품] Resources/" + ResourcePath + ".json 이 없어요 (강화 외형은 크기·색만)"); return; }
        RootJ root = JsonUtility.FromJson<RootJ>(t.text);
        if (root == null) return;
        if (root.nodes != null) foreach (NodeJ n in root.nodes) if (n != null && n.code != null) nodes[n.code] = n;
        if (root.tex != null) foreach (TexJ x in root.tex) if (x != null && x.key != null) texJ[x.key] = x;
    }

    // ===== 메시 =====
    public static Mesh MeshOf(MeshJ j)
    {
        if (j == null || j.v == null) return null;
        if (meshes.TryGetValue(j, out Mesh m) && m != null) return m;
        int count = j.v.Length / 3;
        var v = new Vector3[count]; var nrm = new Vector3[count]; var uv = new Vector2[count];
        var cols = new Color[count];
        for (int i = 0; i < count; i++)
        {
            v[i] = new Vector3(j.v[i * 3], j.v[i * 3 + 1], j.v[i * 3 + 2]);
            nrm[i] = j.n != null && j.n.Length >= count * 3 ? new Vector3(j.n[i * 3], j.n[i * 3 + 1], j.n[i * 3 + 2]) : Vector3.up;
            uv[i] = j.uv != null && j.uv.Length >= count * 2 ? new Vector2(j.uv[i * 2], j.uv[i * 2 + 1]) : Vector2.zero;
            cols[i] = Color.white;
        }
        // 외곽선(Toon Lit)용 매끈한 법선: 같은 자리 정점끼리 평균 → 모서리에서 외곽선이 끊기지 않음
        var smooth = new Vector3[count];
        var groups = new Dictionary<Vector3Int, Vector3>();
        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 500f), Mathf.RoundToInt(p.y * 500f), Mathf.RoundToInt(p.z * 500f));
        for (int i = 0; i < count; i++) { Vector3Int k = Key(v[i]); groups.TryGetValue(k, out Vector3 s); groups[k] = s + nrm[i]; }
        for (int i = 0; i < count; i++) { Vector3 s = groups[Key(v[i])]; smooth[i] = s.sqrMagnitude > 1e-6f ? s.normalized : nrm[i]; }

        m = new Mesh { name = "UpgradePart" };
        if (count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        m.vertices = v; m.normals = nrm; m.uv = uv; m.colors = cols;
        m.SetUVs(3, new List<Vector3>(smooth));
        int subCount = j.subs != null ? j.subs.Length : 0;
        m.subMeshCount = Mathf.Max(1, subCount);
        for (int s = 0; s < subCount; s++) m.SetTriangles(j.subs[s].tri, s);
        m.RecalculateBounds();
        meshes[j] = m;
        return m;
    }

    // ===== 재질 =====
    // 키: "텍스처|rrggbb|빛남(0/1)|불투명도(hex)" 또는 "self:렌더러 이름" (포탑의 원래 재질)
    public static Material[] MaterialsOf(MeshJ j, Transform tower, Material template)
    {
        int subCount = j.subs != null ? j.subs.Length : 0;
        var mats = new Material[Mathf.Max(1, subCount)];
        for (int s = 0; s < subCount; s++) mats[s] = MaterialOf(j.subs[s].mat, tower, template);
        if (subCount == 0) mats[0] = template;
        return mats;
    }

    private static Material MaterialOf(string key, Transform tower, Material template)
    {
        if (string.IsNullOrEmpty(key)) return template;
        if (key.StartsWith("self:"))
        {
            string name = key.Substring(5);
            foreach (Renderer r in tower.GetComponentsInChildren<Renderer>(true))
                if (r.name == name && r.sharedMaterial != null) return r.sharedMaterial;
            return template;
        }
        string[] p = key.Split('|');
        bool unlit = p.Length > 2 && p[2] == "1";
        int alphaByte = p.Length > 3 ? System.Convert.ToInt32(p[3], 16) : 255;
        bool glow = unlit || alphaByte < 255;
        string cacheKey = key + (glow ? "" : "#" + (template != null ? template.shader.name : "none"));
        if (materials.TryGetValue(cacheKey, out Material m) && m != null) return m;

        Color c = Color.white;
        if (p.Length > 1 && p[1].Length == 6) ColorUtility.TryParseHtmlString("#" + p[1], out c);
        c.a = alphaByte / 255f;
        if (glow || template == null)
        {
            m = new Material(Shader.Find("Sprites/Default")) { name = "UpgradeGlow_" + p[0] };
            m.color = c;
            m.mainTexture = Tex(p[0]);
            if (alphaByte < 255) m.renderQueue = 3100;   // 반투명(거품·빛기둥)은 빛나는 조각보다 나중에
        }
        else
        {
            m = new Material(template) { name = "UpgradePart_" + p[0] };
            m.mainTexture = Tex(p[0]);
            m.mainTextureScale = Vector2.one; m.mainTextureOffset = Vector2.zero;
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", null);
        }
        materials[cacheKey] = m;
        return m;
    }

    public static Texture2D Tex(string key)
    {
        Ensure();
        if (textures.TryGetValue(key, out Texture2D t) && t != null) return t;
        t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Upgrade_" + key };
        if (texJ.TryGetValue(key, out TexJ j) && !string.IsNullOrEmpty(j.png))
        {
            ImageConversion.LoadImage(t, System.Convert.FromBase64String(j.png), false);
            t.wrapMode = j.decal ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        }
        else
        {
            t.SetPixels(new[] { Color.white, Color.white, Color.white, Color.white }); t.Apply();
        }
        t.filterMode = FilterMode.Point;
        textures[key] = t;
        return t;
    }
}
