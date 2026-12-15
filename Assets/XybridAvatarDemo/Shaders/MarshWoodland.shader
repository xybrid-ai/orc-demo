Shader "Xybrid/Marsh Woodland"
{
    // Unlit middle and far silhouettes. The two original trees and foreground banks keep camp lighting.
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; half3 tint : COLOR; };
            Varyings vert(Attributes v)
            {
                float3 pos = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float depth = distance(pos, _WorldSpaceCameraPos);
                float low = 1 - smoothstep(.3, 6, pos.y);
                float haze = smoothstep(17, 65, depth) * .66 + low * .22;
                half edge = saturate(dot(n, float3(.44, .52, -.73)));
                half3 bark = half3(.002, .003, .006) + edge * edge * half3(.008, .014, .019);
                Varyings o;
                o.positionCS = TransformWorldToHClip(pos);
                o.tint = lerp(bark, half3(.038, .062, .093), haze);
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return half4(i.tint, 1); }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Unlit/DepthOnly"
    }
}
