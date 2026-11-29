// Local co-op split screen (SplitScreen.cs): the left player's view (_MainTex) on the left half of the screen and
// the right player's (_TexB) on the right half, with a thin dark divider down the middle. Each texture is a half-width
// view. Used on a RawImage in a screen-space overlay canvas.
Shader "GraveyardShift/SplitComposite"
{
    Properties
    {
        _MainTex ("Left view", 2D) = "black" {}
        _TexB ("Right view", 2D) = "black" {}
        _Line ("Divider half-width (screen widths)", Float) = 0.0015
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Cull Off ZWrite Off ZTest Always Blend Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _TexB;
            float _Line;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 c = i.uv.x < 0.5
                    ? tex2D(_MainTex, float2(i.uv.x * 2.0, i.uv.y))
                    : tex2D(_TexB, float2((i.uv.x - 0.5) * 2.0, i.uv.y));
                if (abs(i.uv.x - 0.5) < _Line)
                {
                    c.rgb = float3(0.02, 0.02, 0.03);
                }
                c.a = 1;
                return c;
            }
            ENDCG
        }
    }
}
