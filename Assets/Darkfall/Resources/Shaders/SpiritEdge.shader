Shader "Darkfall/Spirit Edge"
{
    Properties
    {
        [PerRendererData] _MainTex ("Actor", 2D) = "white" {}
        _Ash ("Burn away", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Input
            {
                float3 vertex : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 local : TEXCOORD1;
                half4 color : COLOR;
            };
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            float4 _MainTex_TexelSize;
            CBUFFER_START(UnityPerMaterial)
                float _Ash;
            CBUFFER_END

            Output Vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                SetUpSpriteInstanceProperties();
                Output o;
                float3 pos = UnityFlipSprite(v.vertex,unity_SpriteProps.xy);
                o.vertex = TransformObjectToHClip(pos);
                o.uv = v.uv;
                o.local = pos.xy;
                o.color = v.color * unity_SpriteColor;
                return o;
            }

            float Grain(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q,q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            half4 Frag(Output i) : SV_Target
            {
                half4 actor = SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                if (_Ash > .5)
                {
                    float t = 1 - i.color.a;
                    float2 at = i.local * float2(37,54);
                    float noise = Grain(floor(at)) * .18 + Grain(floor(at * .23)) * .16;
                    float body = saturate(i.local.y * .49) * .63;
                    float fire = noise + body - t * 1.07;
                    float heat = (1 - smoothstep(.001,.12,fire)) * smoothstep(0,.15,t);
                    half3 baseColor = actor.rgb * lerp(.85,.21,t);
                    half3 edge = lerp(half3(.76,.11,.015),half3(1,.76,.29),heat);
                    return half4(lerp(baseColor,edge,heat),actor.a * smoothstep(-.02,.024,fire));
                }

                // A thin inside edge, derived from the current sprite's alpha in screen pixels.
                // No atlas sample outside the silhouette can create a halo of its own.
                float2 stepUV = min(fwidth(i.uv) * 1.45,_MainTex_TexelSize.xy * 5);
                float2 x = float2(stepUV.x,0), y = float2(0,stepUV.y);
                half border = min(min(SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv+x).a,
                                      SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv-x).a),
                                  min(SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv+y).a,
                                      SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv-y).a));
                half edgeWeight = 1 - smoothstep(.06,.92,border);
                half3 bodyColor = actor.rgb * half3(1.09,.98,.91);
                return half4(lerp(bodyColor,i.color.rgb,edgeWeight),
                    actor.a * i.color.a * lerp(.72,1,edgeWeight));
            }
            ENDHLSL
        }
    }
}
