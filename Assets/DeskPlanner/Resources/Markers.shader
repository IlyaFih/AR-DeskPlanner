Shader "DeskPlanner/Markers"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 position:SV_POSITION; fixed4 color:COLOR; };
            v2f vert(float4 vertex:POSITION, fixed4 color:COLOR)
            {
                v2f o; o.position=UnityObjectToClipPos(vertex); o.color=color; return o;
            }
            fixed4 frag(v2f input):SV_Target {return input.color;}
            ENDCG
        }
    }
}
