using System;
using System.Collections.Generic;
using System.Numerics;

namespace BetterGraphics.Core
{
    // Onde ficam as paredes do salão no espaço do ônibus, medido pelos vidros laterais. A caixa da carroceria não serve:
    // retrovisores e peças salientes a deixam mais larga que a parede.
    public readonly record struct SaloonShell(float Left, float Right, float WindowTop)
    {
        const float SideFacing = 0.8f, MinGlassPerSide = 1f, FarthestFromBody = 0.5f;
        const float UsualWallInset = 0.15f, UsualRoofHeight = 0.5f;

        // triangles: vértices dos vidros, três por triângulo. Há modelo com vidro de um lado só, ou na mesma malha de bancos e
        // lataria: quando a medida não faz sentido, vale a estimativa pela caixa.
        public static SaloonShell Measure(IReadOnlyList<Vector3> triangles, Vector3 bodyMin, Vector3 bodyMax)
        {
            var measured = FromSideGlass(triangles);
            if (measured is { } shell && shell.Left - bodyMin.X < FarthestFromBody && bodyMax.X - shell.Right < FarthestFromBody) return shell;
            return new SaloonShell(bodyMin.X + UsualWallInset, bodyMax.X - UsualWallInset, bodyMax.Y - UsualRoofHeight);
        }

        static SaloonShell? FromSideGlass(IReadOnlyList<Vector3> triangles)
        {
            List<(float Value, float Area)> left = new(), right = new(), tops = new();
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                Vector3 a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                var normal = Vector3.Cross(b - a, c - a);
                float doubleArea = normal.Length();
                if (doubleArea <= 0f || MathF.Abs(normal.X) < SideFacing * doubleArea) continue;
                float x = (a.X + b.X + c.X) / 3f, area = doubleArea / 2f;
                (x < 0f ? left : right).Add((x, area));
                tops.Add((MathF.Max(a.Y, MathF.Max(b.Y, c.Y)), area));
            }
            if (TotalArea(left) < MinGlassPerSide || TotalArea(right) < MinGlassPerSide) return null;
            return new SaloonShell(Percentile(left, 0.5f), Percentile(right, 0.5f), Percentile(tops, 0.9f));
        }

        static float TotalArea(List<(float Value, float Area)> samples)
        {
            float total = 0f;
            foreach (var sample in samples) total += sample.Area;
            return total;
        }

        static float Percentile(List<(float Value, float Area)> samples, float fraction)
        {
            samples.Sort((one, other) => one.Value.CompareTo(other.Value));
            float left = TotalArea(samples) * fraction;
            foreach (var sample in samples)
                if ((left -= sample.Area) <= 0f) return sample.Value;
            return samples[^1].Value;
        }
    }
}
