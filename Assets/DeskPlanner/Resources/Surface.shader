Shader "DeskPlanner/Surface"
{
    Properties
    {
        _Wood ("Wood (sRGB)", Vector) = (0.87, 0.675, 0.463, 1)
        _Room ("Studio", Float) = 0
        _Conflict ("Intersection", Range(0,1)) = 0
        _DesktopModel ("PC model", Float) = 0
        [NoScaleOffset] _Desktop ("Repka OS wallpaper", 2D) = "black" {}
        [NoScaleOffset] _DesktopLabels ("Monitor labels", 2D) = "black" {}
        [HideInInspector] _Src ("Source blend", Float) = 1
        [HideInInspector] _Dst ("Destination blend", Float) = 0
        [HideInInspector] _Depth ("Write depth", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite [_Depth]
            Blend [_Src] [_Dst]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _Wood;
            float _Room, _Conflict;
            float _DesktopModel;
            sampler2D _Desktop, _DesktopLabels;
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float3 uv : TEXCOORD0; // xy = local face coordinates, z = surface kind
                fixed4 color : COLOR;
            };
            struct Interpolants
            {
                float4 vertex : SV_POSITION;
                float3 uv : TEXCOORD0;
                float3 local : TEXCOORD1;
                half3 normal : TEXCOORD2;
                fixed3 baseColor : COLOR0;
            };

            Interpolants vert(Input v)
            {
                Interpolants o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.local = v.vertex.xyz;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.uv = v.uv;
                o.baseColor = v.color.rgb;
                return o;
            }

            // Original vector landscape. UV coordinates keep the sun round for every monitor.
            float3 landscape(float2 q)
            {
                float3 sky = lerp(float3(1,.796,.60), float3(.44,.77,.79), q.y);
                float r = length((q - float2(.715,.653)) * float2(1.77,1));
                float3 c = lerp(sky, float3(1,.98,.83), 1 - smoothstep(.138,.143,r));
                float a = .51 + .116*sin(q.x*5+.6) + .065*cos(q.x*11+2);
                float b = .36 + .108*cos(q.x*5+1.8) + .026*sin(q.x*14);
                float d = .20 + .105*sin(q.x*5+.49);
                c = lerp(c,float3(.40,.69,.66),smoothstep(-.003,.003,a-q.y));
                c = lerp(c,float3(.115,.47,.49),smoothstep(-.003,.003,b-q.y));
                c = lerp(c,float3(.047,.255,.292),smoothstep(-.003,.003,d-q.y));
                return lerp(c,float3(.035,.16,.22),smoothstep(-.003,.003,.085-.081*sin(q.x*4+.55)-q.y));
            }

            fixed4 frag(Interpolants i) : SV_Target
            {
                float3 p = i.local;
                float k = i.uv.z;
                float3 n = normalize(i.normal);
                float lambert = saturate(dot(n,normalize(float3(-.6,.98,-.44))));
                float3 c = i.baseColor;
                float alpha = 1;
                if (k > 5.5)
                {
                    float2 r = abs(2*i.uv.xy-1);
                    alpha = .31*(1-smoothstep(.48,1,max(r.x,r.y)));
                    c = float3(.016,.039,.048);
                }
                else if (k > 4.5)
                {
                    if (_DesktopModel < .5) c = landscape(i.uv.xy);
                    else
                    {
                        // Pi 5 occupies the upper half of the label atlas, Mini-ITX the lower.
                        float2 labelUV = float2(i.uv.x, i.uv.y*.5 + (_DesktopModel < 1.5 ? .5 : 0));
                        fixed4 label = tex2D(_DesktopLabels, labelUV);
                        c = lerp(tex2D(_Desktop, i.uv.xy).rgb, label.rgb, label.a);
                        #ifndef UNITY_COLORSPACE_GAMMA
                        c = LinearToGammaSpace(c);
                        #endif
                    }
                }
                else if (k > 3.5) c = float3(.28,.92,.79);
                else if (_Room > .5)
                {
                    float daylight = 1-smoothstep(.42,2,length((p.xy-float2(-1,.34))*float2(.65,1)));
                    c *= .88+.09*n.y+.1*lambert+daylight*.10;
                    if (p.y < -.743) c *= .79+.21*smoothstep(.55,1.22,length((p.xz-float2(.14,.07))*float2(1.05,1.65)));
                }
                else
                {
                    if (k > .5)
                    {
                        float g = sin(-p.z*515+sin(p.x*10)*1.35+sin(.3-p.z*81)*2);
                        c = _Wood.rgb*(1+g*.015)*(k<1.5 ? 1 : (k<2.5 ? .92 : .78));
                    }
                    c = c*(.74+.12*n.y+.31*lambert)+float3(.012,.017,.024)*(1-lambert);
                }
                c = lerp(c,float3(1,.12,.02),.3*saturate(_Conflict));
                #ifndef UNITY_COLORSPACE_GAMMA
                c = GammaToLinearSpace(saturate(c));
                #endif
                return fixed4(c,alpha);
            }
            ENDCG
        }
    }
}
