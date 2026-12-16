// Vidro seco dos veículos (troca o "Glass Reflective" do jogo e o véu preto que o mod punha antes dele). Uma lâmina
// fina com duas faces:
//  - reflexo de Fresnel do vidro (F0 0,04 por face, somadas as duas), do céu da sonda do mod (_BG_SkyCube),
//    mais o brilho do sol: de lado o vidro vira espelho, de frente quase só deixa ver;
//  - o resto atravessa com o fumê: janelas laterais escuras (~30%), para-brisa quase claro. Cada objeto de vidro
//    recebe a sua transmissão do mod (_BG_GlassT), decidida pela orientação dele no veículo.
// A mistura é uma só: cor = reflexo + fundo x transmissão (Blend One SrcAlpha).
// Textura do vidro do jogo (_MainTex, com _Color): composta por alfa. Adesivo opaco (letreiro, listras) aparece
// iluminado pelo sol e pelo ambiente; fumê pintado na textura escurece o fundo no lugar do fumê do mod, nunca somado a
// ele. A textura do "Glass Reflective" é exceção: lá o jogo a soma à luz, e o que é escuro nela não cobre o vidro.
Shader "BetterGraphics/VehicleGlass"
{
    Properties
    {
        _Color ("Tom", Color) = (1, 1, 1, 1)
        _MainTex ("Textura do vidro do jogo", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            ZWrite Off Cull Off
            Blend One SrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "UnityStandardUtils.cginc"

            float4 _Color;
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float _BG_GlassT;                // transmissão deste vidro (por objeto)
            float _BG_GlassInsideT;          // transmissão mínima com a câmera dentro do veículo (o fumê quase some)
            float _BG_GlassCamInside;
            float _BG_GlassReflect;          // escala do reflexo (1 = físico)
            float _BG_GlassDebug;            // lab: 1 = só a sonda, sem Fresnel nem fundo
            float _BG_GlassHorizon;          // fração do reflexo que sobra olhando para o horizonte e para baixo
            float _BG_GlassAdditiveTex;      // 1 = textura veio do "Glass Reflective" do jogo, que soma a textura à luz
            // Céu da sonda do mod (linear, HDR): perto do ônibus a sonda da cena é a do mod de ônibus, quase sem reflexo.
            samplerCUBE _BG_SkyCube;
            float _BG_SkyCubeScale;          // cai nas zonas de interior do Enviro (túnel, garagem)

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 n : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.n = UnityObjectToWorldNormal(v.normal);
                o.uv = TRANSFORM_TEX(v.texcoord.xy, _MainTex);
                return o;
            }

            float4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 N = normalize(i.n) * (facing > 0 ? 1.0 : -1.0);
                float3 V = normalize(_WorldSpaceCameraPos - i.world);
                if (dot(N, V) < 0.0) N = -N;
                float NoV = saturate(dot(N, V));
                float F = 0.04 + 0.96 * pow(1.0 - NoV, 5.0);
                float Rpane = min(2.0 * F / (1.0 + F), 0.65);   // duas faces, sem virar chapa opaca do céu em rasante

                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float3 R = reflect(-V, N);
                float3 env = texCUBElod(_BG_SkyCube, float4(R, 0.0)).rgb * _BG_SkyCubeScale;
                // A sonda é só do céu: no reflexo horizontal e para baixo estariam prédios, árvores e rua, bem mais
                // escuros. Sem isso a janela lateral virava um painel cinza do céu e escondia o interior (E3).
                env *= lerp(_BG_GlassHorizon, 1.0, saturate(R.y * 3.0));
                // Comprime picos HDR da sonda do céu e atenua contraluz quando o vidro está de costas para o sol
                // (evita vidro da porta/lateral sombreado ficar pintado com o laranja do pôr do sol atrás do ônibus).
                float envLum = dot(env, float3(0.2126, 0.7152, 0.0722));
                if (envLum > 1.0) env *= (1.0 + log(1.0 + envLum - 1.0) * 0.30) / envLum;
                float backlit = 1.0 - smoothstep(-0.08, 0.25, dot(normalize(i.n), L));
                float sunCone = pow(saturate(dot(R, L)), 2.5);
                env *= lerp(1.0, 0.45, backlit) * lerp(1.0, 0.25, backlit * sunCone) * lerp(1.0, 0.50, backlit * (1.0 - NoV));

                // Brilho do sol no vidro liso (GGX bem fechado).
                float3 H = normalize(L + V);
                float NoH = saturate(dot(N, H)), NoL = saturate(dot(N, L));
                const float a2 = 0.0004;
                float d = NoH * NoH * (a2 - 1.0) + 1.0;
                float sun = a2 / (UNITY_PI * d * d) * 0.25 * NoL;

                float T = _BG_GlassT;
                // De dentro o fumê quase não escurece a vista: o olho está adaptado à rua clara.
                if (_BG_GlassCamInside > 0.5) T = max(T, _BG_GlassInsideT);

                if (_BG_GlassDebug > 0.5) return float4(env, 0.0);
                float3 rgb = (env + _LightColor0.rgb * sun) * Rpane * _BG_GlassReflect;

                // Adesivo opaco cobre e fumê pintado escurece; quando a textura já é mais escura que o fumê do mod, vale a
                // dela e os dois não se somam.
                float4 tex = tex2D(_MainTex, i.uv) * _Color;
                float cover = saturate(tex.a);
                // "Glass Reflective" soma a textura à luz: o fundo escuro de um atlas de adesivos (Torino MOVE) some no jogo.
                if (_BG_GlassAdditiveTex > 0.5) cover *= smoothstep(0.06, 0.25, max(tex.r, max(tex.g, tex.b)));
                float3 texLit = tex.rgb * (_LightColor0.rgb * NoL + ShadeSH9(float4(N, 1.0)));
                rgb = lerp(rgb, texLit, cover);
                float alpha = (1.0 - Rpane) * min(1.0 - cover, T);
                return float4(rgb, alpha);
            }
            ENDCG
        }
    }
}
