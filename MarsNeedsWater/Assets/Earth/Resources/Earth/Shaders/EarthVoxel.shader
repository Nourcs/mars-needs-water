// Everything in the voxel look that is not the ground (Core/Voxel.cs): buildings, trees, landmarks, bridges,
// the jeep, the player. Faces carry their place in the block grid; each block gets its own random shade.
// uv0: block coordinates across the face. uv1: colour, second colour, kind (0 plain, 1 wall with windows, 2 leaves,
// 3 glass wall), seed. uv2: walls: blocks per floor, blocks per bay, rows in all, shift along the wall.
Shader "MarsNeedsWater/EarthVoxel"
{
    Properties
    {
        _Rim ("Edge light", Range(0, 1)) = 0.0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half _Rim;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "EarthToon.hlsl"
            #include "EarthVoxel.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 a : TEXCOORD1; float4 b : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings
            {
                float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2;
                float fog : TEXCOORD3; nointerpolation float4 a : TEXCOORD4; nointerpolation float4 b : TEXCOORD5;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                o.a = v.a; o.b = v.b;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float far = saturate(max(fwidth(i.uv.x), fwidth(i.uv.y)) * 1.5 - 0.5);
                float2 cell = floor(i.uv);
                float2 inside = frac(i.uv);
                half3 col = VUnpack(i.a.x);
                float kind = i.a.z, seed = i.a.w;
                half amount = 0.03;
                half shine = 0.0;
                if (kind > 0.5 && kind < 1.5 || kind > 2.5)
                {
                    float F = max(i.b.x, 2.0), P = max(i.b.y, 2.0), rows = i.b.z;
                    float r = fmod(cell.y, F), c = fmod(cell.x + i.b.w + 4096.0, P);
                    bool glass;
                    bool tower = kind > 2.5;
                    if (tower) glass = r < F - 1.0 || F < 2.5;                      // glass towers: bands of glass, a line of wall at each floor
                    else
                    {
                        bool winRow = F < 2.5 ? r > 0.5 : (r > 0.5 && r < F - 0.5);
                        glass = winRow && c > 0.5 && cell.y < rows - 0.5;
                    }
                    if (cell.y < 0.0 || cell.y > rows - 0.5) glass = false;
                    if (glass)
                    {
                        // a window is a pane with rounded corners in a pale frame, not a whole square block
                        float2 d = abs(inside - 0.5);
                        float2 halfSize = tower ? float2(0.47, 0.47) : float2(0.33, 0.39);
                        float round = tower ? 0.05 : 0.13, frame = tower ? 0.04 : 0.085;
                        float aa = max(fwidth(i.uv.x), fwidth(i.uv.y)) * 0.75 + 0.004;
                        float edge = length(max(d - (halfSize - round), 0.0)) - round;       // below 0 inside the pane
                        float inPane = 1.0 - smoothstep(-aa, aa, edge);
                        float inFrame = 1.0 - smoothstep(-aa, aa, edge - frame);
                        half3 pane = VUnpack(i.a.y);
                        float h = VHash(float3(cell, seed + 3.0));
                        // panes differ a little; one in a long while is lit from inside
                        half3 g = pane * (0.9 + 0.3 * h);
                        if (h < 0.012) g = half3(1.0, 0.8, 0.42);
                        // a soft band of sky across the upper part of each pane
                        g = lerp(g, half3(0.6, 0.76, 0.92), 0.22 * smoothstep(0.45, 0.8, inside.y) * inPane);
                        half3 frameCol = tower ? col * 0.8 : lerp(col, half3(1, 1, 1), 0.45);
                        col = lerp(col, lerp(frameCol, g, inPane), inFrame * (1.0 - far));
                        col = lerp(col, lerp(col, g, 0.4), far * inFrame);
                        shine = 0.5 * inPane;
                    }
                }
                else if (kind > 1.5) amount = 0.13;
                col = ToonPop(col);
                col = VShade(col, float3(cell, 0.0), inside, seed, amount, far);

                float3 n = normalize(i.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half3 sky = SampleSH(n);
                half shadow = ToonShadow(sun.shadowAttenuation, i.positionWS);
                half3 V = normalize(_WorldSpaceCameraPos - i.positionWS);
                half3 H = normalize(sun.direction + V);
                half3 lit = ToonLight(col, dot(n, sun.direction), shadow, sun.color, sky, 1.0);
                lit += sun.color * ToonSpec(dot(n, H), shine) * shadow;
                lit += ToonRim(n, V, sun.direction, sky, _Rim) * col;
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
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vo { float4 positionCS : SV_POSITION; };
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
                o.positionCS = cs;
                return o;
            }
            half4 frag(Vo i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vo { float4 positionCS : SV_POSITION; };
            Vo vert(A v) { Vo o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); return o; }
            half frag(Vo i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vo { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            Vo vert(A v) { Vo o; UNITY_SETUP_INSTANCE_ID(v); o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.normalWS = TransformObjectToWorldNormal(v.normalOS); return o; }
            half4 frag(Vo i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }
}
