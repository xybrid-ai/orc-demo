Shader "Xybrid/Marsh Soil"
{
    Properties
    {
        [MainTexture] _BaseMap ("Mud", 2D) = "white" {}
        [Normal] _BumpMap ("Mud normal", 2D) = "bump" {}
        _BumpScale ("Relief", Float) = 1
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "Marsh"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex LitPassVertex
            #pragma fragment Soil
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #define _NORMALMAP 1
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "MarshNoise.hlsl"

            half4 Soil(Varyings input) : SV_Target
            {
                // Both meshes sample the same metre-scale field, irrespective of the pack's atlas UVs.
                float2 p = input.positionWS.xz;
                float2 uv = p * .48;
                half3 mud = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).rgb;
                half3 normal = SampleNormal(uv, TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap), _BumpScale);
                float beds = MarshFbm(p * 1.45);
                float grain = MarshNoise(p * 17.5) - .5;
                float shoulder = abs(p.x - .12) + (beds - .5) * .65;
                float lengthMask = smoothstep(-10, -8, p.y) * (1 - smoothstep(16, 17, p.y));
                float path = lengthMask * (1 - smoothstep(.92, 1.68, shoulder));
                float wet = smoothstep(.566, .645, beds + grain * .19) * smoothstep(.66, .94, shoulder);
                float underBoards = 1 - smoothstep(.74, .98, shoulder);
                float contact = 1 - underBoards * lengthMask * .58;
                float textureLight = (.37 + 1.25 * beds + grain * .6) * contact;

                SurfaceData soil = (SurfaceData)0;
                soil.albedo = mud * lerp(half3(1.22, 1, .68), half3(1.8, 1.32, .92), path)
                    * textureLight * (1 - .33 * wet);
                soil.normalTS = normalize(lerp(normal, half3(0, 0, 1), .81 * wet));
                soil.smoothness = lerp(.08, .57, wet);
                soil.occlusion = contact;
                soil.alpha = 1;

                InputData light;
                InitializeInputData(input, soil.normalTS, light);
                InitializeBakedGIData(input, light);
                half3 lit = UniversalFragmentPBR(light, soil).rgb;
                // Cool rim lights were placed for the actor. Mute their blue bounce on the earth only.
                lit *= half3(1.08, .89, .59);
                // Break up the reflection of the moon on the shallow, churned edges.
                lit /= 1 + 4.5 * max(0, lit.b - lit.r);
                lit *= 1 - .28 * wet;
                lit += wet * half3(.01, .013, .016);
                lit += mud * half3(.25, .179, .11) * textureLight;
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    // Keep damp highlights out of the contact shadows at the foot of rocks and crates.
                    lit *= GetScreenSpaceAmbientOcclusion(light.normalizedScreenSpaceUV).indirectAmbientOcclusion;
                #endif
                half3 fogged = MixFog(lit, light.fogCoord);
                return half4(lerp(lit, fogged, smoothstep(12, 42, distance(input.positionWS, _WorldSpaceCameraPos))), 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
