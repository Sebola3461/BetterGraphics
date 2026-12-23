// Verniz da pintura dos veículos com gotas e escorrimento de água na chuva: segunda camada desenhada por cima da
// lataria ("_ref"), sem trocar o material do veículo (cada mod traz o seu).
//  - No seco: Fresnel do verniz (F0 0,04), reflexo da sonda em caixa, brilho do sol e das luzes locais;
//  - Na chuva (_BG_CoatWetness / _BG_CoatRain): película brilhante sobre o verniz, gotas paradas no teto e filetes
//    escorrendo pelas laterais (empurrados para trás conforme a velocidade do ônibus).
Shader "BetterGraphics/ClearCoat"
{
    Properties
    {
        _BG_CoatSmoothness ("Lisura do verniz", Range(0, 1)) = 0.95
        _BG_CoatStrength ("Força", Range(0, 1)) = 1
        _BG_CoatMirror ("Espelhado (só no modo foto)", Range(0, 1)) = 0
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    #include "Lighting.cginc"
    #include "AutoLight.cginc"
    #include "UnityStandardUtils.cginc"

    float _BG_CoatSmoothness, _BG_CoatStrength, _BG_CoatMirror, _BG_ReflProbeCut;
    float _BG_CoatWetness, _BG_CoatRain, _BG_CoatSpeed, _BG_CoatHasBus;
    float4x4 _BG_WorldToBus;
    sampler2D _BG_ReflShelter;
    float4 _BG_ReflShelterArea;

    struct v2f
    {
        float4 pos : SV_POSITION;
        float3 world : TEXCOORD0;
        float3 n : TEXCOORD1;
        float3 busPos : TEXCOORD4;
        float3 busN : TEXCOORD5;
        UNITY_LIGHTING_COORDS(2, 3)
    };

    v2f vert(appdata_full v)
    {
        v2f o;
        UNITY_INITIALIZE_OUTPUT(v2f, o);
        o.pos = UnityObjectToClipPos(v.vertex);
        o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
        o.n = UnityObjectToWorldNormal(v.normal);
        o.busPos = mul(_BG_WorldToBus, float4(o.world, 1.0)).xyz;
        o.busN = mul((float3x3)_BG_WorldToBus, o.n);
        UNITY_TRANSFER_LIGHTING(o, v.texcoord1);
        return o;
    }

    float Hash21(float2 p)
    {
        p = frac(p * float2(233.34, 851.73));
        p += dot(p, p + 23.45);
        return frac(p.x * p.y);
    }

    float ShelterFactor(float3 worldPos)
    {
        if (_BG_ReflShelterArea.w < 0.5) return 1.0;
        float2 uv = (worldPos.xz - _BG_ReflShelterArea.xy) * _BG_ReflShelterArea.z + 0.5;
        if (any(uv < 0.0) || any(uv > 1.0)) return 1.0;
        float roofY = tex2Dlod(_BG_ReflShelter, float4(uv, 0, 0)).r;
        return saturate((worldPos.y - roofY) / 0.35 + 1.0);
    }

    // Gota esférica simples em célula de "cell" metros; devolve (dx, dy, mask).
    float3 BeadLayer(float2 p, float cell, float density, float seed, float mpp)
    {
        float2 q = p / cell + seed;
        float2 id = floor(q);
        float2 f = frac(q);
        float h1 = Hash21(id);
        float h2 = Hash21(id + 17.3);
        float h3 = Hash21(id + 41.7);
        if (h3 > density) return 0.0;
        float r = lerp(0.14, 0.34, h1 * h1);
        float2 center = 0.5 + (float2(h1, h2) - 0.5) * (1.0 - 2.2 * r);
        float2 d = (f - center) / r;
        float d2 = dot(d, d);
        if (d2 >= 1.0) return 0.0;
        float edge = 1.0 - sqrt(d2);
        float mask = smoothstep(0.0, 0.25, edge) * saturate(r * cell / max(mpp, 1e-6) - 0.5);
        return float3(d.x, d.y, mask);
    }

    // Filetes escorrendo na vertical com cabeça + rastro sinuoso.
    float3 RivuletLayer(float2 p, float cellW, float cellH, float density, float time, float windSlope, float seed, float mpp)
    {
        float2 grid = float2(cellW, cellH);
        float2 q = p / grid + seed;
        float2 id = floor(q);
        float2 f = frac(q);
        float h1 = Hash21(id + 3.1);
        float h2 = Hash21(id + 19.7);
        float h3 = Hash21(id + 61.3);
        if (h3 > density) return 0.0;

        float phase = frac(time * lerp(0.28, 0.55, h1) + h2);
        float yHead = 1.15 - phase * 1.3;
        float xTrack = 0.5 + (h1 - 0.5) * 0.45 + sin(f.y * 8.0 + h2 * 6.283) * 0.08 + windSlope * (yHead - f.y) * 0.25;

        float dx = (f.x - xTrack) * (cellW / 0.0045);
        float dy = (f.y - yHead) * (cellH / 0.0065);
        float2 hd = float2(dx, dy * 0.8);
        float hd2 = dot(hd, hd);
        float3 res = 0.0;
        if (hd2 < 1.0)
        {
            float e = 1.0 - sqrt(hd2);
            float m = smoothstep(0.0, 0.3, e);
            res = float3(hd.x * 1.15, hd.y * 1.15, m);
        }

        // Rastro fino acima da cabeça que seca gradualmente.
        if (f.y > yHead && f.y < yHead + 0.65)
        {
            float tTail = 1.0 - saturate((f.y - yHead) / 0.65);
            float wTail = lerp(0.18, 0.55, tTail);
            float tx = dx / max(wTail, 0.1);
            if (abs(tx) < 1.0)
            {
                float tm = (1.0 - abs(tx)) * tTail * 0.65;
                if (tm > res.z)
                    res = float3(tx * 0.65, -0.1, tm);
            }
        }
        res.z *= saturate(0.0045 / max(mpp, 1e-6) - 0.4);
        return res;
    }

    void ComputeBodyWater(v2f i, float3 N, out float3 outN, out float smoothness, out float coatStrength, out float dropMask)
    {
        outN = N;
        smoothness = _BG_CoatSmoothness;
        coatStrength = _BG_CoatStrength;
        dropMask = 0.0;

        float wet = saturate(_BG_CoatWetness);
        float rain = saturate(_BG_CoatRain);
        if (wet <= 0.005 && rain <= 0.005) return;

        float shelter = lerp(0.45, 1.0, ShelterFactor(i.world));
        float upExpose = saturate(N.y * 0.5 + 0.72);
        float activeWet = saturate(max(wet, rain * 0.7)) * upExpose * lerp(0.7, 1.0, shelter);
        if (activeWet <= 0.005) return;

        bool hasBus = _BG_CoatHasBus > 0.5;
        float3 localPos = hasBus ? i.busPos : i.world;
        float3 localN = normalize(hasBus ? i.busN : N);
        float mpp = max(length(ddx(i.world)), length(ddy(i.world)));

        float topMask = smoothstep(0.42, 0.82, localN.y);
        float sideMask = (1.0 - topMask) * upExpose;

        float3 worldSlope = 0.0;
        float maskSum = 0.0;

        if (topMask > 0.02)
        {
            float3 uTop = float3(1.0, 0.0, 0.0);
            float3 vTop = float3(0.0, 0.0, 1.0);
            float dens = activeWet * 0.75;
            float3 b1 = BeadLayer(localPos.xz, 0.022, dens, 1.3, mpp);
            float3 b2 = BeadLayer(localPos.xz, 0.036, dens * 0.65, 7.1, mpp);
            float3 b = b1.z >= b2.z ? b1 : b2;
            if (b.z > 0.001)
            {
                float3 tw = hasBus ? mul(transpose((float3x3)_BG_WorldToBus), uTop) : uTop;
                float3 bw = hasBus ? mul(transpose((float3x3)_BG_WorldToBus), vTop) : vTop;
                tw = normalize(tw - N * dot(tw, N) + 1e-5);
                bw = normalize(bw - N * dot(bw, N) + 1e-5);
                worldSlope += (b.x * tw + b.y * bw) * topMask * b.z;
                maskSum = max(maskSum, b.z * topMask);
            }
        }

        if (sideMask > 0.02)
        {
            bool sideWall = abs(localN.x) >= abs(localN.z);
            float3 uSide = sideWall ? float3(0.0, 0.0, 1.0) : float3(1.0, 0.0, 0.0);
            float3 vSide = float3(0.0, 1.0, 0.0);
            float2 uvWall = sideWall ? localPos.zy : localPos.xy;
            float windSlope = sideWall ? clamp(-_BG_CoatSpeed * 0.075, -1.6, 1.6) : 0.0;
            float t = _Time.y;
            float rivDens = saturate(rain * 0.85 + wet * 0.35) * shelter;

            float3 r1 = RivuletLayer(uvWall, 0.036, 0.24, rivDens * 0.75, t, windSlope, 2.7, mpp);
            float3 r2 = RivuletLayer(uvWall, 0.055, 0.31, rivDens * 0.5, t * 0.85, windSlope, 9.4, mpp);
            float3 sb = BeadLayer(uvWall, 0.017, activeWet * 0.65, 4.1, mpp);

            float3 best = r1.z >= r2.z ? r1 : r2;
            if (sb.z > best.z) best = sb;
            if (best.z > 0.001)
            {
                float3 tw = hasBus ? mul(transpose((float3x3)_BG_WorldToBus), uSide) : uSide;
                float3 bw = hasBus ? mul(transpose((float3x3)_BG_WorldToBus), vSide) : vSide;
                tw = normalize(tw - N * dot(tw, N) + 1e-5);
                bw = normalize(bw - N * dot(bw, N) + 1e-5);
                worldSlope += (best.x * tw + best.y * bw) * sideMask * best.z;
                maskSum = max(maskSum, best.z * sideMask);
            }
        }

        if (maskSum > 0.001)
            outN = normalize(N - worldSlope * 0.38);

        dropMask = saturate(maskSum);
        smoothness = lerp(_BG_CoatSmoothness, 0.975, saturate(activeWet * 0.75 + dropMask * 0.95));
        coatStrength = lerp(_BG_CoatStrength, min(1.0, _BG_CoatStrength * 1.15 + 0.12), activeWet * 0.65 + dropMask * 0.35);
    }

    float RoughnessFor(float coatSmoothness)
    {
        float r = 1.0 - coatSmoothness;
        // Piso no GGX: com o verniz liso demais o sol vira um ponto que pisca a cada quadro do TAA.
        return max(r * r, 0.02);
    }

    // Brilho de uma luz no verniz (GGX + Smith), na convenção da Unity (x pi, a difusa não divide por pi).
    float CoatSpecular(float3 N, float3 V, float3 L, float coatSmoothness)
    {
        float3 H = normalize(L + V);
        float NoL = saturate(dot(N, L)), NoV = saturate(dot(N, V)) + 1e-4;
        float NoH = saturate(dot(N, H)), LoH = saturate(dot(L, H));
        float a = RoughnessFor(coatSmoothness), a2 = a * a;
        float d = NoH * NoH * (a2 - 1.0) + 1.0;
        float D = a2 / (UNITY_PI * d * d);
        float vis = 0.5 / (NoL * (NoV * (1.0 - a) + a) + NoV * (NoL * (1.0 - a) + a) + 1e-5);
        float F = 0.04 + 0.96 * pow(1.0 - LoH, 5.0);
        return D * vis * F * NoL * UNITY_PI;
    }
    ENDCG

    SubShader
    {
        Tags { "Queue" = "Geometry+10" "RenderType" = "Opaque" "IgnoreProjector" = "True" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            ZWrite Off
            Offset -1, -1
            Blend One OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma target 3.5

            float4 frag(v2f i) : SV_Target
            {
                float3 rawN = normalize(i.n);
                float3 N;
                float coatSmooth, k, dropMask;
                ComputeBodyWater(i, rawN, N, coatSmooth, k, dropMask);
                k = max(k, _BG_CoatMirror);

                float3 V = normalize(_WorldSpaceCameraPos - i.world);
                float NoV = saturate(dot(N, V));
                float pr = 1.0 - coatSmooth;
                // Fresnel com rugosidade: o verniz gasto não vira espelho total no ângulo rasante; na gota dá borda nítida.
                // Espelhado passa do que um verniz reflete, e aí a sombra não pode mais abafar o reflexo.
                float f0 = lerp(lerp(0.04, 0.09, dropMask), 0.6, _BG_CoatMirror);
                float F = f0 + (max(1.0 - pr, f0) - f0) * pow(1.0 - NoV, 5.0);

                float3 dir = reflect(-V, N);
                if (unity_SpecCube0_ProbePosition.w > 0.0)
                    dir = BoxProjectedCubemapDirection(dir, i.world, unity_SpecCube0_ProbePosition, unity_SpecCube0_BoxMin, unity_SpecCube0_BoxMax);
                float mip = pr * (1.7 - 0.7 * pr) * UNITY_SPECCUBE_LOD_STEPS;
                float3 env = DecodeHDR(UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, dir, mip), unity_SpecCube0_HDR);
                env /= 1.0 - _BG_ReflProbeCut * _BG_CoatMirror;

                UNITY_LIGHT_ATTENUATION(atten, i, i.world);
                float3 L = normalize(_WorldSpaceLightPos0.xyz);
                float NoL = saturate(dot(N, L));
                // Sonda sem sombra captura céu/sol HDR atrás do ônibus: em sombra ou de costas para o sol, o reflexo
                // voltado para a direção do sol está ocluído e não pode pintar peças escuras com a cor do céu.
                float litFactor = saturate(atten * smoothstep(0.0, 0.25, NoL));
                float sunCone = pow(saturate(dot(normalize(dir), L)), 2.5);
                float envLum = dot(env, float3(0.2126, 0.7152, 0.0722));
                if (envLum > 1.0) env *= (1.0 + log(1.0 + envLum - 1.0) * 0.30) / envLum;
                float open = max(litFactor, _BG_CoatMirror);
                env *= lerp(0.18, 1.0, open) * lerp(1.0 - 0.85 * sunCone, 1.0, open);
                F *= lerp(0.45 + 0.55 * NoV, 1.0, open);

                float3 sun = _LightColor0.rgb * CoatSpecular(N, V, L, coatSmooth) * atten;

                return float4((env * F + sun) * k, F * k);
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode" = "ForwardAdd" }
            ZWrite Off
            Offset -1, -1
            Blend One One

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdadd_fullshadows
            #pragma target 3.5

            float4 frag(v2f i) : SV_Target
            {
                float3 rawN = normalize(i.n);
                float3 N;
                float coatSmooth, k, dropMask;
                ComputeBodyWater(i, rawN, N, coatSmooth, k, dropMask);
                k = max(k, _BG_CoatMirror);

                float3 V = normalize(_WorldSpaceCameraPos - i.world);
                float3 L = normalize(UnityWorldSpaceLightDir(i.world));
                UNITY_LIGHT_ATTENUATION(atten, i, i.world);
                return float4(_LightColor0.rgb * CoatSpecular(N, V, L, coatSmooth) * atten * k, 0.0);
            }
            ENDCG
        }
    }
}
