Shader "Hidden/Workerborn/VillageSeasonPalette"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _Palette ("Season color", Color) = (1, 1, 1, 1)
        _Blend ("Season coverage", Range(0, 1)) = 0
        _BrightnessFloor ("Texture brightness floor", Range(0, 1)) = 0
        _SnowGround ("Wind-sculpted snow", Float) = 0
        _GreenOnly ("Protect bark tones", Float) = 0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            half4 _Palette;
            half _Blend, _BrightnessFloor, _GreenOnly, _SnowGround;

            half4 frag(v2f_img input) : SV_Target
            {
                half4 original = tex2D(_MainTex, input.uv);
                half lightness = dot(original.rgb, half3(.2126, .7152, .0722));
                half shade = lerp(_BrightnessFloor, 1, saturate(sqrt(lightness)));
                half green = smoothstep(0, .12, original.g - max(original.r, original.b));
                half blend = _Blend * lerp(1, green, _GreenOnly);
                half3 seasonal = _Palette.rgb * shade;
                if (_SnowGround > .5)
                {
                    // Integer frequencies tile with every terrain layer. This runs only
                    // when baking the winter palette, never in the terrain's frame pass.
                    float2 uv = input.uv * 6.2831853;
                    float sweep = uv.x - 3.0 * uv.y + .75 * sin(2.0 * uv.x + uv.y);
                    half drift = .56 * sin(sweep) + .29 * sin(2.0 * sweep + uv.x)
                        + .15 * sin(5.0 * sweep - uv.y);
                    half lee = saturate(.5 - .5 * drift);
                    seasonal *= lerp(half3(1.04, 1.03, 1.01), half3(.85, .91, .99), lee);
                    blend = lerp(blend, 1, .35 * blend);
                }
                return half4(lerp(original.rgb, seasonal, blend), original.a);
            }
            ENDCG
        }
    }
}
