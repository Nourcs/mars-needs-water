// Buildings of the layered look: their true outlines and roofs (the same meshes as EarthBuilding.shader, see
// Core/Buildings.cs), drawn simply: plain painted walls, one rounded window in a pale frame per bay and floor, plain
// roofs. uv0: metres along the wall and above its foot. uv1: bay width, floor height, wall height. uv2: colour,
// trim colour, packed looks (surface in the low 3 bits, material in the next 4, window kind in the next 4).
Shader "MarsNeedsWater/EarthToyBuilding"
{
    Properties { }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // steel lattice (masts, towers): only the struts are drawn
        float ToyLattice(float2 uv0, float4 uv2)
        {
            int A = (int)(uv2.z + 0.5);
            if ((A & 7) != 2 || ((A >> 3) & 15) != 13) return 1.0;
            float x = uv0.x, y = frac(uv0.y);
            float strut = min(min(x, 1.0 - x) - 0.09, min(min(abs(y - x), abs(y - (1.0 - x))) - 0.06, min(y, 1.0 - y) - 0.05));
            return -strut;
        }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "EarthToon.hlsl"
            #include "EarthVoxel.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; float4 uv2 : TEXCOORD2; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float2 uv0 : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2;
                float fog : TEXCOORD3; nointerpolation float4 uv1 : TEXCOORD4; nointerpolation float4 uv2 : TEXCOORD5;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv0 = v.uv0; o.uv1 = v.uv1; o.uv2 = v.uv2;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i, bool front : SV_IsFrontFace) : SV_Target
            {
                clip(ToyLattice(i.uv0, i.uv2));
                int A = (int)(i.uv2.z + 0.5);
                int surf = A & 7, mat = (A >> 3) & 15, win = (A >> 7) & 15;
                half3 col = VUnpack(i.uv2.x);
                half shine = 0.0;
                if (surf == 0 && win != 0 && front)
                {
                    float bay = max(i.uv1.x, 0.3), fh = max(i.uv1.y, 0.4), wallH = i.uv1.z;
                    bool glassy = mat == 5 || win == 5 || win == 6;
                    float2 cellId = floor(float2(i.uv0.x / bay, i.uv0.y / fh));
                    float2 f = frac(float2(i.uv0.x / bay, i.uv0.y / fh));
                    if (i.uv0.y > 0.0 && (cellId.y + 0.8) * fh < wallH)
                    {
                        // one pane with rounded corners in a pale frame
                        float2 d = abs(f - 0.5) * float2(bay, fh);
                        float2 halfSize = glassy ? float2(bay * 0.46, fh * 0.42) : float2(bay * 0.27, fh * 0.31);
                        float round = (glassy ? 0.1 : 0.32) * min(halfSize.x, halfSize.y);
                        float frame = glassy ? 0.03 : 0.07 * min(bay, fh) + 0.02;
                        float aa = max(fwidth(i.uv0.x), fwidth(i.uv0.y)) * 0.75 + 0.002;
                        float edge = length(max(d - (halfSize - round), 0.0)) - round;
                        float inPane = 1.0 - smoothstep(-aa, aa, edge);
                        float inFrame = 1.0 - smoothstep(-aa, aa, edge - frame);
                        float far = saturate(aa / max(frame, 0.01) - 1.0);
                        float h = VHash(float3(cellId, i.uv2.x * 0.001 + 3.0));
                        half3 g = half3(0.07, 0.15, 0.24) * (0.9 + 0.35 * h);
                        if (glassy) g = lerp(g, col * 0.5, 0.35);
                        if (h < 0.012) g = half3(1.0, 0.8, 0.42);
                        g = lerp(g, half3(0.6, 0.76, 0.92), 0.25 * smoothstep(0.45, 0.8, f.y));
                        half3 frameCol = glassy ? col * 0.8 : lerp(VUnpack(i.uv2.y), half3(1, 1, 1), 0.5);
                        col = lerp(col, lerp(lerp(frameCol, g, inPane), lerp(col, g, 0.7), far), inFrame);
                        shine = 0.5 * inPane * (1.0 - far);
                    }
                }
                col = ToonPop(col);

                float3 n = normalize(i.normalWS);
                if (!front) { n = -n; col *= 0.85; }
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 sky = SampleSH(n);
                half shadow = ToonShadow(sun.shadowAttenuation, i.positionWS);
                half3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                half3 H = normalize(sun.direction + V);
                half3 lit = ToonLight(col, dot(n, sun.direction), shadow, sun.color, sky, 1.0);
                lit += sun.color * ToonSpec(dot(n, H), shine) * shadow;
                return half4(MixFog(lit, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv0 : TEXCOORD0; float4 uv2 : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vo { float4 positionCS : SV_POSITION; float2 uv0 : TEXCOORD0; nointerpolation float4 uv2 : TEXCOORD1; };
            Vo vert(A v)
            {
                Vo o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 pw = TransformObjectToWorld(v.positionOS.xyz);
                float3 nw = TransformObjectToWorldNormal(v.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(pw, nw, _LightDirection));
                #if UNITY_REVERSED_Z
                cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.positionCS = cs; o.uv0 = v.uv0; o.uv2 = v.uv2;
                return o;
            }
            half4 frag(Vo i) : SV_Target { clip(ToyLattice(i.uv0, i.uv2)); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float2 uv0 : TEXCOORD0; float4 uv2 : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vo { float4 positionCS : SV_POSITION; float2 uv0 : TEXCOORD0; nointerpolation float4 uv2 : TEXCOORD1; };
            Vo vert(A v) { Vo o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv0 = v.uv0; o.uv2 = v.uv2; return o; }
            half frag(Vo i) : SV_Target { clip(ToyLattice(i.uv0, i.uv2)); return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv0 : TEXCOORD0; float4 uv2 : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vo { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv0 : TEXCOORD1; nointerpolation float4 uv2 : TEXCOORD2; };
            Vo vert(A v) { Vo o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); o.uv0 = v.uv0; o.uv2 = v.uv2; return o; }
            half4 frag(Vo i) : SV_Target { clip(ToyLattice(i.uv0, i.uv2)); return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
