using System.Collections.Generic;
using System.Numerics;
using BetterGraphics.Core;
using Xunit;

namespace BetterGraphics.Tests
{
    public class SaloonShellTests
    {
        static void AddQuad(List<Vector3> triangles, Vector3 corner, Vector3 one, Vector3 other)
        {
            triangles.AddRange(new[] { corner, corner + one, corner + one + other });
            triangles.AddRange(new[] { corner, corner + one + other, corner + other });
        }

        static void AddSideWindow(List<Vector3> triangles, float x, float length) =>
            AddQuad(triangles, new Vector3(x, 1.5f, -length / 2f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, length));

        static readonly Vector3 BodyMin = new(-1.5f, 0f, -6f), BodyMax = new(1.5f, 3.2f, 6f);
        static readonly SaloonShell Estimate = new(BodyMin.X + 0.15f, BodyMax.X - 0.15f, BodyMax.Y - 0.5f);

        static SaloonShell Measure(IReadOnlyList<Vector3> glass) => SaloonShell.Measure(glass, BodyMin, BodyMax);

        [Fact]
        public void Walls_follow_the_side_windows()
        {
            var glass = new List<Vector3>();
            AddSideWindow(glass, -1.25f, 8f);
            AddSideWindow(glass, 1.2f, 8f);
            Assert.Equal(new SaloonShell(-1.25f, 1.2f, 2.5f), Measure(glass));
        }

        [Fact]
        public void Windshield_and_small_inner_glass_do_not_move_the_walls()
        {
            var glass = new List<Vector3>();
            AddSideWindow(glass, -1.25f, 8f);
            AddSideWindow(glass, 1.25f, 8f);
            AddSideWindow(glass, -0.3f, 1f);
            AddQuad(glass, new Vector3(-1.1f, 1f, 6f), new Vector3(2.2f, 0f, 0f), new Vector3(0f, 2.4f, 0f));
            Assert.Equal(new SaloonShell(-1.25f, 1.25f, 2.5f), Measure(glass));
        }

        [Fact]
        public void Without_windows_on_both_sides_the_body_box_is_used()
        {
            var glass = new List<Vector3>();
            Assert.Equal(Estimate, Measure(glass));
            AddSideWindow(glass, -1.25f, 8f);
            AddSideWindow(glass, 1.25f, 0.5f);
            Assert.Equal(Estimate, Measure(glass));
        }

        [Theory]
        [InlineData(-0.4f, 1.25f)]
        [InlineData(-1.25f, 0.4f)]
        public void Seats_in_the_glass_mesh_do_not_become_walls(float left, float right)
        {
            var glass = new List<Vector3>();
            AddSideWindow(glass, left, 8f);
            AddSideWindow(glass, right, 8f);
            Assert.Equal(Estimate, Measure(glass));
        }

        [Fact]
        public void Degenerate_triangles_are_ignored() =>
            Assert.Equal(Estimate, Measure(new[] { Vector3.One, Vector3.One, Vector3.One, Vector3.Zero }));
    }
}
