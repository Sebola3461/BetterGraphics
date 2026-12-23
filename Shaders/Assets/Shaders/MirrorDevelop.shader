// Revela a imagem HDR de um retrovisor para a tela: exposição medida na própria imagem e a mesma LUT do pós
// (ToneCurve). Serve ao espelho virtual do HUD, que é desenhado por cima da cena e não passa pelo pós-processamento.
Shader "Hidden/BetterGraphics/MirrorDevelop"
{
    Properties { _MainTex ("Imagem do espelho", 2D) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler3D _BG_ToneLut;
            float4 _BG_ToneMetering; // x e y = percentis de luminância que entram na medição
            float4 _BG_ToneExposure; // x = compensação linear, y e z = faixa de luminância medida, w = 1 com o pós do mod ativo

            #define BG_LUMA float3(0.2126, 0.7152, 0.0722)
            #define METER_GRID 10u
            #define METER_SAMPLES 100u
            #define LUT_SIZE 32.0

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; nointerpolation float exposure : TEXCOORD1; };

            // Mesma faixa de percentis que a adaptação da câmera usa na rua (PostVolume.SetMetering): asfalto e lataria
            // escuros não abrem a exposição e o disco do sol não a fecha.
            float MeterExposure()
            {
                float luminance[METER_SAMPLES];
                [loop] for (uint i = 0; i < METER_SAMPLES; i++)
                {
                    float2 uv = (float2(i % METER_GRID, i / METER_GRID) + 0.5) / METER_GRID;
                    luminance[i] = dot(tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb, BG_LUMA);
                }
                float sum = 0.0, used = 0.0;
                [loop] for (uint s = 0; s < METER_SAMPLES; s++)
                {
                    float darker = 0.0;
                    [loop] for (uint other = 0; other < METER_SAMPLES; other++) 
                        darker += luminance[other] < luminance[s] || (luminance[other] == luminance[s] && other < s);
                    float percentile = darker / METER_SAMPLES;
                    float inside = percentile >= _BG_ToneMetering.x && percentile < _BG_ToneMetering.y;
                    sum += luminance[s] * inside;
                    used += inside;
                }
                return _BG_ToneExposure.x / clamp(sum / max(used, 1.0), _BG_ToneExposure.y, _BG_ToneExposure.z);
            }

            v2f vert(appdata_img v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord;
                o.exposure = _BG_ToneExposure.w > 0.5 ? MeterExposure() : 1.0;
                return o;
            }

            // LogC da ALEXA com as constantes do ToneCurve, que é como a LUT foi gerada.
            float3 LinearToLogC(float3 x) { return 0.244161 * log10(5.555556 * max(x, 0.0) + 0.047996) + 0.386036; }

            float4 frag(v2f i) : SV_Target
            {
                float3 color = tex2D(_MainTex, i.uv).rgb * i.exposure;
                if (_BG_ToneExposure.w < 0.5) return float4(saturate(color), 1.0);
                float3 uvw = saturate(LinearToLogC(color)) * ((LUT_SIZE - 1.0) / LUT_SIZE) + 0.5 / LUT_SIZE;
                return float4(tex3D(_BG_ToneLut, uvw).rgb, 1.0);
            }
            ENDCG
        }
    }
}
