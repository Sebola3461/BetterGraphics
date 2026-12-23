// Vidro do retrovisor: emite a imagem da câmera do espelho sem receber luz nem reflexo da cena. Grava no G-buffer porque
// a neblina (AerialFog) lê a profundidade de lá; desenhado só no passe comum, o espelho levaria a neblina do fundo.
Shader "Hidden/BetterGraphics/MirrorSurface"
{
    Properties
    {
        _MainTex ("Imagem do espelho", 2D) = "black" {}
        _Color ("Cor", Color) = (1, 1, 1, 1)
        // Sem uso aqui: existem para o módulo de materiais ler e devolver os valores do shader original.
        [HideInInspector] _Glossiness ("Glossiness", Float) = 0.5
        [HideInInspector] _GlossMapScale ("GlossMapScale", Float) = 1
        [HideInInspector] _Metallic ("Metallic", Float) = 0
        [HideInInspector] _GlossyReflections ("GlossyReflections", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        CGINCLUDE
        #pragma target 3.0
        #include "UnityCG.cginc"

        sampler2D _MainTex;
        float4 _MainTex_ST;
        half4 _Color;

        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half3 normal : TEXCOORD1; };

        v2f vert(appdata_base v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
            o.normal = UnityObjectToWorldNormal(v.normal);
            return o;
        }

        half3 MirrorImage(float2 uv) { return tex2D(_MainTex, uv).rgb * _Color.rgb; }
        ENDCG

        Pass
        {
            Tags { "LightMode" = "Deferred" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma exclude_renderers nomrt
            #pragma multi_compile _ UNITY_HDR_ON

            void frag(v2f i, out half4 diffuse : SV_Target0, out half4 specular : SV_Target1, out half4 normal : SV_Target2, out half4 emission : SV_Target3)
            {
                // Difuso, especular e oclusão em zero: nenhuma luz nem sonda soma sobre a imagem.
                diffuse = 0;
                specular = 0;
                normal = half4(normalize(i.normal) * 0.5 + 0.5, 1);
                emission = half4(MirrorImage(i.uv), 1);
                #ifndef UNITY_HDR_ON
                emission.rgb = exp2(-emission.rgb);
                #endif
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            half4 frag(v2f i) : SV_Target { return half4(MirrorImage(i.uv), 1); }
            ENDCG
        }
    }
    // Só pelo passe ShadowCaster, que é também o que preenche a profundidade no caminho forward.
    Fallback "VertexLit"
}
