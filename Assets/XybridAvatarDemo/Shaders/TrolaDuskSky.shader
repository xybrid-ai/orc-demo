Shader "Xybrid/Trola Dusk Sky"
{
    Properties
    {
        _Top ("Zenith", Color) = (.05, .08, .16, 1)
        _Horizon ("Horizon", Color) = (.29, .37, .44, 1)
        _Moon ("Moon direction and angular radius", Vector) = (.229, .107, -1, .0125)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "MarshNoise.hlsl"
            float4 _Top, _Horizon, _Moon;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 vertex : SV_POSITION; float3 direction : TEXCOORD0; };
            v2f vert(appdata v) { v2f o; o.vertex = UnityObjectToClipPos(v.vertex); o.direction = v.vertex.xyz; return o; }

            half4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float2 p = d.xy;
                float3 delta = d - normalize(_Moon.xyz);
                float r = length(delta) / max(.001, _Moon.w);
                float glow = exp2(-r * .30);
                float3 silver = float3(.59, .78, .97);
                float3 sky = lerp(_Horizon.rgb, _Top.rgb, smoothstep(-.04, .19, p.y));
                sky += silver * (.15 * glow + .11 * exp2(-r * 1.2));

                // World-locked stars fade into the horizon behind the cloud layer.
                float2 grid = p * 39;
                float2 cell = floor(grid);
                float2 star = frac(grid) - .15 - .7 * float2(MarshHash(cell + 3), MarshHash(cell + 17));
                float stars = smoothstep(.82, 1, MarshHash(cell)) * exp2(-dot(star, star) * 1300);
                sky += stars * .32 * silver * smoothstep(.025, .13, p.y);

                float disc = 1 - smoothstep(.96, 1.03, r);
                float maria = MarshFbm(delta.xy * 350 + 17);
                sky += disc * float3(.77, .9, 1) * (.64 + .72 * maria);

                // Two scales of cloud shear. Keep a thin veil even when a bank crosses the moon.
                float2 uv = p * float2(8.5, 21) + float2(.013 * _Time.y, 1.7);
                float curl = MarshFbm(uv * .63 + 4.9);
                float density = MarshFbm(uv + curl * 1.1 + float2(.006 * _Time.y, 0));
                float cloud = smoothstep(.36, .73, density * .78 + curl * .22);
                float edge = cloud * (1 - cloud);
                float3 shade = lerp(float3(.008, .014, .028), float3(.028, .049, .07), curl);
                sky = lerp(sky, shade, cloud * (.81 - .29 * disc));
                sky += silver * (edge * (.036 + glow * .31) + glow * .014);

                // The ridge drops away behind the gate. Nearer breaks in the skyline are real trees.
                float ridge = .004 + .06 * MarshFbm(float2(p.x * 10, 7.1))
                    + .014 * MarshNoise(float2(p.x * 86, 21));
                float foothill = .012 + .034 * MarshFbm(float2(p.x * 16 + 3, 2.8));
                float haze = smoothstep(.07, .32, abs(p.x));
                ridge += .036 * haze - .032;
                foothill += .022 * haze - .037;
                sky = lerp(sky, float3(.037, .062, .085) + silver * glow * .024, 1 - smoothstep(ridge, ridge + .002, p.y));
                sky = lerp(sky, float3(.015, .028, .043), 1 - smoothstep(foothill, foothill + .001, p.y));
                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
