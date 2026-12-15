Shader "Xybrid/Marsh Mist"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "MarshNoise.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float2 wind : TEXCOORD1; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.uv = v.uv * 2 - 1;
                o.wind = p.xy * float2(1.1, 3.8) + float2(.13 * _Time.y, p.z);
                o.color = v.color;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float billow = MarshNoise(i.wind) + .42 * MarshNoise(i.wind * 2.75);
                float feather = saturate(1 - dot(i.uv, i.uv));
                return half4(i.color.rgb, i.color.a * feather * feather * smoothstep(.25, 1.1, billow));
            }
            ENDHLSL
        }
    }
}
