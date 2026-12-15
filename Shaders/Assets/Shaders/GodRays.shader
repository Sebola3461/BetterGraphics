// Contraluz em espaço de tela, rodando em AfterForwardAlpha (depois dos vidros transparentes e antes do PPv2), no lugar
// do dirVolumeLighting do Enviro, que clareava peças do ônibus de costas para o sol:
//  - feixes: só o céu visível atrás das nuvens, árvores, prédios e teto do ônibus emite, borrado em direção ao sol;
//  - brilho: espalhamento Mie do ar entre a câmera e o fundo, que cresce com a distância. Os dois somem nos primeiros
//    metros, então a lataria, os frisos pretos e os pneus em contraluz ficam com a luz que já tinham.
//  0: máscara de emissão (meia resolução)  1: marcha radial até o sol (meia resolução)  2: soma na cena
Shader "Hidden/BetterGraphics/GodRays"
{
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Atmosphere.cginc"

    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
    sampler2D _BG_GR_Source;
    sampler2D _BG_GR_Mask;
    sampler2D _BG_GR_Shafts;
    float4x4 _BG_GR_InvViewProj;
    float4 _BG_GR_SunPos;      // xy = viewport do sol (0..1, y = 0 embaixo, a mesma convenção da uv abaixo)
    float4 _BG_GR_Params;      // x = intensidade dos feixes, y = intensidade do brilho, z = aspect ratio, w = limiar de céu
    float4 _BG_GR_Color;       // rgb = cor dos feixes (sol na cena)
    float4 _BG_GR_GlowColor;   // rgb = cor do sol atravessando o ar (dourado com sol baixo), já com a escala do céu
    float4 _BG_GR_Distance;    // x = distância (m) em que o ar acende 63% do brilho, y/z = início/fim do corte perto

    #define BG_LUMA float3(0.2126, 0.7152, 0.0722)

    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

    // Mesma uv do AerialFog (validada no jogo): não depende do tamanho do alvo, que aqui é meia resolução nos passes 0 e 1.
    v2f vert(appdata_base v)
    {
        v2f o;
        o.pos = float4(v.vertex.xy, 0.5, 1.0);
        o.uv = v.vertex.xy * 0.5 + 0.5;
        #if UNITY_UV_STARTS_AT_TOP
            o.uv.y = 1.0 - o.uv.y;
        #endif
        return o;
    }

    bool IsSkyDepth(float raw)
    {
        #if UNITY_REVERSED_Z
            return raw <= 1e-5;
        #else
            return raw >= 1.0 - 1e-5;
        #endif
    }

    float Ign(float2 pixelPos)
    {
        return frac(52.9829189 * frac(dot(pixelPos, float2(0.06711056, 0.00583715))));
    }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        Pass // 0: máscara de emissão (só céu claro / frestas entre nuvens e folhas)
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            float4 frag(v2f i) : SV_Target
            {
                float raw = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv);
                if (!IsSkyDepth(raw)) return 0;

                float2 d = (i.uv - _BG_GR_SunPos.xy) * float2(_BG_GR_Params.z, 1.0);
                float dist = length(d);
                if (dist > 0.95) return 0;

                float3 col = tex2D(_BG_GR_Source, i.uv).rgb;
                float lum = dot(col, BG_LUMA);
                if (lum <= 0.05) return 0;
                // Comprime o pico do disco solar para não virar mancha estourada.
                if (lum > 2.2) col *= (2.2 + log(1.0 + lum - 2.2) * 0.45) / lum;

                float bright = smoothstep(_BG_GR_Params.w, _BG_GR_Params.w + 0.95, lum);
                float radial = exp(-dist * 2.1) * smoothstep(0.95, 0.05, dist);
                return float4(col * bright * radial, 1.0);
            }
            ENDCG
        }

        Pass // 1: marcha radial em direção ao sol, com dithering IGN contra faixas
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            float4 frag(v2f i) : SV_Target
            {
                const int SAMPLES = 44;
                float2 toSun = i.uv - _BG_GR_SunPos.xy;
                // Limita o comprimento da busca para manter os feixes nítidos perto das bordas da tela.
                float len = length(toSun * float2(_BG_GR_Params.z, 1.0));
                float scale = len > 0.85 ? (0.85 / len) : 1.0;
                float2 stepUv = (toSun * scale) * (0.90 / SAMPLES);

                float2 sampleUv = i.uv - stepUv * Ign(i.pos.xy);
                float3 acc = 0;
                float weight = 1.0;
                const float decay = 0.948;

                [loop] for (int k = 0; k < SAMPLES; k++)
                {
                    if (all(sampleUv >= 0.0) && all(sampleUv <= 1.0))
                        acc += tex2Dlod(_BG_GR_Mask, float4(sampleUv, 0.0, 0.0)).rgb * weight;
                    sampleUv -= stepUv;
                    weight *= decay;
                }

                acc /= (SAMPLES * 0.34);
                acc = lerp(acc, dot(acc, BG_LUMA) * _BG_GR_Color.rgb, 0.35);
                return float4(acc * _BG_GR_Params.x, 1.0);
            }
            ENDCG
        }

        Pass // 2: soma aditiva na cena HDR
        {
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5

            float4 frag(v2f i) : SV_Target
            {
                float raw = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, i.uv);
                bool sky = IsSkyDepth(raw);

                float2 ndc = i.uv * 2.0 - 1.0;
                #if UNITY_UV_STARTS_AT_TOP
                    ndc.y = -ndc.y;
                #endif
                float4 w = mul(_BG_GR_InvViewProj, float4(ndc, raw, 1.0));
                float3 toP = w.xyz / w.w - _WorldSpaceCameraPos;
                float dist = sky ? 1e5 : length(toP);
                float3 dir = toP / max(length(toP), 1e-4);

                // Os primeiros metros não recebem nada: é ali que estão a lataria e os pneus vistos de fora.
                float nearCut = smoothstep(_BG_GR_Distance.y, _BG_GR_Distance.z, dist);
                float air = (1.0 - exp(-dist / _BG_GR_Distance.x)) * nearCut;

                float3 shafts = tex2D(_BG_GR_Shafts, i.uv).rgb * nearCut;
                float3 glow = _BG_GR_GlowColor.rgb * BGMiePhase(dot(dir, normalize(_BG_AtmSunDir)), _BG_AtmMieG) * air * _BG_GR_Params.y;

                float3 add = shafts + glow;
                float lum = dot(add, BG_LUMA);
                if (lum <= 1e-4) return 0;
                if (lum > 1.1) add *= (1.1 + log(1.0 + lum - 1.1) * 0.35) / lum;
                return float4(add, 0.0);
            }
            ENDCG
        }
    }
}
