Shader "LifeSim/Rear06/Surface"
{
    Properties
    {
        _MainTex ("Base", 2D) = "white" {}
        _Tint ("Linear tint", Vector) = (1,1,1,1)
        _Kind ("Surface", Float) = 0
        [HideInInspector] _Depth ("Depth", Float) = 1
        [HideInInspector] _Cull ("Cull", Float) = 0
        [HideInInspector] _AtlasOffset ("Frame UV", Vector) = (0,0,0,0)
        [HideInInspector] _DarkPad ("Fluid study", Float) = 0
        [HideInInspector] _ContactA ("Contact A", Vector) = (0,0,0,1)
        [HideInInspector] _ContactB ("Contact B", Vector) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull [_Cull] ZWrite [_Depth]
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Tint, _AtlasOffset, _ContactA, _ContactB;
            float _Kind, _DarkPad;
            struct In { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; };
            struct Out
            {
                float4 pos : SV_POSITION;
                float3 normal : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float3 world : TEXCOORD2;
                float3 local : TEXCOORD3;
            };
            Out vert(In v)
            {
                Out o;
                float4 position = v.vertex;
                if (_Kind > 6.5)
                {
                    float h = max(0.0,position.y - .001);
                    position.xz += float2(.68,-.52) * h;
                    position.y = .00105;
                }
                o.pos = UnityObjectToClipPos(position);
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv + _AtlasOffset.xy;
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.local = v.vertex.xyz;
                return o;
            }
            float ellipse(float2 p, float2 radius)
            {
                p /= radius;
                return exp2(-dot(p,p) * 1.8);
            }
            float4 frag(Out i) : SV_Target
            {
                if (_Kind > 6.5)
                {
                    float opacity = lerp(.14, .035, smoothstep(.0,.19,i.local.y));
                    return float4(.036,.052,.077,opacity);
                }
                float3 base = tex2D(_MainTex, i.uv).rgb;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    base = GammaToLinearSpace(base);
                #endif
                base *= _Tint.rgb;
                float3 view = normalize(lerp(_WorldSpaceCameraPos.xyz - i.world, UNITY_MATRIX_V[2].xyz, unity_OrthoParams.w));
                float3 n = normalize(i.normal + 1e-9);
                if (dot(n, view) < 0.0) n = -n;
                float headOn = saturate(dot(n,view));
                float rim = pow(1.0 - headOn, 3.0);
                float3 col = base;
                if (_Kind < 2.5)
                {
                    float3 key = normalize(view + float3(.08,.40,.24));
                    float gloss = pow(saturate(dot(normalize(view + key), n)), 20.0);
                    float shade = .64 * saturate(dot(n,key)) + .36 * headOn;
                    float3 studio = float3(.192,.205,.243) + float3(.686,.647,.595)*pow(shade,1.36);
                    studio += float3(.052,.065,.080)*saturate(.43+n.y*.57);
                    if (_Kind == 2) studio = .83*studio + .126;
                    col *= studio;
                    col += (rim * .011 + gloss * (_Kind == 1 ? .058 : .014)) * float3(.89,.955,1);
                    col *= lerp(.66,1.0,smoothstep(.001,.057,i.local.y));
                    col *= 1.0 - .10 * rim;
                }
                else if (_Kind < 4.5)
                {
                    // Two broad reflection strips and a thinner rim follow the liquid normal.
                    float3 r = reflect(-view,n);
                    float bar = exp2(-105.0*pow(abs(dot(r,normalize(float3(.81,.02,.59)))+.19),2.0)) * smoothstep(-.2,.57,r.y);
                    float soft = pow(saturate(dot(r,normalize(float3(-.65,.60,.45)))),9.0);
                    float stripe = pow(saturate(dot(r,normalize(float3(.44,.66,-.62)))),48.0);
                    float facing = saturate(dot(view,n));
                    float glaze = pow(saturate(dot(n,normalize(view+float3(-.48,.77,.32)))),48.0);
                    float wetEdge = smoothstep(.0011,.0035,i.local.y);
                    float hemi = saturate(dot(n,normalize(float3(-.39,.86,.31)))*.5+.5);
                    col = base*(float3(.235,.26,.30) + hemi*.68 + .09*facing);
                    col *= lerp(.60,1.0,wetEdge)*(1-.27*rim);
                    col += (.47*bar + .20*soft + .37*stripe + .28*glaze) * (.45+.55*wetEdge);
                    if (_Kind > 3.5) col *= float3(.92,.955,1.0);
                }
                else if (_Kind < 5.5)
                {
                    float2 a = mul(unity_WorldToObject, _ContactA).xz;
                    float2 b = mul(unity_WorldToObject, _ContactB).xz;
                    float s = ellipse(i.local.xz-a+float2(0,.10),float2(.40,.54))
                            + ellipse(i.local.xz-b-float2(0,.22),float2(.34,.69));
                    col = base*(.69 + .09*n.y) * (1.0 - .29*saturate(s));
                    if (_DarkPad < -.5) col = base * (.69+.085*n.y);
                    if (_DarkPad > .5) col = float3(.021,.041,.069) * (1.0 + .14*n.y);
                }
                else col = base*.84;
                #if defined(UNITY_COLORSPACE_GAMMA)
                    col = LinearToGammaSpace(col);
                #endif
                return float4(saturate(col),1.0);
            }
            ENDCG
        }
    }
}
