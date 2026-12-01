// v206 거리 지도 해안선 물 (요새 맵의 물 면)
//  - _Shore: 각 점에서 가장 가까운 땅까지의 거리 (0 ~ _MaxDist m → 0 ~ 1, 흔들림 포함, fort_map_gen.py가 구움)
//  - 점 크기(_Pixel m)로 위치를 잘라 그 칸 하나가 한 색 → 도트 (섞인 색 없음)
//  - 거리로 얕은물·중간·깊은물 띠, 파도 줄이 해안 쪽으로 밀려오고, 해안선 바로 앞은 거품이 밀려왔다 빠짐
//  수치는 m 단위 (아래 Properties에서 조절)
Shader "ProjectD/ShoreWater"
{
    Properties
    {
        _Shore ("Shore distance (R)", 2D) = "white" {}
        _MapRect ("Map min x, min z, size x, size z", Vector) = (-42, -30, 84, 60)
        _MaxDist ("Max distance (m)", Float) = 2.4
        _Pixel ("Pixel size (m)", Float) = 0.0208
        _Shoal ("Shoal under (m)", Float) = 0.3
        _Shallow ("Shallow under (m)", Float) = 0.8
        _Mid ("Mid under (m)", Float) = 1.6
        _FoamBase ("Foam width (m)", Float) = 0.12
        _FoamSwing ("Foam swing (m)", Float) = 0.06
        _FoamSpeed ("Foam speed", Float) = 2.5
        _WaveGap ("Wave spacing (m)", Float) = 0.7
        _WaveSpeed ("Wave speed (m/s)", Float) = 0.28
        _WaveThick ("Wave thickness (m)", Float) = 0.1
        _WaveNear ("Waves from (m)", Float) = 0.25
        _WaveFar ("Waves to (m)", Float) = 1.25
        // v207 물 색 채도 -30% (오래 보면 눈이 피로)
        _Deep ("Deep", Color) = (0.228, 0.354, 0.502, 1)
        _MidC ("Mid", Color) = (0.270, 0.445, 0.588, 1)
        _ShallowC ("Shallow", Color) = (0.350, 0.591, 0.690, 1)
        _ShoalC ("Shoal", Color) = (0.494, 0.752, 0.769, 1)
        _WaveC ("Wave", Color) = (0.668, 0.844, 0.855, 1)
        _FoamC ("Foam", Color) = (0.937, 0.965, 0.959, 1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        Cull Off
        ZWrite On
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _Shore;
            float4 _MapRect;
            float _MaxDist, _Pixel, _Shoal, _Shallow, _Mid, _FoamBase, _FoamSwing, _FoamSpeed;
            float _WaveGap, _WaveSpeed, _WaveThick, _WaveNear, _WaveFar;
            fixed4 _Deep, _MidC, _ShallowC, _ShoalC, _WaveC, _FoamC;

            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 p = (floor(i.wp.xz / _Pixel) + 0.5) * _Pixel;     // 점 하나 = 한 색
                float2 uv = (p - _MapRect.xy) / _MapRect.zw;
                float d = _MaxDist;
                if (all(uv > 0) && all(uv < 1)) d = tex2Dlod(_Shore, float4(uv, 0, 0)).r * _MaxDist;
                float t = _Time.y;
                fixed4 c = _Deep;
                if (d < _Mid) c = _MidC;
                if (d < _Shallow) c = _ShallowC;
                if (d < _Shoal) c = _ShoalC;
                if (fmod(d + t * _WaveSpeed, _WaveGap) < _WaveThick && d > _WaveNear && d < _WaveFar) c = _WaveC;
                if (d < _FoamBase + _FoamSwing * sin(t * _FoamSpeed)) c = _FoamC;
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
