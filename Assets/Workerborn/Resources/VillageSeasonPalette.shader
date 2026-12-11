Shader "Hidden/Workerborn/VillageSeasonPalette"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _Palette ("Season color", Color) = (1, 1, 1, 1)
        _Blend ("Season coverage", Range(0, 1)) = 0
        _BrightnessFloor ("Texture brightness floor", Range(0, 1)) = 0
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
            half _Blend, _BrightnessFloor, _GreenOnly;

            half4 frag(v2f_img input) : SV_Target
            {
                half4 original = tex2D(_MainTex, input.uv);
                half lightness = dot(original.rgb, half3(.2126, .7152, .0722));
                half shade = lerp(_BrightnessFloor, 1, saturate(sqrt(lightness)));
                half green = smoothstep(0, .12, original.g - max(original.r, original.b));
                half blend = _Blend * lerp(1, green, _GreenOnly);
                return half4(lerp(original.rgb, _Palette.rgb * shade, blend), original.a);
            }
            ENDCG
        }
    }
}
