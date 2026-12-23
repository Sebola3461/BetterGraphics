// Luz ambiente e profundidade do interior do ônibus (passe deferred, antes dos reflexos):
//  - Calcula a luz que de fato entra pelas janelas (mapa 3D de visibilidade _BG_Vis) e reduz o excesso de
//    rebatimento vindo de baixo no teto, quebra-sol e parte inferior do painel;
//  - Adiciona oclusão métrica de vincos e cantos estreitos (4 cm a 14 cm no espaço do mundo) usando profundidade e
//    normais do G-buffer, com corte de alcance a 22 cm para não criar halo nos pilares contra a rua.
Shader "Hidden/BetterGraphics/Interior"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Blend One One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            sampler2D _CameraGBufferTexture0;
            sampler2D _CameraGBufferTexture2;
            sampler3D _BG_Vis;              // xyz: parte direcional, w: média (visibilidade com peso do cosseno)
            float4x4 _BG_InvVP;              // clip -> mundo (matriz da GPU para render em textura)
            float4x4 _BG_MundoGrade;         // mundo -> coordenadas da grade (0..1 dentro do salão)
            float4x4 _BG_MundoBus;           // mundo -> ônibus (só rotação usada, para a normal)
            float4 _BG_GradeTam;             // tamanho do salão em metros (para o esmaecer nas bordas)
            float4 _BG_GradeMin;             // canto do salão no espaço do ônibus
            float4 _BG_Shell;                // vidros laterais: x esquerdo, x direito, topo
            float4 _BG_ShellEnds;            // carroceria: z da traseira, z da frente, y do teto
            float4 _BG_SHAr, _BG_SHAg, _BG_SHAb, _BG_SHBr, _BG_SHBg, _BG_SHBb, _BG_SHC;
            float4 _BG_Rebate;               // irradiância/π que paredes e teto devolvem (rgb)
            float4 _BG_NightFill;            // irradiância/π de preenchimento à noite (rgb), independente das janelas
            float _BG_Forca;
            float _BG_Cavidade;
            float _BG_Debug;

            struct v2f { float4 pos : SV_POSITION; };

            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                o.pos = float4(vertex.xy, 0.5, 1.0);
                return o;
            }

            float3 Ambiente(float3 n)
            {
                float4 n4 = float4(n, 1.0);
                float3 r;
                r.r = dot(_BG_SHAr, n4); r.g = dot(_BG_SHAg, n4); r.b = dot(_BG_SHAb, n4);
                float4 b = n.xyzz * n.yzzx;
                r.r += dot(_BG_SHBr, b); r.g += dot(_BG_SHBg, b); r.b += dot(_BG_SHBb, b);
                r += _BG_SHC.rgb * (n.x * n.x - n.y * n.y);
                return max(r, 0.0);
            }

            // 1 na carcaça vista por fora (laterais, frente, traseira e teto): ela recebe a luz da rua inteira, sem janela no meio.
            float OuterShell(float3 busPos, float3 busNormal)
            {
                float pastGlass = max(_BG_Shell.x - busPos.x, busPos.x - _BG_Shell.y);
                float outX = busPos.x < (_BG_Shell.x + _BG_Shell.y) * 0.5 ? -busNormal.x : busNormal.x;
                float side = max(smoothstep(0.10, 0.15, pastGlass), step(-0.10, pastGlass) * smoothstep(0.1, 0.4, outX));
                float pastEnd = max(_BG_ShellEnds.x - busPos.z, busPos.z - _BG_ShellEnds.y);
                float outZ = busPos.z < (_BG_ShellEnds.x + _BG_ShellEnds.y) * 0.5 ? -busNormal.z : busNormal.z;
                float ends = smoothstep(-0.9, -0.6, pastEnd) * smoothstep(0.3, 0.7, outZ);
                float roof = smoothstep(0.0, 0.1, busPos.y - max(_BG_Shell.z, _BG_ShellEnds.z - 0.6)) * smoothstep(0.2, 0.6, busNormal.y);
                return max(side, max(ends, roof));
            }

            float3 WorldFromUv(float2 uv, float depth)
            {
                #if UNITY_UV_STARTS_AT_TOP
                    float ny = 1.0 - 2.0 * uv.y;
                #else
                    float ny = 2.0 * uv.y - 1.0;
                #endif
                #if UNITY_REVERSED_Z
                    float nz = depth;
                #else
                    float nz = depth * 2.0 - 1.0;
                #endif
                float4 w = mul(_BG_InvVP, float4(uv.x * 2.0 - 1.0, ny, nz, 1.0));
                return w.xyz / w.w;
            }

            float TapCavity(float2 uv, float3 w0, float3 n0, float maxDist)
            {
                if (any(uv < 0.002) || any(uv > 0.998)) return 0.0;
                float sd = SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0));
                #if UNITY_REVERSED_Z
                    if (sd <= 0.0) return 0.0;
                #else
                    if (sd >= 1.0) return 0.0;
                #endif
                float3 diff = WorldFromUv(uv, sd) - w0;
                float d = length(diff);
                if (d < 1e-4 || d > maxDist) return 0.0;
                float range = 1.0 - smoothstep(maxDist * 0.35, maxDist, d);
                float cosAngle = saturate(dot(diff / d, n0) - 0.10);
                return cosAngle * range;
            }

            float InteriorCavity(float2 pixelPos, float2 uv, float3 w0, float3 n0)
            {
                if (_BG_Cavidade <= 0.01) return 1.0;
                float distCam = length(w0 - _WorldSpaceCameraPos);
                if (distCam > 8.0) return 1.0;

                float pxPerMeter = abs(unity_CameraProjection._m11) * _ScreenParams.y * 0.5 / max(distCam, 0.15);
                float2 texel = _ScreenParams.zw - 1.0;
                float rSmall = clamp(0.035 * pxPerMeter, 1.5, 10.0);
                float rWide = clamp(0.095 * pxPerMeter, 3.0, 20.0);

                float phi = 6.2831853 * frac(52.9829189 * frac(dot(pixelPos, float2(0.06711056, 0.00583715))));
                float sPhi, cPhi;
                sincos(phi, sPhi, cPhi);
                float2 d0 = float2(cPhi, sPhi);
                float2 d1 = float2(-sPhi, cPhi);
                float2 d2 = normalize(d0 + d1);
                float2 d3 = normalize(d0 - d1);

                float occ = 0.0;
                occ += TapCavity(uv + d0 * rSmall * texel, w0, n0, 0.10);
                occ += TapCavity(uv - d0 * rSmall * texel, w0, n0, 0.10);
                occ += TapCavity(uv + d1 * rSmall * texel, w0, n0, 0.10);
                occ += TapCavity(uv - d1 * rSmall * texel, w0, n0, 0.10);
                occ += TapCavity(uv + d2 * rWide * texel, w0, n0, 0.16) * 0.75;
                occ += TapCavity(uv - d2 * rWide * texel, w0, n0, 0.16) * 0.75;
                occ += TapCavity(uv + d3 * rWide * texel, w0, n0, 0.16) * 0.75;
                occ += TapCavity(uv - d3 * rWide * texel, w0, n0, 0.16) * 0.75;

                float fadeDist = 1.0 - smoothstep(5.0, 8.0, distCam);
                return saturate(1.0 - occ * 0.14 * _BG_Cavidade * fadeDist);
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 uv = i.pos.xy * (_ScreenParams.zw - 1.0);
                float d = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv);
                #if UNITY_REVERSED_Z
                    if (d <= 0.0) return 0;
                #else
                    if (d >= 1.0) return 0;
                #endif
                float3 w = WorldFromUv(uv, d);
                float3 g = mul(_BG_MundoGrade, float4(w, 1.0)).xyz;
                if (any(g < 0.0) || any(g > 1.0)) return 0;

                float3 borda = min(g, 1.0 - g) * _BG_GradeTam.xyz / 0.1;
                float fadeBox = saturate(min(borda.x, min(borda.y, borda.z)));
                float peso = fadeBox * _BG_Forca;

                float4 gb0 = tex2D(_CameraGBufferTexture0, uv);
                float3 n = normalize(tex2D(_CameraGBufferTexture2, uv).xyz * 2.0 - 1.0);
                float3 nl = normalize(mul((float3x3)_BG_MundoBus, n));
                peso *= 1.0 - OuterShell(_BG_GradeMin.xyz + g * _BG_GradeTam.xyz, nl);
                if (peso <= 0.0) return 0;
                float4 v = tex3D(_BG_Vis, g);
                float vn = saturate(v.w + dot(v.xyz, nl));
                if (_BG_Debug > 0.5) return float4(vn, vn, vn, 0) * 0.5;

                // Atenuação suave nas faces viradas para baixo sem escurecer o forro do teto.
                float upShade = lerp(0.80, 1.0, saturate(nl.y * 0.5 + 0.55));
                float cavity = lerp(1.0, InteriorCavity(i.pos.xy, uv, w, n), fadeBox);

                float3 fora = Ambiente(n);
                float3 novo = (vn * fora * lerp(0.84, 1.0, saturate(nl.y * 0.5 + 0.55)) + (1.0 - vn) * _BG_Rebate.rgb * upShade) * cavity;
                // À noite a sonda de fora é quase zero e o painel e os bancos iam a preto puro; o preenchimento fica no
                // lugar do brilho dos instrumentos, da cidade pelos vidros e da adaptação do olho.
                novo += _BG_NightFill.rgb * upShade * cavity;
                return float4(gb0.rgb * gb0.a * (novo - fora) * saturate(peso), 0.0);
            }
            ENDCG
        }
    }
}
