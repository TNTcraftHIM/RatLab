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
    [InlineData(0, 8, 2)]
    [InlineData(90, 8.125, 3)]
    [InlineData(-142, 8, 2)]
    [InlineData(179.97f, 8.125, 3)]
    public void OneOfEachPairMirrorsTheSameMovementAndTurn(float yaw, double start, int middle)
    {
        Assert.Equal(6, DecoyFormation.Count);
        var origin = new Vector2(-2.13f, .19f);
        var center = origin - .30f * Facing(yaw);
        var moved = origin + .78f * Facing(yaw) + .26f * Facing(yaw + 90);
        var turned = Facing(yaw + 67);
        for (int i = 0; i < 6; i++)
        {
            var route = new DecoyFormation(origin.X, origin.Y, yaw, start, i);
            bool mirrored = i is 0 or 5 || i == middle;
            Assert.Equal(mirrored, route.IsMirror);
            float sign = mirrored ? -1 : 1;
            float heading = yaw + 360f * (i + 1) / 7;
            var born = Point(route.Position(origin.X, origin.Y));
            var next = Point(route.Position(moved.X, moved.Y));
            var expected = .78f * Facing(heading) + sign * .26f * Facing(heading + 90);
            Assert.True(Vector2.Distance(center + .30f * Facing(heading), born) < .00001f);
            Assert.True(Vector2.Distance(expected, next - born) < .00001f);
            Assert.True(Vector2.Distance(Facing(heading + sign * 67), Point(route.Direction(turned.X, turned.Y))) < .00001f);
            var late = new DecoyFormation(origin.X, origin.Y, yaw, start, i);
            Assert.Equal(next, Point(late.Position(moved.X, moved.Y)));
        }
    }

    [Theory]
    [InlineData(17, 8)]
    [InlineData(-81, 8.125)]
    public void EachSidestepCrossesANeighbourWhileTwoMorePairsMeet(float yaw, double start)
    {
        var routes = Enumerable.Range(0, 6).Select(i => new DecoyFormation(0, 0, yaw, start, i)).ToArray();
        var right = Facing(yaw + 90);
        var crossed = new bool[3];
        foreach (int sign in new[] { -1, 1 })
        {
            // 七等分圆上相邻点的中垂线与起手横线的交点。
            var meet = sign * .30f * (float)Math.Tan(Math.PI / 7) * right;
            int neighbour = sign > 0 ? 0 : 5;
            Assert.True(Vector2.Distance(meet, Point(routes[neighbour].Position(meet.X, meet.Y))) < .00001f);
            var step = sign * .26f * right;
            var passed = Point(routes[neighbour].Position(step.X, step.Y));
            Assert.True(Vector2.Dot(passed - step, step) < 0);
            int meetings = 0;
            for (int i = 0; i < 5; i++)
            {
                Vector2 Gap(Vector2 p) => Point(routes[i + 1].Position(p.X, p.Y)) - Point(routes[i].Position(p.X, p.Y));
                if (Gap(meet).Length() >= .00001f)
                    continue;
                meetings++;
                Assert.True(Vector2.Dot(Gap(Vector2.Zero), Gap(step)) < 0);
                if (i % 2 == 0)
                    crossed[i / 2] = true;
            }
            Assert.Equal(2, meetings);
        }
        Assert.All(crossed, value => Assert.True(value));
    }
}
