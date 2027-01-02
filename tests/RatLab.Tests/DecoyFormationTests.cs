using System;
using System.Linq;
using System.Numerics;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class DecoyFormationTests
{
    private static Vector2 Facing(float yaw)
    {
        double angle = yaw * Math.PI / 180;
        return new Vector2((float)Math.Sin(angle), (float)Math.Cos(angle));
    }

    private static Vector2 Point((float X, float Z) value) => new(value.X, value.Z);

    [Theory]
    [InlineData(0, false)]
    [InlineData(90, true)]
    [InlineData(-142, false)]
    [InlineData(179.97f, true)]
    public void CasterAndFiveDecoysAlternateTurnDirectionsAroundAHexagon(float yaw, bool bowl)
    {
        Assert.Equal(5, DecoyFormation.Count);
        // 正六边形的边长等于半径。相邻碗心仍隔两个原碗外径。
        float radius = bowl ? 2 * .21511815f : .30f;
        var origin = new Vector2(-2.13f, .19f);
        var center = origin - radius * Facing(yaw);
        var moved = origin + .78f * Facing(yaw) + .26f * Facing(yaw + 90);
        var turned = Facing(yaw + 67);
        for (int i = 0; i < DecoyFormation.Count; i++)
        {
            var route = new DecoyFormation(origin.X, origin.Y, yaw, i, bowl);
            bool mirrored = i is 0 or 2 or 4;
            Assert.Equal(mirrored, route.IsMirror);
            float sign = mirrored ? -1 : 1;
            float heading = yaw + 60 * (i + 1);
            var born = Point(route.Position(origin.X, origin.Y));
            var next = Point(route.Position(moved.X, moved.Y));
            var expected = .78f * Facing(heading) + sign * .26f * Facing(heading + 90);
            Assert.True(Vector2.Distance(center + radius * Facing(heading), born) < .00001f);
            Assert.True(Vector2.Distance(expected, next - born) < .00001f);
            Assert.True(Vector2.Distance(Facing(heading + sign * 67), Point(route.Direction(turned.X, turned.Y))) < .00001f);
            var late = new DecoyFormation(origin.X, origin.Y, yaw, i, bowl);
            Assert.Equal(next, Point(late.Position(moved.X, moved.Y)));
        }
    }

    [Theory]
    [InlineData(17, false)]
    [InlineData(-81, true)]
    public void EitherSidestepMakesAllThreePairsCrossAtOnce(float yaw, bool bowl)
    {
        var routes = Enumerable.Range(0, DecoyFormation.Count)
            .Select(i => new DecoyFormation(0, 0, yaw, i, bowl)).ToArray();
        Vector2 Position(int slot, Vector2 p) => slot == 0 ? p : Point(routes[slot - 1].Position(p.X, p.Y));
        float radius = DecoyFormation.RadiusFor(bowl);
        var right = Facing(yaw + 90);
        foreach (int sign in new[] { -1, 1 })
        {
            // 真身占 0 号位。向左或向右走到相邻两点的中垂线时，另外两对也应同时相遇。
            var meet = sign * radius * (float)Math.Tan(Math.PI / 6) * right;
            var step = sign * radius * right;
            for (int slot = 0; slot < 6; slot += 2)
            {
                int neighbour = (slot + sign + 6) % 6;
                Vector2 Gap(Vector2 p) => Position(neighbour, p) - Position(slot, p);
                Assert.True(Gap(meet).Length() < .00001f);
                Assert.True(Vector2.Dot(Gap(Vector2.Zero), Gap(step)) < 0);
            }
        }
    }
}
