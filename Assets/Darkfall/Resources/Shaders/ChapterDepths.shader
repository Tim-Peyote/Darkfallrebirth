Shader "Darkfall/Chapter Depths"
{
    Properties
    {
        _MainTex ("Regional terrain", 2D) = "black" {}
        _Region ("Region", Float) = 1
        _Focus ("Player", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Input { float3 position : POSITION; };
            struct Output { float4 position : SV_POSITION; float2 plane : TEXCOORD0; };
            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _Focus;
                float _Region;
            CBUFFER_END
            Output Vert(Input v)
            {
                Output o;
                o.position = TransformObjectToHClip(v.position);
                o.plane = TransformObjectToWorld(v.position).xy;
                return o;
            }
            float3 terrain(float2 p)
            {
                float2 uv = 1-abs(frac(p*.5)*2-1);
                float2 origin = float2((_Region==2 || _Region==4) ? .5 : 0, _Region < 3 ? .5 : 0);
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, origin + .009 + .482 * uv).rgb;
            }
            half4 Frag(Output i) : SV_Target
            {
                float t = _Time.y;
                float2 d = i.plane - _Focus.xy;
                float2 p = i.plane * float2(.079,.15);
                float3 col;
                if (_Region < 1.5)
                {
                    p.y += t*.008;
                    p.x += .009*sin(p.y*18+t*.43);
                    col = terrain(p) * (.31 + .10*sin(p.x*17 + t*1.7 + sin(p.y*32)));
                }
                else if (_Region < 2.5)
                {
                    float2 warp = float2(sin(p.y*37+t)+sin(p.x*22-t*.8), sin(p.x*21+t*.9));
                    float3 current = terrain(p + .009*warp + float2(t*.012,0));
                    float3 ripples = terrain(p.yx*1.74 - float2(t*.007,t*.014));
                    col = current * (.57 + ripples.g*1.55) + ripples*.17 + float3(.001,.008,.011);
                }
                else if (_Region < 3.5)
                {
                    col = terrain(p*1.34) * (.43+.08*sin(p.x*11.+t*.6)) * float3(.72,.91,.7);
                }
                else
                {
                    // Slow parallax across the gulf, with a second layer of travelling starlight.
                    p = (i.plane - _Focus.xy*.21)*.071;
                    col = terrain(p+float2(.004*t,0))*.44;
                    col += pow(saturate(terrain(p.yx*1.8-float2(.005*t,0))), 3.)*(.54+.32*sin(t*2+p.x*28));
                }
                return half4(col * (1.-smoothstep(4.,12.,length(d*float2(.92,1.33)))),1);
            }
            ENDHLSL
        }
    }
}
